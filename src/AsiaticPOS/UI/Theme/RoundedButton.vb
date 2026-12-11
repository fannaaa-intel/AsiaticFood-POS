Namespace UI.Theming

    Public Enum ButtonKind
        ''' <summary>Filled Primary, white text. One per screen.</summary>
        Primary
        ''' <summary>White with a 1px border.</summary>
        Secondary
        ''' <summary>Filled Danger, for void / destructive confirms.</summary>
        Danger
    End Enum

    ''' <summary>
    ''' Flat rounded button (plan.md: flat, rounded, min height 40px).
    ''' Still a real Button, so AcceptButton, CancelButton, Enter/Space work.
    ''' </summary>
    Public Class RoundedButton
        Inherits Button

        Private _kind As ButtonKind = ButtonKind.Primary
        Private _glyph As String = ""
        Private _hover As Boolean
        Private _pressed As Boolean
        Private _progress As Single           ' hover fade 0..1
        Private ReadOnly _anim As New Timer() With {.Interval = 15}

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            AddHandler _anim.Tick, Sub()
                                       _progress = If(_hover, Math.Min(1.0F, _progress + 0.14F), Math.Max(0.0F, _progress - 0.14F))
                                       If (_hover AndAlso _progress >= 1.0F) OrElse (Not _hover AndAlso _progress <= 0.0F) Then _anim.Stop()
                                       Invalidate()
                                   End Sub
            FlatStyle = FlatStyle.Flat
            FlatAppearance.BorderSize = 0
            Font = Theme.BodySemibold
            Cursor = Cursors.Hand
            MinimumSize = New Size(0, Theme.Dpi(Theme.ButtonHeight))
            Size = Theme.Dpi(120, Theme.ButtonHeight)
        End Sub

        Public Sub New(caption As String, kind As ButtonKind)
            Me.New()
            Text = caption
            _kind = kind
        End Sub

        Public Property Kind As ButtonKind
            Get
                Return _kind
            End Get
            Set(value As ButtonKind)
                _kind = value
                Invalidate()
            End Set
        End Property

        ''' <summary>Optional Segoe MDL2 Assets glyph drawn before the text.</summary>
        Public Property Glyph As String
            Get
                Return _glyph
            End Get
            Set(value As String)
                _glyph = If(value, "")
                Invalidate()
            End Set
        End Property

        ''' <summary>Width that fits the text and glyph with comfortable padding.</summary>
        Public Function PreferredWidth() As Integer
            Dim w = TextRenderer.MeasureText(Text, Font).Width + Theme.Dpi(36)
            If _glyph.Length > 0 Then w += Theme.Dpi(26)
            Return Math.Max(w, Theme.Dpi(96))
        End Function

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
            _pressed = False
            Invalidate()
        End Sub

        Protected Overrides Sub OnEnabledChanged(e As EventArgs)
            MyBase.OnEnabledChanged(e)
            Cursor = If(Enabled, Cursors.Hand, Cursors.Default)
            Invalidate()
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            g.Clear(Theme.BackOf(Me))
            Theme.HighQuality(g)

            Dim fill, border, fg As Color
            Select Case _kind
                Case ButtonKind.Primary
                    Dim t = Theme.Ease(_progress)
                    fill = If(_pressed, Theme.PrimaryPressed, Theme.Mix(Theme.Primary, Theme.PrimaryHover, t))
                    border = fill
                    fg = Color.White
                Case ButtonKind.Danger
                    fill = If(_pressed, Theme.DangerHover, Theme.Mix(Theme.DangerFg, Theme.DangerHover, Theme.Ease(_progress)))
                    border = fill
                    fg = Color.White
                Case Else
                    fill = If(_pressed, Theme.TintPressed, Theme.Mix(Theme.Surface, Theme.Tint, Theme.Ease(_progress)))
                    border = If(_pressed, Theme.Jade, Theme.Mix(Theme.Border, Theme.Jade, Theme.Ease(_progress)))
                    fg = Theme.TextPrimary
            End Select

            If Not Enabled Then
                fill = If(_kind = ButtonKind.Secondary, Theme.Surface, Theme.Border)
                border = Theme.Border
                fg = Theme.TextMuted
            End If

            Dim r As New RectangleF(0.5F, 0.5F, Width - 1.0F, Height - 1.0F)
            Using path = Theme.RoundedRect(r, Theme.Dpi(Theme.ButtonRadius))
                Using b As New SolidBrush(fill)
                    g.FillPath(b, path)
                End Using
                Using p As New Pen(border)
                    g.DrawPath(p, path)
                End Using
            End Using

            ' Keyboard focus ring (only after Tab is used, like Windows does).
            If Focused AndAlso ShowFocusCues AndAlso Enabled Then
                Dim f = RectangleF.Inflate(r, -Theme.Dpi(3), -Theme.Dpi(3))
                Using path = Theme.RoundedRect(f, Math.Max(2, Theme.Dpi(Theme.ButtonRadius) - Theme.Dpi(3))),
                      p As New Pen(If(_kind = ButtonKind.Secondary, Theme.Jade, Color.FromArgb(170, Color.White)), Theme.Dpi(1))
                    g.DrawPath(p, path)
                End Using
            End If

            Dim flags = TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or
                        TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding
            If _glyph.Length = 0 Then
                TextRenderer.DrawText(g, Text, Font, ClientRectangle, fg, flags Or TextFormatFlags.HorizontalCenter)
            Else
                Dim iconW = Theme.Dpi(18)
                Dim gap = Theme.Dpi(8)
                Dim textW = TextRenderer.MeasureText(g, Text, Font, Size, flags).Width
                Dim total = Math.Min(iconW + gap + textW, Width - Theme.Dpi(16))
                Dim x = (Width - total) \ 2
                TextRenderer.DrawText(g, _glyph, Theme.IconFont(10.5F), New Rectangle(x, 0, iconW, Height), fg,
                    TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                TextRenderer.DrawText(g, Text, Font, New Rectangle(x + iconW + gap, 0, total - iconW - gap, Height), fg, flags)
            End If
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _anim.Dispose()
            MyBase.Dispose(disposing)
        End Sub

    End Class

End Namespace
