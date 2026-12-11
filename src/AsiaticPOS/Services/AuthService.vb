Imports System.Security.Cryptography
Imports System.Text

Namespace Services

    ''' <summary>
    ''' Password hashing (plan.md section 2: SHA-256 + per-user salt).
    '''
    ''' Scheme (must stay in step with database\pos_db_seed.sql):
    '''   password_salt = 16 random bytes as 32 lowercase hex characters
    '''   password_hash = lowercase hex of SHA-256( UTF-8( password_salt + password ) )   (64 chars)
    ''' This equals MySQL's  SHA2(CONCAT(password_salt, password), 256)  on a utf8mb4 connection.
    '''
    ''' Login (Phase 3): Login() checks the username/password against users
    ''' and returns a LoginResult; the caller puts the user in Session.
    ''' </summary>
    Public NotInheritable Class AuthService

        Private Sub New()
        End Sub

        ''' <summary>
        ''' Checks a username and password. Never throws: database problems come
        ''' back as a plain message. Wrong username and wrong password give the
        ''' same message so the screen does not reveal which usernames exist.
        ''' </summary>
        Public Shared Function Login(username As String, password As String) As LoginResult
            username = If(username, "").Trim()
            password = If(password, "")
            If username.Length = 0 Then Return LoginResult.Fail("Enter your username.", LoginField.Username)
            If password.Length = 0 Then Return LoginResult.Fail("Enter your password.", LoginField.Password)

            Dim creds As Data.UserCredentials
            Try
                creds = Data.UserRepo.FindCredentials(username)
            Catch ex As Exception
                Return LoginResult.Fail(Data.Db.FriendlyMessage(ex), LoginField.None)
            End Try

            If creds Is Nothing Then
                ' Same amount of work as a real check, so timing does not hint either.
                VerifyPassword(password, "0000000000000000", New String("0"c, 64))
                Return LoginResult.Fail(WrongCredentials, LoginField.Both)
            End If
            If Not VerifyPassword(password, creds.PasswordSalt, creds.PasswordHash) Then
                Return LoginResult.Fail(WrongCredentials, LoginField.Both)
            End If
            If Not creds.User.IsActive Then
                Return LoginResult.Fail("This account is turned off. Please ask the store admin.", LoginField.None)
            End If
            Return LoginResult.Ok(creds.User)
        End Function

        Private Const WrongCredentials As String = "Wrong username or password."

        ''' <summary>
        ''' True when the password is right for this active user. Used to confirm
        ''' destructive actions (plan.md UI rule 7). Database errors return False.
        ''' </summary>
        Public Shared Function CheckPassword(username As String, password As String) As Boolean
            If String.IsNullOrEmpty(username) OrElse String.IsNullOrEmpty(password) Then Return False
            Try
                Dim creds = Data.UserRepo.FindCredentials(username)
                Return creds IsNot Nothing AndAlso creds.User.IsActive AndAlso
                       VerifyPassword(password, creds.PasswordSalt, creds.PasswordHash)
            Catch
                Return False
            End Try
        End Function

        ''' <summary>
        ''' Supervisor override (plan.md: admin approval dialog, reused for manual
        ''' discount and void). Returns the approving admin, or Nothing with a plain
        ''' message in errorMessage. A cashier's correct password is still refused.
        ''' </summary>
        Public Shared Function ApproveAsAdmin(username As String, password As String, ByRef errorMessage As String) As Models.User
            errorMessage = ""
            username = If(username, "").Trim()
            If username.Length = 0 Then errorMessage = "Enter the admin's username." : Return Nothing
            If String.IsNullOrEmpty(password) Then errorMessage = "Enter the admin's password." : Return Nothing
            Dim creds As Data.UserCredentials
            Try
                creds = Data.UserRepo.FindCredentials(username)
            Catch ex As Exception
                errorMessage = Data.Db.FriendlyMessage(ex)
                Return Nothing
            End Try
            If creds Is Nothing OrElse Not VerifyPassword(password, creds.PasswordSalt, creds.PasswordHash) Then
                errorMessage = WrongCredentials
                Return Nothing
            End If
            If Not creds.User.IsActive Then errorMessage = "This account is turned off." : Return Nothing
            If creds.User.Role <> Models.UserRole.Admin Then
                errorMessage = "Only an admin can approve this."
                Return Nothing
            End If
            Return creds.User
        End Function

        ''' <summary>New random salt: 32 lowercase hex characters.</summary>
        Public Shared Function NewSalt() As String
            Dim bytes(15) As Byte
            Using rng = RandomNumberGenerator.Create()
                rng.GetBytes(bytes)
            End Using
            Return ToHex(bytes)
        End Function

        ''' <summary>SHA-256 of salt + password, as 64 lowercase hex characters.</summary>
        Public Shared Function HashPassword(password As String, salt As String) As String
            If password Is Nothing Then Throw New ArgumentNullException(NameOf(password))
            If String.IsNullOrEmpty(salt) Then Throw New ArgumentException("Salt is required.", NameOf(salt))
            Using sha = SHA256.Create()
                Return ToHex(sha.ComputeHash(Encoding.UTF8.GetBytes(salt & password)))
            End Using
        End Function

        ''' <summary>True when the password matches the stored hash and salt (constant-time compare).</summary>
        Public Shared Function VerifyPassword(password As String, salt As String, storedHash As String) As Boolean
            If password Is Nothing OrElse String.IsNullOrEmpty(salt) OrElse String.IsNullOrEmpty(storedHash) Then
                Return False
            End If
            Dim computed = HashPassword(password, salt)
            Dim expected = storedHash.Trim().ToLowerInvariant()
            If computed.Length <> expected.Length Then Return False
            Dim diff = 0
            For i = 0 To computed.Length - 1
                diff = diff Or (AscW(computed(i)) Xor AscW(expected(i)))
            Next
            Return diff = 0
        End Function

        Private Shared Function ToHex(bytes As Byte()) As String
            Dim sb As New StringBuilder(bytes.Length * 2)
            For Each b In bytes
                sb.Append(b.ToString("x2"))
            Next
            Return sb.ToString()
        End Function

    End Class

End Namespace
