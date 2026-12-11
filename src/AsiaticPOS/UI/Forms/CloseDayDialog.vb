Imports System.Threading.Tasks
Imports AsiaticPOS.Data
Imports AsiaticPOS.Models
Imports AsiaticPOS.Services
Imports AsiaticPOS.UI.Theming

Namespace UI.Forms

    ''' <summary>
    ''' Close day / Z reading (plan.md section 6). Pick an open business date
    ''' (today first), see its totals, read what closing means, type your admin
    ''' password (plan.md UI rule 7) and close. Runs DayCloseService. Returns OK with Result.
    ''' </summary>
    Public NotInheritable Class CloseDayDialog
        Inherits DialogBase

        Private Const BodyW As Integer = 500

        Private NotInheritable Class DayItem
            Public ReadOnly Day As DateTime
            Public Sub New(d As DateTime)
                Day = d
            End Sub
            Public Overrides Function ToString() As String
                Dim prefix = If(Day = DateTime.Today, "Today · ", If(Day = DateTime.Today.AddDays(-1), "Yesterday · ", ""))
                Return prefix & Day.ToString("ddd, MMM d, yyyy")
            End Function
        End Class

        Private ReadOnly _day As New SelectBox() With {.Placeholder = "Choose a day"}
        Private ReadOnly _figures As New FigureStrip()
        Private ReadOnly _password As New InputBox() With {.Glyph = ChrW(&HE72E), .IsPassword = True, .Placeholder = "Your admin password"}
        Private ReadOnly _error As New Label()
        Private ReadOnly _close As RoundedButton
        Private _reading As DayReading
        Private _busy As Boolean
        Private _token As Integer

        Public ReadOnly Property Result As DayCloseResult

        Public Sub New(openDays As List(Of DateTime))
            DialogTitle = "Close day"
            DialogSubtitle = "Z reading · once per business date"

            Dim cap1 = Caption("Business date", 0)
            _day.SetItems(openDays.Select(Function(d) CObj(New DayItem(d))))
            _day.SetBounds(0, Theme.Dpi(22), Theme.Dpi(BodyW), Theme.Dpi(46))
            _figures.SetBounds(0, Theme.Dpi(82), Theme.Dpi(BodyW), Theme.Dpi(96))
            Dim warn As New WarnStrip("After closing: no more sales or voids for this date, and the Z reading can't be undone. " &
                                      "Count the cash drawer against the cash total first.")
            warn.SetBounds(0, Theme.Dpi(190), Theme.Dpi(BodyW), Theme.Dpi(58))
            Dim cap2 = Caption("Confirm with your password", 262)
            _password.SetBounds(0, Theme.Dpi(284), Theme.Dpi(BodyW), Theme.Dpi(46))
            _error.Font = Theme.CaptionSemibold
            _error.ForeColor = Theme.DangerFg
            _error.BackColor = Theme.Surface
            _error.AutoEllipsis = True
            _error.SetBounds(2, Theme.Dpi(336), Theme.Dpi(BodyW), Theme.Dpi(20))
            Body.Controls.AddRange(New Control() {cap1, _day, _figures, warn, cap2, _password, _error})

            AddHandler _day.SelectedIndexChanged, Sub() LoadFigures()
            AddHandler _password.TextChanged, Sub()
                                                   _password.HasError = False
                                                   _error.Text = ""
                                               End Sub

            Dim cancel = AddFooterButton("Cancel", ButtonKind.Secondary)
            _close = AddFooterButton("Close day", ButtonKind.Danger, ChrW(&HE72E))
            AddHandler cancel.Click, Sub() If Not _busy Then DialogResult = DialogResult.Cancel
            AddHandler _close.Click, AddressOf OnClose
            AcceptButton = _close
            CancelButton = cancel

            ClientSize = New Size(Theme.Dpi(BodyW + PadX * 2), Theme.Dpi(HeaderH + FooterH + 364))
            If openDays.Count > 0 Then _day.SelectedIndex = 0
        End Sub

        Private Shared Function Caption(text As String, y As Integer) As Label
            Return New Label() With {.Text = text, .Font = Theme.CaptionSemibold, .ForeColor = Theme.TextPrimary,
                                     .BackColor = Theme.Surface, .AutoSize = True, .Location = New Point(Theme.Dpi(2), Theme.Dpi(y))}
        End Function

        Protected Overrides Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            _password.FocusInput()
        End Sub

        Private Function SelectedDay() As DateTime?
            Dim it = TryCast(_day.SelectedItem, DayItem)
            Return If(it Is Nothing, CType(Nothing, DateTime?), it.Day)
        End Function

        Private Async Sub LoadFigures()
            Dim d = SelectedDay()
            _reading = Nothing
            _figures.SetReading(Nothing)
            If Not d.HasValue Then Return
            Dim token = Threading.Interlocked.Increment(_token)
            Try
                Dim x = Await Task.Run(Function() ReportRepo.Reading(d.Value))
                If IsDisposed OrElse token <> _token Then Return
                _reading = x
                _figures.SetReading(x)
            Catch ex As Exception
                If token = _token Then _error.Text = Db.FriendlyMessage(ex)
            End Try
        End Sub

        Private Sub OnClose(sender As Object, e As EventArgs)
            If _busy Then Return
            Dim d = SelectedDay()
            If Not d.HasValue Then
                _error.Text = "Choose the day to close."
                Return
            End If
            Dim user = Session.CurrentUser
            If _password.Text.Length = 0 Then
                _error.Text = "Type your password to close the day."
                _password.HasError = True
                _password.FocusInput()
                Return
            End If
            If Not AuthService.CheckPassword(user.Username, _password.Text) Then
                _error.Text = "That password is not correct."
                _password.HasError = True
                _password.Text = ""
                _password.FocusInput()
                Return
            End If

            _busy = True
            _close.Enabled = False
            _close.Text = "Closing…"
            UseWaitCursor = True
            Dim res = DayCloseService.Close(d.Value, user)
            UseWaitCursor = False
            _busy = False
            _close.Enabled = True
            _close.Text = "Close day"
            If Not res.Success Then
                _error.Text = res.ErrorMessage
                Return
            End If
            _Result = res
            DialogResult = DialogResult.OK
        End Sub

        Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
            If _busy Then e.Cancel = True
            MyBase.OnFormClosing(e)
        End Sub

        ' =======================================================================
        ''' <summary>Net sales, receipts, voids and the cash / GCash split for the chosen day.</summary>
        Private NotInheritable Class FigureStrip
            Inherits Control

            Private _x As DayReading

            Public Sub New()
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                SetStyle(ControlStyles.Selectable, False)
                BackColor = Theme.Surface
            End Sub

            Public Sub SetReading(x As DayReading)
                _x = x
                Invalidate()
            End Sub

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g = e.Graphics
                g.Clear(BackColor)
                Theme.HighQuality(g)
                Using path = Theme.RoundedRect(New RectangleF(0.5F, 0.5F, Width - 1.0F, Height - 1.0F), Theme.Dpi(12)), b As New SolidBrush(Theme.Tint)
                    g.FillPath(b, path)
                End Using
                Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix
                If _x Is Nothing Then
                    TextRenderer.DrawText(g, "Loading the day's totals…", Theme.Caption, ClientRectangle, Theme.TextMuted,
                        flags Or TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
                    Return
                End If
                Dim cells = {
                    ("NET SALES", PricingService.Peso(_x.NetSales)),
                    ("RECEIPTS", _x.TransactionCount.ToString()),
                    ("VOIDS", $"{_x.VoidCount} · {PricingService.Peso(_x.VoidTotal)}")}
                Dim cw = Width \ 3
                For i = 0 To 2
                    Dim x0 = i * cw + Theme.Dpi(16)
                    TextRenderer.DrawText(g, cells(i).Item1, Theme.CaptionSemibold, New Rectangle(x0, Theme.Dpi(14), cw - Theme.Dpi(20), Theme.Dpi(16)), Theme.TextMuted, flags)
                    TextRenderer.DrawText(g, cells(i).Item2, If(i = 0, Theme.SectionTitle, Theme.BodySemibold),
                        New Rectangle(x0, Theme.Dpi(32), cw - Theme.Dpi(20), Theme.Dpi(24)), Theme.TextPrimary, flags)
                Next
                Dim line = $"Cash {PricingService.Peso(_x.CashTotal)} ({_x.CashCount})   ·   GCash {PricingService.Peso(_x.GCashTotal)} ({_x.GCashCount})" &
                           If(_x.FirstReceipt.Length > 0, $"   ·   {_x.FirstReceipt} – {_x.LastReceipt}", "")
                TextRenderer.DrawText(g, line, Theme.Caption, New Rectangle(Theme.Dpi(16), Theme.Dpi(66), Width - Theme.Dpi(32), Theme.Dpi(18)), Theme.TextMuted, flags)
            End Sub
        End Class

        Private NotInheritable Class WarnStrip
            Inherits Control

            Public Sub New(text As String)
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                SetStyle(ControlStyles.Selectable, False)
                Me.Text = text
                BackColor = Theme.Surface
            End Sub

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g = e.Graphics
                g.Clear(BackColor)
                Theme.HighQuality(g)
                Using path = Theme.RoundedRect(New RectangleF(0.5F, 0.5F, Width - 1.0F, Height - 1.0F), Theme.Dpi(10)), b As New SolidBrush(Theme.WarningBg)
                    g.FillPath(b, path)
                End Using
                TextRenderer.DrawText(g, ChrW(&HE7BA), Theme.IconFont(12.0F), New Rectangle(Theme.Dpi(12), 0, Theme.Dpi(26), Height), Theme.WarningFg,
                    TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                TextRenderer.DrawText(g, Text, Theme.Caption, New Rectangle(Theme.Dpi(48), Theme.Dpi(8), Width - Theme.Dpi(60), Height - Theme.Dpi(16)), Theme.WarningFg,
                    TextFormatFlags.VerticalCenter Or TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding)
            End Sub
        End Class

    End Class

End Namespace
