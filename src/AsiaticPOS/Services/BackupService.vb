Imports System.Globalization
Imports System.IO
Imports AsiaticPOS.Data
Imports MySql.Data.MySqlClient

Namespace Services

    Public NotInheritable Class BackupResult
        Public Property Success As Boolean
        Public Property Message As String = ""
        Public Property FilePath As String = ""
        Public Property SizeBytes As Long
    End Class

    ''' <summary>
    ''' Database backup (Settings): writes the whole pos_db to one .sql file with the
    ''' server's own mysqldump (found through @@basedir, e.g. C:\xampp\mysql\bin).
    ''' The file recreates the database when imported in phpMyAdmin. The time and
    ''' file name of the last backup are kept in settings (last_backup_at / last_backup_file).
    ''' Admin only.
    ''' </summary>
    Public NotInheritable Class BackupService

        Private Sub New()
        End Sub

        ''' <summary>Default folder: Documents\Asiatic Food Backups.</summary>
        Public Shared ReadOnly Property DefaultFolder As String
            Get
                Return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Asiatic Food Backups")
            End Get
        End Property

        Public Shared Function DefaultFileName() As String
            Return $"asiatic-food-pos-{DateTime.Now.ToString("yyyy-MM-dd-HHmm", CultureInfo.InvariantCulture)}.sql"
        End Function

        ''' <summary>mysqldump.exe next to the running server, or the usual XAMPP place; "" when not found.</summary>
        Public Shared Function FindMysqldump() As String
            Dim candidates As New List(Of String)
            Try
                Using conn = Db.OpenConnection(), cmd As New MySqlCommand("SELECT @@basedir", conn)
                    Dim baseDir = Convert.ToString(cmd.ExecuteScalar())
                    If Not String.IsNullOrWhiteSpace(baseDir) Then candidates.Add(Path.Combine(baseDir, "bin", "mysqldump.exe"))
                End Using
            Catch
                ' Fall back to the usual folders.
            End Try
            candidates.Add("C:\xampp\mysql\bin\mysqldump.exe")
            candidates.Add("D:\xampp\mysql\bin\mysqldump.exe")
            Return If(candidates.FirstOrDefault(Function(p) File.Exists(p)), "")
        End Function

        ''' <summary>Last backup as "Dec 11, 2026 4:30 PM · file.sql", or "" when never.</summary>
        Public Shared Function LastBackupText(settings As IDictionary(Of String, String)) As String
            Dim at As String = Nothing, fileName As String = Nothing
            Dim d As DateTime
            If settings Is Nothing OrElse Not settings.TryGetValue("last_backup_at", at) OrElse
               Not DateTime.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.None, d) Then Return ""
            settings.TryGetValue("last_backup_file", fileName)
            Return d.ToString("MMM d, yyyy h:mm tt", CultureInfo.InvariantCulture) & If(String.IsNullOrEmpty(fileName), "", " · " & fileName)
        End Function

        Public Shared Function Backup(targetPath As String) As BackupResult
            If Not Session.IsAdmin Then Return New BackupResult With {.Message = "Only an admin can back up the database."}
            If String.IsNullOrWhiteSpace(targetPath) Then Return New BackupResult With {.Message = "Choose where to save the backup."}
            Dim dump = FindMysqldump()
            If dump.Length = 0 Then
                Return New BackupResult With {.Message = "Can't find mysqldump.exe. Check that XAMPP's MySQL is installed on this computer."}
            End If

            Dim b As New MySqlConnectionStringBuilder(Db.ConnectionString)
            Dim tempPath = targetPath & ".part"
            Try
                Directory.CreateDirectory(Path.GetDirectoryName(targetPath))
                Dim psi As New ProcessStartInfo(dump) With {
                    .Arguments = String.Join(" ", {
                        "--host=" & Quote(b.Server), "--port=" & b.Port.ToString(CultureInfo.InvariantCulture),
                        "--user=" & Quote(b.UserID), "--default-character-set=utf8mb4",
                        "--single-transaction", "--routines", "--triggers", "--add-drop-table",
                        "--result-file=" & Quote(tempPath), "--databases", Quote(b.Database)}),
                    .UseShellExecute = False, .CreateNoWindow = True,
                    .RedirectStandardError = True, .RedirectStandardOutput = True}
                ' Password through the environment, never on the command line.
                If Not String.IsNullOrEmpty(b.Password) Then psi.EnvironmentVariables("MYSQL_PWD") = b.Password
                Using p = Process.Start(psi)
                    Dim errText = p.StandardError.ReadToEndAsync()
                    p.StandardOutput.ReadToEnd()
                    If Not p.WaitForExit(180000) Then
                        Try
                            p.Kill()
                        Catch
                        End Try
                        Return Fail(tempPath, "The backup took too long and was stopped.")
                    End If
                    If p.ExitCode <> 0 Then
                        Dim msg = errText.Result.Trim()
                        Return Fail(tempPath, "The backup failed. " & If(msg.Length > 0, msg.Split({vbCr, vbLf}, StringSplitOptions.RemoveEmptyEntries)(0), $"(code {p.ExitCode})"))
                    End If
                End Using

                ' Sanity check: a real dump has the sales table in it.
                Dim info As New FileInfo(tempPath)
                If Not info.Exists OrElse info.Length < 1000 OrElse Not File.ReadAllText(tempPath).Contains("CREATE TABLE `sales`") Then
                    Return Fail(tempPath, "The backup file looks incomplete. Please try again.")
                End If
                If File.Exists(targetPath) Then File.Delete(targetPath)
                File.Move(tempPath, targetPath)

                SettingsRepo.SaveMany(New Dictionary(Of String, String) From {
                    {"last_backup_at", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)},
                    {"last_backup_file", Path.GetFileName(targetPath)}})
                Return New BackupResult With {.Success = True, .FilePath = targetPath, .SizeBytes = New FileInfo(targetPath).Length,
                                              .Message = "Backup saved."}
            Catch ex As UnauthorizedAccessException
                Return Fail(tempPath, "Windows didn't allow saving there. Choose another folder.")
            Catch ex As IOException
                Return Fail(tempPath, "Couldn't write the file: " & ex.Message)
            Catch ex As Exception
                Return Fail(tempPath, "The backup failed. " & Db.FriendlyMessage(ex))
            End Try
        End Function

        Private Shared Function Fail(tempPath As String, message As String) As BackupResult
            Try
                If File.Exists(tempPath) Then File.Delete(tempPath)
            Catch
            End Try
            Return New BackupResult With {.Message = message}
        End Function

        Private Shared Function Quote(value As String) As String
            Return """" & If(value, "").Replace("""", "") & """"
        End Function

    End Class

End Namespace
