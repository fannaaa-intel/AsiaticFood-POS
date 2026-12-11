Imports System.Drawing.Drawing2D

Namespace UI.Theming

    ''' <summary>
    ''' Sidebar background: the 4-stop gradient from plan.md, drawn with a
    ''' LinearGradientBrush + ColorBlend. Angle is in GDI+ degrees (clockwise
    ''' from the x-axis), so 80 = top to bottom with a slight lean, which is
    ''' the plan's "~170°" in CSS terms.
    ''' Child controls with BackColor = Transparent show the gradient through.
    ''' </summary>
    Public Class GradientPanel
        Inherits Panel

        Private _stops As Color() = Theme.SidebarStops
        Private _angle As Single = 80.0F

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            BackColor = Theme.SidebarStops(2)
        End Sub

        Public Property Stops As Color()
            Get
                Return _stops
            End Get
            Set(value As Color())
                If value Is Nothing OrElse value.Length < 2 Then Throw New ArgumentException("At least 2 colors.")
                _stops = value
                Invalidate(True)
            End Set
        End Property

        Public Property Angle As Single
            Get
                Return _angle
            End Get
            Set(value As Single)
                _angle = value
                Invalidate(True)
            End Set
        End Property

        Protected Overrides Sub OnPaintBackground(e As PaintEventArgs)
            Dim r = ClientRectangle
            If r.Width <= 0 OrElse r.Height <= 0 Then Return

            Using brush As New LinearGradientBrush(r, _stops(0), _stops(_stops.Length - 1), _angle)
                Dim blend As New ColorBlend(_stops.Length)
                blend.Colors = _stops
                Dim positions(_stops.Length - 1) As Single
                For i = 0 To _stops.Length - 1
                    positions(i) = CSng(i / (_stops.Length - 1))
                Next
                blend.Positions = positions
                brush.InterpolationColors = blend
                e.Graphics.FillRectangle(brush, r)
            End Using
        End Sub

    End Class

End Namespace
