Imports System.Runtime.InteropServices

Namespace UI.Theming

    ''' <summary>
    ''' Helpers for the borderless main window: drag by any surface (with
    ''' Windows snap), double-click to maximize, and edge resizing.
    ''' </summary>
    Public Module WindowChrome

        Public Const WM_NCLBUTTONDOWN As Integer = &HA1
        Public Const HTCAPTION As Integer = 2
        Public Const HTLEFT As Integer = 10
        Public Const HTRIGHT As Integer = 11
        Public Const HTTOP As Integer = 12
        Public Const HTTOPLEFT As Integer = 13
        Public Const HTTOPRIGHT As Integer = 14
        Public Const HTBOTTOM As Integer = 15
        Public Const HTBOTTOMLEFT As Integer = 16
        Public Const HTBOTTOMRIGHT As Integer = 17

        <DllImport("user32.dll")>
        Private Function ReleaseCapture() As Boolean
        End Function

        <DllImport("user32.dll")>
        Private Function SendMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As IntPtr) As IntPtr
        End Function

        ''' <summary>Hands a mouse-down to Windows as if it hit the title bar or a frame edge.</summary>
        Public Sub BeginNonClient(form As Form, hitTest As Integer)
            If form Is Nothing Then Return
            ReleaseCapture()
            SendMessage(form.Handle, WM_NCLBUTTONDOWN, New IntPtr(hitTest), IntPtr.Zero)
        End Sub

        ''' <summary>Maximized = the monitor's working area, so the taskbar stays visible.</summary>
        Public Function MaximizedBoundsFor(scr As Screen) As Rectangle
            Dim wa = scr.WorkingArea
            Dim sb = scr.Bounds
            Return New Rectangle(wa.X - sb.X, wa.Y - sb.Y, wa.Width, wa.Height)
        End Function

        Public Sub ToggleMaximize(form As Form)
            If form Is Nothing Then Return
            form.WindowState = If(form.WindowState = FormWindowState.Maximized,
                                  FormWindowState.Normal, FormWindowState.Maximized)
        End Sub

        ''' <summary>
        ''' Makes a control act as a drag handle for its window:
        ''' press and drag to move, double-click to maximize / restore.
        ''' </summary>
        Public Sub MakeDragHandle(c As Control)
            AddHandler c.MouseDown,
                Sub(s, e)
                    If e.Button <> MouseButtons.Left Then Return
                    Dim f = c.FindForm()
                    If f Is Nothing OrElse f.FormBorderStyle <> FormBorderStyle.None Then Return
                    If e.Clicks >= 2 Then
                        ToggleMaximize(f)
                    Else
                        BeginNonClient(f, HTCAPTION)
                    End If
                End Sub
        End Sub

        ''' <summary>
        ''' Lets a borderless form be resized from its edges even where child
        ''' controls cover them (no visible thick frame needed).
        ''' </summary>
        Public NotInheritable Class EdgeResizer
            Implements IMessageFilter

            Private Const WM_MOUSEMOVE As Integer = &H200
            Private Const WM_LBUTTONDOWN As Integer = &H201

            Private ReadOnly _form As Form

            Public Sub New(form As Form)
                _form = form
            End Sub

            Private Function HitTest() As Integer
                If _form.WindowState <> FormWindowState.Normal Then Return 0
                Dim p = _form.PointToClient(Cursor.Position)
                Dim grip = Theme.Dpi(6)
                Dim w = _form.ClientSize.Width
                Dim h = _form.ClientSize.Height
                If p.X < 0 OrElse p.Y < 0 OrElse p.X >= w OrElse p.Y >= h Then Return 0
                Dim left = p.X < grip, right = p.X >= w - grip
                Dim top = p.Y < grip, bottom = p.Y >= h - grip
                If top AndAlso left Then Return HTTOPLEFT
                If top AndAlso right Then Return HTTOPRIGHT
                If bottom AndAlso left Then Return HTBOTTOMLEFT
                If bottom AndAlso right Then Return HTBOTTOMRIGHT
                If left Then Return HTLEFT
                If right Then Return HTRIGHT
                If top Then Return HTTOP
                If bottom Then Return HTBOTTOM
                Return 0
            End Function

            Public Function PreFilterMessage(ByRef m As Message) As Boolean Implements IMessageFilter.PreFilterMessage
                If m.Msg <> WM_MOUSEMOVE AndAlso m.Msg <> WM_LBUTTONDOWN Then Return False
                If _form.IsDisposed Then Return False
                Dim target = Control.FromHandle(m.HWnd)
                If target Is Nothing OrElse target.FindForm() IsNot _form Then Return False

                Dim ht = HitTest()
                If ht = 0 Then Return False

                Select Case ht
                    Case HTLEFT, HTRIGHT : Cursor.Current = Cursors.SizeWE
                    Case HTTOP, HTBOTTOM : Cursor.Current = Cursors.SizeNS
                    Case HTTOPLEFT, HTBOTTOMRIGHT : Cursor.Current = Cursors.SizeNWSE
                    Case Else : Cursor.Current = Cursors.SizeNESW
                End Select

                If m.Msg = WM_LBUTTONDOWN Then BeginNonClient(_form, ht)
                Return True
            End Function
        End Class

    End Module

    Public Enum CaptionKind
        Minimize
        Maximize
        Close
    End Enum

    ''' <summary>
    ''' Window button (minimize / maximize-restore / close) with a soft fade
    ''' on hover. Close fades to the Danger color.
    ''' </summary>
    Public Class CaptionButton
        Inherits Control

        Private ReadOnly _kind As CaptionKind
        Private ReadOnly _anim As New Timer() With {.Interval = 15}
        Private ReadOnly _tip As New ToolTip()
        Private _progress As Single   ' 0 = idle, 1 = fully hovered
        Private _hover As Boolean
        Private _pressed As Boolean
        Private _form As Form

        Public Sub New(kind As CaptionKind)
            _kind = kind
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            SetStyle(ControlStyles.Selectable, False)
            Size = Theme.Dpi(36, 30)
            BackColor = Theme.Surface
            Cursor = Cursors.Hand
            AddHandler _anim.Tick, AddressOf OnAnimTick
        End Sub

        Protected Overrides Sub OnParentChanged(e As EventArgs)
            MyBase.OnParentChanged(e)
            HookForm()
        End Sub

        Protected Overrides Sub OnHandleCreated(e As EventArgs)
            MyBase.OnHandleCreated(e)
            HookForm()
        End Sub

        Private Sub HookForm()
            Dim f = FindForm()
            If f Is _form Then Return
            If _form IsNot Nothing Then RemoveHandler _form.Resize, AddressOf OnFormResize
            _form = f
            If _form IsNot Nothing Then AddHandler _form.Resize, AddressOf OnFormResize
            UpdateTip()
        End Sub

        Private Sub OnFormResize(sender As Object, e As EventArgs)
            ' Window state changed (e.g. restored from the taskbar): reset hover.
            _hover = False
            _pressed = False
            _progress = 0
            UpdateTip()
            Invalidate()
        End Sub

        Private Function IsMaximized() As Boolean
            Return _form IsNot Nothing AndAlso _form.WindowState = FormWindowState.Maximized
        End Function

        Private Sub UpdateTip()
            Dim t As String
            Select Case _kind
                Case CaptionKind.Minimize : t = "Minimize"
                Case CaptionKind.Maximize : t = If(IsMaximized(), "Restore down", "Maximize")
                Case Else : t = "Close"
            End Select
            _tip.SetToolTip(Me, t)
        End Sub

        Protected Overrides Sub OnMouseEnter(e As EventArgs)
            MyBase.OnMouseEnter(e)
            _hover = True
            _anim.Start()
        End Sub

        Protected Overrides Sub OnMouseLeave(e As EventArgs)
            MyBase.OnMouseLeave(e)
            _hover = False
            _pressed = False
            _anim.Start()
        End Sub

        Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
            MyBase.OnMouseDown(e)
            If e.Button = MouseButtons.Left Then _pressed = True : Invalidate()
        End Sub

        Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
            MyBase.OnMouseUp(e)
            Dim wasPressed = _pressed
            _pressed = False
            Invalidate()
            If e.Button <> MouseButtons.Left OrElse Not wasPressed OrElse Not ClientRectangle.Contains(e.Location) Then Return
            If _form Is Nothing Then Return
            Select Case _kind
                Case CaptionKind.Minimize : _form.WindowState = FormWindowState.Minimized
                Case CaptionKind.Maximize : WindowChrome.ToggleMaximize(_form)
                Case CaptionKind.Close : _form.Close()
            End Select
        End Sub

        Private Sub OnAnimTick(sender As Object, e As EventArgs)
            Const [Step] As Single = 0.12F
            _progress = If(_hover, Math.Min(1.0F, _progress + [Step]), Math.Max(0.0F, _progress - [Step]))
            If (_hover AndAlso _progress >= 1.0F) OrElse (Not _hover AndAlso _progress <= 0.0F) Then _anim.Stop()
            Invalidate()
        End Sub

        Private Shared Function Mix(a As Color, b As Color, t As Single) As Color
            Return Color.FromArgb(CInt(a.R + (CInt(b.R) - a.R) * t),
                                  CInt(a.G + (CInt(b.G) - a.G) * t),
                                  CInt(a.B + (CInt(b.B) - a.B) * t))
        End Function

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            g.Clear(BackColor)
            Theme.HighQuality(g)

            Dim hoverBg, hoverFg As Color
            If _kind = CaptionKind.Close Then
                hoverBg = If(_pressed, Theme.DangerHover, Theme.DangerFg)
                hoverFg = Color.White
            Else
                hoverBg = If(_pressed, Theme.TintPressed, Theme.Tint)
                hoverFg = Theme.TextPrimary
            End If

            ' Eased fade.
            Dim t = _progress * _progress * (3.0F - 2.0F * _progress)
            If t > 0 Then
                Dim r As New RectangleF(0.5F, 0.5F, Width - 1.0F, Height - 1.0F)
                Using path = Theme.RoundedRect(r, r.Height / 2.0F),
                      b As New SolidBrush(Color.FromArgb(CInt(255 * t), hoverBg))
                    g.FillPath(b, path)
                End Using
            End If

            Dim glyph As String
            Select Case _kind
                Case CaptionKind.Minimize : glyph = ChrW(&HE921)
                Case CaptionKind.Maximize : glyph = If(IsMaximized(), ChrW(&HE923), ChrW(&HE922))
                Case Else : glyph = ChrW(&HE8BB)
            End Select
            TextRenderer.DrawText(g, glyph, Theme.IconFont(8.0F), ClientRectangle, Mix(Theme.TextMuted, hoverFg, t),
                TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                _anim.Dispose()
                _tip.Dispose()
                If _form IsNot Nothing Then RemoveHandler _form.Resize, AddressOf OnFormResize
            End If
            MyBase.Dispose(disposing)
        End Sub

    End Class
    ''' <summary>
    ''' The window buttons grouped in one white capsule (hairline border).
    ''' Used by the main header (minimize / maximize / close) and the login
    ''' screen (minimize / close).
    ''' </summary>
    Public Class WindowCapsule
        Inherits Control

        Private ReadOnly _buttons As New List(Of CaptionButton)

        Public Sub New(ParamArray kinds As CaptionKind())
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            SetStyle(ControlStyles.Selectable, False)
            For Each k In kinds
                Dim b As New CaptionButton(k)
                _buttons.Add(b)
                Controls.Add(b)
            Next
            Dim w = _buttons.Sum(Function(b) b.Width) + PadX * 2
            Dim h = If(_buttons.Count = 0, Theme.Dpi(30), _buttons(0).Height) + PadY * 2
            Size = New Size(w, h)
        End Sub

        Private Shared ReadOnly Property PadX As Integer
            Get
                Return Theme.Dpi(9)
            End Get
        End Property

        Private Shared ReadOnly Property PadY As Integer
            Get
                Return Theme.Dpi(3)
            End Get
        End Property

        Protected Overrides Sub OnLayout(e As LayoutEventArgs)
            MyBase.OnLayout(e)
            Dim x = PadX
            For Each b In _buttons
                b.Location = New Point(x, PadY)
                x += b.Width
            Next
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            g.Clear(Theme.BackOf(Me))
            Theme.HighQuality(g)
            Dim r As New RectangleF(0.5F, 0.5F, Width - 1.0F, Height - 1.0F)
            Using path = Theme.RoundedRect(r, r.Height / 2.0F)
                Using b As New SolidBrush(Theme.Surface)
                    g.FillPath(b, path)
                End Using
                Using p As New Pen(Theme.Border)
                    g.DrawPath(p, path)
                End Using
            End Using
        End Sub

    End Class

End Namespace
