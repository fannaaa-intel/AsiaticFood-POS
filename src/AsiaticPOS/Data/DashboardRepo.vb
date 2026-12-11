Imports AsiaticPOS.Models
Imports MySql.Data.MySqlClient

Namespace Data

    ''' <summary>Net sales and receipt count for one day (completed sales only; voids excluded).</summary>
    Public Structure DayTotal
        Public Total As Decimal
        Public Count As Integer
    End Structure

    ''' <summary>Everything the dashboard shows, read in one go.</summary>
    Public NotInheritable Class DashboardData
        ''' <summary>Business date the numbers were read for (database date).</summary>
        Public Property Today As DateTime
        ''' <summary>Completed sales per day, about 13 months back (missing day = no sales).</summary>
        Public Property Daily As New Dictionary(Of DateTime, DayTotal)
        Public Property VoidsToday As Integer
        Public Property VoidTotalToday As Decimal
        Public Property HeldCount As Integer
        Public Property Recent As New List(Of SaleListItem)
        ''' <summary>Active products at or below their low-stock level, emptiest first.</summary>
        Public Property LowStock As New List(Of Product)

        Public Function Day(d As DateTime) As DayTotal
            Dim v As DayTotal
            Daily.TryGetValue(d.Date, v)
            Return v
        End Function

        ''' <summary>Sum over [fromDate, toDate] inclusive.</summary>
        Public Function Range(fromDate As DateTime, toDate As DateTime) As DayTotal
            Dim r As DayTotal
            Dim d = fromDate.Date
            While d <= toDate.Date
                Dim v = Day(d)
                r.Total += v.Total
                r.Count += v.Count
                d = d.AddDays(1)
            End While
            Return r
        End Function
    End Class

    ''' <summary>Reads the dashboard numbers. Parameterized queries only.</summary>
    Public NotInheritable Class DashboardRepo

        Private Sub New()
        End Sub

        Public Shared Function Load() As DashboardData
            Dim data As New DashboardData()
            Using conn = Db.OpenConnection()
                Using c As New MySqlCommand("SELECT CURDATE()", conn)
                    data.Today = Convert.ToDateTime(c.ExecuteScalar()).Date
                End Using

                ' Daily totals for 13 months (enough for 12 monthly bars plus the month before).
                Dim fromDate = New DateTime(data.Today.Year, data.Today.Month, 1).AddMonths(-12)
                Using c As New MySqlCommand(
                    "SELECT DATE(sale_date) AS d, SUM(total) AS t, COUNT(*) AS n FROM sales " &
                    "WHERE status = 'completed' AND sale_date >= @from GROUP BY DATE(sale_date)", conn)
                    c.Parameters.AddWithValue("@from", fromDate)
                    Using r = c.ExecuteReader()
                        While r.Read()
                            data.Daily(r.GetDateTime("d").Date) = New DayTotal With {.Total = r.GetDecimal("t"), .Count = Convert.ToInt32(r("n"))}
                        End While
                    End Using
                End Using

                Using c As New MySqlCommand(
                    "SELECT COUNT(*) AS n, COALESCE(SUM(s.total), 0) AS t FROM voids v JOIN sales s ON s.sale_id = v.sale_id " &
                    "WHERE v.voided_at >= CURDATE() AND v.voided_at < CURDATE() + INTERVAL 1 DAY", conn)
                    Using r = c.ExecuteReader()
                        If r.Read() Then
                            data.VoidsToday = Convert.ToInt32(r("n"))
                            data.VoidTotalToday = Convert.ToDecimal(r("t"))
                        End If
                    End Using
                End Using

                Using c As New MySqlCommand("SELECT COUNT(*) FROM sales WHERE status = 'held'", conn)
                    data.HeldCount = Convert.ToInt32(c.ExecuteScalar())
                End Using
            End Using

            data.Recent = SaleRepo.Search(Nothing, Nothing, Nothing, "", 0, limit:=8)
            data.LowStock = ProductRepo.GetAll().
                Where(Function(p) p.IsActive AndAlso p.Stock <> StockState.Ok).
                OrderBy(Function(p) p.StockQty).ThenBy(Function(p) p.Name).ToList()
            Return data
        End Function

    End Class

End Namespace
