Imports System.Globalization
Imports System.Threading.Tasks
Imports AsiaticPOS.Data
Imports AsiaticPOS.Models
Imports AsiaticPOS.Services
Imports AsiaticPOS.UI.Forms
Imports AsiaticPOS.UI.Theming

Namespace UI.Views

    ''' <summary>
    ''' Products (admin, plan.md screen 9 / Phase 4):
    '''   toolbar   : search, Active / Inactive / All, Categories, Add product
    '''   chips     : filter by category (with counts)
    '''   card      : summary + low/out-of-stock pills, then the product grid
    ''' Rows show a picture or initial tile, price, a stock badge, VAT, status
    ''' and row actions (edit; delete if never sold, otherwise deactivate).
    ''' Friendly empty states for: no products, no matches, no inactive, errors.
    ''' Shortcuts: Ctrl+F search, Ctrl+N add, Enter edit, Delete remove.
    ''' </summary>
    Public Class ProductsView
        Inherits UserControl
        Implements IPageView

        Private Const ColProduct As String = "product"
        Private Const ColCategory As String = "category"
        Private Const ColPrice As String = "price"
        Private Const ColStock As String = "stock"
        Private Const ColVat As String = "vat"
        Private Const ColStatus As String = "status"
        Private Const ColActions As String = "actions"

        Private ReadOnly _search As New InputBox() With {.Glyph = ChrW(&HE721), .Placeholder = "Search products", .MaxLength = 60}
        Private ReadOnly _status As New ChipBar()
        Private ReadOnly _categoriesButton As New RoundedButton("Categories", ButtonKind.Secondary) With {.Glyph = ChrW(&HE8FD)}
        Private ReadOnly _addButton As New RoundedButton("Add product", ButtonKind.Primary) With {.Glyph = ChrW(&HE710)}
        Private ReadOnly _categoryChips As New ChipBar()
        Private ReadOnly _card As New Card() With {.Padding = New Padding(0)}
        Private ReadOnly _summary As New SummaryStrip()
        Private ReadOnly _grid As New ThemedGrid()
        Private ReadOnly _empty As New EmptyState()
        Private ReadOnly _debounce As New Timer() With {.Interval = 180}
        Private ReadOnly _tip As New ToolTip()

        Private _products As New List(Of Product)
        Private _categories As New List(Of Category)
        Private ReadOnly _thumbs As New Dictionary(Of String, Image)(StringComparer.OrdinalIgnoreCase)
        Private _hoverAction As Integer = -1          ' 0 = edit, 1 = remove
        Private _hoverActionRow As Integer = -1
        Private _loading As Boolean
        Private _loadError As String = ""
        Private _emptyAction As String = ""

        Public Sub New()
            AutoScaleMode = AutoScaleMode.None
            BackColor = Theme.Canvas
            DoubleBuffered = True

            _status.SetChips({
                New ChipBar.Chip With {.Key = "active", .Text = "Active"},
                New ChipBar.Chip With {.Key = "inactive", .Text = "Inactive"},
                New ChipBar.Chip With {.Key = "all", .Text = "All"}}, "active")
            _status.Height = Theme.Dpi(40)
            _categoryChips.Height = Theme.Dpi(40)

            _categoriesButton.Width = _categoriesButton.PreferredWidth()
            _addButton.Width = _addButton.PreferredWidth()
            _search.Height = Theme.Dpi(44)
            _categoriesButton.Height = Theme.Dpi(44)
            _addButton.Height = Theme.Dpi(44)

            BuildGrid()
            _empty.Visible = False

            _card.Controls.Add(_empty)
            _card.Controls.Add(_grid)
            _card.Controls.Add(_summary)
            Controls.AddRange(New Control() {_search, _status, _categoriesButton, _addButton, _categoryChips, _card})

            AddHandler _search.TextChanged, Sub()
                                                 _debounce.Stop()
                                                 _debounce.Start()
                                             End Sub
            AddHandler _debounce.Tick, Sub()
                                           _debounce.Stop()
                                           ApplyFilter()
                                       End Sub
            AddHandler _status.SelectionChanged, Sub() ApplyFilter()
            AddHandler _categoryChips.SelectionChanged, Sub() ApplyFilter()
            AddHandler _addButton.Click, Sub() AddProduct()
            AddHandler _categoriesButton.Click, Sub() ManageCategories()
            AddHandler _empty.ActionClick, AddressOf OnEmptyAction
        End Sub

        ' ---- Layout ------------------------------------------------------------
        Protected Overrides Sub OnLayout(e As LayoutEventArgs)
            MyBase.OnLayout(e)
            If _card Is Nothing Then Return
            Dim w = ClientSize.Width, h = ClientSize.Height
            Dim gap = Theme.Dpi(12)

            _addButton.Location = New Point(w - _addButton.Width, 0)
            _categoriesButton.Location = New Point(_addButton.Left - gap - _categoriesButton.Width, 0)
            Dim statusW = _status.PreferredWidth()
            Dim searchW = Math.Max(Theme.Dpi(220), Math.Min(Theme.Dpi(380), _categoriesButton.Left - gap * 2 - statusW - Theme.Dpi(16)))
            _search.SetBounds(0, 0, searchW, Theme.Dpi(44))
            _status.SetBounds(_search.Right + Theme.Dpi(16), (Theme.Dpi(44) - _status.Height) \ 2, statusW, _status.Height)

            _categoryChips.SetBounds(0, Theme.Dpi(60), w, _categoryChips.Height)
            Dim cardTop = _categoryChips.Bottom + Theme.Dpi(16)
            _card.SetBounds(0, cardTop, w, Math.Max(Theme.Dpi(200), h - cardTop))

            Dim inner = _card.ClientRectangle
            Dim pad = Theme.Dpi(6)
            _summary.SetBounds(Theme.Dpi(18), Theme.Dpi(4), inner.Width - Theme.Dpi(36), Theme.Dpi(52))
            Dim gridTop = _summary.Bottom
            _grid.SetBounds(pad, gridTop, inner.Width - pad * 2, inner.Height - gridTop - Theme.Dpi(10))
            _empty.Bounds = _grid.Bounds
        End Sub

        ' ---- Grid --------------------------------------------------------------
        Private Sub BuildGrid()
            AddColumn(ColProduct, "PRODUCT", 40)
            AddColumn(ColCategory, "CATEGORY", 13)
            AddColumn(ColPrice, "PRICE", 11, DataGridViewContentAlignment.MiddleRight)
            AddColumn(ColStock, "STOCK", 15)
            AddColumn(ColVat, "VAT", 12)
            AddColumn(ColStatus, "STATUS", 10)
            Dim actions = AddColumn(ColActions, "", 10)
            actions.AutoSizeMode = DataGridViewAutoSizeColumnMode.None
            actions.Width = Theme.Dpi(112)
            _grid.FitColumns()

            AddHandler _grid.CellPainting, AddressOf OnCellPainting
            AddHandler _grid.CellMouseMove, AddressOf OnCellMouseMove
            AddHandler _grid.CellMouseLeave, Sub(s, e) SetHoverAction(-1, -1)
            AddHandler _grid.CellMouseClick, AddressOf OnCellMouseClick
            AddHandler _grid.CellDoubleClick, Sub(s, e)
                                                  If e.RowIndex >= 0 AndAlso e.ColumnIndex <> _grid.Columns(ColActions).Index Then EditProduct(RowProduct(e.RowIndex))
                                              End Sub
            AddHandler _grid.KeyDown, AddressOf OnGridKeyDown
        End Sub

        Private Function AddColumn(name As String, header As String, weight As Single,
                                   Optional align As DataGridViewContentAlignment = DataGridViewContentAlignment.MiddleLeft) As DataGridViewColumn
            Dim c As New DataGridViewTextBoxColumn() With {
                .Name = name, .HeaderText = header, .FillWeight = weight,
                .SortMode = DataGridViewColumnSortMode.NotSortable,
                .AutoSizeMode = DataGridViewAutoSizeColumnMode.NotSet}
            c.HeaderCell.Style.Alignment = align
            _grid.Columns.Add(c)
            Return c
        End Function

        Private Function RowProduct(rowIndex As Integer) As Product
            If rowIndex < 0 OrElse rowIndex >= _grid.Rows.Count Then Return Nothing
            Return TryCast(_grid.Rows(rowIndex).Tag, Product)
        End Function

        Private Function SelectedProduct() As Product
            If _grid.CurrentRow Is Nothing Then Return Nothing
            Return RowProduct(_grid.CurrentRow.Index)
        End Function

        ' ---- Data --------------------------------------------------------------
        Public Sub OnNavigatedTo() Implements IPageView.OnNavigatedTo
            Dim ignored = ReloadAsync()
        End Sub

        Private Async Function ReloadAsync(Optional selectId As Integer = 0) As Task
            If _loading Then Return
            _loading = True
            _loadError = ""
            If _products.Count = 0 Then ShowEmpty(ChrW(&HE895), "Loading products...", "One moment.")
            Try
                Dim data = Await Task.Run(Function() Tuple.Create(ProductRepo.GetAll(), CategoryRepo.GetAll()))
                If IsDisposed Then Return
                _products = data.Item1
                _categories = data.Item2
                RefreshThumbs()
            Catch ex As Exception
                If IsDisposed Then Return
                _loadError = Db.FriendlyMessage(ex)
            Finally
                _loading = False
            End Try
            ApplyFilter(selectId)
        End Function

        Private Sub RefreshThumbs()
            For Each img In _thumbs.Values
                If img IsNot Nothing Then img.Dispose()
            Next
            _thumbs.Clear()
            For Each p In _products
                If p.ImagePath.Length > 0 AndAlso Not _thumbs.ContainsKey(p.ImagePath) Then
                    _thumbs(p.ImagePath) = ProductService.LoadImage(p.ImagePath)
                End If
            Next
        End Sub

        Private Function StatusMatches(p As Product) As Boolean
            Select Case _status.SelectedKey
                Case "inactive" : Return Not p.IsActive
                Case "all" : Return True
                Case Else : Return p.IsActive
            End Select
        End Function

        Private Sub ApplyFilter(Optional selectId As Integer = 0)
            If selectId = 0 Then
                Dim cur = SelectedProduct()
                If cur IsNot Nothing Then selectId = cur.ProductId
            End If

            ' Category chips (counts follow the status filter).
            Dim inStatus = _products.Where(AddressOf StatusMatches).ToList()
            Dim chips As New List(Of ChipBar.Chip) From {New ChipBar.Chip With {.Key = "all", .Text = "All", .Count = inStatus.Count}}
            For Each c In _categories.Where(Function(x) x.IsActive OrElse inStatus.Any(Function(p) p.CategoryId = x.CategoryId))
                chips.Add(New ChipBar.Chip With {
                    .Key = "c" & c.CategoryId, .Text = c.Name,
                    .Count = inStatus.Where(Function(p) p.CategoryId = c.CategoryId).Count()})
            Next
            _categoryChips.SetChips(chips)

            Dim catKey = _categoryChips.SelectedKey
            Dim term = _search.Text.Trim()
            Dim shown = inStatus.Where(
                Function(p)
                    If catKey IsNot Nothing AndAlso catKey <> "all" AndAlso "c" & p.CategoryId <> catKey Then Return False
                    If term.Length = 0 Then Return True
                    Return p.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                           p.Unit.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                           p.CategoryName.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0
                End Function).ToList()

            _grid.SuspendLayout()
            _grid.Rows.Clear()
            For Each p In shown
                Dim i = _grid.Rows.Add()
                _grid.Rows(i).Tag = p
            Next
            _grid.ResumeLayout()
            _grid.ClearSelection()
            If shown.Count > 0 Then
                Dim idx = shown.FindIndex(Function(p) p.ProductId = selectId)
                If idx >= 0 Then
                    _grid.CurrentCell = _grid.Rows(idx).Cells(0)
                    _grid.Rows(idx).Selected = True
                    If idx >= _grid.DisplayedRowCount(False) Then _grid.FirstDisplayedScrollingRowIndex = idx
                Else
                    _grid.CurrentCell = Nothing
                End If
            End If

            Dim active = _products.Where(Function(p) p.IsActive).ToList()
            _summary.SetData(shown.Count, inStatus.Count,
                             active.Where(Function(p) p.Stock = StockState.Low).Count(),
                             active.Where(Function(p) p.Stock = StockState.Out).Count())
            UpdateEmptyState(shown.Count, term)
        End Sub

        Private Sub UpdateEmptyState(shownCount As Integer, term As String)
            If _loadError.Length > 0 Then
                ShowEmpty(ChrW(&HE783), "Can't load products", _loadError, "Try again", "retry", ChrW(&HE72C))
            ElseIf _products.Count = 0 Then
                ShowEmpty(ChrW(&HE719), "No products yet", "Add your first product to start selling.",
                          "Add product", "add", ChrW(&HE710), ButtonKind.Primary)
            ElseIf shownCount = 0 AndAlso (term.Length > 0 OrElse _categoryChips.SelectedKey <> "all") Then
                Dim line = If(term.Length > 0, $"Nothing matches ""{term}"". Try another name or clear the filters.",
                                               "No products in this category yet.")
                ShowEmpty(ChrW(&HE721), "No products found", line, "Clear filters", "clear", ChrW(&HE894))
            ElseIf shownCount = 0 AndAlso _status.SelectedKey = "inactive" Then
                ShowEmpty(ChrW(&HE73E), "No inactive products", "Products you deactivate will show up here.")
            ElseIf shownCount = 0 Then
                ShowEmpty(ChrW(&HE719), "No active products", "Turn a product back on from the Inactive list, or add a new one.",
                          "Add product", "add", ChrW(&HE710), ButtonKind.Primary)
            Else
                _empty.Visible = False
                _grid.Visible = True
                Return
            End If
        End Sub

        Private Sub ShowEmpty(glyph As String, title As String, line As String, Optional actionText As String = "",
                              Optional actionKey As String = "", Optional actionGlyph As String = "",
                              Optional kind As ButtonKind = ButtonKind.Secondary)
            _emptyAction = actionKey
            _empty.SetContent(glyph, title, line, actionText, kind, actionGlyph)
            _grid.Visible = False
            If Not _empty.Visible Then _empty.Visible = True
            _empty.BringToFront()
        End Sub

        Private Sub OnEmptyAction(sender As Object, e As EventArgs)
            Select Case _emptyAction
                Case "retry" : Dim t = ReloadAsync()
                Case "add" : AddProduct()
                Case "clear"
                    _search.Text = ""
                    _categoryChips.SelectKey("all")
                    _debounce.Stop()
                    ApplyFilter()
            End Select
        End Sub

        ' ---- Actions -----------------------------------------------------------
        Private Function MainWindow() As MainForm
            Return TryCast(FindForm(), MainForm)
        End Function

        Private Sub Toast(message As String, Optional kind As ToastKind = ToastKind.Success)
            MainWindow()?.ShowToast(message, kind)
        End Sub

        Private Sub AddProduct()
            If Not _categories.Any(Function(c) c.IsActive) Then
                Toast("Add a category first, then your products.", ToastKind.Info)
                ManageCategories()
                If Not _categories.Any(Function(c) c.IsActive) Then Return
            End If
            Dim catKey = _categoryChips.SelectedKey
            Dim defaultCat = 0
            If catKey IsNot Nothing AndAlso catKey.StartsWith("c") Then Integer.TryParse(catKey.Substring(1), defaultCat)
            Using d As New ProductDialog(Nothing, _categories, defaultCat)
                If d.ShowModal(FindForm()) <> DialogResult.OK Then Return
                Toast($"""{d.SavedProduct.Name}"" added")
                If _status.SelectedKey = "inactive" Then _status.SelectKey("active")
                Dim t = ReloadAsync(d.SavedProduct.ProductId)
            End Using
        End Sub

        Private Sub EditProduct(p As Product)
            If p Is Nothing Then Return
            Using d As New ProductDialog(p, _categories)
                If d.ShowModal(FindForm()) <> DialogResult.OK Then Return
                Toast($"""{d.SavedProduct.Name}"" saved")
                Dim t = ReloadAsync(d.SavedProduct.ProductId)
            End Using
        End Sub

        Private Async Sub RemoveProduct(p As Product)
            If p Is Nothing Then Return
            Dim action = ProductService.RemoveActionFor(p)
            Try
                Select Case action
                    Case ProductService.RemoveAction.Activate
                        Await Task.Run(Sub() ProductRepo.SetActive(p.ProductId, True))
                        Toast($"""{p.Name}"" is active again")

                    Case ProductService.RemoveAction.Deactivate
                        If Not ConfirmDialog.Ask(FindForm(), "Deactivate product?",
                            $"""{p.Name}"" is part of past sales, so it can't be deleted. Deactivating hides it from the selling screen and keeps old receipts correct.",
                            "Deactivate") Then Return
                        Await Task.Run(Sub() ProductRepo.SetActive(p.ProductId, False))
                        Toast($"""{p.Name}"" deactivated", ToastKind.Info)

                    Case ProductService.RemoveAction.Delete
                        Dim user = Session.CurrentUser
                        If Not ConfirmDialog.Ask(FindForm(), "Delete product?",
                            $"""{p.Name}"" has never been sold, so it can be removed for good. This can't be undone.",
                            "Delete", danger:=True,
                            checkPassword:=Function(pwd) AuthService.CheckPassword(user.Username, pwd)) Then Return
                        Dim deleted = Await Task.Run(Function() ProductService.DeleteOrDeactivate(p.ProductId))
                        If deleted Then
                            Toast($"""{p.Name}"" deleted")
                        Else
                            Toast($"""{p.Name}"" was just sold, so it was deactivated instead", ToastKind.Info)
                        End If
                End Select
            Catch ex As Exception
                Toast(Db.FriendlyMessage(ex), ToastKind.Error)
            End Try
            Await ReloadAsync()
        End Sub

        Private Sub ManageCategories()
            Using d As New CategoriesDialog()
                d.ShowModal(FindForm())
                If d.Changed Then
                    Dim t = ReloadAsync()
                End If
            End Using
        End Sub

        Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
            Select Case keyData
                Case Keys.Escape
                    If _search.Text.Length > 0 Then
                        _search.Text = ""
                        Return True
                    End If
                Case Keys.Control Or Keys.F, Keys.F2
                    _search.FocusInput()
                    _search.SelectAllText()
                    Return True
                Case Keys.Control Or Keys.N
                    AddProduct()
                    Return True
            End Select
            Return MyBase.ProcessCmdKey(msg, keyData)
        End Function

        Private Sub OnGridKeyDown(sender As Object, e As KeyEventArgs)
            Select Case e.KeyCode
                Case Keys.Enter
                    EditProduct(SelectedProduct())
                    e.Handled = True
                Case Keys.Delete
                    RemoveProduct(SelectedProduct())
                    e.Handled = True
            End Select
        End Sub

        ' ---- Row actions (painted icons in the last column) --------------------
        Private Function ActionRects(cell As Rectangle) As Rectangle()
            Dim size = Theme.Dpi(40)   ' plan.md rule 3: targets >= 40px
            Dim y = cell.Y + (cell.Height - size) \ 2
            Dim right = cell.Right - Theme.Dpi(14)
            Return {New Rectangle(right - size * 2 - Theme.Dpi(6), y, size, size), New Rectangle(right - size, y, size, size)}
        End Function

        Private Sub SetHoverAction(row As Integer, index As Integer)
            If row = _hoverActionRow AndAlso index = _hoverAction Then Return
            Dim oldRow = _hoverActionRow
            _hoverActionRow = row
            _hoverAction = index
            Dim col = _grid.Columns(ColActions).Index
            If oldRow >= 0 AndAlso oldRow < _grid.Rows.Count Then _grid.InvalidateCell(col, oldRow)
            If row >= 0 Then _grid.InvalidateCell(col, row)
            _grid.Cursor = If(index >= 0, Cursors.Hand, Cursors.Default)
            If index < 0 Then
                _tip.Hide(_grid)
            Else
                Dim p = RowProduct(row)
                Dim text = If(index = 0, "Edit", RemoveTooltip(p))
                Dim cell = _grid.GetCellDisplayRectangle(col, row, False)
                Dim r = ActionRects(cell)(index)
                _tip.Show(text, _grid, r.X, r.Bottom + Theme.Dpi(4), 1500)
            End If
        End Sub

        Private Shared Function RemoveTooltip(p As Product) As String
            Select Case ProductService.RemoveActionFor(p)
                Case ProductService.RemoveAction.Activate : Return "Activate"
                Case ProductService.RemoveAction.Deactivate : Return "Deactivate (used in sales)"
                Case Else : Return "Delete"
            End Select
        End Function

        Private Sub OnCellMouseMove(sender As Object, e As DataGridViewCellMouseEventArgs)
            If e.RowIndex < 0 OrElse e.ColumnIndex <> _grid.Columns(ColActions).Index Then
                SetHoverAction(-1, -1)
                Return
            End If
            Dim cell = _grid.GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, False)
            Dim pt As New Point(cell.X + e.X, cell.Y + e.Y)
            Dim rects = ActionRects(cell)
            Dim idx = If(rects(0).Contains(pt), 0, If(rects(1).Contains(pt), 1, -1))
            SetHoverAction(If(idx >= 0, e.RowIndex, -1), idx)
        End Sub

        Private Sub OnCellMouseClick(sender As Object, e As DataGridViewCellMouseEventArgs)
            If e.Button <> MouseButtons.Left OrElse e.RowIndex < 0 OrElse e.ColumnIndex <> _grid.Columns(ColActions).Index Then Return
            Dim cell = _grid.GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, False)
            Dim pt As New Point(cell.X + e.X, cell.Y + e.Y)
            Dim rects = ActionRects(cell)
            Dim p = RowProduct(e.RowIndex)
            SetHoverAction(-1, -1)
            If rects(0).Contains(pt) Then
                EditProduct(p)
            ElseIf rects(1).Contains(pt) Then
                RemoveProduct(p)
            End If
        End Sub

        ' ---- Cell painting -----------------------------------------------------
        Private Shared ReadOnly TilePalette As (Back As Color, Fore As Color)() = {
            (Theme.Tint, Theme.Primary), (Theme.JadeSoft, Theme.Jade),
            (Theme.WarningBg, Theme.WarningFg), (Theme.SuccessBg, Theme.SuccessFg)}

        Private Sub OnCellPainting(sender As Object, e As DataGridViewCellPaintingEventArgs)
            If e.RowIndex < 0 Then Return
            Dim p = RowProduct(e.RowIndex)
            If p Is Nothing Then Return
            Dim g = e.Graphics
            _grid.PaintRowBackground(e)
            Theme.HighQuality(g)
            Dim r = e.CellBounds
            Dim padX = Theme.Dpi(12)
            Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix
            Dim muted = Not p.IsActive
            Dim textColor = If(muted, Theme.TextMuted, Theme.TextPrimary)

            Select Case _grid.Columns(e.ColumnIndex).Name
                Case ColProduct
                    Dim tile As New RectangleF(r.X + padX, r.Y + (r.Height - Theme.Dpi(38)) / 2.0F, Theme.Dpi(38), Theme.Dpi(38))
                    Dim img As Image = Nothing
                    If p.ImagePath.Length > 0 Then _thumbs.TryGetValue(p.ImagePath, img)
                    Using path = Theme.RoundedRect(tile, Theme.Dpi(10))
                        If img IsNot Nothing Then
                            Dim state = g.Save()
                            g.SetClip(path, Drawing2D.CombineMode.Intersect)
                            g.InterpolationMode = Drawing2D.InterpolationMode.HighQualityBicubic
                            Dim s = Math.Max(tile.Width / img.Width, tile.Height / img.Height)
                            g.DrawImage(img, tile.X + (tile.Width - img.Width * s) / 2, tile.Y + (tile.Height - img.Height * s) / 2, img.Width * s, img.Height * s)
                            g.Restore(state)
                        Else
                            Dim pal = TilePalette(Math.Abs(p.CategoryId) Mod TilePalette.Length)
                            Using b As New SolidBrush(If(muted, Theme.Tint, pal.Back))
                                g.FillPath(b, path)
                            End Using
                            Dim initial = If(p.Name.Length > 0, p.Name.Substring(0, 1).ToUpperInvariant(), "?")
                            TextRenderer.DrawText(g, initial, Theme.BodySemibold, Rectangle.Round(tile), If(muted, Theme.TextMuted, pal.Fore),
                                TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                        End If
                    End Using
                    Dim tx = CInt(tile.Right) + Theme.Dpi(12)
                    Dim tw = r.Right - tx - padX
                    TextRenderer.DrawText(g, p.Name, Theme.BodySemibold, New Rectangle(tx, r.Y + Theme.Dpi(10), tw, Theme.Dpi(20)), textColor, flags)
                    TextRenderer.DrawText(g, "per " & p.Unit, Theme.Caption, New Rectangle(tx, r.Y + Theme.Dpi(31), tw, Theme.Dpi(18)), Theme.TextMuted, flags)

                Case ColCategory
                    TextRenderer.DrawText(g, p.CategoryName, Theme.Body, New Rectangle(r.X + padX, r.Y, r.Width - padX * 2, r.Height),
                        textColor, flags Or TextFormatFlags.VerticalCenter)

                Case ColPrice
                    TextRenderer.DrawText(g, "₱" & p.Price.ToString("#,##0.00", CultureInfo.InvariantCulture), Theme.BodySemibold,
                        New Rectangle(r.X + padX, r.Y, r.Width - padX * 2, r.Height), textColor,
                        flags Or TextFormatFlags.VerticalCenter Or TextFormatFlags.Right)

                Case ColStock
                    Dim text As String, fg As Color, bg As Color
                    Select Case p.Stock
                        Case StockState.Out
                            text = "Out of stock" : fg = Theme.DangerFg : bg = Theme.DangerBg
                        Case StockState.Low
                            text = $"{p.StockQty} left · Low" : fg = Theme.WarningFg : bg = Theme.WarningBg
                        Case Else
                            text = $"{p.StockQty:N0} in stock" : fg = Theme.SuccessFg : bg = Theme.SuccessBg
                    End Select
                    If muted Then fg = Theme.TextMuted : bg = Theme.Tint
                    DrawPill(g, text, r.X + padX, r, fg, bg)

                Case ColVat
                    TextRenderer.DrawText(g, If(p.IsVatable, "VATable", "VAT-exempt"), Theme.Body,
                        New Rectangle(r.X + padX, r.Y, r.Width - padX * 2, r.Height),
                        If(p.IsVatable, textColor, Theme.Jade), flags Or TextFormatFlags.VerticalCenter)

                Case ColStatus
                    If p.IsActive Then
                        DrawPill(g, "Active", r.X + padX, r, Theme.Jade, Theme.JadeSoft)
                    Else
                        DrawPill(g, "Inactive", r.X + padX, r, Theme.TextMuted, Theme.Tint)
                    End If

                Case ColActions
                    Dim rects = ActionRects(r)
                    Dim removeAction = ProductService.RemoveActionFor(p)
                    Dim removeGlyph As String
                    Dim danger = False
                    Select Case removeAction
                        Case ProductService.RemoveAction.Activate : removeGlyph = ChrW(&HE7B3)
                        Case ProductService.RemoveAction.Deactivate : removeGlyph = ChrW(&HED1A)
                        Case Else : removeGlyph = ChrW(&HE74D) : danger = True
                    End Select
                    DrawAction(g, rects(0), ChrW(&HE70F), e.RowIndex = _hoverActionRow AndAlso _hoverAction = 0, False)
                    DrawAction(g, rects(1), removeGlyph, e.RowIndex = _hoverActionRow AndAlso _hoverAction = 1, danger)
            End Select
            e.Handled = True
        End Sub

        Private Shared Sub DrawPill(g As Graphics, text As String, x As Integer, cell As Rectangle, fg As Color, bg As Color)
            Dim w = Math.Min(TextRenderer.MeasureText(text, Theme.CaptionSemibold).Width + Theme.Dpi(20), cell.Right - x - Theme.Dpi(8))
            If w <= Theme.Dpi(20) Then Return
            Dim pill As New RectangleF(x, cell.Y + (cell.Height - Theme.Dpi(26)) / 2.0F, w, Theme.Dpi(26))
            Using path = Theme.RoundedRect(pill, pill.Height / 2.0F), b As New SolidBrush(bg)
                g.FillPath(b, path)
            End Using
            TextRenderer.DrawText(g, text, Theme.CaptionSemibold, Rectangle.Round(pill), fg,
                TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis)
        End Sub

        Private Shared Sub DrawAction(g As Graphics, r As Rectangle, glyph As String, hover As Boolean, danger As Boolean)
            If hover Then
                Using path = Theme.RoundedRect(New RectangleF(r.X, r.Y, r.Width, r.Height), Theme.Dpi(9)),
                      b As New SolidBrush(If(danger, Theme.DangerBg, Theme.JadeSoft))
                    g.FillPath(b, path)
                End Using
            End If
            Dim fg = If(hover, If(danger, Theme.DangerFg, Theme.Jade), Theme.TextMuted)
            TextRenderer.DrawText(g, glyph, Theme.IconFont(10.5F), r, fg,
                TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                _debounce.Dispose()
                _tip.Dispose()
                For Each img In _thumbs.Values
                    If img IsNot Nothing Then img.Dispose()
                Next
            End If
            MyBase.Dispose(disposing)
        End Sub

        ' =======================================================================
        ''' <summary>Card header: "Showing X of Y products" and stock alert pills.</summary>
        Private NotInheritable Class SummaryStrip
            Inherits Control

            Private _shown, _total, _low, _out As Integer

            Public Sub New()
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                SetStyle(ControlStyles.Selectable, False)
                BackColor = Theme.Surface
            End Sub

            Public Sub SetData(shown As Integer, total As Integer, low As Integer, out As Integer)
                _shown = shown : _total = total : _low = low : _out = out
                Invalidate()
            End Sub

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g = e.Graphics
                g.Clear(BackColor)
                Theme.HighQuality(g)
                Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.VerticalCenter
                Dim title = "Product list"
                Dim tw = TextRenderer.MeasureText(title, Theme.SectionTitle).Width
                TextRenderer.DrawText(g, title, Theme.SectionTitle, New Rectangle(0, 0, tw + 2, Height), Theme.TextPrimary, flags)
                Dim sub1 = If(_shown = _total, $"{_total} item{If(_total = 1, "", "s")}", $"Showing {_shown} of {_total}")
                TextRenderer.DrawText(g, sub1, Theme.Caption, New Rectangle(tw + Theme.Dpi(12), 0, Theme.Dpi(220), Height), Theme.TextMuted, flags)

                ' Alert pills on the right.
                Dim x = Width
                For Each item In {(_out, "out of stock", Theme.DangerFg, Theme.DangerBg), (_low, "low stock", Theme.WarningFg, Theme.WarningBg)}
                    If item.Item1 <= 0 Then Continue For
                    Dim text = $"{item.Item1} {item.Item2}"
                    Dim w = TextRenderer.MeasureText(text, Theme.CaptionSemibold).Width + Theme.Dpi(34)
                    x -= w
                    Dim pill As New RectangleF(x, (Height - Theme.Dpi(28)) / 2.0F, w, Theme.Dpi(28))
                    Using path = Theme.RoundedRect(pill, pill.Height / 2.0F), b As New SolidBrush(item.Item4)
                        g.FillPath(b, path)
                    End Using
                    Using b As New SolidBrush(item.Item3)
                        g.FillEllipse(b, pill.X + Theme.Dpi(12), pill.Y + pill.Height / 2.0F - Theme.Dpi(3), Theme.Dpi(6), Theme.Dpi(6))
                    End Using
                    TextRenderer.DrawText(g, text, Theme.CaptionSemibold,
                        New Rectangle(CInt(pill.X) + Theme.Dpi(24), CInt(pill.Y), w - Theme.Dpi(24), CInt(pill.Height)), item.Item3, flags)
                    x -= Theme.Dpi(8)
                Next
            End Sub
        End Class

    End Class

End Namespace
