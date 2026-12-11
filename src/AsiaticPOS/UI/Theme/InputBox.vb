Imports System.Runtime.InteropServices

Namespace UI.Theming

    ''' <summary>
    ''' Rounded text field: optional icon on the left, borderless TextBox
    ''' inside, optional show/hide eye for passwords. Border turns Primary on
    ''' focus and Danger when HasError is set.
    ''' </summary>
    Public Enum NumericKind
        None
        WholeNumber
        Money
    End Enum

    Public Class InputBox
        Inherits Control

        <DllImport("user32.dll", CharSet:=CharSet.Unicode)>
        Private Shared Function SendMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As String) As IntPtr
        End Function
        Private Const EM_SETCUEBANNER As Integer = &H1501

        Private ReadOnly _box As New TextBox()
        Private ReadOnly _eye As New EyeToggle()
        Private _glyph As String = ""
        Private _isPassword As Boolean
        Private _hasError As Boolean
        Private _placeholder As String = ""
        Private _hover As Boolean

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            SetStyle(ControlStyles.Selectable, False)
            Height = Theme.Dpi(46)
            Width = Theme.Dpi(300)
            Cursor = Cursors.IBeam

            _box.BorderStyle = BorderStyle.None
            _box.BackColor = Theme.Surface
            _box.ForeColor = Theme.TextPrimary
            _box.Font = New Font(Theme.FontName, 10.5F)
            AddHandler _box.GotFocus, Sub() Invalidate()
            AddHandler _box.LostFocus, Sub() Invalidate()
            AddHandler _box.TextChanged, Sub() OnTextChanged(EventArgs.Empty)
            AddHandler _box.KeyDown, Sub(s, e) OnKeyDown(e)
            AddHandler _box.KeyUp, Sub(s, e) OnKeyUp(e)
            AddHandler _box.KeyPress, AddressOf FilterKeys
            AddHandler _box.MouseEnter, Sub() SetHover(True)
            AddHandler _box.MouseLeave, Sub() SetHover(ClientRectangle.Contains(PointToClient(Cursor.Position)))

            _eye.Visible = False
            AddHandler _eye.Click, Sub()
                                       _eye.Revealed = Not _eye.Revealed
                                       _box.UseSystemPasswordChar = Not _eye.Revealed
                                       _box.Focus()
                                       _box.SelectionStart = _box.TextLength
                                   End Sub

            Controls.Add(_box)
            Controls.Add(_eye)
        End Sub

        ''' <summary>The inner TextBox (for focus, selection, key handling).</summary>
        Public ReadOnly Property TextBox As TextBox
            Get
                Return _box
            End Get
        End Property

        Public Overrides Property Text As String
            Get
                Return _box.Text
            End Get
            Set(value As String)
                _box.Text = value
            End Set
        End Property

        ''' <summary>Segoe MDL2 Assets glyph on the left (empty = none).</summary>
        Public Property Glyph As String
            Get
                Return _glyph
            End Get
            Set(value As String)
                _glyph = If(value, "")
                PerformLayout()
                Invalidate()
            End Set
        End Property

        ''' <summary>Hides the text and shows the eye button.</summary>
        Public Property IsPassword As Boolean
            Get
                Return _isPassword
            End Get
            Set(value As Boolean)
                _isPassword = value
                _box.UseSystemPasswordChar = value
                _eye.Revealed = False
                _eye.Visible = value
                PerformLayout()
            End Set
        End Property

        Public Property HasError As Boolean
            Get
                Return _hasError
            End Get
            Set(value As Boolean)
                If _hasError = value Then Return
                _hasError = value
                Invalidate()
            End Set
        End Property

        ''' <summary>Grey hint text shown while the box is empty.</summary>
        Public Property Placeholder As String
            Get
                Return _placeholder
            End Get
            Set(value As String)
                _placeholder = If(value, "")
                ApplyPlaceholder()
            End Set
        End Property

        ''' <summary>None, whole numbers only, or money (digits + one dot, 2 decimals).</summary>
        Public Property Numeric As NumericKind = NumericKind.None

        ''' <summary>Text shown at the left inside the box before the input (e.g. "₱"), drawn instead of a glyph.</summary>
        Public Property Prefix As String = ""

        Private Sub FilterKeys(sender As Object, e As KeyPressEventArgs)
            If Numeric = NumericKind.None OrElse Char.IsControl(e.KeyChar) Then Return
            If Char.IsDigit(e.KeyChar) Then
                If Numeric = NumericKind.Money Then
                    ' At most 2 digits after the dot (unless replacing a selection).
                    Dim dot = _box.Text.IndexOf("."c)
                    If dot >= 0 AndAlso _box.SelectionStart > dot AndAlso _box.SelectionLength = 0 AndAlso
                       _box.Text.Length - dot - 1 >= 2 Then e.Handled = True
                End If
                Return
            End If
            If Numeric = NumericKind.Money AndAlso e.KeyChar = "."c AndAlso Not _box.Text.Contains(".") Then Return
            e.Handled = True
        End Sub

        Public Property MaxLength As Integer
            Get
                Return _box.MaxLength
            End Get
            Set(value As Integer)
                _box.MaxLength = value
            End Set
        End Property

        Public Sub FocusInput()
            _box.Focus()
        End Sub

        Public Sub SelectAllText()
            _box.SelectAll()
        End Sub

        Private Sub ApplyPlaceholder()
            If _box.IsHandleCreated Then SendMessage(_box.Handle, EM_SETCUEBANNER, New IntPtr(1), _placeholder)
        End Sub

        Protected Overrides Sub OnHandleCreated(e As EventArgs)
            MyBase.OnHandleCreated(e)
            AddHandler _box.HandleCreated, Sub() ApplyPlaceholder()
            ApplyPlaceholder()
        End Sub

        Private Sub SetHover(value As Boolean)
            If _hover = value Then Return
            _hover = value
            Invalidate()
        End Sub

        Protected Overrides Sub OnMouseEnter(e As EventArgs)
            MyBase.OnMouseEnter(e)
            SetHover(True)
        End Sub

        Protected Overrides Sub OnMouseLeave(e As EventArgs)
            MyBase.OnMouseLeave(e)
            SetHover(ClientRectangle.Contains(PointToClient(Cursor.Position)))
        End Sub

        Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
            MyBase.OnMouseDown(e)
            _box.Focus()
        End Sub

        Protected Overrides Sub OnEnabledChanged(e As EventArgs)
            MyBase.OnEnabledChanged(e)
            _box.Enabled = Enabled
            _eye.Enabled = Enabled
            Invalidate()
        End Sub

        Protected Overrides Sub OnLayout(e As LayoutEventArgs)
            MyBase.OnLayout(e)
            Dim left = If(_glyph.Length > 0 OrElse Prefix.Length > 0, Theme.Dpi(40), Theme.Dpi(14))
            Dim right = If(_isPassword, Theme.Dpi(44), Theme.Dpi(14))
            _box.Width = Math.Max(10, Width - left - right)
            _box.Location = New Point(left, (Height - _box.Height) \ 2)
            _eye.Size = New Size(Theme.Dpi(36), Height - Theme.Dpi(10))
            _eye.Location = New Point(Width - Theme.Dpi(4) - _eye.Width, Theme.Dpi(5))
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            g.Clear(Theme.BackOf(Me))
            Theme.HighQuality(g)

            Dim focused = _box.Focused
            Dim border As Color
            Dim penW As Single = 1.0F
            If _hasError Then
                border = Theme.DangerFg : penW = 1.5F
            ElseIf focused Then
                border = Theme.Jade : penW = 1.5F
            ElseIf _hover AndAlso Enabled Then
                border = Theme.Accent
            Else
                border = Theme.Border
            End If

            Dim inset = penW / 2.0F
            Dim r As New RectangleF(inset, inset, Width - penW, Height - penW)
            Using path = Theme.RoundedRect(r, Theme.Dpi(10))
                Using b As New SolidBrush(Theme.Surface)
                    g.FillPath(b, path)
                End Using
                Using p As New Pen(border, penW)
                    g.DrawPath(p, path)
                End Using
            End Using

            If Prefix.Length > 0 AndAlso _glyph.Length = 0 Then
                TextRenderer.DrawText(g, Prefix, Theme.BodySemibold, New Rectangle(Theme.Dpi(12), 0, Theme.Dpi(24), Height),
                    If(focused, Theme.Jade, Theme.TextMuted), TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
            End If
            If _glyph.Length > 0 Then
                Dim iconColor = If(_hasError, Theme.DangerFg, If(focused, Theme.Jade, Theme.TextMuted))
                TextRenderer.DrawText(g, _glyph, Theme.IconFont(11.0F), New Rectangle(Theme.Dpi(12), 0, Theme.Dpi(22), Height),
                    iconColor, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
            End If
        End Sub

        ''' <summary>The show/hide password button.</summary>
        Private NotInheritable Class EyeToggle
            Inherits Control

            Private _revealed As Boolean
            Private _hover As Boolean
            Private ReadOnly _tip As New ToolTip()

            Public Sub New()
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                SetStyle(ControlStyles.Selectable, False)
                Cursor = Cursors.Hand
                _tip.SetToolTip(Me, "Show password")
            End Sub

            Public Property Revealed As Boolean
                Get
                    Return _revealed
                End Get
                Set(value As Boolean)
                    _revealed = value
                    _tip.SetToolTip(Me, If(value, "Hide password", "Show password"))
                    Invalidate()
                End Set
            End Property

            Protected Overrides Sub OnMouseEnter(e As EventArgs)
                MyBase.OnMouseEnter(e)
                _hover = True
                Invalidate()
            End Sub

            Protected Overrides Sub OnMouseLeave(e As EventArgs)
                MyBase.OnMouseLeave(e)
                _hover = False
                Invalidate()
            End Sub

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g = e.Graphics
                g.Clear(Theme.Surface)
                Theme.HighQuality(g)
                If _hover Then
                    Using path = Theme.RoundedRect(New RectangleF(0, 0, Width, Height), Theme.Dpi(8)),
                          b As New SolidBrush(Theme.JadeSoft)
                        g.FillPath(b, path)
                    End Using
                End If
                ' E7B3 = eye (show), ED1A = eye with slash (hide).
                Dim glyph = If(_revealed, ChrW(&HED1A), ChrW(&HE7B3))
                TextRenderer.DrawText(g, glyph, Theme.IconFont(11.0F), ClientRectangle,
                    If(_revealed OrElse _hover, Theme.Jade, Theme.TextMuted),
                    TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
            End Sub

            Protected Overrides Sub Dispose(disposing As Boolean)
                If disposing Then _tip.Dispose()
                MyBase.Dispose(disposing)
            End Sub
        End Class

    End Class

End Namespace
