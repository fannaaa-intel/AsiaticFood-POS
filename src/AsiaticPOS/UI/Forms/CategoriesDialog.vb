Imports System.Threading.Tasks
Imports AsiaticPOS.Data
Imports AsiaticPOS.Models
Imports AsiaticPOS.Services
Imports AsiaticPOS.UI.Theming

Namespace UI.Forms

    ''' <summary>
    ''' Manage categories (plan.md screen 9): add, rename inline, turn on/off,
    ''' and delete only when no product uses the category. Changed tells the
    ''' caller to reload.
    ''' </summary>
    Public NotInheritable Class CategoriesDialog
        Inherits DialogBase

        Private Const BodyW As Integer = 520
        Private Const RowH As Integer = 58
        Private Const MaxRows As Integer = 6

        Private ReadOnly _newName As New InputBox() With {.Glyph = ChrW(&HE710), .Placeholder = "New category name", .MaxLength = 60}
        Private ReadOnly _add As New RoundedButton("Add", ButtonKind.Primary) With {.Glyph = ChrW(&HE710)}
        Private ReadOnly _error As New Label()
        Private ReadOnly _list As New RowList()
        Private ReadOnly _empty As New EmptyState()
        Private _categories As New List(Of Category)

        Public ReadOnly Property Changed As Boolean

        Public Sub New()
            DialogTitle = "Categories"
            DialogSubtitle = "Group your products. Used categories can be turned off but not deleted."

            _newName.SetBounds(0, 0, Theme.Dpi(BodyW - 110), Theme.Dpi(46))
            _add.SetBounds(Theme.Dpi(BodyW - 98), 0, Theme.Dpi(98), Theme.Dpi(46))
            _error.Font = Theme.Caption
            _error.ForeColor = Theme.DangerFg
            _error.BackColor = Theme.Surface
            _error.AutoEllipsis = True
            _error.SetBounds(Theme.Dpi(2), Theme.Dpi(50), Theme.Dpi(BodyW), Theme.Dpi(18))
            _list.SetBounds(0, Theme.Dpi(76), Theme.Dpi(BodyW), Theme.Dpi(RowH * MaxRows))
            _empty.SetBounds(0, Theme.Dpi(76), Theme.Dpi(BodyW), Theme.Dpi(RowH * 4))
            _empty.Visible = False
            _empty.SetContent(ChrW(&HE8FD), "No categories yet", "Add one above, like Pancit or Drinks.")
            Body.Controls.AddRange(New Control() {_newName, _add, _error, _list, _empty})

            AddHandler _add.Click, AddressOf OnAdd
            AddHandler _newName.TextChanged, Sub()
                                                  _error.Text = ""
                                                  _newName.HasError = False
                                              End Sub
            AddHandler _newName.KeyDown, Sub(s, e)
                                              If e.KeyCode = Keys.Enter Then e.SuppressKeyPress = True : OnAdd(Nothing, EventArgs.Empty)
                                          End Sub

            Dim done = AddFooterButton("Done", ButtonKind.Secondary)
            AddHandler done.Click, Sub() DialogResult = DialogResult.OK
            CancelButton = done

            ClientSize = New Size(Theme.Dpi(BodyW + PadX * 2), Theme.Dpi(HeaderH + FooterH + 76 + RowH * MaxRows + 8))
        End Sub

        Protected Overrides Async Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            _newName.FocusInput()
            Await Reload()
        End Sub

        Private Async Function Reload() As Task
            Try
                _categories = Await Task.Run(Function() CategoryRepo.GetAll())
            Catch ex As Exception
                If IsDisposed Then Return
                _error.Text = Db.FriendlyMessage(ex)
                Return
            End Try
            If IsDisposed Then Return
            _list.SetRows(_categories.Select(Function(c) MakeRow(c)).ToList())
            _empty.Visible = _categories.Count = 0
            _list.Visible = _categories.Count > 0
        End Function

        Private Function MakeRow(c As Category) As CategoryRow
            Dim row As New CategoryRow(c)
            AddHandler row.RenameRequested, AddressOf OnRename
            AddHandler row.ToggleRequested, AddressOf OnToggle
            AddHandler row.DeleteRequested, AddressOf OnDelete
            Return row
        End Function

        Private Async Sub OnAdd(sender As Object, e As EventArgs)
            Dim name = _newName.Text.Trim()
            _add.Enabled = False
            Try
                Dim problem = Await Task.Run(Function() ProductService.ValidateCategoryName(name, 0))
                If problem.Length > 0 Then
                    _error.Text = problem
                    _newName.HasError = True
                    _newName.FocusInput()
                    Return
                End If
                Await Task.Run(Function() CategoryRepo.Insert(name))
                _Changed = True
                _newName.Text = ""
                Await Reload()
                ShowToastOnOwner($"Category ""{name}"" added")
            Catch ex As Exception
                If Not IsDisposed Then _error.Text = Db.FriendlyMessage(ex)
            Finally
                If Not IsDisposed Then _add.Enabled = True : _newName.FocusInput()
            End Try
        End Sub

        Private Async Sub OnRename(row As CategoryRow, newName As String)
            Dim name = newName.Trim()
            Try
                Dim problem = Await Task.Run(Function() ProductService.ValidateCategoryName(name, row.Category.CategoryId))
                If problem.Length > 0 Then
                    row.ShowEditError(problem)
                    Return
                End If
                Await Task.Run(Sub() CategoryRepo.Rename(row.Category.CategoryId, name))
                _Changed = True
                Await Reload()
            Catch ex As Exception
                If Not IsDisposed Then row.ShowEditError(Db.FriendlyMessage(ex))
            End Try
        End Sub

        Private Async Sub OnToggle(row As CategoryRow)
            Dim c = row.Category
            Try
                Await Task.Run(Sub() CategoryRepo.SetActive(c.CategoryId, Not c.IsActive))
                _Changed = True
                Await Reload()
                ShowToastOnOwner(If(c.IsActive, $"""{c.Name}"" turned off", $"""{c.Name}"" turned on"),
                                 If(c.IsActive, ToastKind.Info, ToastKind.Success))
            Catch ex As Exception
                If Not IsDisposed Then _error.Text = Db.FriendlyMessage(ex)
            End Try
        End Sub

        Private Async Sub OnDelete(row As CategoryRow)
            Dim c = row.Category
            If Not ConfirmDialog.Ask(Me, "Delete category?", $"""{c.Name}"" has no products and will be removed for good.",
                                     "Delete", danger:=True) Then Return
            Try
                Dim deleted = Await Task.Run(Function() CategoryRepo.DeleteIfEmpty(c.CategoryId))
                If Not deleted Then
                    _error.Text = $"""{c.Name}"" now has products, so it can only be turned off."
                End If
                _Changed = True
                Await Reload()
                If deleted Then ShowToastOnOwner($"Category ""{c.Name}"" deleted")
            Catch ex As Exception
                If Not IsDisposed Then _error.Text = Db.FriendlyMessage(ex)
            End Try
        End Sub

        Private Sub ShowToastOnOwner(message As String, Optional kind As ToastKind = ToastKind.Success)
            Dim main = Application.OpenForms.OfType(Of MainForm)().FirstOrDefault()
            main?.ShowToast(message, kind)
        End Sub

        ' =======================================================================
        ''' <summary>Vertical list of rows; scrolls with the mouse wheel (no scrollbar).</summary>
        Private NotInheritable Class RowList
            Inherits Panel

            Private ReadOnly _rows As New List(Of CategoryRow)
            Private _offset As Integer

            Public Sub New()
                DoubleBuffered = True
                BackColor = Theme.Surface
            End Sub

            Public Sub SetRows(rows As List(Of CategoryRow))
                SuspendLayout()
                For Each r In _rows
                    Controls.Remove(r)
                    r.Dispose()
                Next
                _rows.Clear()
                _rows.AddRange(rows)
                Controls.AddRange(rows.ToArray())
                _offset = Math.Min(_offset, MaxOffset())
                ResumeLayout(True)
            End Sub

            Private Function MaxOffset() As Integer
                Return Math.Max(0, _rows.Count * Theme.Dpi(RowH) - Height)
            End Function

            Protected Overrides Sub OnLayout(levent As LayoutEventArgs)
                MyBase.OnLayout(levent)
                For i = 0 To _rows.Count - 1
                    _rows(i).SetBounds(0, i * Theme.Dpi(RowH) - _offset, Width, Theme.Dpi(RowH))
                Next
            End Sub

            Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
                MyBase.OnMouseWheel(e)
                Dim target = Math.Max(0, Math.Min(MaxOffset(), _offset - Math.Sign(e.Delta) * Theme.Dpi(RowH)))
                If target <> _offset Then _offset = target : PerformLayout()
            End Sub

            Protected Overrides Sub OnMouseEnter(e As EventArgs)
                MyBase.OnMouseEnter(e)
                Focus()
            End Sub
        End Class

        ''' <summary>One category: name, product count, status, and actions (or an inline rename box).</summary>
        Private NotInheritable Class CategoryRow
            Inherits Control

            Public ReadOnly Property Category As Category
            Public Event RenameRequested(row As CategoryRow, newName As String)
            Public Event ToggleRequested(row As CategoryRow)
            Public Event DeleteRequested(row As CategoryRow)

            Private ReadOnly _rename As New IconButton(ChrW(&HE70F), "Rename")
            Private ReadOnly _toggle As New ToggleSwitch()
            Private ReadOnly _delete As New IconButton(ChrW(&HE74D), "Delete", danger:=True)
            Private ReadOnly _editBox As New InputBox() With {.MaxLength = 60}
            Private ReadOnly _saveEdit As New IconButton(ChrW(&HE73E), "Save name")
            Private ReadOnly _cancelEdit As New IconButton(ChrW(&HE711), "Cancel")
            Private _editing As Boolean
            Private _editError As String = ""
            Private _suppressToggle As Boolean

            Public Sub New(c As Category)
                Category = c
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                SetStyle(ControlStyles.Selectable, False)
                BackColor = Theme.Surface

                _suppressToggle = True
                _toggle.Checked = c.IsActive
                _suppressToggle = False
                _toggle.Size = Theme.Dpi(56, 34)
                AddHandler _toggle.CheckedChanged, Sub()
                                                       If Not _suppressToggle Then RaiseEvent ToggleRequested(Me)
                                                   End Sub
                Dim tip As New ToolTip()
                tip.SetToolTip(_toggle, If(c.IsActive, "Turn off (hide from new products and the selling screen)", "Turn on"))

                _delete.Visible = c.ProductCount = 0
                AddHandler _rename.Click, Sub() BeginEdit()
                AddHandler _delete.Click, Sub() RaiseEvent DeleteRequested(Me)
                AddHandler _saveEdit.Click, Sub() RaiseEvent RenameRequested(Me, _editBox.Text)
                AddHandler _cancelEdit.Click, Sub() EndEdit()
                AddHandler _editBox.KeyDown, Sub(s, e)
                                                 If e.KeyCode = Keys.Enter Then e.SuppressKeyPress = True : RaiseEvent RenameRequested(Me, _editBox.Text)
                                                 If e.KeyCode = Keys.Escape Then e.SuppressKeyPress = True : EndEdit()
                                             End Sub
                AddHandler _editBox.TextChanged, Sub()
                                                     _editError = ""
                                                     _editBox.HasError = False
                                                     Invalidate()
                                                 End Sub
                _editBox.Visible = False : _saveEdit.Visible = False : _cancelEdit.Visible = False
                Controls.AddRange(New Control() {_rename, _toggle, _delete, _editBox, _saveEdit, _cancelEdit})
            End Sub

            Private Sub BeginEdit()
                _editing = True
                _editBox.Text = Category.Name
                _editBox.Visible = True : _saveEdit.Visible = True : _cancelEdit.Visible = True
                _rename.Visible = False : _toggle.Visible = False : _delete.Visible = False
                PerformLayout()
                Invalidate()
                _editBox.FocusInput()
                _editBox.SelectAllText()
            End Sub

            Private Sub EndEdit()
                _editing = False
                _editError = ""
                _editBox.Visible = False : _saveEdit.Visible = False : _cancelEdit.Visible = False
                _rename.Visible = True : _toggle.Visible = True : _delete.Visible = Category.ProductCount = 0
                Invalidate()
            End Sub

            Public Sub ShowEditError(message As String)
                _editError = message
                _editBox.HasError = True
                _editBox.FocusInput()
                Invalidate()
            End Sub

            Protected Overrides Sub OnLayout(e As LayoutEventArgs)
                MyBase.OnLayout(e)
                Dim h = Height - 1
                Dim x = Width - Theme.Dpi(2)
                If _editing Then
                    x -= _cancelEdit.Width : _cancelEdit.Location = New Point(x, (h - _cancelEdit.Height) \ 2)
                    x -= _saveEdit.Width + Theme.Dpi(4) : _saveEdit.Location = New Point(x, (h - _saveEdit.Height) \ 2)
                    _editBox.SetBounds(0, Theme.Dpi(4), x - Theme.Dpi(10), Theme.Dpi(40))
                Else
                    x -= _delete.Width : _delete.Location = New Point(x, (h - _delete.Height) \ 2)
                    x -= _toggle.Width + Theme.Dpi(6) : _toggle.Location = New Point(x, (h - _toggle.Height) \ 2)
                    x -= _rename.Width + Theme.Dpi(6) : _rename.Location = New Point(x, (h - _rename.Height) \ 2)
                End If
            End Sub

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g = e.Graphics
                g.Clear(BackColor)
                Theme.HighQuality(g)
                Using p As New Pen(Theme.Border)
                    g.DrawLine(p, 0, Height - 1, Width, Height - 1)
                End Using
                If _editing Then
                    If _editError.Length > 0 Then
                        TextRenderer.DrawText(g, _editError, Theme.Caption, New Rectangle(Theme.Dpi(4), Theme.Dpi(44), Width, Theme.Dpi(14)),
                            Theme.DangerFg, TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis)
                    End If
                    Return
                End If
                Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix
                Dim textW = _rename.Left - Theme.Dpi(110)
                Dim nameColor = If(Category.IsActive, Theme.TextPrimary, Theme.TextMuted)
                TextRenderer.DrawText(g, Category.Name, Theme.BodySemibold, New Rectangle(Theme.Dpi(4), Theme.Dpi(10), textW, Theme.Dpi(20)), nameColor, flags)
                Dim countText = If(Category.ProductCount = 1, "1 product", $"{Category.ProductCount} products")
                TextRenderer.DrawText(g, countText, Theme.Caption, New Rectangle(Theme.Dpi(4), Theme.Dpi(31), textW, Theme.Dpi(18)), Theme.TextMuted, flags)

                ' Status pill.
                Dim label = If(Category.IsActive, "On", "Off")
                Dim pw = TextRenderer.MeasureText(label, Theme.CaptionSemibold).Width + Theme.Dpi(20)
                Dim pill As New RectangleF(_rename.Left - Theme.Dpi(14) - pw, (Height - Theme.Dpi(24)) / 2.0F, pw, Theme.Dpi(24))
                Using path = Theme.RoundedRect(pill, pill.Height / 2.0F),
                      b As New SolidBrush(If(Category.IsActive, Theme.SuccessBg, Theme.Tint))
                    g.FillPath(b, path)
                End Using
                TextRenderer.DrawText(g, label, Theme.CaptionSemibold, Rectangle.Round(pill),
                    If(Category.IsActive, Theme.SuccessFg, Theme.TextMuted),
                    TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
            End Sub
        End Class

    End Class

End Namespace
