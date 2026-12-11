Imports System.Drawing.Drawing2D
Imports AsiaticPOS.Data
Imports AsiaticPOS.Models
Imports AsiaticPOS.Services
Imports AsiaticPOS.UI.Theming

Namespace UI.Forms

    ''' <summary>
    ''' Recall a held order (plan.md section 6, Hold / recall). Lists held
    ''' orders newest first; pick one and Recall (or double-click). The bin icon
    ''' discards a held order after a confirmation. Returns OK with SelectedSaleId.
    ''' </summary>
    Public NotInheritable Class RecallDialog
        Inherits DialogBase

        Private Const BodyW As Integer = 560

        Private ReadOnly _list As New HeldList()
        Private ReadOnly _empty As New EmptyState()
        Private ReadOnly _error As New Label()
        Private ReadOnly _recall As RoundedButton

        Public ReadOnly Property SelectedSaleId As Integer

        Public Sub New(held As List(Of HeldSaleSummary))
            DialogTitle = "Recall an order"
            DialogSubtitle = "Orders put on hold. They have no receipt number yet and stock is not taken."

            _list.SetBounds(0, 0, Theme.Dpi(BodyW), Theme.Dpi(380))
            _empty.Bounds = _list.Bounds
            _empty.SetContent(ChrW(&HE81C), "No held orders", "Use Hold on the selling screen to park an order for later.")
            _error.Font = Theme.CaptionSemibold
            _error.ForeColor = Theme.DangerFg
            _error.BackColor = Theme.Surface
            _error.AutoEllipsis = True
            _error.SetBounds(2, Theme.Dpi(388), Theme.Dpi(BodyW), Theme.Dpi(20))
            Body.Controls.AddRange(New Control() {_list, _empty, _error})

            Dim cancel = AddFooterButton("Cancel", ButtonKind.Secondary)
            _recall = AddFooterButton("Recall order", ButtonKind.Primary, ChrW(&HE7A7))
            AddHandler cancel.Click, Sub() DialogResult = DialogResult.Cancel
            AddHandler _recall.Click, Sub() Pick(_list.SelectedId)
            AddHandler _list.RowActivated, Sub(id) Pick(id)
            AddHandler _list.DeleteClicked, AddressOf OnDelete
            AddHandler _list.SelectionChanged, Sub() _recall.Enabled = _list.SelectedId > 0
            AcceptButton = _recall
            CancelButton = cancel

            ClientSize = New Size(Theme.Dpi(BodyW + PadX * 2), Theme.Dpi(HeaderH + FooterH + 414))
            SetItems(held)
        End Sub

        Private Sub SetItems(held As List(Of HeldSaleSummary))
            _list.SetItems(held)
            Dim none = held.Count = 0
            _empty.Visible = none
            _list.Visible = Not none
            _recall.Enabled = _list.SelectedId > 0
        End Sub

        Protected Overrides Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            _list.Focus()
        End Sub

        Private Sub Pick(saleId As Integer)
            If saleId <= 0 Then Return
            _SelectedSaleId = saleId
            DialogResult = DialogResult.OK
        End Sub

        Private Sub OnDelete(saleId As Integer)
            Dim item = _list.Items.FirstOrDefault(Function(h) h.SaleId = saleId)
            If item Is Nothing Then Return
            If Not ConfirmDialog.Ask(Me, "Discard held order?",
                $"The order held at {item.HeldAt:h:mm tt} ({item.PieceCount} pcs, {PricingService.Peso(item.Total)}) will be removed. Nothing was charged.",
                "Discard", danger:=True) Then Return
            Try
                SaleRepo.DeleteHeld(saleId)
                SetItems(SaleRepo.GetHeld())
                _error.Text = ""
            Catch ex As Exception
                _error.Text = Db.FriendlyMessage(ex)
            End Try
        End Sub

        ' =======================================================================
        ''' <summary>Held orders as rows: time + cashier, product names, total, bin.</summary>
        Private NotInheritable Class HeldList
            Inherits Control

            Private _items As New List(Of HeldSaleSummary)
            Private _selected As Integer = -1
            Private _hover As Integer = -1
            Private _hoverDelete As Boolean
            Private _offset As Integer

            Public Event RowActivated(saleId As Integer)
            Public Event DeleteClicked(saleId As Integer)
            Public Event SelectionChanged As EventHandler

            Public Sub New()
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw Or ControlStyles.Selectable, True)
                TabStop = True
                BackColor = Theme.Surface
            End Sub

            Public ReadOnly Property Items As List(Of HeldSaleSummary)
                Get
                    Return _items
                End Get
            End Property

            Public ReadOnly Property SelectedId As Integer
                Get
                    Return If(_selected >= 0 AndAlso _selected < _items.Count, _items(_selected).SaleId, 0)
                End Get
            End Property

            Public Sub SetItems(items As List(Of HeldSaleSummary))
                _items = items
                _selected = If(items.Count > 0, 0, -1)
                _offset = 0
                Invalidate()
                RaiseEvent SelectionChanged(Me, EventArgs.Empty)
            End Sub

            Private ReadOnly Property RowH As Integer
                Get
                    Return Theme.Dpi(72)
                End Get
            End Property

            Private Function RowRect(i As Integer) As Rectangle
                Return New Rectangle(0, i * (RowH + Theme.Dpi(8)) - _offset, Width, RowH)
            End Function

            Private Function DeleteRect(row As Rectangle) As Rectangle
                Dim s = Theme.Dpi(40)
                Return New Rectangle(row.Right - Theme.Dpi(12) - s, row.Y + (row.Height - s) \ 2, s, s)
            End Function

            Private Function MaxOffset() As Integer
                Return Math.Max(0, _items.Count * (RowH + Theme.Dpi(8)) - Theme.Dpi(8) - Height)
            End Function

            Private Function HitRow(p As Point) As Integer
                For i = 0 To _items.Count - 1
                    If RowRect(i).Contains(p) Then Return i
                Next
                Return -1
            End Function

            Private Sub SelectRow(i As Integer)
                If i < 0 OrElse i >= _items.Count Then Return
                _selected = i
                Dim r = RowRect(i)
                If r.Top < 0 Then _offset += r.Top
                If r.Bottom > Height Then _offset += r.Bottom - Height
                _offset = Math.Max(0, Math.Min(MaxOffset(), _offset))
                Invalidate()
                RaiseEvent SelectionChanged(Me, EventArgs.Empty)
            End Sub

            Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
                MyBase.OnMouseMove(e)
                Dim i = HitRow(e.Location)
                Dim onDelete = i >= 0 AndAlso DeleteRect(RowRect(i)).Contains(e.Location)
                If i <> _hover OrElse onDelete <> _hoverDelete Then
                    _hover = i : _hoverDelete = onDelete
                    Invalidate()
                End If
                Cursor = If(i >= 0, Cursors.Hand, Cursors.Default)
            End Sub

            Protected Overrides Sub OnMouseLeave(e As EventArgs)
                MyBase.OnMouseLeave(e)
                _hover = -1 : _hoverDelete = False
                Invalidate()
            End Sub

            Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
                MyBase.OnMouseDown(e)
                Focus()
                Dim i = HitRow(e.Location)
                If i < 0 Then Return
                If DeleteRect(RowRect(i)).Contains(e.Location) Then
                    RaiseEvent DeleteClicked(_items(i).SaleId)
                    Return
                End If
                SelectRow(i)
            End Sub

            Protected Overrides Sub OnMouseDoubleClick(e As MouseEventArgs)
                MyBase.OnMouseDoubleClick(e)
                Dim i = HitRow(e.Location)
                If i >= 0 AndAlso Not DeleteRect(RowRect(i)).Contains(e.Location) Then RaiseEvent RowActivated(_items(i).SaleId)
            End Sub

            Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
                MyBase.OnMouseWheel(e)
                _offset = Math.Max(0, Math.Min(MaxOffset(), _offset - Math.Sign(e.Delta) * RowH))
                Invalidate()
            End Sub

            Protected Overrides Function IsInputKey(keyData As Keys) As Boolean
                Return keyData = Keys.Up OrElse keyData = Keys.Down OrElse MyBase.IsInputKey(keyData)
            End Function

            Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
                MyBase.OnKeyDown(e)
                If e.KeyCode = Keys.Down Then SelectRow(_selected + 1) : e.Handled = True
                If e.KeyCode = Keys.Up Then SelectRow(_selected - 1) : e.Handled = True
                If e.KeyCode = Keys.Delete AndAlso SelectedId > 0 Then RaiseEvent DeleteClicked(SelectedId) : e.Handled = True
            End Sub

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g = e.Graphics
                g.Clear(BackColor)
                Theme.HighQuality(g)
                Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix Or TextFormatFlags.EndEllipsis
                For i = 0 To _items.Count - 1
                    Dim row = RowRect(i)
                    If row.Bottom < 0 OrElse row.Top > Height Then Continue For
                    Dim it = _items(i)
                    Dim sel = i = _selected
                    Dim rf As New RectangleF(row.X + 0.5F, row.Y + 0.5F, row.Width - 1.0F, row.Height - 1.0F)
                    Using path = Theme.RoundedRect(rf, Theme.Dpi(12)),
                          b As New SolidBrush(If(sel, Theme.JadeSoft, If(i = _hover, Theme.Tint, Theme.Surface))),
                          p As New Pen(If(sel, Theme.Jade, Theme.Border), If(sel, 1.5F, 1.0F))
                        g.FillPath(b, path)
                        g.DrawPath(p, path)
                    End Using

                    ' Time badge
                    Dim badge As New Rectangle(row.X + Theme.Dpi(14), row.Y + Theme.Dpi(14), Theme.Dpi(70), row.Height - Theme.Dpi(28))
                    Using path = Theme.RoundedRect(badge, Theme.Dpi(8)), b As New SolidBrush(If(sel, Theme.Surface, Theme.Canvas))
                        g.FillPath(b, path)
                    End Using
                    TextRenderer.DrawText(g, it.HeldAt.ToString("h:mm"), Theme.BodySemibold, New Rectangle(badge.X, badge.Y + Theme.Dpi(4), badge.Width, Theme.Dpi(20)),
                        Theme.TextPrimary, TextFormatFlags.HorizontalCenter Or TextFormatFlags.NoPadding)
                    TextRenderer.DrawText(g, If(it.HeldAt.Date = DateTime.Today, it.HeldAt.ToString("tt"), it.HeldAt.ToString("MMM d")), Theme.Caption,
                        New Rectangle(badge.X, badge.Y + Theme.Dpi(24), badge.Width, Theme.Dpi(16)), Theme.TextMuted, TextFormatFlags.HorizontalCenter Or TextFormatFlags.NoPadding)

                    Dim del = DeleteRect(row)
                    Dim totalText = PricingService.Peso(it.Total)
                    Dim totalW = TextRenderer.MeasureText(g, totalText, Theme.SectionTitle, Size, flags).Width
                    Dim tx = badge.Right + Theme.Dpi(14)
                    Dim totalX = del.X - Theme.Dpi(14) - totalW
                    TextRenderer.DrawText(g, totalText, Theme.SectionTitle, New Rectangle(totalX, row.Y, totalW + 2, row.Height), Theme.Primary, flags Or TextFormatFlags.VerticalCenter)
                    TextRenderer.DrawText(g, If(it.Preview.Length > 0, it.Preview, "(no items)"), Theme.BodySemibold,
                        New Rectangle(tx, row.Y + Theme.Dpi(15), totalX - tx - Theme.Dpi(12), Theme.Dpi(20)), Theme.TextPrimary, flags)
                    Dim info = $"{it.ItemCount} item{If(it.ItemCount = 1, "", "s")} · {it.PieceCount} pcs · {it.CashierName}"
                    If it.DiscountType <> DiscountType.None Then info &= " · " & If(it.DiscountType = DiscountType.Pwd, "PWD", If(it.DiscountType = DiscountType.Senior, "Senior", "Manual")) & " discount"
                    TextRenderer.DrawText(g, info, Theme.Caption, New Rectangle(tx, row.Y + Theme.Dpi(39), totalX - tx - Theme.Dpi(12), Theme.Dpi(18)), Theme.TextMuted, flags)

                    Dim hot = i = _hover AndAlso _hoverDelete
                    If hot Then
                        Using b As New SolidBrush(Theme.DangerBg)
                            g.FillEllipse(b, del)
                        End Using
                    End If
                    TextRenderer.DrawText(g, ChrW(&HE74D), Theme.IconFont(10.0F), del, If(hot, Theme.DangerFg, Theme.TextMuted),
                        TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                Next
            End Sub
        End Class

    End Class

End Namespace
