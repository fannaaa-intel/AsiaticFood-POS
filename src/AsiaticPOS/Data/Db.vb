Imports System.Configuration
Imports MySql.Data.MySqlClient

Namespace Data

    ''' <summary>Result of <see cref="Db.TestConnection"/>.</summary>
    Public NotInheritable Class ConnectionTestResult
        ''' <summary>True when the MySQL/MariaDB server answered.</summary>
        Public Property ServerReachable As Boolean
        ''' <summary>True when the pos_db database exists on that server.</summary>
        Public Property DatabaseExists As Boolean
        Public Property ServerVersion As String = ""
        Public Property DatabaseName As String = ""
        Public Property Host As String = ""
        Public Property Port As UInteger
        ''' <summary>Plain-language problem description, empty when all is well.</summary>
        Public Property ErrorMessage As String = ""
    End Class

    ''' <summary>
    ''' The one place that knows how to reach the database (plan.md section 2).
    ''' The connection string is read from App.config ("PosDb").
    ''' Every query elsewhere must use MySqlCommand parameters (@name), never string concatenation.
    ''' </summary>
    Public Module Db

        Private Const ConnectionName As String = "PosDb"

        ''' <summary>Full connection string to pos_db, from App.config.</summary>
        Public ReadOnly Property ConnectionString As String
            Get
                Dim entry = ConfigurationManager.ConnectionStrings(ConnectionName)
                If entry Is Nothing OrElse String.IsNullOrWhiteSpace(entry.ConnectionString) Then
                    Throw New ConfigurationErrorsException(
                        "The ""PosDb"" connection string is missing from App.config.")
                End If
                Return entry.ConnectionString
            End Get
        End Property

        ''' <summary>Opens and returns a new connection to pos_db. Caller disposes it (Using).</summary>
        Public Function OpenConnection() As MySqlConnection
            Dim conn As New MySqlConnection(ConnectionString)
            conn.Open()
            Return conn
        End Function

        ''' <summary>
        ''' Checks the server first (without selecting a database), then whether pos_db exists.
        ''' Never throws: problems come back in <see cref="ConnectionTestResult.ErrorMessage"/>.
        ''' </summary>
        Public Function TestConnection() As ConnectionTestResult
            Dim result As New ConnectionTestResult()
            Try
                Dim builder As New MySqlConnectionStringBuilder(ConnectionString)
                result.DatabaseName = builder.Database
                result.Host = builder.Server
                result.Port = builder.Port

                ' Connect to the server only, so a missing database is reported clearly.
                builder.Database = ""
                Using conn As New MySqlConnection(builder.ConnectionString)
                    conn.Open()
                    result.ServerReachable = True
                    result.ServerVersion = conn.ServerVersion

                    Using cmd As New MySqlCommand(
                        "SELECT COUNT(*) FROM information_schema.SCHEMATA WHERE SCHEMA_NAME = @name", conn)
                        cmd.Parameters.AddWithValue("@name", result.DatabaseName)
                        result.DatabaseExists = Convert.ToInt64(cmd.ExecuteScalar()) > 0
                    End Using
                End Using

                If Not result.DatabaseExists Then
                    result.ErrorMessage = $"The server is running, but the database ""{result.DatabaseName}"" " &
                                          "has not been created yet. Run database\pos_db_schema.sql in phpMyAdmin."
                End If
            Catch ex As MySqlException
                result.ErrorMessage = DescribeMySqlError(ex)
            Catch ex As Exception
                result.ErrorMessage = ex.Message
            End Try
            Return result
        End Function

        ''' <summary>Plain-words message for any database exception (for inline errors).</summary>
        Public Function FriendlyMessage(ex As Exception) As String
            Dim cur = ex
            While cur IsNot Nothing
                Dim my = TryCast(cur, MySqlException)
                If my IsNot Nothing Then Return DescribeMySqlError(my)
                cur = cur.InnerException
            End While
            Return "Something went wrong while reading the database. Please try again."
        End Function

        ''' <summary>Turns common MySQL errors into plain words.</summary>
        Private Function DescribeMySqlError(ex As MySqlException) As String
            Select Case ex.Number
                Case 1045
                    Return "MySQL refused the username or password in App.config."
                Case 0, 1042
                    Return "Can't reach MySQL. Open the XAMPP Control Panel and start MySQL."
                Case Else
                    Return $"MySQL error {ex.Number}: {ex.Message}"
            End Select
        End Function

    End Module

End Namespace
