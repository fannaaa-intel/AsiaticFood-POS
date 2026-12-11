Namespace UI.Theming

    ''' <summary>
    ''' On/off switch with a sliding knob (jade when on), a label and an
    ''' optional caption under it. Click, Space or Enter toggles.
    ''' </summary>
    Public Class ToggleSwitch
        Inherits Control

        Private _checked As Boolean
        Private _knob As Single          ' 0 = off .. 1 = on (animated)
        Private _hover As Boolean
        Private ReadOnly _anim As New Timer() With {.Interval = 15}

        Public Event CheckedChanged As EventHandler

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw Or ControlStyles.Selectable, True)
            TabStop = True
            Cursor = Cursors.Hand
            Font = Theme.BodySemibold
            Size = Theme.Dpi(260, 46)
            AddHandler _anim.Tick, Sub()
                                       Dim target = If(_checked, 1.0F, 0.0F)
                                       _knob += (target - _knob) * 0.3F
                                       If Math.Abs(target - _knob) < 0.01F Then _knob = target : _anim.Stop()
                                       Invalidate()
                                   End Sub
        End Sub

        ''' <summary>Small muted line under the label (e.g. "12% VAT is added").</summary>
        Public Property Caption As String = ""

        Public Property Checked As Boolean
            Get
                Return _checked
            End Get
            Set(value As Boolean)
                If _checked = value Then Return
                _checked = value
                If IsHandleCreated AndAlso Visible Then _anim.Start() Else _knob = If(value, 1.0F, 0.0F)
                Invalidate()
                RaiseEvent CheckedChanged(Me, EventArgs.Empty)
            End Set
        End Property

        Protected Overrides Sub OnClick(e As EventArgs)
            MyBase.OnClick(e)
            Focus()
            Checked = Not Checked
        End Sub

        Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
            MyBase.OnKeyDown(e)
            If e.KeyCode = Keys.Space Then Checked = Not Checked : e.Handled = True
        End Sub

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

        Protected Overrides Sub OnGotFocus(e As EventArgs)
            MyBase.OnGotFocus(e)
            Invalidate()
        End Sub

        Protected Overrides Sub OnLostFocus(e As EventArgs)
            MyBase.OnLostFocus(e)
            Invalidate()
        End Sub

        Protected Overrides Sub OnEnabledChanged(e As EventArgs)
            MyBase.OnEnabledChanged(e)
            Invalidate()
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            g.Clear(Theme.BackOf(Me))
            Theme.HighQuality(g)

            Dim tw = Theme.Dpi(44), th = Theme.Dpi(24)
            Dim track As New RectangleF(1, (Height - th) / 2.0F, tw, th)
            Dim t = Theme.Ease(_knob)
            Dim offColor = If(_hover, Theme.Accent, Theme.Border)
            Dim fill = If(Enabled, Theme.Mix(offColor, Theme.Jade, t), Theme.Border)
            Using path = Theme.RoundedRect(track, th / 2.0F), b As New SolidBrush(fill)
                g.FillPath(b, path)
            End Using
            If Focused AndAlso ShowFocusCues Then
                Using path = Theme.RoundedRect(RectangleF.Inflate(track, Theme.Dpi(2), Theme.Dpi(2)), th / 2.0F + Theme.Dpi(2)),
                      p As New Pen(Theme.Jade)
                    g.DrawPath(p, path)
                End Using
            End If
            Dim k = th - Theme.Dpi(6)
            Dim kx = track.X + Theme.Dpi(3) + (tw - k - Theme.Dpi(6)) * t
            Using b As New SolidBrush(Color.FromArgb(40, 0, 0, 0))
                g.FillEllipse(b, kx, track.Y + Theme.Dpi(4), k, k)
            End Using
            Using b As New SolidBrush(Color.White)
                g.FillEllipse(b, kx, track.Y + Theme.Dpi(3), k, k)
            End Using

            Dim x = CInt(track.Right) + Theme.Dpi(12)
            Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix
            Dim fg = If(Enabled, Theme.TextPrimary, Theme.TextMuted)
            If Caption.Length = 0 Then
                TextRenderer.DrawText(g, Text, Font, New Rectangle(x, 0, Width - x, Height), fg, flags Or TextFormatFlags.VerticalCenter)
            Else
                Dim lh = TextRenderer.MeasureText(g, "Ag", Font, Size, flags).Height
                Dim ch = TextRenderer.MeasureText(g, "Ag", Theme.Caption, Size, flags).Height
                Dim y = (Height - lh - ch) \ 2
                TextRenderer.DrawText(g, Text, Font, New Rectangle(x, y, Width - x, lh), fg, flags)
                TextRenderer.DrawText(g, Caption, Theme.Caption, New Rectangle(x, y + lh, Width - x, ch), Theme.TextMuted, flags)
            End If
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _anim.Dispose()
            MyBase.Dispose(disposing)
        End Sub

    End Class

End Namespace
