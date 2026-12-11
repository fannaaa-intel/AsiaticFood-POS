Namespace UI.Theming

    ''' <summary>
    ''' A pill of 2-4 options (e.g. Cash | GCash). The white thumb slides to
    ''' the chosen option; each option may have a glyph. Arrow keys move,
    ''' click picks. Raises SelectionChanged.
    ''' </summary>
    Public Class SegmentedControl
        Inherits Control

        Private ReadOnly _options As New List(Of (Text As String, Glyph As String))
        Private _selected As Integer
        Private _hover As Integer = -1
        Private _thumbX As Single = -1
        Private ReadOnly _anim As New Timer() With {.Interval = 15}

        Public Event SelectionChanged As EventHandler

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw Or ControlStyles.Selectable, True)
            TabStop = True
            Cursor = Cursors.Hand
            Height = Theme.Dpi(48)
            AddHandler _anim.Tick, Sub()
                                       Dim target = SegmentRect(_selected).X
                                       _thumbX += (target - _thumbX) * 0.3F
                                       If Math.Abs(target - _thumbX) < 0.5F Then _thumbX = target : _anim.Stop()
                                       Invalidate()
                                   End Sub
        End Sub

        Public Sub AddOption(text As String, Optional glyph As String = "")
            _options.Add((text, If(glyph, "")))
            Invalidate()
        End Sub

        Public Property SelectedIndex As Integer
            Get
                Return _selected
            End Get
            Set(value As Integer)
                If value < 0 OrElse value >= _options.Count OrElse value = _selected Then Return
                _selected = value
                If IsHandleCreated AndAlso Visible Then _anim.Start() Else _thumbX = -1
                Invalidate()
                RaiseEvent SelectionChanged(Me, EventArgs.Empty)
            End Set
        End Property

        Private Function SegmentRect(i As Integer) As RectangleF
            Dim pad = Theme.Dpi(4)
            Dim n = Math.Max(1, _options.Count)
            Dim w = (Width - pad * 2) / CSng(n)
            Return New RectangleF(pad + i * w, pad, w, Height - pad * 2)
        End Function

        Private Function IndexAt(p As Point) As Integer
            For i = 0 To _options.Count - 1
                If SegmentRect(i).Contains(p) Then Return i
            Next
            Return -1
        End Function

        Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
            MyBase.OnMouseMove(e)
            Dim i = IndexAt(e.Location)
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
            Dim i = IndexAt(e.Location)
            If i >= 0 Then SelectedIndex = i
        End Sub

        Protected Overrides Function IsInputKey(keyData As Keys) As Boolean
            Return keyData = Keys.Left OrElse keyData = Keys.Right OrElse MyBase.IsInputKey(keyData)
        End Function

        Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
            MyBase.OnKeyDown(e)
            If e.KeyCode = Keys.Left Then SelectedIndex = Math.Max(0, _selected - 1) : e.Handled = True
            If e.KeyCode = Keys.Right Then SelectedIndex = Math.Min(_options.Count - 1, _selected + 1) : e.Handled = True
        End Sub

        Protected Overrides Sub OnGotFocus(e As EventArgs)
            MyBase.OnGotFocus(e)
            Invalidate()
        End Sub

        Protected Overrides Sub OnLostFocus(e As EventArgs)
            MyBase.OnLostFocus(e)
            Invalidate()
        End Sub

        Protected Overrides Sub OnSizeChanged(e As EventArgs)
            MyBase.OnSizeChanged(e)
            _thumbX = -1
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            g.Clear(Theme.BackOf(Me))
            Theme.HighQuality(g)
            If _options.Count = 0 Then Return

            Dim outer As New RectangleF(0.5F, 0.5F, Width - 1.0F, Height - 1.0F)
            Using path = Theme.RoundedRect(outer, Theme.Dpi(12)), b As New SolidBrush(Theme.Tint), p As New Pen(If(Focused AndAlso ShowFocusCues, Theme.Jade, Theme.Border))
                g.FillPath(b, path)
                g.DrawPath(p, path)
            End Using

            Dim sel = SegmentRect(_selected)
            If _thumbX < 0 Then _thumbX = sel.X
            Dim thumb As New RectangleF(_thumbX, sel.Y, sel.Width, sel.Height)
            Using shadow = Theme.RoundedRect(New RectangleF(thumb.X, thumb.Y + 1, thumb.Width, thumb.Height), Theme.Dpi(9)),
                  b As New SolidBrush(Color.FromArgb(22, Theme.TextPrimary))
                g.FillPath(b, shadow)
            End Using
            Using path = Theme.RoundedRect(thumb, Theme.Dpi(9)), b As New SolidBrush(Theme.Surface), p As New Pen(Theme.Border)
                g.FillPath(b, path)
                g.DrawPath(p, path)
            End Using

            For i = 0 To _options.Count - 1
                Dim r = Rectangle.Round(SegmentRect(i))
                Dim opt = _options(i)
                Dim fg = If(i = _selected, Theme.Primary, If(i = _hover, Theme.Jade, Theme.TextMuted))
                Dim flags = TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding
                Dim textW = TextRenderer.MeasureText(g, opt.Text, Theme.BodySemibold, r.Size, flags).Width
                Dim iconW = If(opt.Glyph.Length > 0, Theme.Dpi(26), 0)
                Dim x = r.X + (r.Width - textW - iconW) \ 2
                If iconW > 0 Then
                    TextRenderer.DrawText(g, opt.Glyph, Theme.IconFont(11.0F), New Rectangle(x, r.Y, Theme.Dpi(18), r.Height), fg,
                        TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                End If
                TextRenderer.DrawText(g, opt.Text, Theme.BodySemibold, New Rectangle(x + iconW, r.Y, textW + 2, r.Height), fg, flags)
            Next
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _anim.Dispose()
            MyBase.Dispose(disposing)
        End Sub

    End Class

End Namespace
