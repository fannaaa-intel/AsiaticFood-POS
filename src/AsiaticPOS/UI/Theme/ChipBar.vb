Namespace UI.Theming

    ''' <summary>
    ''' A row of rounded filter chips. The selected chip is filled Primary and
    ''' the fill slides smoothly to the next chip when the selection changes.
    ''' Each chip may show a small count. Arrow keys move the selection.
    ''' </summary>
    Public Class ChipBar
        Inherits Control

        Public NotInheritable Class Chip
            Public Property Key As String = ""
            Public Property Text As String = ""
            ''' <summary>Count shown after the text; -1 hides it.</summary>
            Public Property Count As Integer = -1
            Friend Bounds As Rectangle
        End Class

        Private ReadOnly _chips As New List(Of Chip)
        Private _selected As Integer = -1
        Private _hover As Integer = -1
        Private _highlight As RectangleF          ' animated fill position
        Private ReadOnly _anim As New Timer() With {.Interval = 15}

        Public Event SelectionChanged As EventHandler

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw Or ControlStyles.Selectable, True)
            Height = Theme.Dpi(36)
            Cursor = Cursors.Hand
            TabStop = True
            AddHandler _anim.Tick, AddressOf OnAnim
        End Sub

        ''' <summary>Replaces the chips; keeps the selected key when it still exists.</summary>
        Public Sub SetChips(chips As IEnumerable(Of Chip), Optional selectKey As String = Nothing)
            Dim keep = If(selectKey, SelectedKey)
            _chips.Clear()
            _chips.AddRange(chips)
            _selected = Math.Max(0, _chips.FindIndex(Function(c) c.Key = keep))
            If _chips.Count = 0 Then _selected = -1
            LayoutChips()
            If _selected >= 0 Then _highlight = _chips(_selected).Bounds
            Invalidate()
        End Sub

        Public ReadOnly Property SelectedKey As String
            Get
                Return If(_selected >= 0 AndAlso _selected < _chips.Count, _chips(_selected).Key, Nothing)
            End Get
        End Property

        Public Sub SelectKey(key As String)
            Dim i = _chips.FindIndex(Function(c) c.Key = key)
            If i >= 0 Then SelectIndex(i)
        End Sub

        Private Sub SelectIndex(i As Integer)
            If i < 0 OrElse i >= _chips.Count OrElse i = _selected Then Return
            _selected = i
            _anim.Start()
            Invalidate()
            RaiseEvent SelectionChanged(Me, EventArgs.Empty)
        End Sub

        ''' <summary>Width needed to show every chip.</summary>
        Public Function PreferredWidth() As Integer
            If _chips.Count = 0 Then Return 0
            Return _chips(_chips.Count - 1).Bounds.Right + 1
        End Function

        Private Function ChipLabel(c As Chip) As String
            Return c.Text
        End Function

        Private Sub LayoutChips()
            Dim x = 0
            Dim gap = Theme.Dpi(8)
            Dim h = Height - 1
            For Each c In _chips
                Dim w = TextRenderer.MeasureText(c.Text, Theme.BodySemibold).Width + Theme.Dpi(30)
                If c.Count >= 0 Then w += TextRenderer.MeasureText(c.Count.ToString(), Theme.CaptionSemibold).Width + Theme.Dpi(18)
                c.Bounds = New Rectangle(x, 0, w, h)
                x += w + gap
            Next
        End Sub

        Protected Overrides Sub OnSizeChanged(e As EventArgs)
            MyBase.OnSizeChanged(e)
            LayoutChips()
            If _selected >= 0 Then _highlight = _chips(_selected).Bounds
        End Sub

        Private Sub OnAnim(sender As Object, e As EventArgs)
            If _selected < 0 Then _anim.Stop() : Return
            Dim target As RectangleF = _chips(_selected).Bounds
            Const k As Single = 0.28F
            _highlight = New RectangleF(_highlight.X + (target.X - _highlight.X) * k, target.Y,
                                        _highlight.Width + (target.Width - _highlight.Width) * k, target.Height)
            If Math.Abs(_highlight.X - target.X) < 0.5F AndAlso Math.Abs(_highlight.Width - target.Width) < 0.5F Then
                _highlight = target
                _anim.Stop()
            End If
            Invalidate()
        End Sub

        Private Function HitTest(p As Point) As Integer
            Return _chips.FindIndex(Function(c) c.Bounds.Contains(p))
        End Function

        Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
            MyBase.OnMouseMove(e)
            Dim i = HitTest(e.Location)
            If i <> _hover Then _hover = i : Invalidate()
            Cursor = If(i >= 0, Cursors.Hand, Cursors.Default)
        End Sub

        Protected Overrides Sub OnMouseLeave(e As EventArgs)
            MyBase.OnMouseLeave(e)
            _hover = -1
            Invalidate()
        End Sub

        Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
            MyBase.OnMouseDown(e)
            If e.Button <> MouseButtons.Left Then Return
            Dim i = HitTest(e.Location)
            If i >= 0 Then SelectIndex(i)
        End Sub

        Protected Overrides Function IsInputKey(keyData As Keys) As Boolean
            If keyData = Keys.Left OrElse keyData = Keys.Right Then Return True
            Return MyBase.IsInputKey(keyData)
        End Function

        Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
            MyBase.OnKeyDown(e)
            If e.KeyCode = Keys.Left Then SelectIndex(_selected - 1)
            If e.KeyCode = Keys.Right Then SelectIndex(_selected + 1)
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
            g.Clear(Theme.BackOf(Me))
            Theme.HighQuality(g)

            ' Unselected chips: white with hairline; hover tints.
            For i = 0 To _chips.Count - 1
                Dim c = _chips(i)
                Dim r As New RectangleF(c.Bounds.X + 0.5F, c.Bounds.Y + 0.5F, c.Bounds.Width - 1.0F, c.Bounds.Height - 1.0F)
                Using path = Theme.RoundedRect(r, r.Height / 2.0F)
                    Using b As New SolidBrush(If(i = _hover, Theme.Tint, Theme.Surface))
                        g.FillPath(b, path)
                    End Using
                    Using p As New Pen(If(i = _hover, Theme.Accent, Theme.Border))
                        g.DrawPath(p, path)
                    End Using
                End Using
            Next

            ' Sliding selection fill.
            If _selected >= 0 Then
                Dim hr As New RectangleF(_highlight.X + 0.5F, _highlight.Y + 0.5F, _highlight.Width - 1.0F, _highlight.Height - 1.0F)
                Using path = Theme.RoundedRect(hr, hr.Height / 2.0F), b As New SolidBrush(Theme.Primary)
                    g.FillPath(b, path)
                End Using
                If Focused AndAlso ShowFocusCues Then
                    Using path = Theme.RoundedRect(RectangleF.Inflate(hr, -Theme.Dpi(3), -Theme.Dpi(3)), (hr.Height - Theme.Dpi(6)) / 2.0F),
                          p As New Pen(Color.FromArgb(170, Color.White))
                        g.DrawPath(p, path)
                    End Using
                End If
            End If

            ' Labels (white where the fill currently covers the chip).
            For i = 0 To _chips.Count - 1
                Dim c = _chips(i)
                Dim covered = _selected >= 0 AndAlso _highlight.IntersectsWith(c.Bounds) AndAlso
                              Math.Abs(_highlight.X - c.Bounds.X) < c.Bounds.Width / 2.0F
                Dim fg = If(covered, Color.White, Theme.TextPrimary)
                Dim textW = TextRenderer.MeasureText(c.Text, Theme.BodySemibold).Width
                Dim x = c.Bounds.X + Theme.Dpi(15)
                TextRenderer.DrawText(g, c.Text, Theme.BodySemibold, New Rectangle(x, 0, textW + 2, c.Bounds.Height), fg,
                    TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix)
                If c.Count >= 0 Then
                    Dim cs = c.Count.ToString()
                    Dim cw = TextRenderer.MeasureText(cs, Theme.CaptionSemibold).Width + Theme.Dpi(12)
                    Dim badge As New RectangleF(x + textW + Theme.Dpi(6), (c.Bounds.Height - Theme.Dpi(20)) / 2.0F, cw, Theme.Dpi(20))
                    Using path = Theme.RoundedRect(badge, badge.Height / 2.0F),
                          b As New SolidBrush(If(covered, Color.FromArgb(50, Color.White), Theme.Tint))
                        g.FillPath(b, path)
                    End Using
                    TextRenderer.DrawText(g, cs, Theme.CaptionSemibold, Rectangle.Round(badge),
                        If(covered, Color.White, Theme.TextMuted),
                        TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                End If
            Next
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _anim.Dispose()
            MyBase.Dispose(disposing)
        End Sub

    End Class

End Namespace
