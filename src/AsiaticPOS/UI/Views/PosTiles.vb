Imports System.Drawing.Drawing2D
Imports AsiaticPOS.Models
Imports AsiaticPOS.Services
Imports AsiaticPOS.UI.Theming

Namespace UI.Views

    ''' <summary>
    ''' Large, easy-to-hit product tiles for the selling screen (plan.md UI
    ''' rule 3): picture, name, price, stock badge, and an in-cart count.
    ''' Tiles lift on hover and flash when added. Smooth wheel scrolling with
    ''' soft fades at the edges instead of a scrollbar. Arrow keys + Enter work.
    ''' </summary>
    Public Class ProductTileGrid
        Inherits Control

        Private _items As New List(Of Product)
        Private ReadOnly _thumbs As Func(Of String, Image)
        Private ReadOnly _qtyInCart As Func(Of Integer, Integer)

        Private _cols As Integer = 1
        Private _tileW, _tileH As Single
        Private ReadOnly _gap As Integer = Theme.Dpi(14)
        Private ReadOnly _pad As Integer = Theme.Dpi(6)      ' room for hover lift/shadow
        Private _offset As Single, _target As Single
        Private _hover As Integer = -1
        Private _focus As Integer = -1
        Private _hoverLift As New Dictionary(Of Integer, Single)
        Private _flashId As Integer = -1
        Private _flashT As Single
        Private ReadOnly _anim As New Timer() With {.Interval = 15}

        Public Event TileClicked(product As Product)

        Public Sub New(thumbs As Func(Of String, Image), qtyInCart As Func(Of Integer, Integer))
            _thumbs = thumbs
            _qtyInCart = qtyInCart
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw Or ControlStyles.Selectable, True)
            TabStop = True
            BackColor = Theme.Canvas
            AddHandler _anim.Tick, AddressOf OnAnim
        End Sub

        Public Sub SetItems(items As List(Of Product))
            _items = items
            _hover = -1
            _focus = If(items.Count > 0, Math.Min(Math.Max(_focus, 0), items.Count - 1), -1)
            _target = 0 : _offset = 0
            LayoutTiles()
            Invalidate()
        End Sub

        Public ReadOnly Property Items As IReadOnlyList(Of Product)
            Get
                Return _items
            End Get
        End Property

        ''' <summary>Brief jade ring around a tile (after it was added to the cart).</summary>
        Public Sub Flash(productId As Integer)
            _flashId = productId
            _flashT = 1.0F
            _anim.Start()
        End Sub

        ' ---- Geometry ----------------------------------------------------------
        Private Sub LayoutTiles()
            Dim w = Math.Max(1, Width - _pad * 2)
            Dim minTile = Theme.Dpi(158)
            _cols = Math.Max(2, (w + _gap) \ (minTile + _gap))
            _tileW = (w - _gap * (_cols - 1)) / CSng(_cols)
            _tileH = _tileW * 0.66F + Theme.Dpi(92)
            ClampScroll()
        End Sub

        Private Function ContentHeight() As Single
            Dim rows = CInt(Math.Ceiling(_items.Count / CDbl(_cols)))
            Return rows * _tileH + Math.Max(0, rows - 1) * _gap + _pad * 2
        End Function

        Private Function MaxOffset() As Single
            Return Math.Max(0, ContentHeight() - Height)
        End Function

        Private Sub ClampScroll()
            _target = Math.Max(0, Math.Min(MaxOffset(), _target))
            _offset = Math.Max(0, Math.Min(MaxOffset(), _offset))
        End Sub

        Private Function TileRect(i As Integer) As RectangleF
            Dim r = i \ _cols, c = i Mod _cols
            Return New RectangleF(_pad + c * (_tileW + _gap), _pad + r * (_tileH + _gap) - _offset, _tileW, _tileH)
        End Function

        Private Function HitTest(p As Point) As Integer
            For i = 0 To _items.Count - 1
                If TileRect(i).Contains(p) Then Return i
            Next
            Return -1
        End Function

        Private Sub EnsureVisible(i As Integer)
            If i < 0 Then Return
            Dim r = TileRect(i)
            If r.Top < 0 Then _target = _offset + r.Top - _pad
            If r.Bottom > Height Then _target = _offset + (r.Bottom - Height) + _pad
            ClampScroll()
            _anim.Start()
        End Sub

        Protected Overrides Sub OnSizeChanged(e As EventArgs)
            MyBase.OnSizeChanged(e)
            LayoutTiles()
        End Sub

        ' ---- Input -------------------------------------------------------------
        Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
            MyBase.OnMouseWheel(e)
            _target -= Math.Sign(e.Delta) * (_tileH + _gap) * 0.75F
            ClampScroll()
            _anim.Start()
        End Sub

        Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
            MyBase.OnMouseMove(e)
            Dim i = HitTest(e.Location)
            If i <> _hover Then
                _hover = i
                _anim.Start()
            End If
            Cursor = If(i < 0, Cursors.Default, If(_items(i).StockQty > 0, Cursors.Hand, Cursors.No))
        End Sub

        Protected Overrides Sub OnMouseLeave(e As EventArgs)
            MyBase.OnMouseLeave(e)
            _hover = -1
            _anim.Start()
        End Sub

        Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
            MyBase.OnMouseDown(e)
            If e.Button <> MouseButtons.Left Then Return
            Dim i = HitTest(e.Location)
            If i < 0 Then Return
            _focus = i
            RaiseEvent TileClicked(_items(i))
        End Sub

        Protected Overrides Function IsInputKey(keyData As Keys) As Boolean
            Select Case keyData
                Case Keys.Left, Keys.Right, Keys.Up, Keys.Down : Return True
            End Select
            Return MyBase.IsInputKey(keyData)
        End Function

        Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
            MyBase.OnKeyDown(e)
            If _items.Count = 0 Then Return
            Dim f = Math.Max(0, _focus)
            Select Case e.KeyCode
                Case Keys.Left : f -= 1
                Case Keys.Right : f += 1
                Case Keys.Up : f -= _cols
                Case Keys.Down : f += _cols
                Case Keys.Enter, Keys.Space
                    RaiseEvent TileClicked(_items(f))
                    e.Handled = True
                    Return
                Case Else : Return
            End Select
            _focus = Math.Max(0, Math.Min(_items.Count - 1, f))
            EnsureVisible(_focus)
            Invalidate()
            e.Handled = True
        End Sub

        Protected Overrides Sub OnGotFocus(e As EventArgs)
            MyBase.OnGotFocus(e)
            Invalidate()
        End Sub

        Protected Overrides Sub OnLostFocus(e As EventArgs)
            MyBase.OnLostFocus(e)
            Invalidate()
        End Sub

        ' ---- Animation ---------------------------------------------------------
        Private Sub OnAnim(sender As Object, e As EventArgs)
            Dim busy = False
            ' Scroll easing.
            If Math.Abs(_target - _offset) > 0.5F Then
                _offset += (_target - _offset) * 0.22F
                busy = True
            Else
                _offset = _target
            End If
            ' Hover lift per tile.
            For i = 0 To _items.Count - 1
                Dim id = _items(i).ProductId
                Dim cur As Single = 0
                _hoverLift.TryGetValue(id, cur)
                Dim goal = If(i = _hover AndAlso _items(i).StockQty > 0, 1.0F, 0.0F)
                If Math.Abs(goal - cur) > 0.01F Then
                    cur += (goal - cur) * 0.25F
                    busy = True
                Else
                    cur = goal
                End If
                _hoverLift(id) = cur
            Next
            ' Flash fade.
            If _flashT > 0 Then
                _flashT = Math.Max(0, _flashT - 0.035F)
                busy = True
            End If
            Invalidate()
            If Not busy Then _anim.Stop()
        End Sub

        ' ---- Paint -------------------------------------------------------------
        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            g.Clear(BackColor)
            Theme.HighQuality(g)
            g.InterpolationMode = InterpolationMode.HighQualityBicubic

            For i = 0 To _items.Count - 1
                Dim r = TileRect(i)
                If r.Bottom < -Theme.Dpi(10) OrElse r.Top > Height + Theme.Dpi(10) Then Continue For
                DrawTile(g, i, r)
            Next

            ' Soft fades hint that there is more above / below.
            Dim fadeH = Theme.Dpi(28)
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

        Private Sub DrawTile(g As Graphics, i As Integer, rect As RectangleF)
            Dim p = _items(i)
            Dim lift As Single = 0
            _hoverLift.TryGetValue(p.ProductId, lift)
            Dim out = p.StockQty <= 0
            Dim r = rect
            r.Offset(0, -Theme.Dpi(3) * lift)
            Dim radius = Theme.Dpi(14)

            ' Shadow grows with the lift.
            For s = 1 To 4
                Dim sh = r
                sh.Offset(0, s * (0.6F + lift))
                Using path = Theme.RoundedRect(sh, radius), b As New SolidBrush(Color.FromArgb(CInt(4 + lift * 5), 95, 69, 59))
                    g.FillPath(b, path)
                End Using
            Next

            Using card = Theme.RoundedRect(r, radius)
                Using b As New SolidBrush(Theme.Surface)
                    g.FillPath(b, card)
                End Using

                ' Picture (top part), clipped to the card.
                Dim imgH = _tileW * 0.66F
                Dim imgRect As New RectangleF(r.X, r.Y, r.Width, imgH)
                Dim state = g.Save()
                g.SetClip(card, CombineMode.Intersect)
                Dim img = If(p.ImagePath.Length > 0, _thumbs(p.ImagePath), Nothing)
                If img IsNot Nothing Then
                    Dim sc = Math.Max(imgRect.Width / img.Width, imgRect.Height / img.Height)
                    Dim w = img.Width * sc, h = img.Height * sc
                    g.SetClip(imgRect, CombineMode.Intersect)
                    g.DrawImage(img, imgRect.X + (imgRect.Width - w) / 2, imgRect.Y + (imgRect.Height - h) / 2, w, h)
                Else
                    Using b As New SolidBrush(Theme.Tint)
                        g.FillRectangle(b, imgRect)
                    End Using
                    Using f As New Font(Theme.FontNameSemibold, 26.0F)
                        TextRenderer.DrawText(g, If(p.Name.Length > 0, p.Name.Substring(0, 1).ToUpperInvariant(), "?"), f,
                            Rectangle.Round(imgRect), Theme.Accent, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
                    End Using
                End If
                If out Then
                    Using b As New SolidBrush(Color.FromArgb(150, Theme.Surface))
                        g.FillRectangle(b, imgRect)
                    End Using
                End If
                g.Restore(state)

                ' Stock badge (top-right of the picture).
                Dim badgeText As String, fg As Color, bg As Color
                Select Case p.Stock
                    Case StockState.Out : badgeText = "Out of stock" : fg = Theme.DangerFg : bg = Theme.DangerBg
                    Case StockState.Low : badgeText = $"Only {p.StockQty} left" : fg = Theme.WarningFg : bg = Theme.WarningBg
                    Case Else : badgeText = $"{p.StockQty:N0} in stock" : fg = Theme.TextPrimary : bg = Color.FromArgb(225, Theme.Surface)
                End Select
                Dim bw = TextRenderer.MeasureText(badgeText, Theme.CaptionSemibold).Width + Theme.Dpi(16)
                Dim badge As New RectangleF(r.Right - bw - Theme.Dpi(8), r.Y + Theme.Dpi(8), bw, Theme.Dpi(24))
                Using path = Theme.RoundedRect(badge, badge.Height / 2.0F), b As New SolidBrush(bg)
                    g.FillPath(b, path)
                End Using
                TextRenderer.DrawText(g, badgeText, Theme.CaptionSemibold, Rectangle.Round(badge), fg,
                    TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)

                ' In-cart count (top-left).
                Dim inCart = _qtyInCart(p.ProductId)
                If inCart > 0 Then
                    Dim ct = "× " & inCart
                    Dim cw = TextRenderer.MeasureText(ct, Theme.CaptionSemibold).Width + Theme.Dpi(16)
                    Dim cb As New RectangleF(r.X + Theme.Dpi(8), r.Y + Theme.Dpi(8), Math.Max(cw, Theme.Dpi(34)), Theme.Dpi(24))
                    Using path = Theme.RoundedRect(cb, cb.Height / 2.0F), b As New SolidBrush(Theme.Jade)
                        g.FillPath(b, path)
                    End Using
                    TextRenderer.DrawText(g, ct, Theme.CaptionSemibold, Rectangle.Round(cb), Color.White,
                        TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                End If

                ' Text block.
                Dim tx = CInt(r.X) + Theme.Dpi(12)
                Dim tw = CInt(r.Width) - Theme.Dpi(24)
                Dim ty = CInt(r.Y + imgH) + Theme.Dpi(10)
                Dim nameColor = If(out, Theme.TextMuted, Theme.TextPrimary)
                TextRenderer.DrawText(g, p.Name, Theme.BodySemibold, New Rectangle(tx, ty, tw, Theme.Dpi(40)), nameColor,
                    TextFormatFlags.WordBreak Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix)
                Dim priceY = CInt(r.Bottom) - Theme.Dpi(38)
                Using f As New Font(Theme.FontNameSemibold, 12.5F)
                    TextRenderer.DrawText(g, PricingService.Peso(p.Price), f, New Rectangle(tx, priceY, tw - Theme.Dpi(40), Theme.Dpi(26)),
                        If(out, Theme.TextMuted, Theme.Primary), TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                End Using
                TextRenderer.DrawText(g, "per " & p.Unit, Theme.Caption, New Rectangle(tx, priceY + Theme.Dpi(22), tw, Theme.Dpi(14)),
                    Theme.TextMuted, TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis)

                ' Add button (bottom-right): fills jade on hover.
                If Not out Then
                    Dim ab As New RectangleF(r.Right - Theme.Dpi(44), r.Bottom - Theme.Dpi(44), Theme.Dpi(32), Theme.Dpi(32))
                    Using b As New SolidBrush(Theme.Mix(Theme.JadeSoft, Theme.Jade, lift))
                        g.FillEllipse(b, ab)
                    End Using
                    TextRenderer.DrawText(g, ChrW(&HE710), Theme.IconFont(10.0F), Rectangle.Round(ab), Theme.Mix(Theme.Jade, Color.White, lift),
                        TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                End If

                ' Border: jade on hover / keyboard focus / flash.
                Dim focusRing = Focused AndAlso i = _focus
                Dim border = Theme.Mix(Theme.Border, Theme.Jade, Math.Max(lift, If(focusRing, 1.0F, 0.0F)))
                Using pen As New Pen(border, If(focusRing, 2.0F, 1.0F))
                    g.DrawPath(pen, card)
                End Using
                If p.ProductId = _flashId AndAlso _flashT > 0 Then
                    Using ring = Theme.RoundedRect(RectangleF.Inflate(r, Theme.Dpi(2), Theme.Dpi(2)), radius + Theme.Dpi(2)),
                          pen As New Pen(Color.FromArgb(CInt(255 * _flashT), Theme.Jade), Theme.Dpi(3))
                        g.DrawPath(pen, ring)
                    End Using
                End If
            End Using
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _anim.Dispose()
            MyBase.Dispose(disposing)
        End Sub

    End Class

End Namespace
