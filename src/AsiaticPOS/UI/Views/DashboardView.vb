Imports System.Drawing.Drawing2D
Imports System.Globalization
Imports System.Threading.Tasks
Imports AsiaticPOS.Data
Imports AsiaticPOS.Models
Imports AsiaticPOS.Services
Imports AsiaticPOS.UI.Forms
Imports AsiaticPOS.UI.Theming

Namespace UI.Views

    ''' <summary>
    ''' Dashboard (admin, plan.md screen 3 / Phase 8):
    '''   greeting + "New sale" (the one primary action) + refresh
    '''   KPI cards: Today, This week, This month, Transactions - each a stat tile
    '''     (label, value, change vs a named period with an arrow, 12-point trend
    '''     where only the current period wears the jade accent; hover a bar for its number)
    '''   Recent transactions (click to open Sales) and the low-stock alert
    '''     (meter per product; click to open Products).
    ''' Net sales = completed sales; voided sales are left out. Weeks start on Monday.
    ''' Refreshes when opened and every minute while visible.
    ''' </summary>
    Public Class DashboardView
        Inherits UserControl
        Implements IPageView

        Private ReadOnly _greeting As New GreetingStrip()
        Private ReadOnly _refresh As New IconButton(ChrW(&HE72C), "Refresh")
        Private ReadOnly _newSale As New RoundedButton("New sale", ButtonKind.Primary) With {.Glyph = ChrW(&HE7BF)}
        Private ReadOnly _today As New KpiCard()
        Private ReadOnly _week As New KpiCard()
        Private ReadOnly _month As New KpiCard()
        Private ReadOnly _count As New KpiCard()
        Private ReadOnly _recentCard As New Card() With {.Padding = New Padding(0)}
        Private ReadOnly _recentHeader As New CardHeader("Recent transactions")
        Private ReadOnly _viewAll As New RoundedButton("View all", ButtonKind.Secondary) With {.Glyph = ChrW(&HE8A5)}
        Private ReadOnly _recent As New RecentList()
        Private ReadOnly _recentEmpty As New EmptyState()
        Private ReadOnly _stockCard As New Card() With {.Padding = New Padding(0)}
        Private ReadOnly _stockHeader As New CardHeader("Low stock")
        Private ReadOnly _openProducts As New RoundedButton("Products", ButtonKind.Secondary) With {.Glyph = ChrW(&HE719)}
        Private ReadOnly _stock As New StockList()
        Private ReadOnly _stockEmpty As New EmptyState()
        Private ReadOnly _timer As New Timer() With {.Interval = 60000}

        Private _loading As Boolean
        Private _firstLoad As Boolean = True

        Public Sub New()
            AutoScaleMode = AutoScaleMode.None
            BackColor = Theme.Canvas
            DoubleBuffered = True

            _newSale.Height = Theme.Dpi(44)
            _newSale.Width = _newSale.PreferredWidth() + Theme.Dpi(12)
            For Each b In {_viewAll, _openProducts}
                b.Height = Theme.Dpi(40)
                b.MinimumSize = New Size(0, Theme.Dpi(40))
                b.Width = b.PreferredWidth()
            Next
            _recentEmpty.SetContent(ChrW(&HE7BF), "No sales yet", "Paid sales show up here right away.", "New sale", ButtonKind.Secondary, ChrW(&HE7BF))
            _stockEmpty.SetContent(ChrW(&HE73E), "All stocked up", "No product is at or below its low-stock level.")
            _recentEmpty.Visible = False
            _stockEmpty.Visible = False

            _recentCard.Controls.AddRange(New Control() {_recentHeader, _viewAll, _recentEmpty, _recent})
            _stockCard.Controls.AddRange(New Control() {_stockHeader, _openProducts, _stockEmpty, _stock})
            Controls.AddRange(New Control() {_greeting, _refresh, _newSale, _today, _week, _month, _count, _recentCard, _stockCard})

            AddHandler _newSale.Click, Sub() Go(Screens.Pos)
            AddHandler _recentEmpty.ActionClick, Sub() Go(Screens.Pos)
            AddHandler _viewAll.Click, Sub() Go(Screens.Sales)
            AddHandler _recent.RowClicked, Sub() Go(Screens.Sales)
            AddHandler _openProducts.Click, Sub() Go(Screens.Products)
            AddHandler _stock.RowClicked, Sub() Go(Screens.Products)
            AddHandler _refresh.Click, Sub()
                                           Dim t = ReloadAsync()
                                       End Sub
            AddHandler _timer.Tick, Sub()
                                        If Visible AndAlso Not IsDisposed Then
                                            Dim t = ReloadAsync()
                                        End If
                                    End Sub
        End Sub

        Private Sub Go(key As String)
            TryCast(FindForm(), MainForm)?.ShowView(key)
        End Sub

        ' ---- Layout ------------------------------------------------------------
        Protected Overrides Sub OnLayout(e As LayoutEventArgs)
            MyBase.OnLayout(e)
            If _stockCard Is Nothing OrElse _count Is Nothing Then Return
            Dim w = ClientSize.Width, h = ClientSize.Height
            Dim gap = Theme.Dpi(20)

            _newSale.Location = New Point(w - _newSale.Width, Theme.Dpi(4))
            _refresh.Location = New Point(_newSale.Left - Theme.Dpi(10) - _refresh.Width, _newSale.Top + (_newSale.Height - _refresh.Height) \ 2)
            _greeting.SetBounds(0, 0, Math.Max(0, _refresh.Left - gap), Theme.Dpi(52))

            Dim top = Theme.Dpi(68)
            Dim kpiH = Theme.Dpi(176)
            Dim kw = (w - gap * 3) \ 4
            Dim cards = {_today, _week, _month, _count}
            For i = 0 To 3
                cards(i).SetBounds(i * (kw + gap), top, If(i = 3, w - 3 * (kw + gap), kw), kpiH)
            Next

            Dim bottomTop = top + kpiH + gap
            Dim bottomH = Math.Max(Theme.Dpi(200), h - bottomTop)
            Dim stockW = Math.Max(Theme.Dpi(300), (w - gap) * 38 \ 100)
            _recentCard.SetBounds(0, bottomTop, w - stockW - gap, bottomH)
            _stockCard.SetBounds(w - stockW, bottomTop, stockW, bottomH)

            LayoutCard(_recentCard, _recentHeader, _viewAll, _recent, _recentEmpty)
            LayoutCard(_stockCard, _stockHeader, _openProducts, _stock, _stockEmpty)
        End Sub

        Private Shared Sub LayoutCard(card As Card, header As Control, button As Control, list As Control, empty As Control)
            Dim cw = card.ClientSize.Width, ch = card.ClientSize.Height
            Dim pad = Theme.Dpi(18)
            button.Location = New Point(cw - pad - button.Width, Theme.Dpi(14))
            header.SetBounds(pad, Theme.Dpi(6), Math.Max(0, button.Left - pad - Theme.Dpi(10)), Theme.Dpi(52))
            list.SetBounds(Theme.Dpi(8), Theme.Dpi(60), cw - Theme.Dpi(16), ch - Theme.Dpi(60) - Theme.Dpi(10))
            empty.Bounds = list.Bounds
        End Sub

        ' ---- Data --------------------------------------------------------------
        Public Sub OnNavigatedTo() Implements IPageView.OnNavigatedTo
            Dim t = ReloadAsync()
            _timer.Start()
        End Sub

        Protected Overrides Sub OnVisibleChanged(e As EventArgs)
            MyBase.OnVisibleChanged(e)
            If Not Visible Then _timer.Stop()
        End Sub

        Private Async Function ReloadAsync() As Task
            If _loading Then Return
            _loading = True
            _refresh.Enabled = False
            Dim data As DashboardData = Nothing
            Dim problem = ""
            Try
                data = Await Task.Run(Function() DashboardRepo.Load())
            Catch ex As Exception
                problem = Db.FriendlyMessage(ex)
            Finally
                _loading = False
            End Try
            If IsDisposed Then Return
            _refresh.Enabled = True
            If data Is Nothing Then
                TryCast(FindForm(), MainForm)?.ShowToast(problem, ToastKind.Error)
                Return
            End If
            Apply(data)
            _firstLoad = False
        End Function

        Private Sub Apply(d As DashboardData)
            Dim today = d.Today
            Dim inv = CultureInfo.InvariantCulture
            Dim animate = _firstLoad

            ' Greeting
            Dim user = Session.CurrentUser
            Dim t0 = d.Day(today)
            _greeting.SetText(Greeting(DateTime.Now.Hour) & ", " & If(user?.FirstName, "there"),
                              If(t0.Count = 0, "No sales yet today. Ready when you are.",
                                 $"{t0.Count} sale{If(t0.Count = 1, "", "s")} so far today" &
                                 If(d.HeldCount > 0, $" · {d.HeldCount} order{If(d.HeldCount = 1, "", "s")} on hold", "") & "."))

            ' Today: 12 days, today accented.
            Dim yest = d.Day(today.AddDays(-1))
            Dim dayBars As New List(Of (Decimal, String))
            For i = 11 To 0 Step -1
                Dim day = today.AddDays(-i)
                Dim v = d.Day(day)
                dayBars.Add((v.Total, $"{day.ToString("ddd, MMM d", inv)}: {PricingService.Peso(v.Total)} · {v.Count} sale{If(v.Count = 1, "", "s")}"))
            Next
            _today.SetData("Today", t0.Total, True, t0.Total, yest.Total, "vs yesterday",
                           $"{t0.Count} receipt{If(t0.Count = 1, "", "s")}", dayBars, animate)

            ' This week (Monday start), vs the same days last week; 12 weeks.
            Dim weekStart = today.AddDays(-((CInt(today.DayOfWeek) + 6) Mod 7))
            Dim wk = d.Range(weekStart, today)
            Dim lastWk = d.Range(weekStart.AddDays(-7), today.AddDays(-7))
            Dim weekBars As New List(Of (Decimal, String))
            For i = 11 To 0 Step -1
                Dim ws = weekStart.AddDays(-7 * i)
                Dim we = If(i = 0, today, ws.AddDays(6))
                Dim v = d.Range(ws, we)
                weekBars.Add((v.Total, $"Week of {ws.ToString("MMM d", inv)}: {PricingService.Peso(v.Total)}"))
            Next
            _week.SetData("This week", wk.Total, True, wk.Total, lastWk.Total, "vs same days last week",
                          $"{weekStart.ToString("ddd, MMM d", inv)} – today", weekBars, animate)

            ' This month, vs the same days last month; 12 months.
            Dim monthStart = New DateTime(today.Year, today.Month, 1)
            Dim mo = d.Range(monthStart, today)
            Dim prevStart = monthStart.AddMonths(-1)
            Dim prevEnd = prevStart.AddDays(Math.Min(today.Day, DateTime.DaysInMonth(prevStart.Year, prevStart.Month)) - 1)
            Dim lastMo = d.Range(prevStart, prevEnd)
            Dim monthBars As New List(Of (Decimal, String))
            For i = 11 To 0 Step -1
                Dim ms = monthStart.AddMonths(-i)
                Dim me2 = If(i = 0, today, ms.AddMonths(1).AddDays(-1))
                Dim v = d.Range(ms, me2)
                monthBars.Add((v.Total, $"{ms.ToString("MMMM yyyy", inv)}: {PricingService.Peso(v.Total)}"))
            Next
            _month.SetData("This month", mo.Total, True, mo.Total, lastMo.Total, "vs same days last month",
                           $"{monthStart.ToString("MMMM d", inv)} – {today.Day}", monthBars, animate)

            ' Transactions today, vs yesterday; 12 days of counts.
            Dim countBars As New List(Of (Decimal, String))
            For i = 11 To 0 Step -1
                Dim day = today.AddDays(-i)
                Dim v = d.Day(day)
                countBars.Add((v.Count, $"{day.ToString("ddd, MMM d", inv)}: {v.Count} transaction{If(v.Count = 1, "", "s")}"))
            Next
            Dim avg = If(t0.Count = 0, 0D, PricingService.Money(t0.Total / t0.Count))
            Dim countSub = If(t0.Count = 0, "No receipts yet", $"Avg {PricingService.Peso(avg)} per receipt")
            If d.VoidsToday > 0 Then countSub &= $" · {d.VoidsToday} voided"
            _count.SetData("Transactions", t0.Count, False, t0.Count, yest.Count, "vs yesterday", countSub, countBars, animate)

            ' Recent + low stock
            _recent.SetItems(d.Recent)
            _recentEmpty.Visible = d.Recent.Count = 0
            _recent.Visible = d.Recent.Count > 0
            _recentHeader.SetSub(If(d.Recent.Count = 0, "", "Latest receipts, newest first"))

            _stock.SetItems(d.LowStock)
            _stockEmpty.Visible = d.LowStock.Count = 0
            _stock.Visible = d.LowStock.Count > 0
            Dim outCount = d.LowStock.Where(Function(p) p.Stock = StockState.Out).Count()
            Dim lowCount = d.LowStock.Count - outCount
            Dim parts As New List(Of String)
            If outCount > 0 Then parts.Add($"{outCount} out of stock")
            If lowCount > 0 Then parts.Add($"{lowCount} running low")
            _stockHeader.SetSub(If(parts.Count = 0, "Everything is above its alert level", String.Join(" · ", parts)))
            _stockHeader.SetAlert(outCount > 0 OrElse lowCount > 0, outCount > 0)
        End Sub

        Private Shared Function Greeting(hour As Integer) As String
            If hour < 12 Then Return "Good morning"
            If hour < 18 Then Return "Good afternoon"
            Return "Good evening"
        End Function

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _timer.Dispose()
            MyBase.Dispose(disposing)
        End Sub

        ' =======================================================================
        ''' <summary>"Good afternoon, Store" and a one-line status under it.</summary>
        Private NotInheritable Class GreetingStrip
            Inherits Control

            Private _title As String = ""
            Private _line As String = ""

            Public Sub New()
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                SetStyle(ControlStyles.Selectable, False)
                BackColor = Theme.Canvas
            End Sub

            Public Sub SetText(title As String, line As String)
                _title = title : _line = line
                Invalidate()
            End Sub

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g = e.Graphics
                g.Clear(BackColor)
                Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix
                Using f As New Font(Theme.FontNameSemibold, 14.0F)
                    TextRenderer.DrawText(g, _title, f, New Rectangle(0, Theme.Dpi(2), Width, Theme.Dpi(28)), Theme.TextPrimary, flags)
                End Using
                TextRenderer.DrawText(g, _line, Theme.Body, New Rectangle(0, Theme.Dpi(30), Width, Theme.Dpi(20)), Theme.TextMuted, flags)
            End Sub
        End Class

        ''' <summary>Card title, a muted line and an optional status dot.</summary>
        Private NotInheritable Class CardHeader
            Inherits Control

            Private ReadOnly _title As String
            Private _sub As String = ""
            Private _alert, _danger As Boolean

            Public Sub New(title As String)
                _title = title
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                SetStyle(ControlStyles.Selectable, False)
                BackColor = Theme.Surface
            End Sub

            Public Sub SetSub(text As String)
                _sub = text
                Invalidate()
            End Sub

            Public Sub SetAlert(alert As Boolean, danger As Boolean)
                _alert = alert : _danger = danger
                Invalidate()
            End Sub

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g = e.Graphics
                g.Clear(BackColor)
                Theme.HighQuality(g)
                Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix
                Dim x = 0
                If _alert Then
                    ' Status = icon + label, never color alone.
                    Dim fg = If(_danger, Theme.DangerFg, Theme.WarningFg)
                    TextRenderer.DrawText(g, ChrW(&HE7BA), Theme.IconFont(11.0F), New Rectangle(0, Theme.Dpi(10), Theme.Dpi(20), Theme.Dpi(22)), fg,
                        TextFormatFlags.NoPadding Or TextFormatFlags.VerticalCenter)
                    x = Theme.Dpi(26)
                End If
                TextRenderer.DrawText(g, _title, Theme.SectionTitle, New Rectangle(x, Theme.Dpi(10), Width - x, Theme.Dpi(22)), Theme.TextPrimary, flags)
                TextRenderer.DrawText(g, _sub, Theme.Caption, New Rectangle(0, Theme.Dpi(33), Width, Theme.Dpi(18)),
                    If(_alert, If(_danger, Theme.DangerFg, Theme.WarningFg), Theme.TextMuted), flags)
            End Sub
        End Class

        ''' <summary>
        ''' Stat tile: label, value (counts up on first show), change vs a named
        ''' period (arrow + percent, green up / red down), a muted line, and a
        ''' 12-bar trend - past periods in a muted tone, the current one in jade.
        ''' Bars have 4px rounded tops on a hairline baseline and a 2px gap;
        ''' hovering a bar shows its period and value.
        ''' </summary>
        Private NotInheritable Class KpiCard
            Inherits Control

            Private _label As String = ""
            Private _value As Decimal
            Private _shown As Decimal
            Private _money As Boolean
            Private _cur, _prev As Decimal
            Private _compare As String = ""
            Private _sub As String = ""
            Private _bars As New List(Of (Value As Decimal, Tip As String))
            Private _hover As Integer = -1
            Private ReadOnly _tip As New ToolTip() With {.InitialDelay = 0, .ReshowDelay = 0}
            Private ReadOnly _anim As New Timer() With {.Interval = 15}
            Private ReadOnly _clock As New Stopwatch()

            Public Sub New()
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                SetStyle(ControlStyles.Selectable, False)
                BackColor = Theme.Surface
                AddHandler _anim.Tick, Sub()
                                           Dim t = Math.Min(1.0F, _clock.ElapsedMilliseconds / 650.0F)
                                           _shown = _value * CDec(Theme.EaseOut(t))
                                           If t >= 1.0F Then _shown = _value : _anim.Stop()
                                           Invalidate()
                                       End Sub
            End Sub

            Public Sub SetData(label As String, value As Decimal, money As Boolean, cur As Decimal, prev As Decimal,
                               compare As String, subline As String, bars As List(Of (Decimal, String)), animate As Boolean)
                _label = label : _value = value : _money = money : _cur = cur : _prev = prev
                _compare = compare : _sub = subline
                _bars = bars.Select(Function(b) (b.Item1, b.Item2)).ToList()
                If animate AndAlso value <> 0D Then
                    _shown = 0D
                    _clock.Restart()
                    _anim.Start()
                Else
                    _shown = value
                End If
                Invalidate()
            End Sub

            Private Function ValueText(v As Decimal) As String
                Return If(_money, PricingService.Peso(PricingService.Money(v)), Decimal.Round(v).ToString("#,##0", CultureInfo.InvariantCulture))
            End Function

            Private Function TrendRect() As Rectangle
                Dim pad = Theme.Dpi(18)
                Dim w = Math.Min(Theme.Dpi(132), (Width - pad * 2) \ 2)
                Return New Rectangle(Width - pad - w, Theme.Dpi(20), w, Theme.Dpi(44))
            End Function

            Private Function BarRect(i As Integer, tr As Rectangle, max As Decimal) As RectangleF
                Dim gap = Theme.Dpi(2)
                Dim n = Math.Max(1, _bars.Count)
                Dim bw = (tr.Width - gap * (n - 1)) / CSng(n)
                Dim v = _bars(i).Value
                Dim h = If(max <= 0D OrElse v <= 0D, 0.0F, Math.Max(Theme.Dpi(3), CSng(v / max) * tr.Height))
                Return New RectangleF(tr.X + i * (bw + gap), tr.Bottom - h, bw, h)
            End Function

            Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
                MyBase.OnMouseMove(e)
                Dim tr = TrendRect()
                Dim idx = -1
                If _bars.Count > 0 AndAlso e.X >= tr.X AndAlso e.X < tr.Right AndAlso e.Y >= tr.Y - Theme.Dpi(6) AndAlso e.Y <= tr.Bottom + Theme.Dpi(6) Then
                    idx = Math.Min(_bars.Count - 1, CInt(Math.Floor((e.X - tr.X) / (tr.Width / CDbl(_bars.Count)))))
                End If
                If idx <> _hover Then
                    _hover = idx
                    Invalidate()
                    If idx >= 0 Then
                        _tip.Show(_bars(idx).Tip, Me, e.X + Theme.Dpi(12), tr.Bottom + Theme.Dpi(8))
                    Else
                        _tip.Hide(Me)
                    End If
                End If
            End Sub

            Protected Overrides Sub OnMouseLeave(e As EventArgs)
                MyBase.OnMouseLeave(e)
                _hover = -1
                _tip.Hide(Me)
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

                Dim pad = Theme.Dpi(18)
                Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix
                Dim tr = TrendRect()
                TextRenderer.DrawText(g, _label, Theme.BodySemibold, New Rectangle(pad, Theme.Dpi(20), tr.X - pad - Theme.Dpi(8), Theme.Dpi(20)), Theme.TextMuted, flags)

                ' Trend bars: baseline hairline, muted past, jade current.
                Using p As New Pen(Theme.Border)
                    g.DrawLine(p, tr.X, tr.Bottom + 0.5F, tr.Right, tr.Bottom + 0.5F)
                End Using
                If _bars.Count > 0 Then
                    Dim max = _bars.Max(Function(b) b.Value)
                    Dim past = Theme.Mix(Theme.Border, Theme.TextMuted, 0.3F)
                    For i = 0 To _bars.Count - 1
                        Dim r = BarRect(i, tr, max)
                        If r.Height <= 0 Then Continue For
                        Dim isCurrent = i = _bars.Count - 1
                        Dim c = If(isCurrent, Theme.Jade, past)
                        If i = _hover Then c = If(isCurrent, Theme.Mix(Theme.Jade, Theme.TextPrimary, 0.25F), Theme.Mix(past, Theme.TextMuted, 0.6F))
                        Using path = TopRounded(r, Math.Min(Theme.Dpi(4), r.Width / 2)), b As New SolidBrush(c)
                            g.FillPath(b, path)
                        End Using
                    Next
                End If

                ' Value
                Using f As New Font(Theme.FontNameSemibold, 22.0F)
                    TextRenderer.DrawText(g, ValueText(_shown), f, New Rectangle(pad, Theme.Dpi(72), Width - pad * 2, Theme.Dpi(42)), Theme.TextPrimary, flags)
                End Using

                ' Change vs the named period (icon + text + color, never color alone).
                Dim y = Theme.Dpi(118)
                If _prev > 0D Then
                    Dim pct = (_cur - _prev) / _prev * 100D
                    Dim up = pct >= 0D
                    Dim flat = Math.Abs(pct) < 0.5D
                    Dim fg = If(flat, Theme.TextMuted, If(up, Theme.SuccessFg, Theme.DangerFg))
                    Dim bg = If(flat, Theme.Canvas, If(up, Theme.SuccessBg, Theme.DangerBg))
                    Dim arrow = If(flat, ChrW(&H2192), If(up, ChrW(&H25B2), ChrW(&H25BC)))
                    Dim text = $"{arrow} {Math.Abs(pct):0}%"
                    Dim tw = TextRenderer.MeasureText(g, text, Theme.CaptionSemibold, Size, flags).Width + Theme.Dpi(16)
                    Using path = Theme.RoundedRect(New RectangleF(pad, y, tw, Theme.Dpi(22)), Theme.Dpi(11)), b As New SolidBrush(bg)
                        g.FillPath(b, path)
                    End Using
                    TextRenderer.DrawText(g, text, Theme.CaptionSemibold, New Rectangle(pad, y, tw, Theme.Dpi(22)), fg,
                        flags Or TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
                    TextRenderer.DrawText(g, _compare, Theme.Caption, New Rectangle(pad + tw + Theme.Dpi(8), y, Width - pad * 2 - tw - Theme.Dpi(8), Theme.Dpi(22)),
                        Theme.TextMuted, flags Or TextFormatFlags.VerticalCenter)
                Else
                    Dim prevWord = _compare.Replace("vs ", "")
                    TextRenderer.DrawText(g, If(_cur > 0D, $"No sales {prevWord} to compare", $"Nothing {prevWord} either"), Theme.Caption,
                        New Rectangle(pad, y, Width - pad * 2, Theme.Dpi(22)), Theme.TextMuted, flags Or TextFormatFlags.VerticalCenter)
                End If
                TextRenderer.DrawText(g, _sub, Theme.Caption, New Rectangle(pad, Height - Theme.Dpi(32), Width - pad * 2, Theme.Dpi(18)), Theme.TextMuted, flags)
            End Sub

            Private Shared Function TopRounded(r As RectangleF, radius As Single) As GraphicsPath
                Dim p As New GraphicsPath()
                Dim d = Math.Min(radius * 2, Math.Min(r.Width, r.Height * 2))
                If d < 1 Then
                    p.AddRectangle(r)
                    Return p
                End If
                p.AddArc(r.X, r.Y, d, d, 180, 90)
                p.AddArc(r.Right - d, r.Y, d, d, 270, 90)
                p.AddLine(r.Right, r.Y + d / 2, r.Right, r.Bottom)
                p.AddLine(r.Right, r.Bottom, r.X, r.Bottom)
                p.CloseFigure()
                Return p
            End Function

            Protected Overrides Sub Dispose(disposing As Boolean)
                If disposing Then
                    _anim.Dispose()
                    _tip.Dispose()
                End If
                MyBase.Dispose(disposing)
            End Sub
        End Class

        ''' <summary>Base for the two card lists: wheel scroll, no scrollbar, hover row, click.</summary>
        Private MustInherit Class RowList
            Inherits Control

            Protected _offset As Integer
            Protected _hover As Integer = -1
            Public Event RowClicked As EventHandler

            Protected Sub New()
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                SetStyle(ControlStyles.Selectable, False)
                BackColor = Theme.Surface
                Cursor = Cursors.Hand
            End Sub

            Protected MustOverride ReadOnly Property Count As Integer
            Protected MustOverride ReadOnly Property RowH As Integer
            Protected MustOverride Sub PaintRow(g As Graphics, i As Integer, r As Rectangle, hover As Boolean)

            Protected Function RowRect(i As Integer) As Rectangle
                Return New Rectangle(0, i * RowH - _offset, Width, RowH)
            End Function

            Protected Sub ResetScroll()
                _offset = 0
                _hover = -1
                Invalidate()
            End Sub

            Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
                MyBase.OnMouseMove(e)
                Dim i = (e.Y + _offset) \ RowH
                If i >= Count Then i = -1
                If i <> _hover Then _hover = i : Invalidate()
            End Sub

            Protected Overrides Sub OnMouseLeave(e As EventArgs)
                MyBase.OnMouseLeave(e)
                _hover = -1
                Invalidate()
            End Sub

            Protected Overrides Sub OnMouseEnter(e As EventArgs)
                MyBase.OnMouseEnter(e)
                Focus()
            End Sub

            Protected Overrides Sub OnMouseClick(e As MouseEventArgs)
                MyBase.OnMouseClick(e)
                If _hover >= 0 Then RaiseEvent RowClicked(Me, EventArgs.Empty)
            End Sub

            Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
                MyBase.OnMouseWheel(e)
                Dim max = Math.Max(0, Count * RowH - Height)
                _offset = Math.Max(0, Math.Min(max, _offset - Math.Sign(e.Delta) * RowH))
                Invalidate()
            End Sub

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g = e.Graphics
                g.Clear(BackColor)
                Theme.HighQuality(g)
                For i = 0 To Count - 1
                    Dim r = RowRect(i)
                    If r.Bottom < 0 OrElse r.Top > Height Then Continue For
                    If i = _hover Then
                        Using path = Theme.RoundedRect(New RectangleF(r.X, r.Y + 2, r.Width, r.Height - 4), Theme.Dpi(10)), b As New SolidBrush(Theme.Tint)
                            g.FillPath(b, path)
                        End Using
                    ElseIf i < Count - 1 Then
                        Using p As New Pen(Theme.Border)
                            g.DrawLine(p, r.X + Theme.Dpi(10), r.Bottom - 1, r.Right - Theme.Dpi(10), r.Bottom - 1)
                        End Using
                    End If
                    PaintRow(g, i, r, i = _hover)
                Next
                Dim fadeH = Theme.Dpi(16)
                If _offset > 0 Then
                    Using lg As New LinearGradientBrush(New Rectangle(0, 0, Width, fadeH), BackColor, Color.FromArgb(0, BackColor), 90.0F)
                        g.FillRectangle(lg, 0, 0, Width, fadeH)
                    End Using
                End If
                If Count * RowH - _offset > Height Then
                    Using lg As New LinearGradientBrush(New Rectangle(0, Height - fadeH, Width, fadeH), Color.FromArgb(0, BackColor), BackColor, 90.0F)
                        g.FillRectangle(lg, 0, Height - fadeH, Width, fadeH)
                    End Using
                End If
            End Sub
        End Class

        ''' <summary>Latest receipts: time, receipt + cashier, payment, total, status.</summary>
        Private NotInheritable Class RecentList
            Inherits RowList

            Private _items As New List(Of SaleListItem)

            Public Sub SetItems(items As List(Of SaleListItem))
                _items = items
                ResetScroll()
            End Sub

            Protected Overrides ReadOnly Property Count As Integer
                Get
                    Return _items.Count
                End Get
            End Property

            Protected Overrides ReadOnly Property RowH As Integer
                Get
                    Return Theme.Dpi(54)
                End Get
            End Property

            Protected Overrides Sub PaintRow(g As Graphics, i As Integer, r As Rectangle, hover As Boolean)
                Dim s = _items(i)
                Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix
                Dim voided = s.Status = SaleStatus.Voided
                Dim fg = If(voided, Theme.TextMuted, Theme.TextPrimary)
                Dim x = r.X + Theme.Dpi(10)

                ' Payment icon tile
                Dim tile As New Rectangle(x, r.Y + (r.Height - Theme.Dpi(34)) \ 2, Theme.Dpi(34), Theme.Dpi(34))
                Using path = Theme.RoundedRect(tile, Theme.Dpi(9)), b As New SolidBrush(If(voided, Theme.DangerBg, Theme.JadeSoft))
                    g.FillPath(b, path)
                End Using
                TextRenderer.DrawText(g, If(voided, ChrW(&HE711), If(s.Method = PaymentMethod.GCash, ChrW(&HE8EA), ChrW(&HE8C7))), Theme.IconFont(10.0F), tile,
                    If(voided, Theme.DangerFg, Theme.Jade), TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                x = tile.Right + Theme.Dpi(12)

                Dim totalText = PricingService.Peso(s.Total)
                Dim totalW = TextRenderer.MeasureText(g, totalText, Theme.BodySemibold, Size, flags).Width
                Dim right = r.Right - Theme.Dpi(12)
                Dim pillW = Theme.Dpi(96)
                Dim totalX = right - pillW - Theme.Dpi(14) - totalW
                SalesView.DrawPill(g, If(voided, "Voided", "Completed"), right - pillW, r,
                                   If(voided, Theme.DangerFg, Theme.SuccessFg), If(voided, Theme.DangerBg, Theme.SuccessBg))
                TextRenderer.DrawText(g, totalText, Theme.BodySemibold, New Rectangle(totalX, r.Y, totalW + 2, r.Height), fg, flags Or TextFormatFlags.VerticalCenter)
                If voided Then
                    Using p As New Pen(Theme.TextMuted)
                        g.DrawLine(p, totalX, r.Y + r.Height \ 2, totalX + totalW, r.Y + r.Height \ 2)
                    End Using
                End If

                Dim textW = totalX - x - Theme.Dpi(12)
                TextRenderer.DrawText(g, s.ReceiptNo, Theme.BodySemibold, New Rectangle(x, r.Y + Theme.Dpi(9), textW, Theme.Dpi(20)), fg, flags)
                Dim whenText = If(s.SaleDate.Date = DateTime.Today, s.SaleDate.ToString("h:mm tt"), s.SaleDate.ToString("MMM d, h:mm tt"))
                TextRenderer.DrawText(g, $"{whenText} · {s.CashierName} · {s.PieceCount} pc{If(s.PieceCount = 1, "", "s")}", Theme.Caption,
                    New Rectangle(x, r.Y + Theme.Dpi(30), textW, Theme.Dpi(18)), Theme.TextMuted, flags)
            End Sub
        End Class

        ''' <summary>
        ''' Low-stock products: name, "3 left · alert at 10", and a meter whose fill
        ''' carries the severity (warning / danger) on a lighter track of the same tone.
        ''' </summary>
        Private NotInheritable Class StockList
            Inherits RowList

            Private _items As New List(Of Product)

            Public Sub SetItems(items As List(Of Product))
                _items = items
                ResetScroll()
            End Sub

            Protected Overrides ReadOnly Property Count As Integer
                Get
                    Return _items.Count
                End Get
            End Property

            Protected Overrides ReadOnly Property RowH As Integer
                Get
                    Return Theme.Dpi(62)
                End Get
            End Property

            Protected Overrides Sub PaintRow(g As Graphics, i As Integer, r As Rectangle, hover As Boolean)
                Dim p = _items(i)
                Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix
                Dim isOut = p.Stock = StockState.Out
                Dim fg = If(isOut, Theme.DangerFg, Theme.WarningFg)
                Dim track = If(isOut, Theme.DangerBg, Theme.WarningBg)
                Dim x = r.X + Theme.Dpi(10), w = r.Width - Theme.Dpi(20)

                Dim status = If(isOut, "Out of stock", $"{p.StockQty} left")
                Dim sw = TextRenderer.MeasureText(g, status, Theme.CaptionSemibold, Size, flags).Width
                TextRenderer.DrawText(g, ChrW(If(isOut, &HE783, &HE7BA)), Theme.IconFont(8.5F), New Rectangle(x + w - sw - Theme.Dpi(18), r.Y + Theme.Dpi(11), Theme.Dpi(14), Theme.Dpi(18)), fg,
                    TextFormatFlags.NoPadding Or TextFormatFlags.VerticalCenter)
                TextRenderer.DrawText(g, status, Theme.CaptionSemibold, New Rectangle(x + w - sw - 1, r.Y + Theme.Dpi(11), sw + 2, Theme.Dpi(18)), fg, flags Or TextFormatFlags.VerticalCenter)
                TextRenderer.DrawText(g, p.Name, Theme.BodySemibold, New Rectangle(x, r.Y + Theme.Dpi(10), w - sw - Theme.Dpi(28), Theme.Dpi(20)), Theme.TextPrimary, flags)

                ' Meter: fill = stock / alert level.
                Dim mh = Theme.Dpi(6)
                Dim my = r.Y + Theme.Dpi(36)
                Dim meterW = w - Theme.Dpi(96)
                Using path = Theme.RoundedRect(New RectangleF(x, my, meterW, mh), mh / 2.0F), b As New SolidBrush(track)
                    g.FillPath(b, path)
                End Using
                Dim level = Math.Max(1, p.LowStockLevel)
                Dim frac = Math.Min(1.0F, Math.Max(0, p.StockQty) / CSng(level))
                If frac > 0 Then
                    Dim fw = Math.Max(mh, meterW * frac)
                    Using path = Theme.RoundedRect(New RectangleF(x, my, fw, mh), mh / 2.0F), b As New SolidBrush(fg)
                        g.FillPath(b, path)
                    End Using
                End If
                TextRenderer.DrawText(g, $"alert at {p.LowStockLevel}", Theme.Caption, New Rectangle(x + meterW + Theme.Dpi(10), my - Theme.Dpi(6), Theme.Dpi(86), Theme.Dpi(18)),
                    Theme.TextMuted, flags Or TextFormatFlags.VerticalCenter)
            End Sub
        End Class

    End Class

End Namespace
