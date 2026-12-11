Imports System.Threading.Tasks
Imports AsiaticPOS.Data
Imports AsiaticPOS.Models
Imports AsiaticPOS.Services
Imports AsiaticPOS.UI.Forms
Imports AsiaticPOS.UI.Theming

Namespace UI.Views

    ''' <summary>
    ''' Users (admin, plan.md screen 11 / Phase 10): search, Active / Inactive / All,
    ''' Add user; the list shows role, status, sales and row actions - edit,
    ''' reset password, turn off / on. Users are never deleted (their sales point to them).
    ''' Your own row is marked "You" and can't be turned off or demoted;
    ''' there is always at least one active admin.
    ''' </summary>
    Public Class UsersView
        Inherits UserControl
        Implements IPageView

        Private Const ColPerson As String = "person"
        Private Const ColRole As String = "role"
        Private Const ColStatus As String = "status"
        Private Const ColSales As String = "sales"
        Private Const ColAdded As String = "added"
        Private Const ColActions As String = "actions"

        Private ReadOnly _search As New InputBox() With {.Glyph = ChrW(&HE721), .Placeholder = "Search people", .MaxLength = 60}
        Private ReadOnly _status As New ChipBar()
        Private ReadOnly _add As New RoundedButton("Add user", ButtonKind.Primary) With {.Glyph = ChrW(&HE8FA)}
        Private ReadOnly _card As New Card() With {.Padding = New Padding(0)}
        Private ReadOnly _summary As New Label()
        Private ReadOnly _grid As New ThemedGrid()
        Private ReadOnly _empty As New EmptyState()
        Private ReadOnly _tip As New ToolTip()

        Private _users As New List(Of UserListItem)
        Private _hoverRow As Integer = -1
        Private _hoverAction As Integer = -1
        Private _loading As Boolean

        Public Sub New()
            AutoScaleMode = AutoScaleMode.None
            BackColor = Theme.Canvas
            DoubleBuffered = True

            _search.Height = Theme.Dpi(44)
            _status.SetChips({
                New ChipBar.Chip With {.Key = "active", .Text = "Active"},
                New ChipBar.Chip With {.Key = "inactive", .Text = "Turned off"},
                New ChipBar.Chip With {.Key = "all", .Text = "All"}}, "active")
            _status.Height = Theme.Dpi(40)
            _add.Height = Theme.Dpi(44)
            _add.Width = _add.PreferredWidth()
            _summary.Font = Theme.Caption
            _summary.ForeColor = Theme.TextMuted
            _summary.BackColor = Theme.Surface
            _summary.TextAlign = ContentAlignment.MiddleLeft
            _empty.Visible = False

            AddColumn(ColPerson, "PERSON", 34)
            AddColumn(ColRole, "ROLE", 14)
            AddColumn(ColStatus, "STATUS", 14)
            AddColumn(ColSales, "SALES", 20)
            AddColumn(ColAdded, "ADDED", 14)
            Dim actions = AddColumn(ColActions, "", 10)
            actions.AutoSizeMode = DataGridViewAutoSizeColumnMode.None
            actions.Width = Theme.Dpi(160)
            _grid.FitColumns()

            _card.Controls.AddRange(New Control() {_summary, _empty, _grid})
            Controls.AddRange(New Control() {_search, _status, _add, _card})

            AddHandler _search.TextChanged, Sub() ApplyFilter()
            AddHandler _status.SelectionChanged, Sub() ApplyFilter()
            AddHandler _add.Click, Sub() AddUser()
            AddHandler _grid.CellPainting, AddressOf OnCellPainting
            AddHandler _grid.CellMouseMove, AddressOf OnCellMouseMove
            AddHandler _grid.CellMouseLeave, Sub(s, e) SetHover(-1, -1)
            AddHandler _grid.CellMouseClick, AddressOf OnCellClick
            AddHandler _grid.CellDoubleClick, Sub(s, e)
                                                  If e.RowIndex >= 0 AndAlso e.ColumnIndex <> _grid.Columns(ColActions).Index Then EditUser(RowItem(e.RowIndex))
                                              End Sub
        End Sub

        Private Function AddColumn(name As String, header As String, weight As Single) As DataGridViewColumn
            Dim c As New DataGridViewTextBoxColumn() With {
                .Name = name, .HeaderText = header, .FillWeight = weight,
                .SortMode = DataGridViewColumnSortMode.NotSortable, .AutoSizeMode = DataGridViewAutoSizeColumnMode.NotSet}
            _grid.Columns.Add(c)
            Return c
        End Function

        Protected Overrides Sub OnLayout(e As LayoutEventArgs)
            MyBase.OnLayout(e)
            If _card Is Nothing OrElse _grid Is Nothing Then Return
            Dim w = ClientSize.Width, h = ClientSize.Height
            _add.Location = New Point(w - _add.Width, 0)
            _search.SetBounds(0, 0, Theme.Dpi(300), Theme.Dpi(44))
            Dim sw = _status.PreferredWidth()
            _status.SetBounds(_search.Right + Theme.Dpi(16), (Theme.Dpi(44) - _status.Height) \ 2, sw, _status.Height)
            Dim top = Theme.Dpi(60)
            _card.SetBounds(0, top, w, h - top)
            Dim cw = _card.ClientSize.Width, ch = _card.ClientSize.Height
            _summary.SetBounds(Theme.Dpi(18), Theme.Dpi(8), cw - Theme.Dpi(36), Theme.Dpi(40))
            _grid.SetBounds(Theme.Dpi(6), Theme.Dpi(50), cw - Theme.Dpi(12), ch - Theme.Dpi(60))
            _empty.Bounds = _grid.Bounds
        End Sub

        ' ---- Data --------------------------------------------------------------
        Public Sub OnNavigatedTo() Implements IPageView.OnNavigatedTo
            Dim t = ReloadAsync()
        End Sub

        Private Async Function ReloadAsync(Optional selectId As Integer = 0) As Task
            If _loading Then Return
            _loading = True
            Try
                _users = Await Task.Run(Function() UserRepo.GetAll())
            Catch ex As Exception
                If IsDisposed Then Return
                _users = New List(Of UserListItem)
                _empty.SetContent(ChrW(&HE783), "Can't load users", Db.FriendlyMessage(ex))
                _grid.Visible = False
                _empty.Visible = True
                Return
            Finally
                _loading = False
            End Try
            ApplyFilter(selectId)
        End Function

        Private Sub ApplyFilter(Optional selectId As Integer = 0)
            Dim term = _search.Text.Trim()
            Dim shown = _users.Where(Function(u)
                                         Select Case _status.SelectedKey
                                             Case "inactive" : If u.User.IsActive Then Return False
                                             Case "all"
                                             Case Else : If Not u.User.IsActive Then Return False
                                         End Select
                                         Return term.Length = 0 OrElse
                                                u.User.FullName.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                                                u.User.Username.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0
                                     End Function).ToList()
            _grid.Rows.Clear()
            For Each u In shown
                _grid.Rows(_grid.Rows.Add()).Tag = u
            Next
            _grid.ClearSelection()
            Dim idx = shown.FindIndex(Function(u) u.User.UserId = selectId)
            If idx >= 0 Then _grid.Rows(idx).Selected = True

            Dim active = _users.Where(Function(u) u.User.IsActive).ToList()
            Dim admins = active.Where(Function(u) u.User.Role = UserRole.Admin).Count()
            _summary.Text = $"{active.Count} active  ·  {admins} admin{If(admins = 1, "", "s")}, {active.Count - admins} cashier{If(active.Count - admins = 1, "", "s")}" &
                            If(_users.Count > active.Count, $"  ·  {_users.Count - active.Count} turned off", "") &
                            "  ·  Users are never deleted, so old sales keep their cashier."

            If shown.Count = 0 Then
                If term.Length > 0 Then
                    _empty.SetContent(ChrW(&HE721), "Nobody found", $"No one matches ""{term}"".")
                ElseIf _status.SelectedKey = "inactive" Then
                    _empty.SetContent(ChrW(&HE73E), "No one is turned off", "People you turn off show up here.")
                Else
                    _empty.SetContent(ChrW(&HE716), "No users", "Add a cashier to get started.")
                End If
                _grid.Visible = False
                _empty.Visible = True
            Else
                _empty.Visible = False
                _grid.Visible = True
            End If
        End Sub

        Private Function RowItem(i As Integer) As UserListItem
            If i < 0 OrElse i >= _grid.Rows.Count Then Return Nothing
            Return TryCast(_grid.Rows(i).Tag, UserListItem)
        End Function

        ' ---- Painting ----------------------------------------------------------
        Private Function ActionRects(cell As Rectangle) As Rectangle()
            Dim s = Theme.Dpi(40)   ' plan.md rule 3: targets >= 40px
            Dim y = cell.Y + (cell.Height - s) \ 2
            Dim right = cell.Right - Theme.Dpi(14)
            Return {New Rectangle(right - s * 3 - Theme.Dpi(12), y, s, s), New Rectangle(right - s * 2 - Theme.Dpi(6), y, s, s), New Rectangle(right - s, y, s, s)}
        End Function

        Private Sub OnCellPainting(sender As Object, e As DataGridViewCellPaintingEventArgs)
            If e.RowIndex < 0 Then Return
            Dim it = RowItem(e.RowIndex)
            If it Is Nothing Then Return
            _grid.PaintRowBackground(e)
            Dim g = e.Graphics
            Theme.HighQuality(g)
            Dim u = it.User
            Dim cell = e.CellBounds
            Dim x = cell.X + Theme.Dpi(12), cw = cell.Width - Theme.Dpi(24)
            Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix
            Dim isMe = Session.IsCurrent(u.UserId)
            Dim fg = If(u.IsActive, Theme.TextPrimary, Theme.TextMuted)
            Select Case _grid.Columns(e.ColumnIndex).Name
                Case ColPerson
                    ' Role icon tile (not an initials avatar - plan.md section 3).
                    Dim tile As New Rectangle(x, cell.Y + (cell.Height - Theme.Dpi(36)) \ 2, Theme.Dpi(36), Theme.Dpi(36))
                    Using path = Theme.RoundedRect(tile, Theme.Dpi(10)), b As New SolidBrush(If(u.Role = UserRole.Admin, Theme.Tint, Theme.JadeSoft))
                        g.FillPath(b, path)
                    End Using
                    TextRenderer.DrawText(g, If(u.Role = UserRole.Admin, ChrW(&HE83D), ChrW(&HE7BF)), Theme.IconFont(11.0F), tile,
                        If(u.Role = UserRole.Admin, Theme.Primary, Theme.Jade), TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                    Dim tx = tile.Right + Theme.Dpi(12)
                    Dim name = u.FullName
                    TextRenderer.DrawText(g, name, Theme.BodySemibold, New Rectangle(tx, cell.Y + Theme.Dpi(10), cell.Right - tx - Theme.Dpi(60), Theme.Dpi(20)), fg, flags)
                    If isMe Then
                        Dim nw = Math.Min(TextRenderer.MeasureText(g, name, Theme.BodySemibold, cell.Size, flags).Width, cell.Right - tx - Theme.Dpi(60))
                        Dim pill As New RectangleF(tx + nw + Theme.Dpi(8), cell.Y + Theme.Dpi(11), Theme.Dpi(36), Theme.Dpi(18))
                        Using path = Theme.RoundedRect(pill, Theme.Dpi(9)), b As New SolidBrush(Theme.JadeSoft)
                            g.FillPath(b, path)
                        End Using
                        TextRenderer.DrawText(g, "You", Theme.CaptionSemibold, Rectangle.Round(pill), Theme.Jade,
                            TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                    End If
                    TextRenderer.DrawText(g, "@" & u.Username, Theme.Caption, New Rectangle(tx, cell.Y + Theme.Dpi(31), cell.Right - tx - Theme.Dpi(8), Theme.Dpi(18)), Theme.TextMuted, flags)
                Case ColRole
                    SalesView.DrawPill(g, u.RoleText, x, cell, If(u.Role = UserRole.Admin, Theme.Primary, Theme.Jade), If(u.Role = UserRole.Admin, Theme.Tint, Theme.JadeSoft))
                Case ColStatus
                    SalesView.DrawPill(g, If(u.IsActive, "Active", "Turned off"), x, cell,
                                       If(u.IsActive, Theme.SuccessFg, Theme.TextMuted), If(u.IsActive, Theme.SuccessBg, Theme.Canvas))
                Case ColSales
                    TextRenderer.DrawText(g, $"{it.SalesCount:#,##0} sale{If(it.SalesCount = 1, "", "s")}", Theme.Body, New Rectangle(x, cell.Y + Theme.Dpi(10), cw, Theme.Dpi(20)), fg, flags)
                    TextRenderer.DrawText(g, If(it.LastSale.HasValue, "Last " & it.LastSale.Value.ToString("MMM d, h:mm tt"), "No sales yet"), Theme.Caption,
                        New Rectangle(x, cell.Y + Theme.Dpi(31), cw, Theme.Dpi(18)), Theme.TextMuted, flags)
                Case ColAdded
                    TextRenderer.DrawText(g, it.CreatedAt.ToString("MMM d, yyyy"), Theme.Body, New Rectangle(x, cell.Y, cw, cell.Height), Theme.TextMuted, flags Or TextFormatFlags.VerticalCenter)
                Case ColActions
                    Dim rects = ActionRects(cell)
                    Dim glyphs = {ChrW(&HE70F), ChrW(&HE8D7), If(u.IsActive, ChrW(&HE7E8), ChrW(&HE768))}
                    For i = 0 To 2
                        Dim disabled = i = 2 AndAlso isMe AndAlso u.IsActive
                        Dim hover = e.RowIndex = _hoverRow AndAlso i = _hoverAction AndAlso Not disabled
                        Dim danger = i = 2 AndAlso u.IsActive
                        If hover Then
                            Using path = Theme.RoundedRect(New RectangleF(rects(i).X, rects(i).Y, rects(i).Width, rects(i).Height), Theme.Dpi(9)),
                                  b As New SolidBrush(If(danger, Theme.DangerBg, Theme.JadeSoft))
                                g.FillPath(b, path)
                            End Using
                        End If
                        Dim c = If(disabled, Theme.Border, If(hover, If(danger, Theme.DangerFg, Theme.Jade), Theme.TextMuted))
                        TextRenderer.DrawText(g, glyphs(i), Theme.IconFont(10.5F), rects(i), c,
                            TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                    Next
            End Select
            e.Handled = True
        End Sub

        Private Sub SetHover(row As Integer, action As Integer)
            If row = _hoverRow AndAlso action = _hoverAction Then Return
            Dim old = _hoverRow
            _hoverRow = row : _hoverAction = action
            If old >= 0 AndAlso old < _grid.Rows.Count Then _grid.InvalidateRow(old)
            If row >= 0 Then _grid.InvalidateRow(row)
        End Sub

        Private Sub OnCellMouseMove(sender As Object, e As DataGridViewCellMouseEventArgs)
            If e.RowIndex < 0 OrElse _grid.Columns(e.ColumnIndex).Name <> ColActions Then
                SetHover(-1, -1)
                _grid.Cursor = Cursors.Default
                Return
            End If
            Dim cell = _grid.GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, False)
            Dim p As New Point(cell.X + e.X, cell.Y + e.Y)
            Dim rects = ActionRects(cell)
            Dim hit = -1
            For i = 0 To 2
                If rects(i).Contains(p) Then hit = i
            Next
            SetHover(e.RowIndex, hit)
            _grid.Cursor = If(hit >= 0, Cursors.Hand, Cursors.Default)
            Dim it = RowItem(e.RowIndex)
            Dim tipText = If(hit = 0, "Edit", If(hit = 1, "Reset password", If(hit = 2, If(it.User.IsActive, "Turn off", "Turn on"), "")))
            If _tip.GetToolTip(_grid) <> tipText Then _tip.SetToolTip(_grid, tipText)
        End Sub

        Private Sub OnCellClick(sender As Object, e As DataGridViewCellMouseEventArgs)
            If e.RowIndex < 0 OrElse e.Button <> MouseButtons.Left OrElse _grid.Columns(e.ColumnIndex).Name <> ColActions Then Return
            Dim cell = _grid.GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, False)
            Dim p As New Point(cell.X + e.X, cell.Y + e.Y)
            Dim rects = ActionRects(cell)
            Dim it = RowItem(e.RowIndex)
            If rects(0).Contains(p) Then EditUser(it)
            If rects(1).Contains(p) Then ResetPassword(it)
            If rects(2).Contains(p) Then ToggleActive(it)
        End Sub

        ' ---- Actions -----------------------------------------------------------
        Private Sub Toast(message As String, Optional kind As ToastKind = ToastKind.Success)
            TryCast(FindForm(), MainForm)?.ShowToast(message, kind)
        End Sub

        Private Sub AddUser()
            Using d As New UserDialog(Nothing)
                If d.ShowModal(FindForm()) <> DialogResult.OK Then Return
                Toast("User added")
                If _status.SelectedKey = "inactive" Then _status.SelectKey("active")
                Dim t = ReloadAsync(d.SavedUserId)
            End Using
        End Sub

        Private Sub EditUser(it As UserListItem)
            If it Is Nothing Then Return
            Using d As New UserDialog(it.User)
                If d.ShowModal(FindForm()) <> DialogResult.OK Then Return
                Toast($"{it.User.FullName} saved")
                If it.User.UserId = Session.CurrentUser.UserId Then
                    ' Keep the session's copy in step (header chip, cashier name on receipts).
                    Try
                        Dim fresh = UserRepo.GetAll().FirstOrDefault(Function(x) x.User.UserId = it.User.UserId)
                        If fresh IsNot Nothing Then
                            Session.SignIn(fresh.User)
                            TryCast(FindForm(), MainForm)?.RefreshUserChip()
                        End If
                    Catch
                    End Try
                End If
                Dim t = ReloadAsync(it.User.UserId)
            End Using
        End Sub

        Private Sub ResetPassword(it As UserListItem)
            If it Is Nothing Then Return
            Using d As New PasswordDialog(it.User)
                If d.ShowModal(FindForm()) <> DialogResult.OK Then Return
                Toast(If(it.User.UserId = Session.CurrentUser.UserId, "Your password was changed", $"New password set for {it.User.FullName}"))
            End Using
        End Sub

        Private Sub ToggleActive(it As UserListItem)
            If it Is Nothing Then Return
            Dim u = it.User
            Dim me2 = Session.CurrentUser
            If u.IsActive AndAlso u.UserId = me2.UserId Then
                Toast("You can't turn off your own account.", ToastKind.Warning)
                Return
            End If
            If u.IsActive Then
                If Not ConfirmDialog.Ask(FindForm(), $"Turn off {u.FullName}?",
                    $"They won't be able to log in. Their past sales stay as they are. You can turn them back on any time.", "Turn off", danger:=True) Then Return
            End If
            Dim r = UserService.SetActive(u.UserId, Not u.IsActive, me2.UserId)
            If Not r.Success Then
                Toast(r.ErrorMessage, ToastKind.Warning)
                Return
            End If
            Toast(If(u.IsActive, $"{u.FullName} turned off", $"{u.FullName} can log in again"), If(u.IsActive, ToastKind.Info, ToastKind.Success))
            Dim t = ReloadAsync(u.UserId)
        End Sub

        Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
            If keyData = (Keys.Control Or Keys.N) Then AddUser() : Return True
            If keyData = (Keys.Control Or Keys.F) OrElse keyData = Keys.F2 Then _search.FocusInput() : Return True
            If keyData = Keys.Escape AndAlso _search.Text.Length > 0 Then _search.Text = "" : Return True
            Return MyBase.ProcessCmdKey(msg, keyData)
        End Function

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _tip.Dispose()
            MyBase.Dispose(disposing)
        End Sub

    End Class

End Namespace
