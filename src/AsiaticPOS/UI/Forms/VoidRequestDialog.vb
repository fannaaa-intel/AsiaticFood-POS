Imports AsiaticPOS.Models
Imports AsiaticPOS.Services
Imports AsiaticPOS.UI.Theming

Namespace UI.Forms

    ''' <summary>
    ''' Request void (plan.md section 6, LOCKED flow): full void only. The
    ''' cashier picks a reason (Wrong item, Wrong quantity, Customer cancelled,
    ''' Wrong payment, Other + notes), then the admin approval dialog opens on
    ''' the same screen. An admin voiding their own sale still types their
    ''' password. On approval VoidService runs the void as one transaction.
    ''' Returns OK with Result set.
    ''' </summary>
    Public NotInheritable Class VoidRequestDialog
        Inherits DialogBase

        Private Const BodyW As Integer = 520

        Private ReadOnly _detail As SaleDetail
        Private ReadOnly _reasons As New ReasonPicker()
        Private ReadOnly _notes As New InputBox() With {.Glyph = ChrW(&HE70F), .Placeholder = "Notes (required for Other)", .MaxLength = VoidService.MaxNotesLength}
        Private ReadOnly _error As New Label()
        Private ReadOnly _submit As RoundedButton
        Private _busy As Boolean

        Public ReadOnly Property Result As VoidResult

        Public Sub New(detail As SaleDetail)
            _detail = detail
            Dim r = detail.Receipt
            DialogTitle = "Void " & r.ReceiptNo
            DialogSubtitle = $"Full void · {PricingService.Peso(r.Totals.Total)} · {r.Totals.PieceCount} pc{If(r.Totals.PieceCount = 1, "", "s")} · {r.SaleDate:h:mm tt}"

            Dim info As New NoteStrip("The whole sale is cancelled and every item goes back to stock. " &
                                      "The receipt number stays. Ring up the correct sale as a new receipt.")
            info.SetBounds(0, 0, Theme.Dpi(BodyW), Theme.Dpi(58))
            Dim cap As New Label() With {.Text = "Reason", .Font = Theme.CaptionSemibold, .ForeColor = Theme.TextPrimary,
                                         .BackColor = Theme.Surface, .AutoSize = True, .Location = New Point(Theme.Dpi(2), Theme.Dpi(74))}
            _reasons.SetBounds(0, Theme.Dpi(96), Theme.Dpi(BodyW), Theme.Dpi(96))
            _notes.SetBounds(0, Theme.Dpi(204), Theme.Dpi(BodyW), Theme.Dpi(46))
            _error.Font = Theme.CaptionSemibold
            _error.ForeColor = Theme.DangerFg
            _error.BackColor = Theme.Surface
            _error.AutoEllipsis = True
            _error.SetBounds(2, Theme.Dpi(258), Theme.Dpi(BodyW), Theme.Dpi(20))
            Body.Controls.AddRange(New Control() {info, cap, _reasons, _notes, _error})

            AddHandler _reasons.SelectionChanged, Sub()
                                                      _error.Text = ""
                                                      _notes.Placeholder = If(_reasons.Selected = VoidService.OtherReason, "What happened? (required)", "Notes (optional)")
                                                      If _reasons.Selected = VoidService.OtherReason Then _notes.FocusInput()
                                                  End Sub
            AddHandler _notes.TextChanged, Sub()
                                                _notes.HasError = False
                                                _error.Text = ""
                                            End Sub

            Dim cancel = AddFooterButton("Cancel", ButtonKind.Secondary)
            _submit = AddFooterButton("Request void", ButtonKind.Danger, ChrW(&HE711))
            AddHandler cancel.Click, Sub() If Not _busy Then DialogResult = DialogResult.Cancel
            AddHandler _submit.Click, AddressOf OnSubmit
            CancelButton = cancel

            ClientSize = New Size(Theme.Dpi(BodyW + PadX * 2), Theme.Dpi(HeaderH + FooterH + 286))
        End Sub

        Protected Overrides Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            _reasons.Focus()
        End Sub

        Private Sub OnSubmit(sender As Object, e As EventArgs)
            If _busy Then Return
            Dim problem = VoidService.ValidateReason(_reasons.Selected, _notes.Text)
            If problem.Length > 0 Then
                _error.Text = problem
                If _reasons.Selected.Length > 0 Then
                    _notes.HasError = True
                    _notes.FocusInput()
                Else
                    _reasons.Focus()
                End If
                Return
            End If

            ' Supervisor override on the same screen. An admin re-enters their own password.
            Dim me2 = Session.CurrentUser
            Dim r = _detail.Receipt
            Dim admin = AdminApprovalDialog.Ask(Me, "Approve void",
                $"Void {r.ReceiptNo} ({PricingService.Peso(r.Totals.Total)}) · {_reasons.Selected}",
                "Approve void", If(me2.Role = UserRole.Admin, me2.Username, ""))
            If admin Is Nothing Then
                _error.Text = "Not approved. The sale was not voided."
                Return
            End If

            _busy = True
            _submit.Enabled = False
            _submit.Text = "Voiding…"
            UseWaitCursor = True
            Dim res = VoidService.Void(_detail.Receipt.SaleId, _reasons.Selected, _notes.Text, me2, admin)
            UseWaitCursor = False
            _busy = False
            _submit.Enabled = True
            _submit.Text = "Request void"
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
        ''' <summary>Danger-tinted note with an info icon.</summary>
        Private NotInheritable Class NoteStrip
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
                Using path = Theme.RoundedRect(New RectangleF(0.5F, 0.5F, Width - 1.0F, Height - 1.0F), Theme.Dpi(10)),
                      b As New SolidBrush(Theme.DangerBg)
                    g.FillPath(b, path)
                End Using
                TextRenderer.DrawText(g, ChrW(&HE946), Theme.IconFont(12.0F), New Rectangle(Theme.Dpi(12), 0, Theme.Dpi(26), Height), Theme.DangerFg,
                    TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                TextRenderer.DrawText(g, Text, Theme.Caption, New Rectangle(Theme.Dpi(48), Theme.Dpi(8), Width - Theme.Dpi(60), Height - Theme.Dpi(16)), Theme.DangerFg,
                    TextFormatFlags.VerticalCenter Or TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding)
            End Sub
        End Class

        ''' <summary>Reason tiles in a 3 + 2 grid; none chosen at first. Arrow keys move, click picks.</summary>
        Private NotInheritable Class ReasonPicker
            Inherits Control

            Private _selected As Integer = -1
            Private _hover As Integer = -1
            Private _focusIndex As Integer

            Public Event SelectionChanged As EventHandler

            Public Sub New()
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw Or ControlStyles.Selectable, True)
                TabStop = True
                Cursor = Cursors.Hand
                BackColor = Theme.Surface
            End Sub

            Public ReadOnly Property Selected As String
                Get
                    Return If(_selected >= 0, VoidService.Reasons(_selected), "")
                End Get
            End Property

            Private Function TileRect(i As Integer) As Rectangle
                Dim gap = Theme.Dpi(10)
                Dim h = (Height - gap) \ 2
                Dim w = (Width - gap * 2) \ 3
                Return New Rectangle((i Mod 3) * (w + gap), (i \ 3) * (h + gap), w, h)
            End Function

            Private Sub Pick(i As Integer)
                If i < 0 OrElse i >= VoidService.Reasons.Length Then Return
                _focusIndex = i
                If i = _selected Then Invalidate() : Return
                _selected = i
                Invalidate()
                RaiseEvent SelectionChanged(Me, EventArgs.Empty)
            End Sub

            Private Function HitTest(p As Point) As Integer
                For i = 0 To VoidService.Reasons.Length - 1
                    If TileRect(i).Contains(p) Then Return i
                Next
                Return -1
            End Function

            Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
                MyBase.OnMouseMove(e)
                Dim i = HitTest(e.Location)
                If i <> _hover Then _hover = i : Invalidate()
            End Sub

            Protected Overrides Sub OnMouseLeave(e As EventArgs)
                MyBase.OnMouseLeave(e)
                _hover = -1
                Invalidate()
            End Sub

            Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
                MyBase.OnMouseDown(e)
                Focus()
                Pick(HitTest(e.Location))
            End Sub

            Protected Overrides Function IsInputKey(keyData As Keys) As Boolean
                Select Case keyData
                    Case Keys.Left, Keys.Right, Keys.Up, Keys.Down : Return True
                End Select
                Return MyBase.IsInputKey(keyData)
            End Function

            Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
                MyBase.OnKeyDown(e)
                Dim n = VoidService.Reasons.Length
                Select Case e.KeyCode
                    Case Keys.Right : Pick(Math.Min(n - 1, If(_selected < 0, 0, _selected + 1)))
                    Case Keys.Left : Pick(Math.Max(0, _selected - 1))
                    Case Keys.Down : Pick(Math.Min(n - 1, If(_selected < 0, 0, _selected + 3)))
                    Case Keys.Up : Pick(Math.Max(0, _selected - 3))
                    Case Keys.Space : Pick(Math.Max(0, _focusIndex))
                End Select
            End Sub

            Protected Overrides Sub OnGotFocus(e As EventArgs)
                MyBase.OnGotFocus(e)
                Invalidate()
            End Sub

            Protected Overrides Sub OnLostFocus(e As EventArgs)
                MyBase.OnLostFocus(e)
                Invalidate()
            End Sub

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g = e.Graphics
                g.Clear(BackColor)
                Theme.HighQuality(g)
                For i = 0 To VoidService.Reasons.Length - 1
                    Dim r = TileRect(i)
                    Dim sel = i = _selected
                    Dim rf As New RectangleF(r.X + 0.5F, r.Y + 0.5F, r.Width - 1.0F, r.Height - 1.0F)
                    Dim border = If(sel, Theme.DangerFg, If(i = _hover, Theme.Accent, Theme.Border))
                    If Focused AndAlso ShowFocusCues AndAlso Not sel AndAlso i = _focusIndex AndAlso _selected < 0 Then border = Theme.Jade
                    Using path = Theme.RoundedRect(rf, Theme.Dpi(10)),
                          b As New SolidBrush(If(sel, Theme.DangerBg, If(i = _hover, Theme.Tint, Theme.Surface))),
                          p As New Pen(border, If(sel, 1.5F, 1.0F))
                        g.FillPath(b, path)
                        g.DrawPath(p, path)
                    End Using
                    If sel Then
                        TextRenderer.DrawText(g, ChrW(&HE73E), Theme.IconFont(8.0F), New Rectangle(r.X + Theme.Dpi(10), r.Y, Theme.Dpi(16), r.Height), Theme.DangerFg,
                            TextFormatFlags.VerticalCenter Or TextFormatFlags.HorizontalCenter Or TextFormatFlags.NoPadding)
                    End If
                    TextRenderer.DrawText(g, VoidService.Reasons(i), Theme.BodySemibold, New Rectangle(r.X + Theme.Dpi(30), r.Y, r.Width - Theme.Dpi(36), r.Height),
                        If(sel, Theme.DangerFg, Theme.TextPrimary),
                        TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding)
                Next
            End Sub
        End Class

    End Class

End Namespace
