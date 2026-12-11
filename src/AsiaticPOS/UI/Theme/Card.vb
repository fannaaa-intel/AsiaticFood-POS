Namespace UI.Theming

    ''' <summary>
    ''' White card with a 1px Border hairline and ~12px rounded corners
    ''' (plan.md "Typography &amp; shape"). Put content inside; Padding keeps
    ''' it clear of the edge.
    ''' </summary>
    Public Class Card
        Inherits Panel

        Private _radius As Integer = Theme.CardRadius

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            BackColor = Theme.Surface
            ForeColor = Theme.TextPrimary
            Padding = New Padding(Theme.Dpi(20))
        End Sub

        ''' <summary>Corner radius at 100% scaling.</summary>
        Public Property Radius As Integer
            Get
                Return _radius
            End Get
            Set(value As Integer)
                _radius = Math.Max(0, value)
                Invalidate()
            End Set
        End Property

        Protected Overrides Sub OnPaintBackground(e As PaintEventArgs)
            Dim g = e.Graphics
            g.Clear(Theme.BackOf(Me))
            Theme.HighQuality(g)

            Dim r As New RectangleF(0.5F, 0.5F, Width - 1.0F, Height - 1.0F)
            Using path = Theme.RoundedRect(r, Theme.Dpi(_radius))
                Using b As New SolidBrush(BackColor)
                    g.FillPath(b, path)
                End Using
                Using p As New Pen(Theme.Border)
                    g.DrawPath(p, path)
                End Using
            End Using
        End Sub

    End Class

End Namespace
