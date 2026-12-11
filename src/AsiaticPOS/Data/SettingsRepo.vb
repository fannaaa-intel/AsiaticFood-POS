Imports MySql.Data.MySqlClient

Namespace Data

    ''' <summary>Reads the settings table (key/value). Phase 10 adds saving.</summary>
    Public NotInheritable Class SettingsRepo

        Private Sub New()
        End Sub

        ''' <summary>All settings as key -> value.</summary>
        Public Shared Function GetAll() As Dictionary(Of String, String)
            Dim result As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            Using conn = Db.OpenConnection(),
                  cmd As New MySqlCommand("SELECT setting_key, setting_value FROM settings", conn),
                  r = cmd.ExecuteReader()
                While r.Read()
                    result(r.GetString(0)) = If(r.IsDBNull(1), "", r.GetString(1))
                End While
            End Using
            Return result
        End Function

        ''' <summary>Writes several settings in one transaction (insert or update each key).</summary>
        Public Shared Sub SaveMany(values As IDictionary(Of String, String))
            Using conn = Db.OpenConnection(), tx = conn.BeginTransaction()
                For Each kv In values
                    Using cmd As New MySqlCommand(
                        "INSERT INTO settings (setting_key, setting_value) VALUES (@k, @v) " &
                        "ON DUPLICATE KEY UPDATE setting_value = VALUES(setting_value)", conn, tx)
                        cmd.Parameters.AddWithValue("@k", kv.Key)
                        cmd.Parameters.AddWithValue("@v", If(kv.Value, ""))
                        cmd.ExecuteNonQuery()
                    End Using
                Next
                tx.Commit()
            End Using
        End Sub

    End Class

End Namespace
