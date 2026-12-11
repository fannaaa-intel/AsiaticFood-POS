Imports AsiaticPOS.Models

Namespace Services

    ''' <summary>Screen keys used by the sidebar and MainForm.ShowView.</summary>
    Public NotInheritable Class Screens
        Private Sub New()
        End Sub
        Public Const Dashboard As String = "dashboard"
        Public Const Pos As String = "pos"
        Public Const Sales As String = "sales"
        Public Const Products As String = "products"
        Public Const Reports As String = "reports"
        Public Const Users As String = "users"
        Public Const Settings As String = "settings"
    End Class

    ''' <summary>
    ''' The role table from plan.md section 4, in one place.
    ''' Admin: every screen. Cashier: Point of sale and Sales only.
    ''' </summary>
    Public NotInheritable Class RoleAccess

        Private Sub New()
        End Sub

        Private Shared ReadOnly CashierScreens As New HashSet(Of String) From {Screens.Pos, Screens.Sales}

        Public Shared Function CanOpen(role As UserRole, screenKey As String) As Boolean
            If role = UserRole.Admin Then Return True
            Return CashierScreens.Contains(screenKey)
        End Function

        ''' <summary>Only admins approve voids (cashiers may request one).</summary>
        Public Shared Function CanApproveVoid(role As UserRole) As Boolean
            Return role = UserRole.Admin
        End Function

        ''' <summary>Admins see every sale in history; cashiers see their own.</summary>
        Public Shared Function SeesAllSales(role As UserRole) As Boolean
            Return role = UserRole.Admin
        End Function

    End Class

End Namespace
