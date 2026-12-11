Imports AsiaticPOS.Data
Imports AsiaticPOS.Models
Imports MySql.Data.MySqlClient

Namespace Services

    Public NotInheritable Class DayCloseResult
        Public Property Success As Boolean
        Public Property ErrorMessage As String = ""
        Public Property Reading As DayReading
    End Class

    ''' <summary>
    ''' Day close / Z reading (plan.md section 6): admin only, once per business date.
    ''' One transaction: lock the day's sales, summarize them, insert day_closes and
    ''' link the sales (sales.day_close_id). Afterwards VoidService refuses voids for
    ''' that date, and CheckoutService refuses new sales on it.
    ''' </summary>
    Public NotInheritable Class DayCloseService

        Private Sub New()
        End Sub

        Public Shared Function Close(businessDate As DateTime, admin As User) As DayCloseResult
            Dim day = businessDate.Date
            If admin Is Nothing OrElse admin.Role <> UserRole.Admin Then
                Return New DayCloseResult With {.ErrorMessage = "Only an admin can close the day."}
            End If
            Try
                Using conn = Db.OpenConnection(), tx = conn.BeginTransaction()
                    Try
                        Dim fail = Function(msg As String)
                                       tx.Rollback()
                                       Return New DayCloseResult With {.ErrorMessage = msg}
                                   End Function

                        Using c As New MySqlCommand("SELECT @d > CURDATE()", conn, tx)
                            c.Parameters.AddWithValue("@d", day)
                            If Convert.ToInt64(c.ExecuteScalar()) <> 0 Then Return fail("A day can't be closed before it starts.")
                        End Using
                        Using c As New MySqlCommand("SELECT COUNT(*) FROM users WHERE user_id = @id AND role = 'admin' AND is_active = 1", conn, tx)
                            c.Parameters.AddWithValue("@id", admin.UserId)
                            If Convert.ToInt64(c.ExecuteScalar()) = 0 Then Return fail("Only an active admin can close the day.")
                        End Using
                        Using c As New MySqlCommand("SELECT COUNT(*) FROM day_closes WHERE business_date = @d FOR UPDATE", conn, tx)
                            c.Parameters.AddWithValue("@d", day)
                            If Convert.ToInt64(c.ExecuteScalar()) > 0 Then Return fail($"{day:MMM d, yyyy} is already closed.")
                        End Using

                        ' Lock the day's sales so no void or sale changes them mid-close.
                        Using c As New MySqlCommand("SELECT sale_id FROM sales WHERE sale_date >= @f AND sale_date < @t FOR UPDATE", conn, tx)
                            c.Parameters.AddWithValue("@f", day)
                            c.Parameters.AddWithValue("@t", day.AddDays(1))
                            Using r = c.ExecuteReader()
                                While r.Read()
                                End While
                            End Using
                        End Using

                        Dim x = ReportRepo.Summarize(conn, tx, day, day.AddDays(1))

                        Dim closeId As Integer
                        Using c As New MySqlCommand(
                            "INSERT INTO day_closes (business_date, closed_by, closed_at, gross_sales, total_discounts, total_vat, " &
                            "  void_count, void_total, net_sales, cash_total, gcash_total, transaction_count, first_receipt, last_receipt) " &
                            "VALUES (@d, @by, NOW(), @gross, @disc, @vat, @vn, @vt, @net, @cash, @gcash, @n, @first, @last)", conn, tx)
                            c.Parameters.AddWithValue("@d", day)
                            c.Parameters.AddWithValue("@by", admin.UserId)
                            c.Parameters.AddWithValue("@gross", x.GrossSales)
                            c.Parameters.AddWithValue("@disc", x.TotalDiscounts)
                            c.Parameters.AddWithValue("@vat", x.TotalVat)
                            c.Parameters.AddWithValue("@vn", x.VoidCount)
                            c.Parameters.AddWithValue("@vt", x.VoidTotal)
                            c.Parameters.AddWithValue("@net", x.NetSales)
                            c.Parameters.AddWithValue("@cash", x.CashTotal)
                            c.Parameters.AddWithValue("@gcash", x.GCashTotal)
                            c.Parameters.AddWithValue("@n", x.TransactionCount)
                            c.Parameters.AddWithValue("@first", If(x.FirstReceipt.Length = 0, CObj(DBNull.Value), x.FirstReceipt))
                            c.Parameters.AddWithValue("@last", If(x.LastReceipt.Length = 0, CObj(DBNull.Value), x.LastReceipt))
                            c.ExecuteNonQuery()
                            closeId = CInt(c.LastInsertedId)
                        End Using

                        Using c As New MySqlCommand(
                            "UPDATE sales SET day_close_id = @id WHERE sale_date >= @f AND sale_date < @t AND status IN ('completed','voided')", conn, tx)
                            c.Parameters.AddWithValue("@id", closeId)
                            c.Parameters.AddWithValue("@f", day)
                            c.Parameters.AddWithValue("@t", day.AddDays(1))
                            c.ExecuteNonQuery()
                        End Using

                        ReportRepo.FillClose(conn, tx, x)
                        tx.Commit()
                        Return New DayCloseResult With {.Success = True, .Reading = x}
                    Catch
                        Try
                            tx.Rollback()
                        Catch
                        End Try
                        Throw
                    End Try
                End Using
            Catch ex As MySqlException When ex.Number = 1062
                Return New DayCloseResult With {.ErrorMessage = $"{day:MMM d, yyyy} is already closed."}
            Catch ex As Exception
                Return New DayCloseResult With {.ErrorMessage = "The day was not closed. " & Db.FriendlyMessage(ex)}
            End Try
        End Function

    End Class

End Namespace
