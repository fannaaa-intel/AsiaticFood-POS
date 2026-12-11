Namespace UI.Theming

    ''' <summary>
    ''' DataGridView in the app's style: no outer border, roomy rows, muted
    ''' header with a hairline, soft hover row, Tint selection, and no visible
    ''' scrollbar (mouse wheel and keys still scroll). Screens paint their own
    ''' rich cells in CellPainting.
    ''' </summary>
    Public Class ThemedGrid
        Inherits DataGridView

        Private _hoverRow As Integer = -1

        Public Sub New()
            DoubleBuffered = True
            BorderStyle = BorderStyle.None
            BackgroundColor = Theme.Surface
            GridColor = Theme.Border
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal
            RowHeadersVisible = False
            AllowUserToAddRows = False
            AllowUserToDeleteRows = False
            AllowUserToResizeRows = False
            AllowUserToResizeColumns = False
            AllowUserToOrderColumns = False
            Me.ReadOnly = True
            MultiSelect = False
            SelectionMode = DataGridViewSelectionMode.FullRowSelect
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None
            ScrollBars = ScrollBars.None
            StandardTab = True
            ShowCellToolTips = False

            EnableHeadersVisualStyles = False
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing
            ColumnHeadersHeight = Theme.Dpi(42)
            With ColumnHeadersDefaultCellStyle
                .BackColor = Theme.Surface
                .ForeColor = Theme.TextMuted
                .SelectionBackColor = Theme.Surface
                .SelectionForeColor = Theme.TextMuted
                .Font = Theme.CaptionSemibold
                .Padding = New Padding(Theme.Dpi(12), 0, Theme.Dpi(12), 0)
                .WrapMode = DataGridViewTriState.False
            End With

            RowTemplate.Height = Theme.Dpi(58)
            With DefaultCellStyle
                .BackColor = Theme.Surface
                .ForeColor = Theme.TextPrimary
                .SelectionBackColor = Theme.Tint
                .SelectionForeColor = Theme.TextPrimary
                .Font = Theme.Body
                .Padding = New Padding(Theme.Dpi(12), 0, Theme.Dpi(12), 0)
                .WrapMode = DataGridViewTriState.False
            End With
        End Sub

        ''' <summary>
        ''' Columns share the width by FillWeight (set it per column); columns with
        ''' AutoSizeMode = None keep their own Width. Done by hand because the
        ''' built-in Fill mode ignores weights for columns added before sizing.
        ''' </summary>
        Public Sub FitColumns()
            If Columns.Count = 0 OrElse ClientSize.Width <= 0 Then Return
            Dim fixedW = 0, weight = 0.0F
            For Each c As DataGridViewColumn In Columns
                If Not c.Visible Then Continue For
                If c.AutoSizeMode = DataGridViewAutoSizeColumnMode.None Then fixedW += c.Width Else weight += c.FillWeight
            Next
            Dim free = Math.Max(0, ClientSize.Width - fixedW)
            Dim used = 0
            Dim last As DataGridViewColumn = Nothing
            For Each c As DataGridViewColumn In Columns
                If Not c.Visible OrElse c.AutoSizeMode = DataGridViewAutoSizeColumnMode.None Then Continue For
                c.Width = Math.Max(c.MinimumWidth, CInt(free * c.FillWeight / Math.Max(1.0F, weight)))
                used += c.Width
                last = c
            Next
            If last IsNot Nothing Then last.Width = Math.Max(last.MinimumWidth, last.Width + (free - used))
        End Sub

        Protected Overrides Sub OnSizeChanged(e As EventArgs)
            MyBase.OnSizeChanged(e)
            FitColumns()
        End Sub

        ''' <summary>Row under the mouse (-1 when none).</summary>
        Public ReadOnly Property HoverRow As Integer
            Get
                Return _hoverRow
            End Get
        End Property

        ''' <summary>Background for a row (selected / hover / normal).</summary>
        Public Function RowBack(rowIndex As Integer) As Color
            If rowIndex >= 0 AndAlso rowIndex < Rows.Count AndAlso Rows(rowIndex).Selected Then Return Theme.Tint
            If rowIndex = _hoverRow Then Return Theme.Mix(Theme.Surface, Theme.Tint, 0.55F)
            Return Theme.Surface
        End Function

        Protected Overrides Sub OnCellMouseEnter(e As DataGridViewCellEventArgs)
            MyBase.OnCellMouseEnter(e)
            If e.RowIndex <> _hoverRow Then
                Dim old = _hoverRow
                _hoverRow = e.RowIndex
                If old >= 0 AndAlso old < Rows.Count Then InvalidateRow(old)
                If _hoverRow >= 0 Then InvalidateRow(_hoverRow)
            End If
        End Sub

        Protected Overrides Sub OnMouseLeave(e As EventArgs)
            MyBase.OnMouseLeave(e)
            Dim old = _hoverRow
            _hoverRow = -1
            If old >= 0 AndAlso old < Rows.Count Then InvalidateRow(old)
        End Sub

        Protected Overrides Sub OnCellPainting(e As DataGridViewCellPaintingEventArgs)
            ' Header: plain surface with a hairline under it.
            If e.RowIndex = -1 Then
                Using b As New SolidBrush(Theme.Surface)
                    e.Graphics.FillRectangle(b, e.CellBounds)
                End Using
                Using p As New Pen(Theme.Border)
                    e.Graphics.DrawLine(p, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1)
                End Using
                e.PaintContent(e.CellBounds)
                e.Handled = True
                Return
            End If
            MyBase.OnCellPainting(e)
        End Sub

        ''' <summary>Paints a body cell's background (hover/selection aware) and bottom hairline.</summary>
        Public Sub PaintRowBackground(e As DataGridViewCellPaintingEventArgs)
            Using b As New SolidBrush(RowBack(e.RowIndex))
                e.Graphics.FillRectangle(b, e.CellBounds)
            End Using
            Using p As New Pen(Theme.Border)
                e.Graphics.DrawLine(p, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1)
            End Using
        End Sub

        Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
            ' Scrollbars are hidden, so scroll rows by hand.
            If Rows.Count = 0 Then Return
            Dim stepRows = Math.Max(1, SystemInformation.MouseWheelScrollLines)
            Dim first = Math.Max(0, FirstDisplayedScrollingRowIndex)
            Dim visible = Math.Max(1, DisplayedRowCount(False))
            Dim maxFirst = Math.Max(0, Rows.Count - visible)
            Dim target = If(e.Delta > 0, first - stepRows, first + stepRows)
            target = Math.Max(0, Math.Min(maxFirst, target))
            If target <> first Then FirstDisplayedScrollingRowIndex = target
        End Sub

    End Class

End Namespace
