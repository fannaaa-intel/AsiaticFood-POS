Namespace Models

    ''' <summary>Stock state for badges (plan.md: Warning = low stock, Danger = out of stock).</summary>
    Public Enum StockState
        Ok
        Low
        Out
    End Enum

    ''' <summary>A row of the products table (plus its category name for display).</summary>
    Public NotInheritable Class Product
        Public Property ProductId As Integer
        Public Property CategoryId As Integer
        Public Property CategoryName As String = ""
        Public Property CategoryActive As Boolean = True
        Public Property Name As String = ""
        Public Property Unit As String = "pc"
        Public Property Price As Decimal
        Public Property StockQty As Integer
        Public Property LowStockLevel As Integer = 10
        Public Property IsVatable As Boolean = True
        ''' <summary>Path relative to the app folder (e.g. ProductImages\abc.png), or empty.</summary>
        Public Property ImagePath As String = ""
        Public Property IsActive As Boolean = True
        ''' <summary>True when any sale line points at this product (then it can only be deactivated).</summary>
        Public Property UsedInSales As Boolean

        Public ReadOnly Property Stock As StockState
            Get
                If StockQty <= 0 Then Return StockState.Out
                If StockQty <= LowStockLevel Then Return StockState.Low
                Return StockState.Ok
            End Get
        End Property

        ''' <summary>Can be sold now: product and its category are on (stock is checked separately).</summary>
        Public ReadOnly Property IsSellable As Boolean
            Get
                Return IsActive AndAlso CategoryActive
            End Get
        End Property

        Public Function Clone() As Product
            Return DirectCast(MemberwiseClone(), Product)
        End Function
    End Class

    ''' <summary>A row of the categories table, with how many products use it.</summary>
    Public NotInheritable Class Category
        Public Property CategoryId As Integer
        Public Property Name As String = ""
        Public Property IsActive As Boolean = True
        Public Property ProductCount As Integer

        Public Overrides Function ToString() As String
            Return Name
        End Function
    End Class

End Namespace
