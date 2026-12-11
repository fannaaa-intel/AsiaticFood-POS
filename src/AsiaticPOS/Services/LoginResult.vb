Imports AsiaticPOS.Models

Namespace Services

    ''' <summary>Which input an error belongs to (so the screen can mark it).</summary>
    Public Enum LoginField
        None
        Username
        Password
        Both
    End Enum

    ''' <summary>Outcome of AuthService.Login.</summary>
    Public NotInheritable Class LoginResult
        Public Property Success As Boolean
        Public Property User As User
        Public Property Message As String = ""
        Public Property Field As LoginField = LoginField.None

        Public Shared Function Ok(user As User) As LoginResult
            Return New LoginResult With {.Success = True, .User = user}
        End Function

        Public Shared Function Fail(message As String, field As LoginField) As LoginResult
            Return New LoginResult With {.Success = False, .Message = message, .Field = field}
        End Function
    End Class

End Namespace
