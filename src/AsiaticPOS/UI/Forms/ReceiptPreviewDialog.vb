Imports System.Drawing.Printing
Imports AsiaticPOS.Models
Imports AsiaticPOS.Services
Imports AsiaticPOS.UI.Theming

Namespace UI.Forms

    ''' <summary>
    ''' Receipt preview (plan.md screen 6: preview, Print / Close). The page is
    ''' drawn by ReceiptPrinter through a PrintPreviewControl - the same engine
    ''' as PrintPreviewDialog - inside the app's own dialog, so there is no
    ''' Windows title bar (client decision, plan.md section 10). After a sale the
    ''' left side shows the change to hand back. Enter prints, Esc closes.
    ''' </summary>
    Public NotInheritable Class ReceiptPreviewDialog
        Inherits DialogBase

        Private ReadOnly _printer As ReceiptPrinter
        Private ReadOnly _receipt As ReceiptData
        Private ReadOnly _summary As SaleSummary
        Private ReadOnly _preview As New PrintPreviewControl()
        Private ReadOnly _previewHost As New Card() With {.Padding = New Padding(0), .BackColor = Theme.Canvas}
        Private ReadOnly _error As New Label()
        Private ReadOnly _print As RoundedButton

        ''' <summary>True when the receipt was sent to the printer.</summary>
        Public ReadOnly Property Printed As Boolean

        Public Sub New(receipt As ReceiptData, settings As IDictionary(Of String, String),
                       Optional kind As ReceiptKind = ReceiptKind.Original, Optional showSaleSummary As Boolean = True)
            Me.New(New ReceiptPrinter(receipt, settings, kind), receipt,
                   If(kind = ReceiptKind.Original, "Sale saved", If(kind = ReceiptKind.Reprint, "Reprint receipt", "Void slip")),
                   $"Receipt {receipt.ReceiptNo}",
                   If(kind = ReceiptKind.Original, "Next customer", "Close"),
                   If(kind = ReceiptKind.Void, "Print VOID slip", If(kind = ReceiptKind.Reprint, "Print reprint", "Print receipt")),
                   showSaleSummary)
        End Sub

        ''' <summary>X / Z reading slip preview.</summary>
        Public Sub New(reading As DayReading, settings As IDictionary(Of String, String), isZ As Boolean)
            Me.New(New ReceiptPrinter(reading, settings, isZ), Nothing,
                   If(isZ, "Z reading", "X reading"),
                   reading.BusinessDate.ToString("dddd, MMM d, yyyy") & If(isZ, " · day closed", " · day still open"),
                   "Close", If(isZ, "Print Z reading", "Print X reading"), False)
        End Sub

        Private Sub New(printer As ReceiptPrinter, receipt As ReceiptData, title As String, subtitle As String,
                        closeText As String, printText As String, showSaleSummary As Boolean)
            _receipt = receipt
            _printer = printer
            DialogTitle = title
            DialogSubtitle = $"{subtitle} · {_printer.PaperWidthMm} mm paper"

            If showSaleSummary AndAlso receipt IsNot Nothing Then
                _summary = New SaleSummary(receipt)
                Body.Controls.Add(_summary)
            End If

            _preview.Document = _printer.Document
            _preview.AutoZoom = True
            _preview.UseAntiAlias = True
            _preview.BackColor = Theme.Canvas
            _preview.Dock = DockStyle.Fill
            _previewHost.Padding = New Padding(Theme.Dpi(6))
            _previewHost.Controls.Add(_preview)
            Body.Controls.Add(_previewHost)

            _error.Font = Theme.CaptionSemibold
            _error.ForeColor = Theme.DangerFg
            _error.BackColor = Theme.Canvas
            _error.AutoEllipsis = True
            Controls.Add(_error)

            Dim close = AddFooterButton(closeText, ButtonKind.Secondary)
            _print = AddFooterButton(printText, ButtonKind.Primary, ChrW(&HE749))
            AddHandler close.Click, Sub() DialogResult = DialogResult.Cancel
            AddHandler _print.Click, AddressOf PrintReceipt
            AcceptButton = _print
            CancelButton = close

            Dim screen = System.Windows.Forms.Screen.FromPoint(Cursor.Position).WorkingArea
            Dim h = Math.Min(Theme.Dpi(HeaderH + FooterH + 520), screen.Height - Theme.Dpi(40))
            ClientSize = New Size(Theme.Dpi(If(_summary IsNot Nothing, 640, 420) + PadX * 2), h)
        End Sub

        Protected Overrides Sub OnLayout(e As LayoutEventArgs)
            MyBase.OnLayout(e)
            If _previewHost Is Nothing OrElse _print Is Nothing Then Return
            Dim w = Body.ClientSize.Width, h = Body.ClientSize.Height - Theme.Dpi(12)
            If _summary IsNot Nothing Then
                Dim sw = Theme.Dpi(300)
                _summary.SetBounds(0, 0, sw, h)
                _previewHost.SetBounds(sw + Theme.Dpi(20), 0, w - sw - Theme.Dpi(20), h)
            Else
                _previewHost.SetBounds(0, 0, w, h)
            End If
            Dim fy = ClientSize.Height - Theme.Dpi(FooterH)
            _error.SetBounds(Theme.Dpi(PadX), fy + (Theme.Dpi(FooterH) - Theme.Dpi(20)) \ 2,
                             Math.Max(0, ClientSize.Width - Theme.Dpi(PadX) - Theme.Dpi(330)), Theme.Dpi(20))
        End Sub

        Protected Overrides Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            _print.Focus()
        End Sub

        Private Sub PrintReceipt(sender As Object, e As EventArgs)
            _error.Text = ""
            UseWaitCursor = True
            Dim problem = _printer.Print()
            UseWaitCursor = False
            If problem.Length > 0 Then
                _error.Text = problem
                Return
            End If
            _Printed = True
            DialogResult = DialogResult.OK
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _printer.Dispose()
            MyBase.Dispose(disposing)
        End Sub

        ' =======================================================================
        ''' <summary>Left side after a sale: check mark, total, payment and the change to give.</summary>
        Private NotInheritable Class SaleSummary
            Inherits Control

            Private ReadOnly _r As ReceiptData

            Public Sub New(r As ReceiptData)
                _r = r
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                SetStyle(ControlStyles.Selectable, False)
                BackColor = Theme.Surface
            End Sub

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g = e.Graphics
                g.Clear(BackColor)
                Theme.HighQuality(g)
                Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix Or TextFormatFlags.EndEllipsis

                ' Check mark badge
                Dim s = Theme.Dpi(52)
                Using b As New SolidBrush(Theme.JadeSoft)
                    g.FillEllipse(b, 0, Theme.Dpi(4), s, s)
                End Using
                TextRenderer.DrawText(g, ChrW(&HE73E), Theme.IconFont(18.0F), New Rectangle(0, Theme.Dpi(4), s, s), Theme.Jade,
                    TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                TextRenderer.DrawText(g, _r.ReceiptNo, Theme.SectionTitle, New Rectangle(s + Theme.Dpi(14), Theme.Dpi(8), Width - s, Theme.Dpi(24)), Theme.TextPrimary, flags)
                TextRenderer.DrawText(g, _r.SaleDate.ToString("MMM d, yyyy · h:mm tt"), Theme.Caption,
                    New Rectangle(s + Theme.Dpi(14), Theme.Dpi(34), Width - s, Theme.Dpi(18)), Theme.TextMuted, flags)

                Dim y = Theme.Dpi(80)
                Dim rows As New List(Of (String, String))
                rows.Add(("Total", PricingService.Peso(_r.Totals.Total)))
                If _r.Totals.DiscountAmount > 0D Then rows.Add(($"{_r.Totals.DiscountLabel} discount", "−" & PricingService.Peso(_r.Totals.DiscountAmount)))
                If _r.Method = PaymentMethod.GCash Then
                    rows.Add(("Paid by", "GCash"))
                    rows.Add(("Reference", _r.ReferenceNo))
                Else
                    rows.Add(("Cash received", PricingService.Peso(_r.AmountTendered)))
                End If
                For Each row In rows
                    TextRenderer.DrawText(g, row.Item1, Theme.Body, New Rectangle(0, y, Width \ 2, Theme.Dpi(24)), Theme.TextMuted, flags)
                    TextRenderer.DrawText(g, row.Item2, Theme.BodySemibold, New Rectangle(Width \ 3, y, Width - Width \ 3, Theme.Dpi(24)), Theme.TextPrimary, flags Or TextFormatFlags.Right)
                    y += Theme.Dpi(30)
                Next

                ' Big change box (cash) or paid box (GCash)
                y += Theme.Dpi(8)
                Dim box As New RectangleF(0.5F, y, Width - 1.0F, Theme.Dpi(104))
                Using path = Theme.RoundedRect(box, Theme.Dpi(14)), b As New SolidBrush(Theme.JadeSoft)
                    g.FillPath(b, path)
                End Using
                Dim isCash = _r.Method = PaymentMethod.Cash
                TextRenderer.DrawText(g, If(isCash, "GIVE CHANGE", "PAID IN FULL"), Theme.CaptionSemibold,
                    New Rectangle(Theme.Dpi(18), y + Theme.Dpi(18), Width - Theme.Dpi(36), Theme.Dpi(18)), Theme.Jade, flags)
                Using f As New Font(Theme.FontNameSemibold, 28.0F)
                    TextRenderer.DrawText(g, PricingService.Peso(If(isCash, _r.ChangeAmount, _r.AmountTendered)), f,
                        New Rectangle(Theme.Dpi(18), y + Theme.Dpi(42), Width - Theme.Dpi(36), Theme.Dpi(50)), Theme.Jade, flags)
                End Using

                If _r.DiscountIdNumber.Length > 0 Then
                    Dim iy = CInt(box.Bottom) + Theme.Dpi(18)
                    Dim who = If(_r.Totals.DiscountType = DiscountType.Pwd, "PWD", "Senior")
                    TextRenderer.DrawText(g, $"{who} ID {_r.DiscountIdNumber}", Theme.CaptionSemibold, New Rectangle(0, iy, Width, Theme.Dpi(18)), Theme.TextPrimary, flags)
                    TextRenderer.DrawText(g, _r.DiscountCustomerName, Theme.Caption, New Rectangle(0, iy + Theme.Dpi(20), Width, Theme.Dpi(18)), Theme.TextMuted, flags)
                End If

                TextRenderer.DrawText(g, "Print the receipt, or go to the next customer.", Theme.Caption,
                    New Rectangle(0, Height - Theme.Dpi(22), Width, Theme.Dpi(18)), Theme.TextMuted, flags)
            End Sub
        End Class

    End Class

End Namespace
