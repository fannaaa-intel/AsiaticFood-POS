Namespace Models

    ''' <summary>Roles from plan.md section 4 (users.role ENUM('admin','cashier')).</summary>
    Public Enum UserRole
        Admin
        Cashier
    End Enum

    ''' <summary>A POS user. Never carries the password hash or salt.</summary>
    Public NotInheritable Class User
        Public Property UserId As Integer
        Public Property FullName As String = ""
        Public Property Username As String = ""
        Public Property Role As UserRole = UserRole.Cashier
        Public Property IsActive As Boolean = True

        ''' <summary>"Admin" / "Cashier", for display.</summary>
        Public ReadOnly Property RoleText As String
            Get
                Return If(Role = UserRole.Admin, "Admin", "Cashier")
            End Get
        End Property

        ''' <summary>First word of the full name (for greetings).</summary>
        Public ReadOnly Property FirstName As String
            Get
                Dim parts = FullName.Split(New Char() {" "c}, StringSplitOptions.RemoveEmptyEntries)
                Return If(parts.Length = 0, Username, parts(0))
            End Get
        End Property

        Public Shared Function ParseRole(value As String) As UserRole
            Return If(String.Equals(value, "admin", StringComparison.OrdinalIgnoreCase), UserRole.Admin, UserRole.Cashier)
        End Function
    End Class

End Namespace
