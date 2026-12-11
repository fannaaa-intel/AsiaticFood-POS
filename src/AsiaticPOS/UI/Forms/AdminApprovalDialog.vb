Imports AsiaticPOS.Models
Imports AsiaticPOS.Services
Imports AsiaticPOS.UI.Theming

Namespace UI.Forms

    ''' <summary>
    ''' Supervisor override (plan.md screen 8, reusable: manual discount now,
    ''' void in Phase 7). An admin types their username and password on the
    ''' cashier's screen. Cashier credentials are refused. Returns OK with
    ''' ApprovedBy set.
    ''' </summary>
    Public NotInheritable Class AdminApprovalDialog
        Inherits DialogBase

        Private Const BodyW As Integer = 420

        Private ReadOnly _username As New InputBox() With {.Glyph = ChrW(&HE77B), .Placeholder = "Admin username", .MaxLength = 50}
        Private ReadOnly _password As New InputBox() With {.Glyph = ChrW(&HE72E), .Placeholder = "Password", .IsPassword = True, .MaxLength = 100}
        Private ReadOnly _error As New Label()
        Private _tries As Integer

        ''' <summary>The admin who approved (after OK).</summary>
        Public ReadOnly Property ApprovedBy As User

        ''' <param name="what">What is being approved, e.g. "Manual discount of ₱50.00".</param>
        Public Sub New(title As String, what As String, Optional approveText As String = "Approve", Optional presetUsername As String = "")
            DialogTitle = title
            DialogSubtitle = "An admin needs to approve this."

            Dim info As New InfoStrip(what)
            info.SetBounds(0, 0, Theme.Dpi(BodyW), Theme.Dpi(52))
            Body.Controls.Add(info)

            _username.SetBounds(0, Theme.Dpi(66), Theme.Dpi(BodyW), Theme.Dpi(46))
            _password.SetBounds(0, Theme.Dpi(122), Theme.Dpi(BodyW), Theme.Dpi(46))
            _username.Text = presetUsername
            _error.Font = Theme.CaptionSemibold
            _error.ForeColor = Theme.DangerFg
            _error.BackColor = Theme.Surface
            _error.AutoEllipsis = True
            _error.SetBounds(2, Theme.Dpi(174), Theme.Dpi(BodyW), Theme.Dpi(20))
            Body.Controls.AddRange(New Control() {_username, _password, _error})
            AddHandler _username.TextChanged, AddressOf ClearError
            AddHandler _password.TextChanged, AddressOf ClearError

            Dim cancel = AddFooterButton("Cancel", ButtonKind.Secondary)
            Dim approve = AddFooterButton(approveText, ButtonKind.Primary, ChrW(&HE8FB))
            AddHandler cancel.Click, Sub() DialogResult = DialogResult.Cancel
            AddHandler approve.Click, AddressOf OnApprove
            AcceptButton = approve
            CancelButton = cancel

            ClientSize = New Size(Theme.Dpi(BodyW + PadX * 2), Theme.Dpi(HeaderH + FooterH + 204))
        End Sub

        Protected Overrides Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            If _username.Text.Length > 0 Then _password.FocusInput() Else _username.FocusInput()
        End Sub

        Private Sub ClearError(sender As Object, e As EventArgs)
            _error.Text = ""
            _username.HasError = False
            _password.HasError = False
        End Sub

        Private Sub OnApprove(sender As Object, e As EventArgs)
            Dim message = ""
            Dim admin = AuthService.ApproveAsAdmin(_username.Text, _password.Text, message)
            If admin Is Nothing Then
                _tries += 1
                _error.Text = message
                If _username.Text.Trim().Length = 0 Then
                    _username.HasError = True
                    _username.FocusInput()
                Else
                    _password.HasError = True
                    _password.Text = ""
                    _password.FocusInput()
                End If
                If _tries >= 5 Then
                    _error.Text = "Too many tries. Ask the admin to approve in person."
                    DialogResult = DialogResult.Cancel
                End If
                Return
            End If
            _ApprovedBy = admin
            DialogResult = DialogResult.OK
        End Sub

        ''' <summary>Shortcut: the approving admin, or Nothing when cancelled.</summary>
        Public Shared Function Ask(owner As Form, title As String, what As String, Optional approveText As String = "Approve",
                                   Optional presetUsername As String = "") As User
            Using d As New AdminApprovalDialog(title, what, approveText, presetUsername)
                Return If(d.ShowModal(owner) = DialogResult.OK, d.ApprovedBy, Nothing)
            End Using
        End Function

        ' =======================================================================
        ''' <summary>Soft warning strip with a shield icon and what is being approved.</summary>
        Private NotInheritable Class InfoStrip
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
                      b As New SolidBrush(Theme.WarningBg)
                    g.FillPath(b, path)
                End Using
                TextRenderer.DrawText(g, ChrW(&HE83D), Theme.IconFont(13.0F), New Rectangle(Theme.Dpi(12), 0, Theme.Dpi(26), Height), Theme.WarningFg,
                    TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                TextRenderer.DrawText(g, Text, Theme.BodySemibold, New Rectangle(Theme.Dpi(48), 0, Width - Theme.Dpi(60), Height), Theme.WarningFg,
                    TextFormatFlags.VerticalCenter Or TextFormatFlags.WordBreak Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding)
            End Sub
        End Class

    End Class

End Namespace
