Imports AsiaticPOS.Models
Imports MySql.Data.MySqlClient

Namespace Data

    ''' <summary>A user row plus the stored hash and salt, for the login check only.</summary>
    Public NotInheritable Class UserCredentials
        Public Property User As User
        Public Property PasswordHash As String = ""
        Public Property PasswordSalt As String = ""
    End Class

    ''' <summary>Reads and writes the users table. Parameterized queries only.</summary>
    Public NotInheritable Class UserRepo

        Private Sub New()
        End Sub

        ''' <summary>The user with this username (active or not), or Nothing.</summary>
        Public Shared Function FindCredentials(username As String) As UserCredentials
            Const sql As String =
                "SELECT user_id, full_name, username, password_hash, password_salt, role, is_active " &
                "FROM users WHERE username = @username LIMIT 1"
            Using conn = Db.OpenConnection(), cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@username", username)
                Using r = cmd.ExecuteReader()
                    If Not r.Read() Then Return Nothing
                    Return New UserCredentials With {
                        .User = New User With {
                            .UserId = r.GetInt32("user_id"),
                            .FullName = r.GetString("full_name"),
                            .Username = r.GetString("username"),
                            .Role = User.ParseRole(r.GetString("role")),
                            .IsActive = r.GetBoolean("is_active")},
                        .PasswordHash = r.GetString("password_hash"),
                        .PasswordSalt = r.GetString("password_salt")}
                End Using
            End Using
        End Function

    End Class

End Namespace
