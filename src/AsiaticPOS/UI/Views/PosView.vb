Imports System.Threading.Tasks
Imports AsiaticPOS.Data
Imports AsiaticPOS.Models
Imports AsiaticPOS.Services
Imports AsiaticPOS.UI.Forms
Imports AsiaticPOS.UI.Theming

Namespace UI.Views

    ''' <summary>
    ''' Point of sale (plan.md screen 4 / Phase 5).
    '''   left : search + category chips + large product tiles
    '''   right: the current order (cart lines with − qty + and remove),
    '''          live totals from PricingService (VAT-inclusive, rate from
    '''          settings) and one big Pay button (the only primary action).
    ''' Stock can never be oversold. Shortcuts: F2 search, Enter adds the only
    ''' match, F12 pay, Esc clears the search.
    ''' Phase 6: Discount (senior / PWD / manual with admin approval), Hold and
    ''' Recall sit above Pay; Pay opens PaymentDialog, which runs the checkout
    ''' transaction (CheckoutService), then the receipt preview opens.
    ''' </summary>
    Public Class PosView
        Inherits UserControl
        Implements IPageView

        Private Const CartWidth As Integer = 390

        Private ReadOnly _cart As New Cart()
        Private ReadOnly _search As New InputBox() With {.Glyph = ChrW(&HE721), .Placeholder = "Search products  (F2)", .MaxLength = 60}
        Private ReadOnly _chips As New ChipBar()
        Private ReadOnly _tiles As ProductTileGrid
        Private ReadOnly _tilesEmpty As New EmptyState() With {.BackColor = Theme.Canvas}
        Private ReadOnly _cartCard As New Card() With {.Padding = New Padding(0)}
        Private ReadOnly _cartHeader As New CartHeader()
        Private ReadOnly _clear As New IconButton(ChrW(&HE74D), "Clear order", danger:=True)
        Private ReadOnly _lines As CartList
        Private ReadOnly _cartEmpty As New EmptyState()
        Private ReadOnly _totalsPanel As New TotalsPanel()
        Private ReadOnly _pay As New RoundedButton("Pay", ButtonKind.Primary) With {.Glyph = ChrW(&HE72A)}
        Private ReadOnly _discountButton As New RoundedButton("Discount", ButtonKind.Secondary) With {.Glyph = ChrW(&HE8EF), .TabStop = False}
        Private ReadOnly _holdButton As New RoundedButton("Hold", ButtonKind.Secondary) With {.Glyph = ChrW(&HE769), .TabStop = False}
        Private ReadOnly _recallButton As New RoundedButton("Recall", ButtonKind.Secondary) With {.Glyph = ChrW(&HE7A7), .TabStop = False}
        Private ReadOnly _debounce As New Timer() With {.Interval = 150}
        Private ReadOnly _keyTips As New ToolTip()

        Private _products As New List(Of Product)
        Private _categories As New List(Of Category)
        Private _vatRate As Decimal = PricingService.DefaultVatRate
        Private _totals As New SaleTotals()
        Private _discount As DiscountInput = DiscountInput.NoDiscount
        ''' <summary>Id of the held order now in the cart (after Recall), 0 when none.</summary>
        Private _heldSaleId As Integer
        Private _settings As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Private ReadOnly _thumbs As New Dictionary(Of String, Image)(StringComparer.OrdinalIgnoreCase)
        Private _loading As Boolean
        Private _loadError As String = ""

        Public Sub New()
            AutoScaleMode = AutoScaleMode.None
            BackColor = Theme.Canvas
            DoubleBuffered = True

            _tiles = New ProductTileGrid(AddressOf Thumb, Function(id) If(_cart.Find(id)?.Qty, 0))
            _lines = New CartList(AddressOf Thumb)
            _search.Height = Theme.Dpi(44)
            _chips.Height = Theme.Dpi(40)
            _tilesEmpty.Visible = False

            _pay.Font = New Font(Theme.FontNameSemibold, 12.5F)
            _pay.MinimumSize = New Size(0, Theme.Dpi(58))
            _pay.Height = Theme.Dpi(58)
            _pay.Enabled = False
            _cartEmpty.SetContent(ChrW(&HE7BF), "No items yet", "Tap a product to add it to the order.")

            _cartCard.Controls.AddRange(New Control() {_cartHeader, _clear, _cartEmpty, _lines, _totalsPanel,
                                                       _discountButton, _holdButton, _recallButton, _pay})
            Controls.AddRange(New Control() {_search, _chips, _tilesEmpty, _tiles, _cartCard})

            AddHandler _search.TextChanged, Sub()
                                                 _debounce.Stop()
                                                 _debounce.Start()
                                             End Sub
            AddHandler _debounce.Tick, Sub()
                                           _debounce.Stop()
                                           ApplyFilter()
                                       End Sub
            AddHandler _search.KeyDown, AddressOf OnSearchKeyDown
            AddHandler _chips.SelectionChanged, Sub() ApplyFilter()
            AddHandler _tiles.TileClicked, AddressOf AddToCart
            AddHandler _lines.IncreaseClicked, AddressOf IncreaseLine
            AddHandler _lines.DecreaseClicked, Sub(id)
                                                   _cart.Decrease(id)
                                                   If _cart.Find(id) IsNot Nothing Then _lines.Highlight(id)
                                               End Sub
            AddHandler _lines.RemoveClicked, Sub(id) _cart.Remove(id)
            AddHandler _clear.Click, AddressOf ClearOrder
            AddHandler _pay.Click, AddressOf Pay
            _keyTips.SetToolTip(_pay, "Pay  (F12)")
            _keyTips.SetToolTip(_clear, "Clear order  (Esc)")
            _keyTips.SetToolTip(_discountButton, "Senior / PWD or manual discount")
            _keyTips.SetToolTip(_holdButton, "Park this order for later")
            _keyTips.SetToolTip(_recallButton, "Bring back a held order")
            AddHandler _discountButton.Click, AddressOf ChooseDiscount
            AddHandler _holdButton.Click, AddressOf HoldOrder
            AddHandler _recallButton.Click, AddressOf RecallOrder
            AddHandler _cart.Changed, Sub() OnCartChanged()
            AddHandler _tilesEmpty.ActionClick, AddressOf OnTilesEmptyAction
            OnCartChanged()
        End Sub

        ' ---- Layout ------------------------------------------------------------
        Protected Overrides Sub OnLayout(e As LayoutEventArgs)
            MyBase.OnLayout(e)
            If _tiles Is Nothing OrElse _lines Is Nothing Then Return   ' layout can run before the constructor finishes
            Dim w = ClientSize.Width, h = ClientSize.Height
            Dim cartW = Math.Min(Theme.Dpi(CartWidth), Math.Max(Theme.Dpi(320), w \ 3))
            _cartCard.SetBounds(w - cartW, 0, cartW, h)
            Dim leftW = w - cartW - Theme.Dpi(20)

            _search.SetBounds(0, 0, Math.Min(leftW, Theme.Dpi(460)), Theme.Dpi(44))
            _chips.SetBounds(0, Theme.Dpi(58), leftW, _chips.Height)
            Dim tilesTop = _chips.Bottom + Theme.Dpi(8)
            ' Tiles reach a little past the edges so their hover shadow is not clipped.
            _tiles.SetBounds(-Theme.Dpi(6), tilesTop, leftW + Theme.Dpi(12), h - tilesTop)
            _tilesEmpty.Bounds = _tiles.Bounds

            ' Cart card inside.
            Dim pad = Theme.Dpi(18)
            Dim innerW = cartW - pad * 2
            _cartHeader.SetBounds(pad, Theme.Dpi(10), innerW - Theme.Dpi(40), Theme.Dpi(56))
            _clear.Location = New Point(cartW - pad - _clear.Width + Theme.Dpi(4), Theme.Dpi(21))
            _pay.SetBounds(pad, h - pad - _pay.Height, innerW, _pay.Height)
            ' Discount | Hold | Recall row above Pay.
            Dim gap = Theme.Dpi(8)
            Dim bw = (innerW - gap * 2) \ 3
            Dim by = _pay.Top - Theme.Dpi(10) - Theme.Dpi(40)
            _discountButton.SetBounds(pad, by, bw, Theme.Dpi(40))
            _holdButton.SetBounds(pad + bw + gap, by, bw, Theme.Dpi(40))
            _recallButton.SetBounds(pad + (bw + gap) * 2, by, innerW - (bw + gap) * 2, Theme.Dpi(40))
            Dim totalsH = _totalsPanel.PreferredHeightFor()
            _totalsPanel.SetBounds(pad, by - Theme.Dpi(14) - totalsH, innerW, totalsH)
            Dim linesTop = _cartHeader.Bottom + Theme.Dpi(4)
            _lines.SetBounds(pad - Theme.Dpi(4), linesTop, innerW + Theme.Dpi(8), _totalsPanel.Top - Theme.Dpi(12) - linesTop)
            _cartEmpty.Bounds = _lines.Bounds
        End Sub

        ' ---- Data --------------------------------------------------------------
        Private Function Thumb(path As String) As Image
            Dim img As Image = Nothing
            If Not _thumbs.TryGetValue(path, img) Then
                img = ScaledCopy(ProductService.LoadImage(path), Theme.Dpi(320))
                _thumbs(path) = img
            End If
            Return img
        End Function

        Private Shared Function ScaledCopy(src As Image, maxSide As Integer) As Image
            If src Is Nothing Then Return Nothing
            Using src
                Dim s = Math.Min(1.0, maxSide / CDbl(Math.Max(src.Width, src.Height)))
                Dim bmp As New Bitmap(Math.Max(1, CInt(src.Width * s)), Math.Max(1, CInt(src.Height * s)))
                Using g = Graphics.FromImage(bmp)
                    g.InterpolationMode = Drawing2D.InterpolationMode.HighQualityBicubic
                    g.DrawImage(src, 0, 0, bmp.Width, bmp.Height)
                End Using
                Return bmp
            End Using
        End Function

        ''' <summary>Pieces in the unpaid order (0 when the cart is empty).</summary>
        Public ReadOnly Property OpenOrderPieces As Integer
            Get
                Return _cart.PieceCount
            End Get
        End Property

        Public Sub OnNavigatedTo() Implements IPageView.OnNavigatedTo
            Dim t = ReloadAsync()
            _search.FocusInput()
        End Sub

        Private Async Function ReloadAsync() As Task
            If _loading Then Return
            _loading = True
            _loadError = ""
            Try
                Dim data = Await Task.Run(Function() Tuple.Create(ProductRepo.GetAll(), CategoryRepo.GetAll(), SettingsRepo.GetAll()))
                If IsDisposed Then Return
                _products = data.Item1.Where(Function(p) p.IsSellable).ToList()
                _categories = data.Item2.Where(Function(c) c.IsActive).ToList()
                _vatRate = PricingService.VatRateFrom(data.Item3)
                _settings = data.Item3
                For Each img In _thumbs.Values
                    If img IsNot Nothing Then img.Dispose()
                Next
                _thumbs.Clear()
                Dim changed = _cart.SyncWith(_products)
                If changed.Count > 0 Then
                    Toast($"Stock changed: {String.Join(", ", changed)} updated in the order.", ToastKind.Warning)
                End If
            Catch ex As Exception
                If IsDisposed Then Return
                _loadError = Db.FriendlyMessage(ex)
            Finally
                _loading = False
            End Try
            ApplyFilter()
            OnCartChanged()
        End Function

        Private Sub ApplyFilter()
            Dim chips As New List(Of ChipBar.Chip) From {New ChipBar.Chip With {.Key = "all", .Text = "All", .Count = _products.Count}}
            For Each c In _categories
                Dim n = _products.Where(Function(p) p.CategoryId = c.CategoryId).Count()
                If n > 0 Then chips.Add(New ChipBar.Chip With {.Key = "c" & c.CategoryId, .Text = c.Name, .Count = n})
            Next
            _chips.SetChips(chips)

            Dim key = _chips.SelectedKey
            Dim term = _search.Text.Trim()
            ' In stock first, then by name.
            Dim shown = _products.Where(
                Function(p)
                    If key IsNot Nothing AndAlso key <> "all" AndAlso "c" & p.CategoryId <> key Then Return False
                    If term.Length = 0 Then Return True
                    Return p.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                           p.CategoryName.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0
                End Function).OrderBy(Function(p) If(p.StockQty > 0, 0, 1)).ThenBy(Function(p) p.Name).ToList()
            _tiles.SetItems(shown)

            If _loadError.Length > 0 Then
                ShowTilesEmpty(ChrW(&HE783), "Can't load products", _loadError, "Try again", ChrW(&HE72C))
            ElseIf _products.Count = 0 Then
                ShowTilesEmpty(ChrW(&HE719), "Nothing to sell yet", "Add products in Products, then come back here.")
            ElseIf shown.Count = 0 Then
                ShowTilesEmpty(ChrW(&HE721), "No products found",
                               If(term.Length > 0, $"Nothing matches ""{term}"".", "No products in this category."), "Clear search", ChrW(&HE894))
            Else
                _tilesEmpty.Visible = False
                _tiles.Visible = True
            End If
        End Sub

        Private Sub ShowTilesEmpty(glyph As String, title As String, line As String, Optional action As String = "", Optional actionGlyph As String = "")
            _tilesEmpty.SetContent(glyph, title, line, action, ButtonKind.Secondary, actionGlyph)
            _tiles.Visible = False
            _tilesEmpty.Visible = True
            _tilesEmpty.BringToFront()
        End Sub

        Private Sub OnTilesEmptyAction(sender As Object, e As EventArgs)
            If _loadError.Length > 0 Then
                Dim t = ReloadAsync()
            Else
                _search.Text = ""
                _chips.SelectKey("all")
                _debounce.Stop()
                ApplyFilter()
                _search.FocusInput()
            End If
        End Sub

        ' ---- Cart --------------------------------------------------------------
        Private Sub AddToCart(p As Product)
            Select Case _cart.Add(p)
                Case CartAddResult.Added
                    _tiles.Flash(p.ProductId)
                    _lines.Highlight(p.ProductId)
                Case CartAddResult.OutOfStock
                    Toast($"""{p.Name}"" is out of stock.", ToastKind.Warning)
                Case CartAddResult.AtStockLimit
                    Toast($"Only {p.StockQty} of ""{p.Name}"" in stock.", ToastKind.Warning)
            End Select
        End Sub

        Private Sub IncreaseLine(productId As Integer)
            If _cart.Increase(productId) Then
                _lines.Highlight(productId)
            Else
                Dim line = _cart.Find(productId)
                If line IsNot Nothing Then Toast($"Only {line.StockAvailable} of ""{line.Name}"" in stock.", ToastKind.Warning)
            End If
        End Sub

        Private Sub OnCartChanged()
            If _cart.IsEmpty Then _discount = DiscountInput.NoDiscount
            _totals = PricingService.Compute(_cart.Items, _vatRate, _discount)
            _lines.SetItems(_cart.Items)
            _totalsPanel.SetTotals(_totals)
            _cartHeader.SetCounts(_totals.ItemCount, _totals.PieceCount, _heldSaleId > 0)
            Dim empty = _cart.IsEmpty
            _discountButton.Enabled = Not empty
            _holdButton.Enabled = Not empty
            _discountButton.Text = If(_discount.Type = DiscountType.None, "Discount", _discount.Label)
            _discountButton.Glyph = If(_discount.Type = DiscountType.None, ChrW(&HE8EF), ChrW(&HE73E))
            _cartEmpty.Visible = empty
            _lines.Visible = Not empty
            _clear.Visible = Not empty
            _pay.Enabled = Not empty
            _pay.Text = If(empty, "Pay", "Pay  " & PricingService.Peso(_totals.Total))
            _tiles.Invalidate()   ' in-cart counts on tiles
            PerformLayout()
        End Sub

        Private Sub ClearOrder(sender As Object, e As EventArgs)
            If _cart.IsEmpty Then Return
            Dim recalled = _heldSaleId > 0
            If Not ConfirmDialog.Ask(FindForm(), "Clear this order?",
                $"Remove all {_totals.PieceCount} item(s) from the order? Nothing has been charged yet." &
                If(recalled, " This recalled order will also be removed from the held orders.", ""), "Clear order", danger:=True) Then Return
            If recalled Then
                Try
                    SaleRepo.DeleteHeld(_heldSaleId)
                Catch ex As Exception
                    Toast(Db.FriendlyMessage(ex), ToastKind.Error)
                    Return
                End Try
            End If
            ResetOrder()
            Toast("Order cleared", ToastKind.Info)
            _search.FocusInput()
        End Sub

        ''' <summary>Empties the cart and forgets the discount and recalled order.</summary>
        Private Sub ResetOrder()
            _discount = DiscountInput.NoDiscount
            _heldSaleId = 0
            _cart.Clear()
            OnCartChanged()
        End Sub

        ' ---- Discount ----------------------------------------------------------
        Private Sub ChooseDiscount(sender As Object, e As EventArgs)
            If _cart.IsEmpty Then Return
            Dim lines = _cart.Items.ToList()
            Dim chosen = DiscountDialog.Ask(FindForm(), _discount, Function(d) PricingService.Compute(lines, _vatRate, d))
            If chosen Is Nothing Then Return
            Dim had = _discount.Type <> DiscountType.None
            _discount = chosen
            OnCartChanged()
            If chosen.Type = DiscountType.None Then
                If had Then Toast("Discount removed", ToastKind.Info)
            Else
                Toast($"{chosen.Label} discount applied: −{PricingService.Peso(_totals.DiscountAmount)}")
            End If
        End Sub

        ' ---- Pay ---------------------------------------------------------------
        Private Sub Pay(sender As Object, e As EventArgs)
            If _cart.IsEmpty Then Return
            Dim lines = _cart.Items.ToList()
            Dim discount = _discount
            Dim vat = _vatRate
            Dim heldId = _heldSaleId
            Dim cashier = Session.CurrentUser
            Dim outcome As CheckoutResult = Nothing
            Using dlg As New PaymentDialog(_totals, Function(p) CheckoutService.Checkout(lines, vat, discount, p, cashier, heldId))
                Dim answer = dlg.ShowModal(FindForm())
                outcome = dlg.Outcome
                If answer = DialogResult.Abort AndAlso outcome IsNot Nothing Then
                    Toast(outcome.ErrorMessage, ToastKind.Warning)
                    Dim t = ReloadAsync()
                    Return
                End If
                If answer <> DialogResult.OK OrElse outcome Is Nothing OrElse Not outcome.Success Then Return
            End Using

            ResetOrder()
            Dim reload = ReloadAsync()    ' fresh stock on the tiles
            Dim receipt = outcome.Receipt
            Dim settings As IDictionary(Of String, String) = _settings
            Try
                settings = SettingsRepo.GetAll()
            Catch
                ' Use the settings loaded with the products.
            End Try
            Using preview As New ReceiptPreviewDialog(receipt, settings)
                preview.ShowModal(FindForm())
                Toast(If(preview.Printed, $"Sale saved · {receipt.ReceiptNo} printed", $"Sale saved · {receipt.ReceiptNo}"))
            End Using
            _search.FocusInput()
        End Sub

        ' ---- Hold / recall -----------------------------------------------------
        Private Sub HoldOrder(sender As Object, e As EventArgs)
            If _cart.IsEmpty Then
                Toast("Add items first, then hold the order.", ToastKind.Info)
                Return
            End If
            Dim result = CheckoutService.Hold(_cart.Items.ToList(), _vatRate, _discount, Session.CurrentUser, _heldSaleId)
            If Not result.Success Then
                Toast(result.ErrorMessage, ToastKind.Error)
                Return
            End If
            Dim pieces = _totals.PieceCount
            ResetOrder()
            Toast($"Order held ({pieces} pcs). Use Recall to bring it back.", ToastKind.Info)
            _search.FocusInput()
        End Sub

        Private Async Sub RecallOrder(sender As Object, e As EventArgs)
            If Not _cart.IsEmpty Then
                Toast("Finish, hold or clear the current order first.", ToastKind.Warning)
                Return
            End If
            Dim held As List(Of HeldSaleSummary)
            Try
                held = SaleRepo.GetHeld()
            Catch ex As Exception
                Toast(Db.FriendlyMessage(ex), ToastKind.Error)
                Return
            End Try
            Dim saleId = 0
            Using dlg As New RecallDialog(held)
                If dlg.ShowModal(FindForm()) <> DialogResult.OK Then Return
                saleId = dlg.SelectedSaleId
            End Using

            Dim sale As HeldSale
            Try
                sale = SaleRepo.LoadHeld(saleId)
            Catch ex As Exception
                Toast(Db.FriendlyMessage(ex), ToastKind.Error)
                Return
            End Try
            If sale Is Nothing Then
                Toast("That order is no longer on hold.", ToastKind.Warning)
                Return
            End If

            Await ReloadAsync()            ' current stock and prices
            If IsDisposed Then Return
            Dim skipped As New List(Of String)
            For Each line In sale.Lines
                Dim p = _products.FirstOrDefault(Function(x) x.ProductId = line.ProductId)
                Dim added = If(p Is Nothing, 0, _cart.AddQuantity(p, line.Qty))
                If added < line.Qty Then skipped.Add(If(p Is Nothing, "a removed product", p.Name))
            Next
            _heldSaleId = saleId
            _discount = sale.Discount
            OnCartChanged()
            If skipped.Count > 0 Then
                Toast($"Order recalled. Not enough stock for: {String.Join(", ", skipped)}.", ToastKind.Warning)
            Else
                Toast("Order recalled", ToastKind.Info)
            End If
            _search.FocusInput()
        End Sub

        ' ---- Keys --------------------------------------------------------------
        Private Sub OnSearchKeyDown(sender As Object, e As KeyEventArgs)
            Select Case e.KeyCode
                Case Keys.Enter
                    _debounce.Stop()
                    ApplyFilter()
                    Dim inStock = _tiles.Items.Where(Function(p) p.StockQty > 0).ToList()
                    If inStock.Count = 1 Then
                        AddToCart(inStock(0))
                        _search.SelectAllText()
                    ElseIf _tiles.Items.Count > 0 Then
                        _tiles.Focus()
                    End If
                    e.SuppressKeyPress = True
                Case Keys.Down
                    If _tiles.Items.Count > 0 Then _tiles.Focus()
                    e.SuppressKeyPress = True
                Case Keys.Escape
                    If _search.Text.Length > 0 Then _search.Text = "" : e.SuppressKeyPress = True
            End Select
        End Sub

        Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
            Select Case keyData
                Case Keys.F2
                    _search.FocusInput()
                    _search.SelectAllText()
                    Return True
                Case Keys.F12
                    Pay(Nothing, EventArgs.Empty)
                    Return True
                Case Keys.Escape
                    ' Esc: clear the search first; with no search, cancel the order (asks first).
                    If _search.Text.Length > 0 Then
                        _search.Text = ""
                        _search.FocusInput()
                    ElseIf Not _cart.IsEmpty Then
                        ClearOrder(Nothing, EventArgs.Empty)
                    End If
                    Return True
            End Select
            Return MyBase.ProcessCmdKey(msg, keyData)
        End Function

        Private Sub Toast(message As String, Optional kind As ToastKind = ToastKind.Success)
            TryCast(FindForm(), MainForm)?.ShowToast(message, kind)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                _debounce.Dispose()
                _keyTips.Dispose()
                For Each img In _thumbs.Values
                    If img IsNot Nothing Then img.Dispose()
                Next
            End If
            MyBase.Dispose(disposing)
        End Sub

        ' =======================================================================
        ''' <summary>"Current order" title with "3 items · 5 pcs".</summary>
        Private NotInheritable Class CartHeader
            Inherits Control

            Private _items, _pieces As Integer

            Public Sub New()
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                SetStyle(ControlStyles.Selectable, False)
                BackColor = Theme.Surface
            End Sub

            Private _recalled As Boolean

            Public Sub SetCounts(items As Integer, pieces As Integer, recalled As Boolean)
                _items = items : _pieces = pieces : _recalled = recalled
                Invalidate()
            End Sub

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g = e.Graphics
                g.Clear(BackColor)
                Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis
                TextRenderer.DrawText(g, If(_recalled, "Recalled order", "Current order"), Theme.SectionTitle, New Rectangle(0, Theme.Dpi(8), Width, Theme.Dpi(24)), Theme.TextPrimary, flags)
                Dim line = If(_items = 0, "Ready for the next customer",
                              $"{_items} item{If(_items = 1, "", "s")}  ·  {_pieces} pc{If(_pieces = 1, "", "s")}")
                TextRenderer.DrawText(g, line, Theme.Caption, New Rectangle(0, Theme.Dpi(33), Width, Theme.Dpi(18)), Theme.TextMuted, flags)
            End Sub
        End Class

    End Class

End Namespace
