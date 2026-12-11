Namespace Models

    ''' <summary>One line in the cart. Price and name are copied from the product when added.</summary>
    Public NotInheritable Class CartItem
        Public Property ProductId As Integer
        Public Property Name As String = ""
        Public Property Unit As String = ""
        Public Property UnitPrice As Decimal
        Public Property Qty As Integer
        Public Property IsVatable As Boolean = True
        ''' <summary>Stock on hand when last loaded; Qty may not go above it.</summary>
        Public Property StockAvailable As Integer
        Public Property ImagePath As String = ""

        Public ReadOnly Property LineTotal As Decimal
            Get
                Return UnitPrice * Qty
            End Get
        End Property
    End Class

    Public Enum CartAddResult
        Added
        ''' <summary>Qty is already equal to the stock on hand.</summary>
        AtStockLimit
        OutOfStock
    End Enum

    ''' <summary>
    ''' The current order. Never lets a quantity go above the stock on hand
    ''' (plan.md test: "Selling more than stock is blocked").
    ''' Raises Changed after every change.
    ''' </summary>
    Public NotInheritable Class Cart

        Private ReadOnly _items As New List(Of CartItem)

        Public Event Changed As EventHandler

        Public ReadOnly Property Items As IReadOnlyList(Of CartItem)
            Get
                Return _items
            End Get
        End Property

        Public ReadOnly Property IsEmpty As Boolean
            Get
                Return _items.Count = 0
            End Get
        End Property

        ''' <summary>Total number of pieces (sum of quantities).</summary>
        Public ReadOnly Property PieceCount As Integer
            Get
                Return _items.Sum(Function(i) i.Qty)
            End Get
        End Property

        Public Function Find(productId As Integer) As CartItem
            Return _items.FirstOrDefault(Function(i) i.ProductId = productId)
        End Function

        ''' <summary>Adds one piece of a product (or one more of an existing line).</summary>
        Public Function Add(p As Product) As CartAddResult
            If p.StockQty <= 0 Then Return CartAddResult.OutOfStock
            Dim line = Find(p.ProductId)
            If line Is Nothing Then
                _items.Add(New CartItem With {
                    .ProductId = p.ProductId, .Name = p.Name, .Unit = p.Unit, .UnitPrice = p.Price,
                    .Qty = 1, .IsVatable = p.IsVatable, .StockAvailable = p.StockQty, .ImagePath = p.ImagePath})
            Else
                line.StockAvailable = p.StockQty
                If line.Qty >= line.StockAvailable Then Return CartAddResult.AtStockLimit
                line.Qty += 1
            End If
            RaiseEvent Changed(Me, EventArgs.Empty)
            Return CartAddResult.Added
        End Function

        ''' <summary>
        ''' Adds up to qty pieces of a product in one go (used by Recall), never
        ''' above stock. Returns how many were actually added.
        ''' </summary>
        Public Function AddQuantity(p As Product, qty As Integer) As Integer
            If qty <= 0 OrElse p.StockQty <= 0 Then Return 0
            Dim line = Find(p.ProductId)
            If line Is Nothing Then
                line = New CartItem With {
                    .ProductId = p.ProductId, .Name = p.Name, .Unit = p.Unit, .UnitPrice = p.Price,
                    .Qty = 0, .IsVatable = p.IsVatable, .StockAvailable = p.StockQty, .ImagePath = p.ImagePath}
                _items.Add(line)
            End If
            line.StockAvailable = p.StockQty
            Dim added = Math.Max(0, Math.Min(qty, line.StockAvailable - line.Qty))
            line.Qty += added
            If line.Qty = 0 Then _items.Remove(line)
            RaiseEvent Changed(Me, EventArgs.Empty)
            Return added
        End Function

        ''' <summary>One more of a line. Returns False at the stock limit.</summary>
        Public Function Increase(productId As Integer) As Boolean
            Dim line = Find(productId)
            If line Is Nothing OrElse line.Qty >= line.StockAvailable Then Return False
            line.Qty += 1
            RaiseEvent Changed(Me, EventArgs.Empty)
            Return True
        End Function

        ''' <summary>One less; the line is removed when it reaches 0.</summary>
        Public Sub Decrease(productId As Integer)
            Dim line = Find(productId)
            If line Is Nothing Then Return
            line.Qty -= 1
            If line.Qty <= 0 Then _items.Remove(line)
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        Public Sub Remove(productId As Integer)
            Dim line = Find(productId)
            If line Is Nothing Then Return
            _items.Remove(line)
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        Public Sub Clear()
            If _items.Count = 0 Then Return
            _items.Clear()
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        ''' <summary>
        ''' Refreshes stock (and price/name) from freshly loaded products. Lines
        ''' whose product is gone, inactive or out of stock are removed; quantities
        ''' above the new stock are lowered. Returns the names of lines that changed.
        ''' </summary>
        Public Function SyncWith(products As IEnumerable(Of Product)) As List(Of String)
            Dim changedNames As New List(Of String)
            Dim byId = products.ToDictionary(Function(p) p.ProductId)
            For Each line In _items.ToList()
                Dim p As Product = Nothing
                If Not byId.TryGetValue(line.ProductId, p) OrElse Not p.IsSellable OrElse p.StockQty <= 0 Then
                    _items.Remove(line)
                    changedNames.Add(line.Name)
                    Continue For
                End If
                line.StockAvailable = p.StockQty
                line.UnitPrice = p.Price
                line.Name = p.Name
                line.IsVatable = p.IsVatable
                line.ImagePath = p.ImagePath
                If line.Qty > p.StockQty Then
                    line.Qty = p.StockQty
                    changedNames.Add(line.Name)
                End If
            Next
            RaiseEvent Changed(Me, EventArgs.Empty)
            Return changedNames
        End Function

    End Class

End Namespace
