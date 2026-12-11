Namespace Models

    ''' <summary>
    ''' One business day summarized (X reading on demand, Z reading at day close).
    ''' Net = completed sales; voided sales are counted separately ("sales minus voids").
    ''' </summary>
    Public NotInheritable Class DayReading
        Public Property BusinessDate As DateTime
        ''' <summary>Completed receipts.</summary>
        Public Property TransactionCount As Integer
        ''' <summary>Sum of subtotals (VAT-inclusive, before discounts) of completed sales.</summary>
        Public Property GrossSales As Decimal
        ''' <summary>Senior/PWD 20% and manual discounts.</summary>
        Public Property TotalDiscounts As Decimal
        ''' <summary>VAT removed for senior/PWD sales (not a discount, but lowers the total).</summary>
        Public Property LessVat As Decimal
        Public Property VatableSales As Decimal
        Public Property TotalVat As Decimal
        Public Property VatExemptSales As Decimal
        Public Property NetSales As Decimal
        Public Property CashTotal As Decimal
        Public Property CashCount As Integer
        Public Property GCashTotal As Decimal
        Public Property GCashCount As Integer
        Public Property VoidCount As Integer
        Public Property VoidTotal As Decimal
        Public Property SeniorCount As Integer
        Public Property SeniorAmount As Decimal
        Public Property PwdCount As Integer
        Public Property PwdAmount As Decimal
        Public Property ManualCount As Integer
        Public Property ManualAmount As Decimal
        Public Property FirstReceipt As String = ""
        Public Property LastReceipt As String = ""
        Public Property ByCashier As New List(Of CashierRow)
        ''' <summary>Set when the day has a Z reading.</summary>
        Public Property DayCloseId As Integer
        Public Property ClosedAt As DateTime
        Public Property ClosedBy As String = ""

        Public ReadOnly Property IsClosed As Boolean
            Get
                Return DayCloseId > 0
            End Get
        End Property
    End Class

    ''' <summary>Daily sales report row.</summary>
    Public NotInheritable Class DailyRow
        Public Property Day As DateTime
        Public Property Receipts As Integer
        Public Property Gross As Decimal
        Public Property Discounts As Decimal
        Public Property Vat As Decimal
        Public Property Net As Decimal
        Public Property VoidCount As Integer
        Public Property VoidTotal As Decimal
        Public Property Closed As Boolean
    End Class

    Public NotInheritable Class BestSellerRow
        Public Property ProductName As String = ""
        Public Property Qty As Integer
        Public Property Amount As Decimal
        Public Property Receipts As Integer
    End Class

    Public NotInheritable Class CashierRow
        Public Property Name As String = ""
        Public Property Receipts As Integer
        Public Property Net As Decimal
        Public Property VoidCount As Integer
        Public Property VoidTotal As Decimal
    End Class

    Public NotInheritable Class PaymentRow
        Public Property Method As String = ""
        Public Property Receipts As Integer
        Public Property Amount As Decimal
    End Class

    Public NotInheritable Class VoidRow
        Public Property ReceiptNo As String = ""
        Public Property SaleDate As DateTime
        Public Property VoidedAt As DateTime
        Public Property Cashier As String = ""
        Public Property Reason As String = ""
        Public Property Notes As String = ""
        Public Property RequestedBy As String = ""
        Public Property ApprovedBy As String = ""
        Public Property Amount As Decimal
    End Class

    Public NotInheritable Class DayCloseRow
        Public Property DayCloseId As Integer
        Public Property BusinessDate As DateTime
        Public Property ClosedAt As DateTime
        Public Property ClosedBy As String = ""
        Public Property NetSales As Decimal
        Public Property TransactionCount As Integer
        Public Property VoidCount As Integer
        Public Property FirstReceipt As String = ""
        Public Property LastReceipt As String = ""
    End Class

    ''' <summary>All report tables for one date range.</summary>
    Public NotInheritable Class ReportData
        Public Property FromDate As DateTime
        ''' <summary>Exclusive.</summary>
        Public Property ToDate As DateTime
        Public Property Summary As New DayReading()
        Public Property Daily As New List(Of DailyRow)
        Public Property BestSellers As New List(Of BestSellerRow)
        Public Property Cashiers As New List(Of CashierRow)
        Public Property Payments As New List(Of PaymentRow)
        Public Property Voids As New List(Of VoidRow)
        Public Property DayCloses As New List(Of DayCloseRow)
    End Class

End Namespace
