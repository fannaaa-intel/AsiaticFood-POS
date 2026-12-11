Imports System.Globalization
Imports System.Threading.Tasks
Imports AsiaticPOS.Data
Imports AsiaticPOS.Models
Imports AsiaticPOS.Services
Imports AsiaticPOS.UI.Theming

Namespace UI.Forms

    ''' <summary>
    ''' Add / edit a product (plan.md Phase 4): name, category, unit, price,
    ''' VAT, stock, low-stock level, optional image and (when editing) active.
    ''' Errors show under each field. Returns OK with SavedProduct set.
    ''' </summary>
    Public NotInheritable Class ProductDialog
        Inherits DialogBase

        Private Const BodyW As Integer = 584
        Private Const Half As Integer = 284
        Private Const RowH As Integer = 92

        Private ReadOnly _product As Product
        Private ReadOnly _isNew As Boolean
        Private ReadOnly _name As New InputBox() With {.Placeholder = "e.g. Canton Noodles 227g", .MaxLength = 120}
        Private ReadOnly _category As New SelectBox() With {.Placeholder = "Choose a category"}
        Private ReadOnly _unit As New InputBox() With {.Placeholder = "e.g. pack, bottle, box", .MaxLength = 40}
        Private ReadOnly _price As New InputBox() With {.Prefix = "₱", .Numeric = NumericKind.Money, .Placeholder = "0.00", .MaxLength = 10}
        Private ReadOnly _vat As New ToggleSwitch() With {.Text = "VATable", .Caption = "12% VAT is part of the price"}
        Private ReadOnly _stock As New InputBox() With {.Numeric = NumericKind.WholeNumber, .Placeholder = "0", .MaxLength = 7}
        Private ReadOnly _low As New InputBox() With {.Numeric = NumericKind.WholeNumber, .Placeholder = "10", .MaxLength = 7}
        Private ReadOnly _active As New ToggleSwitch() With {.Text = "Active", .Caption = "Shown on the selling screen"}
        Private ReadOnly _thumb As New ImageTile()
        Private ReadOnly _chooseImage As New RoundedButton("Choose image", ButtonKind.Secondary) With {.Glyph = ChrW(&HE8B9)}
        Private ReadOnly _removeImage As New IconButton(ChrW(&HE74D), "Remove image", danger:=True)
        Private ReadOnly _formError As New Label()
        Private ReadOnly _save As RoundedButton
        Private ReadOnly _errors As New Dictionary(Of String, Label)
        Private _pickedImageFile As String = ""     ' new file chosen this time (copied on save)
        Private _imagePath As String = ""           ' stored relative path (kept, or "" when removed)

        ''' <summary>The product after a successful save.</summary>
        Public ReadOnly Property SavedProduct As Product

        ''' <param name="product">Nothing to add a new product.</param>
        ''' <param name="defaultCategoryId">Category to preselect for a new product (0 = none).</param>
        Public Sub New(product As Product, categories As IEnumerable(Of Category), Optional defaultCategoryId As Integer = 0)
            _isNew = product Is Nothing
            _product = If(product Is Nothing, New Product With {.LowStockLevel = 10, .IsVatable = True, .IsActive = True}, product.Clone())
            DialogTitle = If(_isNew, "Add product", "Edit product")
            DialogSubtitle = If(_isNew, "Fill in the details. You can change them any time.", _product.Name)

            ' Category list: active ones, plus the product's own even if inactive.
            Dim cats = categories.Where(Function(c) c.IsActive OrElse c.CategoryId = _product.CategoryId).ToList()
            _category.SetItems(cats.Cast(Of Object)())
            Dim pick = If(_isNew, defaultCategoryId, _product.CategoryId)
            _category.SelectedIndex = cats.FindIndex(Function(c) c.CategoryId = pick)

            ' Fields
            AddField("name", "Product name", _name, 0, 0, BodyW)
            AddField("category", "Category", _category, 0, RowH, Half)
            AddField("unit", "Unit", _unit, Half + 16, RowH, Half)
            AddField("price", "Price", _price, 0, RowH * 2, Half)
            _vat.SetBounds(Theme.Dpi(Half + 16), Theme.Dpi(RowH * 2 + 22), Theme.Dpi(Half), Theme.Dpi(46))
            Body.Controls.Add(_vat)
            AddField("stock", "Stock on hand", _stock, 0, RowH * 3, Half)
            AddField("low", "Warn me when stock is at or below", _low, Half + 16, RowH * 3, Half)

            ' Image row
            Dim imgY = RowH * 4
            Dim imgLabel = MakeCaption("Picture (optional)")
            imgLabel.Location = New Point(0, Theme.Dpi(imgY))
            Body.Controls.Add(imgLabel)
            _thumb.SetBounds(0, Theme.Dpi(imgY + 22), Theme.Dpi(56), Theme.Dpi(56))
            _chooseImage.Width = _chooseImage.PreferredWidth()
            _chooseImage.Location = New Point(Theme.Dpi(70), Theme.Dpi(imgY + 22 + 8))
            _removeImage.Location = New Point(_chooseImage.Right + Theme.Dpi(8), Theme.Dpi(imgY + 22 + 11))
            AddHandler _chooseImage.Click, AddressOf ChooseImage
            AddHandler _removeImage.Click, Sub()
                                               _pickedImageFile = ""
                                               _imagePath = ""
                                               UpdateThumb()
                                           End Sub
            Body.Controls.AddRange(New Control() {_thumb, _chooseImage, _removeImage})
            _active.SetBounds(Theme.Dpi(Half + 16), Theme.Dpi(imgY + 27), Theme.Dpi(Half), Theme.Dpi(46))
            _active.Visible = Not _isNew
            Body.Controls.Add(_active)

            ' Values
            _name.Text = _product.Name
            _unit.Text = If(_isNew, "", _product.Unit)
            _price.Text = If(_isNew, "", _product.Price.ToString("0.00", CultureInfo.InvariantCulture))
            _stock.Text = If(_isNew, "", _product.StockQty.ToString(CultureInfo.InvariantCulture))
            _low.Text = _product.LowStockLevel.ToString(CultureInfo.InvariantCulture)
            _vat.Checked = _product.IsVatable
            _active.Checked = _product.IsActive
            _imagePath = _product.ImagePath
            UpdateThumb()

            ' Clear a field's error as soon as it is edited.
            For Each pair In New (String, Control)() {("name", _name), ("unit", _unit), ("price", _price), ("stock", _stock), ("low", _low)}
                Dim key = pair.Item1
                AddHandler pair.Item2.TextChanged, Sub() SetError(key, "")
            Next
            AddHandler _category.SelectedIndexChanged, Sub() SetError("category", "")

            ' Footer
            _formError.Font = Theme.CaptionSemibold
            _formError.ForeColor = Theme.DangerFg
            _formError.BackColor = Theme.Canvas
            _formError.AutoEllipsis = True
            Controls.Add(_formError)
            Dim cancel = AddFooterButton("Cancel", ButtonKind.Secondary)
            _save = AddFooterButton(If(_isNew, "Add product", "Save changes"), ButtonKind.Primary, ChrW(&HE73E))
            AddHandler cancel.Click, Sub() DialogResult = DialogResult.Cancel
            AddHandler _save.Click, AddressOf OnSave
            AcceptButton = _save
            CancelButton = cancel

            ClientSize = New Size(Theme.Dpi(BodyW + PadX * 2), Theme.Dpi(HeaderH + FooterH + RowH * 4 + 96))
        End Sub

        Protected Overrides Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            _name.FocusInput()
        End Sub

        Protected Overrides Sub OnLayout(e As LayoutEventArgs)
            MyBase.OnLayout(e)
            If _formError Is Nothing OrElse _save Is Nothing Then Return
            Dim fy = ClientSize.Height - Theme.Dpi(FooterH)
            _formError.SetBounds(Theme.Dpi(PadX), fy + (Theme.Dpi(FooterH) - Theme.Dpi(20)) \ 2,
                                 Math.Max(0, ClientSize.Width - Theme.Dpi(PadX) - Theme.Dpi(300)), Theme.Dpi(20))
        End Sub

        ' ---- Field helpers -----------------------------------------------------
        Private Shared Function MakeCaption(text As String) As Label
            Return New Label() With {
                .Text = text, .Font = Theme.CaptionSemibold, .ForeColor = Theme.TextPrimary,
                .BackColor = Theme.Surface, .AutoSize = True}
        End Function

        Private Sub AddField(key As String, caption As String, input As Control, x As Integer, y As Integer, w As Integer)
            Dim cap = MakeCaption(caption)
            cap.Location = New Point(Theme.Dpi(x + 2), Theme.Dpi(y))
            input.SetBounds(Theme.Dpi(x), Theme.Dpi(y + 22), Theme.Dpi(w), Theme.Dpi(46))
            Dim err As New Label() With {
                .Font = Theme.Caption, .ForeColor = Theme.DangerFg, .BackColor = Theme.Surface,
                .AutoEllipsis = True, .Bounds = New Rectangle(Theme.Dpi(x + 2), Theme.Dpi(y + 70), Theme.Dpi(w), Theme.Dpi(18))}
            _errors(key) = err
            Body.Controls.AddRange(New Control() {cap, input, err})
        End Sub

        Private Sub SetError(key As String, message As String)
            Dim lbl As Label = Nothing
            If _errors.TryGetValue(key, lbl) Then lbl.Text = message
            Dim has = message.Length > 0
            Select Case key
                Case "name" : _name.HasError = has
                Case "unit" : _unit.HasError = has
                Case "category" : _category.HasError = has
                Case "price" : _price.HasError = has
                Case "stock" : _stock.HasError = has
                Case "low" : _low.HasError = has
            End Select
        End Sub

        ' ---- Image -------------------------------------------------------------
        Private Sub ChooseImage(sender As Object, e As EventArgs)
            Using dlg As New OpenFileDialog() With {
                .Title = "Choose a product picture",
                .Filter = "Pictures (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp"}
                If dlg.ShowDialog(Me) <> DialogResult.OK Then Return
                Try
                    Using img = Image.FromFile(dlg.FileName)
                    End Using
                Catch
                    _formError.Text = "That file is not a picture this app can open."
                    Return
                End Try
                _pickedImageFile = dlg.FileName
                _formError.Text = ""
                UpdateThumb()
            End Using
        End Sub

        Private Sub UpdateThumb()
            Dim img As Image = Nothing
            If _pickedImageFile.Length > 0 Then
                Try
                    Using src = Image.FromFile(_pickedImageFile)
                        img = New Bitmap(src)
                    End Using
                Catch
                    img = Nothing
                End Try
            ElseIf _imagePath.Length > 0 Then
                img = ProductService.LoadImage(_imagePath)
            End If
            _thumb.SetImage(img)
            _removeImage.Visible = img IsNot Nothing
            _chooseImage.Text = If(img Is Nothing, "Choose image", "Change image")
            _chooseImage.Width = _chooseImage.PreferredWidth()
            _removeImage.Left = _chooseImage.Right + Theme.Dpi(8)
        End Sub

        ' ---- Save --------------------------------------------------------------
        Private Async Sub OnSave(sender As Object, e As EventArgs)
            For Each k In _errors.Keys.ToList()
                SetError(k, "")
            Next
            _formError.Text = ""

            ' Parse the numbers first (format errors are local).
            Dim bad As New Dictionary(Of String, String)
            Dim price As Decimal, stock As Integer, low As Integer
            If _price.Text.Trim().Length = 0 Then
                bad("price") = "Enter the price."
            ElseIf Not Decimal.TryParse(_price.Text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, price) Then
                bad("price") = "Enter a price like 45.00."
            End If
            If _stock.Text.Trim().Length = 0 Then
                stock = 0
            ElseIf Not Integer.TryParse(_stock.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, stock) Then
                bad("stock") = "Use whole numbers only."
            End If
            If _low.Text.Trim().Length = 0 Then
                bad("low") = "Enter a number (0 turns the warning off)."
            ElseIf Not Integer.TryParse(_low.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, low) Then
                bad("low") = "Use whole numbers only."
            End If

            Dim p = _product.Clone()
            p.Name = _name.Text
            p.Unit = _unit.Text
            Dim cat = TryCast(_category.SelectedItem, Category)
            p.CategoryId = If(cat Is Nothing, 0, cat.CategoryId)
            p.CategoryName = If(cat Is Nothing, "", cat.Name)
            If Not bad.ContainsKey("price") Then p.Price = price
            If Not bad.ContainsKey("stock") Then p.StockQty = stock
            If Not bad.ContainsKey("low") Then p.LowStockLevel = low
            p.IsVatable = _vat.Checked
            p.IsActive = If(_isNew, True, _active.Checked)

            _save.Enabled = False
            _save.Text = "Saving..."
            Try
                Dim picked = _pickedImageFile
                Dim keepPath = _imagePath
                Dim result = Await Task.Run(
                    Function()
                        Dim errs = ProductService.Validate(p)
                        For Each kv In bad
                            errs(kv.Key) = kv.Value
                        Next
                        If errs.Count > 0 Then Return errs
                        p.ImagePath = If(picked.Length > 0, ProductService.ImportImage(picked), keepPath)
                        ProductService.Save(p)
                        Return errs
                    End Function)
                If IsDisposed Then Return
                If result.Count > 0 Then
                    For Each kv In result
                        SetError(kv.Key, kv.Value)
                    Next
                    FocusFirstError(result.Keys)
                    Return
                End If
                _SavedProduct = p
                DialogResult = DialogResult.OK
            Catch ex As Exception
                If IsDisposed Then Return
                _formError.Text = If(TypeOf ex Is IO.IOException, "Couldn't copy the picture. " & ex.Message, Db.FriendlyMessage(ex))
            Finally
                If Not IsDisposed AndAlso DialogResult <> DialogResult.OK Then
                    _save.Enabled = True
                    _save.Text = If(_isNew, "Add product", "Save changes")
                End If
            End Try
        End Sub

        Private Sub FocusFirstError(keys As IEnumerable(Of String))
            For Each k In {"name", "category", "unit", "price", "stock", "low"}
                If keys.Contains(k) Then
                    Select Case k
                        Case "name" : _name.FocusInput()
                        Case "category" : _category.Focus()
                        Case "unit" : _unit.FocusInput()
                        Case "price" : _price.FocusInput()
                        Case "stock" : _stock.FocusInput()
                        Case "low" : _low.FocusInput()
                    End Select
                    Return
                End If
            Next
        End Sub

        ''' <summary>Rounded picture preview; shows a picture icon when empty.</summary>
        Private NotInheritable Class ImageTile
            Inherits Control

            Private _img As Image

            Public Sub New()
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                SetStyle(ControlStyles.Selectable, False)
            End Sub

            Public Sub SetImage(img As Image)
                If _img IsNot Nothing Then _img.Dispose()
                _img = img
                Invalidate()
            End Sub

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g = e.Graphics
                g.Clear(Theme.BackOf(Me))
                Theme.HighQuality(g)
                Dim r As New RectangleF(0.5F, 0.5F, Width - 1.0F, Height - 1.0F)
                Using path = Theme.RoundedRect(r, Theme.Dpi(12))
                    If _img Is Nothing Then
                        Using b As New SolidBrush(Theme.Tint)
                            g.FillPath(b, path)
                        End Using
                        TextRenderer.DrawText(g, ChrW(&HE8B9), Theme.IconFont(16.0F), ClientRectangle, Theme.Accent,
                            TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                    Else
                        g.SetClip(path)
                        g.InterpolationMode = Drawing2D.InterpolationMode.HighQualityBicubic
                        ' Cover-fit
                        Dim s = Math.Max(Width / CSng(_img.Width), Height / CSng(_img.Height))
                        Dim w = _img.Width * s, h = _img.Height * s
                        g.DrawImage(_img, (Width - w) / 2.0F, (Height - h) / 2.0F, w, h)
                        g.ResetClip()
                    End If
                    Using p As New Pen(Theme.Border)
                        g.DrawPath(p, path)
                    End Using
                End Using
            End Sub

            Protected Overrides Sub Dispose(disposing As Boolean)
                If disposing AndAlso _img IsNot Nothing Then _img.Dispose()
                MyBase.Dispose(disposing)
            End Sub
        End Class

    End Class

End Namespace
