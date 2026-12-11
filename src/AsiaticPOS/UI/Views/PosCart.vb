Imports System.Drawing.Drawing2D
Imports AsiaticPOS.Models
Imports AsiaticPOS.Services
Imports AsiaticPOS.UI.Theming

Namespace UI.Views

    ''' <summary>
    ''' The cart lines: picture, name, price each, line total, a − qty + stepper
    ''' and remove. Changed lines flash jade. The + is greyed out at the stock
    ''' limit. Wheel scrolls (no scrollbar), with soft edge fades.
    ''' </summary>
    Public Class CartList
        Inherits Control

        Private _items As IReadOnlyList(Of CartItem) = New List(Of CartItem)
        Private ReadOnly _thumbs As Func(Of String, Image)
        Private ReadOnly _flash As New Dictionary(Of Integer, Single)
        Private ReadOnly _anim As New Timer() With {.Interval = 15}
        Private _offset As Single, _target As Single
        Private _hoverRow As Integer = -1
        Private _hoverPart As String = ""

        Public Event IncreaseClicked(productId As Integer)
        Public Event DecreaseClicked(productId As Integer)
        Public Event RemoveClicked(productId As Integer)

        Public Sub New(thumbs As Func(Of String, Image))
            _thumbs = thumbs
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            SetStyle(ControlStyles.Selectable, False)
            BackColor = Theme.Surface
            AddHandler _anim.Tick, AddressOf OnAnim
        End Sub

        Private ReadOnly Property RowH As Integer
            Get
                Return Theme.Dpi(72)
            End Get
        End Property

        Public Sub SetItems(items As IReadOnlyList(Of CartItem))
            _items = items
            ClampScroll()
            Invalidate()
        End Sub

        ''' <summary>Flash a line and scroll it into view (after add / qty change).</summary>
        Public Sub Highlight(productId As Integer)
            _flash(productId) = 1.0F
            Dim idx = -1
            For i = 0 To _items.Count - 1
                If _items(i).ProductId = productId Then idx = i
            Next
            If idx >= 0 Then
                Dim top = idx * RowH, bottom = top + RowH
                If top < _target Then _target = top
                If bottom > _target + Height Then _target = bottom - Height
                ClampScroll()
            End If
            _anim.Start()
        End Sub

        Private Function MaxOffset() As Single
            Return Math.Max(0, _items.Count * RowH - Height)
        End Function

        Private Sub ClampScroll()
            _target = Math.Max(0, Math.Min(MaxOffset(), _target))
            _offset = Math.Max(0, Math.Min(MaxOffset(), _offset))
        End Sub

        Protected Overrides Sub OnSizeChanged(e As EventArgs)
            MyBase.OnSizeChanged(e)
            ClampScroll()
        End Sub

        ' Part rectangles for row i (in control coordinates).
        Private Function RowRect(i As Integer) As Rectangle
            Return New Rectangle(0, CInt(i * RowH - _offset), Width, RowH)
        End Function

        Private Function PartRects(row As Rectangle) As Dictionary(Of String, Rectangle)
            Dim s = Theme.Dpi(30)
            Dim y = row.Y + Theme.Dpi(36)
            Dim right = row.Right - Theme.Dpi(4)
            Dim plus As New Rectangle(right - s, y, s, s)
            Dim qty As New Rectangle(plus.X - Theme.Dpi(34), y, Theme.Dpi(34), s)
            Dim minus As New Rectangle(qty.X - s, y, s, s)
            Dim remove As New Rectangle(minus.X - s - Theme.Dpi(8), y, s, s)
            Return New Dictionary(Of String, Rectangle) From {{"plus", plus}, {"qty", qty}, {"minus", minus}, {"remove", remove}}
        End Function

        Private Function HitTest(p As Point, ByRef part As String) As Integer
            part = ""
            For i = 0 To _items.Count - 1
                Dim rr = RowRect(i)
                If Not rr.Contains(p) Then Continue For
                ' Hit areas are 40px (plan.md rule 3) though the circles are drawn at 30px.
                Dim grow = Theme.Dpi(5)
                For Each kv In PartRects(rr)
                    If kv.Key <> "qty" AndAlso part.Length = 0 AndAlso Rectangle.Inflate(kv.Value, grow, grow).Contains(p) Then part = kv.Key
                Next
                Return i
            Next
            Return -1
        End Function

        Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
            MyBase.OnMouseMove(e)
            Dim part = ""
            Dim row = HitTest(e.Location, part)
            If row <> _hoverRow OrElse part <> _hoverPart Then
                _hoverRow = row : _hoverPart = part
                Invalidate()
            End If
            Dim atLimit = row >= 0 AndAlso part = "plus" AndAlso _items(row).Qty >= _items(row).StockAvailable
            Cursor = If(part.Length = 0, Cursors.Default, If(atLimit, Cursors.No, Cursors.Hand))
        End Sub

        Protected Overrides Sub OnMouseLeave(e As EventArgs)
            MyBase.OnMouseLeave(e)
            _hoverRow = -1 : _hoverPart = ""
            Invalidate()
        End Sub

        Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
            MyBase.OnMouseDown(e)
            If e.Button <> MouseButtons.Left Then Return
            Dim part = ""
            Dim row = HitTest(e.Location, part)
            If row < 0 Then Return
            Dim id = _items(row).ProductId
            Select Case part
                Case "plus" : RaiseEvent IncreaseClicked(id)
                Case "minus" : RaiseEvent DecreaseClicked(id)
                Case "remove" : RaiseEvent RemoveClicked(id)
            End Select
        End Sub

        Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
            MyBase.OnMouseWheel(e)
            _target -= Math.Sign(e.Delta) * RowH
            ClampScroll()
            _anim.Start()
        End Sub

        Private Sub OnAnim(sender As Object, e As EventArgs)
            Dim busy = False
            If Math.Abs(_target - _offset) > 0.5F Then
                _offset += (_target - _offset) * 0.25F : busy = True
            Else
                _offset = _target
            End If
            For Each k In _flash.Keys.ToList()
                _flash(k) = Math.Max(0, _flash(k) - 0.03F)
                If _flash(k) <= 0 Then _flash.Remove(k) Else busy = True
            Next
            Invalidate()
            If Not busy Then _anim.Stop()
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            g.Clear(BackColor)
            Theme.HighQuality(g)
            g.InterpolationMode = InterpolationMode.HighQualityBicubic
            Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix

            For i = 0 To _items.Count - 1
                Dim it = _items(i)
                Dim row = RowRect(i)
                If row.Bottom < 0 OrElse row.Top > Height Then Continue For

                Dim f As Single = 0
                _flash.TryGetValue(it.ProductId, f)
                Dim back = Theme.Mix(If(i = _hoverRow, Theme.Mix(Theme.Surface, Theme.Tint, 0.5F), Theme.Surface), Theme.JadeSoft, f)
                Using b As New SolidBrush(back)
                    g.FillRectangle(b, row)
                End Using
                Using p As New Pen(Theme.Border)
                    g.DrawLine(p, row.Left + Theme.Dpi(4), row.Bottom - 1, row.Right - Theme.Dpi(4), row.Bottom - 1)
                End Using

                ' Thumbnail.
                Dim thumb As New RectangleF(row.X + Theme.Dpi(4), row.Y + (RowH - Theme.Dpi(44)) / 2.0F, Theme.Dpi(44), Theme.Dpi(44))
                Using path = Theme.RoundedRect(thumb, Theme.Dpi(10))
                    Dim img = If(it.ImagePath.Length > 0, _thumbs(it.ImagePath), Nothing)
                    If img IsNot Nothing Then
                        Dim st = g.Save()
                        g.SetClip(path, CombineMode.Intersect)
                        Dim sc = Math.Max(thumb.Width / img.Width, thumb.Height / img.Height)
                        g.DrawImage(img, thumb.X + (thumb.Width - img.Width * sc) / 2, thumb.Y + (thumb.Height - img.Height * sc) / 2, img.Width * sc, img.Height * sc)
                        g.Restore(st)
                    Else
                        Using b As New SolidBrush(Theme.Tint)
                            g.FillPath(b, path)
                        End Using
                        TextRenderer.DrawText(g, it.Name.Substring(0, Math.Min(1, it.Name.Length)).ToUpperInvariant(), Theme.BodySemibold,
                            Rectangle.Round(thumb), Theme.Primary, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
                    End If
                End Using

                Dim parts = PartRects(row)
                Dim tx = CInt(thumb.Right) + Theme.Dpi(12)
                Dim totalText = PricingService.Peso(it.LineTotal)
                Dim totalW = TextRenderer.MeasureText(totalText, Theme.BodySemibold).Width
                TextRenderer.DrawText(g, totalText, Theme.BodySemibold,
                    New Rectangle(row.Right - Theme.Dpi(4) - totalW, row.Y + Theme.Dpi(12), totalW + 2, Theme.Dpi(20)), Theme.TextPrimary, flags)
                TextRenderer.DrawText(g, it.Name, Theme.BodySemibold,
                    New Rectangle(tx, row.Y + Theme.Dpi(12), row.Right - Theme.Dpi(16) - totalW - tx, Theme.Dpi(20)), Theme.TextPrimary, flags)
                TextRenderer.DrawText(g, PricingService.Peso(it.UnitPrice) & " each", Theme.Caption,
                    New Rectangle(tx, row.Y + Theme.Dpi(42), parts("remove").X - tx - Theme.Dpi(4), Theme.Dpi(18)), Theme.TextMuted, flags)

                ' Stepper: [trash]  [−] qty [+]
                Dim atLimit = it.Qty >= it.StockAvailable
                DrawRoundIcon(g, parts("remove"), ChrW(&HE74D), i = _hoverRow AndAlso _hoverPart = "remove", True, False)
                DrawRoundIcon(g, parts("minus"), ChrW(&HE738), i = _hoverRow AndAlso _hoverPart = "minus", False, False)
                DrawRoundIcon(g, parts("plus"), ChrW(&HE710), i = _hoverRow AndAlso _hoverPart = "plus", False, atLimit)
                TextRenderer.DrawText(g, it.Qty.ToString(), Theme.BodySemibold, parts("qty"), Theme.TextPrimary,
                    TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
            Next

            Dim fadeH = Theme.Dpi(20)
            If _offset > 1 Then
                Using lg As New LinearGradientBrush(New Rectangle(0, 0, Width, fadeH), BackColor, Color.FromArgb(0, BackColor), 90.0F)
                    g.FillRectangle(lg, 0, 0, Width, fadeH)
                End Using
            End If
            If _offset < MaxOffset() - 1 Then
                Using lg As New LinearGradientBrush(New Rectangle(0, Height - fadeH, Width, fadeH), Color.FromArgb(0, BackColor), BackColor, 90.0F)
                    g.FillRectangle(lg, 0, Height - fadeH, Width, fadeH)
                End Using
            End If
        End Sub

        Private Shared Sub DrawRoundIcon(g As Graphics, r As Rectangle, glyph As String, hover As Boolean, danger As Boolean, disabled As Boolean)
            Dim rf As New RectangleF(r.X + 0.5F, r.Y + 0.5F, r.Width - 1, r.Height - 1)
            If danger Then
                If hover Then
                    Using b As New SolidBrush(Theme.DangerBg)
                        g.FillEllipse(b, rf)
                    End Using
                End If
            Else
                Using b As New SolidBrush(If(disabled, Theme.Canvas, If(hover, Theme.Jade, Theme.Surface)))
                    g.FillEllipse(b, rf)
                End Using
                Using p As New Pen(If(disabled, Theme.Border, If(hover, Theme.Jade, Theme.Border)))
                    g.DrawEllipse(p, rf)
                End Using
            End If
            Dim fg = If(disabled, Theme.Border, If(danger, If(hover, Theme.DangerFg, Theme.TextMuted), If(hover, Color.White, Theme.TextPrimary)))
            TextRenderer.DrawText(g, glyph, Theme.IconFont(8.5F), r, fg,
                TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _anim.Dispose()
            MyBase.Dispose(disposing)
        End Sub

    End Class

    ''' <summary>
    ''' Totals block: Subtotal, VATable sales, VAT (rate), VAT-exempt sales,
    ''' (discount when present) and a big Total that counts smoothly to its new value.
    ''' </summary>
    Public Class TotalsPanel
        Inherits Control

        Private _totals As New SaleTotals()
        Private _shownTotal As Decimal
        Private ReadOnly _anim As New Timer() With {.Interval = 15}

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            SetStyle(ControlStyles.Selectable, False)
            BackColor = Theme.Surface
            AddHandler _anim.Tick, Sub()
                                       Dim diff = _totals.Total - _shownTotal
                                       If Math.Abs(diff) < 0.01D Then
                                           _shownTotal = _totals.Total
                                           _anim.Stop()
                                       Else
                                           _shownTotal += diff * 0.25D
                                       End If
                                       Invalidate()
                                   End Sub
        End Sub

        Public Sub SetTotals(t As SaleTotals)
            _totals = t
            _anim.Start()
            Invalidate()
        End Sub

        ''' <summary>Height needed for the current rows.</summary>
        Public Function PreferredHeightFor() As Integer
            Return Theme.Dpi(26 * 4 + 16 + 46 + If(_totals.DiscountAmount > 0D, 26, 0) + If(_totals.LessVat > 0D, 26, 0))
        End Function

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            g.Clear(BackColor)
            Theme.HighQuality(g)
            Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.VerticalCenter
            Dim rows As New List(Of (String, Decimal, Color)) From {
                ("Subtotal", _totals.Subtotal, Theme.TextPrimary),
                ("VATable sales", _totals.VatableSales, Theme.TextMuted),
                ($"VAT ({_totals.VatRatePercent:0.##}%)", _totals.VatAmount, Theme.TextMuted),
                ("VAT-exempt sales", _totals.VatExemptSales, Theme.TextMuted)}
            If _totals.LessVat > 0D Then rows.Insert(1, ($"Less VAT ({_totals.VatRatePercent:0.##}%)", -_totals.LessVat, Theme.Jade))
            If _totals.DiscountAmount > 0D Then
                Dim label = If(_totals.DiscountLabel.Length > 0, $"Discount ({_totals.DiscountLabel}{If(_totals.LessVat > 0D, " 20%", "")})", "Discount")
                rows.Insert(If(_totals.LessVat > 0D, 2, 1), (label, -_totals.DiscountAmount, Theme.Jade))
            End If

            Dim y = 0
            Dim rh = Theme.Dpi(26)
            For Each row In rows
                Dim font = If(row.Item1 = "Subtotal", Theme.Body, Theme.Caption)
                TextRenderer.DrawText(g, row.Item1, font, New Rectangle(0, y, Width \ 2, rh), row.Item3, flags)
                Dim val = If(row.Item2 < 0, "−" & PricingService.Peso(-row.Item2), PricingService.Peso(row.Item2))
                TextRenderer.DrawText(g, val, font, New Rectangle(Width \ 2, y, Width \ 2, rh), row.Item3, flags Or TextFormatFlags.Right)
                y += rh
            Next
            y += Theme.Dpi(6)
            Using p As New Pen(Theme.Border)
                p.DashPattern = {4.0F, 3.0F}
                g.DrawLine(p, 0, y, Width, y)
            End Using
            y += Theme.Dpi(10)
            TextRenderer.DrawText(g, "Total", Theme.SectionTitle, New Rectangle(0, y, Width \ 2, Theme.Dpi(40)), Theme.TextPrimary, flags)
            TextRenderer.DrawText(g, PricingService.Peso(PricingService.Money(_shownTotal)), Theme.BigTotal,
                New Rectangle(Width \ 3, y - Theme.Dpi(2), Width - Width \ 3, Theme.Dpi(44)), Theme.Primary, flags Or TextFormatFlags.Right)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _anim.Dispose()
            MyBase.Dispose(disposing)
        End Sub

    End Class

End Namespace
