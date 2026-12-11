Imports AsiaticPOS.Models
Imports MySql.Data.MySqlClient

Namespace Data

    ''' <summary>Reads and writes products. Parameterized queries only.</summary>
    Public NotInheritable Class ProductRepo

        Private Sub New()
        End Sub

        Private Const SelectSql As String =
            "SELECT p.product_id, p.category_id, c.name AS category_name, c.is_active AS category_active, p.name, p.unit, p.price, " &
            "       p.stock_qty, p.low_stock_level, p.is_vatable, p.image_path, p.is_active, " &
            "       EXISTS(SELECT 1 FROM sale_items si WHERE si.product_id = p.product_id) AS used_in_sales " &
            "FROM products p JOIN categories c ON c.category_id = p.category_id "

        ''' <summary>Every product (active and inactive), sorted by name.</summary>
        Public Shared Function GetAll() As List(Of Product)
            Dim list As New List(Of Product)
            Using conn = Db.OpenConnection(), cmd As New MySqlCommand(SelectSql & "ORDER BY p.name", conn),
                  r = cmd.ExecuteReader()
                While r.Read()
                    list.Add(Read(r))
                End While
            End Using
            Return list
        End Function

        Public Shared Function GetById(productId As Integer) As Product
            Using conn = Db.OpenConnection(), cmd As New MySqlCommand(SelectSql & "WHERE p.product_id = @id", conn)
                cmd.Parameters.AddWithValue("@id", productId)
                Using r = cmd.ExecuteReader()
                    Return If(r.Read(), Read(r), Nothing)
                End Using
            End Using
        End Function

        Private Shared Function Read(r As MySqlDataReader) As Product
            Return New Product With {
                .ProductId = r.GetInt32("product_id"),
                .CategoryId = r.GetInt32("category_id"),
                .CategoryName = r.GetString("category_name"),
                .CategoryActive = r.GetBoolean("category_active"),
                .Name = r.GetString("name"),
                .Unit = r.GetString("unit"),
                .Price = r.GetDecimal("price"),
                .StockQty = r.GetInt32("stock_qty"),
                .LowStockLevel = r.GetInt32("low_stock_level"),
                .IsVatable = r.GetBoolean("is_vatable"),
                .ImagePath = If(r.IsDBNull(r.GetOrdinal("image_path")), "", r.GetString("image_path")),
                .IsActive = r.GetBoolean("is_active"),
                .UsedInSales = Convert.ToInt64(r("used_in_sales")) <> 0}
        End Function

        ''' <summary>True when another product already has this name and unit (case-insensitive).</summary>
        Public Shared Function NameUnitTaken(name As String, unit As String, exceptProductId As Integer) As Boolean
            Const sql As String =
                "SELECT COUNT(*) FROM products WHERE name = @name AND unit = @unit AND product_id <> @id"
            Using conn = Db.OpenConnection(), cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@name", name)
                cmd.Parameters.AddWithValue("@unit", unit)
                cmd.Parameters.AddWithValue("@id", exceptProductId)
                Return Convert.ToInt64(cmd.ExecuteScalar()) > 0
            End Using
        End Function

        ''' <summary>Adds a product and returns its new id.</summary>
        Public Shared Function Insert(p As Product) As Integer
            Const sql As String =
                "INSERT INTO products (category_id, name, unit, price, stock_qty, low_stock_level, is_vatable, image_path, is_active) " &
                "VALUES (@cat, @name, @unit, @price, @stock, @low, @vat, @img, @active)"
            Using conn = Db.OpenConnection(), cmd As New MySqlCommand(sql, conn)
                AddParams(cmd, p)
                cmd.ExecuteNonQuery()
                Return CInt(cmd.LastInsertedId)
            End Using
        End Function

        Public Shared Sub Update(p As Product)
            Const sql As String =
                "UPDATE products SET category_id = @cat, name = @name, unit = @unit, price = @price, stock_qty = @stock, " &
                "low_stock_level = @low, is_vatable = @vat, image_path = @img, is_active = @active WHERE product_id = @id"
            Using conn = Db.OpenConnection(), cmd As New MySqlCommand(sql, conn)
                AddParams(cmd, p)
                cmd.Parameters.AddWithValue("@id", p.ProductId)
                cmd.ExecuteNonQuery()
            End Using
        End Sub

        Private Shared Sub AddParams(cmd As MySqlCommand, p As Product)
            cmd.Parameters.AddWithValue("@cat", p.CategoryId)
            cmd.Parameters.AddWithValue("@name", p.Name)
            cmd.Parameters.AddWithValue("@unit", p.Unit)
            cmd.Parameters.Add("@price", MySqlDbType.NewDecimal).Value = p.Price
            cmd.Parameters.AddWithValue("@stock", p.StockQty)
            cmd.Parameters.AddWithValue("@low", p.LowStockLevel)
            cmd.Parameters.AddWithValue("@vat", If(p.IsVatable, 1, 0))
            cmd.Parameters.AddWithValue("@img", If(String.IsNullOrEmpty(p.ImagePath), CObj(DBNull.Value), p.ImagePath))
            cmd.Parameters.AddWithValue("@active", If(p.IsActive, 1, 0))
        End Sub

        Public Shared Sub SetActive(productId As Integer, active As Boolean)
            Using conn = Db.OpenConnection(),
                  cmd As New MySqlCommand("UPDATE products SET is_active = @a WHERE product_id = @id", conn)
                cmd.Parameters.AddWithValue("@a", If(active, 1, 0))
                cmd.Parameters.AddWithValue("@id", productId)
                cmd.ExecuteNonQuery()
            End Using
        End Sub

        ''' <summary>
        ''' Deletes a product only if no sale uses it (checked and deleted in one
        ''' transaction). Returns False when it is used in sales and was kept.
        ''' </summary>
        Public Shared Function DeleteIfUnused(productId As Integer) As Boolean
            Using conn = Db.OpenConnection(), tx = conn.BeginTransaction()
                Using check As New MySqlCommand(
                    "SELECT COUNT(*) FROM sale_items WHERE product_id = @id FOR UPDATE", conn, tx)
                    check.Parameters.AddWithValue("@id", productId)
                    If Convert.ToInt64(check.ExecuteScalar()) > 0 Then
                        tx.Rollback()
                        Return False
                    End If
                End Using
                Using del As New MySqlCommand("DELETE FROM products WHERE product_id = @id", conn, tx)
                    del.Parameters.AddWithValue("@id", productId)
                    del.ExecuteNonQuery()
                End Using
                tx.Commit()
                Return True
            End Using
        End Function

    End Class

End Namespace
