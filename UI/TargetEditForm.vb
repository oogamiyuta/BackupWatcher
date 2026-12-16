Imports System.Globalization
Imports System.Windows.Forms

''' <summary>監視先の追加・編集ダイアログ。無料版/有料版で共通。</summary>
Public Class TargetEditForm
    Inherits Form

    Private ReadOnly _nameBox As New TextBox()
    Private ReadOnly _pathBox As New TextBox()
    Private ReadOnly _staleDaysBox As New NumericUpDown()
    Private ReadOnly _minFreeBox As New NumericUpDown()
    Private ReadOnly _enabledBox As New CheckBox()
    Private ReadOnly _dayBoxes As New List(Of CheckBox)()
    Private ReadOnly _scheduleTimeBox As New TextBox()
    Private ReadOnly _graceHoursBox As New NumericUpDown()
    Private ReadOnly _retryCountBox As New NumericUpDown()
    Private ReadOnly _retryIntervalBox As New NumericUpDown()
    Private ReadOnly _minSizeMbBox As New NumericUpDown()
    Private ReadOnly _shrinkBox As New NumericUpDown()
    Private ReadOnly _zipCheckBox As New CheckBox()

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
        ClientSize = New Drawing.Size(560, 560)
        Font = New Drawing.Font("Yu Gothic UI", 9.0F)

        Dim layout As New TableLayoutPanel With {
            .Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 13,
            .Padding = New Padding(12), .AutoScroll = True}
        layout.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 190))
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

        ' 実行予定曜日(未選択なら従来の更新なし日数で判定)
        Dim dayPanel As New FlowLayoutPanel With {
            .Dock = DockStyle.Fill, .AutoSize = True, .WrapContents = True}
        Dim dayNames = {"日", "月", "火", "水", "木", "金", "土"}
        For i = 0 To 6
            Dim box As New CheckBox With {.Text = dayNames(i), .AutoSize = True}
            _dayBoxes.Add(box)
            dayPanel.Controls.Add(box)
        Next
        _scheduleTimeBox.Width = 70
        _scheduleTimeBox.Text = "22:00"
        _graceHoursBox.Minimum = 0
        _graceHoursBox.Maximum = 168
        _graceHoursBox.DecimalPlaces = 1
        _graceHoursBox.Value = 12D
        Dim schedulePanel As New FlowLayoutPanel With {
            .Dock = DockStyle.Fill, .AutoSize = True, .WrapContents = True}
        schedulePanel.Controls.Add(New Label With {
            .Text = "予定時刻(HH:mm):", .AutoSize = True,
            .Padding = New Padding(0, 6, 0, 0)})
        schedulePanel.Controls.Add(_scheduleTimeBox)
        schedulePanel.Controls.Add(New Label With {
            .Text = "許容遅延(時間):", .AutoSize = True,
            .Padding = New Padding(8, 6, 0, 0)})
        schedulePanel.Controls.Add(_graceHoursBox)

        _retryCountBox.Minimum = 0
        _retryCountBox.Maximum = 10
        _retryCountBox.Value = 3
        _retryIntervalBox.Minimum = 0
        _retryIntervalBox.Maximum = 60
        _retryIntervalBox.Value = 2
        Dim retryPanel As New FlowLayoutPanel With {
            .Dock = DockStyle.Fill, .AutoSize = True, .WrapContents = True}
        retryPanel.Controls.Add(New Label With {
            .Text = "回数:", .AutoSize = True, .Padding = New Padding(0, 6, 0, 0)})
        retryPanel.Controls.Add(_retryCountBox)
        retryPanel.Controls.Add(New Label With {
            .Text = "間隔(分):", .AutoSize = True, .Padding = New Padding(8, 6, 0, 0)})
        retryPanel.Controls.Add(_retryIntervalBox)

        _minSizeMbBox.Minimum = 0
        _minSizeMbBox.Maximum = 10000000
        _minSizeMbBox.DecimalPlaces = 1
        _minSizeMbBox.Value = 0D
        _shrinkBox.Minimum = 0
        _shrinkBox.Maximum = 100
        _shrinkBox.DecimalPlaces = 1
        _shrinkBox.Value = 50D
        _zipCheckBox.Text = "最新がZIPなら開けるか確認する"
        _zipCheckBox.Checked = True

        AddRow(layout, 0, "名前", _nameBox)
        AddRow(layout, 1, "フォルダ/ファイル", pathPanel)
        AddRow(layout, 2, "更新なし日数(0で無効)", _staleDaysBox)
        AddRow(layout, 3, "空き容量しきい値%(0で無効)", _minFreeBox)
        AddRow(layout, 4, "実行予定曜日(任意)", dayPanel)
        AddRow(layout, 5, "", schedulePanel)
        AddRow(layout, 6, "到達不可時の再試行", retryPanel)
        AddRow(layout, 7, "最新ファイル最小MB(0で無効)", _minSizeMbBox)
        AddRow(layout, 8, "サイズ急減しきい値%(0で無効)", _shrinkBox)
        AddRow(layout, 9, "", _zipCheckBox)
        AddRow(layout, 10, "", _enabledBox)
        layout.Controls.Add(New Label With {
            .Text = "実行予定曜日を選ぶと、週末など予定のない日は" &
                    "鮮度超過になりません。0バイトの最新ファイルは常に異常です。",
            .AutoSize = True}, 1, 11)

        Dim okButton As New Button With {.Text = "OK", .DialogResult = DialogResult.None}
        AddHandler okButton.Click, AddressOf OnOk
        Dim cancelButton As New Button With {.Text = "キャンセル", .DialogResult = DialogResult.Cancel}
        Dim buttonPanel As New FlowLayoutPanel With {
            .Dock = DockStyle.Fill, .FlowDirection = FlowDirection.RightToLeft}
        buttonPanel.Controls.Add(cancelButton)
        buttonPanel.Controls.Add(okButton)
        layout.Controls.Add(buttonPanel, 1, 12)

        Controls.Add(layout)
        AcceptButton = okButton
        CancelButton = cancelButton

        If source IsNot Nothing Then
            _nameBox.Text = source.Name
            _pathBox.Text = source.Path
            _staleDaysBox.Value = Math.Max(0, Math.Min(3650, source.StaleDays))
            _minFreeBox.Value = CDec(Math.Max(0.0, Math.Min(100.0, source.MinFreePercent)))
            _enabledBox.Checked = source.Enabled
            If source.ScheduleDays IsNot Nothing Then
                For Each dayOfWeek In source.ScheduleDays
                    If dayOfWeek >= 0 AndAlso dayOfWeek <= 6 Then
                        _dayBoxes(dayOfWeek).Checked = True
                    End If
                Next
            End If
            _scheduleTimeBox.Text = If(String.IsNullOrWhiteSpace(source.ScheduleTime),
                                       "22:00", source.ScheduleTime)
            _graceHoursBox.Value = CDec(Math.Max(0.0, Math.Min(168.0,
                                        source.ScheduleGraceHours)))
            _retryCountBox.Value = Math.Max(0, Math.Min(10, source.UnreachableRetryCount))
            _retryIntervalBox.Value = Math.Max(0, Math.Min(60,
                                        source.UnreachableRetryIntervalMinutes))
            _minSizeMbBox.Value = CDec(Math.Max(0.0, Math.Min(10000000.0,
                source.MinLatestSizeBytes / 1024.0 / 1024.0)))
            _shrinkBox.Value = CDec(Math.Max(0.0, Math.Min(100.0,
                                        source.ShrinkThresholdPercent)))
            _zipCheckBox.Checked = source.CheckZipIntegrity
            ResultTarget = source.Clone()
        Else
            ResultTarget = New WatchTarget()
        End If
    End Sub

    Private Sub AddRow(layout As TableLayoutPanel, row As Integer,
                       label As String, control As Control)
        layout.Controls.Add(New Label With {.Text = label, .AutoSize = True}, 0, row)
        layout.Controls.Add(control, 1, row)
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
        ResultTarget.ScheduleDays = New List(Of Integer)()
        For i = 0 To 6
            If _dayBoxes(i).Checked Then ResultTarget.ScheduleDays.Add(i)
        Next
        ResultTarget.ScheduleTime = _scheduleTimeBox.Text.Trim()
        ResultTarget.ScheduleGraceHours = CDbl(_graceHoursBox.Value)
        ResultTarget.UnreachableRetryCount = CInt(_retryCountBox.Value)
        ResultTarget.UnreachableRetryIntervalMinutes = CInt(_retryIntervalBox.Value)
        ResultTarget.MinLatestSizeBytes =
            CLng(Math.Round(CDbl(_minSizeMbBox.Value) * 1024.0 * 1024.0))
        ResultTarget.ShrinkThresholdPercent = CDbl(_shrinkBox.Value)
        ResultTarget.CheckZipIntegrity = _zipCheckBox.Checked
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
