Imports System.IO
Imports AsiaticPOS.Data
Imports AsiaticPOS.Models

Namespace Services

    ''' <summary>
    ''' Product and category rules (plan.md Phase 4): validation, save, and
    ''' "deactivate instead of delete" once a product is used in sales.
    ''' Screens call this; it calls the repos.
    ''' </summary>
    Public NotInheritable Class ProductService

        Private Sub New()
        End Sub

        Public Const MaxPrice As Decimal = 999999.99D
        Public Const MaxStock As Integer = 1000000
        Public Const ImageFolder As String = "ProductImages"

        ''' <summary>
        ''' Checks a product before saving. Returns field key -> plain message
        ''' (keys: name, unit, category, price, stock, low). Empty = valid.
        ''' Also checks that the name + unit is not already used.
        ''' </summary>
        Public Shared Function Validate(p As Product) As Dictionary(Of String, String)
            Dim errors As New Dictionary(Of String, String)
            p.Name = If(p.Name, "").Trim()
            p.Unit = If(p.Unit, "").Trim()

            If p.Name.Length = 0 Then
                errors("name") = "Enter the product name."
            ElseIf p.Name.Length > 120 Then
                errors("name") = "Keep the name under 120 characters."
            End If
            If p.Unit.Length = 0 Then
                errors("unit") = "Enter the unit, e.g. pack or bottle."
            ElseIf p.Unit.Length > 40 Then
                errors("unit") = "Keep the unit under 40 characters."
            End If
            If p.CategoryId <= 0 Then errors("category") = "Choose a category."
            If p.Price <= 0D Then
                errors("price") = "Price must be more than ₱0.00."
            ElseIf p.Price > MaxPrice Then
                errors("price") = "Price is too high."
            ElseIf Decimal.Round(p.Price, 2) <> p.Price Then
                errors("price") = "Use at most 2 decimal places."
            End If
            If p.StockQty < 0 Then
                errors("stock") = "Stock can't be below 0."
            ElseIf p.StockQty > MaxStock Then
                errors("stock") = "Stock is too high."
            End If
            If p.LowStockLevel < 0 Then
                errors("low") = "Low-stock level can't be below 0."
            ElseIf p.LowStockLevel > MaxStock Then
                errors("low") = "Low-stock level is too high."
            End If

            If Not errors.ContainsKey("name") AndAlso Not errors.ContainsKey("unit") AndAlso
               ProductRepo.NameUnitTaken(p.Name, p.Unit, p.ProductId) Then
                errors("name") = $"""{p.Name}"" ({p.Unit}) already exists."
            End If
            Return errors
        End Function

        ''' <summary>Inserts or updates. Call Validate first. Returns the product id.</summary>
        Public Shared Function Save(p As Product) As Integer
            If Not Session.IsAdmin Then Throw New InvalidOperationException("Only an admin can change products.")
            If p.ProductId = 0 Then
                p.ProductId = ProductRepo.Insert(p)
            Else
                ProductRepo.Update(p)
            End If
            Return p.ProductId
        End Function

        ''' <summary>What the remove action does for this product.</summary>
        Public Enum RemoveAction
            ''' <summary>Never sold: may be deleted for good.</summary>
            Delete
            ''' <summary>Used in sales: can only be hidden (kept for old receipts).</summary>
            Deactivate
            ''' <summary>Already inactive: can be brought back.</summary>
            Activate
        End Enum

        Public Shared Function RemoveActionFor(p As Product) As RemoveAction
            If Not p.IsActive Then Return RemoveAction.Activate
            Return If(p.UsedInSales, RemoveAction.Deactivate, RemoveAction.Delete)
        End Function

        ''' <summary>
        ''' Deletes the product if it has never been sold, otherwise deactivates
        ''' it. Returns True when it was deleted, False when it was deactivated.
        ''' </summary>
        Public Shared Function DeleteOrDeactivate(productId As Integer) As Boolean
            If Not Session.IsAdmin Then Throw New InvalidOperationException("Only an admin can remove products.")
            If ProductRepo.DeleteIfUnused(productId) Then Return True
            ProductRepo.SetActive(productId, False)
            Return False
        End Function

        ' ---- Images (optional, plan.md Phase 4) --------------------------------

        ''' <summary>Absolute path for a stored relative image path ("" when none or missing).</summary>
        Public Shared Function ResolveImage(relativePath As String) As String
            If String.IsNullOrWhiteSpace(relativePath) Then Return ""
            Dim full = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, relativePath)
            Return If(File.Exists(full), full, "")
        End Function

        ''' <summary>Copies a picked image into the app's ProductImages folder; returns the relative path.</summary>
        Public Shared Function ImportImage(sourceFile As String) As String
            Dim folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ImageFolder)
            Directory.CreateDirectory(folder)
            Dim ext = Path.GetExtension(sourceFile).ToLowerInvariant()
            Dim name = Guid.NewGuid().ToString("N") & ext
            File.Copy(sourceFile, Path.Combine(folder, name))
            Return Path.Combine(ImageFolder, name)
        End Function

        ''' <summary>Loads an image without locking the file (Nothing if unreadable).</summary>
        Public Shared Function LoadImage(relativePath As String) As Image
            Dim full = ResolveImage(relativePath)
            If full.Length = 0 Then Return Nothing
            Try
                Using fs As New FileStream(full, FileMode.Open, FileAccess.Read), img = Image.FromStream(fs)
                    Return New Bitmap(img)
                End Using
            Catch
                Return Nothing
            End Try
        End Function

        ' ---- Categories --------------------------------------------------------

        ''' <summary>Validates a category name; returns "" when OK.</summary>
        Public Shared Function ValidateCategoryName(name As String, exceptCategoryId As Integer) As String
            name = If(name, "").Trim()
            If name.Length = 0 Then Return "Enter a category name."
            If name.Length > 60 Then Return "Keep it under 60 characters."
            If CategoryRepo.NameTaken(name, exceptCategoryId) Then Return $"""{name}"" already exists."
            Return ""
        End Function

    End Class

End Namespace
