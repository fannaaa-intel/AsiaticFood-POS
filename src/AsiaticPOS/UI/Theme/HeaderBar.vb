Imports System.Globalization

Namespace UI.Theming

    ''' <summary>
    ''' Top of the main shell. No bar: it sits straight on the canvas.
    '''   left : small date/time line above the page title
    '''   right: user chip (dot + name + role) and the window-button capsule
    ''' Doubles as the title bar: drag to move, double-click to maximize.
    ''' All painted, so nothing wraps or overlaps at any window size.
    ''' </summary>
    Public Class HeaderBar
        Inherits Control

        Private _title As String = ""
        Private _userName As String = ""
        Private _role As String = ""
        Private ReadOnly _clock As New Timer() With {.Interval = 1000}
        Private _shownMinute As String = ""
        Private ReadOnly _capsule As New WindowCapsule(CaptionKind.Minimize, CaptionKind.Maximize, CaptionKind.Close)

        ''' <summary>Left edge of the title; matches the content panel's left padding.</summary>
        Public Property ContentInset As Integer = Theme.Dpi(28)

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            SetStyle(ControlStyles.Selectable, False)
            BackColor = Theme.Canvas
            Height = Theme.Dpi(76)
            AddHandler _clock.Tick, AddressOf OnClockTick
            _clock.Start()

            Controls.Add(_capsule)
            WindowChrome.MakeDragHandle(Me)
        End Sub

        ' ---- Geometry ----------------------------------------------------------
        Private Function CapsuleRect() As Rectangle
            Return New Rectangle(Width - Theme.Dpi(20) - _capsule.Width, (Height - _capsule.Height) \ 2,
                                 _capsule.Width, _capsule.Height)
        End Function

        Protected Overrides Sub OnLayout(e As LayoutEventArgs)
            MyBase.OnLayout(e)
            _capsule.Location = CapsuleRect().Location
        End Sub

        ' ---- Data --------------------------------------------------------------
        Public Property PageTitle As String
            Get
                Return _title
            End Get
            Set(value As String)
                _title = If(value, "")
                Invalidate()
            End Set
        End Property

        Public Sub SetUser(name As String, role As String)
            _userName = If(name, "")
            _role = If(role, "")
            Invalidate()
        End Sub

        Private Shared Function NowText() As String
            Return DateTime.Now.ToString("dddd, MMMM d  ·  h:mm tt", CultureInfo.InvariantCulture).ToUpperInvariant()
        End Function

        Private Sub OnClockTick(sender As Object, e As EventArgs)
            If NowText() <> _shownMinute Then Invalidate()
        End Sub

        ' ---- Paint -------------------------------------------------------------
        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            g.Clear(BackColor)
            Theme.HighQuality(g)

            Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix
            Dim inf As New Size(Integer.MaxValue, Integer.MaxValue)

            ' The window-button capsule is a child control; the chip sits left of it.
            Dim cap = CapsuleRect()
            Dim right = cap.X - Theme.Dpi(10)

            ' User chip: role dot, name, role.
            If _userName.Length > 0 Then
                Dim nameW = TextRenderer.MeasureText(g, _userName, Theme.BodySemibold, inf, flags).Width
                Dim roleW = If(_role.Length > 0, TextRenderer.MeasureText(g, _role, Theme.Caption, inf, flags).Width, 0)
                Dim dot = Theme.Dpi(8)
                Dim padX = Theme.Dpi(14)
                Dim gap = Theme.Dpi(8)
                Dim chipW = padX + dot + gap + nameW + If(roleW > 0, Theme.Dpi(10) + roleW, 0) + padX
                Dim chip As New RectangleF(right - chipW + 0.5F, cap.Y + 0.5F, chipW - 1.0F, cap.Height - 1.0F)
                Using path = Theme.RoundedRect(chip, chip.Height / 2.0F)
                    Using b As New SolidBrush(Theme.Surface)
                        g.FillPath(b, path)
                    End Using
                    Using p As New Pen(Theme.Border)
                        g.DrawPath(p, path)
                    End Using
                End Using

                Dim x = CInt(chip.X) + padX
                Dim midY = cap.Y + cap.Height / 2.0F
                Using b As New SolidBrush(Theme.Jade)
                    g.FillEllipse(b, x, midY - dot / 2.0F, dot, dot)
                End Using
                x += dot + gap
                Dim rowRect As New Rectangle(x, cap.Y, nameW + 2, cap.Height)
                TextRenderer.DrawText(g, _userName, Theme.BodySemibold, rowRect, Theme.TextPrimary, flags Or TextFormatFlags.VerticalCenter)
                If roleW > 0 Then
                    x += nameW + Theme.Dpi(10)
                    TextRenderer.DrawText(g, _role, Theme.Caption, New Rectangle(x, cap.Y, roleW + 2, cap.Height),
                        Theme.TextMuted, flags Or TextFormatFlags.VerticalCenter)
                End If
                right = CInt(chip.X) - Theme.Dpi(24)
            Else
                right -= Theme.Dpi(14)
            End If

            ' Date line over the page title.
            _shownMinute = NowText()
            Dim left = ContentInset
            Dim avail = Math.Max(0, right - left)
            Dim eyebrowH = TextRenderer.MeasureText(g, _shownMinute, Theme.CaptionSemibold, inf, flags).Height
            Dim titleH = TextRenderer.MeasureText(g, "Ag", Theme.PageTitle, inf, flags).Height
            Dim gapY = Theme.Dpi(2)
            Dim top = (Height - eyebrowH - gapY - titleH) \ 2 + Theme.Dpi(2)
            TextRenderer.DrawText(g, _shownMinute, Theme.CaptionSemibold, New Rectangle(left, top, avail, eyebrowH),
                Theme.TextMuted, flags Or TextFormatFlags.EndEllipsis)
            TextRenderer.DrawText(g, _title, Theme.PageTitle, New Rectangle(left, top + eyebrowH + gapY, avail, titleH),
                Theme.TextPrimary, flags Or TextFormatFlags.EndEllipsis)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _clock.Dispose()
            MyBase.Dispose(disposing)
        End Sub

    End Class

End Namespace
