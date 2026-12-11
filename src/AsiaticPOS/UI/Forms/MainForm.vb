Imports AsiaticPOS.Models
Imports AsiaticPOS.Services
Imports AsiaticPOS.UI.Theming
Imports AsiaticPOS.UI.Views

Namespace UI.Forms

    ''' <summary>
    ''' Main shell (plan.md screen 2): gradient sidebar + header + a content
    ''' panel that swaps UserControl views. Views are created on first visit
    ''' and cached. The menu shows only the screens the signed-in user's role
    ''' may open (RoleAccess, plan.md section 4). Log out closes this window
    ''' with LoggedOut = True so Program shows the login screen again.
    ''' </summary>
    Public Class MainForm
        Inherits Form

        ''' <summary>One sidebar entry and how to build its view.</summary>
        Public NotInheritable Class NavEntry
            Public Sub New(key As String, title As String, glyph As String, factory As Func(Of Control))
                Me.Key = key
                Me.Title = title
                Me.Glyph = glyph
                Me.Factory = factory
            End Sub
            Public ReadOnly Property Key As String
            Public ReadOnly Property Title As String
            Public ReadOnly Property Glyph As String
            Public ReadOnly Property Factory As Func(Of Control)
        End Class

        Private ReadOnly _sidebar As New GradientPanel()
        Private ReadOnly _header As New HeaderBar()
        Private ReadOnly _content As New Panel()
        Private ReadOnly _logout As New NavItem()

        Private ReadOnly _entries As New List(Of NavEntry)
        Private ReadOnly _navItems As New List(Of NavItem)
        Private ReadOnly _views As New Dictionary(Of String, Control)
        Private _currentKey As String = ""

        ''' <summary>True when the user chose Log out (not just closed the window).</summary>
        Public ReadOnly Property LoggedOut As Boolean

        ''' <summary>Opens the shell for the user in Session.</summary>
        Public Sub New()
            Me.New(Session.CurrentUser)
        End Sub

        Public Sub New(user As User)
            If user Is Nothing Then Throw New InvalidOperationException("Sign in before opening the main window.")
            AutoScaleMode = AutoScaleMode.None
            Text = "Asiatic Food POS"
            Font = Theme.Body
            ' Custom chrome: no Windows title bar. The header carries the window
            ' buttons; BackColor shows as a 1px frame when not maximized.
            FormBorderStyle = FormBorderStyle.None
            BackColor = Theme.Border
            ForeColor = Theme.TextPrimary
            StartPosition = FormStartPosition.Manual
            MinimumSize = Theme.Dpi(1100, 680)
            ' Restored size: 1280x800, but never larger than 92% of the screen.
            Dim startScreen = Screen.FromPoint(Cursor.Position)
            Dim wa = startScreen.WorkingArea
            Size = New Size(Math.Max(MinimumSize.Width, Math.Min(Theme.Dpi(1280), CInt(wa.Width * 0.92))),
                            Math.Max(MinimumSize.Height, Math.Min(Theme.Dpi(800), CInt(wa.Height * 0.92))))
            Location = New Point(wa.X + (wa.Width - Width) \ 2, wa.Y + (wa.Height - Height) \ 2)
            UpdateMaximizedBounds(startScreen)
            WindowState = FormWindowState.Maximized
            KeyPreview = True
            DoubleBuffered = True

            ' Sidebar (logo block lines up with the header's center)
            _sidebar.Dock = DockStyle.Left
            _sidebar.Width = Theme.Dpi(240)
            _sidebar.Padding = New Padding(Theme.Dpi(16), Theme.Dpi(8), Theme.Dpi(16), Theme.Dpi(20))

            _logout.Text = "Log out"
            _logout.Glyph = ChrW(&HE7E8) ' Power
            _logout.Dock = DockStyle.Bottom
            AddHandler _logout.Click, Sub() ConfirmLogOut()

            ' Header + content
            _header.Dock = DockStyle.Top
            _header.SetUser(user.FullName, user.RoleText)
            _user = user

            _content.Dock = DockStyle.Fill
            _content.BackColor = Theme.Canvas
            _content.Padding = New Padding(Theme.Dpi(28), Theme.Dpi(10), Theme.Dpi(20), Theme.Dpi(24))

            ' Dock order: Fill must be added first (front), then Top, then Left.
            Controls.Add(_content)
            Controls.Add(_header)
            Controls.Add(_sidebar)

            SetMenu(MenuFor(user.Role))
            _resizer = New WindowChrome.EdgeResizer(Me)
        End Sub

        Private ReadOnly _resizer As WindowChrome.EdgeResizer
        Private ReadOnly _user As User

        Protected Overrides Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            ShowToast($"Welcome, {_user.FirstName}! You're signed in as {_user.RoleText.ToLowerInvariant()}.", ToastKind.Info)
        End Sub

        ''' <summary>
        ''' App-wide shortcut: F12 opens the selling screen from anywhere (on it,
        ''' PosView handles F12 itself and opens Pay). F2 / Esc are handled by each screen.
        ''' </summary>
        Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
            If keyData = Keys.F12 AndAlso _currentKey <> Screens.Pos AndAlso RoleAccess.CanOpen(_user.Role, Screens.Pos) Then
                ShowView(Screens.Pos)
                Return True
            End If
            Return MyBase.ProcessCmdKey(msg, keyData)
        End Function

        ''' <summary>Re-reads the signed-in user's name and role into the header chip.</summary>
        Public Sub RefreshUserChip()
            Dim u = If(Session.CurrentUser, _user)
            _header.SetUser(u.FullName, u.RoleText)
        End Sub

        ''' <summary>Asks first (Yes / No), and warns when the selling screen has an unpaid order.</summary>
        Public Sub ConfirmLogOut()
            Dim pos = _views.Values.OfType(Of PosView)().FirstOrDefault()
            Dim pieces = If(pos Is Nothing, 0, pos.OpenOrderPieces)
            Dim message = If(pieces > 0,
                $"The current order ({pieces} pc{If(pieces = 1, "", "s")}) has not been paid and will be cleared. Hold it first if you still need it.",
                "You'll go back to the login screen.")
            If ConfirmDialog.Ask(Me, "Log out?", message, "Log out", danger:=pieces > 0) Then LogOut()
        End Sub

        ''' <summary>Ends the session and closes the shell; Program shows the login again.</summary>
        Public Sub LogOut()
            _LoggedOut = True
            Session.SignOut()
            Close()
        End Sub

        Protected Overrides ReadOnly Property CreateParams As CreateParams
            Get
                ' Keep minimize/maximize behavior (taskbar click, animations,
                ' Win+arrow) and a soft shadow on a borderless window.
                Const WS_MINIMIZEBOX As Integer = &H20000
                Const WS_MAXIMIZEBOX As Integer = &H10000
                Const WS_SYSMENU As Integer = &H80000
                Const CS_DROPSHADOW As Integer = &H20000
                Dim cp = MyBase.CreateParams
                cp.Style = cp.Style Or WS_MINIMIZEBOX Or WS_MAXIMIZEBOX Or WS_SYSMENU
                cp.ClassStyle = cp.ClassStyle Or CS_DROPSHADOW
                Return cp
            End Get
        End Property

        ''' <summary>Maximized = the monitor's working area, so the taskbar stays visible.</summary>
        Private Sub UpdateMaximizedBounds(scr As Screen)
            Dim wa = scr.WorkingArea
            Dim sb = scr.Bounds
            MaximizedBounds = New Rectangle(wa.X - sb.X, wa.Y - sb.Y, wa.Width, wa.Height)
        End Sub

        Protected Overrides Sub OnHandleCreated(e As EventArgs)
            MyBase.OnHandleCreated(e)
            If _resizer IsNot Nothing Then Application.AddMessageFilter(_resizer)
        End Sub

        Protected Overrides Sub OnHandleDestroyed(e As EventArgs)
            If _resizer IsNot Nothing Then Application.RemoveMessageFilter(_resizer)
            MyBase.OnHandleDestroyed(e)
        End Sub

        Protected Overrides Sub OnMove(e As EventArgs)
            MyBase.OnMove(e)
            If WindowState = FormWindowState.Normal Then UpdateMaximizedBounds(Screen.FromControl(Me))
        End Sub

        Protected Overrides Sub OnSizeChanged(e As EventArgs)
            MyBase.OnSizeChanged(e)
            ' 1px frame only when the window floats.
            Dim pad = If(WindowState = FormWindowState.Normal, 1, 0)
            If Padding.All <> pad Then Padding = New Padding(pad)
        End Sub

        ''' <summary>Every screen, in sidebar order (placeholders until each phase lands).</summary>
        Public Shared Function AllScreens() As List(Of NavEntry)
            Return New List(Of NavEntry) From {
                New NavEntry(Screens.Dashboard, "Dashboard", ChrW(&HE80F), Function() New DashboardView()),
                New NavEntry(Screens.Pos, "Point of sale", ChrW(&HE7BF), Function() New PosView()),
                New NavEntry(Screens.Sales, "Sales", ChrW(&HE8A5), Function() New SalesView()),
                New NavEntry(Screens.Products, "Products", ChrW(&HE719), Function() New ProductsView()),
                New NavEntry(Screens.Reports, "Reports", ChrW(&HE9D2), Function() New ReportsView()),
                New NavEntry(Screens.Users, "Users", ChrW(&HE716), Function() New UsersView()),
                New NavEntry(Screens.Settings, "Settings", ChrW(&HE713), Function() New SettingsView())}
        End Function

        ''' <summary>
        ''' The sidebar for a role (plan.md section 4). Admin: all seven screens,
        ''' opening on Dashboard. Cashier: Point of sale and Sales, opening on POS.
        ''' </summary>
        Public Shared Function MenuFor(role As UserRole) As List(Of NavEntry)
            Return AllScreens().Where(Function(s) RoleAccess.CanOpen(role, s.Key)).ToList()
        End Function

        Private Shared Function Placeholder(key As String, title As String, glyph As Integer, line As String) As NavEntry
            Dim g = ChrW(glyph)
            Return New NavEntry(key, title, g, Function() New PlaceholderView(title, g, line))
        End Function

        ''' <summary>Rebuilds the sidebar menu and opens the first entry.</summary>
        Public Sub SetMenu(entries As IEnumerable(Of NavEntry))
            _sidebar.SuspendLayout()
            Dim old = _sidebar.Controls.Cast(Of Control)().Where(Function(c) c IsNot _logout).ToList()
            _sidebar.Controls.Clear()
            For Each c In old
                c.Dispose()
            Next
            For Each v In _views.Values
                v.Dispose()
            Next
            _views.Clear()
            _entries.Clear()
            _navItems.Clear()
            _currentKey = ""

            _entries.AddRange(entries)
            For Each entry In _entries
                Dim item As New NavItem() With {.Key = entry.Key, .Text = entry.Title, .Glyph = entry.Glyph, .Dock = DockStyle.Top}
                AddHandler item.Click, Sub(s, e) ShowView(DirectCast(s, NavItem).Key)
                _navItems.Add(item)
            Next

            Dim logo As New SidebarLogo() With {.Dock = DockStyle.Top}
            Dim gapAfterLogo As New Panel() With {.Dock = DockStyle.Top, .Height = Theme.Dpi(30), .BackColor = Color.Transparent}
            WindowChrome.MakeDragHandle(gapAfterLogo)

            ' Top-docked controls stack in reverse add order, so add bottom-up.
            _sidebar.Controls.Add(_logout)
            For i = _navItems.Count - 1 To 0 Step -1
                _sidebar.Controls.Add(_navItems(i))
            Next
            _sidebar.Controls.Add(gapAfterLogo)
            _sidebar.Controls.Add(logo)
            _sidebar.ResumeLayout(True)

            If _entries.Count > 0 Then ShowView(_entries(0).Key)
        End Sub

        ''' <summary>Swaps the content panel to the view with this key.</summary>
        Public Sub ShowView(key As String)
            ' Defense in depth: never open a screen the role may not see.
            If Not RoleAccess.CanOpen(_user.Role, key) Then Return
            Dim entry = _entries.FirstOrDefault(Function(x) x.Key = key)
            If entry Is Nothing Then Return

            Dim view As Control = Nothing
            If Not _views.TryGetValue(key, view) Then
                view = entry.Factory.Invoke()
                view.Dock = DockStyle.Fill
                view.Visible = False
                _views(key) = view
                _content.Controls.Add(view)
            End If

            If key <> _currentKey Then
                _content.SuspendLayout()
                view.Visible = True
                view.BringToFront()
                For Each other In _views
                    If other.Key <> key Then other.Value.Visible = False
                Next
                _content.ResumeLayout(True)
                _currentKey = key
            End If

            _header.PageTitle = entry.Title
            For Each item In _navItems
                item.IsActive = (item.Key = key)
            Next
            TryCast(view, IPageView)?.OnNavigatedTo()
        End Sub

        Public ReadOnly Property CurrentViewKey As String
            Get
                Return _currentKey
            End Get
        End Property

        ''' <summary>Shows a toast at the top-right of the content area.</summary>
        Public Sub ShowToast(message As String, Optional kind As ToastKind = ToastKind.Success)
            If Not IsHandleCreated OrElse WindowState = FormWindowState.Minimized Then Return
            Toast.Notify(Me, _content.RectangleToScreen(_content.ClientRectangle), message, kind)
        End Sub

    End Class

End Namespace
