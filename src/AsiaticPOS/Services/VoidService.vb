Imports AsiaticPOS.Data
Imports AsiaticPOS.Models
Imports MySql.Data.MySqlClient

Namespace Services

    ''' <summary>Outcome of a void. Never thrown: problems come back as plain words.</summary>
    Public NotInheritable Class VoidResult
        Public Property Success As Boolean
        Public Property ErrorMessage As String = ""
        ''' <summary>The sale after the void (for the VOID slip).</summary>
        Public Property Detail As SaleDetail

        Friend Shared Function Fail(message As String) As VoidResult
            Return New VoidResult With {.ErrorMessage = message}
        End Function
    End Class

    ''' <summary>
    ''' Void (plan.md section 6, LOCKED):
    '''   - full void only, after payment; re-ring the correct sale as a new receipt;
    '''   - a cashier requests, an admin approves (supervisor override); a cashier never approves;
    '''   - one transaction: sales.status = 'voided', insert voids, return stock,
    '''     keep the receipt number;
    '''   - only for the same business day, before the day is closed (Z reading).
    ''' Every rule is checked again inside the transaction with the sale row locked.
    ''' </summary>
    Public NotInheritable Class VoidService

        Private Sub New()
        End Sub

        ''' <summary>Reasons offered in the void request (plan.md section 6).</summary>
        Public Shared ReadOnly Reasons As String() = {"Wrong item", "Wrong quantity", "Customer cancelled", "Wrong payment", "Other"}

        Public Const OtherReason As String = "Other"
        Public Const MaxNotesLength As Integer = 255

        ''' <summary>
        ''' Why this sale can't be voided right now, or "" when it can.
        ''' (The screen uses this to explain a disabled "Request void".)
        ''' </summary>
        Public Shared Function WhyNotVoidable(d As SaleDetail, today As DateTime) As String
            If d Is Nothing Then Return "Choose a sale."
            Select Case d.Status
                Case SaleStatus.Voided : Return "This sale is already voided."
                Case SaleStatus.Held : Return "Held orders have not been paid."
            End Select
            If d.DayCloseId > 0 OrElse d.DayClosed Then Return "This day is already closed (Z reading). Voids are no longer allowed."
            If d.Receipt.SaleDate.Date <> today.Date Then Return "Only today's sales can be voided."
            Return ""
        End Function

        ''' <summary>Checks the reason and notes. Returns "" when fine.</summary>
        Public Shared Function ValidateReason(reason As String, notes As String) As String
            If String.IsNullOrWhiteSpace(reason) OrElse Not Reasons.Contains(reason) Then Return "Choose a reason."
            notes = If(notes, "").Trim()
            If reason = OtherReason AndAlso notes.Length = 0 Then Return "Say what happened in the notes."
            If notes.Length > MaxNotesLength Then Return "The notes are too long."
            Return ""
        End Function

        Public Shared Function Void(saleId As Integer, reason As String, notes As String,
                                    requestedBy As User, approvedBy As User) As VoidResult
            If requestedBy Is Nothing Then Return VoidResult.Fail("Nobody is signed in.")
            If approvedBy Is Nothing OrElse approvedBy.Role <> UserRole.Admin Then Return VoidResult.Fail("Only an admin can approve a void.")
            Dim problem = ValidateReason(reason, notes)
            If problem.Length > 0 Then Return VoidResult.Fail(problem)
            notes = If(notes, "").Trim()

            Try
                Using conn = Db.OpenConnection(), tx = conn.BeginTransaction()
                    Try
                        ' Approver must still be an active admin (re-checked against the table).
                        Using c As New MySqlCommand("SELECT COUNT(*) FROM users WHERE user_id = @id AND role = 'admin' AND is_active = 1", conn, tx)
                            c.Parameters.AddWithValue("@id", approvedBy.UserId)
                            If Convert.ToInt64(c.ExecuteScalar()) = 0 Then
                                tx.Rollback()
                                Return VoidResult.Fail("Only an active admin can approve a void.")
                            End If
                        End Using

                        ' Lock the sale and re-check every rule.
                        Dim status As String, userId As Integer, dayCloseId As Object, sameDay As Boolean, dayClosed As Boolean
                        Using c As New MySqlCommand(
                            "SELECT s.status, s.user_id, s.day_close_id, (DATE(s.sale_date) = CURDATE()) AS same_day, " &
                            "       EXISTS(SELECT 1 FROM day_closes dc WHERE dc.business_date = DATE(s.sale_date)) AS day_closed " &
                            "FROM sales s WHERE s.sale_id = @id FOR UPDATE", conn, tx)
                            c.Parameters.AddWithValue("@id", saleId)
                            Using r = c.ExecuteReader()
                                If Not r.Read() Then
                                    r.Close()
                                    tx.Rollback()
                                    Return VoidResult.Fail("That sale no longer exists.")
                                End If
                                status = r.GetString("status")
                                userId = r.GetInt32("user_id")
                                dayCloseId = r("day_close_id")
                                sameDay = Convert.ToInt64(r("same_day")) <> 0
                                dayClosed = Convert.ToInt64(r("day_closed")) <> 0
                            End Using
                        End Using
                        Dim why = ""
                        If status = "voided" Then
                            why = "This sale was already voided."
                        ElseIf status <> "completed" Then
                            why = "Only paid sales can be voided."
                        ElseIf Not IsDBNull(dayCloseId) OrElse dayClosed Then
                            why = "This day is already closed (Z reading). Voids are no longer allowed."
                        ElseIf Not sameDay Then
                            why = "Only today's sales can be voided."
                        ElseIf requestedBy.Role <> UserRole.Admin AndAlso userId <> requestedBy.UserId Then
                            why = "You can only request a void for your own sales."
                        End If
                        If why.Length > 0 Then
                            tx.Rollback()
                            Return VoidResult.Fail(why)
                        End If

                        ' 1. Mark voided (the receipt number stays as it is).
                        Using c As New MySqlCommand("UPDATE sales SET status = 'voided' WHERE sale_id = @id AND status = 'completed'", conn, tx)
                            c.Parameters.AddWithValue("@id", saleId)
                            If c.ExecuteNonQuery() <> 1 Then
                                tx.Rollback()
                                Return VoidResult.Fail("This sale was already voided.")
                            End If
                        End Using

                        ' 2. Log the void.
                        Using c As New MySqlCommand(
                            "INSERT INTO voids (sale_id, reason, notes, requested_by, approved_by, voided_at) " &
                            "VALUES (@sale, @reason, @notes, @req, @app, NOW())", conn, tx)
                            c.Parameters.AddWithValue("@sale", saleId)
                            c.Parameters.AddWithValue("@reason", reason)
                            c.Parameters.AddWithValue("@notes", If(notes.Length = 0, CObj(DBNull.Value), notes))
                            c.Parameters.AddWithValue("@req", requestedBy.UserId)
                            c.Parameters.AddWithValue("@app", approvedBy.UserId)
                            c.ExecuteNonQuery()
                        End Using

                        ' 3. Return every piece to stock.
                        Using c As New MySqlCommand(
                            "UPDATE products p JOIN (SELECT product_id, SUM(qty) AS q FROM sale_items WHERE sale_id = @id GROUP BY product_id) s " &
                            "  ON s.product_id = p.product_id SET p.stock_qty = p.stock_qty + s.q", conn, tx)
                            c.Parameters.AddWithValue("@id", saleId)
                            c.ExecuteNonQuery()
                        End Using

                        tx.Commit()
                    Catch
                        Try
                            tx.Rollback()
                        Catch
                        End Try
                        Throw
                    End Try
                End Using
            Catch ex As Exception
                Return VoidResult.Fail("The sale was not voided. " & Db.FriendlyMessage(ex))
            End Try

            Dim detail As SaleDetail = Nothing
            Try
                detail = SaleRepo.GetDetail(saleId)
            Catch
                ' The void is saved; the slip can be printed later from Sales.
            End Try
            Return New VoidResult With {.Success = True, .Detail = detail}
        End Function

    End Class

End Namespace
