Imports AsiaticPOS.Models
Imports MySql.Data.MySqlClient

Namespace Data

    ''' <summary>Reads and writes categories. Parameterized queries only.</summary>
    Public NotInheritable Class CategoryRepo

        Private Sub New()
        End Sub

        ''' <summary>Every category with its product count, sorted by name.</summary>
        Public Shared Function GetAll() As List(Of Category)
            Const sql As String =
                "SELECT c.category_id, c.name, c.is_active, COUNT(p.product_id) AS product_count " &
                "FROM categories c LEFT JOIN products p ON p.category_id = c.category_id " &
                "GROUP BY c.category_id, c.name, c.is_active ORDER BY c.name"
            Dim list As New List(Of Category)
            Using conn = Db.OpenConnection(), cmd As New MySqlCommand(sql, conn), r = cmd.ExecuteReader()
                While r.Read()
                    list.Add(New Category With {
                        .CategoryId = r.GetInt32("category_id"),
                        .Name = r.GetString("name"),
                        .IsActive = r.GetBoolean("is_active"),
                        .ProductCount = Convert.ToInt32(r("product_count"))})
                End While
            End Using
            Return list
        End Function

        ''' <summary>True when another category already has this name (case-insensitive).</summary>
        Public Shared Function NameTaken(name As String, exceptCategoryId As Integer) As Boolean
            Using conn = Db.OpenConnection(),
                  cmd As New MySqlCommand("SELECT COUNT(*) FROM categories WHERE name = @n AND category_id <> @id", conn)
                cmd.Parameters.AddWithValue("@n", name)
                cmd.Parameters.AddWithValue("@id", exceptCategoryId)
                Return Convert.ToInt64(cmd.ExecuteScalar()) > 0
            End Using
        End Function

        Public Shared Function Insert(name As String) As Integer
            Using conn = Db.OpenConnection(),
                  cmd As New MySqlCommand("INSERT INTO categories (name, is_active) VALUES (@n, 1)", conn)
                cmd.Parameters.AddWithValue("@n", name)
                cmd.ExecuteNonQuery()
                Return CInt(cmd.LastInsertedId)
            End Using
        End Function

        Public Shared Sub Rename(categoryId As Integer, name As String)
            Using conn = Db.OpenConnection(),
                  cmd As New MySqlCommand("UPDATE categories SET name = @n WHERE category_id = @id", conn)
                cmd.Parameters.AddWithValue("@n", name)
                cmd.Parameters.AddWithValue("@id", categoryId)
                cmd.ExecuteNonQuery()
            End Using
        End Sub

        Public Shared Sub SetActive(categoryId As Integer, active As Boolean)
            Using conn = Db.OpenConnection(),
                  cmd As New MySqlCommand("UPDATE categories SET is_active = @a WHERE category_id = @id", conn)
                cmd.Parameters.AddWithValue("@a", If(active, 1, 0))
                cmd.Parameters.AddWithValue("@id", categoryId)
                cmd.ExecuteNonQuery()
            End Using
        End Sub

        ''' <summary>Deletes a category only when no product uses it. Returns False when kept.</summary>
        Public Shared Function DeleteIfEmpty(categoryId As Integer) As Boolean
            Using conn = Db.OpenConnection(), tx = conn.BeginTransaction()
                Using check As New MySqlCommand(
                    "SELECT COUNT(*) FROM products WHERE category_id = @id FOR UPDATE", conn, tx)
                    check.Parameters.AddWithValue("@id", categoryId)
                    If Convert.ToInt64(check.ExecuteScalar()) > 0 Then
                        tx.Rollback()
                        Return False
                    End If
                End Using
                Using del As New MySqlCommand("DELETE FROM categories WHERE category_id = @id", conn, tx)
                    del.Parameters.AddWithValue("@id", categoryId)
                    del.ExecuteNonQuery()
                End Using
                tx.Commit()
                Return True
            End Using
        End Function

    End Class

End Namespace
