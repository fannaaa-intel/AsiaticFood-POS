Imports System.Drawing.Drawing2D

Namespace UI.Theming

    ''' <summary>
    ''' The Asiatic Food symbol from Logo\asiatic-food-symbol.svg (viewBox 200 x 200):
    '''   arch  : M30 176 C50 80 80 30 105 30 C130 30 150 90 172 176   stroke #866255, width 26
    '''   swoosh: M58 176 C88 132 112 104 150 96 C162 93 174 94 186 100 stroke #C4A385, width 14
    ''' Drawn from the same path data with GDI+ so it stays sharp at any size,
    ''' on screen and on the receipt printer (WinForms cannot load SVG).
    ''' </summary>
    Public Module BrandMark

        ''' <summary>Brand colors (same as Theme.Primary / Theme.Accent).</summary>
        Public ReadOnly ArchColor As Color = ColorTranslator.FromHtml("#866255")
        Public ReadOnly SwooshColor As Color = ColorTranslator.FromHtml("#C4A385")

        ''' <summary>
        ''' Draws the symbol fitted into a square inside bounds.
        ''' ring: when set, the swoosh gets a thin outline in this color first, so it
        ''' stays readable where it crosses the arch in a one-color (black) print.
        ''' </summary>
        Public Sub DrawSymbol(g As Graphics, bounds As RectangleF, arch As Color, swoosh As Color,
                              Optional ring As Color? = Nothing)
            Dim side = Math.Min(bounds.Width, bounds.Height)
            Dim s = side / 200.0F
            Dim ox = bounds.X + (bounds.Width - side) / 2
            Dim oy = bounds.Y + (bounds.Height - side) / 2
            Dim P = Function(x As Single, y As Single) New PointF(ox + x * s, oy + y * s)

            Dim oldSmooth = g.SmoothingMode
            g.SmoothingMode = SmoothingMode.AntiAlias
            ' The SVG strokes end at y = 176 with flat caps; clip to the 200 box so they never spill.
            Dim state = g.Save()
            g.IntersectClip(New RectangleF(ox, oy, side, side * 176.0F / 200.0F))

            Using archPath As New GraphicsPath(), swooshPath As New GraphicsPath()
                archPath.AddBezier(P(30, 176), P(50, 80), P(80, 30), P(105, 30))
                archPath.AddBezier(P(105, 30), P(130, 30), P(150, 90), P(172, 176))
                swooshPath.AddBezier(P(58, 176), P(88, 132), P(112, 104), P(150, 96))
                swooshPath.AddBezier(P(150, 96), P(162, 93), P(174, 94), P(186, 100))

                Using pen As New Pen(arch, 26 * s) With {.StartCap = LineCap.Flat, .EndCap = LineCap.Flat, .LineJoin = LineJoin.Round}
                    g.DrawPath(pen, archPath)
                End Using
                If ring.HasValue Then
                    Using pen As New Pen(ring.Value, 14 * s + Math.Max(1.5F, 6 * s)) With {.StartCap = LineCap.Flat, .EndCap = LineCap.Flat, .LineJoin = LineJoin.Round}
                        g.DrawPath(pen, swooshPath)
                    End Using
                End If
                Using pen As New Pen(swoosh, 14 * s) With {.StartCap = LineCap.Flat, .EndCap = LineCap.Flat, .LineJoin = LineJoin.Round}
                    g.DrawPath(pen, swooshPath)
                End Using
            End Using

            g.Restore(state)
            g.SmoothingMode = oldSmooth
        End Sub

        ''' <summary>The symbol in its own colors.</summary>
        Public Sub DrawSymbol(g As Graphics, bounds As RectangleF)
            DrawSymbol(g, bounds, ArchColor, SwooshColor)
        End Sub

    End Module

End Namespace
