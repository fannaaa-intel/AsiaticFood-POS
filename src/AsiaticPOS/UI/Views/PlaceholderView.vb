Imports AsiaticPOS.UI.Theming

Namespace UI.Views

    ''' <summary>
    ''' Optional hook for views: MainForm calls OnNavigatedTo every time the
    ''' view is shown (cached views use it to reload their data).
    ''' </summary>
    Public Interface IPageView
        Sub OnNavigatedTo()
    End Interface

    ''' <summary>
    ''' Stand-in for screens that later phases build: one wide card across the
    ''' top (icon tile, heading + one line, action on the right).
    ''' Each real view (DashboardView, PosView ...) replaces one of these.
    ''' </summary>
    Public Class PlaceholderView
        Inherits UserControl

        Private ReadOnly _card As New Card()
        Private ReadOnly _iconTile As New IconTile()
        Private ReadOnly _heading As New Label()
        Private ReadOnly _line As New Label()
        Private ReadOnly _toastButton As New RoundedButton("Show sample toast", ButtonKind.Secondary)

        Public Sub New(heading As String, glyph As String, line As String)
            AutoScaleMode = AutoScaleMode.None
            BackColor = Theme.Canvas
            DoubleBuffered = True

            _iconTile.Glyph = glyph

            _heading.Text = heading
            _heading.Font = Theme.SectionTitle
            _heading.ForeColor = Theme.TextPrimary
            _heading.BackColor = Theme.Surface
            _heading.AutoSize = True

            _line.Text = line
            _line.Font = Theme.Body
            _line.ForeColor = Theme.TextMuted
            _line.BackColor = Theme.Surface
            _line.AutoSize = True

            _toastButton.Glyph = ChrW(&HE7E7) ' Message
            _toastButton.Width = _toastButton.PreferredWidth()
            AddHandler _toastButton.Click, Sub()
                                               Dim main = TryCast(FindForm(), Forms.MainForm)
                                               main?.ShowToast(heading & " opened")
                                           End Sub

            _card.Controls.AddRange(New Control() {_iconTile, _heading, _line, _toastButton})
            _card.Height = Theme.Dpi(104)
            _card.Location = Point.Empty
            AddHandler _card.Layout, AddressOf LayoutCard
            Controls.Add(_card)
        End Sub

        Protected Overrides Sub OnLayout(e As LayoutEventArgs)
            MyBase.OnLayout(e)
            _card.Width = ClientSize.Width
        End Sub

        Private Sub LayoutCard(sender As Object, e As LayoutEventArgs)
            Dim pad = Theme.Dpi(22)
            Dim h = _card.ClientSize.Height
            _iconTile.Location = New Point(pad, (h - _iconTile.Height) \ 2)
            _toastButton.Location = New Point(_card.ClientSize.Width - pad - _toastButton.Width, (h - _toastButton.Height) \ 2)

            Dim textX = _iconTile.Right + Theme.Dpi(16)
            Dim blockH = _heading.Height + Theme.Dpi(2) + _line.Height
            Dim y = (h - blockH) \ 2
            _heading.Location = New Point(textX, y)
            _line.Location = New Point(textX, _heading.Bottom + Theme.Dpi(2))
        End Sub

        ''' <summary>Rounded Tint square holding a Primary glyph.</summary>
        Private NotInheritable Class IconTile
            Inherits Control

            Public Property Glyph As String = ""

            Public Sub New()
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                SetStyle(ControlStyles.Selectable, False)
                Size = Theme.Dpi(56, 56)
            End Sub

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g = e.Graphics
                g.Clear(Theme.BackOf(Me))
                Theme.HighQuality(g)
                Using path = Theme.RoundedRect(New RectangleF(0, 0, Width, Height), Theme.Dpi(14)),
                      b As New SolidBrush(Theme.JadeSoft)
                    g.FillPath(b, path)
                End Using
                TextRenderer.DrawText(g, Glyph, Theme.IconFont(18.0F), ClientRectangle, Theme.Jade,
                    TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
            End Sub
        End Class

    End Class

End Namespace
