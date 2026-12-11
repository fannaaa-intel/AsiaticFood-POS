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

        ' ---- Users screen (Phase 10) -------------------------------------------

        ''' <summary>Every user with sale counts, admins first then by name.</summary>
        Public Shared Function GetAll() As List(Of UserListItem)
            Const sql As String =
                "SELECT u.user_id, u.full_name, u.username, u.role, u.is_active, u.created_at, " &
                "       (SELECT COUNT(*) FROM sales s WHERE s.user_id = u.user_id AND s.status = 'completed') AS sales, " &
                "       (SELECT MAX(s.sale_date) FROM sales s WHERE s.user_id = u.user_id AND s.status IN ('completed','voided')) AS last_sale " &
                "FROM users u ORDER BY u.is_active DESC, u.role = 'admin' DESC, u.full_name"
            Dim list As New List(Of UserListItem)
            Using conn = Db.OpenConnection(), cmd As New MySqlCommand(sql, conn), r = cmd.ExecuteReader()
                While r.Read()
                    list.Add(New UserListItem With {
                        .User = New User With {
                            .UserId = r.GetInt32("user_id"), .FullName = r.GetString("full_name"), .Username = r.GetString("username"),
                            .Role = User.ParseRole(r.GetString("role")), .IsActive = r.GetBoolean("is_active")},
                        .CreatedAt = r.GetDateTime("created_at"),
                        .SalesCount = Convert.ToInt32(r("sales")),
                        .LastSale = If(r.IsDBNull(r.GetOrdinal("last_sale")), CType(Nothing, DateTime?), r.GetDateTime("last_sale"))})
                End While
            End Using
            Return list
        End Function

        Public Shared Function UsernameTaken(conn As MySqlConnection, tx As MySqlTransaction, username As String, exceptUserId As Integer) As Boolean
            Using cmd As New MySqlCommand("SELECT COUNT(*) FROM users WHERE username = @u AND user_id <> @id", conn, tx)
                cmd.Parameters.AddWithValue("@u", username)
                cmd.Parameters.AddWithValue("@id", exceptUserId)
                Return Convert.ToInt64(cmd.ExecuteScalar()) > 0
            End Using
        End Function

        ''' <summary>Active admins other than exceptUserId, rows locked until the transaction ends.</summary>
        Public Shared Function OtherActiveAdmins(conn As MySqlConnection, tx As MySqlTransaction, exceptUserId As Integer) As Integer
            Using cmd As New MySqlCommand("SELECT user_id FROM users WHERE role = 'admin' AND is_active = 1 AND user_id <> @id FOR UPDATE", conn, tx)
                cmd.Parameters.AddWithValue("@id", exceptUserId)
                Dim n = 0
                Using r = cmd.ExecuteReader()
                    While r.Read()
                        n += 1
                    End While
                End Using
                Return n
            End Using
        End Function

        Public Shared Function Insert(conn As MySqlConnection, tx As MySqlTransaction, fullName As String, username As String,
                                      role As UserRole, hash As String, salt As String) As Integer
            Using cmd As New MySqlCommand(
                "INSERT INTO users (full_name, username, password_hash, password_salt, role, is_active) VALUES (@n, @u, @h, @s, @r, 1)", conn, tx)
                cmd.Parameters.AddWithValue("@n", fullName)
                cmd.Parameters.AddWithValue("@u", username)
                cmd.Parameters.AddWithValue("@h", hash)
                cmd.Parameters.AddWithValue("@s", salt)
                cmd.Parameters.AddWithValue("@r", If(role = UserRole.Admin, "admin", "cashier"))
                cmd.ExecuteNonQuery()
                Return CInt(cmd.LastInsertedId)
            End Using
        End Function

        Public Shared Sub UpdateProfile(conn As MySqlConnection, tx As MySqlTransaction, userId As Integer, fullName As String, username As String, role As UserRole)
            Using cmd As New MySqlCommand("UPDATE users SET full_name = @n, username = @u, role = @r WHERE user_id = @id", conn, tx)
                cmd.Parameters.AddWithValue("@n", fullName)
                cmd.Parameters.AddWithValue("@u", username)
                cmd.Parameters.AddWithValue("@r", If(role = UserRole.Admin, "admin", "cashier"))
                cmd.Parameters.AddWithValue("@id", userId)
                cmd.ExecuteNonQuery()
            End Using
        End Sub

        Public Shared Sub SetActive(conn As MySqlConnection, tx As MySqlTransaction, userId As Integer, active As Boolean)
            Using cmd As New MySqlCommand("UPDATE users SET is_active = @a WHERE user_id = @id", conn, tx)
                cmd.Parameters.AddWithValue("@a", If(active, 1, 0))
                cmd.Parameters.AddWithValue("@id", userId)
                cmd.ExecuteNonQuery()
            End Using
        End Sub

        Public Shared Sub SetPassword(userId As Integer, hash As String, salt As String)
            Using conn = Db.OpenConnection(), cmd As New MySqlCommand("UPDATE users SET password_hash = @h, password_salt = @s WHERE user_id = @id", conn)
                cmd.Parameters.AddWithValue("@h", hash)
                cmd.Parameters.AddWithValue("@s", salt)
                cmd.Parameters.AddWithValue("@id", userId)
                cmd.ExecuteNonQuery()
            End Using
        End Sub

        ''' <summary>Fresh copy of one user (role and active flag as stored now).</summary>
        Public Shared Function GetById(conn As MySqlConnection, tx As MySqlTransaction, userId As Integer) As User
            Using cmd As New MySqlCommand("SELECT user_id, full_name, username, role, is_active FROM users WHERE user_id = @id FOR UPDATE", conn, tx)
                cmd.Parameters.AddWithValue("@id", userId)
                Using r = cmd.ExecuteReader()
                    If Not r.Read() Then Return Nothing
                    Return New User With {
                        .UserId = r.GetInt32("user_id"), .FullName = r.GetString("full_name"), .Username = r.GetString("username"),
                        .Role = User.ParseRole(r.GetString("role")), .IsActive = r.GetBoolean("is_active")}
                End Using
            End Using
        End Function

    End Class

    ''' <summary>A row on the Users screen.</summary>
    Public NotInheritable Class UserListItem
        Public Property User As User
        Public Property CreatedAt As DateTime
        Public Property SalesCount As Integer
        Public Property LastSale As DateTime?
    End Class

End Namespace
