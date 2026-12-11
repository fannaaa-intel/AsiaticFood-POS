Imports AsiaticPOS.Models

Namespace Services

    ''' <summary>The signed-in user for this run of the app.</summary>
    Public NotInheritable Class Session

        Private Sub New()
        End Sub

        Private Shared _user As User

        Public Shared ReadOnly Property CurrentUser As User
            Get
                Return _user
            End Get
        End Property

        Public Shared ReadOnly Property IsSignedIn As Boolean
            Get
                Return _user IsNot Nothing
            End Get
        End Property

        Public Shared ReadOnly Property IsAdmin As Boolean
            Get
                Return _user IsNot Nothing AndAlso _user.Role = UserRole.Admin
            End Get
        End Property

        ''' <summary>True when userId is the signed-in user.</summary>
        Public Shared Function IsCurrent(userId As Integer) As Boolean
            Return _user IsNot Nothing AndAlso _user.UserId = userId
        End Function

        Public Shared Sub SignIn(user As User)
            If user Is Nothing Then Throw New ArgumentNullException(NameOf(user))
            _user = user
        End Sub

        Public Shared Sub SignOut()
            _user = Nothing
        End Sub

    End Class

End Namespace
