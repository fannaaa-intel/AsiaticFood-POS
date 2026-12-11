Imports System.Globalization
Imports AsiaticPOS.Models
Imports AsiaticPOS.Services
Imports MySql.Data.MySqlClient

Namespace Data

    ''' <summary>Current price / stock of a product, read with a row lock during checkout.</summary>
    Public NotInheritable Class LockedProduct
        Public Property ProductId As Integer
        Public Property Name As String = ""
        Public Property Price As Decimal
        Public Property StockQty As Integer
        ''' <summary>Product and its category are both active.</summary>
        Public Property Sellable As Boolean
    End Class

    ''' <summary>
    ''' Reads and writes sales and their child rows. Parameterized queries only.
    ''' Methods that take (conn, tx) run inside the caller's transaction
    ''' (CheckoutService); the others open their own connection.
    ''' </summary>
    Public NotInheritable Class SaleRepo

        Private Sub New()
        End Sub

        Private Shared Function Cmd(sql As String, conn As MySqlConnection, tx As MySqlTransaction) As MySqlCommand
            Return New MySqlCommand(sql, conn, tx)
        End Function

        ' ---- Inside a transaction ----------------------------------------------

        ''' <summary>Locks the products rows (SELECT ... FOR UPDATE) so stock cannot change until commit.</summary>
        Public Shared Function LockProducts(conn As MySqlConnection, tx As MySqlTransaction, ids As IEnumerable(Of Integer)) As Dictionary(Of Integer, LockedProduct)
            Dim result As New Dictionary(Of Integer, LockedProduct)
            ' Lock in id order so two checkouts never wait on each other in a circle.
            For Each id In ids.Distinct().OrderBy(Function(x) x)
                Using c = Cmd("SELECT p.product_id, p.name, p.price, p.stock_qty, (p.is_active = 1 AND cat.is_active = 1) AS sellable " &
                              "FROM products p JOIN categories cat ON cat.category_id = p.category_id " &
                              "WHERE p.product_id = @id FOR UPDATE", conn, tx)
                    c.Parameters.AddWithValue("@id", id)
                    Using r = c.ExecuteReader()
                        If r.Read() Then
                            result(id) = New LockedProduct With {
                                .ProductId = r.GetInt32("product_id"),
                                .Name = r.GetString("name"),
                                .Price = r.GetDecimal("price"),
                                .StockQty = r.GetInt32("stock_qty"),
                                .Sellable = Convert.ToInt64(r("sellable")) <> 0}
                        End If
                    End Using
                End Using
            Next
            Return result
        End Function

        ''' <summary>
        ''' Takes the next receipt number (plan.md: OR-000001, sequential, never reused).
        ''' Locks the next_receipt_no setting, skips any number already on a sale,
        ''' and saves the number after the one returned.
        ''' </summary>
        Public Shared Function TakeReceiptNo(conn As MySqlConnection, tx As MySqlTransaction) As String
            Dim prefix = "OR-"
            Using c = Cmd("SELECT setting_value FROM settings WHERE setting_key = 'receipt_prefix'", conn, tx)
                Dim v = c.ExecuteScalar()
                If v IsNot Nothing AndAlso Not IsDBNull(v) AndAlso CStr(v).Trim().Length > 0 Then prefix = CStr(v).Trim()
            End Using

            Dim n As Long = 1
            Dim exists As Boolean
            Using c = Cmd("SELECT setting_value FROM settings WHERE setting_key = 'next_receipt_no' FOR UPDATE", conn, tx)
                Dim v = c.ExecuteScalar()
                exists = v IsNot Nothing
                Dim parsed As Long
                If exists AndAlso Not IsDBNull(v) AndAlso Long.TryParse(CStr(v), NumberStyles.Integer, CultureInfo.InvariantCulture, parsed) AndAlso parsed > 0 Then n = parsed
            End Using

            Dim receiptNo As String
            Do
                receiptNo = prefix & n.ToString("000000", CultureInfo.InvariantCulture)
                Using c = Cmd("SELECT COUNT(*) FROM sales WHERE receipt_no = @no", conn, tx)
                    c.Parameters.AddWithValue("@no", receiptNo)
                    If Convert.ToInt64(c.ExecuteScalar()) = 0 Then Exit Do
                End Using
                n += 1
            Loop

            Dim sql = If(exists,
                "UPDATE settings SET setting_value = @next WHERE setting_key = 'next_receipt_no'",
                "INSERT INTO settings (setting_key, setting_value) VALUES ('next_receipt_no', @next)")
            Using c = Cmd(sql, conn, tx)
                c.Parameters.AddWithValue("@next", (n + 1).ToString(CultureInfo.InvariantCulture))
                c.ExecuteNonQuery()
            End Using
            Return receiptNo
        End Function

        ''' <summary>Inserts the sales row and returns its id. receiptNo is Nothing for held orders.</summary>
        Public Shared Function InsertSale(conn As MySqlConnection, tx As MySqlTransaction, receiptNo As String, userId As Integer,
                                          t As SaleTotals, status As String) As Integer
            Using c = Cmd("INSERT INTO sales (receipt_no, user_id, sale_date, subtotal, discount_type, discount_amount, " &
                          "vatable_sales, vat_amount, vat_exempt_sales, total, status) " &
                          "VALUES (@no, @user, NOW(), @sub, @dtype, @damt, @vatable, @vat, @exempt, @total, @status)", conn, tx)
                c.Parameters.AddWithValue("@no", If(receiptNo, CObj(DBNull.Value)))
                c.Parameters.AddWithValue("@user", userId)
                c.Parameters.AddWithValue("@sub", t.Subtotal)
                c.Parameters.AddWithValue("@dtype", DiscountInput.ToDb(t.DiscountType))
                c.Parameters.AddWithValue("@damt", t.DiscountAmount)
                c.Parameters.AddWithValue("@vatable", t.VatableSales)
                c.Parameters.AddWithValue("@vat", t.VatAmount)
                c.Parameters.AddWithValue("@exempt", t.VatExemptSales)
                c.Parameters.AddWithValue("@total", t.Total)
                c.Parameters.AddWithValue("@status", status)
                c.ExecuteNonQuery()
                Return CInt(c.LastInsertedId)
            End Using
        End Function

        ''' <summary>sale_items with name and price as snapshots.</summary>
        Public Shared Sub InsertItems(conn As MySqlConnection, tx As MySqlTransaction, saleId As Integer, lines As IEnumerable(Of CartItem))
            For Each l In lines
                Using c = Cmd("INSERT INTO sale_items (sale_id, product_id, product_name, price, qty, line_total) " &
                              "VALUES (@sale, @pid, @name, @price, @qty, @total)", conn, tx)
                    c.Parameters.AddWithValue("@sale", saleId)
                    c.Parameters.AddWithValue("@pid", l.ProductId)
                    c.Parameters.AddWithValue("@name", l.Name)
                    c.Parameters.AddWithValue("@price", l.UnitPrice)
                    c.Parameters.AddWithValue("@qty", l.Qty)
                    c.Parameters.AddWithValue("@total", l.LineTotal)
                    c.ExecuteNonQuery()
                End Using
            Next
        End Sub

        Public Shared Sub InsertDiscountDetails(conn As MySqlConnection, tx As MySqlTransaction, saleId As Integer, idNumber As String, customerName As String)
            Using c = Cmd("INSERT INTO discount_details (sale_id, id_number, customer_name) VALUES (@sale, @id, @name)", conn, tx)
                c.Parameters.AddWithValue("@sale", saleId)
                c.Parameters.AddWithValue("@id", idNumber)
                c.Parameters.AddWithValue("@name", customerName)
                c.ExecuteNonQuery()
            End Using
        End Sub

        Public Shared Sub InsertPayment(conn As MySqlConnection, tx As MySqlTransaction, saleId As Integer, method As PaymentMethod,
                                        tendered As Decimal, change As Decimal, referenceNo As String)
            Using c = Cmd("INSERT INTO payments (sale_id, method, amount_tendered, change_amount, reference_no) " &
                          "VALUES (@sale, @method, @tendered, @change, @ref)", conn, tx)
                c.Parameters.AddWithValue("@sale", saleId)
                c.Parameters.AddWithValue("@method", If(method = PaymentMethod.GCash, "gcash", "cash"))
                c.Parameters.AddWithValue("@tendered", tendered)
                c.Parameters.AddWithValue("@change", change)
                c.Parameters.AddWithValue("@ref", If(String.IsNullOrEmpty(referenceNo), CObj(DBNull.Value), referenceNo))
                c.ExecuteNonQuery()
            End Using
        End Sub

        ''' <summary>Lowers stock; False when there is not enough (nothing is changed then).</summary>
        Public Shared Function DeductStock(conn As MySqlConnection, tx As MySqlTransaction, productId As Integer, qty As Integer) As Boolean
            Using c = Cmd("UPDATE products SET stock_qty = stock_qty - @qty WHERE product_id = @id AND stock_qty >= @qty", conn, tx)
                c.Parameters.AddWithValue("@qty", qty)
                c.Parameters.AddWithValue("@id", productId)
                Return c.ExecuteNonQuery() = 1
            End Using
        End Function

        ''' <summary>Removes a held order (its items and discount details go with it). True when one was removed.</summary>
        Public Shared Function DeleteHeld(conn As MySqlConnection, tx As MySqlTransaction, saleId As Integer) As Boolean
            Using c = Cmd("DELETE FROM sales WHERE sale_id = @id AND status = 'held'", conn, tx)
                c.Parameters.AddWithValue("@id", saleId)
                Return c.ExecuteNonQuery() = 1
            End Using
        End Function

        ' ---- Own connection ----------------------------------------------------

        ''' <summary>All held orders, newest first.</summary>
        Public Shared Function GetHeld() As List(Of HeldSaleSummary)
            Dim list As New List(Of HeldSaleSummary)
            Const sql As String =
                "SELECT s.sale_id, s.sale_date, u.full_name, s.total, s.discount_type, " &
                "       COUNT(si.sale_item_id) AS item_count, COALESCE(SUM(si.qty), 0) AS piece_count, " &
                "       GROUP_CONCAT(si.product_name ORDER BY si.sale_item_id SEPARATOR ', ') AS names " &
                "FROM sales s JOIN users u ON u.user_id = s.user_id " &
                "LEFT JOIN sale_items si ON si.sale_id = s.sale_id " &
                "WHERE s.status = 'held' " &
                "GROUP BY s.sale_id, s.sale_date, u.full_name, s.total, s.discount_type " &
                "ORDER BY s.sale_date DESC, s.sale_id DESC"
            Using conn = Db.OpenConnection(), c As New MySqlCommand(sql, conn), r = c.ExecuteReader()
                While r.Read()
                    list.Add(New HeldSaleSummary With {
                        .SaleId = r.GetInt32("sale_id"),
                        .HeldAt = r.GetDateTime("sale_date"),
                        .CashierName = r.GetString("full_name"),
                        .Total = r.GetDecimal("total"),
                        .DiscountType = DiscountInput.FromDb(r.GetString("discount_type")),
                        .ItemCount = Convert.ToInt32(r("item_count")),
                        .PieceCount = Convert.ToInt32(r("piece_count")),
                        .Preview = If(r.IsDBNull(r.GetOrdinal("names")), "", r.GetString("names"))})
                End While
            End Using
            Return list
        End Function

        ''' <summary>A held order's lines and discount, or Nothing when it is gone.</summary>
        Public Shared Function LoadHeld(saleId As Integer) As HeldSale
            Using conn = Db.OpenConnection()
                Dim held As New HeldSale With {.SaleId = saleId}
                Using c As New MySqlCommand(
                    "SELECT s.discount_type, s.discount_amount, d.id_number, d.customer_name " &
                    "FROM sales s LEFT JOIN discount_details d ON d.sale_id = s.sale_id " &
                    "WHERE s.sale_id = @id AND s.status = 'held'", conn)
                    c.Parameters.AddWithValue("@id", saleId)
                    Using r = c.ExecuteReader()
                        If Not r.Read() Then Return Nothing
                        Dim t = DiscountInput.FromDb(r.GetString("discount_type"))
                        held.Discount = New DiscountInput With {
                            .Type = t,
                            .ManualAmount = If(t = DiscountType.Manual, r.GetDecimal("discount_amount"), 0D),
                            .IdNumber = If(r.IsDBNull(r.GetOrdinal("id_number")), "", r.GetString("id_number")),
                            .CustomerName = If(r.IsDBNull(r.GetOrdinal("customer_name")), "", r.GetString("customer_name"))}
                    End Using
                End Using
                Using c As New MySqlCommand("SELECT product_id, qty FROM sale_items WHERE sale_id = @id ORDER BY sale_item_id", conn)
                    c.Parameters.AddWithValue("@id", saleId)
                    Using r = c.ExecuteReader()
                        While r.Read()
                            held.Lines.Add((r.GetInt32("product_id"), r.GetInt32("qty")))
                        End While
                    End Using
                End Using
                Return held
            End Using
        End Function

        ' ---- Sales history -------------------------------------------------------

        Public Shared Function ParseStatus(value As String) As SaleStatus
            Select Case If(value, "").ToLowerInvariant()
                Case "voided" : Return SaleStatus.Voided
                Case "held" : Return SaleStatus.Held
                Case Else : Return SaleStatus.Completed
            End Select
        End Function

        ''' <summary>
        ''' Paid sales (completed and voided; never held), newest first.
        ''' fromDate inclusive, toDate exclusive (Nothing = open). status: Nothing = both.
        ''' receiptTerm matches part of the receipt number. onlyUserId > 0 limits to one cashier.
        ''' </summary>
        Public Shared Function Search(fromDate As DateTime?, toDate As DateTime?, status As SaleStatus?,
                                      receiptTerm As String, onlyUserId As Integer, Optional limit As Integer = 500) As List(Of SaleListItem)
            Dim sql As New Text.StringBuilder(
                "SELECT s.sale_id, s.receipt_no, s.sale_date, s.user_id, u.full_name, s.total, s.status, s.discount_type, " &
                "       (SELECT COUNT(*) FROM sale_items si WHERE si.sale_id = s.sale_id) AS item_count, " &
                "       (SELECT COALESCE(SUM(si.qty), 0) FROM sale_items si WHERE si.sale_id = s.sale_id) AS piece_count, " &
                "       (SELECT p.method FROM payments p WHERE p.sale_id = s.sale_id ORDER BY p.payment_id LIMIT 1) AS method " &
                "FROM sales s JOIN users u ON u.user_id = s.user_id " &
                "WHERE s.status IN ('completed', 'voided') ")
            If fromDate.HasValue Then sql.Append("AND s.sale_date >= @from ")
            If toDate.HasValue Then sql.Append("AND s.sale_date < @to ")
            If status.HasValue Then sql.Append("AND s.status = @status ")
            If Not String.IsNullOrWhiteSpace(receiptTerm) Then sql.Append("AND s.receipt_no LIKE @term ")
            If onlyUserId > 0 Then sql.Append("AND s.user_id = @user ")
            sql.Append("ORDER BY s.sale_date DESC, s.sale_id DESC LIMIT @limit")

            Dim list As New List(Of SaleListItem)
            Using conn = Db.OpenConnection(), c As New MySqlCommand(sql.ToString(), conn)
                If fromDate.HasValue Then c.Parameters.AddWithValue("@from", fromDate.Value)
                If toDate.HasValue Then c.Parameters.AddWithValue("@to", toDate.Value)
                If status.HasValue Then c.Parameters.AddWithValue("@status", If(status.Value = SaleStatus.Voided, "voided", "completed"))
                If Not String.IsNullOrWhiteSpace(receiptTerm) Then
                    ' Escape LIKE wildcards so the term is matched literally.
                    Dim t = receiptTerm.Trim().Replace("\", "\\").Replace("%", "\%").Replace("_", "\_")
                    c.Parameters.AddWithValue("@term", "%" & t & "%")
                End If
                If onlyUserId > 0 Then c.Parameters.AddWithValue("@user", onlyUserId)
                c.Parameters.AddWithValue("@limit", limit)
                Using r = c.ExecuteReader()
                    While r.Read()
                        list.Add(New SaleListItem With {
                            .SaleId = r.GetInt32("sale_id"),
                            .ReceiptNo = If(r.IsDBNull(r.GetOrdinal("receipt_no")), "", r.GetString("receipt_no")),
                            .SaleDate = r.GetDateTime("sale_date"),
                            .UserId = r.GetInt32("user_id"),
                            .CashierName = r.GetString("full_name"),
                            .Total = r.GetDecimal("total"),
                            .Status = ParseStatus(r.GetString("status")),
                            .DiscountType = DiscountInput.FromDb(r.GetString("discount_type")),
                            .ItemCount = Convert.ToInt32(r("item_count")),
                            .PieceCount = Convert.ToInt32(r("piece_count")),
                            .Method = If(Not r.IsDBNull(r.GetOrdinal("method")) AndAlso r.GetString("method") = "gcash", PaymentMethod.GCash, PaymentMethod.Cash)})
                    End While
                End Using
            End Using
            Return list
        End Function

        ''' <summary>A sale with its lines, payment, discount details and void info, or Nothing.</summary>
        Public Shared Function GetDetail(saleId As Integer) As SaleDetail
            Using conn = Db.OpenConnection()
                Dim d As New SaleDetail()
                Dim r0 = d.Receipt
                Using c As New MySqlCommand(
                    "SELECT s.sale_id, s.receipt_no, s.sale_date, s.user_id, u.full_name, s.subtotal, s.discount_type, s.discount_amount, " &
                    "       s.vatable_sales, s.vat_amount, s.vat_exempt_sales, s.total, s.status, s.day_close_id, " &
                    "       EXISTS(SELECT 1 FROM day_closes dc WHERE dc.business_date = DATE(s.sale_date)) AS day_closed, " &
                    "       dd.id_number, dd.customer_name " &
                    "FROM sales s JOIN users u ON u.user_id = s.user_id " &
                    "LEFT JOIN discount_details dd ON dd.sale_id = s.sale_id " &
                    "WHERE s.sale_id = @id", conn)
                    c.Parameters.AddWithValue("@id", saleId)
                    Using r = c.ExecuteReader()
                        If Not r.Read() Then Return Nothing
                        Dim dtype = DiscountInput.FromDb(r.GetString("discount_type"))
                        r0.SaleId = r.GetInt32("sale_id")
                        r0.ReceiptNo = If(r.IsDBNull(r.GetOrdinal("receipt_no")), "", r.GetString("receipt_no"))
                        r0.SaleDate = r.GetDateTime("sale_date")
                        r0.CashierName = r.GetString("full_name")
                        r0.Totals = New SaleTotals With {
                            .Subtotal = r.GetDecimal("subtotal"),
                            .DiscountType = dtype,
                            .DiscountLabel = New DiscountInput With {.Type = dtype}.Label.Replace(" ₱0.00", ""),
                            .DiscountAmount = r.GetDecimal("discount_amount"),
                            .VatableSales = r.GetDecimal("vatable_sales"),
                            .VatAmount = r.GetDecimal("vat_amount"),
                            .VatExemptSales = r.GetDecimal("vat_exempt_sales"),
                            .Total = r.GetDecimal("total")}
                        ' The rate is not stored; read it back from the VAT split (0 = caller uses settings).
                        If r0.Totals.VatableSales > 0D Then
                            r0.Totals.VatRatePercent = Decimal.Round(r0.Totals.VatAmount / r0.Totals.VatableSales * 100D, 0)
                        End If
                        r0.DiscountIdNumber = If(r.IsDBNull(r.GetOrdinal("id_number")), "", r.GetString("id_number"))
                        r0.DiscountCustomerName = If(r.IsDBNull(r.GetOrdinal("customer_name")), "", r.GetString("customer_name"))
                        d.UserId = r.GetInt32("user_id")
                        d.Status = ParseStatus(r.GetString("status"))
                        d.DayCloseId = If(r.IsDBNull(r.GetOrdinal("day_close_id")), 0, r.GetInt32("day_close_id"))
                        d.DayClosed = Convert.ToInt64(r("day_closed")) <> 0
                    End Using
                End Using

                Using c As New MySqlCommand("SELECT product_name, price, qty, line_total FROM sale_items WHERE sale_id = @id ORDER BY sale_item_id", conn)
                    c.Parameters.AddWithValue("@id", saleId)
                    Using r = c.ExecuteReader()
                        While r.Read()
                            r0.Lines.Add(New ReceiptLine With {
                                .Name = r.GetString("product_name"), .Price = r.GetDecimal("price"),
                                .Qty = r.GetInt32("qty"), .LineTotal = r.GetDecimal("line_total")})
                        End While
                    End Using
                End Using
                If r0.Totals.VatRatePercent = 0D Then
                    ' Senior / PWD or all-exempt sale: use the store's VAT rate for the labels.
                    Using c As New MySqlCommand("SELECT setting_key, setting_value FROM settings WHERE setting_key = 'vat_rate'", conn),
                          r = c.ExecuteReader()
                        Dim s As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
                        While r.Read()
                            s(r.GetString(0)) = If(r.IsDBNull(1), "", r.GetString(1))
                        End While
                        r0.Totals.VatRatePercent = PricingService.VatRateFrom(s)
                    End Using
                End If
                r0.Totals.ItemCount = r0.Lines.Count
                r0.Totals.PieceCount = r0.Lines.Sum(Function(l) l.Qty)

                Using c As New MySqlCommand("SELECT method, amount_tendered, change_amount, reference_no FROM payments WHERE sale_id = @id ORDER BY payment_id LIMIT 1", conn)
                    c.Parameters.AddWithValue("@id", saleId)
                    Using r = c.ExecuteReader()
                        If r.Read() Then
                            r0.Method = If(r.GetString("method") = "gcash", PaymentMethod.GCash, PaymentMethod.Cash)
                            r0.AmountTendered = r.GetDecimal("amount_tendered")
                            r0.ChangeAmount = r.GetDecimal("change_amount")
                            r0.ReferenceNo = If(r.IsDBNull(r.GetOrdinal("reference_no")), "", r.GetString("reference_no"))
                        End If
                    End Using
                End Using

                Using c As New MySqlCommand(
                    "SELECT v.reason, v.notes, v.voided_at, rq.full_name AS requested_by, ap.full_name AS approved_by " &
                    "FROM voids v JOIN users rq ON rq.user_id = v.requested_by JOIN users ap ON ap.user_id = v.approved_by " &
                    "WHERE v.sale_id = @id", conn)
                    c.Parameters.AddWithValue("@id", saleId)
                    Using r = c.ExecuteReader()
                        If r.Read() Then
                            r0.Void = New VoidInfo With {
                                .Reason = r.GetString("reason"),
                                .Notes = If(r.IsDBNull(r.GetOrdinal("notes")), "", r.GetString("notes")),
                                .VoidedAt = r.GetDateTime("voided_at"),
                                .RequestedBy = r.GetString("requested_by"),
                                .ApprovedBy = r.GetString("approved_by")}
                        End If
                    End Using
                End Using
                Return d
            End Using
        End Function

        ''' <summary>Discards a held order. True when one was removed.</summary>
        Public Shared Function DeleteHeld(saleId As Integer) As Boolean
            Using conn = Db.OpenConnection(), c As New MySqlCommand("DELETE FROM sales WHERE sale_id = @id AND status = 'held'", conn)
                c.Parameters.AddWithValue("@id", saleId)
                Return c.ExecuteNonQuery() = 1
            End Using
        End Function

    End Class

End Namespace
