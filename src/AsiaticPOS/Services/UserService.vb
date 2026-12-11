Imports System.Text.RegularExpressions
Imports AsiaticPOS.Data
Imports AsiaticPOS.Models
Imports MySql.Data.MySqlClient

Namespace Services

    ''' <summary>Outcome of a user change. Field names the input to highlight ("name", "username", "password", "confirm", "current", "").</summary>
    Public NotInheritable Class UserResult
        Public Property Success As Boolean
        Public Property ErrorMessage As String = ""
        Public Property Field As String = ""
        Public Property UserId As Integer

        Friend Shared Function Fail(message As String, Optional field As String = "") As UserResult
            Return New UserResult With {.ErrorMessage = message, .Field = field}
        End Function

        Friend Shared Function Ok(Optional userId As Integer = 0) As UserResult
            Return New UserResult With {.Success = True, .UserId = userId}
        End Function
    End Class

    ''' <summary>
    ''' User management (plan.md screen 11, admin only) and changing your own password.
    ''' Rules: usernames are unique (letters, digits, . _ -); passwords have at least
    ''' 6 characters and are not the username; nobody can deactivate or demote
    ''' themselves; there is always at least one active admin. Users are never
    ''' deleted (their sales point to them) - they are deactivated instead.
    ''' </summary>
    Public NotInheritable Class UserService

        Private Sub New()
        End Sub

        Public Const MinPasswordLength As Integer = 6
        Private Shared ReadOnly UsernamePattern As New Regex("^[A-Za-z0-9._-]{3,50}$")

        Public Shared Function CheckPasswordRules(password As String, username As String) As String
            If String.IsNullOrEmpty(password) Then Return "Enter a password."
            If password.Length < MinPasswordLength Then Return $"Use at least {MinPasswordLength} characters."
            If password.Length > 100 Then Return "That password is too long."
            If String.Equals(password, If(username, ""), StringComparison.OrdinalIgnoreCase) Then Return "The password can't be the same as the username."
            Return ""
        End Function

        Private Shared Function CheckProfile(fullName As String, username As String) As UserResult
            If fullName.Length = 0 Then Return UserResult.Fail("Enter the person's name.", "name")
            If fullName.Length > 100 Then Return UserResult.Fail("The name is too long.", "name")
            If username.Length = 0 Then Return UserResult.Fail("Enter a username.", "username")
            If Not UsernamePattern.IsMatch(username) Then
                Return UserResult.Fail("Use 3–50 letters, numbers, dots, dashes or underscores (no spaces).", "username")
            End If
            Return Nothing
        End Function

        Private Shared Function Run(work As Func(Of MySqlConnection, MySqlTransaction, UserResult)) As UserResult
            Try
                Using conn = Db.OpenConnection(), tx = conn.BeginTransaction()
                    Dim res As UserResult
                    Try
                        res = work(conn, tx)
                    Catch
                        Try
                            tx.Rollback()
                        Catch
                        End Try
                        Throw
                    End Try
                    If res.Success Then tx.Commit() Else tx.Rollback()
                    Return res
                End Using
            Catch ex As MySqlException When ex.Number = 1062
                Return UserResult.Fail("That username is already taken.", "username")
            Catch ex As Exception
                Return UserResult.Fail(Db.FriendlyMessage(ex))
            End Try
        End Function

        Private Const AdminOnly As String = "Only an admin can manage users."

        Public Shared Function AddUser(fullName As String, username As String, role As UserRole, password As String, confirm As String) As UserResult
            If Not Session.IsAdmin Then Return UserResult.Fail(AdminOnly)
            fullName = If(fullName, "").Trim()
            username = If(username, "").Trim()
            Dim bad = CheckProfile(fullName, username)
            If bad IsNot Nothing Then Return bad
            Dim p = CheckPasswordRules(password, username)
            If p.Length > 0 Then Return UserResult.Fail(p, "password")
            If password <> confirm Then Return UserResult.Fail("The two passwords don't match.", "confirm")
            Return Run(Function(conn, tx)
                           If UserRepo.UsernameTaken(conn, tx, username, 0) Then Return UserResult.Fail("That username is already taken.", "username")
                           Dim salt = AuthService.NewSalt()
                           Dim id = UserRepo.Insert(conn, tx, fullName, username, role, AuthService.HashPassword(password, salt), salt)
                           Return UserResult.Ok(id)
                       End Function)
        End Function

        ''' <summary>Name, username and role. An admin can't demote themselves; the last active admin stays admin.</summary>
        Public Shared Function UpdateUser(userId As Integer, fullName As String, username As String, role As UserRole, actingUserId As Integer) As UserResult
            If Not Session.IsAdmin Then Return UserResult.Fail(AdminOnly)
            fullName = If(fullName, "").Trim()
            username = If(username, "").Trim()
            Dim bad = CheckProfile(fullName, username)
            If bad IsNot Nothing Then Return bad
            Return Run(Function(conn, tx)
                           Dim cur = UserRepo.GetById(conn, tx, userId)
                           If cur Is Nothing Then Return UserResult.Fail("That user no longer exists.")
                           If UserRepo.UsernameTaken(conn, tx, username, userId) Then Return UserResult.Fail("That username is already taken.", "username")
                           If cur.Role = UserRole.Admin AndAlso role <> UserRole.Admin Then
                               If userId = actingUserId Then Return UserResult.Fail("You can't remove your own admin role.", "role")
                               If cur.IsActive AndAlso UserRepo.OtherActiveAdmins(conn, tx, userId) = 0 Then
                                   Return UserResult.Fail("This is the only active admin. Make someone else admin first.", "role")
                               End If
                           End If
                           UserRepo.UpdateProfile(conn, tx, userId, fullName, username, role)
                           Return UserResult.Ok(userId)
                       End Function)
        End Function

        Public Shared Function SetActive(userId As Integer, active As Boolean, actingUserId As Integer) As UserResult
            If Not Session.IsAdmin Then Return UserResult.Fail(AdminOnly)
            Return Run(Function(conn, tx)
                           Dim cur = UserRepo.GetById(conn, tx, userId)
                           If cur Is Nothing Then Return UserResult.Fail("That user no longer exists.")
                           If Not active Then
                               If userId = actingUserId Then Return UserResult.Fail("You can't turn off your own account.")
                               If cur.Role = UserRole.Admin AndAlso UserRepo.OtherActiveAdmins(conn, tx, userId) = 0 Then
                                   Return UserResult.Fail("This is the only active admin, so it must stay on.")
                               End If
                           End If
                           UserRepo.SetActive(conn, tx, userId, active)
                           Return UserResult.Ok(userId)
                       End Function)
        End Function

        ''' <summary>Admin sets a new password for someone (they forgot theirs).</summary>
        Public Shared Function ResetPassword(user As User, newPassword As String, confirm As String) As UserResult
            ' Your own password (via ChangeOwnPassword) or an admin resetting someone else's.
            If Not Session.IsAdmin AndAlso Not Session.IsCurrent(user.UserId) Then Return UserResult.Fail(AdminOnly)
            Dim p = CheckPasswordRules(newPassword, user.Username)
            If p.Length > 0 Then Return UserResult.Fail(p, "password")
            If newPassword <> confirm Then Return UserResult.Fail("The two passwords don't match.", "confirm")
            Try
                Dim salt = AuthService.NewSalt()
                UserRepo.SetPassword(user.UserId, AuthService.HashPassword(newPassword, salt), salt)
                Return UserResult.Ok(user.UserId)
            Catch ex As Exception
                Return UserResult.Fail(Db.FriendlyMessage(ex))
            End Try
        End Function

        ''' <summary>Change your own password: the current one must be right.</summary>
        Public Shared Function ChangeOwnPassword(me2 As User, current As String, newPassword As String, confirm As String) As UserResult
            If me2 Is Nothing Then Return UserResult.Fail("Nobody is signed in.")
            If String.IsNullOrEmpty(current) Then Return UserResult.Fail("Enter your current password.", "current")
            If Not AuthService.CheckPassword(me2.Username, current) Then Return UserResult.Fail("Your current password is not correct.", "current")
            Dim p = CheckPasswordRules(newPassword, me2.Username)
            If p.Length > 0 Then Return UserResult.Fail(p, "password")
            If newPassword = current Then Return UserResult.Fail("Choose a password different from the current one.", "password")
            If newPassword <> confirm Then Return UserResult.Fail("The two passwords don't match.", "confirm")
            Return ResetPassword(me2, newPassword, confirm)
        End Function

    End Class

End Namespace
