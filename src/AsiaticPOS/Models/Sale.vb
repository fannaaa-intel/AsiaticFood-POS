Imports AsiaticPOS.Services

Namespace Models

    ''' <summary>payments.method</summary>
    Public Enum PaymentMethod
        Cash
        GCash
    End Enum

    ''' <summary>What the customer handed over (from the payment dialog).</summary>
    Public NotInheritable Class PaymentInput
        Public Property Method As PaymentMethod = PaymentMethod.Cash
        ''' <summary>Cash: amount handed over. GCash: always equal to the total.</summary>
        Public Property AmountTendered As Decimal
        ''' <summary>GCash reference number (required for GCash, empty for cash).</summary>
        Public Property ReferenceNo As String = ""
    End Class

    ''' <summary>One printed receipt line (snapshot of sale_items).</summary>
    Public NotInheritable Class ReceiptLine
        Public Property Name As String = ""
        Public Property Qty As Integer
        Public Property Price As Decimal
        Public Property LineTotal As Decimal
    End Class

    ''' <summary>Which header a printed receipt carries (plan.md: reprints say REPRINT, void slips say VOID).</summary>
    Public Enum ReceiptKind
        Original
        Reprint
        Void
    End Enum

    ''' <summary>Everything a receipt needs, filled in by checkout (and later by reprint).</summary>
    Public NotInheritable Class ReceiptData
        Public Property SaleId As Integer
        Public Property ReceiptNo As String = ""
        Public Property SaleDate As DateTime
        Public Property CashierName As String = ""
        Public Property Lines As New List(Of ReceiptLine)
        Public Property Totals As New SaleTotals()
        Public Property DiscountIdNumber As String = ""
        Public Property DiscountCustomerName As String = ""
        Public Property Method As PaymentMethod = PaymentMethod.Cash
        Public Property AmountTendered As Decimal
        Public Property ChangeAmount As Decimal
        Public Property ReferenceNo As String = ""
        ''' <summary>Set for a voided sale (printed on the VOID slip).</summary>
        Public Property Void As VoidInfo
    End Class

    ''' <summary>sales.status</summary>
    Public Enum SaleStatus
        Completed
        Held
        Voided
    End Enum

    ''' <summary>Who voided a sale, when and why (voids row).</summary>
    Public NotInheritable Class VoidInfo
        Public Property Reason As String = ""
        Public Property Notes As String = ""
        Public Property RequestedBy As String = ""
        Public Property ApprovedBy As String = ""
        Public Property VoidedAt As DateTime
    End Class

    ''' <summary>One row in Sales history.</summary>
    Public NotInheritable Class SaleListItem
        Public Property SaleId As Integer
        Public Property ReceiptNo As String = ""
        Public Property SaleDate As DateTime
        Public Property UserId As Integer
        Public Property CashierName As String = ""
        Public Property ItemCount As Integer
        Public Property PieceCount As Integer
        Public Property Total As Decimal
        Public Property Status As SaleStatus
        Public Property Method As PaymentMethod
        Public Property DiscountType As Services.DiscountType
    End Class

    ''' <summary>A sale with everything the detail panel, reprint and void need.</summary>
    Public NotInheritable Class SaleDetail
        Public Property Receipt As New ReceiptData()
        Public Property Status As SaleStatus
        Public Property UserId As Integer
        ''' <summary>sales.day_close_id is set (the Z reading included this sale).</summary>
        Public Property DayCloseId As Integer
        ''' <summary>A Z reading exists for this sale's business date.</summary>
        Public Property DayClosed As Boolean
    End Class

    ''' <summary>A held order as listed in the Recall dialog.</summary>
    Public NotInheritable Class HeldSaleSummary
        Public Property SaleId As Integer
        Public Property HeldAt As DateTime
        Public Property CashierName As String = ""
        Public Property ItemCount As Integer
        Public Property PieceCount As Integer
        Public Property Total As Decimal
        ''' <summary>First few product names, for recognising the order.</summary>
        Public Property Preview As String = ""
        Public Property DiscountType As DiscountType = DiscountType.None
    End Class

    ''' <summary>A held order loaded back for the cart.</summary>
    Public NotInheritable Class HeldSale
        Public Property SaleId As Integer
        ''' <summary>(product id, qty) in the order they were added.</summary>
        Public Property Lines As New List(Of (ProductId As Integer, Qty As Integer))
        Public Property Discount As New DiscountInput()
    End Class

End Namespace
