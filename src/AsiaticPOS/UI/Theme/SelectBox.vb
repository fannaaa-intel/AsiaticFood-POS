Namespace UI.Theming

    ''' <summary>
    ''' Rounded drop-down field that matches InputBox. Click (or Space/Enter/
    ''' Alt+Down) opens a styled list; Up/Down change the choice directly.
    ''' Items are any objects; their ToString() is shown.
    ''' </summary>
    Public Class SelectBox
        Inherits Control

        Private ReadOnly _items As New List(Of Object)
        Private _index As Integer = -1
        Private _hover As Boolean
        Private _hasError As Boolean
        Private ReadOnly _menu As New ContextMenuStrip()

        Public Event SelectedIndexChanged As EventHandler

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw Or ControlStyles.Selectable, True)
            TabStop = True
            Cursor = Cursors.Hand
            Size = Theme.Dpi(260, 46)
            _menu.Renderer = New MenuRenderer()
            _menu.ShowImageMargin = False
            _menu.Font = New Font(Theme.FontName, 10.5F)
            _menu.Padding = New Padding(Theme.Dpi(4))
        End Sub

        Public Property Placeholder As String = "Choose..."

        Public Sub SetItems(items As IEnumerable(Of Object))
            _items.Clear()
            _items.AddRange(items)
            _index = -1
            Invalidate()
        End Sub

        Public ReadOnly Property Items As IReadOnlyList(Of Object)
            Get
                Return _items
            End Get
        End Property

        Public Property SelectedIndex As Integer
            Get
                Return _index
            End Get
            Set(value As Integer)
                If value < -1 OrElse value >= _items.Count OrElse value = _index Then Return
                _index = value
                Invalidate()
                RaiseEvent SelectedIndexChanged(Me, EventArgs.Empty)
            End Set
        End Property

        Public ReadOnly Property SelectedItem As Object
            Get
                Return If(_index >= 0, _items(_index), Nothing)
            End Get
        End Property

        Public Property HasError As Boolean
            Get
                Return _hasError
            End Get
            Set(value As Boolean)
                _hasError = value
                Invalidate()
            End Set
        End Property

        Private Sub OpenList()
            If _items.Count = 0 OrElse Not Enabled Then Return
            _menu.Items.Clear()
            For i = 0 To _items.Count - 1
                Dim idx = i
                Dim mi As New ToolStripMenuItem(_items(i).ToString()) With {
                    .Checked = (i = _index),
                    .AutoSize = False,
                    .Size = New Size(Width - Theme.Dpi(8), Theme.Dpi(38)),
                    .Padding = New Padding(Theme.Dpi(8), 0, 0, 0)}
                AddHandler mi.Click, Sub() SelectedIndex = idx
                _menu.Items.Add(mi)
            Next
            _menu.MinimumSize = New Size(Width, 0)
            _menu.Show(Me, New Point(0, Height + Theme.Dpi(4)))
            If _index >= 0 Then _menu.Items(_index).Select()
        End Sub

        Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
            MyBase.OnMouseDown(e)
            Focus()
            If e.Button = MouseButtons.Left Then OpenList()
        End Sub

        Protected Overrides Function IsInputKey(keyData As Keys) As Boolean
            If keyData = Keys.Up OrElse keyData = Keys.Down Then Return True
            Return MyBase.IsInputKey(keyData)
        End Function

        Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
            MyBase.OnKeyDown(e)
            Select Case e.KeyCode
                Case Keys.Space, Keys.F4
                    OpenList() : e.Handled = True
                Case Keys.Down
                    If e.Alt Then OpenList() Else SelectedIndex = Math.Min(_items.Count - 1, _index + 1)
                    e.Handled = True
                Case Keys.Up
                    SelectedIndex = Math.Max(0, _index - 1) : e.Handled = True
            End Select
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

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            g.Clear(Theme.BackOf(Me))
            Theme.HighQuality(g)
            Dim open = _menu.Visible
            Dim border As Color, penW As Single = 1.0F
            If _hasError Then
                border = Theme.DangerFg : penW = 1.5F
            ElseIf Focused OrElse open Then
                border = Theme.Jade : penW = 1.5F
            ElseIf _hover AndAlso Enabled Then
                border = Theme.Accent
            Else
                border = Theme.Border
            End If
            Dim r As New RectangleF(penW / 2.0F, penW / 2.0F, Width - penW, Height - penW)
            Using path = Theme.RoundedRect(r, Theme.Dpi(10))
                Using b As New SolidBrush(If(Enabled, Theme.Surface, Theme.Canvas))
                    g.FillPath(b, path)
                End Using
                Using p As New Pen(border, penW)
                    g.DrawPath(p, path)
                End Using
            End Using
            Dim text = If(_index >= 0, _items(_index).ToString(), Placeholder)
            Using f As New Font(Theme.FontName, 10.5F)
                TextRenderer.DrawText(g, text, f, New Rectangle(Theme.Dpi(14), 0, Width - Theme.Dpi(48), Height),
                    If(_index >= 0 AndAlso Enabled, Theme.TextPrimary, Theme.TextMuted),
                    TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine)
            End Using
            TextRenderer.DrawText(g, ChrW(&HE70D), Theme.IconFont(9.0F), New Rectangle(Width - Theme.Dpi(36), 0, Theme.Dpi(24), Height),
                If(Focused OrElse open, Theme.Jade, Theme.TextMuted),
                TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _menu.Dispose()
            MyBase.Dispose(disposing)
        End Sub

        ''' <summary>Flat white list with rounded jade-soft hover and a jade check.</summary>
        Private NotInheritable Class MenuRenderer
            Inherits ToolStripProfessionalRenderer

            Private Shared ReadOnly CheckedFont As New Font(Theme.FontNameSemibold, 10.5F)

            Protected Overrides Sub OnRenderToolStripBackground(e As ToolStripRenderEventArgs)
                e.Graphics.Clear(Theme.Surface)
            End Sub

            Protected Overrides Sub OnRenderToolStripBorder(e As ToolStripRenderEventArgs)
                Using p As New Pen(Theme.Border)
                    e.Graphics.DrawRectangle(p, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1)
                End Using
            End Sub

            Protected Overrides Sub OnRenderMenuItemBackground(e As ToolStripItemRenderEventArgs)
                Dim g = e.Graphics
                Theme.HighQuality(g)
                Dim r As New RectangleF(2, 1, e.Item.Width - 4, e.Item.Height - 2)
                Dim mi = TryCast(e.Item, ToolStripMenuItem)
                Dim fill As Color = Color.Empty
                If e.Item.Selected Then
                    fill = Theme.JadeSoft
                ElseIf mi IsNot Nothing AndAlso mi.Checked Then
                    fill = Theme.Tint
                End If
                If Not fill.IsEmpty Then
                    Using path = Theme.RoundedRect(r, Theme.Dpi(8)), b As New SolidBrush(fill)
                        g.FillPath(b, path)
                    End Using
                End If
            End Sub

            Protected Overrides Sub OnRenderItemText(e As ToolStripItemTextRenderEventArgs)
                Dim mi = TryCast(e.Item, ToolStripMenuItem)
                Dim isChecked = mi IsNot Nothing AndAlso mi.Checked
                Dim r As New Rectangle(Theme.Dpi(12), 0, e.Item.Width - Theme.Dpi(44), e.Item.Height)
                TextRenderer.DrawText(e.Graphics, e.Text, If(isChecked, CheckedFont, e.TextFont), r,
                    Theme.TextPrimary, TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix)
                If isChecked Then
                    TextRenderer.DrawText(e.Graphics, ChrW(&HE73E), Theme.IconFont(9.0F),
                        New Rectangle(e.Item.Width - Theme.Dpi(32), 0, Theme.Dpi(20), e.Item.Height), Theme.Jade,
                        TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                End If
            End Sub

            Protected Overrides Sub OnRenderItemCheck(e As ToolStripItemImageRenderEventArgs)
                ' Check is drawn in OnRenderItemText.
            End Sub
        End Class

    End Class

End Namespace
