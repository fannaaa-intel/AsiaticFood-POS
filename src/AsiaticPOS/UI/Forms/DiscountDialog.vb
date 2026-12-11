Imports System.Globalization
Imports AsiaticPOS.Models
Imports AsiaticPOS.Services
Imports AsiaticPOS.UI.Theming

Namespace UI.Forms

    ''' <summary>
    ''' Discount for the whole order (plan.md section 6):
    '''   Senior citizen / PWD - ID number and name required; VAT is removed, then 20% off.
    '''   Manual - pesos or percent; a cashier needs an admin to approve it.
    ''' Shows the new total live. Returns OK with Result set (NoDiscount when removed).
    ''' </summary>
    Public NotInheritable Class DiscountDialog
        Inherits DialogBase

        Private Const BodyW As Integer = 460

        Private ReadOnly _preview As Func(Of DiscountInput, SaleTotals)
        Private ReadOnly _kind As New SegmentedControl()
        Private ReadOnly _idPanel As New Panel()
        Private ReadOnly _idNumber As New InputBox() With {.Glyph = ChrW(&HE8D4), .Placeholder = "ID number", .MaxLength = CheckoutService.MaxIdNumberLength}
        Private ReadOnly _name As New InputBox() With {.Glyph = ChrW(&HE77B), .Placeholder = "Name on the ID", .MaxLength = CheckoutService.MaxCustomerNameLength}
        Private ReadOnly _manualPanel As New Panel()
        Private ReadOnly _unit As New SegmentedControl()
        Private ReadOnly _amount As New InputBox() With {.Prefix = "₱", .Numeric = NumericKind.Money, .Placeholder = "0.00", .MaxLength = 10}
        Private ReadOnly _note As New Label()
        Private ReadOnly _summary As New SummaryStrip()
        Private ReadOnly _error As New Label()
        Private ReadOnly _apply As RoundedButton

        ''' <summary>The chosen discount (after OK).</summary>
        Public ReadOnly Property Result As DiscountInput = DiscountInput.NoDiscount

        Public Sub New(current As DiscountInput, preview As Func(Of DiscountInput, SaleTotals))
            _preview = preview
            DialogTitle = "Discount"
            DialogSubtitle = "Applies to the whole order."

            _kind.AddOption("Senior citizen", ChrW(&HE716))
            _kind.AddOption("PWD", ChrW(&HE7F8))
            _kind.AddOption("Manual", ChrW(&HE8EF))
            _kind.SetBounds(0, 0, Theme.Dpi(BodyW), Theme.Dpi(48))

            ' Senior / PWD fields
            _idPanel.BackColor = Theme.Surface
            _idPanel.SetBounds(0, Theme.Dpi(64), Theme.Dpi(BodyW), Theme.Dpi(160))
            AddCaption(_idPanel, "ID number", 0)
            _idNumber.SetBounds(0, Theme.Dpi(22), Theme.Dpi(BodyW), Theme.Dpi(46))
            AddCaption(_idPanel, "Customer name", 80)
            _name.SetBounds(0, Theme.Dpi(102), Theme.Dpi(BodyW), Theme.Dpi(46))
            _idPanel.Controls.AddRange(New Control() {_idNumber, _name})

            ' Manual fields
            _manualPanel.BackColor = Theme.Surface
            _manualPanel.SetBounds(0, Theme.Dpi(64), Theme.Dpi(BodyW), Theme.Dpi(160))
            _unit.AddOption("Pesos (₱)")
            _unit.AddOption("Percent (%)")
            _unit.Height = Theme.Dpi(44)
            AddCaption(_manualPanel, "Discount", 0)
            _unit.SetBounds(0, Theme.Dpi(22), Theme.Dpi(210), Theme.Dpi(46))
            _amount.SetBounds(Theme.Dpi(222), Theme.Dpi(22), Theme.Dpi(BodyW - 222), Theme.Dpi(46))
            _note.Font = Theme.Caption
            _note.ForeColor = Theme.TextMuted
            _note.BackColor = Theme.Surface
            _note.SetBounds(2, Theme.Dpi(80), Theme.Dpi(BodyW), Theme.Dpi(40))
            _manualPanel.Controls.AddRange(New Control() {_unit, _amount, _note})

            _summary.SetBounds(0, Theme.Dpi(232), Theme.Dpi(BodyW), Theme.Dpi(64))
            _error.Font = Theme.CaptionSemibold
            _error.ForeColor = Theme.DangerFg
            _error.BackColor = Theme.Surface
            _error.AutoEllipsis = True
            _error.SetBounds(2, Theme.Dpi(304), Theme.Dpi(BodyW), Theme.Dpi(20))
            Body.Controls.AddRange(New Control() {_kind, _idPanel, _manualPanel, _summary, _error})

            ' Current values
            If current IsNot Nothing Then
                _idNumber.Text = current.IdNumber
                _name.Text = current.CustomerName
                Select Case current.Type
                    Case DiscountType.Pwd : _kind.SelectedIndex = 1
                    Case DiscountType.Manual
                        _kind.SelectedIndex = 2
                        If current.ManualPercent > 0D Then
                            _unit.SelectedIndex = 1
                            _amount.Text = current.ManualPercent.ToString("0.##", CultureInfo.InvariantCulture)
                        Else
                            _amount.Text = current.ManualAmount.ToString("0.00", CultureInfo.InvariantCulture)
                        End If
                End Select
            End If

            AddHandler _kind.SelectionChanged, Sub() OnKindChanged(True)
            AddHandler _unit.SelectionChanged, Sub()
                                                   SyncUnit()
                                                   Refresh2()
                                               End Sub
            SyncUnit()
            For Each box In {_idNumber, _name, _amount}
                AddHandler box.TextChanged, Sub(s, e)
                                                DirectCast(s, InputBox).HasError = False
                                                Refresh2()
                                            End Sub
            Next

            ' Footer
            Dim hasCurrent = current IsNot Nothing AndAlso current.Type <> DiscountType.None
            If hasCurrent Then
                Dim remove = AddFooterButton("Remove discount", ButtonKind.Secondary, ChrW(&HE74D))
                AddHandler remove.Click, Sub()
                                             _Result = DiscountInput.NoDiscount
                                             DialogResult = DialogResult.OK
                                         End Sub
            End If
            Dim cancel = AddFooterButton("Cancel", ButtonKind.Secondary)
            _apply = AddFooterButton("Apply", ButtonKind.Primary, ChrW(&HE73E))
            AddHandler cancel.Click, Sub() DialogResult = DialogResult.Cancel
            AddHandler _apply.Click, AddressOf OnApply
            AcceptButton = _apply
            CancelButton = cancel

            ClientSize = New Size(Theme.Dpi(BodyW + PadX * 2), Theme.Dpi(HeaderH + FooterH + 330))
            OnKindChanged(False)
        End Sub

        Private Shared Sub AddCaption(host As Control, text As String, y As Integer)
            host.Controls.Add(New Label() With {
                .Text = text, .Font = Theme.CaptionSemibold, .ForeColor = Theme.TextPrimary,
                .BackColor = Theme.Surface, .AutoSize = True, .Location = New Point(Theme.Dpi(2), Theme.Dpi(y))})
        End Sub

        Private Sub SyncUnit()
            _amount.Prefix = If(_unit.SelectedIndex = 1, "%", "₱")
            _amount.Placeholder = If(_unit.SelectedIndex = 1, "0", "0.00")
            _amount.Invalidate()
        End Sub

        Private ReadOnly Property IsManual As Boolean
            Get
                Return _kind.SelectedIndex = 2
            End Get
        End Property

        Private Sub OnKindChanged(focus As Boolean)
            _idPanel.Visible = Not IsManual
            _manualPanel.Visible = IsManual
            _note.Text = If(Session.IsAdmin,
                            "Manual discounts are recorded under your admin account.",
                            "A manual discount needs an admin's username and password.")
            _apply.Text = If(IsManual AndAlso Not Session.IsAdmin, "Ask admin", "Apply")
            _apply.Glyph = If(IsManual AndAlso Not Session.IsAdmin, ChrW(&HE83D), ChrW(&HE73E))
            _apply.Width = Math.Max(Theme.Dpi(110), _apply.PreferredWidth())
            PerformLayout()
            _error.Text = ""
            Refresh2()
            If focus Then
                If IsManual Then _amount.FocusInput() Else _idNumber.FocusInput()
            End If
        End Sub

        Protected Overrides Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            If IsManual Then _amount.FocusInput() Else _idNumber.FocusInput()
        End Sub

        ''' <summary>The discount as currently typed (not validated).</summary>
        Private Function Current() As DiscountInput
            If IsManual Then
                Dim v As Decimal
                Decimal.TryParse(_amount.Text, NumberStyles.Number, CultureInfo.InvariantCulture, v)
                Return If(_unit.SelectedIndex = 1,
                          New DiscountInput With {.Type = DiscountType.Manual, .ManualPercent = v},
                          New DiscountInput With {.Type = DiscountType.Manual, .ManualAmount = v})
            End If
            Return New DiscountInput With {
                .Type = If(_kind.SelectedIndex = 1, DiscountType.Pwd, DiscountType.Senior),
                .IdNumber = _idNumber.Text.Trim(), .CustomerName = _name.Text.Trim()}
        End Function

        Private Sub Refresh2()
            _error.Text = ""
            Dim d = Current()
            Dim before = _preview(DiscountInput.NoDiscount)
            Dim after = _preview(d)
            _summary.SetValues(before.Total, after.Total, after.DiscountAmount, If(d.IsSeniorOrPwd, after.LessVat, 0D))
        End Sub

        Private Sub OnApply(sender As Object, e As EventArgs)
            Dim d = Current()
            Dim subtotal = _preview(DiscountInput.NoDiscount).Subtotal
            Dim problem = CheckoutService.ValidateDiscount(d)
            If problem.Length = 0 AndAlso d.Type = DiscountType.Manual Then
                If d.ManualPercent > 100D Then problem = "Percent must be 100 or less."
                If d.ManualPercent = 0D AndAlso d.ManualAmount > subtotal Then problem = $"The discount is more than the order ({PricingService.Peso(subtotal)})."
            End If
            If problem.Length > 0 Then
                _error.Text = problem
                If d.IsSeniorOrPwd Then
                    If d.IdNumber.Length = 0 Then
                        _idNumber.HasError = True : _idNumber.FocusInput()
                    ElseIf d.CustomerName.Length = 0 Then
                        _name.HasError = True : _name.FocusInput()
                    End If
                Else
                    _amount.HasError = True : _amount.FocusInput()
                End If
                Return
            End If

            If d.Type = DiscountType.Manual Then
                If Session.IsAdmin Then
                    d.ApprovedByUserId = Session.CurrentUser.UserId
                Else
                    Dim t = _preview(d)
                    Dim admin = AdminApprovalDialog.Ask(Me, "Approve discount",
                        $"Manual discount of {PricingService.Peso(t.DiscountAmount)} on a {PricingService.Peso(t.Subtotal)} order.")
                    If admin Is Nothing Then
                        _error.Text = "Not approved. The discount was not applied."
                        Return
                    End If
                    d.ApprovedByUserId = admin.UserId
                End If
            End If
            _Result = d
            DialogResult = DialogResult.OK
        End Sub

        ''' <summary>Opens the dialog; returns the new discount, or Nothing when cancelled.</summary>
        Public Shared Function Ask(owner As Form, current As DiscountInput, preview As Func(Of DiscountInput, SaleTotals)) As DiscountInput
            Using d As New DiscountDialog(current, preview)
                Return If(d.ShowModal(owner) = DialogResult.OK, d.Result, Nothing)
            End Using
        End Function

        ' =======================================================================
        ''' <summary>"Total ₱155.00 → ₱110.71" with what the customer saves.</summary>
        Private NotInheritable Class SummaryStrip
            Inherits Control

            Private _before, _after, _discount, _lessVat As Decimal

            Public Sub New()
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                SetStyle(ControlStyles.Selectable, False)
                BackColor = Theme.Surface
            End Sub

            Public Sub SetValues(before As Decimal, after As Decimal, discount As Decimal, lessVat As Decimal)
                _before = before : _after = after : _discount = discount : _lessVat = lessVat
                Invalidate()
            End Sub

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g = e.Graphics
                g.Clear(BackColor)
                Theme.HighQuality(g)
                Using path = Theme.RoundedRect(New RectangleF(0.5F, 0.5F, Width - 1.0F, Height - 1.0F), Theme.Dpi(12)),
                      b As New SolidBrush(Theme.JadeSoft)
                    g.FillPath(b, path)
                End Using
                Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix
                Dim pad = Theme.Dpi(16)
                Dim saves = _before - _after
                Using f As New Font(Theme.FontNameSemibold, 17.0F)
                    Dim txt = PricingService.Peso(_after)
                    Dim w = TextRenderer.MeasureText(g, txt, f, Size, flags).Width
                    TextRenderer.DrawText(g, txt, f, New Point(Width - pad - w, (Height - f.Height) \ 2), Theme.Jade, flags)
                    Dim textW = Width - pad * 2 - w - Theme.Dpi(12)
                    TextRenderer.DrawText(g, If(saves > 0D, $"New total  (was {PricingService.Peso(_before)})", "New total"), Theme.Caption,
                        New Rectangle(pad, Theme.Dpi(12), textW, Theme.Dpi(18)), Theme.Jade, flags Or TextFormatFlags.EndEllipsis)
                    Dim line = If(saves > 0D,
                                  If(_lessVat > 0D,
                                     $"Less VAT {PricingService.Peso(_lessVat)}, then 20% off {PricingService.Peso(_discount)}",
                                     $"Customer saves {PricingService.Peso(saves)}"),
                                  "Enter the discount details.")
                    TextRenderer.DrawText(g, line, Theme.Caption, New Rectangle(pad, Theme.Dpi(34), textW, Theme.Dpi(18)), Theme.TextMuted, flags Or TextFormatFlags.EndEllipsis)
                End Using
            End Sub
        End Class

    End Class

End Namespace
