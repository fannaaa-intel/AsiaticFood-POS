Imports AsiaticPOS.Data
Imports AsiaticPOS.Models
Imports AsiaticPOS.Services
Imports AsiaticPOS.UI.Theming

Namespace UI.Forms

    ''' <summary>Shared field layout for the user dialogs: caption, input, red line under it.</summary>
    Public MustInherit Class FieldDialog
        Inherits DialogBase

        Protected Const BodyW As Integer = 460
        Protected Const RowH As Integer = 96
        Private ReadOnly _errors As New Dictionary(Of String, Label)
        Private ReadOnly _inputs As New Dictionary(Of String, Control)
        Protected ReadOnly FormError As New Label()

        Protected Sub New()
            FormError.Font = Theme.CaptionSemibold
            FormError.ForeColor = Theme.DangerFg
            FormError.BackColor = Theme.Canvas
            FormError.AutoEllipsis = True
            Controls.Add(FormError)
            FormError.SendToBack()
        End Sub

        Protected Sub AddField(key As String, caption As String, input As Control, x As Integer, y As Integer, w As Integer,
                               Optional hint As String = "")
            Dim cap As New Label() With {.Text = caption, .Font = Theme.CaptionSemibold, .ForeColor = Theme.TextPrimary,
                                         .BackColor = Theme.Surface, .AutoSize = True, .Location = New Point(Theme.Dpi(x + 2), Theme.Dpi(y))}
            input.SetBounds(Theme.Dpi(x), Theme.Dpi(y + 22), Theme.Dpi(w), Theme.Dpi(46))
            Dim err As New Label() With {.Font = Theme.Caption, .ForeColor = Theme.TextMuted, .BackColor = Theme.Surface, .Text = hint,
                                         .AutoEllipsis = True, .Bounds = New Rectangle(Theme.Dpi(x + 2), Theme.Dpi(y + 70), Theme.Dpi(w), Theme.Dpi(18)),
                                         .Tag = hint}
            _errors(key) = err
            _inputs(key) = input
            Body.Controls.AddRange(New Control() {cap, input, err})
            Dim box = TryCast(input, InputBox)
            If box IsNot Nothing Then AddHandler box.TextChanged, Sub() SetError(key, "")
        End Sub

        Protected Sub SetError(key As String, message As String)
            Dim lbl As Label = Nothing
            If _errors.TryGetValue(key, lbl) Then
                lbl.Text = If(message.Length > 0, message, CStr(lbl.Tag))
                lbl.ForeColor = If(message.Length > 0, Theme.DangerFg, Theme.TextMuted)
            End If
            Dim box = TryCast(If(_inputs.ContainsKey(key), _inputs(key), Nothing), InputBox)
            If box IsNot Nothing Then box.HasError = message.Length > 0
            If message.Length > 0 Then FormError.Text = ""
        End Sub

        ''' <summary>Shows a service result: field error when it names a field, else the footer line.</summary>
        Protected Sub ShowResult(r As UserResult)
            If _errors.ContainsKey(r.Field) Then
                SetError(r.Field, r.ErrorMessage)
                Dim box = TryCast(_inputs(r.Field), InputBox)
                If box IsNot Nothing Then box.FocusInput() : box.SelectAllText()
            Else
                FormError.Text = r.ErrorMessage
            End If
        End Sub

        Protected Overrides Sub OnLayout(e As LayoutEventArgs)
            MyBase.OnLayout(e)
            If FormError Is Nothing Then Return   ' layout runs inside the base constructor
            Dim fy = ClientSize.Height - Theme.Dpi(FooterH)
            ' Left of the footer buttons (Cancel + main button take about 290 px).
            FormError.SetBounds(Theme.Dpi(PadX), fy + (Theme.Dpi(FooterH) - Theme.Dpi(20)) \ 2,
                                Math.Max(0, ClientSize.Width - Theme.Dpi(PadX) * 2 - Theme.Dpi(300)), Theme.Dpi(20))
        End Sub
    End Class

    ''' <summary>Add or edit a user: name, username, role (and password when adding).</summary>
    Public NotInheritable Class UserDialog
        Inherits FieldDialog

        Private ReadOnly _user As User
        Private ReadOnly _name As New InputBox() With {.Glyph = ChrW(&HE77B), .Placeholder = "e.g. Maria Santos", .MaxLength = 100}
        Private ReadOnly _username As New InputBox() With {.Glyph = ChrW(&HE910), .Placeholder = "e.g. maria", .MaxLength = 50}
        Private ReadOnly _role As New SegmentedControl()
        Private ReadOnly _password As New InputBox() With {.Glyph = ChrW(&HE72E), .IsPassword = True, .MaxLength = 100}
        Private ReadOnly _confirm As New InputBox() With {.Glyph = ChrW(&HE72E), .IsPassword = True, .MaxLength = 100}
        Private ReadOnly _roleNote As New Label()

        Public ReadOnly Property SavedUserId As Integer

        ''' <param name="user">Nothing to add a new user.</param>
        Public Sub New(user As User)
            _user = user
            Dim isNew = user Is Nothing
            DialogTitle = If(isNew, "Add user", "Edit user")
            DialogSubtitle = If(isNew, "They sign in with this username and password.", user.FullName)

            AddField("name", "Full name", _name, 0, 0, BodyW, "Shown on receipts as the cashier.")
            AddField("username", "Username", _username, 0, RowH, BodyW, "Letters, numbers, dots, dashes. No spaces.")
            Dim roleCap As New Label() With {.Text = "Role", .Font = Theme.CaptionSemibold, .ForeColor = Theme.TextPrimary,
                                             .BackColor = Theme.Surface, .AutoSize = True, .Location = New Point(Theme.Dpi(2), Theme.Dpi(RowH * 2))}
            _role.AddOption("Cashier", ChrW(&HE7BF))
            _role.AddOption("Admin", ChrW(&HE83D))
            _role.SetBounds(0, Theme.Dpi(RowH * 2 + 22), Theme.Dpi(BodyW), Theme.Dpi(46))
            _roleNote.Font = Theme.Caption
            _roleNote.ForeColor = Theme.TextMuted
            _roleNote.BackColor = Theme.Surface
            _roleNote.AutoEllipsis = True
            _roleNote.SetBounds(Theme.Dpi(2), Theme.Dpi(RowH * 2 + 70), Theme.Dpi(BodyW), Theme.Dpi(18))
            Body.Controls.AddRange(New Control() {roleCap, _role, _roleNote})
            AddHandler _role.SelectionChanged, Sub() UpdateRoleNote()

            Dim rows = 3
            If isNew Then
                _password.Placeholder = $"At least {UserService.MinPasswordLength} characters"
                _confirm.Placeholder = "Type it again"
                AddField("password", "Password", _password, 0, RowH * 3, (BodyW - 16) \ 2)
                AddField("confirm", "Confirm password", _confirm, (BodyW - 16) \ 2 + 16, RowH * 3, (BodyW - 16) \ 2)
                rows = 4
            Else
                _name.Text = user.FullName
                _username.Text = user.Username
                _role.SelectedIndex = If(user.Role = UserRole.Admin, 1, 0)
                If Session.IsCurrent(user.UserId) Then _role.Enabled = False
            End If
            UpdateRoleNote()

            Dim cancel = AddFooterButton("Cancel", ButtonKind.Secondary)
            Dim save = AddFooterButton(If(isNew, "Add user", "Save changes"), ButtonKind.Primary, ChrW(&HE73E))
            AddHandler cancel.Click, Sub() DialogResult = DialogResult.Cancel
            AddHandler save.Click, AddressOf OnSave
            AcceptButton = save
            CancelButton = cancel
            ClientSize = New Size(Theme.Dpi(BodyW + PadX * 2), Theme.Dpi(HeaderH + FooterH + RowH * rows + 6))
        End Sub

        Private Sub UpdateRoleNote()
            If Not _role.Enabled Then
                _roleNote.Text = "You can't change your own role."
            ElseIf _role.SelectedIndex = 1 Then
                _roleNote.Text = "Admins open every screen, approve voids and close the day."
            Else
                _roleNote.Text = "Cashiers see Point of sale and their own Sales only."
            End If
        End Sub

        Protected Overrides Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            _name.FocusInput()
        End Sub

        Private Sub OnSave(sender As Object, e As EventArgs)
            Dim role = If(_role.SelectedIndex = 1, UserRole.Admin, UserRole.Cashier)
            Dim r = If(_user Is Nothing,
                       UserService.AddUser(_name.Text, _username.Text, role, _password.Text, _confirm.Text),
                       UserService.UpdateUser(_user.UserId, _name.Text, _username.Text, role, Session.CurrentUser.UserId))
            If Not r.Success Then
                ShowResult(r)
                Return
            End If
            _SavedUserId = r.UserId
            DialogResult = DialogResult.OK
        End Sub
    End Class

    ''' <summary>
    ''' Password dialog in two modes:
    '''   reset (admin, for someone else): new + confirm, then your own admin password (plan.md UI rule 7);
    '''   change own: current, new, confirm.
    ''' </summary>
    Public NotInheritable Class PasswordDialog
        Inherits FieldDialog

        Private ReadOnly _target As User
        Private ReadOnly _isOwn As Boolean
        Private ReadOnly _current As New InputBox() With {.Glyph = ChrW(&HE72E), .IsPassword = True, .MaxLength = 100}
        Private ReadOnly _new As New InputBox() With {.Glyph = ChrW(&HE8D7), .IsPassword = True, .MaxLength = 100}
        Private ReadOnly _confirm As New InputBox() With {.Glyph = ChrW(&HE8D7), .IsPassword = True, .MaxLength = 100}

        Public Sub New(target As User)
            _target = target
            _isOwn = Session.IsCurrent(target.UserId)
            DialogTitle = If(_isOwn, "Change your password", "Reset password")
            DialogSubtitle = If(_isOwn, "You'll use the new one next time you log in.",
                                $"For {target.FullName} ({target.Username}). Tell them the new password in person.")
            _new.Placeholder = $"At least {UserService.MinPasswordLength} characters"
            _confirm.Placeholder = "Type it again"

            If _isOwn Then
                _current.Placeholder = "Your current password"
                AddField("current", "Current password", _current, 0, 0, BodyW)
                AddField("password", "New password", _new, 0, RowH, BodyW)
                AddField("confirm", "Confirm new password", _confirm, 0, RowH * 2, BodyW)
            Else
                AddField("password", "New password", _new, 0, 0, BodyW)
                AddField("confirm", "Confirm new password", _confirm, 0, RowH, BodyW)
                _current.Placeholder = "Your admin password"
                AddField("current", "Confirm with your password", _current, 0, RowH * 2, BodyW, "Resetting a password needs your own password.")
            End If

            Dim cancel = AddFooterButton("Cancel", ButtonKind.Secondary)
            Dim save = AddFooterButton(If(_isOwn, "Change password", "Reset password"), ButtonKind.Primary, ChrW(&HE8D7))
            AddHandler cancel.Click, Sub() DialogResult = DialogResult.Cancel
            AddHandler save.Click, AddressOf OnSave
            AcceptButton = save
            CancelButton = cancel
            ClientSize = New Size(Theme.Dpi(BodyW + PadX * 2), Theme.Dpi(HeaderH + FooterH + RowH * 3 + 6))
        End Sub

        Protected Overrides Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            If _isOwn Then _current.FocusInput() Else _new.FocusInput()
        End Sub

        Private Sub OnSave(sender As Object, e As EventArgs)
            Dim r As UserResult
            If _isOwn Then
                r = UserService.ChangeOwnPassword(_target, _current.Text, _new.Text, _confirm.Text)
            Else
                Dim pw = UserService.CheckPasswordRules(_new.Text, _target.Username)
                If pw.Length > 0 Then
                    r = UserResult.Fail(pw, "password")
                ElseIf _new.Text <> _confirm.Text Then
                    r = UserResult.Fail("The two passwords don't match.", "confirm")
                ElseIf _current.Text.Length = 0 Then
                    r = UserResult.Fail("Type your own password to confirm.", "current")
                ElseIf Not AuthService.CheckPassword(Session.CurrentUser.Username, _current.Text) Then
                    r = UserResult.Fail("That password is not correct.", "current")
                Else
                    r = UserService.ResetPassword(_target, _new.Text, _confirm.Text)
                End If
            End If
            If Not r.Success Then
                ShowResult(r)
                Return
            End If
            DialogResult = DialogResult.OK
        End Sub
    End Class

End Namespace
