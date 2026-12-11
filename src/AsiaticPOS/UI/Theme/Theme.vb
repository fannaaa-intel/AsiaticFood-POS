Imports System.Drawing.Drawing2D

Namespace UI.Theming

    ''' <summary>
    ''' Design tokens from plan.md section 3 (LOCKED). Every screen takes its
    ''' colors and fonts from here, never from hard-coded values.
    ''' Sizes in code are written at 100% scaling and passed through Dpi().
    ''' </summary>
    Public Module Theme

        ' ---- Colors (plan.md section 3) -------------------------------------
        Public ReadOnly SidebarStops As Color() = {
            Hex("#C9AE9F"), Hex("#A8877A"), Hex("#866255"), Hex("#5F453B")}

        Public ReadOnly Primary As Color = Hex("#866255")
        Public ReadOnly PrimaryHover As Color = Hex("#6E5045")
        Public ReadOnly Tint As Color = Hex("#F6F1EF")
        Public ReadOnly Canvas As Color = Hex("#FAF8F7")
        Public ReadOnly Surface As Color = Hex("#FFFFFF")
        Public ReadOnly Border As Color = Hex("#E8E1DE")
        Public ReadOnly TextPrimary As Color = Hex("#2B211E")
        Public ReadOnly TextMuted As Color = Hex("#8A7A74")
        Public ReadOnly Accent As Color = Hex("#C4A385")

        Public ReadOnly SuccessFg As Color = Hex("#5F7F5A")
        Public ReadOnly SuccessBg As Color = Hex("#EEF2EC")
        Public ReadOnly WarningFg As Color = Hex("#8A5A2B")
        Public ReadOnly WarningBg As Color = Hex("#F6EBDD")
        Public ReadOnly DangerFg As Color = Hex("#A8574A")
        Public ReadOnly DangerBg As Color = Hex("#F6E4E0")

        ' Balance color (added at the client's request, beyond plan.md): a deep
        ' jade that sits opposite the warm browns. Use it for focus, highlights,
        ' chips and small details; brown stays the color of main actions.
        Public ReadOnly Jade As Color = Hex("#2E7D78")
        Public ReadOnly JadeSoft As Color = Hex("#E2F0EE")
        Public ReadOnly JadeLight As Color = Hex("#8FD3C9")   ' on dark/brown backgrounds

        ' Press states, taken from the same family (darkest sidebar stop etc.).
        Public ReadOnly PrimaryPressed As Color = Hex("#5F453B")
        Public ReadOnly TintPressed As Color = Hex("#EEE5E1")
        Public ReadOnly DangerHover As Color = Hex("#8F4A3F")

        ' ---- Typography: Segoe UI only (Regular / Semibold) -----------------
        Public Const FontName As String = "Segoe UI"
        Public Const FontNameSemibold As String = "Segoe UI Semibold"
        ''' <summary>Icon glyph font that ships with Windows 10/11.</summary>
        Public Const IconFontName As String = "Segoe MDL2 Assets"

        Public ReadOnly PageTitle As New Font(FontNameSemibold, 17.0F)
        Public ReadOnly SectionTitle As New Font(FontNameSemibold, 12.0F)
        Public ReadOnly Body As New Font(FontName, 10.0F)
        Public ReadOnly BodySemibold As New Font(FontNameSemibold, 10.0F)
        Public ReadOnly Caption As New Font(FontName, 9.0F)
        Public ReadOnly CaptionSemibold As New Font(FontNameSemibold, 9.0F)
        Public ReadOnly BigTotal As New Font(FontNameSemibold, 22.0F)

        Private ReadOnly IconFonts As New Dictionary(Of Single, Font)

        ''' <summary>Icon font at the given point size (cached).</summary>
        Public Function IconFont(sizePt As Single) As Font
            Dim f As Font = Nothing
            If Not IconFonts.TryGetValue(sizePt, f) Then
                f = New Font(IconFontName, sizePt)
                IconFonts(sizePt) = f
            End If
            Return f
        End Function

        ' ---- Shape -----------------------------------------------------------
        Public Const CardRadius As Integer = 12
        Public Const ButtonRadius As Integer = 8
        Public Const ButtonHeight As Integer = 40

        ' ---- DPI -------------------------------------------------------------
        Private _scale As Single = 0.0F

        ''' <summary>Screen scale factor (1.0 at 100%, 1.5 at 150%).</summary>
        Public ReadOnly Property DpiScale As Single
            Get
                If _scale = 0.0F Then
                    Using g = Graphics.FromHwnd(IntPtr.Zero)
                        _scale = g.DpiX / 96.0F
                    End Using
                End If
                Return _scale
            End Get
        End Property

        ''' <summary>Scales a size written at 100% to the current screen.</summary>
        Public Function Dpi(value As Integer) As Integer
            Return CInt(Math.Round(value * DpiScale))
        End Function

        Public Function Dpi(width As Integer, height As Integer) As Size
            Return New Size(Dpi(width), Dpi(height))
        End Function

        ' ---- Drawing helpers -------------------------------------------------
        Public Function RoundedRect(r As RectangleF, radius As Single) As GraphicsPath
            Dim path As New GraphicsPath()
            Dim d = Math.Min(radius * 2.0F, Math.Min(r.Width, r.Height))
            If d <= 0.5F Then
                path.AddRectangle(r)
                Return path
            End If
            path.AddArc(r.X, r.Y, d, d, 180, 90)
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90)
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90)
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90)
            path.CloseFigure()
            Return path
        End Function

        Public Sub HighQuality(g As Graphics)
            g.SmoothingMode = SmoothingMode.AntiAlias
            g.PixelOffsetMode = PixelOffsetMode.HighQuality
        End Sub

        ''' <summary>The nearest ancestor background color (for painting rounded corners).</summary>
        Public Function BackOf(c As Control) As Color
            Dim p = c.Parent
            While p IsNot Nothing AndAlso p.BackColor = Color.Transparent
                p = p.Parent
            End While
            Return If(p Is Nothing, Canvas, p.BackColor)
        End Function

        ''' <summary>Blend from a to b (t = 0..1), for smooth color transitions.</summary>
        Public Function Mix(a As Color, b As Color, t As Single) As Color
            t = Math.Max(0.0F, Math.Min(1.0F, t))
            Return Color.FromArgb(CInt(a.A + (CInt(b.A) - a.A) * t),
                                  CInt(a.R + (CInt(b.R) - a.R) * t),
                                  CInt(a.G + (CInt(b.G) - a.G) * t),
                                  CInt(a.B + (CInt(b.B) - a.B) * t))
        End Function

        ''' <summary>Smoothstep easing (0..1 -> 0..1, soft start and end).</summary>
        Public Function Ease(t As Single) As Single
            t = Math.Max(0.0F, Math.Min(1.0F, t))
            Return t * t * (3.0F - 2.0F * t)
        End Function

        ''' <summary>Ease-out cubic (fast start, gentle landing) for entrances.</summary>
        Public Function EaseOut(t As Single) As Single
            t = Math.Max(0.0F, Math.Min(1.0F, t))
            Dim u = 1.0F - t
            Return 1.0F - u * u * u
        End Function

        Private Function Hex(value As String) As Color
            Return ColorTranslator.FromHtml(value)
        End Function

    End Module

End Namespace
