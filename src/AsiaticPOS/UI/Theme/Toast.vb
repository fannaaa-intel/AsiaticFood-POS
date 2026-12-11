Namespace UI.Theming

    Public Enum ToastKind
        Success
        Warning
        [Error]
        Info
    End Enum

    ''' <summary>
    ''' Small non-blocking message ("Sale saved") that fades in, shows a thin
    ''' countdown line, then fades out (plan.md UI rule 6: no MessageBox for
    ''' normal flow). Never takes focus from the cashier. Click to dismiss.
    ''' Use Toast.Notify, or MainForm.ShowToast which positions it for you.
    ''' </summary>
    Public NotInheritable Class Toast
        Inherits Form

        Private Shared _current As Toast

        Private Const FadeInMs As Integer = 160
        Private Const FadeOutMs As Integer = 220
        Private Const TickMs As Integer = 15

        Private ReadOnly _message As String
        Private ReadOnly _kind As ToastKind
        Private ReadOnly _holdMs As Integer
        Private ReadOnly _timer As New Timer()
        Private ReadOnly _clock As New Stopwatch()
        Private ReadOnly _finalTop As Integer
        Private _closing As Boolean
        Private _closeStartMs As Long

        ''' <summary>
        ''' Shows a pill toast centered near the top of <paramref name="area"/> (screen
        ''' coordinates), owned by <paramref name="owner"/>. Replaces any toast
        ''' already showing.
        ''' </summary>
        Public Shared Sub Notify(owner As Form, area As Rectangle, message As String,
                                 Optional kind As ToastKind = ToastKind.Success,
                                 Optional durationMs As Integer = 2600)
            If owner Is Nothing OrElse owner.IsDisposed Then Return
            If _current IsNot Nothing AndAlso Not _current.IsDisposed Then _current.Close()
            _current = New Toast(owner, area, message, kind, durationMs)
            _current.Show(owner)
        End Sub

        Private Sub New(owner As Form, area As Rectangle, message As String, kind As ToastKind, durationMs As Integer)
            _message = If(message, "")
            _kind = kind
            _holdMs = Math.Max(800, durationMs)

            FormBorderStyle = FormBorderStyle.None
            ShowInTaskbar = False
            StartPosition = FormStartPosition.Manual
            AutoScaleMode = AutoScaleMode.None
            BackColor = Theme.Surface
            Font = Theme.BodySemibold
            Opacity = 0
            Cursor = Cursors.Hand
            SetStyle(ControlStyles.OptimizedDoubleBuffer Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.UserPaint, True)

            Dim textW = TextRenderer.MeasureText(_message, Font).Width
            Dim w = Math.Min(Math.Max(textW + Theme.Dpi(96), Theme.Dpi(240)), Math.Max(Theme.Dpi(240), area.Width - Theme.Dpi(48)))
            Dim h = Theme.Dpi(52)
            _finalTop = area.Top + Theme.Dpi(16)
            Bounds = New Rectangle(area.Left + (area.Width - w) \ 2, _finalTop - Theme.Dpi(8), w, h)

            Using path = Theme.RoundedRect(New RectangleF(0, 0, w, h), h / 2.0F)
                Region = New Region(path)
            End Using

            AddHandler owner.Move, AddressOf OwnerChanged
            AddHandler owner.Resize, AddressOf OwnerChanged
            AddHandler Click, Sub() BeginClose()

            _timer.Interval = TickMs
            AddHandler _timer.Tick, AddressOf OnTick
        End Sub

        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property

        Protected Overrides ReadOnly Property CreateParams As CreateParams
            Get
                Const WS_EX_TOOLWINDOW As Integer = &H80
                Const WS_EX_NOACTIVATE As Integer = &H8000000
                Dim cp = MyBase.CreateParams
                cp.ExStyle = cp.ExStyle Or WS_EX_TOOLWINDOW Or WS_EX_NOACTIVATE
                Return cp
            End Get
        End Property

        Protected Overrides Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            _clock.Start()
            _timer.Start()
        End Sub

        Private Sub OwnerChanged(sender As Object, e As EventArgs)
            ' The anchor moved or the window was minimized: just go away.
            If Not IsDisposed Then Close()
        End Sub

        Private Sub BeginClose()
            If _closing Then Return
            _closing = True
            _closeStartMs = _clock.ElapsedMilliseconds
        End Sub

        Private Sub OnTick(sender As Object, e As EventArgs)
            Dim t = _clock.ElapsedMilliseconds

            If Not _closing Then
                If t < FadeInMs Then
                    Dim p = t / CDbl(FadeInMs)
                    Dim eased = 1 - (1 - p) * (1 - p)
                    Opacity = eased
                    Top = _finalTop - CInt(Theme.Dpi(8) * (1 - eased))
                Else
                    If Opacity < 1 Then Opacity = 1 : Top = _finalTop
                    If t >= FadeInMs + _holdMs Then BeginClose()
                End If
            Else
                Dim p = (t - _closeStartMs) / CDbl(FadeOutMs)
                If p >= 1 Then
                    Close()
                    Return
                End If
                Opacity = Math.Min(Opacity, 1 - p)
            End If
            Invalidate()
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            Theme.HighQuality(g)

            Dim fg, bg As Color
            Dim glyph As String
            Select Case _kind
                Case ToastKind.Warning
                    fg = Theme.WarningFg : bg = Theme.WarningBg : glyph = ChrW(&HE7BA)
                Case ToastKind.Error
                    fg = Theme.DangerFg : bg = Theme.DangerBg : glyph = ChrW(&HE711)
                Case ToastKind.Info
                    fg = Theme.Jade : bg = Theme.JadeSoft : glyph = ChrW(&HE946)
                Case Else
                    fg = Theme.SuccessFg : bg = Theme.SuccessBg : glyph = ChrW(&HE73E)
            End Select

            ' Hairline border just inside the rounded region.
            Using path = Theme.RoundedRect(New RectangleF(0.5F, 0.5F, Width - 1.5F, Height - 1.5F), (Height - 1.5F) / 2.0F)
                Using p As New Pen(Theme.Border)
                    g.DrawPath(p, path)
                End Using
            End Using

            ' Icon chip, set in the pill's rounded end.
            Dim chip = Theme.Dpi(32)
            Dim chipRect As New RectangleF((Height - chip) / 2.0F, (Height - chip) / 2.0F, chip, chip)
            Using b As New SolidBrush(bg)
                g.FillEllipse(b, chipRect)
            End Using
            TextRenderer.DrawText(g, glyph, Theme.IconFont(10.0F), Rectangle.Round(chipRect), fg,
                TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)

            ' Countdown: a ring around the chip that shrinks as time runs out.
            Dim elapsed = Math.Max(0L, _clock.ElapsedMilliseconds - FadeInMs)
            Dim remaining = If(_closing, 0.0, Math.Max(0.0, 1.0 - elapsed / CDbl(_holdMs)))
            If remaining > 0 Then
                Dim ring = RectangleF.Inflate(chipRect, Theme.Dpi(1), Theme.Dpi(1))
                Using p As New Pen(fg, Math.Max(1.5F, Theme.Dpi(2)))
                    p.StartCap = Drawing2D.LineCap.Round
                    p.EndCap = Drawing2D.LineCap.Round
                    g.DrawArc(p, ring, -90.0F, CSng(360.0 * remaining))
                End Using
            End If

            Dim textRect As New Rectangle(CInt(chipRect.Right) + Theme.Dpi(12), 0,
                                          Width - CInt(chipRect.Right) - Theme.Dpi(12) - Height \ 2, Height)
            TextRenderer.DrawText(g, _message, Font, textRect, Theme.TextPrimary,
                TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix)
        End Sub

        Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
            _timer.Stop()
            If Owner IsNot Nothing Then
                RemoveHandler Owner.Move, AddressOf OwnerChanged
                RemoveHandler Owner.Resize, AddressOf OwnerChanged
            End If
            If _current Is Me Then _current = Nothing
            MyBase.OnFormClosed(e)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _timer.Dispose()
            MyBase.Dispose(disposing)
        End Sub

    End Class

End Namespace
