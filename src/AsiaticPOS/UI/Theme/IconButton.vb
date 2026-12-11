Namespace UI.Theming

    ''' <summary>Small square icon button with a soft rounded hover and a tooltip.</summary>
    Public Class IconButton
        Inherits Control

        Private _hover As Boolean
        Private _glyph As String = ""
        Private ReadOnly _tip As New ToolTip()

        Public Sub New(glyph As String, tooltip As String, Optional danger As Boolean = False)
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw Or ControlStyles.Selectable, True)
            TabStop = True
            Cursor = Cursors.Hand
            Size = Theme.Dpi(40, 40)   ' plan.md rule 3: targets >= 40px
            _glyph = glyph
            IsDanger = danger
            _tip.SetToolTip(Me, tooltip)
        End Sub

        Public Property IsDanger As Boolean

        Public Property Glyph As String
            Get
                Return _glyph
            End Get
            Set(value As String)
                _glyph = value
                Invalidate()
            End Set
        End Property

        Public Sub SetTooltip(text As String)
            _tip.SetToolTip(Me, text)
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

        Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
            MyBase.OnKeyDown(e)
            If e.KeyCode = Keys.Space OrElse e.KeyCode = Keys.Enter Then OnClick(EventArgs.Empty) : e.Handled = True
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
            Dim r As New RectangleF(0.5F, 0.5F, Width - 1.0F, Height - 1.0F)
            If (_hover OrElse (Focused AndAlso ShowFocusCues)) AndAlso Enabled Then
                Using path = Theme.RoundedRect(r, Theme.Dpi(9)), b As New SolidBrush(If(IsDanger, Theme.DangerBg, Theme.JadeSoft))
                    g.FillPath(b, path)
                End Using
            End If
            Dim fg = If(Not Enabled, Theme.Border, If(_hover, If(IsDanger, Theme.DangerFg, Theme.Jade), Theme.TextMuted))
            TextRenderer.DrawText(g, _glyph, Theme.IconFont(10.5F), ClientRectangle, fg,
                TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _tip.Dispose()
            MyBase.Dispose(disposing)
        End Sub

    End Class

End Namespace
