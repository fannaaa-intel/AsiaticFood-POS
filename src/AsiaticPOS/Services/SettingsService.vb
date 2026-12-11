Imports System.Globalization
Imports System.Text.RegularExpressions
Imports AsiaticPOS.Data

Namespace Services

    ''' <summary>The store settings as typed values (settings table, plan.md section 5).</summary>
    Public NotInheritable Class StoreSettings
        Public Property BusinessName As String = "Asiatic Food"
        Public Property Address As String = ""
        Public Property Tin As String = ""
        Public Property Email As String = ""
        Public Property VatRate As Decimal = PricingService.DefaultVatRate
        Public Property ReceiptFooter As String = ""
        Public Property PaperWidth As Integer = 58
        Public Property ReceiptPrefix As String = "OR-"
        ''' <summary>Read only here: the receipt counter is moved only by checkout.</summary>
        Public Property NextReceiptNo As Long = 1

        Public Shared Function FromDictionary(d As IDictionary(Of String, String)) As StoreSettings
            Dim s As New StoreSettings()
            Dim v As String = Nothing
            If d.TryGetValue("business_name", v) AndAlso v.Trim().Length > 0 Then s.BusinessName = v.Trim()
            If d.TryGetValue("address", v) Then s.Address = v.Trim()
            If d.TryGetValue("tin", v) Then s.Tin = v.Trim()
            If d.TryGetValue("email", v) Then s.Email = v.Trim()
            s.VatRate = PricingService.VatRateFrom(d)
            If d.TryGetValue("receipt_footer", v) Then s.ReceiptFooter = v.Trim()
            s.PaperWidth = ReceiptPrinter.PaperWidthFrom(d)
            If d.TryGetValue("receipt_prefix", v) AndAlso v.Trim().Length > 0 Then s.ReceiptPrefix = v.Trim()
            Dim n As Long
            If d.TryGetValue("next_receipt_no", v) AndAlso Long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, n) AndAlso n > 0 Then s.NextReceiptNo = n
            Return s
        End Function

        ''' <summary>Keys this screen saves (next_receipt_no is left alone).</summary>
        Public Function ToDictionary() As Dictionary(Of String, String)
            Return New Dictionary(Of String, String) From {
                {"business_name", BusinessName}, {"address", Address}, {"tin", Tin}, {"email", Email},
                {"vat_rate", VatRate.ToString("0.##", CultureInfo.InvariantCulture)},
                {"receipt_footer", ReceiptFooter},
                {"paper_width", PaperWidth.ToString(CultureInfo.InvariantCulture)},
                {"receipt_prefix", ReceiptPrefix}}
        End Function

        ''' <summary>Full settings for printing (includes next_receipt_no).</summary>
        Public Function ToPrintDictionary() As Dictionary(Of String, String)
            Dim d = ToDictionary()
            d("next_receipt_no") = NextReceiptNo.ToString(CultureInfo.InvariantCulture)
            Return d
        End Function

        ''' <summary>"OR-000007"</summary>
        Public ReadOnly Property NextReceiptText As String
            Get
                Return ReceiptPrefix & NextReceiptNo.ToString("000000", CultureInfo.InvariantCulture)
            End Get
        End Property
    End Class

    ''' <summary>
    ''' Validates and saves the store settings. They drive the receipt (name, address,
    ''' TIN, footer, paper width, prefix) and the VAT math (vat_rate is read by
    ''' PricingService through the selling screen, which reloads settings when opened).
    ''' </summary>
    Public NotInheritable Class SettingsService

        Private Sub New()
        End Sub

        Private Shared ReadOnly TinPattern As New Regex("^\d{3}-\d{3}-\d{3}(-\d{3,5})?$")
        Private Shared ReadOnly EmailPattern As New Regex("^[^@\s]+@[^@\s]+\.[^@\s]+$")
        Private Shared ReadOnly PrefixPattern As New Regex("^[A-Za-z0-9-]{1,8}$")

        Public Const MaxVatRate As Decimal = 30D

        ''' <summary>Problems keyed by field ("name", "address", "tin", "email", "vat", "footer", "prefix", "paper"). Empty = fine.</summary>
        Public Shared Function Validate(s As StoreSettings) As Dictionary(Of String, String)
            Dim e As New Dictionary(Of String, String)
            If s.BusinessName.Trim().Length = 0 Then e("name") = "Enter the store name."
            If s.BusinessName.Length > 60 Then e("name") = "Keep the name under 60 characters."
            If s.Address.Trim().Length = 0 Then e("address") = "Enter the store address (it prints on every receipt)."
            If s.Address.Length > 150 Then e("address") = "Keep the address under 150 characters."
            If Not TinPattern.IsMatch(s.Tin) Then e("tin") = "Use the BIR format, e.g. 123-456-789-000."
            If s.Email.Length > 0 AndAlso (Not EmailPattern.IsMatch(s.Email) OrElse s.Email.Length > 100) Then e("email") = "That email doesn't look right."
            If s.VatRate < 0D OrElse s.VatRate > MaxVatRate Then e("vat") = $"Use a rate from 0 to {MaxVatRate:0}%."
            If s.VatRate <> Decimal.Round(s.VatRate, 2) Then e("vat") = "Use at most 2 decimals."
            If s.ReceiptFooter.Length > 120 Then e("footer") = "Keep the footer under 120 characters."
            If s.PaperWidth <> 58 AndAlso s.PaperWidth <> 80 Then e("paper") = "Choose 58 mm or 80 mm."
            If Not PrefixPattern.IsMatch(s.ReceiptPrefix) Then e("prefix") = "1–8 letters, numbers or dashes, e.g. OR-."
            Return e
        End Function

        Public Shared Function Load() As StoreSettings
            Return StoreSettings.FromDictionary(SettingsRepo.GetAll())
        End Function

        ''' <summary>Saves after validating; returns the problems (empty on success).</summary>
        Public Shared Function Save(s As StoreSettings) As Dictionary(Of String, String)
            s.BusinessName = s.BusinessName.Trim() : s.Address = s.Address.Trim() : s.Tin = s.Tin.Trim()
            s.Email = s.Email.Trim() : s.ReceiptFooter = s.ReceiptFooter.Trim() : s.ReceiptPrefix = s.ReceiptPrefix.Trim()
            Dim problems = Validate(s)
            If Not Session.IsAdmin Then problems("name") = "Only an admin can change the settings."
            If problems.Count > 0 Then Return problems
            SettingsRepo.SaveMany(s.ToDictionary())
            Return problems
        End Function

    End Class

End Namespace
