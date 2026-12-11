Imports System.Drawing.Drawing2D
Imports System.Drawing.Printing
Imports System.Globalization
Imports AsiaticPOS.Models

Namespace Services

    ''' <summary>
    ''' Draws a receipt with System.Drawing.Printing (plan.md section 6, "Receipt layout"),
    ''' in a modern style that still prints well in black on a thermal printer:
    ''' a rounded "A" tile, spaced store name, small section labels with hairlines,
    ''' two-line items, the TOTAL in a black rounded pill, and the senior / PWD
    ''' details in an outlined card. Paper width comes from settings (paper_width
    ''' 58 or 80 mm) and the page is as long as the receipt. Store name, address,
    ''' TIN and footer come from settings. Reprints carry "REPRINT", void slips "VOID".
    ''' Use Document with a preview control, or Print() for the default printer.
    ''' </summary>
    Public NotInheritable Class ReceiptPrinter
        Implements IDisposable

        Private Enum RowKind
            Logo
            Center
            LeftRight
            Label
            Hairline
            Pill
            Banner
            BoxBegin
            BoxEnd
            Gap
        End Enum

        Private NotInheritable Class Row
            Public Kind As RowKind
            Public Left As String = ""
            Public Right As String = ""
            Public Font As Font
            Public RightFont As Font
            Public Height As Single
            Public Indent As Single
            Public Muted As Boolean
        End Class

        Private Const PtPerMm As Single = 72.0F / 25.4F
        ''' <summary>Inner padding of the outlined card (points).</summary>
        Private Const BoxPad As Single = 6.0F

        Private ReadOnly _receipt As ReceiptData
        Private ReadOnly _reading As DayReading
        Private ReadOnly _isZ As Boolean
        Private ReadOnly _settings As IDictionary(Of String, String)
        Private ReadOnly _kind As ReceiptKind
        Private ReadOnly _doc As New PrintDocument()
        Private ReadOnly _body, _bold, _small, _label, _title, _total, _logo As Font
        Private ReadOnly _rows As New List(Of Row)
        Private ReadOnly _paperMm As Integer
        Private ReadOnly _sidePt, _topPt As Single
        Private _inBox As Boolean

        Public Sub New(receipt As ReceiptData, settings As IDictionary(Of String, String), Optional kind As ReceiptKind = ReceiptKind.Original)
            Me.New(receipt, Nothing, False, settings, kind)
        End Sub

        ''' <summary>X reading (isZ = False) or Z reading / day close slip (isZ = True).</summary>
        Public Sub New(reading As DayReading, settings As IDictionary(Of String, String), isZ As Boolean)
            Me.New(Nothing, reading, isZ, settings, ReceiptKind.Original)
        End Sub

        Private Sub New(receipt As ReceiptData, reading As DayReading, isZ As Boolean,
                        settings As IDictionary(Of String, String), kind As ReceiptKind)
            _receipt = receipt
            _reading = reading
            _isZ = isZ
            _settings = If(settings, New Dictionary(Of String, String))
            _kind = kind
            _paperMm = PaperWidthFrom(_settings)

            Dim narrow = _paperMm < 70
            Dim size = If(narrow, 7.0F, 8.5F)
            _body = New Font("Segoe UI", size)
            _small = New Font("Segoe UI", size - 1.0F)
            _bold = New Font("Segoe UI Semibold", size)
            _label = New Font("Segoe UI Semibold", size - 1.5F)
            _title = New Font("Segoe UI Semibold", size + 3.5F)
            _total = New Font("Segoe UI Semibold", size + 3.0F)
            _logo = New Font("Segoe UI Semibold", size + 6.0F)
            _sidePt = If(narrow, 3.5F, 5.0F) * PtPerMm
            _topPt = 5.0F * PtPerMm

            If reading IsNot Nothing Then BuildReadingRows() Else BuildRows()
            Dim heightPt = _topPt * 2 + _rows.Sum(Function(r) r.Height)
            Dim paper As New PaperSize("Receipt " & _paperMm & "mm", ToHundredths(_paperMm * PtPerMm), ToHundredths(heightPt))
            _doc.DocumentName = If(reading IsNot Nothing,
                                   If(isZ, "Z reading ", "X reading ") & reading.BusinessDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                                   If(String.IsNullOrEmpty(receipt.ReceiptNo), "Receipt", receipt.ReceiptNo))
            _doc.DefaultPageSettings.PaperSize = paper
            _doc.DefaultPageSettings.Margins = New Margins(0, 0, 0, 0)
            _doc.OriginAtMargins = False
            AddHandler _doc.PrintPage, AddressOf OnPrintPage
        End Sub

        ''' <summary>The printed text, one line per row (for checks and troubleshooting).</summary>
        Public Function PlainText() As String
            Dim sb As New System.Text.StringBuilder()
            For Each r In _rows
                Select Case r.Kind
                    Case RowKind.Center, RowKind.Label, RowKind.Banner : sb.AppendLine(r.Left)
                    Case RowKind.LeftRight, RowKind.Pill : sb.AppendLine((r.Left & "  " & r.Right).Trim())
                    Case RowKind.Hairline : sb.AppendLine("----")
                End Select
            Next
            Return sb.ToString()
        End Function

        ''' <summary>The document to show in a preview or print.</summary>
        Public ReadOnly Property Document As PrintDocument
            Get
                Return _doc
            End Get
        End Property

        Public ReadOnly Property PaperWidthMm As Integer
            Get
                Return _paperMm
            End Get
        End Property

        ''' <summary>58 or 80 (mm) from settings; 58 when missing or invalid.</summary>
        Public Shared Function PaperWidthFrom(settings As IDictionary(Of String, String)) As Integer
            Dim raw As String = Nothing
            Dim v As Integer
            If settings IsNot Nothing AndAlso settings.TryGetValue("paper_width", raw) AndAlso
               Integer.TryParse(If(raw, "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, v) AndAlso v = 80 Then
                Return 80
            End If
            Return 58
        End Function

        ''' <summary>Prints to the default printer without the "Printing..." pop-up. Returns "" or a plain error.</summary>
        Public Function Print() As String
            Try
                If PrinterSettings.InstalledPrinters.Count = 0 Then Return "No printer is installed on this computer."
                If Not _doc.PrinterSettings.IsValid Then Return "The default printer is not available."
                _doc.PrintController = New StandardPrintController()
                _doc.Print()
                Return ""
            Catch ex As Exception
                Return "The receipt could not be printed. Check that the printer is on and connected."
            End Try
        End Function

        ' ---- Layout --------------------------------------------------------------

        Private Shared Function ToHundredths(points As Single) As Integer
            Return CInt(Math.Ceiling(points / 72.0F * 100.0F))
        End Function

        Private Function Setting(key As String, fallback As String) As String
            Dim v As String = Nothing
            If _settings.TryGetValue(key, v) AndAlso Not String.IsNullOrWhiteSpace(v) Then Return v.Trim()
            Return fallback
        End Function

        Private Shared Function Amount(value As Decimal) As String
            Return value.ToString("#,##0.00", CultureInfo.InvariantCulture)
        End Function

        ''' <summary>"TOTAL" -> "T O T A L" with hair spaces (letter-spacing for headings).</summary>
        Private Shared Function Spaced(text As String) As String
            Return String.Join(ChrW(&H200A), text.ToUpperInvariant().Select(Function(c) c.ToString()))
        End Function

        Private ReadOnly Property ContentWidth As Single
            Get
                Return _paperMm * PtPerMm - _sidePt * 2
            End Get
        End Property

        Private Sub BuildRows()
            Using bmp As New Bitmap(1, 1), g = Graphics.FromImage(bmp)
                g.PageUnit = GraphicsUnit.Point
                Dim r = _receipt
                Dim t = r.Totals

                If _kind = ReceiptKind.Reprint Then AddBanner(g, "REPRINT")
                If _kind = ReceiptKind.Void Then AddBanner(g, "VOID")

                ' Header: tile, spaced store name, address and TIN.
                Dim name = Setting("business_name", "Asiatic Food")
                _rows.Add(New Row With {.Kind = RowKind.Logo, .Height = 30.0F})
                AddGap(5)
                AddCenter(g, Spaced(name), _title)
                AddGap(1)
                AddCenter(g, Setting("address", ""), _small, muted:=True)
                Dim tin = Setting("tin", "")
                If tin.Length > 0 Then AddCenter(g, "VAT REG TIN " & tin, _small, muted:=True)
                AddGap(7)

                ' Receipt details.
                AddPair(g, "Receipt", r.ReceiptNo, _small, rightFont:=_bold, muted:=True)
                AddPair(g, "Date", r.SaleDate.ToString("MMM d, yyyy  h:mm tt", CultureInfo.InvariantCulture), _small, rightFont:=_body, muted:=True)
                AddPair(g, "Cashier", r.CashierName, _small, rightFont:=_body, muted:=True)
                AddGap(5)

                ' VOID slip: why, who and when, before the items.
                If _kind = ReceiptKind.Void AndAlso r.Void IsNot Nothing Then
                    Dim v = r.Void
                    BeginBox()
                    AddPair(g, Spaced("Void details"), "", _label)
                    AddGap(1)
                    AddPair(g, "Reason", v.Reason, _small, rightFont:=_bold, muted:=True)
                    If v.Notes.Length > 0 Then AddPair(g, "Notes: " & v.Notes, "", _small, muted:=True)
                    AddPair(g, "Voided", v.VoidedAt.ToString("MMM d, yyyy  h:mm tt", CultureInfo.InvariantCulture), _small, rightFont:=_body, muted:=True)
                    AddPair(g, "Requested by", v.RequestedBy, _small, rightFont:=_body, muted:=True)
                    AddPair(g, "Approved by", v.ApprovedBy, _small, rightFont:=_body, muted:=True)
                    AddGap(2)
                    AddPair(g, "Stock returned. Receipt number kept.", "", _small, muted:=True)
                    EndBox()
                    AddGap(7)
                End If

                ' Items: name (and amount) on one line, qty × price under it.
                Dim pieces = r.Lines.Sum(Function(l) l.Qty)
                AddLabel(g, $"Items · {pieces}")
                For Each l In r.Lines
                    AddPair(g, l.Name, Amount(l.LineTotal), _bold)
                    AddPair(g, $"{l.Qty} × {Amount(l.Price)}", "", _small, muted:=True)
                    AddGap(2)
                Next
                AddGap(3)

                ' Summary.
                AddLabel(g, "Summary")
                AddPair(g, "Subtotal", Amount(t.Subtotal), _body)
                Select Case t.DiscountType
                    Case Services.DiscountType.Senior, Services.DiscountType.Pwd
                        AddPair(g, $"Less VAT {t.VatRatePercent:0.##}%", "−" & Amount(t.LessVat), _body)
                        AddPair(g, $"{If(t.DiscountType = Services.DiscountType.Senior, "Senior", "PWD")} discount 20%", "−" & Amount(t.DiscountAmount), _body)
                    Case Services.DiscountType.Manual
                        AddPair(g, "Discount", "−" & Amount(t.DiscountAmount), _body)
                End Select
                AddGap(4)
                _rows.Add(New Row With {.Kind = RowKind.Pill, .Left = Spaced(If(_kind = ReceiptKind.Void, "Voided", "Total")),
                                        .Right = "₱" & Amount(t.Total), .Font = _total, .Height = _total.GetHeight(g) + 9.0F})
                AddGap(5)

                ' Payment.
                If r.Method = PaymentMethod.GCash Then
                    AddPair(g, "Paid via GCash", Amount(r.AmountTendered), _body)
                    AddPair(g, "Reference", r.ReferenceNo, _small, rightFont:=_body, muted:=True)
                Else
                    AddPair(g, "Cash", Amount(r.AmountTendered), _body)
                    AddPair(g, "Change", Amount(r.ChangeAmount), _bold)
                End If
                AddGap(5)

                ' VAT breakdown (small, as required on an official receipt).
                AddLabel(g, "VAT")
                AddPair(g, "VATable sales", Amount(t.VatableSales), _small, muted:=True)
                AddPair(g, $"VAT {t.VatRatePercent:0.##}%", Amount(t.VatAmount), _small, muted:=True)
                AddPair(g, "VAT-exempt sales", Amount(t.VatExemptSales), _small, muted:=True)
                AddPair(g, "Zero-rated sales", Amount(0D), _small, muted:=True)
                AddGap(6)

                ' Senior / PWD card.
                If r.DiscountIdNumber.Length > 0 Then
                    Dim who = If(t.DiscountType = Services.DiscountType.Pwd, "PWD", "Senior citizen")
                    BeginBox()
                    AddPair(g, Spaced(who), "", _label)
                    AddGap(1)
                    AddPair(g, "ID no.", r.DiscountIdNumber, _small, rightFont:=_bold, muted:=True)
                    AddPair(g, "Name", r.DiscountCustomerName, _small, rightFont:=_body, muted:=True)
                    AddGap(9)
                    AddPair(g, "Signature  ______________________", "", _small, muted:=True)
                    EndBox()
                    AddGap(8)
                End If

                ' Footer.
                _rows.Add(New Row With {.Kind = RowKind.Hairline, .Height = 6.0F})
                AddGap(3)
                AddCenter(g, Setting("receipt_footer", "Thank you, come again!"), _bold)
                AddCenter(g, "Keep this receipt for returns.", _small, muted:=True)
                If _kind = ReceiptKind.Reprint Then AddGap(3) : AddCenter(g, Spaced("Reprint") & "  ·  not a new sale", _label)
                If _kind = ReceiptKind.Void Then AddGap(3) : AddCenter(g, Spaced("Void") & "  ·  this sale was cancelled", _label)
            End Using
        End Sub

        ''' <summary>X / Z reading slip: same look as the receipt, day totals instead of items.</summary>
        Private Sub BuildReadingRows()
            Using bmp As New Bitmap(1, 1), g = Graphics.FromImage(bmp)
                g.PageUnit = GraphicsUnit.Point
                Dim x = _reading
                Dim inv = CultureInfo.InvariantCulture

                AddBanner(g, If(_isZ, "Z reading", "X reading"))
                Dim name = Setting("business_name", "Asiatic Food")
                _rows.Add(New Row With {.Kind = RowKind.Logo, .Height = 30.0F})
                AddGap(5)
                AddCenter(g, Spaced(name), _title)
                AddGap(1)
                AddCenter(g, Setting("address", ""), _small, muted:=True)
                Dim tin = Setting("tin", "")
                If tin.Length > 0 Then AddCenter(g, "VAT REG TIN " & tin, _small, muted:=True)
                AddGap(7)

                AddPair(g, "Business date", x.BusinessDate.ToString("ddd, MMM d, yyyy", inv), _small, rightFont:=_bold, muted:=True)
                AddPair(g, "Printed", DateTime.Now.ToString("MMM d, yyyy  h:mm tt", inv), _small, rightFont:=_body, muted:=True)
                If x.IsClosed Then
                    AddPair(g, "Closed", x.ClosedAt.ToString("MMM d, yyyy  h:mm tt", inv), _small, rightFont:=_body, muted:=True)
                    AddPair(g, "Closed by", x.ClosedBy, _small, rightFont:=_body, muted:=True)
                End If
                AddPair(g, "Receipts", If(x.FirstReceipt.Length = 0, "none", x.FirstReceipt & " – " & x.LastReceipt), _small, rightFont:=_body, muted:=True)
                AddGap(5)

                AddLabel(g, "Sales")
                AddPair(g, "Gross sales", Amount(x.GrossSales), _body)
                If x.LessVat > 0D Then AddPair(g, "Less VAT (senior/PWD)", "−" & Amount(x.LessVat), _body)
                AddPair(g, "Discounts", "−" & Amount(x.TotalDiscounts), _body)
                AddGap(4)
                _rows.Add(New Row With {.Kind = RowKind.Pill, .Left = Spaced("Net sales"), .Right = "₱" & Amount(x.NetSales), .Font = _total, .Height = _total.GetHeight(g) + 9.0F})
                AddGap(5)
                AddPair(g, "Transactions", x.TransactionCount.ToString(inv), _body)
                AddPair(g, "Voids", $"{x.VoidCount}  ·  {Amount(x.VoidTotal)}", _body)
                AddGap(5)

                AddLabel(g, "Payments")
                AddPair(g, $"Cash ({x.CashCount})", Amount(x.CashTotal), _body)
                AddPair(g, $"GCash ({x.GCashCount})", Amount(x.GCashTotal), _body)
                AddGap(5)

                AddLabel(g, "VAT")
                AddPair(g, "VATable sales", Amount(x.VatableSales), _small, muted:=True)
                AddPair(g, "VAT", Amount(x.TotalVat), _small, muted:=True)
                AddPair(g, "VAT-exempt sales", Amount(x.VatExemptSales), _small, muted:=True)
                AddPair(g, "Zero-rated sales", Amount(0D), _small, muted:=True)
                AddGap(5)

                AddLabel(g, "Discounts")
                AddPair(g, $"Senior ({x.SeniorCount})", Amount(x.SeniorAmount), _small, muted:=True)
                AddPair(g, $"PWD ({x.PwdCount})", Amount(x.PwdAmount), _small, muted:=True)
                AddPair(g, $"Manual ({x.ManualCount})", Amount(x.ManualAmount), _small, muted:=True)
                AddGap(5)

                If x.ByCashier.Count > 0 Then
                    AddLabel(g, "Cashiers")
                    For Each c In x.ByCashier
                        AddPair(g, $"{c.Name} ({c.Receipts})", Amount(c.Net), _small, muted:=True)
                    Next
                    AddGap(5)
                End If

                _rows.Add(New Row With {.Kind = RowKind.Hairline, .Height = 6.0F})
                AddGap(3)
                If _isZ Then
                    AddCenter(g, "Day closed. No more sales or voids", _bold)
                    AddCenter(g, "for this business date.", _bold)
                Else
                    AddCenter(g, "X reading · the day is still open", _bold)
                End If
                AddGap(10)
                AddPair(g, "Signature  ______________________", "", _small, muted:=True)
            End Using
        End Sub

        Private Sub AddGap(pt As Single)
            _rows.Add(New Row With {.Kind = RowKind.Gap, .Height = pt})
        End Sub

        Private Sub AddLabel(g As Graphics, text As String)
            _rows.Add(New Row With {.Kind = RowKind.Label, .Left = Spaced(text), .Font = _label, .Height = _label.GetHeight(g) + 3.0F})
        End Sub

        Private Sub AddBanner(g As Graphics, text As String)
            _rows.Add(New Row With {.Kind = RowKind.Banner, .Left = Spaced(text), .Font = _total, .Height = _total.GetHeight(g) + 8.0F})
            AddGap(8)
        End Sub

        Private Sub BeginBox()
            _rows.Add(New Row With {.Kind = RowKind.BoxBegin, .Height = BoxPad})
            _inBox = True
        End Sub

        Private Sub EndBox()
            _inBox = False
            _rows.Add(New Row With {.Kind = RowKind.BoxEnd, .Height = BoxPad})
        End Sub

        Private Sub AddCenter(g As Graphics, text As String, font As Font, Optional muted As Boolean = False)
            If String.IsNullOrWhiteSpace(text) Then Return
            For Each line In Wrap(g, text, font, ContentWidth)
                _rows.Add(New Row With {.Kind = RowKind.Center, .Left = line, .Font = font, .Height = font.GetHeight(g), .Muted = muted})
            Next
        End Sub

        ''' <summary>Text on the left (wrapped) and a value on the right of the first line.</summary>
        Private Sub AddPair(g As Graphics, left As String, right As String, font As Font,
                            Optional rightFont As Font = Nothing, Optional muted As Boolean = False)
            Dim rf = If(rightFont, font)
            Dim indent = If(_inBox, BoxPad, 0.0F)
            Dim avail = ContentWidth - indent * 2
            Dim rightW = If(right.Length = 0, 0.0F, Measure(g, right, rf) + 6.0F)
            Dim lines = Wrap(g, left, font, Math.Max(20.0F, avail - rightW))
            For i = 0 To lines.Count - 1
                Dim h = font.GetHeight(g)
                If i = 0 AndAlso right.Length > 0 Then h = Math.Max(h, rf.GetHeight(g))
                _rows.Add(New Row With {.Kind = RowKind.LeftRight, .Left = lines(i), .Right = If(i = 0, right, ""),
                                        .Font = font, .RightFont = rf, .Height = h, .Indent = indent, .Muted = muted})
            Next
        End Sub

        Private Shared Function Measure(g As Graphics, text As String, font As Font) As Single
            Return g.MeasureString(text, font, PointF.Empty, StringFormat.GenericTypographic).Width
        End Function

        ''' <summary>Greedy word wrap; very long words are cut.</summary>
        Private Shared Function Wrap(g As Graphics, text As String, font As Font, width As Single) As List(Of String)
            Dim result As New List(Of String)
            Dim current = ""
            For Each word In text.Split(" "c)
                Dim tryLine = If(current.Length = 0, word, current & " " & word)
                If Measure(g, tryLine, font) <= width OrElse current.Length = 0 AndAlso word.Length = 0 Then
                    current = tryLine
                    Continue For
                End If
                If current.Length > 0 Then result.Add(current)
                current = word
                While current.Length > 1 AndAlso Measure(g, current, font) > width
                    Dim cut = current.Length - 1
                    While cut > 1 AndAlso Measure(g, current.Substring(0, cut), font) > width
                        cut -= 1
                    End While
                    result.Add(current.Substring(0, cut))
                    current = current.Substring(cut)
                End While
            Next
            If current.Length > 0 OrElse result.Count = 0 Then result.Add(current)
            Return result
        End Function

        ' ---- Drawing -------------------------------------------------------------

        Private Shared Function Rounded(r As RectangleF, radius As Single) As GraphicsPath
            Dim p As New GraphicsPath()
            Dim d = Math.Min(radius * 2, Math.Min(r.Width, r.Height))
            p.AddArc(r.X, r.Y, d, d, 180, 90)
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90)
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90)
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90)
            p.CloseFigure()
            Return p
        End Function

        Private Sub OnPrintPage(sender As Object, e As PrintPageEventArgs)
            Dim g = e.Graphics
            ' A real printer's origin is its printable area; move back to the paper edge.
            If Not _doc.PrintController.IsPreview Then
                g.TranslateTransform(-e.PageSettings.HardMarginX * 0.72F, -e.PageSettings.HardMarginY * 0.72F)
            End If
            g.PageUnit = GraphicsUnit.Point
            g.SmoothingMode = SmoothingMode.AntiAlias
            g.TextRenderingHint = Drawing.Text.TextRenderingHint.AntiAliasGridFit

            Dim x = _sidePt, w = ContentWidth
            Dim y = _topPt
            Dim boxTop As Single = 0
            Using left As New StringFormat(StringFormat.GenericTypographic) With {.Alignment = StringAlignment.Near},
                  right As New StringFormat(StringFormat.GenericTypographic) With {.Alignment = StringAlignment.Far},
                  center As New StringFormat(StringFormat.GenericTypographic) With {.Alignment = StringAlignment.Center},
                  ink As New SolidBrush(Color.Black),
                  soft As New SolidBrush(Color.FromArgb(85, 85, 85)),
                  white As New SolidBrush(Color.White),
                  hair As New Pen(Color.Black, 0.5F)
                ' NoClip + a tall box: GDI+ drops a line that does not fit its box, and on
                ' some printers a line measures a little taller than on screen.
                For Each sf In {left, right, center}
                    sf.FormatFlags = sf.FormatFlags Or StringFormatFlags.NoWrap Or StringFormatFlags.NoClip
                Next
                For Each row In _rows
                    Dim boxH = row.Height * 2
                    Select Case row.Kind
                        Case RowKind.Logo
                            ' Brand symbol in black; a white ring keeps the swoosh readable where it crosses the arch.
                            Dim s = row.Height
                            UI.Theming.BrandMark.DrawSymbol(g, New RectangleF(x + (w - s) / 2, y, s, s), Color.Black, Color.Black, Color.White)
                        Case RowKind.Center
                            g.DrawString(row.Left, row.Font, If(row.Muted, soft, ink), New RectangleF(x, y, w, boxH), center)
                        Case RowKind.LeftRight
                            Dim lx = x + row.Indent, lw = w - row.Indent * 2
                            g.DrawString(row.Left, row.Font, If(row.Muted, soft, ink), New RectangleF(lx, y + (row.Height - row.Font.GetHeight(g)), lw, boxH), left)
                            If row.Right.Length > 0 Then
                                g.DrawString(row.Right, row.RightFont, ink, New RectangleF(lx, y + (row.Height - row.RightFont.GetHeight(g)), lw, boxH), right)
                            End If
                        Case RowKind.Label
                            g.DrawString(row.Left, row.Font, ink, New RectangleF(x, y, w, boxH), left)
                            Dim tw = Measure(g, row.Left, row.Font) + 5.0F
                            Dim mid = y + row.Font.GetHeight(g) / 2 + 0.5F
                            g.DrawLine(hair, x + tw, mid, x + w, mid)
                        Case RowKind.Hairline
                            g.DrawLine(hair, x, y + row.Height / 2, x + w, y + row.Height / 2)
                        Case RowKind.Pill, RowKind.Banner
                            Dim rect As New RectangleF(x, y, w, row.Height)
                            Using path = Rounded(rect, row.Height / 2)
                                g.FillPath(ink, path)
                            End Using
                            Dim th = row.Font.GetHeight(g)
                            Dim ty = y + (row.Height - th) / 2
                            Dim inset = row.Height / 2
                            If row.Kind = RowKind.Banner Then
                                g.DrawString(row.Left, row.Font, white, New RectangleF(x, ty, w, th * 2), center)
                            Else
                                g.DrawString(row.Left, row.Font, white, New RectangleF(x + inset, ty, w - inset * 2, th * 2), left)
                                g.DrawString(row.Right, row.Font, white, New RectangleF(x + inset, ty, w - inset * 2, th * 2), right)
                            End If
                        Case RowKind.BoxBegin
                            boxTop = y
                        Case RowKind.BoxEnd
                            Using path = Rounded(New RectangleF(x, boxTop, w, y + row.Height - boxTop), 6.0F),
                                  p As New Pen(Color.Black, 0.7F)
                                g.DrawPath(p, path)
                            End Using
                    End Select
                    y += row.Height
                Next
            End Using
            e.HasMorePages = False
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            _doc.Dispose()
            For Each f In {_body, _small, _bold, _label, _title, _total, _logo}
                f.Dispose()
            Next
        End Sub

    End Class

End Namespace
