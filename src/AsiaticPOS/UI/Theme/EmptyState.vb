Namespace UI.Theming

    ''' <summary>
    ''' Friendly empty state (plan.md UI rule 8): icon in a soft jade circle,
    ''' a short title, one plain line, and an optional action button.
    ''' Fades in when shown. Fill the area it covers (e.g. Dock = Fill).
    ''' </summary>
    Public Class EmptyState
        Inherits Control

        Private ReadOnly _action As New RoundedButton("", ButtonKind.Secondary)
        Private ReadOnly _fade As New Timer() With {.Interval = 15}
        Private _alpha As Single = 1.0F
        Private _glyph As String = ChrW(&HE946)
        Private _title As String = ""
        Private _line As String = ""

        Public Event ActionClick As EventHandler

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            SetStyle(ControlStyles.Selectable, False)
            BackColor = Theme.Surface
            _action.Visible = False
            AddHandler _action.Click, Sub() RaiseEvent ActionClick(Me, EventArgs.Empty)
            Controls.Add(_action)
            AddHandler _fade.Tick, Sub()
                                       _alpha = Math.Min(1.0F, _alpha + 0.09F)
                                       If _alpha >= 1.0F Then _fade.Stop()
                                       Invalidate()
                                   End Sub
        End Sub

        ''' <summary>Sets the content; actionText = "" hides the button.</summary>
        Public Sub SetContent(glyph As String, title As String, line As String, Optional actionText As String = "",
                              Optional actionKind As ButtonKind = ButtonKind.Secondary, Optional actionGlyph As String = "")
            _glyph = glyph : _title = title : _line = line
            _action.Text = actionText
            _action.Kind = actionKind
            _action.Glyph = actionGlyph
            _action.Visible = actionText.Length > 0
            _action.Width = _action.PreferredWidth()
            PerformLayout()
            Invalidate()
        End Sub

        Protected Overrides Sub OnVisibleChanged(e As EventArgs)
            MyBase.OnVisibleChanged(e)
            If Visible Then
                _alpha = 0.0F
                _fade.Start()
            End If
        End Sub

        Private Function BlockTop() As Integer
            Dim blockH = Theme.Dpi(64 + 18 + 26 + 24) + If(_action.Visible, Theme.Dpi(20) + _action.Height, 0)
            Return Math.Max(Theme.Dpi(12), (Height - blockH) \ 2)
        End Function

        Protected Overrides Sub OnLayout(e As LayoutEventArgs)
            MyBase.OnLayout(e)
            _action.Location = New Point((Width - _action.Width) \ 2, BlockTop() + Theme.Dpi(64 + 18 + 26 + 24 + 20))
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            g.Clear(BackColor)
            Theme.HighQuality(g)
            Dim a = Theme.Ease(_alpha)
            Dim top = BlockTop() + CInt((1 - a) * Theme.Dpi(10))
            Dim cx = Width \ 2

            Dim circle As New RectangleF(cx - Theme.Dpi(32), top, Theme.Dpi(64), Theme.Dpi(64))
            Using b As New SolidBrush(Theme.Mix(BackColor, Theme.JadeSoft, a))
                g.FillEllipse(b, circle)
            End Using
            TextRenderer.DrawText(g, _glyph, Theme.IconFont(20.0F), Rectangle.Round(circle), Theme.Mix(BackColor, Theme.Jade, a),
                TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)

            Dim flags = TextFormatFlags.HorizontalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix
            TextRenderer.DrawText(g, _title, Theme.SectionTitle, New Rectangle(0, top + Theme.Dpi(82), Width, Theme.Dpi(26)),
                Theme.Mix(BackColor, Theme.TextPrimary, a), flags)
            TextRenderer.DrawText(g, _line, Theme.Body, New Rectangle(Theme.Dpi(16), top + Theme.Dpi(110), Width - Theme.Dpi(32), Theme.Dpi(22)),
                Theme.Mix(BackColor, Theme.TextMuted, a), flags)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _fade.Dispose()
            MyBase.Dispose(disposing)
        End Sub

    End Class

End Namespace
