Imports System.Drawing.Drawing2D
Imports System.Threading.Tasks
Imports AsiaticPOS.Data
Imports AsiaticPOS.Models
Imports AsiaticPOS.Services
Imports AsiaticPOS.UI.Forms
Imports AsiaticPOS.UI.Theming

Namespace UI.Views

    ''' <summary>
    ''' Sales history (plan.md screen 7 / Phase 7):
    '''   toolbar : receipt-number search + date chips (Today, Yesterday, Last 7 days, Last 30 days, All time)
    '''   left    : card with a summary, status chips (All / Completed / Voided) and the sales grid
    '''   right   : the chosen sale - items, totals, payment, senior/PWD ID, void details -
    '''             with Reprint (marked REPRINT) and Request void.
    ''' Cashiers see their own sales only; admins see everyone's.
    ''' Void follows plan.md section 6 (LOCKED): full void, admin approval, same day,
    ''' before day close; a VOID slip can be printed afterwards.
    ''' </summary>
    Public Class SalesView
        Inherits UserControl
        Implements IPageView

        Private Const DetailWidth As Integer = 390
        Private Const ColReceipt As String = "receipt"
        Private Const ColCashier As String = "cashier"
        Private Const ColItems As String = "items"
        Private Const ColPayment As String = "payment"
        Private Const ColTotal As String = "total"
        Private Const ColStatus As String = "status"

        Private ReadOnly _search As New InputBox() With {.Glyph = ChrW(&HE721), .Placeholder = "Receipt no.  (F2)", .MaxLength = 20}
        Private ReadOnly _dates As New ChipBar()
        Private ReadOnly _listCard As New Card() With {.Padding = New Padding(0)}
        Private ReadOnly _summary As New SummaryStrip()
        Private ReadOnly _status As New ChipBar()
        Private ReadOnly _grid As New ThemedGrid()
        Private ReadOnly _empty As New EmptyState()
        Private ReadOnly _detailCard As New Card() With {.Padding = New Padding(0)}
        Private ReadOnly _detailPanel As New SaleDetailPanel()
        Private ReadOnly _detailEmpty As New EmptyState()
        Private ReadOnly _hint As New Label()
        Private ReadOnly _reprint As New RoundedButton("Reprint", ButtonKind.Secondary) With {.Glyph = ChrW(&HE749)}
        Private ReadOnly _void As New RoundedButton("Request void", ButtonKind.Danger) With {.Glyph = ChrW(&HE711)}
        Private ReadOnly _debounce As New Timer() With {.Interval = 250}

        Private _sales As New List(Of SaleListItem)
        Private _detail As SaleDetail
        Private _loading As Boolean
        Private _reloadAgain As Boolean
        Private _loadError As String = ""
        Private _detailToken As Integer
        Private _emptyAction As String = ""

        Public Sub New()
            AutoScaleMode = AutoScaleMode.None
            BackColor = Theme.Canvas
            DoubleBuffered = True

            _search.Height = Theme.Dpi(44)
            _dates.SetChips({
                New ChipBar.Chip With {.Key = "today", .Text = "Today"},
                New ChipBar.Chip With {.Key = "yesterday", .Text = "Yesterday"},
                New ChipBar.Chip With {.Key = "week", .Text = "Last 7 days"},
                New ChipBar.Chip With {.Key = "month", .Text = "Last 30 days"},
                New ChipBar.Chip With {.Key = "all", .Text = "All time"}}, "today")
            _dates.Height = Theme.Dpi(40)
            _status.SetChips({
                New ChipBar.Chip With {.Key = "all", .Text = "All"},
                New ChipBar.Chip With {.Key = "completed", .Text = "Completed"},
                New ChipBar.Chip With {.Key = "voided", .Text = "Voided"}}, "all")
            _status.Height = Theme.Dpi(40)

            BuildGrid()
            _empty.Visible = False
            _detailEmpty.SetContent(ChrW(&HE8A5), "No sale selected", "Pick a sale on the left to see its details.")
            _hint.Font = Theme.Caption
            _hint.ForeColor = Theme.TextMuted
            _hint.BackColor = Theme.Surface
            _hint.AutoEllipsis = True
            _hint.TextAlign = ContentAlignment.MiddleLeft

            _listCard.Controls.AddRange(New Control() {_summary, _status, _empty, _grid})
            _detailCard.Controls.AddRange(New Control() {_detailEmpty, _detailPanel, _hint, _reprint, _void})
            Controls.AddRange(New Control() {_search, _dates, _listCard, _detailCard})

            AddHandler _search.TextChanged, Sub()
                                                 _debounce.Stop()
                                                 _debounce.Start()
                                             End Sub
            AddHandler _debounce.Tick, Sub()
                                           _debounce.Stop()
                                           Dim t = ReloadAsync()
                                       End Sub
            AddHandler _dates.SelectionChanged, Sub()
                                                     Dim t = ReloadAsync()
                                                 End Sub
            AddHandler _status.SelectionChanged, Sub()
                                                      Dim t = ReloadAsync()
                                                  End Sub
            AddHandler _grid.SelectionChanged, Sub() OnSelectionChanged()
            AddHandler _reprint.Click, AddressOf Reprint
            AddHandler _void.Click, AddressOf RequestVoid
            AddHandler _empty.ActionClick, AddressOf OnEmptyAction
            ShowDetail(Nothing)
        End Sub

        ' ---- Layout ------------------------------------------------------------
        Protected Overrides Sub OnLayout(e As LayoutEventArgs)
            MyBase.OnLayout(e)
            If _detailCard Is Nothing OrElse _grid Is Nothing Then Return
            Dim w = ClientSize.Width, h = ClientSize.Height
            Dim gap = Theme.Dpi(20)
            Dim detailW = Math.Min(Theme.Dpi(DetailWidth), Math.Max(Theme.Dpi(320), w \ 3))

            _search.SetBounds(0, 0, Theme.Dpi(260), Theme.Dpi(44))
            _dates.SetBounds(_search.Right + Theme.Dpi(16), (Theme.Dpi(44) - _dates.Height) \ 2, Math.Max(0, w - _search.Right - Theme.Dpi(16)), _dates.Height)

            Dim top = Theme.Dpi(60)
            _detailCard.SetBounds(w - detailW, top, detailW, h - top)
            _listCard.SetBounds(0, top, w - detailW - gap, h - top)

            ' List card
            Dim lw = _listCard.ClientSize.Width, lh = _listCard.ClientSize.Height
            Dim statusW = _status.PreferredWidth()
            _status.SetBounds(lw - Theme.Dpi(18) - statusW, Theme.Dpi(10), statusW, _status.Height)
            _summary.SetBounds(Theme.Dpi(18), Theme.Dpi(4), Math.Max(0, _status.Left - Theme.Dpi(30)), Theme.Dpi(52))
            Dim pad = Theme.Dpi(6)
            _grid.SetBounds(pad, Theme.Dpi(58), lw - pad * 2, lh - Theme.Dpi(58) - Theme.Dpi(10))
            _empty.Bounds = _grid.Bounds

            ' Detail card
            Dim dw = _detailCard.ClientSize.Width, dh = _detailCard.ClientSize.Height
            Dim dpad = Theme.Dpi(18)
            Dim bw = (dw - dpad * 2 - Theme.Dpi(10)) \ 2
            _reprint.SetBounds(dpad, dh - dpad - Theme.Dpi(44), bw, Theme.Dpi(44))
            _void.SetBounds(dpad + bw + Theme.Dpi(10), _reprint.Top, dw - dpad * 2 - bw - Theme.Dpi(10), Theme.Dpi(44))
            _hint.SetBounds(dpad, _reprint.Top - Theme.Dpi(30), dw - dpad * 2, Theme.Dpi(24))
            _detailPanel.SetBounds(dpad, Theme.Dpi(12), dw - dpad * 2, _hint.Top - Theme.Dpi(18))
            _detailEmpty.SetBounds(dpad, Theme.Dpi(12), dw - dpad * 2, dh - Theme.Dpi(24))
        End Sub

        ' ---- Grid --------------------------------------------------------------
        Private Sub BuildGrid()
            AddColumn(ColReceipt, "RECEIPT", 22)
            AddColumn(ColCashier, "CASHIER", 21)
            AddColumn(ColItems, "ITEMS", 12)
            AddColumn(ColPayment, "PAYMENT", 14)
            AddColumn(ColTotal, "TOTAL", 15, DataGridViewContentAlignment.MiddleRight)
            AddColumn(ColStatus, "STATUS", 17)
            _grid.Columns(ColCashier).Visible = RoleAccess.SeesAllSales(If(Session.CurrentUser?.Role, UserRole.Cashier))
            _grid.FitColumns()
            AddHandler _grid.CellPainting, AddressOf OnCellPainting
        End Sub

        Private Sub AddColumn(name As String, header As String, weight As Single,
                              Optional align As DataGridViewContentAlignment = DataGridViewContentAlignment.MiddleLeft)
            Dim c As New DataGridViewTextBoxColumn() With {
                .Name = name, .HeaderText = header, .FillWeight = weight,
                .SortMode = DataGridViewColumnSortMode.NotSortable,
                .AutoSizeMode = DataGridViewAutoSizeColumnMode.NotSet}
            c.HeaderCell.Style.Alignment = align
            _grid.Columns.Add(c)
        End Sub

        Private Function RowSale(i As Integer) As SaleListItem
            If i < 0 OrElse i >= _grid.Rows.Count Then Return Nothing
            Return TryCast(_grid.Rows(i).Tag, SaleListItem)
        End Function

        Private Function SelectedSale() As SaleListItem
            If _grid.SelectedRows.Count = 0 Then Return Nothing
            Return RowSale(_grid.SelectedRows(0).Index)
        End Function

        Private Sub OnCellPainting(sender As Object, e As DataGridViewCellPaintingEventArgs)
            If e.RowIndex < 0 Then Return
            Dim s = RowSale(e.RowIndex)
            If s Is Nothing Then Return
            _grid.PaintRowBackground(e)
            Dim g = e.Graphics
            Theme.HighQuality(g)
            Dim cell = e.CellBounds
            Dim x = cell.X + Theme.Dpi(12), cw = cell.Width - Theme.Dpi(24)
            Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix
            Dim voided = s.Status = SaleStatus.Voided
            Dim fg = If(voided, Theme.TextMuted, Theme.TextPrimary)
            Select Case _grid.Columns(e.ColumnIndex).Name
                Case ColReceipt
                    TextRenderer.DrawText(g, s.ReceiptNo, Theme.BodySemibold, New Rectangle(x, cell.Y + Theme.Dpi(10), cw, Theme.Dpi(20)), fg, flags)
                    Dim whenText = If(s.SaleDate.Date = DateTime.Today, s.SaleDate.ToString("h:mm tt"), s.SaleDate.ToString("MMM d · h:mm tt"))
                    TextRenderer.DrawText(g, whenText, Theme.Caption, New Rectangle(x, cell.Y + Theme.Dpi(31), cw, Theme.Dpi(18)), Theme.TextMuted, flags)
                Case ColCashier
                    TextRenderer.DrawText(g, s.CashierName, Theme.Body, New Rectangle(x, cell.Y, cw, cell.Height), fg, flags Or TextFormatFlags.VerticalCenter)
                Case ColItems
                    TextRenderer.DrawText(g, $"{s.PieceCount} pc{If(s.PieceCount = 1, "", "s")}", Theme.Body, New Rectangle(x, cell.Y + Theme.Dpi(10), cw, Theme.Dpi(20)), fg, flags)
                    TextRenderer.DrawText(g, $"{s.ItemCount} item{If(s.ItemCount = 1, "", "s")}", Theme.Caption, New Rectangle(x, cell.Y + Theme.Dpi(31), cw, Theme.Dpi(18)), Theme.TextMuted, flags)
                Case ColPayment
                    Dim glyph = If(s.Method = PaymentMethod.GCash, ChrW(&HE8EA), ChrW(&HE8C7))
                    TextRenderer.DrawText(g, glyph, Theme.IconFont(10.0F), New Rectangle(x, cell.Y, Theme.Dpi(18), cell.Height), Theme.Jade,
                        TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                    Dim label = If(s.Method = PaymentMethod.GCash, "GCash", "Cash")
                    TextRenderer.DrawText(g, label, Theme.Body, New Rectangle(x + Theme.Dpi(24), cell.Y, cw - Theme.Dpi(24), cell.Height), fg, flags Or TextFormatFlags.VerticalCenter)
                Case ColTotal
                    Dim txt = PricingService.Peso(s.Total)
                    TextRenderer.DrawText(g, txt, Theme.BodySemibold, New Rectangle(x, cell.Y, cw, cell.Height), fg, flags Or TextFormatFlags.VerticalCenter Or TextFormatFlags.Right)
                    If voided Then
                        Dim tw = TextRenderer.MeasureText(g, txt, Theme.BodySemibold, cell.Size, flags).Width
                        Using p As New Pen(Theme.TextMuted)
                            Dim my = cell.Y + cell.Height \ 2
                            g.DrawLine(p, x + cw - tw, my, x + cw, my)
                        End Using
                    End If
                Case ColStatus
                    DrawPill(g, If(voided, "Voided", "Completed"), x, cell,
                             If(voided, Theme.DangerFg, Theme.SuccessFg), If(voided, Theme.DangerBg, Theme.SuccessBg))
            End Select
            e.Handled = True
        End Sub

        Friend Shared Sub DrawPill(g As Graphics, text As String, x As Integer, cell As Rectangle, fg As Color, bg As Color)
            Dim w = Math.Min(TextRenderer.MeasureText(text, Theme.CaptionSemibold).Width + Theme.Dpi(30), cell.Right - x - Theme.Dpi(4))
            If w <= Theme.Dpi(24) Then Return
            Dim pill As New RectangleF(x, cell.Y + (cell.Height - Theme.Dpi(26)) / 2.0F, w, Theme.Dpi(26))
            Using path = Theme.RoundedRect(pill, pill.Height / 2.0F), b As New SolidBrush(bg)
                g.FillPath(b, path)
            End Using
            Using b As New SolidBrush(fg)
                g.FillEllipse(b, pill.X + Theme.Dpi(10), pill.Y + pill.Height / 2.0F - Theme.Dpi(3), Theme.Dpi(6), Theme.Dpi(6))
            End Using
            TextRenderer.DrawText(g, text, Theme.CaptionSemibold, New Rectangle(CInt(pill.X) + Theme.Dpi(21), CInt(pill.Y), CInt(w) - Theme.Dpi(24), CInt(pill.Height)), fg,
                TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis Or TextFormatFlags.SingleLine)
        End Sub

        ' ---- Data --------------------------------------------------------------
        Public Sub OnNavigatedTo() Implements IPageView.OnNavigatedTo
            Dim t = ReloadAsync()
        End Sub

        Private Function DateRange() As (From As DateTime?, [To] As DateTime?)
            Dim today = DateTime.Today
            Select Case _dates.SelectedKey
                Case "yesterday" : Return (today.AddDays(-1), today)
                Case "week" : Return (today.AddDays(-6), today.AddDays(1))
                Case "month" : Return (today.AddDays(-29), today.AddDays(1))
                Case "all" : Return (Nothing, Nothing)
                Case Else : Return (today, today.AddDays(1))
            End Select
        End Function

        Private Async Function ReloadAsync(Optional selectSaleId As Integer = 0) As Task
            If _loading Then _reloadAgain = True : Return
            _loading = True
            _loadError = ""
            If selectSaleId = 0 Then selectSaleId = If(SelectedSale()?.SaleId, 0)
            Dim range = DateRange()
            Dim status As SaleStatus? = Nothing
            If _status.SelectedKey = "completed" Then status = SaleStatus.Completed
            If _status.SelectedKey = "voided" Then status = SaleStatus.Voided
            Dim term = _search.Text.Trim()
            Dim user = Session.CurrentUser
            Dim onlyUser = If(user Is Nothing OrElse RoleAccess.SeesAllSales(user.Role), 0, user.UserId)
            Try
                _sales = Await Task.Run(Function() SaleRepo.Search(range.From, range.To, status, term, onlyUser))
            Catch ex As Exception
                If IsDisposed Then Return
                _loadError = Db.FriendlyMessage(ex)
                _sales = New List(Of SaleListItem)
            Finally
                _loading = False
            End Try
            If IsDisposed Then Return
            If _reloadAgain Then
                _reloadAgain = False
                Await ReloadAsync(selectSaleId)
                Return
            End If
            FillGrid(selectSaleId)
        End Function

        Private Sub FillGrid(selectSaleId As Integer)
            _grid.SuspendLayout()
            _grid.Rows.Clear()
            For Each s In _sales
                Dim i = _grid.Rows.Add()
                _grid.Rows(i).Tag = s
            Next
            _grid.ResumeLayout()
            _grid.ClearSelection()
            Dim idx = If(_sales.Count = 0, -1, Math.Max(0, _sales.FindIndex(Function(s) s.SaleId = selectSaleId)))
            If idx >= 0 Then
                _grid.CurrentCell = _grid.Rows(idx).Cells(0)
                _grid.Rows(idx).Selected = True
                If idx >= _grid.DisplayedRowCount(False) Then _grid.FirstDisplayedScrollingRowIndex = idx
            End If

            Dim completed = _sales.Where(Function(s) s.Status = SaleStatus.Completed).ToList()
            _summary.SetData(_sales.Count, completed.Sum(Function(s) s.Total), _sales.Count - completed.Count, _dates.SelectedKey)
            UpdateEmptyState()
            OnSelectionChanged()
        End Sub

        Private Sub UpdateEmptyState()
            Dim term = _search.Text.Trim()
            If _loadError.Length > 0 Then
                ShowEmpty(ChrW(&HE783), "Can't load sales", _loadError, "Try again", "retry", ChrW(&HE72C))
            ElseIf _sales.Count = 0 AndAlso term.Length > 0 Then
                ShowEmpty(ChrW(&HE721), "No receipt found", $"Nothing matches ""{term}"" in this period.", "Clear search", "clear", ChrW(&HE894))
            ElseIf _sales.Count = 0 AndAlso _status.SelectedKey = "voided" Then
                ShowEmpty(ChrW(&HE73E), "No voided sales", "Voided sales in this period show up here.")
            ElseIf _sales.Count = 0 AndAlso _dates.SelectedKey = "today" Then
                ShowEmpty(ChrW(&HE7BF), "No sales yet today", "Sales show up here as soon as they are paid.")
            ElseIf _sales.Count = 0 Then
                ShowEmpty(ChrW(&HE8A5), "No sales in this period", "Try another date range.", "Show all time", "all", ChrW(&HE787))
            Else
                _empty.Visible = False
                _grid.Visible = True
            End If
        End Sub

        Private Sub ShowEmpty(glyph As String, title As String, line As String, Optional actionText As String = "",
                              Optional actionKey As String = "", Optional actionGlyph As String = "")
            _emptyAction = actionKey
            _empty.SetContent(glyph, title, line, actionText, ButtonKind.Secondary, actionGlyph)
            _grid.Visible = False
            _empty.Visible = True
            _empty.BringToFront()
        End Sub

        Private Sub OnEmptyAction(sender As Object, e As EventArgs)
            Select Case _emptyAction
                Case "retry" : Dim t = ReloadAsync()
                Case "clear"
                    _search.Text = ""
                    _debounce.Stop()
                    Dim t = ReloadAsync()
                Case "all" : _dates.SelectKey("all")
            End Select
        End Sub

        ' ---- Detail ------------------------------------------------------------
        Private Async Sub OnSelectionChanged()
            Dim s = SelectedSale()
            Dim token = Threading.Interlocked.Increment(_detailToken)
            If s Is Nothing Then
                ShowDetail(Nothing)
                Return
            End If
            If _detail IsNot Nothing AndAlso _detail.Receipt.SaleId = s.SaleId Then Return
            Dim d As SaleDetail = Nothing
            Try
                d = Await Task.Run(Function() SaleRepo.GetDetail(s.SaleId))
            Catch ex As Exception
                If token = _detailToken Then Toast(Db.FriendlyMessage(ex), ToastKind.Error)
            End Try
            If IsDisposed OrElse token <> _detailToken Then Return
            ShowDetail(d)
        End Sub

        Private Sub ShowDetail(d As SaleDetail)
            _detail = d
            Dim has = d IsNot Nothing
            _detailEmpty.Visible = Not has
            _detailPanel.Visible = has
            _hint.Visible = has
            _reprint.Visible = has
            _void.Visible = has
            If Not has Then Return
            _detailPanel.SetDetail(d)
            Dim isVoided = d.Status = SaleStatus.Voided
            _reprint.Text = If(isVoided, "VOID slip", "Reprint")
            Dim why = VoidService.WhyNotVoidable(d, DateTime.Today)
            _void.Enabled = why.Length = 0
            _hint.ForeColor = If(why.Length = 0, Theme.TextMuted, Theme.WarningFg)
            _hint.Text = If(why.Length = 0,
                            If(Session.IsAdmin, "Void needs your admin password.", "Void needs an admin to approve."),
                            If(isVoided, "Voided sales keep their receipt number.", why))
        End Sub

        ' ---- Actions -----------------------------------------------------------
        Private Function SettingsWithRate(r As ReceiptData) As IDictionary(Of String, String)
            Dim settings As IDictionary(Of String, String) = New Dictionary(Of String, String)
            Try
                settings = SettingsRepo.GetAll()
            Catch
            End Try
            If r.Totals.VatRatePercent = 0D Then r.Totals.VatRatePercent = PricingService.VatRateFrom(settings)
            Return settings
        End Function

        Private Sub Reprint(sender As Object, e As EventArgs)
            Dim d = _detail
            If d Is Nothing Then Return
            Dim kind = If(d.Status = SaleStatus.Voided, ReceiptKind.Void, ReceiptKind.Reprint)
            Dim settings = SettingsWithRate(d.Receipt)
            Using dlg As New ReceiptPreviewDialog(d.Receipt, settings, kind, showSaleSummary:=False)
                dlg.ShowModal(FindForm())
                If dlg.Printed Then Toast(If(kind = ReceiptKind.Void, $"VOID slip for {d.Receipt.ReceiptNo} printed", $"{d.Receipt.ReceiptNo} reprinted"))
            End Using
        End Sub

        Private Async Sub RequestVoid(sender As Object, e As EventArgs)
            Dim d = _detail
            If d Is Nothing Then Return
            ' Fresh copy, so the rules are checked on current data.
            Try
                d = SaleRepo.GetDetail(d.Receipt.SaleId)
            Catch ex As Exception
                Toast(Db.FriendlyMessage(ex), ToastKind.Error)
                Return
            End Try
            Dim why = VoidService.WhyNotVoidable(d, DateTime.Today)
            If why.Length > 0 Then
                Toast(why, ToastKind.Warning)
                ShowDetail(d)
                Return
            End If

            Dim result As VoidResult
            Using dlg As New VoidRequestDialog(d)
                If dlg.ShowModal(FindForm()) <> DialogResult.OK Then Return
                result = dlg.Result
            End Using
            Toast($"{d.Receipt.ReceiptNo} voided · stock returned")
            _detail = Nothing
            Await ReloadAsync(d.Receipt.SaleId)

            ' Optional printed VOID slip.
            Dim voided = If(result.Detail, _detail)
            If voided Is Nothing Then Return
            Dim settings = SettingsWithRate(voided.Receipt)
            Using slip As New ReceiptPreviewDialog(voided.Receipt, settings, ReceiptKind.Void, showSaleSummary:=False)
                slip.ShowModal(FindForm())
            End Using
        End Sub

        Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
            If keyData = Keys.Escape AndAlso _search.Text.Length > 0 Then
                _search.Text = ""
                Return True
            End If
            If keyData = Keys.F2 OrElse keyData = (Keys.Control Or Keys.F) Then
                _search.FocusInput()
                _search.SelectAllText()
                Return True
            End If
            Return MyBase.ProcessCmdKey(msg, keyData)
        End Function

        Private Sub Toast(message As String, Optional kind As ToastKind = ToastKind.Success)
            TryCast(FindForm(), MainForm)?.ShowToast(message, kind)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _debounce.Dispose()
            MyBase.Dispose(disposing)
        End Sub

        ' =======================================================================
        ''' <summary>Card header: "Sales · 12 sales · ₱4,210.00 net · 1 voided".</summary>
        Private NotInheritable Class SummaryStrip
            Inherits Control

            Private _count, _voided As Integer
            Private _net As Decimal
            Private _period As String = "today"

            Public Sub New()
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                SetStyle(ControlStyles.Selectable, False)
                BackColor = Theme.Surface
            End Sub

            Public Sub SetData(count As Integer, net As Decimal, voided As Integer, period As String)
                _count = count : _net = net : _voided = voided : _period = period
                Invalidate()
            End Sub

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g = e.Graphics
                g.Clear(BackColor)
                Theme.HighQuality(g)
                Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis
                Dim title = "Sales"
                Dim tw = TextRenderer.MeasureText(title, Theme.SectionTitle).Width
                TextRenderer.DrawText(g, title, Theme.SectionTitle, New Rectangle(0, 0, tw + 2, Height), Theme.TextPrimary, flags)
                Dim line = $"{_count} receipt{If(_count = 1, "", "s")}  ·  {PricingService.Peso(_net)} net"
                If _voided > 0 Then line &= $"  ·  {_voided} voided"
                TextRenderer.DrawText(g, line, Theme.Caption, New Rectangle(tw + Theme.Dpi(12), 0, Math.Max(0, Width - tw - Theme.Dpi(12)), Height), Theme.TextMuted, flags)
            End Sub
        End Class

        ''' <summary>
        ''' The chosen sale, painted: header + status, items, totals, payment,
        ''' senior/PWD ID and void details. Wheel scrolls (no scrollbar).
        ''' </summary>
        Private NotInheritable Class SaleDetailPanel
            Inherits Control

            Private _d As SaleDetail
            Private _offset As Integer
            Private _contentH As Integer

            Public Sub New()
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                SetStyle(ControlStyles.Selectable, False)
                BackColor = Theme.Surface
            End Sub

            Public Sub SetDetail(d As SaleDetail)
                _d = d
                _offset = 0
                Invalidate()
            End Sub

            Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
                MyBase.OnMouseWheel(e)
                Dim max = Math.Max(0, _contentH - Height)
                _offset = Math.Max(0, Math.Min(max, _offset - Math.Sign(e.Delta) * Theme.Dpi(60)))
                Invalidate()
            End Sub

            Protected Overrides Sub OnMouseEnter(e As EventArgs)
                MyBase.OnMouseEnter(e)
                Focus()   ' so the wheel reaches this panel
            End Sub

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g = e.Graphics
                g.Clear(BackColor)
                If _d Is Nothing Then Return
                Theme.HighQuality(g)
                Dim r = _d.Receipt
                Dim t = r.Totals
                Dim w = Width
                Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix
                Dim y = -_offset
                Dim voided = _d.Status = SaleStatus.Voided

                ' Header
                TextRenderer.DrawText(g, r.ReceiptNo, Theme.SectionTitle, New Rectangle(0, y + Theme.Dpi(6), w \ 2 + Theme.Dpi(40), Theme.Dpi(26)), Theme.TextPrimary, flags)
                DrawPill(g, If(voided, "Voided", "Completed"), w - Theme.Dpi(112), New Rectangle(0, y + Theme.Dpi(4), w, Theme.Dpi(30)),
                         If(voided, Theme.DangerFg, Theme.SuccessFg), If(voided, Theme.DangerBg, Theme.SuccessBg))
                TextRenderer.DrawText(g, $"{r.SaleDate:ddd, MMM d, yyyy · h:mm tt}  ·  {r.CashierName}", Theme.Caption,
                    New Rectangle(0, y + Theme.Dpi(36), w, Theme.Dpi(18)), Theme.TextMuted, flags)
                y += Theme.Dpi(66)

                ' Void details first when voided.
                If voided AndAlso r.Void IsNot Nothing Then
                    Dim v = r.Void
                    Dim lines As New List(Of String) From {
                        $"Reason: {v.Reason}",
                        $"Voided {v.VoidedAt:MMM d, h:mm tt}",
                        $"Requested by {v.RequestedBy}",
                        $"Approved by {v.ApprovedBy}"}
                    If v.Notes.Length > 0 Then lines.Insert(1, $"Notes: {v.Notes}")
                    Dim boxH = Theme.Dpi(36 + 20 * lines.Count)
                    Using path = Theme.RoundedRect(New RectangleF(0.5F, y, w - 1.0F, boxH), Theme.Dpi(12)), b As New SolidBrush(Theme.DangerBg)
                        g.FillPath(b, path)
                    End Using
                    TextRenderer.DrawText(g, "VOIDED · STOCK RETURNED", Theme.CaptionSemibold, New Rectangle(Theme.Dpi(14), y + Theme.Dpi(12), w - Theme.Dpi(28), Theme.Dpi(18)), Theme.DangerFg, flags)
                    Dim ly = y + Theme.Dpi(34)
                    For Each l In lines
                        TextRenderer.DrawText(g, l, Theme.Caption, New Rectangle(Theme.Dpi(14), ly, w - Theme.Dpi(28), Theme.Dpi(18)), Theme.DangerFg, flags)
                        ly += Theme.Dpi(20)
                    Next
                    y += boxH + Theme.Dpi(16)
                End If

                ' Items
                y = Section(g, "ITEMS", y, w)
                For Each l In r.Lines
                    Dim amt = PricingService.Peso(l.LineTotal)
                    Dim aw = TextRenderer.MeasureText(g, amt, Theme.BodySemibold, Size, flags).Width
                    TextRenderer.DrawText(g, l.Name, Theme.BodySemibold, New Rectangle(0, y, w - aw - Theme.Dpi(12), Theme.Dpi(20)), Theme.TextPrimary, flags)
                    TextRenderer.DrawText(g, amt, Theme.BodySemibold, New Rectangle(w - aw - 2, y, aw + 2, Theme.Dpi(20)), Theme.TextPrimary, flags)
                    TextRenderer.DrawText(g, $"{l.Qty} × {PricingService.Peso(l.Price)}", Theme.Caption, New Rectangle(0, y + Theme.Dpi(20), w, Theme.Dpi(18)), Theme.TextMuted, flags)
                    y += Theme.Dpi(46)
                Next
                y += Theme.Dpi(4)

                ' Totals
                y = Section(g, "SUMMARY", y, w)
                y = Pair(g, "Subtotal", PricingService.Peso(t.Subtotal), y, w, Theme.Body, Theme.TextPrimary)
                If t.LessVat > 0D Then y = Pair(g, $"Less VAT ({t.VatRatePercent:0.##}%)", "−" & PricingService.Peso(t.LessVat), y, w, Theme.Caption, Theme.Jade)
                If t.DiscountAmount > 0D Then y = Pair(g, $"Discount ({t.DiscountLabel})", "−" & PricingService.Peso(t.DiscountAmount), y, w, Theme.Caption, Theme.Jade)
                y = Pair(g, "VATable sales", PricingService.Peso(t.VatableSales), y, w, Theme.Caption, Theme.TextMuted)
                y = Pair(g, $"VAT ({t.VatRatePercent:0.##}%)", PricingService.Peso(t.VatAmount), y, w, Theme.Caption, Theme.TextMuted)
                y = Pair(g, "VAT-exempt sales", PricingService.Peso(t.VatExemptSales), y, w, Theme.Caption, Theme.TextMuted)
                y += Theme.Dpi(6)
                TextRenderer.DrawText(g, "Total", Theme.SectionTitle, New Rectangle(0, y, w \ 2, Theme.Dpi(36)), Theme.TextPrimary, flags Or TextFormatFlags.VerticalCenter)
                Using f As New Font(Theme.FontNameSemibold, 18.0F, If(voided, FontStyle.Strikeout, FontStyle.Regular))
                    TextRenderer.DrawText(g, PricingService.Peso(t.Total), f, New Rectangle(w \ 3, y, w - w \ 3, Theme.Dpi(36)),
                        If(voided, Theme.TextMuted, Theme.Primary), flags Or TextFormatFlags.VerticalCenter Or TextFormatFlags.Right)
                End Using
                y += Theme.Dpi(48)

                ' Payment
                y = Section(g, "PAYMENT", y, w)
                If r.Method = PaymentMethod.GCash Then
                    y = Pair(g, "GCash", PricingService.Peso(r.AmountTendered), y, w, Theme.Body, Theme.TextPrimary)
                    y = Pair(g, "Reference", r.ReferenceNo, y, w, Theme.Caption, Theme.TextMuted)
                Else
                    y = Pair(g, "Cash", PricingService.Peso(r.AmountTendered), y, w, Theme.Body, Theme.TextPrimary)
                    y = Pair(g, "Change", PricingService.Peso(r.ChangeAmount), y, w, Theme.Body, Theme.TextPrimary)
                End If

                If r.DiscountIdNumber.Length > 0 Then
                    y += Theme.Dpi(8)
                    y = Section(g, If(t.DiscountType = DiscountType.Pwd, "PWD", "SENIOR CITIZEN"), y, w)
                    y = Pair(g, "ID number", r.DiscountIdNumber, y, w, Theme.Body, Theme.TextPrimary)
                    y = Pair(g, "Name", r.DiscountCustomerName, y, w, Theme.Body, Theme.TextPrimary)
                End If
                y += Theme.Dpi(8)
                _contentH = y + _offset

                ' Soft fades when more content is above / below.
                Dim fadeH = Theme.Dpi(18)
                If _offset > 0 Then
                    Using lg As New LinearGradientBrush(New Rectangle(0, 0, w, fadeH), BackColor, Color.FromArgb(0, BackColor), 90.0F)
                        g.FillRectangle(lg, 0, 0, w, fadeH)
                    End Using
                End If
                If _contentH - _offset > Height Then
                    Using lg As New LinearGradientBrush(New Rectangle(0, Height - fadeH, w, fadeH), Color.FromArgb(0, BackColor), BackColor, 90.0F)
                        g.FillRectangle(lg, 0, Height - fadeH, w, fadeH)
                    End Using
                End If
            End Sub

            Private Shared Function Section(g As Graphics, title As String, y As Integer, w As Integer) As Integer
                TextRenderer.DrawText(g, title, Theme.CaptionSemibold, New Point(0, y), Theme.TextMuted, TextFormatFlags.NoPadding)
                Dim tw = TextRenderer.MeasureText(title, Theme.CaptionSemibold).Width
                Using p As New Pen(Theme.Border)
                    g.DrawLine(p, tw + Theme.Dpi(10), y + Theme.Dpi(8), w, y + Theme.Dpi(8))
                End Using
                Return y + Theme.Dpi(26)
            End Function

            Private Shared Function Pair(g As Graphics, left As String, right As String, y As Integer, w As Integer, f As Font, c As Color) As Integer
                Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix
                TextRenderer.DrawText(g, left, f, New Rectangle(0, y, w \ 2, Theme.Dpi(22)), c, flags)
                TextRenderer.DrawText(g, right, f, New Rectangle(w \ 3, y, w - w \ 3, Theme.Dpi(22)), c, flags Or TextFormatFlags.Right)
                Return y + Theme.Dpi(24)
            End Function
        End Class

    End Class

End Namespace
