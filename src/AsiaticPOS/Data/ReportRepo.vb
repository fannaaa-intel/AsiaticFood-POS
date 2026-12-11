Imports AsiaticPOS.Models
Imports MySql.Data.MySqlClient

Namespace Data

    ''' <summary>
    ''' Report queries (plan.md screen 10). Every range is [fromDate, toDate) on sales.sale_date.
    ''' Net = completed sales; voided sales are reported separately; held orders never count.
    ''' Parameterized queries only.
    ''' </summary>
    Public NotInheritable Class ReportRepo

        Private Sub New()
        End Sub

        Private Shared Function D(r As MySqlDataReader, name As String) As Decimal
            Dim i = r.GetOrdinal(name)
            Return If(r.IsDBNull(i), 0D, Convert.ToDecimal(r(i)))
        End Function

        Private Shared Function N(r As MySqlDataReader, name As String) As Integer
            Dim i = r.GetOrdinal(name)
            Return If(r.IsDBNull(i), 0, Convert.ToInt32(r(i)))
        End Function

        Private Shared Function Cmd(sql As String, conn As MySqlConnection, tx As MySqlTransaction, f As DateTime, t As DateTime) As MySqlCommand
            Dim c As New MySqlCommand(sql, conn, tx)
            c.Parameters.AddWithValue("@f", f)
            c.Parameters.AddWithValue("@t", t)
            Return c
        End Function

        ''' <summary>The X/Z summary for a range (one day for a reading). Runs inside tx when given.</summary>
        Public Shared Function Summarize(conn As MySqlConnection, tx As MySqlTransaction, f As DateTime, t As DateTime) As DayReading
            Dim x As New DayReading With {.BusinessDate = f.Date}
            Using c = Cmd(
                "SELECT COUNT(*) AS n, SUM(subtotal) AS gross, SUM(discount_amount) AS disc, SUM(vatable_sales) AS vatable, " &
                "       SUM(vat_amount) AS vat, SUM(vat_exempt_sales) AS exempt, SUM(total) AS net, " &
                "       SUM(CASE WHEN discount_type IN ('senior','pwd') THEN subtotal - vat_exempt_sales ELSE 0 END) AS less_vat, " &
                "       SUM(discount_type = 'senior') AS sc_n, SUM(CASE WHEN discount_type = 'senior' THEN discount_amount ELSE 0 END) AS sc_amt, " &
                "       SUM(discount_type = 'pwd') AS pwd_n, SUM(CASE WHEN discount_type = 'pwd' THEN discount_amount ELSE 0 END) AS pwd_amt, " &
                "       SUM(discount_type = 'manual') AS man_n, SUM(CASE WHEN discount_type = 'manual' THEN discount_amount ELSE 0 END) AS man_amt " &
                "FROM sales WHERE status = 'completed' AND sale_date >= @f AND sale_date < @t", conn, tx, f, t),
                  r = c.ExecuteReader()
                If r.Read() Then
                    x.TransactionCount = N(r, "n")
                    x.GrossSales = D(r, "gross")
                    x.TotalDiscounts = D(r, "disc")
                    x.VatableSales = D(r, "vatable")
                    x.TotalVat = D(r, "vat")
                    x.VatExemptSales = D(r, "exempt")
                    x.NetSales = D(r, "net")
                    x.LessVat = D(r, "less_vat")
                    x.SeniorCount = N(r, "sc_n") : x.SeniorAmount = D(r, "sc_amt")
                    x.PwdCount = N(r, "pwd_n") : x.PwdAmount = D(r, "pwd_amt")
                    x.ManualCount = N(r, "man_n") : x.ManualAmount = D(r, "man_amt")
                End If
            End Using

            Using c = Cmd(
                "SELECT p.method, COUNT(*) AS n, SUM(s.total) AS amt FROM sales s JOIN payments p ON p.sale_id = s.sale_id " &
                "WHERE s.status = 'completed' AND s.sale_date >= @f AND s.sale_date < @t GROUP BY p.method", conn, tx, f, t),
                  r = c.ExecuteReader()
                While r.Read()
                    If r.GetString("method") = "gcash" Then
                        x.GCashCount = N(r, "n") : x.GCashTotal = D(r, "amt")
                    Else
                        x.CashCount = N(r, "n") : x.CashTotal = D(r, "amt")
                    End If
                End While
            End Using

            Using c = Cmd(
                "SELECT SUM(status = 'voided') AS vn, SUM(CASE WHEN status = 'voided' THEN total ELSE 0 END) AS vt, " &
                "       MIN(receipt_no) AS first_no, MAX(receipt_no) AS last_no " &
                "FROM sales WHERE status IN ('completed','voided') AND sale_date >= @f AND sale_date < @t", conn, tx, f, t),
                  r = c.ExecuteReader()
                If r.Read() Then
                    x.VoidCount = N(r, "vn")
                    x.VoidTotal = D(r, "vt")
                    x.FirstReceipt = If(r.IsDBNull(r.GetOrdinal("first_no")), "", r.GetString("first_no"))
                    x.LastReceipt = If(r.IsDBNull(r.GetOrdinal("last_no")), "", r.GetString("last_no"))
                End If
            End Using

            Using c = Cmd(
                "SELECT u.full_name, SUM(s.status = 'completed') AS n, SUM(CASE WHEN s.status = 'completed' THEN s.total ELSE 0 END) AS net, " &
                "       SUM(s.status = 'voided') AS vn, SUM(CASE WHEN s.status = 'voided' THEN s.total ELSE 0 END) AS vt " &
                "FROM sales s JOIN users u ON u.user_id = s.user_id " &
                "WHERE s.status IN ('completed','voided') AND s.sale_date >= @f AND s.sale_date < @t " &
                "GROUP BY u.user_id, u.full_name ORDER BY net DESC, u.full_name", conn, tx, f, t),
                  r = c.ExecuteReader()
                While r.Read()
                    x.ByCashier.Add(New CashierRow With {
                        .Name = r.GetString("full_name"), .Receipts = N(r, "n"), .Net = D(r, "net"),
                        .VoidCount = N(r, "vn"), .VoidTotal = D(r, "vt")})
                End While
            End Using
            Return x
        End Function

        ''' <summary>X reading for one business day (live), with the Z reading details when it is closed.</summary>
        Public Shared Function Reading(day As DateTime) As DayReading
            Using conn = Db.OpenConnection()
                Dim x = Summarize(conn, Nothing, day.Date, day.Date.AddDays(1))
                FillClose(conn, Nothing, x)
                Return x
            End Using
        End Function

        Friend Shared Sub FillClose(conn As MySqlConnection, tx As MySqlTransaction, x As DayReading)
            Using c As New MySqlCommand(
                "SELECT dc.day_close_id, dc.closed_at, u.full_name FROM day_closes dc JOIN users u ON u.user_id = dc.closed_by " &
                "WHERE dc.business_date = @d", conn, tx)
                c.Parameters.AddWithValue("@d", x.BusinessDate.Date)
                Using r = c.ExecuteReader()
                    If r.Read() Then
                        x.DayCloseId = r.GetInt32("day_close_id")
                        x.ClosedAt = r.GetDateTime("closed_at")
                        x.ClosedBy = r.GetString("full_name")
                    End If
                End Using
            End Using
        End Sub

        ''' <summary>Every report table for [fromDate, toDate).</summary>
        Public Shared Function Load(fromDate As DateTime, toDate As DateTime) As ReportData
            Dim data As New ReportData With {.FromDate = fromDate, .ToDate = toDate}
            Using conn = Db.OpenConnection()
                data.Summary = Summarize(conn, Nothing, fromDate, toDate)
                data.Cashiers = data.Summary.ByCashier

                Using c = Cmd(
                    "SELECT DATE(s.sale_date) AS d, SUM(s.status = 'completed') AS n, " &
                    "       SUM(CASE WHEN s.status = 'completed' THEN s.subtotal ELSE 0 END) AS gross, " &
                    "       SUM(CASE WHEN s.status = 'completed' THEN s.discount_amount ELSE 0 END) AS disc, " &
                    "       SUM(CASE WHEN s.status = 'completed' THEN s.vat_amount ELSE 0 END) AS vat, " &
                    "       SUM(CASE WHEN s.status = 'completed' THEN s.total ELSE 0 END) AS net, " &
                    "       SUM(s.status = 'voided') AS vn, SUM(CASE WHEN s.status = 'voided' THEN s.total ELSE 0 END) AS vt, " &
                    "       MAX(dc.day_close_id IS NOT NULL) AS closed " &
                    "FROM sales s LEFT JOIN day_closes dc ON dc.business_date = DATE(s.sale_date) " &
                    "WHERE s.status IN ('completed','voided') AND s.sale_date >= @f AND s.sale_date < @t " &
                    "GROUP BY DATE(s.sale_date) ORDER BY d DESC", conn, Nothing, fromDate, toDate),
                      r = c.ExecuteReader()
                    While r.Read()
                        data.Daily.Add(New DailyRow With {
                            .Day = r.GetDateTime("d"), .Receipts = N(r, "n"), .Gross = D(r, "gross"), .Discounts = D(r, "disc"),
                            .Vat = D(r, "vat"), .Net = D(r, "net"), .VoidCount = N(r, "vn"), .VoidTotal = D(r, "vt"),
                            .Closed = N(r, "closed") <> 0})
                    End While
                End Using

                Using c = Cmd(
                    "SELECT si.product_id, " &
                    "       (SELECT si2.product_name FROM sale_items si2 WHERE si2.product_id = si.product_id ORDER BY si2.sale_item_id DESC LIMIT 1) AS name, " &
                    "       SUM(si.qty) AS qty, SUM(si.line_total) AS amt, COUNT(DISTINCT si.sale_id) AS receipts " &
                    "FROM sale_items si JOIN sales s ON s.sale_id = si.sale_id " &
                    "WHERE s.status = 'completed' AND s.sale_date >= @f AND s.sale_date < @t " &
                    "GROUP BY si.product_id ORDER BY qty DESC, amt DESC LIMIT 50", conn, Nothing, fromDate, toDate),
                      r = c.ExecuteReader()
                    While r.Read()
                        data.BestSellers.Add(New BestSellerRow With {
                            .ProductName = r.GetString("name"), .Qty = N(r, "qty"), .Amount = D(r, "amt"), .Receipts = N(r, "receipts")})
                    End While
                End Using

                If data.Summary.CashCount > 0 OrElse data.Summary.CashTotal > 0D Then
                    data.Payments.Add(New PaymentRow With {.Method = "Cash", .Receipts = data.Summary.CashCount, .Amount = data.Summary.CashTotal})
                End If
                If data.Summary.GCashCount > 0 OrElse data.Summary.GCashTotal > 0D Then
                    data.Payments.Add(New PaymentRow With {.Method = "GCash", .Receipts = data.Summary.GCashCount, .Amount = data.Summary.GCashTotal})
                End If

                Using c = Cmd(
                    "SELECT s.receipt_no, s.sale_date, s.total, cu.full_name AS cashier, v.reason, v.notes, v.voided_at, " &
                    "       rq.full_name AS requested_by, ap.full_name AS approved_by " &
                    "FROM voids v JOIN sales s ON s.sale_id = v.sale_id JOIN users cu ON cu.user_id = s.user_id " &
                    "JOIN users rq ON rq.user_id = v.requested_by JOIN users ap ON ap.user_id = v.approved_by " &
                    "WHERE s.sale_date >= @f AND s.sale_date < @t ORDER BY v.voided_at DESC", conn, Nothing, fromDate, toDate),
                      r = c.ExecuteReader()
                    While r.Read()
                        data.Voids.Add(New VoidRow With {
                            .ReceiptNo = If(r.IsDBNull(r.GetOrdinal("receipt_no")), "", r.GetString("receipt_no")),
                            .SaleDate = r.GetDateTime("sale_date"), .VoidedAt = r.GetDateTime("voided_at"), .Amount = D(r, "total"),
                            .Cashier = r.GetString("cashier"), .Reason = r.GetString("reason"),
                            .Notes = If(r.IsDBNull(r.GetOrdinal("notes")), "", r.GetString("notes")),
                            .RequestedBy = r.GetString("requested_by"), .ApprovedBy = r.GetString("approved_by")})
                    End While
                End Using

                Using c = Cmd(
                    "SELECT dc.day_close_id, dc.business_date, dc.closed_at, u.full_name, dc.net_sales, dc.transaction_count, " &
                    "       dc.void_count, dc.first_receipt, dc.last_receipt " &
                    "FROM day_closes dc JOIN users u ON u.user_id = dc.closed_by " &
                    "WHERE dc.business_date >= DATE(@f) AND dc.business_date < DATE(@t) ORDER BY dc.business_date DESC", conn, Nothing, fromDate, toDate),
                      r = c.ExecuteReader()
                    While r.Read()
                        data.DayCloses.Add(New DayCloseRow With {
                            .DayCloseId = r.GetInt32("day_close_id"), .BusinessDate = r.GetDateTime("business_date"),
                            .ClosedAt = r.GetDateTime("closed_at"), .ClosedBy = r.GetString("full_name"),
                            .NetSales = D(r, "net_sales"), .TransactionCount = N(r, "transaction_count"), .VoidCount = N(r, "void_count"),
                            .FirstReceipt = If(r.IsDBNull(r.GetOrdinal("first_receipt")), "", r.GetString("first_receipt")),
                            .LastReceipt = If(r.IsDBNull(r.GetOrdinal("last_receipt")), "", r.GetString("last_receipt"))})
                    End While
                End Using
            End Using
            Return data
        End Function

        ''' <summary>Business dates that can still be closed: days with paid sales and no Z reading, up to today, plus today.</summary>
        Public Shared Function OpenDays() As List(Of DateTime)
            Dim list As New List(Of DateTime)
            Using conn = Db.OpenConnection(), c As New MySqlCommand(
                "SELECT d FROM ( " &
                "  SELECT DISTINCT DATE(sale_date) AS d FROM sales WHERE status IN ('completed','voided') AND sale_date < CURDATE() + INTERVAL 1 DAY " &
                "  UNION SELECT CURDATE() ) x " &
                "WHERE NOT EXISTS (SELECT 1 FROM day_closes dc WHERE dc.business_date = x.d) ORDER BY d DESC LIMIT 60", conn),
                  r = c.ExecuteReader()
                While r.Read()
                    list.Add(r.GetDateTime(0).Date)
                End While
            End Using
            Return list
        End Function

    End Class

End Namespace
