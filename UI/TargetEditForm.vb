Imports System.Windows.Forms

''' <summary>監視先の追加・編集ダイアログ。無料版/有料版で共通。</summary>
Public Class TargetEditForm
    Inherits Form

    Private ReadOnly _nameBox As New TextBox()
    Private ReadOnly _pathBox As New TextBox()
    Private ReadOnly _staleDaysBox As New NumericUpDown()
    Private ReadOnly _minFreeBox As New NumericUpDown()
    Private ReadOnly _enabledBox As New CheckBox()

    ''' <summary>編集結果(OKのときだけ有効)。</summary>
    <System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property ResultTarget As WatchTarget

    Public Sub New(source As WatchTarget)
        Text = If(source Is Nothing, "監視先を追加", "監視先を編集")
        FormBorderStyle = FormBorderStyle.FixedDialog
        MaximizeBox = False
        MinimizeBox = False
        StartPosition = FormStartPosition.CenterParent
        ClientSize = New Drawing.Size(520, 280)
        Font = New Drawing.Font("Yu Gothic UI", 9.0F)

        Dim layout As New TableLayoutPanel With {
            .Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 6,
            .Padding = New Padding(12)}
        layout.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 170))
        layout.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))

        _nameBox.Dock = DockStyle.Fill
        _pathBox.Dock = DockStyle.Fill
        Dim browseButton As New Button With {.Text = "参照...", .AutoSize = True}
        AddHandler browseButton.Click, AddressOf OnBrowse
        Dim pathPanel As New TableLayoutPanel With {
            .Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 1}
        pathPanel.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        pathPanel.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        pathPanel.Controls.Add(_pathBox, 0, 0)
        pathPanel.Controls.Add(browseButton, 1, 0)

        _staleDaysBox.Minimum = 0
        _staleDaysBox.Maximum = 3650
        _staleDaysBox.Value = 3
        _minFreeBox.Minimum = 0
        _minFreeBox.Maximum = 100
        _minFreeBox.DecimalPlaces = 1
        _minFreeBox.Value = 10D
        _enabledBox.Text = "この監視先を有効にする"
        _enabledBox.Checked = True

        layout.Controls.Add(New Label With {.Text = "名前", .AutoSize = True}, 0, 0)
        layout.Controls.Add(_nameBox, 1, 0)
        layout.Controls.Add(New Label With {.Text = "フォルダ/ファイル", .AutoSize = True}, 0, 1)
        layout.Controls.Add(pathPanel, 1, 1)
        layout.Controls.Add(New Label With {.Text = "更新なし日数(0で無効)", .AutoSize = True}, 0, 2)
        layout.Controls.Add(_staleDaysBox, 1, 2)
        layout.Controls.Add(New Label With {.Text = "空き容量しきい値%(0で無効)", .AutoSize = True}, 0, 3)
        layout.Controls.Add(_minFreeBox, 1, 3)
        layout.Controls.Add(New Label(), 0, 4)
        layout.Controls.Add(_enabledBox, 1, 4)

        Dim okButton As New Button With {.Text = "OK", .DialogResult = DialogResult.None}
        AddHandler okButton.Click, AddressOf OnOk
        Dim cancelButton As New Button With {.Text = "キャンセル", .DialogResult = DialogResult.Cancel}
        Dim buttonPanel As New FlowLayoutPanel With {
            .Dock = DockStyle.Fill, .FlowDirection = FlowDirection.RightToLeft}
        buttonPanel.Controls.Add(cancelButton)
        buttonPanel.Controls.Add(okButton)
        layout.Controls.Add(buttonPanel, 1, 5)

        Controls.Add(layout)
        AcceptButton = okButton
        CancelButton = cancelButton

        If source IsNot Nothing Then
            _nameBox.Text = source.Name
            _pathBox.Text = source.Path
            _staleDaysBox.Value = Math.Max(0, Math.Min(3650, source.StaleDays))
            _minFreeBox.Value = CDec(Math.Max(0.0, Math.Min(100.0, source.MinFreePercent)))
            _enabledBox.Checked = source.Enabled
            ResultTarget = source.Clone()
        Else
            ResultTarget = New WatchTarget()
        End If
    End Sub

    Private Sub OnBrowse(sender As Object, e As EventArgs)
        Using dialog As New FolderBrowserDialog With {
                .Description = "バックアップ先フォルダを選んでください"}
            If dialog.ShowDialog(Me) = DialogResult.OK Then
                _pathBox.Text = dialog.SelectedPath
                If String.IsNullOrWhiteSpace(_nameBox.Text) Then
                    _nameBox.Text = IO.Path.GetFileName(
                        dialog.SelectedPath.TrimEnd(IO.Path.DirectorySeparatorChar))
                End If
            End If
        End Using
    End Sub

    Private Sub OnOk(sender As Object, e As EventArgs)
        ResultTarget.Name = _nameBox.Text.Trim()
        ResultTarget.Path = _pathBox.Text.Trim()
        ResultTarget.StaleDays = CInt(_staleDaysBox.Value)
        ResultTarget.MinFreePercent = CDbl(_minFreeBox.Value)
        ResultTarget.Enabled = _enabledBox.Checked
        Dim problem = SettingsStore.ValidateTarget(ResultTarget)
        If problem <> "" Then
            MessageBox.Show(Me, problem, "入力エラー",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If
        DialogResult = DialogResult.OK
        Close()
    End Sub

End Class
