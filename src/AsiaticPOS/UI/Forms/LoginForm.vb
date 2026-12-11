Imports System.Drawing.Drawing2D
Imports System.Drawing.Text
Imports System.Globalization
Imports System.Threading.Tasks
Imports AsiaticPOS.Data
Imports AsiaticPOS.Services
Imports AsiaticPOS.UI.Theming

Namespace UI.Forms

    ''' <summary>
    ''' Sign-in screen, laid out like a website:
    '''   top bar  : logo + store name (left), date and window buttons (right)
    '''   left col : greeting headline, Username, Password (show/hide), inline
    '''              errors, Log in, help line; store address at the bottom
    '''   right col: rounded gradient hero with the rotating shop saying, three
    '''              highlights and a tilted receipt illustration
    ''' On narrow windows the hero hides and the form centers.
    ''' Closes with DialogResult.OK once Session.CurrentUser is set.
    ''' </summary>
    Public Class LoginForm
        Inherits Form

        Private Shared ReadOnly Sayings As String() = {
            "Every order counts. Let's make today a good one.",
            "A warm smile is the best side dish.",
            "Fresh stock, friendly service, a fast counter.",
            "Count twice, hand the change once.",
            "Good food brings good people together.",
            "Small sales add up to a great day.",
            "Serve every customer like a regular."}

        Private Const MaxTries As Integer = 5
        Private Const LockSeconds As Integer = 30

        ' Layout at 100% scaling (pass through Theme.Dpi).
        Private Const TopBarH As Integer = 76
        Private Const FormW As Integer = 380
        Private Const BlockH As Integer = 392
        Private Const HeroMinWidth As Integer = 980   ' below this window width the hero hides

        Private ReadOnly _hero As New HeroPanel()
        Private ReadOnly _user As New InputBox()
        Private ReadOnly _pass As New InputBox()
        Private ReadOnly _message As New Label()
        Private ReadOnly _login As New RoundedButton("Log in", ButtonKind.Primary)
        Private ReadOnly _capsule As New WindowCapsule(CaptionKind.Minimize, CaptionKind.Close)
        Private ReadOnly _ticker As New Timer() With {.Interval = 30}
        Private ReadOnly _sayingClock As Stopwatch = Stopwatch.StartNew()
        Private ReadOnly _resizer As WindowChrome.EdgeResizer

        Private _sayingStart As Integer
        Private _failures As Integer
        Private _lockUntil As DateTime = DateTime.MinValue
        Private _busy As Boolean
        Private _messageIsError As Boolean
        Private _greeting As String = ""
        Private _shownMinute As String = ""
        Private _storeName As String = "Asiatic Food"
        Private _address As String = "Centro 8, Aparri, Cagayan"
        Private _blockOrigin As Point
        Private ReadOnly _intro As New Stopwatch()
        Private _introT As Single           ' 0 = before entrance, 1 = settled
        Private _heroT As Single

        Public Sub New()
            AutoScaleMode = AutoScaleMode.None
            Text = "Asiatic Food POS - Log in"
            Font = Theme.Body
            FormBorderStyle = FormBorderStyle.None
            BackColor = Theme.Canvas
            ForeColor = Theme.TextPrimary
            KeyPreview = True
            DoubleBuffered = True
            SetStyle(ControlStyles.ResizeRedraw, True)
            StartPosition = FormStartPosition.Manual
            MinimumSize = Theme.Dpi(760, 640)

            Dim scr = Screen.FromPoint(Cursor.Position)
            Dim wa = scr.WorkingArea
            Size = New Size(Math.Max(MinimumSize.Width, Math.Min(Theme.Dpi(1200), CInt(wa.Width * 0.9))),
                            Math.Max(MinimumSize.Height, Math.Min(Theme.Dpi(760), CInt(wa.Height * 0.92))))
            Location = New Point(wa.X + (wa.Width - Width) \ 2, wa.Y + (wa.Height - Height) \ 2)
            MaximizedBounds = WindowChrome.MaximizedBoundsFor(scr)
            WindowState = FormWindowState.Maximized

            ' Fields
            _user.Glyph = ChrW(&HE77B)      ' Contact
            _user.Placeholder = "Enter your username"
            _user.MaxLength = 50
            _pass.Glyph = ChrW(&HE72E)      ' Lock
            _pass.Placeholder = "Enter your password"
            _pass.IsPassword = True
            _pass.MaxLength = 100

            _message.Font = Theme.CaptionSemibold
            _message.BackColor = Theme.Canvas
            _message.ForeColor = Theme.DangerFg
            _message.AutoEllipsis = True
            _message.TextAlign = ContentAlignment.MiddleLeft

            _login.Glyph = ChrW(&HE72A)     ' Forward arrow
            AddHandler _login.Click, Sub() DoLogin()
            AcceptButton = _login

            AddHandler _user.TextChanged, Sub() ClearErrorFor(_user)
            AddHandler _pass.TextChanged, Sub() ClearErrorFor(_pass)
            AddHandler _pass.KeyUp, Sub() UpdateCapsHint()
            AddHandler _user.KeyUp, Sub() UpdateCapsHint()

            _greeting = GreetingNow()
            _sayingStart = New Random().Next(Sayings.Length)
            _hero.SetSaying(Sayings(_sayingStart), 1.0F)

            Controls.AddRange(New Control() {_user, _pass, _message, _login, _hero, _capsule})

            WindowChrome.MakeDragHandle(Me)
            WindowChrome.MakeDragHandle(_hero)
            _resizer = New WindowChrome.EdgeResizer(Me)
            AddHandler _ticker.Tick, AddressOf OnTick
        End Sub

        Protected Overrides ReadOnly Property CreateParams As CreateParams
            Get
                Const WS_MINIMIZEBOX As Integer = &H20000
                Const WS_SYSMENU As Integer = &H80000
                Const CS_DROPSHADOW As Integer = &H20000
                Dim cp = MyBase.CreateParams
                cp.Style = cp.Style Or WS_MINIMIZEBOX Or WS_SYSMENU
                cp.ClassStyle = cp.ClassStyle Or CS_DROPSHADOW
                Return cp
            End Get
        End Property

        Protected Overrides Sub OnHandleCreated(e As EventArgs)
            MyBase.OnHandleCreated(e)
            If _resizer IsNot Nothing Then Application.AddMessageFilter(_resizer)
        End Sub

        Protected Overrides Sub OnHandleDestroyed(e As EventArgs)
            If _resizer IsNot Nothing Then Application.RemoveMessageFilter(_resizer)
            MyBase.OnHandleDestroyed(e)
        End Sub

        Protected Overrides Async Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            _intro.Start()
            _ticker.Start()
            _user.FocusInput()
            UpdateCapsHint()

            ' Store name and address come from Settings; this also tells the
            ' cashier early if MySQL is not running.
            Try
                Dim settings = Await Task.Run(Function() SettingsRepo.GetAll())
                If IsDisposed Then Return
                Dim name As String = Nothing, address As String = Nothing
                If settings.TryGetValue("business_name", name) AndAlso name.Trim().Length > 0 Then _storeName = name.Trim()
                If settings.TryGetValue("address", address) AndAlso address.Trim().Length > 0 Then _address = address.Trim()
                Invalidate()
            Catch ex As Exception
                If IsDisposed Then Return
                ShowMessage(Db.FriendlyMessage(ex), isError:=True)
            End Try
        End Sub

        ' ---- Layout ------------------------------------------------------------
        Private Function ShowHero() As Boolean
            Return ClientSize.Width >= Theme.Dpi(HeroMinWidth)
        End Function

        ''' <summary>Right edge of the form column (where the hero starts).</summary>
        Private Function FormColumnRight() As Integer
            Return If(ShowHero(), CInt(ClientSize.Width * 0.47), ClientSize.Width)
        End Function

        Protected Overrides Sub OnLayout(e As LayoutEventArgs)
            MyBase.OnLayout(e)
            If _hero Is Nothing Then Return
            Dim w = ClientSize.Width, h = ClientSize.Height
            _capsule.Location = New Point(w - Theme.Dpi(24) - _capsule.Width, (Theme.Dpi(TopBarH) - _capsule.Height) \ 2)

            Dim heroOn = ShowHero()
            _hero.Visible = heroOn
            If heroOn Then
                Dim x = FormColumnRight()
                x += CInt((1.0F - Theme.EaseOut(_heroT)) * Theme.Dpi(48))
                _hero.SetBounds(x, Theme.Dpi(TopBarH), w - x - Theme.Dpi(24), h - Theme.Dpi(TopBarH) - Theme.Dpi(24))
            End If

            ' Form block: centered in the left column, a little above middle.
            Dim colW = FormColumnRight()
            Dim bw = Math.Min(Theme.Dpi(FormW), colW - Theme.Dpi(64))
            Dim areaTop = Theme.Dpi(TopBarH)
            Dim areaH = h - areaTop - Theme.Dpi(56)
            Dim bx = (colW - bw) \ 2 + If(heroOn, Theme.Dpi(8), 0)
            Dim by = areaTop + Math.Max(Theme.Dpi(8), (areaH - Theme.Dpi(BlockH)) \ 2 - Theme.Dpi(10))
            by += CInt((1.0F - Theme.EaseOut(_introT)) * Theme.Dpi(28))
            _blockOrigin = New Point(bx, by)

            _user.SetBounds(bx, by + Theme.Dpi(132), bw, Theme.Dpi(48))
            _pass.SetBounds(bx, by + Theme.Dpi(216), bw, Theme.Dpi(48))
            _message.SetBounds(bx, by + Theme.Dpi(270), bw, Theme.Dpi(24))
            _login.SetBounds(bx, by + Theme.Dpi(300), bw, Theme.Dpi(48))
            Invalidate()
        End Sub

        Protected Overrides Sub OnSizeChanged(e As EventArgs)
            MyBase.OnSizeChanged(e)
            Invalidate()
        End Sub

        ' ---- Paint -------------------------------------------------------------
        Private Shared Function NowText() As String
            Return DateTime.Now.ToString("ddd, MMM d  ·  h:mm tt", CultureInfo.InvariantCulture)
        End Function

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            MyBase.OnPaint(e)
            Dim g = e.Graphics
            Theme.HighQuality(g)
            Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine
            Dim inf As New Size(Integer.MaxValue, Integer.MaxValue)

            ' 1px frame when the window floats.
            If WindowState = FormWindowState.Normal Then
                Using p As New Pen(Theme.Border)
                    g.DrawRectangle(p, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1)
                End Using
            End If

            ' --- Top bar: logo tile + store name (left) ---
            Dim barMid = Theme.Dpi(TopBarH) \ 2
            Dim tile As New RectangleF(Theme.Dpi(28), barMid - Theme.Dpi(20), Theme.Dpi(40), Theme.Dpi(40))
            Using path = Theme.RoundedRect(tile, Theme.Dpi(11)),
                  lg As New LinearGradientBrush(tile, Theme.SidebarStops(0), Theme.SidebarStops(3), 80.0F)
                lg.InterpolationColors = SidebarBlend()
                g.FillPath(lg, path)
            End Using
            Using f As New Font(Theme.FontNameSemibold, 15.0F)
                TextRenderer.DrawText(g, "A", f, Rectangle.Round(tile), Color.White,
                    TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
            End Using
            Dim nameX = CInt(tile.Right) + Theme.Dpi(12)
            Using f As New Font(Theme.FontNameSemibold, 12.5F)
                Dim nh = TextRenderer.MeasureText(g, _storeName, f, inf, flags).Height
                Dim sh = TextRenderer.MeasureText(g, "Point of sale", Theme.Caption, inf, flags).Height
                Dim ty = barMid - (nh + sh) \ 2
                TextRenderer.DrawText(g, _storeName, f, New Point(nameX, ty), Theme.TextPrimary, flags)
                TextRenderer.DrawText(g, "Point of sale", Theme.Caption, New Point(nameX, ty + nh), Theme.TextMuted, flags)
            End Using

            ' --- Top bar: date pill left of the window buttons ---
            _shownMinute = NowText()
            Dim dateW = TextRenderer.MeasureText(g, _shownMinute, Theme.Caption, inf, flags).Width
            Dim pillH = _capsule.Height
            Dim pill As New RectangleF(_capsule.Left - Theme.Dpi(10) - dateW - Theme.Dpi(44) + 0.5F,
                                       _capsule.Top + 0.5F, dateW + Theme.Dpi(44) - 1.0F, pillH - 1.0F)
            Using path = Theme.RoundedRect(pill, pill.Height / 2.0F)
                Using b As New SolidBrush(Theme.Surface)
                    g.FillPath(b, path)
                End Using
                Using p As New Pen(Theme.Border)
                    g.DrawPath(p, path)
                End Using
            End Using
            TextRenderer.DrawText(g, ChrW(&HE787), Theme.IconFont(9.5F),
                New Rectangle(CInt(pill.X) + Theme.Dpi(12), CInt(pill.Y), Theme.Dpi(16), CInt(pill.Height)),
                Theme.Jade, TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
            TextRenderer.DrawText(g, _shownMinute, Theme.Caption,
                New Rectangle(CInt(pill.X) + Theme.Dpi(32), CInt(pill.Y), dateW + 2, CInt(pill.Height)),
                Theme.TextMuted, flags Or TextFormatFlags.VerticalCenter)

            ' --- Form column texts ---
            Dim bx = _blockOrigin.X, by = _blockOrigin.Y
            Dim bw = _user.Width
            TextRenderer.DrawText(g, "WELCOME BACK", Theme.CaptionSemibold, New Point(bx, by), Fade(Theme.Jade), flags)
            Using f As New Font(Theme.FontNameSemibold, 25.0F)
                TextRenderer.DrawText(g, _greeting, f, New Rectangle(bx - Theme.Dpi(2), by + Theme.Dpi(22), bw + Theme.Dpi(4), Theme.Dpi(50)),
                    Fade(Theme.TextPrimary), flags Or TextFormatFlags.EndEllipsis)
            End Using
            TextRenderer.DrawText(g, "Sign in to open your counter and start selling.", Theme.Body,
                New Rectangle(bx, by + Theme.Dpi(76), bw, Theme.Dpi(22)), Fade(Theme.TextMuted), flags Or TextFormatFlags.EndEllipsis)

            TextRenderer.DrawText(g, "Username", Theme.CaptionSemibold, New Point(bx + Theme.Dpi(2), by + Theme.Dpi(110)), Fade(Theme.TextPrimary), flags)
            TextRenderer.DrawText(g, "Password", Theme.CaptionSemibold, New Point(bx + Theme.Dpi(2), by + Theme.Dpi(194)), Fade(Theme.TextPrimary), flags)

            ' Help line under the button.
            TextRenderer.DrawText(g, ChrW(&HE946), Theme.IconFont(9.0F), New Rectangle(bx, by + Theme.Dpi(364), Theme.Dpi(18), Theme.Dpi(18)),
                Fade(Theme.Jade), TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
            TextRenderer.DrawText(g, "Forgot your password? Ask your store admin to reset it.", Theme.Caption,
                New Rectangle(bx + Theme.Dpi(22), by + Theme.Dpi(364), bw - Theme.Dpi(22), Theme.Dpi(18)),
                Fade(Theme.TextMuted), flags Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis)

            ' Footer: store address, bottom of the form column.
            Dim footer = $"{_storeName}  ·  {_address}"
            TextRenderer.DrawText(g, footer, Theme.Caption,
                New Rectangle(Theme.Dpi(28), ClientSize.Height - Theme.Dpi(44), FormColumnRight() - Theme.Dpi(56), Theme.Dpi(18)),
                Theme.TextMuted, flags Or TextFormatFlags.EndEllipsis)
        End Sub

        ''' <summary>Entrance fade: blends a text color up from the canvas.</summary>
        Private Function Fade(c As Color) As Color
            Return Theme.Mix(Theme.Canvas, c, Theme.Ease(_introT))
        End Function

        Private Shared Function SidebarBlend() As ColorBlend
            Dim blend As New ColorBlend(4)
            blend.Colors = Theme.SidebarStops
            blend.Positions = {0.0F, 0.33F, 0.67F, 1.0F}
            Return blend
        End Function

        ' ---- Greeting, saying, clock, lockout ---------------------------------
        Private Shared Function GreetingNow() As String
            Dim h = DateTime.Now.Hour
            If h < 12 Then Return "Good morning."
            If h < 18 Then Return "Good afternoon."
            Return "Good evening."
        End Function

        Private Sub OnTick(sender As Object, e As EventArgs)
            ' Entrance: form slides up and fades in; the hero glides in a beat later.
            If _introT < 1.0F OrElse _heroT < 1.0F Then
                Dim ms = _intro.ElapsedMilliseconds
                _introT = Math.Min(1.0F, ms / 750.0F)
                _heroT = Math.Min(1.0F, Math.Max(0.0F, (ms - 120) / 850.0F))
                PerformLayout()
            End If
            _hero.Phase = CSng(_sayingClock.Elapsed.TotalSeconds)

            ' Each saying stays 6 s: fade in 400 ms, hold, fade out 400 ms.
            Const CycleMs As Integer = 6000
            Const FadeMs As Integer = 400
            Dim t = _sayingClock.ElapsedMilliseconds
            Dim index = CInt((_sayingStart + t \ CycleMs) Mod Sayings.Length)
            Dim inCycle = t Mod CycleMs
            Dim alpha As Single = 1.0F
            If t >= CycleMs AndAlso inCycle < FadeMs Then alpha = CSng(inCycle / FadeMs)
            If inCycle > CycleMs - FadeMs Then alpha = CSng((CycleMs - inCycle) / FadeMs)
            _hero.SetSaying(Sayings(index), alpha)

            Dim greet = GreetingNow()
            If greet <> _greeting Then _greeting = greet : Invalidate()
            If NowText() <> _shownMinute Then Invalidate(New Rectangle(ClientSize.Width \ 2, 0, ClientSize.Width \ 2, Theme.Dpi(TopBarH)))

            If _lockUntil > DateTime.MinValue Then
                Dim left = CInt(Math.Ceiling((_lockUntil - DateTime.Now).TotalSeconds))
                If left <= 0 Then
                    _lockUntil = DateTime.MinValue
                    _failures = 0
                    SetInputsEnabled(True)
                    ShowMessage("", isError:=False)
                    _pass.FocusInput()
                Else
                    ShowMessage($"Too many wrong tries. Try again in {left}s.", isError:=True)
                End If
            End If
        End Sub

        ' ---- Login -------------------------------------------------------------
        Private Async Sub DoLogin()
            If _busy OrElse _lockUntil > DateTime.MinValue Then Return
            _user.HasError = False
            _pass.HasError = False

            Dim username = _user.Text.Trim()
            Dim password = _pass.Text
            If username.Length = 0 Then
                ShowFieldError("Enter your username.", LoginField.Username)
                Return
            End If
            If password.Length = 0 Then
                ShowFieldError("Enter your password.", LoginField.Password)
                Return
            End If

            _busy = True
            SetInputsEnabled(False)
            _login.Text = "Checking..."
            ShowMessage("", isError:=False)

            Dim result As LoginResult
            Try
                result = Await Task.Run(Function() AuthService.Login(username, password))
            Catch ex As Exception
                result = LoginResult.Fail(Db.FriendlyMessage(ex), LoginField.None)
            End Try
            If IsDisposed Then Return

            If result.Success Then
                Session.SignIn(result.User)
                _login.Text = $"Welcome, {result.User.FirstName}!"
                Await Task.Delay(550)
                If IsDisposed Then Return
                DialogResult = DialogResult.OK
                Return
            End If

            _busy = False
            _login.Text = "Log in"
            If result.Field = LoginField.Both Then
                _failures += 1
                If _failures >= MaxTries Then
                    _lockUntil = DateTime.Now.AddSeconds(LockSeconds)
                    ShowMessage($"Too many wrong tries. Try again in {LockSeconds}s.", isError:=True)
                    _pass.Text = ""
                    Return
                End If
            End If
            SetInputsEnabled(True)
            ShowFieldError(result.Message, result.Field)
        End Sub

        Private Sub SetInputsEnabled(enabled As Boolean)
            _user.Enabled = enabled
            _pass.Enabled = enabled
            _login.Enabled = enabled
        End Sub

        Private Sub ShowFieldError(message As String, field As LoginField)
            ShowMessage(message, isError:=True)
            _user.HasError = (field = LoginField.Username OrElse field = LoginField.Both)
            _pass.HasError = (field = LoginField.Password OrElse field = LoginField.Both)
            If field = LoginField.Username Then
                _user.FocusInput()
            Else
                _pass.FocusInput()
                _pass.SelectAllText()
            End If
        End Sub

        Private Sub ShowMessage(text As String, isError As Boolean)
            _messageIsError = isError AndAlso text.Length > 0
            _message.ForeColor = If(isError, Theme.DangerFg, Theme.WarningFg)
            If _message.Text <> text Then _message.Text = text
        End Sub

        Private Sub ClearErrorFor(box As InputBox)
            If Not box.HasError Then Return
            box.HasError = False
            If Not _user.HasError AndAlso Not _pass.HasError AndAlso _lockUntil = DateTime.MinValue Then
                ShowMessage("", isError:=False)
                UpdateCapsHint()
            End If
        End Sub

        Private Sub UpdateCapsHint()
            If _messageIsError Then Return
            ShowMessage(If(IsKeyLocked(Keys.CapsLock), "Caps Lock is on.", ""), isError:=False)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _ticker.Dispose()
            MyBase.Dispose(disposing)
        End Sub

        ' =======================================================================
        ''' <summary>
        ''' Right column: rounded gradient panel with the rotating saying, three
        ''' highlights, and a tilted receipt illustration (wide windows only).
        ''' </summary>
        Private NotInheritable Class HeroPanel
            Inherits Control

            Private Shared ReadOnly Highlights As String()() = {
                New String() {ChrW(&HE7BF), "Quick checkout", "Big tiles, quick cash buttons, exact change."},
                New String() {ChrW(&HE8EF), "VAT made simple", "Senior and PWD discounts worked out for you."},
                New String() {ChrW(&HE72E), "Safe voids", "Every void needs an admin's approval."}}

            Private _saying As String = ""
            Private _alpha As Single = 1.0F
            Private _phase As Single

            ''' <summary>Seconds since start; drives the slow gradient drift and the floating receipt.</summary>
            Public Property Phase As Single
                Get
                    Return _phase
                End Get
                Set(value As Single)
                    _phase = value
                    If Visible Then Invalidate()
                End Set
            End Property

            Public Sub New()
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                SetStyle(ControlStyles.Selectable, False)
            End Sub

            Public Sub SetSaying(text As String, alpha As Single)
                If text = _saying AndAlso Math.Abs(alpha - _alpha) < 0.01F Then Return
                _saying = text
                _alpha = Math.Max(0.0F, Math.Min(1.0F, alpha))
                Invalidate(SayingRect())
            End Sub

            Private ReadOnly Property Pad As Integer
                Get
                    Return Theme.Dpi(44)
                End Get
            End Property

            Private Function ShowReceipt() As Boolean
                Return Width >= Theme.Dpi(640) AndAlso Height >= Theme.Dpi(520)
            End Function

            Private Function TextWidth() As Integer
                Return If(ShowReceipt(), CInt(Width * 0.56) - Pad, Width - Pad * 2)
            End Function

            Private Function SayingRect() As Rectangle
                Return New Rectangle(Pad, Pad + Theme.Dpi(52), TextWidth(), Theme.Dpi(132))
            End Function

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g = e.Graphics
                g.Clear(Theme.Canvas)
                Theme.HighQuality(g)
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit

                ' Rounded gradient body (dark top-left -> light bottom-right).
                Dim body As New RectangleF(0, 0, Width, Height)
                Using path = Theme.RoundedRect(body, Theme.Dpi(26))
                    Using lg As New LinearGradientBrush(body, Theme.SidebarStops(3), Theme.SidebarStops(0),
                                                     50.0F + 12.0F * CSng(Math.Sin(_phase * 2 * Math.PI / 16.0)))
                        Dim blend As New ColorBlend(4)
                        blend.Colors = {Theme.SidebarStops(3), Theme.SidebarStops(2), Theme.SidebarStops(1), Theme.SidebarStops(0)}
                        blend.Positions = {0.0F, 0.4F, 0.75F, 1.0F}
                        lg.InterpolationColors = blend
                        g.FillPath(lg, path)
                    End Using
                    g.SetClip(path)

                    ' Chip: "Today's thought"
                    Dim chipText = "Today's thought"
                    Dim chipW = TextRenderer.MeasureText(chipText, Theme.CaptionSemibold).Width + Theme.Dpi(34)
                    Dim chip As New RectangleF(Pad, Pad, chipW, Theme.Dpi(28))
                    Using cp = Theme.RoundedRect(chip, chip.Height / 2.0F), b As New SolidBrush(Color.FromArgb(46, Color.White))
                        g.FillPath(b, cp)
                    End Using
                    Using b As New SolidBrush(Theme.JadeLight)
                        g.FillEllipse(b, chip.X + Theme.Dpi(12), chip.Y + chip.Height / 2.0F - Theme.Dpi(3), Theme.Dpi(6), Theme.Dpi(6))
                    End Using
                    TextRenderer.DrawText(g, chipText, Theme.CaptionSemibold,
                        New Rectangle(CInt(chip.X) + Theme.Dpi(24), CInt(chip.Y), chipW, CInt(chip.Height)),
                        Color.White, TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)

                    ' The saying, large, fading between quotes.
                    Using f As New Font(Theme.FontNameSemibold, 21.0F),
                          b As New SolidBrush(Color.FromArgb(CInt(255 * _alpha), Color.White)),
                          sf As New StringFormat() With {.Trimming = StringTrimming.EllipsisWord}
                        g.DrawString(ChrW(&H201C) & _saying & ChrW(&H201D), f, b, SayingRect(), sf)
                    End Using

                    ' Highlights, stacked at the bottom-left.
                    Dim rowH = Theme.Dpi(58)
                    Dim y = Height - Pad - rowH * Highlights.Length + Theme.Dpi(6)
                    For Each hl In Highlights
                        Dim circle As New RectangleF(Pad, y + Theme.Dpi(4), Theme.Dpi(40), Theme.Dpi(40))
                        Using b As New SolidBrush(Color.FromArgb(185, Theme.Jade))
                            g.FillEllipse(b, circle)
                        End Using
                        TextRenderer.DrawText(g, hl(0), Theme.IconFont(12.0F), Rectangle.Round(circle), Color.White,
                            TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                        Dim tx = CInt(circle.Right) + Theme.Dpi(14)
                        Dim tw = TextWidth() - (tx - Pad)
                        TextRenderer.DrawText(g, hl(1), Theme.BodySemibold, New Rectangle(tx, y + Theme.Dpi(4), tw, Theme.Dpi(20)),
                            Color.White, TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis)
                        TextRenderer.DrawText(g, hl(2), Theme.Caption, New Rectangle(tx, y + Theme.Dpi(26), tw, Theme.Dpi(18)),
                            Color.FromArgb(&HF3, &HEA, &HE5), TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis)
                        y += rowH
                    Next

                    If ShowReceipt() Then DrawReceipt(g)
                    g.ResetClip()
                End Using
            End Sub

            ''' <summary>A tilted paper receipt: logo, item lines, total, thank-you.</summary>
            Private Sub DrawReceipt(g As Graphics)
                Dim rw = Theme.Dpi(230), rh = Theme.Dpi(318)
                Dim cx = CSng(Width * 0.78)
                Dim cy = CSng(Height * 0.5 + Math.Sin(_phase * 2 * Math.PI / 5.0) * Theme.Dpi(8))
                Dim state = g.Save()
                g.TranslateTransform(cx, cy)
                g.RotateTransform(-7.0F + 1.6F * CSng(Math.Sin(_phase * 2 * Math.PI / 8.0)))
                Dim x0 = -rw / 2.0F, y0 = -rh / 2.0F

                Using paper = ReceiptPath(x0, y0, rw, rh)
                    ' Shadow
                    For i = 1 To 5
                        Using m As New Matrix()
                            m.Translate(Theme.Dpi(3) + i, Theme.Dpi(6) + i * 2)
                            Using sh = DirectCast(paper.Clone(), GraphicsPath)
                                sh.Transform(m)
                                Using b As New SolidBrush(Color.FromArgb(14 - i * 2, 30, 20, 16))
                                    g.FillPath(b, sh)
                                End Using
                            End Using
                        End Using
                    Next
                    Using b As New SolidBrush(Color.FromArgb(250, 255, 255, 255))
                        g.FillPath(b, paper)
                    End Using
                End Using

                Dim px = x0 + Theme.Dpi(22), pw = rw - Theme.Dpi(44)
                Dim yy = y0 + Theme.Dpi(24)
                ' Mini logo + store name bar
                Dim tile As New RectangleF(-Theme.Dpi(15), yy, Theme.Dpi(30), Theme.Dpi(30))
                Using p = Theme.RoundedRect(tile, Theme.Dpi(8)), b As New SolidBrush(Theme.Primary)
                    g.FillPath(b, p)
                End Using
                Using f As New Font(Theme.FontNameSemibold, 10.0F), b As New SolidBrush(Color.White),
                      sf As New StringFormat() With {.Alignment = StringAlignment.Center, .LineAlignment = StringAlignment.Center}
                    g.DrawString("A", f, b, tile, sf)
                End Using
                yy += Theme.Dpi(42)
                Bar(g, -Theme.Dpi(50), yy, Theme.Dpi(100), Theme.Dpi(8), Theme.Border)
                yy += Theme.Dpi(14)
                Bar(g, -Theme.Dpi(34), yy, Theme.Dpi(68), Theme.Dpi(6), Theme.Tint)
                yy += Theme.Dpi(22)
                Dashed(g, px, yy, pw)
                yy += Theme.Dpi(16)

                ' Item lines: name bar left, price bar right.
                Dim widths = {0.52F, 0.38F, 0.6F, 0.44F}
                For Each wf In widths
                    Bar(g, px, yy, pw * wf, Theme.Dpi(7), Theme.Border)
                    Bar(g, px + pw - Theme.Dpi(40), yy, Theme.Dpi(40), Theme.Dpi(7), Theme.Tint)
                    yy += Theme.Dpi(18)
                Next
                yy += Theme.Dpi(2)
                Dashed(g, px, yy, pw)
                yy += Theme.Dpi(16)

                ' Total row.
                Using f As New Font(Theme.FontNameSemibold, 9.5F), b As New SolidBrush(Theme.TextPrimary)
                    g.DrawString("TOTAL", f, b, px - Theme.Dpi(2), yy - Theme.Dpi(4))
                End Using
                Bar(g, px + pw - Theme.Dpi(64), yy, Theme.Dpi(64), Theme.Dpi(10), Theme.Jade)
                yy += Theme.Dpi(34)

                Using f As New Font(Theme.FontNameSemibold, 9.0F), b As New SolidBrush(Theme.Primary),
                      sf As New StringFormat() With {.Alignment = StringAlignment.Center}
                    g.DrawString("THANK YOU, COME AGAIN!", f, b, New RectangleF(x0, yy, rw, Theme.Dpi(20)), sf)
                End Using
                g.Restore(state)
            End Sub

            Private Shared Function ReceiptPath(x As Single, y As Single, w As Single, h As Single) As GraphicsPath
                Dim teeth = Theme.Dpi(9)
                Dim r = Theme.Dpi(6)
                Dim path As New GraphicsPath()
                path.AddArc(x, y, r * 2, r * 2, 180, 90)
                path.AddArc(x + w - r * 2, y, r * 2, r * 2, 270, 90)
                path.AddLine(x + w, y + r, x + w, y + h - teeth)
                Dim n = Math.Max(4, CInt(Math.Round(w / Theme.Dpi(14))))
                Dim tw = w / n
                Dim pts As New List(Of PointF) From {New PointF(x + w, y + h - teeth)}
                For i = 0 To n - 1
                    pts.Add(New PointF(x + w - (i + 0.5F) * tw, y + h))
                    pts.Add(New PointF(x + w - (i + 1) * tw, y + h - teeth))
                Next
                path.AddLines(pts.ToArray())
                path.AddLine(x, y + h - teeth, x, y + r)
                path.CloseFigure()
                Return path
            End Function

            Private Shared Sub Bar(g As Graphics, x As Single, y As Single, w As Single, h As Single, c As Color)
                Using p = Theme.RoundedRect(New RectangleF(x, y, w, h), h / 2.0F), b As New SolidBrush(c)
                    g.FillPath(b, p)
                End Using
            End Sub

            Private Shared Sub Dashed(g As Graphics, x As Single, y As Single, w As Single)
                Using p As New Pen(Theme.Border, Math.Max(1.0F, Theme.Dpi(1) * 1.2F))
                    p.DashPattern = {4.0F, 3.0F}
                    g.DrawLine(p, x, y, x + w, y)
                End Using
            End Sub

        End Class

    End Class

End Namespace
