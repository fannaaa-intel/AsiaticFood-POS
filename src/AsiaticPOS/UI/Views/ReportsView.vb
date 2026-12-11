Imports System.Globalization
Imports System.Threading.Tasks
Imports AsiaticPOS.Data
Imports AsiaticPOS.Models
Imports AsiaticPOS.Services
Imports AsiaticPOS.UI.Forms
Imports AsiaticPOS.UI.Theming

Namespace UI.Views

    ''' <summary>
    ''' Reports (admin, plan.md screen 10 / Phase 9):
    '''   toolbar : date range chips · Export CSV · X reading · Close day (Z reading, the primary action)
    '''   summary : net sales, receipts, discounts, VAT, voids for the range, and the day's close status
    '''   tabs    : Daily sales · Best sellers · Cashiers · Payment methods · VAT &amp; discounts · Voids · Z readings
    ''' Every tab is a plain table (Export CSV saves the tab you see). Shares show as thin bars.
    ''' Double-click a day (Daily sales / Z readings) to open its X or Z reading.
    ''' </summary>
    Public Class ReportsView
        Inherits UserControl
        Implements IPageView

        ''' <summary>One report tab as a table: display text for the grid, raw text for CSV.</summary>
        Private NotInheritable Class Table
            Public Title As String = ""
            Public Headers As String() = {}
            Public RightAlign As New HashSet(Of Integer)
            Public ShareCol As Integer = -1
            Public Rows As New List(Of String())
            Public Raw As New List(Of String())
            Public Shares As New List(Of Single)
            Public Tags As New List(Of Object)
            Public TotalRow As Integer = -1

            Public Sub AddRow(tag As Object, share As Single, ParamArray cells As Object())
                Dim shown(cells.Length - 1) As String
                Dim rawCells(cells.Length - 1) As String
                Dim inv = CultureInfo.InvariantCulture
                For i = 0 To cells.Length - 1
                    Dim c = cells(i)
                    If TypeOf c Is Decimal Then
                        shown(i) = PricingService.Peso(DirectCast(c, Decimal))
                        rawCells(i) = DirectCast(c, Decimal).ToString("0.00", inv)
                    ElseIf TypeOf c Is Integer Then
                        shown(i) = DirectCast(c, Integer).ToString("#,##0", inv)
                        rawCells(i) = DirectCast(c, Integer).ToString(inv)
                    ElseIf TypeOf c Is DateTime Then
                        Dim d = DirectCast(c, DateTime)
                        If d.TimeOfDay = TimeSpan.Zero Then
                            shown(i) = d.ToString("ddd, MMM d, yyyy", inv) : rawCells(i) = d.ToString("yyyy-MM-dd", inv)
                        Else
                            shown(i) = d.ToString("MMM d, h:mm tt", inv) : rawCells(i) = d.ToString("yyyy-MM-dd HH:mm", inv)
                        End If
                    Else
                        shown(i) = If(c Is Nothing, "", c.ToString())
                        rawCells(i) = shown(i)
                    End If
                Next
                Rows.Add(shown) : Raw.Add(rawCells) : Shares.Add(share) : Tags.Add(tag)
            End Sub

            Public Sub AddTotal(ParamArray cells As Object())
                AddRow(Nothing, -1, cells)
                TotalRow = Rows.Count - 1
            End Sub
        End Class

        Private ReadOnly _dates As New ChipBar()
        Private ReadOnly _export As New RoundedButton("Export CSV", ButtonKind.Secondary) With {.Glyph = ChrW(&HE896)}
        Private ReadOnly _xReading As New RoundedButton("X reading", ButtonKind.Secondary) With {.Glyph = ChrW(&HE9F9)}
        Private ReadOnly _closeDay As New RoundedButton("Close day", ButtonKind.Primary) With {.Glyph = ChrW(&HE72E)}
        Private ReadOnly _summary As New SummaryCard()
        Private ReadOnly _card As New Card() With {.Padding = New Padding(0)}
        Private ReadOnly _tabs As New ChipBar()
        Private ReadOnly _caption As New Label()
        Private ReadOnly _grid As New ThemedGrid()
        Private ReadOnly _empty As New EmptyState()

        Private _data As ReportData
        Private _table As Table
        Private _loading As Boolean
        Private _again As Boolean

        Public Sub New()
            AutoScaleMode = AutoScaleMode.None
            BackColor = Theme.Canvas
            DoubleBuffered = True

            _dates.SetChips({
                New ChipBar.Chip With {.Key = "today", .Text = "Today"},
                New ChipBar.Chip With {.Key = "yesterday", .Text = "Yesterday"},
                New ChipBar.Chip With {.Key = "week", .Text = "This week"},
                New ChipBar.Chip With {.Key = "month", .Text = "This month"},
                New ChipBar.Chip With {.Key = "lastmonth", .Text = "Last month"},
                New ChipBar.Chip With {.Key = "year", .Text = "This year"}}, "today")
            _dates.Height = Theme.Dpi(40)
            _tabs.SetChips({
                New ChipBar.Chip With {.Key = "daily", .Text = "Daily sales"},
                New ChipBar.Chip With {.Key = "best", .Text = "Best sellers"},
                New ChipBar.Chip With {.Key = "cashier", .Text = "Cashiers"},
                New ChipBar.Chip With {.Key = "payment", .Text = "Payments"},
                New ChipBar.Chip With {.Key = "vat", .Text = "VAT & discounts"},
                New ChipBar.Chip With {.Key = "voids", .Text = "Voids"},
                New ChipBar.Chip With {.Key = "z", .Text = "Z readings"}}, "daily")
            _tabs.Height = Theme.Dpi(40)
            For Each b In {_export, _xReading, _closeDay}
                b.Height = Theme.Dpi(44)
                b.Width = b.PreferredWidth()
            Next
            _caption.Font = Theme.Caption
            _caption.ForeColor = Theme.TextMuted
            _caption.BackColor = Theme.Surface
            _caption.AutoEllipsis = True
            _caption.TextAlign = ContentAlignment.MiddleLeft
            _empty.Visible = False
            _grid.ReadOnly = True

            _card.Controls.AddRange(New Control() {_tabs, _caption, _empty, _grid})
            Controls.AddRange(New Control() {_dates, _export, _xReading, _closeDay, _summary, _card})

            AddHandler _dates.SelectionChanged, Sub()
                                                    Dim t = ReloadAsync()
                                                End Sub
            AddHandler _tabs.SelectionChanged, Sub() ShowTab()
            AddHandler _export.Click, AddressOf ExportCsv
            AddHandler _xReading.Click, AddressOf ShowXReading
            AddHandler _closeDay.Click, AddressOf CloseDay
            AddHandler _grid.CellPainting, AddressOf OnCellPainting
            AddHandler _grid.CellDoubleClick, AddressOf OnRowOpen
        End Sub

        ' ---- Layout ------------------------------------------------------------
        Protected Overrides Sub OnLayout(e As LayoutEventArgs)
            MyBase.OnLayout(e)
            If _card Is Nothing OrElse _grid Is Nothing Then Return
            Dim w = ClientSize.Width, h = ClientSize.Height
            Dim gap = Theme.Dpi(10)
            _closeDay.Location = New Point(w - _closeDay.Width, 0)
            _xReading.Location = New Point(_closeDay.Left - gap - _xReading.Width, 0)
            _export.Location = New Point(_xReading.Left - gap - _export.Width, 0)
            _dates.SetBounds(0, (Theme.Dpi(44) - _dates.Height) \ 2, Math.Max(0, _export.Left - Theme.Dpi(16)), _dates.Height)

            _summary.SetBounds(0, Theme.Dpi(60), w, Theme.Dpi(104))
            Dim top = _summary.Bottom + Theme.Dpi(16)
            _card.SetBounds(0, top, w, Math.Max(Theme.Dpi(200), h - top))
            Dim cw = _card.ClientSize.Width, ch = _card.ClientSize.Height
            _tabs.SetBounds(Theme.Dpi(16), Theme.Dpi(14), cw - Theme.Dpi(32), _tabs.Height)
            _caption.SetBounds(Theme.Dpi(18), _tabs.Bottom + Theme.Dpi(6), cw - Theme.Dpi(36), Theme.Dpi(22))
            Dim gy = _caption.Bottom + Theme.Dpi(2)
            _grid.SetBounds(Theme.Dpi(6), gy, cw - Theme.Dpi(12), ch - gy - Theme.Dpi(10))
            _empty.Bounds = _grid.Bounds
        End Sub

        ' ---- Data --------------------------------------------------------------
        Public Sub OnNavigatedTo() Implements IPageView.OnNavigatedTo
            Dim t = ReloadAsync()
        End Sub

        Private Function Range() As (From As DateTime, [To] As DateTime, Label As String)
            Dim t = DateTime.Today
            Dim inv = CultureInfo.InvariantCulture
            Select Case _dates.SelectedKey
                Case "yesterday" : Return (t.AddDays(-1), t, t.AddDays(-1).ToString("dddd, MMM d", inv))
                Case "week"
                    Dim ws = t.AddDays(-((CInt(t.DayOfWeek) + 6) Mod 7))
                    Return (ws, t.AddDays(1), $"{ws.ToString("MMM d", inv)} – {t.ToString("MMM d", inv)}")
                Case "month"
                    Dim ms = New DateTime(t.Year, t.Month, 1)
                    Return (ms, t.AddDays(1), $"{ms.ToString("MMM d", inv)} – {t.ToString("MMM d", inv)}")
                Case "lastmonth"
                    Dim ms = New DateTime(t.Year, t.Month, 1).AddMonths(-1)
                    Return (ms, ms.AddMonths(1), ms.ToString("MMMM yyyy", inv))
                Case "year"
                    Dim ys = New DateTime(t.Year, 1, 1)
                    Return (ys, t.AddDays(1), $"{ys.ToString("MMM d", inv)} – {t.ToString("MMM d, yyyy", inv)}")
                Case Else : Return (t, t.AddDays(1), t.ToString("dddd, MMM d", inv))
            End Select
        End Function

        Private Async Function ReloadAsync() As Task
            If _loading Then _again = True : Return
            _loading = True
            Dim r = Range()
            Dim data As ReportData = Nothing
            Dim problem = ""
            Try
                data = Await Task.Run(Function() ReportRepo.Load(r.From, r.To))
            Catch ex As Exception
                problem = Db.FriendlyMessage(ex)
            Finally
                _loading = False
            End Try
            If IsDisposed Then Return
            If _again Then
                _again = False
                Await ReloadAsync()
                Return
            End If
            _data = data
            If data Is Nothing Then
                _summary.SetData(Nothing, r.Label, Nothing)
                ShowEmpty(ChrW(&HE783), "Can't load reports", problem)
                Return
            End If
            ' Close status shown for one-day ranges.
            Dim dayStatus As DayReading = Nothing
            If (r.To - r.From).TotalDays <= 1 Then
                dayStatus = data.Summary
                Try
                    Dim z = data.DayCloses.FirstOrDefault()
                    If z IsNot Nothing Then
                        dayStatus.DayCloseId = z.DayCloseId : dayStatus.ClosedAt = z.ClosedAt : dayStatus.ClosedBy = z.ClosedBy
                    End If
                Catch
                End Try
            End If
            _summary.SetData(data.Summary, r.Label, dayStatus)
            ShowTab()
        End Function

        ' ---- Tabs → tables -----------------------------------------------------
        Private Function BuildTable(key As String) As Table
            Dim d = _data
            Dim t As New Table()
            Dim s = d.Summary
            Select Case key
                Case "best"
                    t.Title = "Best sellers"
                    t.Headers = {"#", "PRODUCT", "QTY SOLD", "RECEIPTS", "SALES", "SHARE OF QTY"}
                    t.RightAlign.UnionWith({0, 2, 3, 4})
                    t.ShareCol = 5
                    Dim totalQty = Math.Max(1, d.BestSellers.Sum(Function(b) b.Qty))
                    Dim i = 1
                    For Each b In d.BestSellers
                        t.AddRow(Nothing, b.Qty / CSng(totalQty), i, b.ProductName, b.Qty, b.Receipts, b.Amount, (b.Qty / CDec(totalQty) * 100D).ToString("0.0", CultureInfo.InvariantCulture) & "%")
                        i += 1
                    Next
                    t.AddTotal("", "Total", d.BestSellers.Sum(Function(b) b.Qty), "", d.BestSellers.Sum(Function(b) b.Amount), "")

                Case "cashier"
                    t.Title = "Sales by cashier"
                    t.Headers = {"CASHIER", "RECEIPTS", "NET SALES", "AVG PER RECEIPT", "VOIDS", "VOIDED", "SHARE OF NET"}
                    t.RightAlign.UnionWith({1, 2, 3, 4, 5})
                    t.ShareCol = 6
                    Dim net = d.Cashiers.Sum(Function(c) c.Net)
                    For Each c In d.Cashiers
                        Dim share = If(net = 0D, 0D, c.Net / net)
                        t.AddRow(Nothing, CSng(share), c.Name, c.Receipts, c.Net, If(c.Receipts = 0, 0D, PricingService.Money(c.Net / c.Receipts)),
                                 c.VoidCount, c.VoidTotal, (share * 100D).ToString("0.0", CultureInfo.InvariantCulture) & "%")
                    Next
                    t.AddTotal("Total", d.Cashiers.Sum(Function(c) c.Receipts), net, "", d.Cashiers.Sum(Function(c) c.VoidCount), d.Cashiers.Sum(Function(c) c.VoidTotal), "")

                Case "payment"
                    t.Title = "Sales by payment method"
                    t.Headers = {"METHOD", "RECEIPTS", "AMOUNT", "SHARE OF NET"}
                    t.RightAlign.UnionWith({1, 2})
                    t.ShareCol = 3
                    Dim net = d.Payments.Sum(Function(p) p.Amount)
                    For Each p In d.Payments
                        Dim share = If(net = 0D, 0D, p.Amount / net)
                        t.AddRow(Nothing, CSng(share), p.Method, p.Receipts, p.Amount, (share * 100D).ToString("0.0", CultureInfo.InvariantCulture) & "%")
                    Next
                    t.AddTotal("Total", d.Payments.Sum(Function(p) p.Receipts), net, "")

                Case "vat"
                    t.Title = "VAT & discount summary"
                    t.Headers = {"ITEM", "COUNT", "AMOUNT"}
                    t.RightAlign.UnionWith({1, 2})
                    t.AddRow(Nothing, -1, "Gross sales (VAT-inclusive, before discounts)", s.TransactionCount, s.GrossSales)
                    t.AddRow(Nothing, -1, "VATable sales", "", s.VatableSales)
                    t.AddRow(Nothing, -1, "VAT", "", s.TotalVat)
                    t.AddRow(Nothing, -1, "VAT-exempt sales", "", s.VatExemptSales)
                    t.AddRow(Nothing, -1, "Zero-rated sales", "", 0D)
                    t.AddRow(Nothing, -1, "Less VAT on senior / PWD sales", s.SeniorCount + s.PwdCount, s.LessVat)
                    t.AddRow(Nothing, -1, "Senior citizen discount (20%)", s.SeniorCount, s.SeniorAmount)
                    t.AddRow(Nothing, -1, "PWD discount (20%)", s.PwdCount, s.PwdAmount)
                    t.AddRow(Nothing, -1, "Manual discount", s.ManualCount, s.ManualAmount)
                    t.AddTotal("Total discounts", s.SeniorCount + s.PwdCount + s.ManualCount, s.TotalDiscounts)

                Case "voids"
                    t.Title = "Voids"
                    t.Headers = {"RECEIPT", "SOLD", "VOIDED", "CASHIER", "REASON", "NOTES", "APPROVED BY", "AMOUNT"}
                    t.RightAlign.Add(7)
                    For Each v In d.Voids
                        t.AddRow(Nothing, -1, v.ReceiptNo, v.SaleDate, v.VoidedAt, v.Cashier, v.Reason, v.Notes, v.ApprovedBy, v.Amount)
                    Next
                    If d.Voids.Count > 0 Then t.AddTotal($"{d.Voids.Count} void{If(d.Voids.Count = 1, "", "s")}", "", "", "", "", "", "", d.Voids.Sum(Function(v) v.Amount))

                Case "z"
                    t.Title = "Z readings (day closes)"
                    t.Headers = {"BUSINESS DATE", "CLOSED", "CLOSED BY", "RECEIPTS", "VOIDS", "NET SALES", "RECEIPT RANGE"}
                    t.RightAlign.UnionWith({3, 4, 5})
                    For Each z In d.DayCloses
                        t.AddRow(z.BusinessDate, -1, z.BusinessDate, z.ClosedAt, z.ClosedBy, z.TransactionCount, z.VoidCount, z.NetSales,
                                 If(z.FirstReceipt.Length = 0, "—", z.FirstReceipt & " – " & z.LastReceipt))
                    Next

                Case Else
                    t.Title = "Daily sales"
                    t.Headers = {"DATE", "RECEIPTS", "GROSS", "DISCOUNTS", "VAT", "NET SALES", "VOIDS", "DAY"}
                    t.RightAlign.UnionWith({1, 2, 3, 4, 5, 6})
                    For Each r In d.Daily
                        t.AddRow(r.Day, -1, r.Day, r.Receipts, r.Gross, r.Discounts, r.Vat, r.Net,
                                 If(r.VoidCount = 0, "—", $"{r.VoidCount} · {PricingService.Peso(r.VoidTotal)}"), If(r.Closed, "Closed", "Open"))
                    Next
                    If d.Daily.Count > 0 Then
                        t.AddTotal("Total", d.Daily.Sum(Function(r) r.Receipts), d.Daily.Sum(Function(r) r.Gross), d.Daily.Sum(Function(r) r.Discounts),
                                   d.Daily.Sum(Function(r) r.Vat), d.Daily.Sum(Function(r) r.Net), d.Daily.Sum(Function(r) r.VoidCount).ToString(), "")
                    End If
            End Select
            Return t
        End Function

        Private Sub ShowTab()
            If _data Is Nothing Then Return
            Dim key = _tabs.SelectedKey
            _table = BuildTable(key)
            _grid.SuspendLayout()
            _grid.Rows.Clear()
            _grid.Columns.Clear()
            For i = 0 To _table.Headers.Length - 1
                Dim c As New DataGridViewTextBoxColumn() With {
                    .HeaderText = _table.Headers(i), .SortMode = DataGridViewColumnSortMode.NotSortable,
                    .FillWeight = If(i = _table.ShareCol, 18, If(_table.RightAlign.Contains(i), 12, 18))}
                If _table.RightAlign.Contains(i) Then
                    c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight
                    c.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight
                End If
                If key = "best" AndAlso i = 0 Then c.FillWeight = 5
                If key = "vat" AndAlso i = 0 Then c.FillWeight = 50
                _grid.Columns.Add(c)
            Next
            For r = 0 To _table.Rows.Count - 1
                Dim idx = _grid.Rows.Add(_table.Rows(r))
                If r = _table.TotalRow Then _grid.Rows(idx).DefaultCellStyle.Font = Theme.BodySemibold
            Next
            _grid.ResumeLayout()
            _grid.FitColumns()
            _grid.ClearSelection()

            Dim rng = Range()
            Dim openHint = If(key = "daily" OrElse key = "z", "  ·  double-click a day for its reading",
                              If(key = "best", "  ·  sales shown before discounts", ""))
            _caption.Text = $"{_table.Title} · {rng.Label}{openHint}"
            Dim dataRows = _table.Rows.Count - If(_table.TotalRow >= 0, 1, 0)
            If dataRows = 0 Then
                Select Case key
                    Case "voids" : ShowEmpty(ChrW(&HE73E), "No voids", "No sale was voided in this period.")
                    Case "z" : ShowEmpty(ChrW(&HE72E), "No Z readings", "Close day creates one Z reading per business date.")
                    Case "vat" : ShowGrid()
                    Case Else : ShowEmpty(ChrW(&HE9D2), "No sales in this period", "Pick another date range above.")
                End Select
            Else
                ShowGrid()
            End If
            _export.Enabled = dataRows > 0 OrElse key = "vat"
        End Sub

        Private Sub ShowGrid()
            _empty.Visible = False
            _grid.Visible = True
        End Sub

        Private Sub ShowEmpty(glyph As String, title As String, line As String)
            _empty.SetContent(glyph, title, line)
            _grid.Visible = False
            _empty.Visible = True
            _empty.BringToFront()
        End Sub

        Private Sub OnCellPainting(sender As Object, e As DataGridViewCellPaintingEventArgs)
            If _table Is Nothing OrElse e.RowIndex < 0 OrElse e.RowIndex >= _table.Rows.Count Then Return
            _grid.PaintRowBackground(e)
            Dim g = e.Graphics
            Theme.HighQuality(g)
            Dim cell = e.CellBounds
            Dim x = cell.X + Theme.Dpi(12)
            Dim cw = cell.Width - Theme.Dpi(24)
            Dim text = _table.Rows(e.RowIndex)(e.ColumnIndex)
            Dim isTotal = e.RowIndex = _table.TotalRow
            Dim flags = TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or
                        TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding

            If e.ColumnIndex = _table.ShareCol AndAlso _table.Shares(e.RowIndex) >= 0 Then
                ' Meter: lighter track of the same hue, jade fill (one series, no legend needed).
                Dim labelW = Theme.Dpi(48)
                Dim barW = Math.Max(Theme.Dpi(20), cw - labelW - Theme.Dpi(8))
                Dim y = cell.Y + (cell.Height - Theme.Dpi(6)) / 2.0F
                Using path = Theme.RoundedRect(New RectangleF(x, y, barW, Theme.Dpi(6)), Theme.Dpi(3)), b As New SolidBrush(Theme.JadeSoft)
                    g.FillPath(b, path)
                End Using
                Dim fw = barW * Math.Min(1.0F, _table.Shares(e.RowIndex))
                If fw > 0.5F Then
                    Using path = Theme.RoundedRect(New RectangleF(x, y, Math.Max(Theme.Dpi(6), fw), Theme.Dpi(6)), Theme.Dpi(3)), b As New SolidBrush(Theme.Jade)
                        g.FillPath(b, path)
                    End Using
                End If
                TextRenderer.DrawText(g, text, Theme.Caption, New Rectangle(x + barW + Theme.Dpi(8), cell.Y, labelW, cell.Height), Theme.TextPrimary,
                    flags Or TextFormatFlags.Right)
            Else
                Dim f = If(isTotal, Theme.BodySemibold, Theme.Body)
                Dim fg = If(text = "—" OrElse (_tabs.SelectedKey = "best" AndAlso e.ColumnIndex = 0), Theme.TextMuted, Theme.TextPrimary)
                If _table.RightAlign.Contains(e.ColumnIndex) Then flags = flags Or TextFormatFlags.Right
                TextRenderer.DrawText(g, text, f, New Rectangle(x, cell.Y, cw, cell.Height), fg, flags)
            End If
            e.Handled = True
        End Sub

        ' ---- Actions -----------------------------------------------------------
        Private Function MainWindow() As MainForm
            Return TryCast(FindForm(), MainForm)
        End Function

        Private Sub Toast(message As String, Optional kind As ToastKind = ToastKind.Success)
            MainWindow()?.ShowToast(message, kind)
        End Sub

        Private Shared Function LoadSettings() As IDictionary(Of String, String)
            Try
                Return SettingsRepo.GetAll()
            Catch
                Return New Dictionary(Of String, String)
            End Try
        End Function

        Private Sub OpenReading(day As DateTime)
            Dim x As DayReading
            Try
                x = ReportRepo.Reading(day)
            Catch ex As Exception
                Toast(Db.FriendlyMessage(ex), ToastKind.Error)
                Return
            End Try
            Using dlg As New ReceiptPreviewDialog(x, LoadSettings(), x.IsClosed)
                dlg.ShowModal(FindForm())
                If dlg.Printed Then Toast(If(x.IsClosed, "Z reading printed", "X reading printed"))
            End Using
        End Sub

        Private Sub ShowXReading(sender As Object, e As EventArgs)
            ' One-day range: that day. Otherwise today.
            Dim r = Range()
            OpenReading(If((r.To - r.From).TotalDays <= 1, r.From, DateTime.Today))
        End Sub

        Private Sub OnRowOpen(sender As Object, e As DataGridViewCellEventArgs)
            If _table Is Nothing OrElse e.RowIndex < 0 OrElse e.RowIndex >= _table.Tags.Count Then Return
            If TypeOf _table.Tags(e.RowIndex) Is DateTime Then OpenReading(DirectCast(_table.Tags(e.RowIndex), DateTime))
        End Sub

        Private Async Sub CloseDay(sender As Object, e As EventArgs)
            Dim days As List(Of DateTime)
            Try
                days = ReportRepo.OpenDays()
            Catch ex As Exception
                Toast(Db.FriendlyMessage(ex), ToastKind.Error)
                Return
            End Try
            If days.Count = 0 Then
                Toast("Every day is already closed.", ToastKind.Info)
                Return
            End If
            Dim result As DayCloseResult
            Using dlg As New CloseDayDialog(days)
                If dlg.ShowModal(FindForm()) <> DialogResult.OK Then Return
                result = dlg.Result
            End Using
            Dim x = result.Reading
            Toast($"{x.BusinessDate:MMM d} closed · Z reading saved")
            Await ReloadAsync()
            Using dlg As New ReceiptPreviewDialog(x, LoadSettings(), True)
                dlg.ShowModal(FindForm())
            End Using
        End Sub

        Private Sub ExportCsv(sender As Object, e As EventArgs)
            If _table Is Nothing Then Return
            Dim r = Range()
            Dim slug = _table.Title.ToLowerInvariant().Replace(" & ", "-").Replace(" ", "-").Replace("(", "").Replace(")", "")
            Dim name = $"asiatic-food-{slug}-{r.From:yyyy-MM-dd}-to-{r.To.AddDays(-1):yyyy-MM-dd}.csv"
            Using dlg As New SaveFileDialog() With {.Title = "Export report", .Filter = "CSV file (*.csv)|*.csv", .FileName = name, .OverwritePrompt = True}
                If dlg.ShowDialog(FindForm()) <> DialogResult.OK Then Return
                Try
                    CsvExporter.Write(dlg.FileName, _table.Headers, _table.Raw)
                    Toast($"Saved {IO.Path.GetFileName(dlg.FileName)}")
                Catch ex As Exception
                    Toast("Couldn't save the file. Is it open in another program?", ToastKind.Error)
                End Try
            End Using
        End Sub

        Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
            If keyData = (Keys.Control Or Keys.E) Then
                If _export.Enabled Then ExportCsv(Nothing, EventArgs.Empty)
                Return True
            End If
            Return MyBase.ProcessCmdKey(msg, keyData)
        End Function

        ' =======================================================================
        ''' <summary>Range totals in five cells, plus the day's open / closed status for one-day ranges.</summary>
        Private NotInheritable Class SummaryCard
            Inherits Control

            Private _s As DayReading
            Private _label As String = ""
            Private _day As DayReading

            Public Sub New()
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                SetStyle(ControlStyles.Selectable, False)
                BackColor = Theme.Surface
            End Sub

            Public Sub SetData(s As DayReading, label As String, day As DayReading)
                _s = s : _label = label : _day = day
                Invalidate()
            End Sub

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g = e.Graphics
                g.Clear(Theme.BackOf(Me))
                Theme.HighQuality(g)
                Using path = Theme.RoundedRect(New RectangleF(0.5F, 0.5F, Width - 1.0F, Height - 1.0F), Theme.Dpi(Theme.CardRadius)),
                      b As New SolidBrush(Theme.Surface), p As New Pen(Theme.Border)
                    g.FillPath(b, path)
                    g.DrawPath(p, path)
                End Using
                If _s Is Nothing Then Return
                Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix
                Dim cells = {
                    ("Net sales", PricingService.Peso(_s.NetSales), $"Gross {PricingService.Peso(_s.GrossSales)}"),
                    ("Receipts", _s.TransactionCount.ToString("#,##0"), If(_s.TransactionCount = 0, "—", $"Avg {PricingService.Peso(PricingService.Money(_s.NetSales / _s.TransactionCount))}")),
                    ("Discounts", PricingService.Peso(_s.TotalDiscounts), If(_s.LessVat > 0D, $"+ VAT removed {PricingService.Peso(_s.LessVat)}", $"{_s.SeniorCount + _s.PwdCount + _s.ManualCount} receipts")),
                    ("VAT", PricingService.Peso(_s.TotalVat), $"VATable {PricingService.Peso(_s.VatableSales)}"),
                    ("Voids", _s.VoidCount.ToString(), PricingService.Peso(_s.VoidTotal))}
                Dim pad = Theme.Dpi(20)
                Dim statusW = If(_day IsNot Nothing, Theme.Dpi(230), 0)
                Dim cw = (Width - pad * 2 - statusW) \ cells.Length
                For i = 0 To cells.Length - 1
                    Dim x = pad + i * cw
                    If i > 0 Then
                        Using p As New Pen(Theme.Border)
                            g.DrawLine(p, x - Theme.Dpi(12), Theme.Dpi(22), x - Theme.Dpi(12), Height - Theme.Dpi(22))
                        End Using
                    End If
                    TextRenderer.DrawText(g, cells(i).Item1, Theme.CaptionSemibold, New Rectangle(x, Theme.Dpi(18), cw - Theme.Dpi(20), Theme.Dpi(18)), Theme.TextMuted, flags)
                    Using f As New Font(Theme.FontNameSemibold, 16.0F)
                        TextRenderer.DrawText(g, cells(i).Item2, f, New Rectangle(x, Theme.Dpi(38), cw - Theme.Dpi(20), Theme.Dpi(32)),
                            If(i = 4 AndAlso _s.VoidCount > 0, Theme.DangerFg, Theme.TextPrimary), flags)
                    End Using
                    TextRenderer.DrawText(g, cells(i).Item3, Theme.Caption, New Rectangle(x, Theme.Dpi(72), cw - Theme.Dpi(20), Theme.Dpi(18)), Theme.TextMuted, flags)
                Next

                If _day IsNot Nothing Then
                    Dim box As New RectangleF(Width - pad - statusW, Theme.Dpi(16), statusW, Height - Theme.Dpi(32))
                    Dim closed = _day.IsClosed
                    Using path = Theme.RoundedRect(box, Theme.Dpi(12)), b As New SolidBrush(If(closed, Theme.Tint, Theme.JadeSoft))
                        g.FillPath(b, path)
                    End Using
                    Dim fg = If(closed, Theme.Primary, Theme.Jade)
                    TextRenderer.DrawText(g, If(closed, ChrW(&HE72E), ChrW(&HE785)), Theme.IconFont(14.0F),
                        New Rectangle(CInt(box.X) + Theme.Dpi(14), CInt(box.Y), Theme.Dpi(26), CInt(box.Height)), fg,
                        TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                    Dim tx = CInt(box.X) + Theme.Dpi(48), tw = CInt(box.Width) - Theme.Dpi(60)
                    TextRenderer.DrawText(g, If(closed, "Day closed", "Day open"), Theme.BodySemibold, New Rectangle(tx, CInt(box.Y) + Theme.Dpi(14), tw, Theme.Dpi(20)), fg, flags)
                    TextRenderer.DrawText(g, If(closed, $"{_day.ClosedAt:h:mm tt} · {_day.ClosedBy}", "Not closed yet (no Z reading)"), Theme.Caption,
                        New Rectangle(tx, CInt(box.Y) + Theme.Dpi(36), tw, Theme.Dpi(18)), Theme.TextMuted, flags)
                    TextRenderer.DrawText(g, If(closed, "No more sales or voids", "Sales and voids allowed"), Theme.Caption,
                        New Rectangle(tx, CInt(box.Y) + Theme.Dpi(54), tw, Theme.Dpi(18)), Theme.TextMuted, flags)
                End If
            End Sub
        End Class

    End Class

End Namespace
