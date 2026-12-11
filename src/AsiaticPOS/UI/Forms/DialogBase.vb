Imports AsiaticPOS.UI.Theming

Namespace UI.Forms

    ''' <summary>
    ''' Base for every app dialog (never the plain Windows MessageBox): a white
    ''' rounded window over a dimmed backdrop, title + subtitle, a close button
    ''' in a capsule, a body area and a footer with buttons on the right.
    ''' Fades and slides in. Esc closes. Show it with ShowModal(owner).
    ''' Subclasses add controls to Body and buttons with AddFooterButton.
    ''' </summary>
    Public Class DialogBase
        Inherits Form

        Private ReadOnly _close As New WindowCapsule(CaptionKind.Close)
        Private ReadOnly _anim As New Timer() With {.Interval = 15}
        Private ReadOnly _clock As New Stopwatch()
        Private ReadOnly _footerButtons As New List(Of RoundedButton)
        Private _finalTop As Integer
        Private _title As String = ""
        Private _subtitle As String = ""

        ''' <summary>Where subclasses put their content (below the header, above the footer).</summary>
        Protected ReadOnly Body As New Panel()

        Protected Const HeaderH As Integer = 92
        Protected Const FooterH As Integer = 76
        Protected Const PadX As Integer = 28

        Public Sub New()
            AutoScaleMode = AutoScaleMode.None
            FormBorderStyle = FormBorderStyle.None
            ShowInTaskbar = False
            StartPosition = FormStartPosition.Manual
            BackColor = Theme.Surface
            ForeColor = Theme.TextPrimary
            Font = Theme.Body
            KeyPreview = True
            DoubleBuffered = True
            Opacity = 0
            ClientSize = Theme.Dpi(520, 360)

            Body.BackColor = Theme.Surface
            Controls.Add(Body)
            Controls.Add(_close)
            WindowChrome.MakeDragHandle(Me)
            AddHandler _anim.Tick, AddressOf OnAnim
        End Sub

        Protected Overrides ReadOnly Property CreateParams As CreateParams
            Get
                Const CS_DROPSHADOW As Integer = &H20000
                Dim cp = MyBase.CreateParams
                cp.ClassStyle = cp.ClassStyle Or CS_DROPSHADOW
                Return cp
            End Get
        End Property

        Public Property DialogTitle As String
            Get
                Return _title
            End Get
            Set(value As String)
                _title = If(value, "")
                Text = _title
                Invalidate()
            End Set
        End Property

        Public Property DialogSubtitle As String
            Get
                Return _subtitle
            End Get
            Set(value As String)
                _subtitle = If(value, "")
                Invalidate()
            End Set
        End Property

        ''' <summary>Adds a footer button (added left to right; the last one sits at the far right).</summary>
        Protected Function AddFooterButton(caption As String, kind As ButtonKind, Optional glyph As String = "") As RoundedButton
            Dim b As New RoundedButton(caption, kind) With {.Glyph = glyph}
            b.Width = Math.Max(Theme.Dpi(110), b.PreferredWidth())
            _footerButtons.Add(b)
            Controls.Add(b)
            PerformLayout()
            Return b
        End Function

        ''' <summary>Shows the dialog over a dimmed copy of the owner window.</summary>
        Public Function ShowModal(owner As Form) As DialogResult
            Dim host = If(owner, Form.ActiveForm)
            If host Is Nothing Then Return ShowDialog()
            Using backdrop As New DimOverlay(host)
                backdrop.Show(host)
                Dim area = host.Bounds
                Location = New Point(area.X + (area.Width - Width) \ 2, area.Y + Math.Max(Theme.Dpi(24), (area.Height - Height) \ 2))
                Return ShowDialog(backdrop)
            End Using
        End Function

        Protected Overrides Sub OnLoad(e As EventArgs)
            MyBase.OnLoad(e)
            Using path = Theme.RoundedRect(New RectangleF(0, 0, Width, Height), Theme.Dpi(16))
                Region = New Region(path)
            End Using
            _finalTop = Top
            Top += Theme.Dpi(14)
        End Sub

        Protected Overrides Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            _clock.Start()
            _anim.Start()
        End Sub

        Private Sub OnAnim(sender As Object, e As EventArgs)
            Dim t = Math.Min(1.0F, _clock.ElapsedMilliseconds / 200.0F)
            Dim eased = Theme.EaseOut(t)
            Opacity = eased
            Top = _finalTop + CInt((1 - eased) * Theme.Dpi(14))
            If t >= 1.0F Then _anim.Stop()
        End Sub

        Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
            MyBase.OnKeyDown(e)
            If e.KeyCode = Keys.Escape Then
                DialogResult = DialogResult.Cancel
                e.Handled = True
            End If
        End Sub

        Protected Overrides Sub OnLayout(e As LayoutEventArgs)
            MyBase.OnLayout(e)
            If _close Is Nothing Then Return
            _close.Location = New Point(ClientSize.Width - Theme.Dpi(20) - _close.Width, Theme.Dpi(22))
            Body.SetBounds(Theme.Dpi(PadX), Theme.Dpi(HeaderH), ClientSize.Width - Theme.Dpi(PadX) * 2,
                           ClientSize.Height - Theme.Dpi(HeaderH) - Theme.Dpi(FooterH))
            Dim x = ClientSize.Width - Theme.Dpi(PadX)
            For i = _footerButtons.Count - 1 To 0 Step -1
                Dim b = _footerButtons(i)
                x -= b.Width
                b.Location = New Point(x, ClientSize.Height - Theme.Dpi(FooterH) + (Theme.Dpi(FooterH) - b.Height) \ 2)
                x -= Theme.Dpi(10)
            Next
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            MyBase.OnPaint(e)
            Dim g = e.Graphics
            Theme.HighQuality(g)
            Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix
            Dim textW = ClientSize.Width - Theme.Dpi(PadX) - Theme.Dpi(70)
            Using f As New Font(Theme.FontNameSemibold, 14.0F)
                TextRenderer.DrawText(g, _title, f, New Rectangle(Theme.Dpi(PadX), Theme.Dpi(26), textW, Theme.Dpi(28)), Theme.TextPrimary, flags)
            End Using
            TextRenderer.DrawText(g, _subtitle, Theme.Body, New Rectangle(Theme.Dpi(PadX), Theme.Dpi(56), textW, Theme.Dpi(22)), Theme.TextMuted, flags)

            ' Footer hairline and soft band.
            Dim fy = ClientSize.Height - Theme.Dpi(FooterH)
            Using b As New SolidBrush(Theme.Canvas)
                g.FillRectangle(b, 0, fy, ClientSize.Width, Theme.Dpi(FooterH))
            End Using
            Using p As New Pen(Theme.Border)
                g.DrawLine(p, 0, fy, ClientSize.Width, fy)
            End Using
            ' Frame (inside the rounded region).
            Using path = Theme.RoundedRect(New RectangleF(0.5F, 0.5F, Width - 1.5F, Height - 1.5F), Theme.Dpi(16) - 1),
                  p As New Pen(Theme.Border)
                g.DrawPath(p, path)
            End Using
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _anim.Dispose()
            MyBase.Dispose(disposing)
        End Sub

        ' =======================================================================
        ''' <summary>Dark translucent sheet over the owner while a dialog is open.</summary>
        Private NotInheritable Class DimOverlay
            Inherits Form

            Private ReadOnly _fade As New Timer() With {.Interval = 15}

            Public Sub New(host As Form)
                FormBorderStyle = FormBorderStyle.None
                ShowInTaskbar = False
                StartPosition = FormStartPosition.Manual
                BackColor = Theme.TextPrimary
                Opacity = 0
                Bounds = host.Bounds
                AddHandler _fade.Tick, Sub()
                                           Opacity = Math.Min(0.32, Opacity + 0.05)
                                           If Opacity >= 0.32 Then _fade.Stop()
                                       End Sub
            End Sub

            Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
                Get
                    Return True
                End Get
            End Property

            Protected Overrides Sub OnShown(e As EventArgs)
                MyBase.OnShown(e)
                _fade.Start()
            End Sub

            Protected Overrides Sub Dispose(disposing As Boolean)
                If disposing Then _fade.Dispose()
                MyBase.Dispose(disposing)
            End Sub
        End Class

    End Class

    ''' <summary>
    ''' Yes/No question in the app's style. Danger mode uses a red confirm
    ''' button; with a password check (plan.md UI rule 7) the user must type
    ''' their password before confirming.
    ''' </summary>
    Public NotInheritable Class ConfirmDialog
        Inherits DialogBase

        Private ReadOnly _message As New Label()
        Private ReadOnly _password As InputBox
        Private ReadOnly _error As New Label()
        Private ReadOnly _confirm As RoundedButton
        Private ReadOnly _checkPassword As Func(Of String, Boolean)

        Public Sub New(title As String, message As String, confirmText As String,
                       Optional danger As Boolean = False,
                       Optional checkPassword As Func(Of String, Boolean) = Nothing)
            DialogTitle = title
            DialogSubtitle = If(checkPassword Is Nothing, "Please confirm.", "Type your password to confirm.")
            _checkPassword = checkPassword

            _message.Text = message
            _message.Font = Theme.Body
            _message.ForeColor = Theme.TextPrimary
            _message.BackColor = Theme.Surface
            _message.Location = New Point(0, 0)
            _message.MaximumSize = New Size(Theme.Dpi(440), 0)
            _message.AutoSize = True
            Body.Controls.Add(_message)

            Dim bodyH = _message.PreferredHeight + Theme.Dpi(8)
            If checkPassword IsNot Nothing Then
                _password = New InputBox() With {.Glyph = ChrW(&HE72E), .IsPassword = True, .Placeholder = "Your password"}
                _password.SetBounds(0, bodyH + Theme.Dpi(10), Theme.Dpi(440), Theme.Dpi(46))
                AddHandler _password.TextChanged, Sub()
                                                       _password.HasError = False
                                                       _error.Text = ""
                                                   End Sub
                Body.Controls.Add(_password)
                bodyH = _password.Bottom
            End If
            _error.Font = Theme.CaptionSemibold
            _error.ForeColor = Theme.DangerFg
            _error.BackColor = Theme.Surface
            _error.SetBounds(0, bodyH + Theme.Dpi(6), Theme.Dpi(440), Theme.Dpi(20))
            Body.Controls.Add(_error)
            bodyH = _error.Bottom + Theme.Dpi(8)

            Dim cancel = AddFooterButton("Cancel", ButtonKind.Secondary)
            _confirm = AddFooterButton(confirmText, If(danger, ButtonKind.Danger, ButtonKind.Primary))
            AddHandler cancel.Click, Sub() DialogResult = DialogResult.Cancel
            AddHandler _confirm.Click, AddressOf OnConfirm
            AcceptButton = _confirm
            CancelButton = cancel

            ClientSize = New Size(Theme.Dpi(440 + PadX * 2), Theme.Dpi(HeaderH + FooterH) + bodyH)
        End Sub

        Protected Overrides Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            If _password IsNot Nothing Then _password.FocusInput()
        End Sub

        Private Sub OnConfirm(sender As Object, e As EventArgs)
            If _checkPassword IsNot Nothing Then
                If _password.Text.Length = 0 Then
                    _password.HasError = True
                    _error.Text = "Enter your password."
                    _password.FocusInput()
                    Return
                End If
                If Not _checkPassword(_password.Text) Then
                    _password.HasError = True
                    _error.Text = "That password is not correct."
                    _password.FocusInput()
                    _password.SelectAllText()
                    Return
                End If
            End If
            DialogResult = DialogResult.OK
        End Sub

        ''' <summary>Shortcut: True when the user confirmed.</summary>
        Public Shared Function Ask(owner As Form, title As String, message As String, confirmText As String,
                                   Optional danger As Boolean = False,
                                   Optional checkPassword As Func(Of String, Boolean) = Nothing) As Boolean
            Using d As New ConfirmDialog(title, message, confirmText, danger, checkPassword)
                Return d.ShowModal(owner) = DialogResult.OK
            End Using
        End Function

    End Class

End Namespace
