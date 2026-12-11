Namespace UI.Theming

    ''' <summary>
    ''' One sidebar menu entry. White text on the gradient; the active entry
    ''' becomes a white rounded pill with Primary text (plan.md "Sidebar").
    ''' </summary>
    Public Class NavItem
        Inherits Control

        Private _glyph As String = ""
        Private _active As Boolean
        Private _hover As Boolean

        Public Sub New()
            SetStyle(ControlStyles.SupportsTransparentBackColor Or ControlStyles.UserPaint Or
                     ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                     ControlStyles.ResizeRedraw, True)
            SetStyle(ControlStyles.Selectable, False)
            BackColor = Color.Transparent
            ForeColor = Color.White
            Font = Theme.BodySemibold
            Cursor = Cursors.Hand
            Height = Theme.Dpi(48)
        End Sub

        ''' <summary>Key of the view this entry opens.</summary>
        Public Property Key As String = ""

        ''' <summary>Segoe MDL2 Assets glyph shown before the text.</summary>
        Public Property Glyph As String
            Get
                Return _glyph
            End Get
            Set(value As String)
                _glyph = If(value, "")
                Invalidate()
            End Set
        End Property

        Public Property IsActive As Boolean
            Get
                Return _active
            End Get
            Set(value As Boolean)
                If _active = value Then Return
                _active = value
                Cursor = If(value, Cursors.Default, Cursors.Hand)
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

        Protected Overrides Sub OnTextChanged(e As EventArgs)
            MyBase.OnTextChanged(e)
            Invalidate()
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            Theme.HighQuality(g)

            ' Pill: 3px gap above and below so stacked items breathe.
            Dim inset = Theme.Dpi(3)
            Dim pill As New RectangleF(0.5F, inset + 0.5F, Width - 1.0F, Height - inset * 2 - 1.0F)
            Dim fg As Color = Color.White

            If _active Then
                Using path = Theme.RoundedRect(pill, pill.Height / 2.0F), b As New SolidBrush(Color.White)
                    g.FillPath(b, path)
                End Using
                fg = Theme.Primary
            ElseIf _hover Then
                Using path = Theme.RoundedRect(pill, pill.Height / 2.0F), b As New SolidBrush(Color.FromArgb(40, Color.White))
                    g.FillPath(b, path)
                End Using
            End If

            Dim iconBox As New Rectangle(Theme.Dpi(14), 0, Theme.Dpi(24), Height)
            If _glyph.Length > 0 Then
                TextRenderer.DrawText(g, _glyph, Theme.IconFont(12.0F), iconBox, fg,
                    TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
            End If

            Dim textBox As New Rectangle(iconBox.Right + Theme.Dpi(12), 0, Width - iconBox.Right - Theme.Dpi(20), Height)
            TextRenderer.DrawText(g, Text, Font, textBox, fg,
                TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis Or
                TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix)
        End Sub

    End Class

    ''' <summary>Logo block at the top of the sidebar: monogram tile + name.</summary>
    Public Class SidebarLogo
        Inherits Control

        Public Sub New()
            SetStyle(ControlStyles.SupportsTransparentBackColor Or ControlStyles.UserPaint Or
                     ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                     ControlStyles.ResizeRedraw, True)
            SetStyle(ControlStyles.Selectable, False)
            BackColor = Color.Transparent
            Height = Theme.Dpi(56)
            WindowChrome.MakeDragHandle(Me)
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            Theme.HighQuality(g)

            Dim size = Theme.Dpi(42)
            Dim tile As New RectangleF(Theme.Dpi(6), (Height - size) / 2.0F, size, size)
            Using path = Theme.RoundedRect(tile, Theme.Dpi(11)), b As New SolidBrush(Color.FromArgb(242, Color.White))
                g.FillPath(b, path)
            End Using
            Using f As New Font(Theme.FontNameSemibold, 16.0F)
                TextRenderer.DrawText(g, "A", f, Rectangle.Round(tile), Theme.SidebarStops(3),
                    TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
            End Using

            Dim x = CInt(tile.Right) + Theme.Dpi(12)
            Dim nameFont As New Font(Theme.FontNameSemibold, 12.5F)
            Try
                Dim nameH = TextRenderer.MeasureText(g, "Asiatic Food", nameFont, New Size(Integer.MaxValue, Integer.MaxValue), TextFormatFlags.NoPadding).Height
                Dim subH = TextRenderer.MeasureText(g, "POS system", Theme.Caption, New Size(Integer.MaxValue, Integer.MaxValue), TextFormatFlags.NoPadding).Height
                Dim top = (Height - nameH - subH - Theme.Dpi(1)) \ 2
                TextRenderer.DrawText(g, "Asiatic Food", nameFont, New Point(x, top), Color.White, TextFormatFlags.NoPadding)
                TextRenderer.DrawText(g, "POS system", Theme.Caption, New Point(x, top + nameH + Theme.Dpi(1)),
                    Color.FromArgb(&HF3, &HEA, &HE5), TextFormatFlags.NoPadding)
            Finally
                nameFont.Dispose()
            End Try
        End Sub

    End Class

End Namespace
