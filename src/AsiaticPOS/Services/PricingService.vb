Imports System.Globalization
Imports AsiaticPOS.Models

Namespace Services

    ''' <summary>Discount kinds (sales.discount_type).</summary>
    Public Enum DiscountType
        None
        Senior
        Pwd
        Manual
    End Enum

    ''' <summary>
    ''' A discount for the whole sale. Senior / PWD carry the customer's ID
    ''' number and name (saved in discount_details, printed on the receipt).
    ''' Treat instances as values: build a new one instead of changing NoDiscount.
    ''' </summary>
    Public NotInheritable Class DiscountInput
        Public Property Type As DiscountType = DiscountType.None
        ''' <summary>Manual discount in pesos (used when ManualPercent is 0).</summary>
        Public Property ManualAmount As Decimal
        ''' <summary>Manual discount in percent, 0-100.</summary>
        Public Property ManualPercent As Decimal
        ''' <summary>Senior / PWD ID number.</summary>
        Public Property IdNumber As String = ""
        ''' <summary>Senior / PWD customer name.</summary>
        Public Property CustomerName As String = ""
        ''' <summary>Admin who approved a manual discount (0 = none / not needed).</summary>
        Public Property ApprovedByUserId As Integer

        Public Shared ReadOnly NoDiscount As New DiscountInput()

        Public ReadOnly Property IsSeniorOrPwd As Boolean
            Get
                Return Type = DiscountType.Senior OrElse Type = DiscountType.Pwd
            End Get
        End Property

        ''' <summary>"Senior", "PWD", "Manual 10%", "Manual ₱50.00" or "".</summary>
        Public ReadOnly Property Label As String
            Get
                Select Case Type
                    Case DiscountType.Senior : Return "Senior"
                    Case DiscountType.Pwd : Return "PWD"
                    Case DiscountType.Manual
                        Return If(ManualPercent > 0D, $"Manual {ManualPercent:0.##}%", "Manual " & PricingService.Peso(ManualAmount))
                    Case Else : Return ""
                End Select
            End Get
        End Property

        ''' <summary>sales.discount_type value.</summary>
        Public Shared Function ToDb(t As DiscountType) As String
            Select Case t
                Case DiscountType.Senior : Return "senior"
                Case DiscountType.Pwd : Return "pwd"
                Case DiscountType.Manual : Return "manual"
                Case Else : Return "none"
            End Select
        End Function

        Public Shared Function FromDb(value As String) As DiscountType
            Select Case If(value, "").ToLowerInvariant()
                Case "senior" : Return DiscountType.Senior
                Case "pwd" : Return DiscountType.Pwd
                Case "manual" : Return DiscountType.Manual
                Case Else : Return DiscountType.None
            End Select
        End Function
    End Class

    ''' <summary>Result of PricingService.Compute; maps 1:1 to the sales columns.</summary>
    Public NotInheritable Class SaleTotals
        ''' <summary>Sum of line totals (VAT-inclusive, before discount).</summary>
        Public Property Subtotal As Decimal
        Public Property DiscountType As DiscountType = DiscountType.None
        ''' <summary>Short label for the discount row ("Senior", "PWD", "Manual 10%").</summary>
        Public Property DiscountLabel As String = ""
        Public Property DiscountAmount As Decimal
        ''' <summary>VATable sales without VAT.</summary>
        Public Property VatableSales As Decimal
        Public Property VatAmount As Decimal
        Public Property VatExemptSales As Decimal
        ''' <summary>What the customer pays.</summary>
        Public Property Total As Decimal
        Public Property VatRatePercent As Decimal
        Public Property ItemCount As Integer
        Public Property PieceCount As Integer

        ''' <summary>Senior / PWD only: the VAT taken out before the 20% (Subtotal − VAT-exempt sales).</summary>
        Public ReadOnly Property LessVat As Decimal
            Get
                If DiscountType = DiscountType.Senior OrElse DiscountType = DiscountType.Pwd Then
                    Return Subtotal - VatExemptSales
                End If
                Return 0D
            End Get
        End Property
    End Class

    ''' <summary>
    ''' All money math for a sale (plan.md section 6, Pricing &amp; VAT):
    '''   prices are VAT-inclusive; vatable_sales = vatable_total / (1 + rate);
    '''   vat_amount = vatable_total - vatable_sales; non-VAT items -> vat_exempt_sales.
    ''' Senior / PWD: VAT removed first (whole sale becomes VAT-exempt), then 20% off.
    ''' Manual: pesos or percent off the total; VAT split shrinks in proportion.
    ''' Money is Decimal, rounded to centavos (half away from zero).
    ''' </summary>
    Public NotInheritable Class PricingService

        Private Sub New()
        End Sub

        Public Const DefaultVatRate As Decimal = 12D
        Public Const SeniorPwdRate As Decimal = 0.2D

        Public Shared Function Money(value As Decimal) As Decimal
            Return Decimal.Round(value, 2, MidpointRounding.AwayFromZero)
        End Function

        ''' <summary>VAT rate (percent) from the settings dictionary; 12 when missing or invalid.</summary>
        Public Shared Function VatRateFrom(settings As IDictionary(Of String, String)) As Decimal
            Dim raw As String = Nothing
            Dim rate As Decimal
            If settings IsNot Nothing AndAlso settings.TryGetValue("vat_rate", raw) AndAlso
               Decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, rate) AndAlso
               rate >= 0D AndAlso rate <= 100D Then
                Return rate
            End If
            Return DefaultVatRate
        End Function

        Public Shared Function Compute(lines As IEnumerable(Of CartItem), vatRatePercent As Decimal,
                                       Optional discount As DiscountInput = Nothing) As SaleTotals
            If discount Is Nothing Then discount = DiscountInput.NoDiscount
            Dim list = lines.Where(Function(l) l.Qty > 0).ToList()
            Dim vatableGross = Money(list.Where(Function(l) l.IsVatable).Sum(Function(l) l.LineTotal))
            Dim exemptGross = Money(list.Where(Function(l) Not l.IsVatable).Sum(Function(l) l.LineTotal))
            Dim factor = 1D + vatRatePercent / 100D

            Dim t As New SaleTotals With {
                .Subtotal = vatableGross + exemptGross,
                .VatRatePercent = vatRatePercent,
                .ItemCount = list.Count,
                .PieceCount = list.Sum(Function(l) l.Qty),
                .DiscountType = discount.Type,
                .DiscountLabel = discount.Label}

            Select Case discount.Type
                Case DiscountType.Senior, DiscountType.Pwd
                    ' Remove VAT first, then 20% off the VAT-exclusive amount.
                    Dim vatExclusive = Money(vatableGross / factor) + exemptGross
                    t.VatableSales = 0D
                    t.VatAmount = 0D
                    t.VatExemptSales = vatExclusive
                    t.DiscountAmount = Money(vatExclusive * SeniorPwdRate)
                    t.Total = vatExclusive - t.DiscountAmount

                Case DiscountType.Manual
                    Dim off = If(discount.ManualPercent > 0D,
                                 Money(t.Subtotal * Math.Min(100D, discount.ManualPercent) / 100D),
                                 Money(discount.ManualAmount))
                    off = Math.Max(0D, Math.Min(off, t.Subtotal))
                    t.DiscountAmount = off
                    t.Total = t.Subtotal - off
                    ' Share the discount between the VATable and exempt parts.
                    Dim keep = If(t.Subtotal = 0D, 0D, t.Total / t.Subtotal)
                    Dim vatableNet = Money(vatableGross * keep)
                    t.VatExemptSales = t.Total - vatableNet
                    t.VatableSales = Money(vatableNet / factor)
                    t.VatAmount = vatableNet - t.VatableSales

                Case Else
                    t.VatableSales = Money(vatableGross / factor)
                    t.VatAmount = vatableGross - t.VatableSales
                    t.VatExemptSales = exemptGross
                    t.Total = t.Subtotal
            End Select
            Return t
        End Function

        ''' <summary>"₱1,234.50"</summary>
        Public Shared Function Peso(value As Decimal) As String
            Return "₱" & value.ToString("#,##0.00", CultureInfo.InvariantCulture)
        End Function

    End Class

End Namespace
