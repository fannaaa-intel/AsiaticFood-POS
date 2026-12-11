Imports System.Globalization
Imports System.Threading.Tasks
Imports AsiaticPOS.Data
Imports AsiaticPOS.Models
Imports AsiaticPOS.Services
Imports AsiaticPOS.UI.Forms
Imports AsiaticPOS.UI.Theming

Namespace UI.Views

    ''' <summary>
    ''' Settings (admin, plan.md screen 12 / Phase 10):
    '''   left  : store &amp; receipt settings - store name, TIN, address, email, VAT rate,
    '''           receipt prefix (with the next number), paper width, receipt footer;
    '''           Save (primary) / Undo changes, errors under each field.
    '''   right : a live sample receipt that redraws as you type (it uses the typed
    '''           VAT rate, so the VAT split shows how the math changes), and
    '''           "Your password" with Change password.
    ''' Saved settings drive every receipt and the VAT math on the selling screen.
    ''' </summary>
    Public Class SettingsView
        Inherits UserControl
        Implements IPageView

        Private ReadOnly _formCard As New Card() With {.Padding = New Padding(0)}
        Private ReadOnly _formHeader As New SectionHeader("Store & receipt", "Prints on every receipt. VAT rate is used for every sale.")
        Private ReadOnly _name As New InputBox() With {.MaxLength = 60, .Placeholder = "Asiatic Food"}
        Private ReadOnly _tin As New InputBox() With {.MaxLength = 20, .Placeholder = "123-456-789-000"}
        Private ReadOnly _address As New InputBox() With {.MaxLength = 150, .Placeholder = "Street, barangay, town, province"}
        Private ReadOnly _email As New InputBox() With {.MaxLength = 100, .Placeholder = "Optional"}
        Private ReadOnly _vat As New InputBox() With {.Prefix = "%", .Numeric = NumericKind.Money, .MaxLength = 5, .Placeholder = "12"}
        Private ReadOnly _prefix As New InputBox() With {.MaxLength = 8, .Placeholder = "OR-"}
        Private ReadOnly _paper As New SegmentedControl()
        Private ReadOnly _footer As New InputBox() With {.MaxLength = 120, .Placeholder = "Thank you, come again!"}
        Private ReadOnly _fields As New List(Of (Key As String, Caption As Label, Input As Control, Note As Label, Hint As String))
        Private ReadOnly _dirtyNote As New Label()
        Private ReadOnly _undo As New RoundedButton("Undo changes", ButtonKind.Secondary) With {.Glyph = ChrW(&HE7A7)}
        Private ReadOnly _save As New RoundedButton("Save settings", ButtonKind.Primary) With {.Glyph = ChrW(&HE74E)}

        Private ReadOnly _previewCard As New Card() With {.Padding = New Padding(0)}
        Private ReadOnly _previewHeader As New SectionHeader("Receipt preview", "Sample sale · updates as you type")
        Private ReadOnly _preview As New PrintPreviewControl() With {.AutoZoom = True, .UseAntiAlias = True}
        Private ReadOnly _vatLine As New Label()
        Private ReadOnly _passCard As New Card() With {.Padding = New Padding(0)}
        Private ReadOnly _passHeader As New SectionHeader("Your password", "")
        Private ReadOnly _changePass As New RoundedButton("Change password", ButtonKind.Secondary) With {.Glyph = ChrW(&HE8D7)}
        Private ReadOnly _backupHeader As New SectionHeader("Database backup", "No backup yet")
        Private ReadOnly _backup As New RoundedButton("Back up now", ButtonKind.Secondary) With {.Glyph = ChrW(&HE896)}
        Private ReadOnly _openFolder As New IconButton(ChrW(&HE8B7), "Open the backups folder")
        Private _lastBackupFolder As String = ""
        Private ReadOnly _debounce As New Timer() With {.Interval = 300}

        Private _saved As New StoreSettings()
        Private _printer As ReceiptPrinter
        Private _loading As Boolean
        Private _filling As Boolean
        Private _loadedOnce As Boolean

        Public Sub New()
            AutoScaleMode = AutoScaleMode.None
            BackColor = Theme.Canvas
            DoubleBuffered = True

            _paper.AddOption("58 mm")
            _paper.AddOption("80 mm")
            AddField("name", "Store name", _name)
            AddField("tin", "TIN (VAT registration)", _tin, "BIR format: 123-456-789-000")
            AddField("address", "Address", _address)
            AddField("email", "Email", _email, "Optional, not printed")
            AddField("vat", "VAT rate", _vat, "Prices already include VAT")
            AddField("prefix", "Receipt prefix", _prefix)
            AddField("paper", "Paper width", _paper, "Width of the receipt printer roll")
            AddField("footer", "Receipt footer", _footer, "Last line on every receipt")

            _dirtyNote.Font = Theme.CaptionSemibold
            _dirtyNote.ForeColor = Theme.WarningFg
            _dirtyNote.BackColor = Theme.Surface
            _dirtyNote.TextAlign = ContentAlignment.MiddleLeft
            For Each b In {_undo, _save, _changePass, _backup}
                b.Width = b.PreferredWidth()
            Next
            _formCard.Controls.AddRange(New Control() {_formHeader, _dirtyNote, _undo, _save})
            For Each f In _fields
                _formCard.Controls.AddRange(New Control() {f.Caption, f.Input, f.Note})
            Next

            _vatLine.Font = Theme.Caption
            _vatLine.ForeColor = Theme.TextMuted
            _vatLine.BackColor = Theme.Surface
            _vatLine.TextAlign = ContentAlignment.MiddleLeft
            _vatLine.AutoEllipsis = True
            _preview.BackColor = Theme.Canvas
            _previewCard.Controls.AddRange(New Control() {_previewHeader, _preview, _vatLine})
            _passCard.Controls.AddRange(New Control() {_passHeader, _changePass, _backupHeader, _backup, _openFolder})
            Controls.AddRange(New Control() {_formCard, _previewCard, _passCard})

            For Each box In {_name, _tin, _address, _email, _vat, _prefix, _footer}
                AddHandler box.TextChanged, Sub() OnEdited()
            Next
            AddHandler _paper.SelectionChanged, Sub() OnEdited()
            AddHandler _debounce.Tick, Sub()
                                           _debounce.Stop()
                                           RenderPreview()
                                       End Sub
            AddHandler _save.Click, AddressOf Save
            AddHandler _undo.Click, Sub()
                                        Fill(_saved)
                                        ClearErrors()
                                    End Sub
            AddHandler _changePass.Click, AddressOf ChangePassword
            AddHandler _backup.Click, AddressOf BackUpNow
            AddHandler _openFolder.Click, Sub() OpenBackupFolder()
            UpdateDirty()
        End Sub

        Private Sub AddField(key As String, caption As String, input As Control, Optional hint As String = "")
            Dim cap As New Label() With {.Text = caption, .Font = Theme.CaptionSemibold, .ForeColor = Theme.TextPrimary,
                                         .BackColor = Theme.Surface, .AutoSize = True}
            Dim note As New Label() With {.Text = hint, .Font = Theme.Caption, .ForeColor = Theme.TextMuted, .BackColor = Theme.Surface, .AutoEllipsis = True}
            _fields.Add((key, cap, input, note, hint))
        End Sub

        ' ---- Layout ------------------------------------------------------------
        Protected Overrides Sub OnLayout(e As LayoutEventArgs)
            MyBase.OnLayout(e)
            If _passCard Is Nothing OrElse _fields.Count < 8 Then Return
            Dim w = ClientSize.Width, h = ClientSize.Height
            Dim gap = Theme.Dpi(20)
            Dim rightW = Math.Min(Theme.Dpi(360), Math.Max(Theme.Dpi(300), w \ 3))
            _formCard.SetBounds(0, 0, w - rightW - gap, h)
            Dim passH = Theme.Dpi(222)
            _passCard.SetBounds(w - rightW, h - passH, rightW, passH)
            _previewCard.SetBounds(w - rightW, 0, rightW, h - passH - gap)

            ' Form card: header, 2-column rows, footer bar.
            Dim cw = _formCard.ClientSize.Width, ch = _formCard.ClientSize.Height
            Dim pad = Theme.Dpi(24)
            _formHeader.SetBounds(pad, Theme.Dpi(14), cw - pad * 2, Theme.Dpi(48))
            Dim colGap = Theme.Dpi(18)
            Dim colW = (cw - pad * 2 - colGap) \ 2
            Dim rowH = Theme.Dpi(92)
            ' (key, column 0/1, row, span 2 columns?)
            Dim plan = {("name", 0, 0, False), ("tin", 1, 0, False), ("address", 0, 1, True), ("email", 0, 2, False), ("vat", 1, 2, False),
                        ("prefix", 0, 3, False), ("paper", 1, 3, False), ("footer", 0, 4, True)}
            Dim top = Theme.Dpi(78)
            For Each p In plan
                Dim f = _fields.First(Function(x) x.Key = p.Item1)
                Dim x0 = pad + p.Item2 * (colW + colGap)
                Dim fw = If(p.Item4, colW * 2 + colGap, colW)
                Dim y0 = top + p.Item3 * rowH
                f.Caption.Location = New Point(x0 + 2, y0)
                f.Input.SetBounds(x0, y0 + Theme.Dpi(22), fw, Theme.Dpi(46))
                f.Note.SetBounds(x0 + 2, y0 + Theme.Dpi(70), fw, Theme.Dpi(18))
            Next
            Dim by = ch - Theme.Dpi(20) - _save.Height
            _save.Location = New Point(cw - pad - _save.Width, by)
            _undo.Location = New Point(_save.Left - Theme.Dpi(10) - _undo.Width, by)
            _dirtyNote.SetBounds(pad, by, Math.Max(0, _undo.Left - pad - Theme.Dpi(10)), _save.Height)

            ' Preview card
            Dim pw = _previewCard.ClientSize.Width, ph = _previewCard.ClientSize.Height
            _previewHeader.SetBounds(Theme.Dpi(18), Theme.Dpi(14), pw - Theme.Dpi(36), Theme.Dpi(48))
            _vatLine.SetBounds(Theme.Dpi(18), ph - Theme.Dpi(36), pw - Theme.Dpi(36), Theme.Dpi(24))
            _preview.SetBounds(Theme.Dpi(12), Theme.Dpi(66), pw - Theme.Dpi(24), _vatLine.Top - Theme.Dpi(72))

            ' Password card
            Dim qw = _passCard.ClientSize.Width
            _passHeader.SetBounds(Theme.Dpi(18), Theme.Dpi(14), qw - Theme.Dpi(36), Theme.Dpi(48))
            _changePass.Location = New Point(Theme.Dpi(18), Theme.Dpi(64))
            _backupHeader.SetBounds(Theme.Dpi(18), Theme.Dpi(120), qw - Theme.Dpi(36), Theme.Dpi(48))
            _backup.Location = New Point(Theme.Dpi(18), Theme.Dpi(170))
            _openFolder.Location = New Point(_backup.Right + Theme.Dpi(8), _backup.Top + (_backup.Height - _openFolder.Height) \ 2)
        End Sub

        ' ---- Data --------------------------------------------------------------
        Public Sub OnNavigatedTo() Implements IPageView.OnNavigatedTo
            Dim u = Session.CurrentUser
            If u IsNot Nothing Then _passHeader.SetText("Your password", $"Signed in as {u.FullName} (@{u.Username})")
            ' Reload unless the admin left unsaved edits here (they stay until saved or undone).
            If Not _loadedOnce OrElse Not IsDirty() Then
                Dim t = ReloadAsync()
            End If
        End Sub

        Private Async Function ReloadAsync() As Task
            If _loading Then Return
            _loading = True
            Try
                Dim s = Await Task.Run(Function() SettingsService.Load())
                If IsDisposed Then Return
                _saved = s
                _loadedOnce = True
                Fill(s)
                ShowLastBackup()
            Catch ex As Exception
                TryCast(FindForm(), MainForm)?.ShowToast(Db.FriendlyMessage(ex), ToastKind.Error)
            Finally
                _loading = False
            End Try
        End Function

        Private Sub Fill(s As StoreSettings)
            _filling = True
            _name.Text = s.BusinessName
            _tin.Text = s.Tin
            _address.Text = s.Address
            _email.Text = s.Email
            _vat.Text = s.VatRate.ToString("0.##", CultureInfo.InvariantCulture)
            _prefix.Text = s.ReceiptPrefix
            _paper.SelectedIndex = If(s.PaperWidth = 80, 1, 0)
            _footer.Text = s.ReceiptFooter
            _filling = False
            OnEdited()
        End Sub

        ''' <summary>The settings as typed now (VAT rate -1 when it isn't a number).</summary>
        Private Function Current() As StoreSettings
            Dim vat As Decimal
            If Not Decimal.TryParse(_vat.Text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, vat) Then vat = -1D
            Return New StoreSettings With {
                .BusinessName = _name.Text.Trim(), .Tin = _tin.Text.Trim(), .Address = _address.Text.Trim(), .Email = _email.Text.Trim(),
                .VatRate = vat, .ReceiptPrefix = _prefix.Text.Trim(), .PaperWidth = If(_paper.SelectedIndex = 1, 80, 58),
                .ReceiptFooter = _footer.Text.Trim(), .NextReceiptNo = _saved.NextReceiptNo}
        End Function

        Private Function IsDirty() As Boolean
            Dim a = Current().ToDictionary(), b = _saved.ToDictionary()
            Return a.Any(Function(kv) b(kv.Key) <> kv.Value)
        End Function

        Private Sub OnEdited()
            If _filling Then Return
            UpdateDirty()
            Dim prefixField = _fields.First(Function(f) f.Key = "prefix")
            If prefixField.Note.ForeColor <> Theme.DangerFg Then
                Dim p = If(_prefix.Text.Trim().Length = 0, "OR-", _prefix.Text.Trim())
                prefixField.Note.Text = $"Next receipt: {p}{_saved.NextReceiptNo.ToString("000000", CultureInfo.InvariantCulture)}"
            End If
            _debounce.Stop()
            _debounce.Start()
        End Sub

        Private Sub UpdateDirty()
            Dim dirty = IsDirty()
            _dirtyNote.Text = If(dirty, "● Unsaved changes", "")
            _undo.Enabled = dirty
            _save.Enabled = dirty
        End Sub

        Private Sub ClearErrors()
            For Each f In _fields
                f.Note.Text = f.Hint
                f.Note.ForeColor = Theme.TextMuted
                Dim box = TryCast(f.Input, InputBox)
                If box IsNot Nothing Then box.HasError = False
            Next
            OnEdited()
        End Sub

        Private Sub Save(sender As Object, e As EventArgs)
            ClearErrors()
            Dim s = Current()
            Dim problems As Dictionary(Of String, String)
            Try
                If s.VatRate < 0D Then
                    problems = SettingsService.Validate(s)
                    problems("vat") = "Type the VAT rate as a number, e.g. 12."
                Else
                    problems = SettingsService.Save(s)
                End If
            Catch ex As Exception
                TryCast(FindForm(), MainForm)?.ShowToast(Db.FriendlyMessage(ex), ToastKind.Error)
                Return
            End Try
            If problems.Count > 0 Then
                Dim first As InputBox = Nothing
                For Each f In _fields
                    Dim msg As String = Nothing
                    If problems.TryGetValue(f.Key, msg) Then
                        f.Note.Text = msg
                        f.Note.ForeColor = Theme.DangerFg
                        Dim box = TryCast(f.Input, InputBox)
                        If box IsNot Nothing Then
                            box.HasError = True
                            If first Is Nothing Then first = box
                        End If
                    End If
                Next
                first?.FocusInput()
                TryCast(FindForm(), MainForm)?.ShowToast("Check the fields marked in red.", ToastKind.Warning)
                Return
            End If
            Dim vatChanged = s.VatRate <> _saved.VatRate
            _saved = s
            UpdateDirty()
            TryCast(FindForm(), MainForm)?.ShowToast(If(vatChanged, $"Settings saved · new sales use {s.VatRate:0.##}% VAT", "Settings saved"))
        End Sub

        ' ---- Preview -----------------------------------------------------------
        Private Shared Function SampleLines() As List(Of CartItem)
            Return New List(Of CartItem) From {
                New CartItem With {.Name = "Canton Noodles 227g", .UnitPrice = 45D, .Qty = 2, .IsVatable = True},
                New CartItem With {.Name = "Soy Sauce 1L", .UnitPrice = 65D, .Qty = 1, .IsVatable = True},
                New CartItem With {.Name = "Sotanghon Vermicelli 100g", .UnitPrice = 28D, .Qty = 1, .IsVatable = False}}
        End Function

        Private Sub RenderPreview()
            Dim s = Current()
            Dim rate = If(s.VatRate < 0D OrElse s.VatRate > SettingsService.MaxVatRate, _saved.VatRate, s.VatRate)
            Dim lines = SampleLines()
            Dim totals = PricingService.Compute(lines, rate)
            Dim user = Session.CurrentUser
            Dim receipt As New ReceiptData With {
                .ReceiptNo = If(s.ReceiptPrefix.Length = 0, "OR-", s.ReceiptPrefix) & s.NextReceiptNo.ToString("000000", CultureInfo.InvariantCulture),
                .SaleDate = DateTime.Now, .CashierName = If(user?.FullName, "Cashier"), .Totals = totals,
                .Lines = lines.Select(Function(l) New ReceiptLine With {.Name = l.Name, .Qty = l.Qty, .Price = l.UnitPrice, .LineTotal = l.LineTotal}).ToList(),
                .Method = PaymentMethod.Cash, .AmountTendered = 300D, .ChangeAmount = 300D - totals.Total}
            Dim dict = s.ToPrintDictionary()
            dict("vat_rate") = rate.ToString("0.##", CultureInfo.InvariantCulture)
            Dim old = _printer
            _printer = New ReceiptPrinter(receipt, dict)
            _preview.Document = _printer.Document
            _preview.InvalidatePreview()
            old?.Dispose()
            _vatLine.Text = $"At {rate:0.##}% VAT: VATable {PricingService.Peso(totals.VatableSales)} + VAT {PricingService.Peso(totals.VatAmount)}" &
                            $" · exempt {PricingService.Peso(totals.VatExemptSales)}"
        End Sub

        ' ---- Backup ------------------------------------------------------------
        Private Sub ShowLastBackup()
            Dim last = ""
            Try
                last = BackupService.LastBackupText(SettingsRepo.GetAll())
            Catch
            End Try
            _backupHeader.SetText("Database backup", If(last.Length = 0, "No backup yet · saves every sale, product and setting", "Last: " & last))
        End Sub

        Private Async Sub BackUpNow(sender As Object, e As EventArgs)
            Dim target As String
            Using dlg As New SaveFileDialog() With {
                .Title = "Save database backup", .Filter = "SQL backup (*.sql)|*.sql",
                .FileName = BackupService.DefaultFileName(), .OverwritePrompt = True}
                Dim folder = If(_lastBackupFolder.Length > 0, _lastBackupFolder, BackupService.DefaultFolder)
                Try
                    IO.Directory.CreateDirectory(folder)
                Catch
                End Try
                dlg.InitialDirectory = folder
                If dlg.ShowDialog(FindForm()) <> DialogResult.OK Then Return
                target = dlg.FileName
            End Using
            _backup.Enabled = False
            _backup.Text = "Backing up…"
            UseWaitCursor = True
            Dim r = Await Task.Run(Function() BackupService.Backup(target))
            If IsDisposed Then Return
            UseWaitCursor = False
            _backup.Text = "Back up now"
            _backup.Enabled = True
            Dim main = TryCast(FindForm(), MainForm)
            If r.Success Then
                _lastBackupFolder = IO.Path.GetDirectoryName(r.FilePath)
                ShowLastBackup()
                main?.ShowToast($"Backup saved · {IO.Path.GetFileName(r.FilePath)} ({Math.Max(1, r.SizeBytes \ 1024)} KB)")
            Else
                main?.ShowToast(r.Message, ToastKind.Error)
            End If
        End Sub

        Private Sub OpenBackupFolder()
            Dim folder = If(_lastBackupFolder.Length > 0, _lastBackupFolder, BackupService.DefaultFolder)
            Try
                IO.Directory.CreateDirectory(folder)
                Process.Start("explorer.exe", ControlChars.Quote & folder & ControlChars.Quote)
            Catch
                TryCast(FindForm(), MainForm)?.ShowToast("Couldn't open the folder.", ToastKind.Error)
            End Try
        End Sub

        ' ---- Password ----------------------------------------------------------
        Private Sub ChangePassword(sender As Object, e As EventArgs)
            Dim u = Session.CurrentUser
            If u Is Nothing Then Return
            Using d As New PasswordDialog(u)
                If d.ShowModal(FindForm()) = DialogResult.OK Then
                    TryCast(FindForm(), MainForm)?.ShowToast("Your password was changed. Use it next time you log in.")
                End If
            End Using
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                _debounce.Dispose()
                _printer?.Dispose()
            End If
            MyBase.Dispose(disposing)
        End Sub

        ' =======================================================================
        Private NotInheritable Class SectionHeader
            Inherits Control

            Private _title, _sub As String

            Public Sub New(title As String, subline As String)
                _title = title : _sub = subline
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                SetStyle(ControlStyles.Selectable, False)
                BackColor = Theme.Surface
            End Sub

            Public Sub SetText(title As String, subline As String)
                _title = title : _sub = subline
                Invalidate()
            End Sub

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g = e.Graphics
                g.Clear(BackColor)
                Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix
                TextRenderer.DrawText(g, _title, Theme.SectionTitle, New Rectangle(0, Theme.Dpi(4), Width, Theme.Dpi(24)), Theme.TextPrimary, flags)
                TextRenderer.DrawText(g, _sub, Theme.Caption, New Rectangle(0, Theme.Dpi(28), Width, Theme.Dpi(18)), Theme.TextMuted, flags)
            End Sub
        End Class

    End Class

End Namespace
