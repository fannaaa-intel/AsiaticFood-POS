Imports AsiaticPOS.Data
Imports AsiaticPOS.Models

Namespace Services

    ''' <summary>Outcome of a checkout or hold. Never thrown: problems come back as plain words.</summary>
    Public NotInheritable Class CheckoutResult
        Public Property Success As Boolean
        Public Property ErrorMessage As String = ""
        ''' <summary>True when the failure was about stock or prices: reload products and let the cashier look again.</summary>
        Public Property NeedsReload As Boolean
        ''' <summary>Checkout: the receipt to preview and print.</summary>
        Public Property Receipt As ReceiptData
        ''' <summary>Hold: the new held sale's id.</summary>
        Public Property SaleId As Integer

        Friend Shared Function Fail(message As String, Optional reload As Boolean = False) As CheckoutResult
            Return New CheckoutResult With {.ErrorMessage = message, .NeedsReload = reload}
        End Function
    End Class

    ''' <summary>
    ''' Checkout and hold (plan.md section 6). Checkout is ONE database transaction:
    '''   1. lock + validate stock (and price) for every line,
    '''   2. insert sales, sale_items, payments, discount_details,
    '''   3. deduct products.stock_qty,
    '''   4. take the receipt number (next_receipt_no + 1),
    '''   5. commit. Any failure rolls everything back: no partial sale.
    ''' Hold saves the order with status 'held': no receipt number, no stock change.
    ''' </summary>
    Public NotInheritable Class CheckoutService

        Private Sub New()
        End Sub

        Public Const MaxReferenceLength As Integer = 50
        ''' <summary>Cash received above this is almost surely a typing slip.</summary>
        Public Const MaxCashTendered As Decimal = 1000000D
        Public Const MaxIdNumberLength As Integer = 50
        Public Const MaxCustomerNameLength As Integer = 100

        ''' <summary>Checks the discount fields. Returns "" when fine.</summary>
        Public Shared Function ValidateDiscount(d As DiscountInput) As String
            If d Is Nothing OrElse d.Type = DiscountType.None Then Return ""
            If d.IsSeniorOrPwd Then
                If String.IsNullOrWhiteSpace(d.IdNumber) Then Return "The ID number is required."
                If String.IsNullOrWhiteSpace(d.CustomerName) Then Return "The customer's name is required."
                If d.IdNumber.Trim().Length > MaxIdNumberLength Then Return "The ID number is too long."
                If d.CustomerName.Trim().Length > MaxCustomerNameLength Then Return "The name is too long."
            ElseIf d.Type = DiscountType.Manual Then
                If d.ManualPercent < 0D OrElse d.ManualPercent > 100D Then Return "Percent must be between 0 and 100."
                If d.ManualAmount < 0D Then Return "The discount cannot be negative."
                If d.ManualPercent = 0D AndAlso d.ManualAmount = 0D Then Return "Enter the discount."
            End If
            Return ""
        End Function

        ''' <summary>Checks a payment against the total. Returns "" when fine.</summary>
        Public Shared Function ValidatePayment(p As PaymentInput, total As Decimal) As String
            If p Is Nothing Then Return "Choose how the customer pays."
            If p.Method = PaymentMethod.GCash Then
                If String.IsNullOrWhiteSpace(p.ReferenceNo) Then Return "Enter the GCash reference number."
                If p.ReferenceNo.Trim().Length > MaxReferenceLength Then Return "The reference number is too long."
            Else
                If p.AmountTendered < total Then Return $"Cash is short by {PricingService.Peso(total - p.AmountTendered)}."
                If p.AmountTendered > MaxCashTendered Then Return $"That's more than {PricingService.Peso(MaxCashTendered)}. Check the amount."
                If Decimal.Round(p.AmountTendered, 2) <> p.AmountTendered Then Return "Use at most 2 decimal places."
            End If
            Return ""
        End Function

        Public Shared Function Checkout(lines As IReadOnlyList(Of CartItem), vatRatePercent As Decimal, discount As DiscountInput,
                                        payment As PaymentInput, cashier As User, Optional heldSaleId As Integer = 0) As CheckoutResult
            If cashier Is Nothing Then Return CheckoutResult.Fail("Nobody is signed in.")
            Dim items = lines.Where(Function(l) l.Qty > 0).ToList()
            If items.Count = 0 Then Return CheckoutResult.Fail("The order is empty.")
            If discount Is Nothing Then discount = DiscountInput.NoDiscount
            Dim problem = ValidateDiscount(discount)
            If problem.Length > 0 Then Return CheckoutResult.Fail(problem)

            Dim totals = PricingService.Compute(items, vatRatePercent, discount)
            problem = ValidatePayment(payment, totals.Total)
            If problem.Length > 0 Then Return CheckoutResult.Fail(problem)

            Dim isCash = payment.Method = PaymentMethod.Cash
            Dim tendered = If(isCash, PricingService.Money(payment.AmountTendered), totals.Total)
            Dim change = If(isCash, tendered - totals.Total, 0D)
            Dim reference = If(isCash, "", payment.ReferenceNo.Trim())

            Try
                Using conn = Db.OpenConnection(), tx = conn.BeginTransaction()
                    Try
                        ' 0. No sales on a day that already has its Z reading.
                        Using c As New MySql.Data.MySqlClient.MySqlCommand(
                            "SELECT COUNT(*) FROM day_closes WHERE business_date = CURDATE() LOCK IN SHARE MODE", conn, tx)
                            If Convert.ToInt64(c.ExecuteScalar()) > 0 Then
                                tx.Rollback()
                                Return CheckoutResult.Fail("Today is already closed (Z reading). New sales start tomorrow.")
                            End If
                        End Using

                        ' 1. Validate stock for every line (rows stay locked until commit).
                        Dim locked = SaleRepo.LockProducts(conn, tx, items.Select(Function(i) i.ProductId))
                        For Each it In items
                            Dim p As LockedProduct = Nothing
                            If Not locked.TryGetValue(it.ProductId, p) OrElse Not p.Sellable Then
                                tx.Rollback()
                                Return CheckoutResult.Fail($"""{it.Name}"" can no longer be sold. The order was refreshed.", reload:=True)
                            End If
                            If p.StockQty < it.Qty Then
                                tx.Rollback()
                                Return CheckoutResult.Fail(
                                    If(p.StockQty <= 0, $"""{it.Name}"" just ran out of stock.", $"Only {p.StockQty} of ""{it.Name}"" left in stock.") &
                                    " The order was refreshed.", reload:=True)
                            End If
                            If p.Price <> it.UnitPrice Then
                                tx.Rollback()
                                Return CheckoutResult.Fail($"The price of ""{it.Name}"" changed to {PricingService.Peso(p.Price)}. Check the new total.", reload:=True)
                            End If
                        Next

                        ' 4 (taken first so the sale row is written with its number).
                        Dim receiptNo = SaleRepo.TakeReceiptNo(conn, tx)

                        ' 2. Sale, items, discount details, payment.
                        Dim saleId = SaleRepo.InsertSale(conn, tx, receiptNo, cashier.UserId, totals, "completed")
                        SaleRepo.InsertItems(conn, tx, saleId, items)
                        If discount.IsSeniorOrPwd Then
                            SaleRepo.InsertDiscountDetails(conn, tx, saleId, discount.IdNumber.Trim(), discount.CustomerName.Trim())
                        End If
                        SaleRepo.InsertPayment(conn, tx, saleId, payment.Method, tendered, change, reference)

                        ' 3. Deduct stock.
                        For Each it In items
                            If Not SaleRepo.DeductStock(conn, tx, it.ProductId, it.Qty) Then
                                tx.Rollback()
                                Return CheckoutResult.Fail($"Not enough stock for ""{it.Name}"". The order was refreshed.", reload:=True)
                            End If
                        Next

                        ' A recalled order is now paid: remove its held copy.
                        If heldSaleId > 0 Then SaleRepo.DeleteHeld(conn, tx, heldSaleId)

                        ' 5. Commit.
                        tx.Commit()

                        Return New CheckoutResult With {
                            .Success = True,
                            .SaleId = saleId,
                            .Receipt = New ReceiptData With {
                                .SaleId = saleId,
                                .ReceiptNo = receiptNo,
                                .SaleDate = DateTime.Now,
                                .CashierName = cashier.FullName,
                                .Lines = items.Select(Function(i) New ReceiptLine With {
                                    .Name = i.Name, .Qty = i.Qty, .Price = i.UnitPrice, .LineTotal = i.LineTotal}).ToList(),
                                .Totals = totals,
                                .DiscountIdNumber = If(discount.IsSeniorOrPwd, discount.IdNumber.Trim(), ""),
                                .DiscountCustomerName = If(discount.IsSeniorOrPwd, discount.CustomerName.Trim(), ""),
                                .Method = payment.Method,
                                .AmountTendered = tendered,
                                .ChangeAmount = change,
                                .ReferenceNo = reference}}
                    Catch
                        SafeRollback(tx)
                        Throw
                    End Try
                End Using
            Catch ex As Exception
                Return CheckoutResult.Fail("The sale was not saved. " & Db.FriendlyMessage(ex))
            End Try
        End Function

        ''' <summary>
        ''' Saves the order as held (no receipt number, no stock change). When
        ''' replaceHeldId is set (a recalled order held again) the old copy is removed.
        ''' </summary>
        Public Shared Function Hold(lines As IReadOnlyList(Of CartItem), vatRatePercent As Decimal, discount As DiscountInput,
                                    cashier As User, Optional replaceHeldId As Integer = 0) As CheckoutResult
            If cashier Is Nothing Then Return CheckoutResult.Fail("Nobody is signed in.")
            Dim items = lines.Where(Function(l) l.Qty > 0).ToList()
            If items.Count = 0 Then Return CheckoutResult.Fail("The order is empty.")
            If discount Is Nothing Then discount = DiscountInput.NoDiscount
            Dim totals = PricingService.Compute(items, vatRatePercent, discount)
            Try
                Using conn = Db.OpenConnection(), tx = conn.BeginTransaction()
                    Try
                        If replaceHeldId > 0 Then SaleRepo.DeleteHeld(conn, tx, replaceHeldId)
                        Dim saleId = SaleRepo.InsertSale(conn, tx, Nothing, cashier.UserId, totals, "held")
                        SaleRepo.InsertItems(conn, tx, saleId, items)
                        If discount.IsSeniorOrPwd AndAlso ValidateDiscount(discount).Length = 0 Then
                            SaleRepo.InsertDiscountDetails(conn, tx, saleId, discount.IdNumber.Trim(), discount.CustomerName.Trim())
                        End If
                        tx.Commit()
                        Return New CheckoutResult With {.Success = True, .SaleId = saleId}
                    Catch
                        SafeRollback(tx)
                        Throw
                    End Try
                End Using
            Catch ex As Exception
                Return CheckoutResult.Fail("The order was not held. " & Db.FriendlyMessage(ex))
            End Try
        End Function

        Private Shared Sub SafeRollback(tx As MySql.Data.MySqlClient.MySqlTransaction)
            Try
                tx.Rollback()
            Catch
                ' Connection already gone: the server rolls back on its own.
            End Try
        End Sub

    End Class

End Namespace
