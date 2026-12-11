Imports System.Globalization
Imports System.Threading.Tasks
Imports AsiaticPOS.Models
Imports AsiaticPOS.Services
Imports AsiaticPOS.UI.Theming

Namespace UI.Forms

    ''' <summary>
    ''' Payment (plan.md screen 5): amount due, Cash / GCash toggle.
    '''   Cash  - amount received, quick buttons ₱100 / ₱500 / ₱1000 / Exact,
    '''           live change; less than the total is blocked.
    '''   GCash - reference number required.
    ''' Confirm runs the checkout (given by the caller) while the dialog shows
    ''' "Saving…"; errors stay inline. Returns OK with Outcome set, or Abort when
    ''' the order must be refreshed (stock / price changed).
    ''' </summary>
    Public NotInheritable Class PaymentDialog
        Inherits DialogBase

        Private Const BodyW As Integer = 500

        Private ReadOnly _total As Decimal
        Private ReadOnly _process As Func(Of PaymentInput, CheckoutResult)
        Private ReadOnly _due As New DueStrip()
        Private ReadOnly _method As New SegmentedControl()
        Private ReadOnly _cashPanel As New Panel()
        Private ReadOnly _tendered As New InputBox() With {.Prefix = "₱", .Numeric = NumericKind.Money, .Placeholder = "0.00", .MaxLength = 10}
        Private ReadOnly _quick As New List(Of RoundedButton)
        Private ReadOnly _change As New ChangeStrip()
        Private ReadOnly _gcashPanel As New Panel()
        Private ReadOnly _reference As New InputBox() With {.Glyph = ChrW(&HE8C7), .Placeholder = "e.g. 1009 876 543 210", .MaxLength = CheckoutService.MaxReferenceLength}
        Private ReadOnly _gcashNote As New Label()
        Private ReadOnly _error As New Label()
        Private ReadOnly _confirm As RoundedButton
        Private ReadOnly _cancel As RoundedButton
        Private _busy As Boolean

        ''' <summary>The checkout result (after OK, or Abort when a refresh is needed).</summary>
        Public ReadOnly Property Outcome As CheckoutResult

        Public Sub New(totals As SaleTotals, process As Func(Of PaymentInput, CheckoutResult))
            _total = totals.Total
            _process = process
            DialogTitle = "Payment"
            DialogSubtitle = $"{totals.ItemCount} item{If(totals.ItemCount = 1, "", "s")} · {totals.PieceCount} pc{If(totals.PieceCount = 1, "", "s")}" &
                             If(totals.DiscountLabel.Length > 0, $" · {totals.DiscountLabel} discount", "")

            _due.SetValues(_total, totals.DiscountAmount, totals.DiscountLabel)
            _due.SetBounds(0, 0, Theme.Dpi(BodyW), Theme.Dpi(86))

            _method.AddOption("Cash", ChrW(&HE8C7))
            _method.AddOption("GCash", ChrW(&HE8EA))
            _method.SetBounds(0, Theme.Dpi(100), Theme.Dpi(BodyW), Theme.Dpi(48))

            ' Cash
            _cashPanel.BackColor = Theme.Surface
            _cashPanel.SetBounds(0, Theme.Dpi(162), Theme.Dpi(BodyW), Theme.Dpi(214))
            AddCaption(_cashPanel, "Cash received", 0)
            _tendered.SetBounds(0, Theme.Dpi(22), Theme.Dpi(BodyW), Theme.Dpi(50))
            _tendered.TextBox.Font = New Font(Theme.FontNameSemibold, 14.0F)
            _cashPanel.Controls.Add(_tendered)
            Dim labels = {"₱100", "₱500", "₱1000", "Exact"}
            Dim values = {100D, 500D, 1000D, _total}
            Dim gap = Theme.Dpi(10)
            Dim bw = (Theme.Dpi(BodyW) - gap * 3) \ 4
            For i = 0 To 3
                Dim value = values(i)
                Dim b As New RoundedButton(labels(i), ButtonKind.Secondary) With {.TabStop = False}
                b.SetBounds(i * (bw + gap), Theme.Dpi(84), bw, Theme.Dpi(44))
                If i = 3 Then b.Glyph = ChrW(&HE8FB)
                AddHandler b.Click, Sub()
                                        _tendered.Text = value.ToString("0.00", CultureInfo.InvariantCulture)
                                        _tendered.FocusInput()
                                        _tendered.TextBox.SelectionStart = _tendered.Text.Length
                                    End Sub
                _quick.Add(b)
                _cashPanel.Controls.Add(b)
            Next
            _change.SetBounds(0, Theme.Dpi(142), Theme.Dpi(BodyW), Theme.Dpi(66))
            _cashPanel.Controls.Add(_change)

            ' GCash
            _gcashPanel.BackColor = Theme.Surface
            _gcashPanel.SetBounds(0, Theme.Dpi(162), Theme.Dpi(BodyW), Theme.Dpi(214))
            AddCaption(_gcashPanel, "GCash reference number", 0)
            _reference.SetBounds(0, Theme.Dpi(22), Theme.Dpi(BodyW), Theme.Dpi(50))
            _gcashNote.Text = "Check the customer's GCash receipt: the amount must be " & PricingService.Peso(_total) &
                              ". Type the reference number exactly as shown."
            _gcashNote.Font = Theme.Caption
            _gcashNote.ForeColor = Theme.TextMuted
            _gcashNote.BackColor = Theme.Surface
            _gcashNote.SetBounds(2, Theme.Dpi(84), Theme.Dpi(BodyW), Theme.Dpi(40))
            _gcashPanel.Controls.AddRange(New Control() {_reference, _gcashNote})
            _gcashPanel.Visible = False

            _error.Font = Theme.CaptionSemibold
            _error.ForeColor = Theme.DangerFg
            _error.BackColor = Theme.Surface
            _error.AutoEllipsis = True
            _error.SetBounds(2, Theme.Dpi(382), Theme.Dpi(BodyW), Theme.Dpi(20))
            Body.Controls.AddRange(New Control() {_due, _method, _cashPanel, _gcashPanel, _error})

            AddHandler _method.SelectionChanged, Sub() OnMethodChanged()
            AddHandler _tendered.TextChanged, Sub()
                                                   _tendered.HasError = False
                                                   _error.Text = ""
                                                   UpdateChange()
                                               End Sub
            AddHandler _reference.TextChanged, Sub()
                                                    _reference.HasError = False
                                                    _error.Text = ""
                                                End Sub

            _cancel = AddFooterButton("Cancel", ButtonKind.Secondary)
            _confirm = AddFooterButton("Confirm payment", ButtonKind.Primary, ChrW(&HE73E))
            AddHandler _cancel.Click, Sub() If Not _busy Then DialogResult = DialogResult.Cancel
            AddHandler _confirm.Click, AddressOf OnConfirm
            AcceptButton = _confirm
            CancelButton = _cancel

            ClientSize = New Size(Theme.Dpi(BodyW + PadX * 2), Theme.Dpi(HeaderH + FooterH + 410))
            UpdateChange()
        End Sub

        Private Shared Sub AddCaption(host As Control, text As String, y As Integer)
            host.Controls.Add(New Label() With {
                .Text = text, .Font = Theme.CaptionSemibold, .ForeColor = Theme.TextPrimary,
                .BackColor = Theme.Surface, .AutoSize = True, .Location = New Point(Theme.Dpi(2), Theme.Dpi(y))})
        End Sub

        Private ReadOnly Property IsCash As Boolean
            Get
                Return _method.SelectedIndex = 0
            End Get
        End Property

        Protected Overrides Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            _tendered.FocusInput()
        End Sub

        Private Sub OnMethodChanged()
            _cashPanel.Visible = IsCash
            _gcashPanel.Visible = Not IsCash
            _error.Text = ""
            If IsCash Then _tendered.FocusInput() Else _reference.FocusInput()
        End Sub

        Private Function Tendered() As Decimal
            Dim v As Decimal
            If Decimal.TryParse(_tendered.Text, NumberStyles.Number, CultureInfo.InvariantCulture, v) Then Return v
            Return 0D
        End Function

        Private Sub UpdateChange()
            If _tendered.Text.Trim().Length = 0 Then
                _change.SetState(ChangeStrip.State.Waiting, 0D)
            ElseIf Tendered() < _total Then
                _change.SetState(ChangeStrip.State.Short, _total - Tendered())
            Else
                _change.SetState(ChangeStrip.State.Ok, Tendered() - _total)
            End If
        End Sub

        ' F12 confirms too (same key as Pay on the POS screen).
        Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
            If keyData = Keys.F12 Then
                OnConfirm(Nothing, EventArgs.Empty)
                Return True
            End If
            Return MyBase.ProcessCmdKey(msg, keyData)
        End Function

        Private Async Sub OnConfirm(sender As Object, e As EventArgs)
            If _busy Then Return
            Dim p As New PaymentInput With {
                .Method = If(IsCash, PaymentMethod.Cash, PaymentMethod.GCash),
                .AmountTendered = If(IsCash, Tendered(), _total),
                .ReferenceNo = If(IsCash, "", _reference.Text.Trim())}

            If IsCash AndAlso _tendered.Text.Trim().Length = 0 Then
                ShowError("Enter the cash received.", _tendered)
                Return
            End If
            Dim problem = CheckoutService.ValidatePayment(p, _total)
            If problem.Length > 0 Then
                ShowError(problem, If(IsCash, _tendered, _reference))
                Return
            End If

            SetBusy(True)
            Dim result As CheckoutResult
            Try
                result = Await Task.Run(Function() _process(p))
            Catch ex As Exception
                result = New CheckoutResult With {.ErrorMessage = "The sale was not saved. Please try again."}
            End Try
            If IsDisposed Then Return
            SetBusy(False)
            _Outcome = result
            If result.Success Then
                DialogResult = DialogResult.OK
            ElseIf result.NeedsReload Then
                DialogResult = DialogResult.Abort
            Else
                _error.Text = result.ErrorMessage
            End If
        End Sub

        Private Sub ShowError(message As String, box As InputBox)
            _error.Text = message
            box.HasError = True
            box.FocusInput()
            box.SelectAllText()
        End Sub

        Private Sub SetBusy(busy As Boolean)
            _busy = busy
            _confirm.Enabled = Not busy
            _cancel.Enabled = Not busy
            _method.Enabled = Not busy
            _cashPanel.Enabled = Not busy
            _gcashPanel.Enabled = Not busy
            _confirm.Text = If(busy, "Saving…", "Confirm payment")
            UseWaitCursor = busy
        End Sub

        Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
            ' Never close in the middle of saving.
            If _busy Then e.Cancel = True
            MyBase.OnFormClosing(e)
        End Sub

        ' =======================================================================
        ''' <summary>Amount due: caption, discount note and the big total.</summary>
        Private NotInheritable Class DueStrip
            Inherits Control

            Private _amount, _discount As Decimal
            Private _label As String = ""

            Public Sub New()
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                SetStyle(ControlStyles.Selectable, False)
                BackColor = Theme.Surface
            End Sub

            Public Sub SetValues(amount As Decimal, discount As Decimal, label As String)
                _amount = amount : _discount = discount : _label = If(label, "")
                Invalidate()
            End Sub

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g = e.Graphics
                g.Clear(BackColor)
                Theme.HighQuality(g)
                Using path = Theme.RoundedRect(New RectangleF(0.5F, 0.5F, Width - 1.0F, Height - 1.0F), Theme.Dpi(12)),
                      b As New SolidBrush(Theme.Tint)
                    g.FillPath(b, path)
                End Using
                Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix
                Dim pad = Theme.Dpi(18)
                TextRenderer.DrawText(g, "AMOUNT DUE", Theme.CaptionSemibold, New Point(pad, Theme.Dpi(22)), Theme.TextMuted, flags)
                Dim sub2 = If(_discount > 0D, $"{_label} discount −{PricingService.Peso(_discount)}", "VAT included")
                TextRenderer.DrawText(g, sub2, Theme.Caption, New Point(pad, Theme.Dpi(46)), If(_discount > 0D, Theme.Jade, Theme.TextMuted), flags)
                Using f As New Font(Theme.FontNameSemibold, 26.0F)
                    Dim txt = PricingService.Peso(_amount)
                    Dim w = TextRenderer.MeasureText(g, txt, f, Size, flags).Width
                    TextRenderer.DrawText(g, txt, f, New Point(Width - pad - w, (Height - f.Height) \ 2), Theme.Primary, flags)
                End Using
            End Sub
        End Class

        ''' <summary>Change to give (jade) or how much is short (red).</summary>
        Private NotInheritable Class ChangeStrip
            Inherits Control

            Public Enum State
                Waiting
                Ok
                [Short]
            End Enum

            Private _state As State = State.Waiting
            Private _value As Decimal

            Public Sub New()
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                SetStyle(ControlStyles.Selectable, False)
                BackColor = Theme.Surface
            End Sub

            Public Sub SetState(s As State, value As Decimal)
                _state = s : _value = value
                Invalidate()
            End Sub

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g = e.Graphics
                g.Clear(BackColor)
                Theme.HighQuality(g)
                Dim bg, fg As Color
                Dim caption, amount As String
                Select Case _state
                    Case State.Ok
                        bg = Theme.JadeSoft : fg = Theme.Jade
                        caption = "CHANGE" : amount = PricingService.Peso(_value)
                    Case State.Short
                        bg = Theme.DangerBg : fg = Theme.DangerFg
                        caption = "SHORT BY" : amount = PricingService.Peso(_value)
                    Case Else
                        bg = Theme.Canvas : fg = Theme.TextMuted
                        caption = "CHANGE" : amount = "—"
                End Select
                Using path = Theme.RoundedRect(New RectangleF(0.5F, 0.5F, Width - 1.0F, Height - 1.0F), Theme.Dpi(12)),
                      b As New SolidBrush(bg)
                    g.FillPath(b, path)
                End Using
                Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix Or TextFormatFlags.VerticalCenter
                Dim pad = Theme.Dpi(18)
                TextRenderer.DrawText(g, caption, Theme.CaptionSemibold, New Rectangle(pad, 0, Width \ 2, Height), fg, flags)
                Using f As New Font(Theme.FontNameSemibold, 20.0F)
                    TextRenderer.DrawText(g, amount, f, New Rectangle(Width \ 3, 0, Width - Width \ 3 - pad, Height), fg, flags Or TextFormatFlags.Right)
                End Using
            End Sub
        End Class

    End Class

End Namespace
