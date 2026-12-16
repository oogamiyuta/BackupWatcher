Imports System.Globalization
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>
''' メイン画面。監視先の一覧・確認・トレイ常駐・バルーン通知。
''' 有料版画面(ProMainForm)が継承し、Discord/メール通知と履歴グラフを足す。
''' </summary>
Public Class MainForm
    Inherits Form

    Protected _settings As AppSettings
    Protected _results As New List(Of CheckResult)()
    Protected _extraToolbar As FlowLayoutPanel
    Protected _editionNotice As Label
    Protected _statusLabel As Label

    Private ReadOnly _grid As New DataGridView()
    Private ReadOnly _tray As New NotifyIcon()
    Private ReadOnly _timer As New Timer()
    Private ReadOnly _intervalBox As New NumericUpDown()
    Private ReadOnly _closeToTrayBox As New CheckBox()
    Private ReadOnly _startMinimizedBox As New CheckBox()
    Private ReadOnly _notifyBox As New CheckBox()
    Private _checking As Boolean = False
    Private _reallyExit As Boolean = False
    Private ReadOnly _startMinimized As Boolean

    Public Sub New(Optional startMinimized As Boolean = False)
        _startMinimized = startMinimized
        _settings = SettingsStore.LoadSettings(SettingsStore.DefaultSettingsPath())
        Dim trimmed = SettingsStore.TrimTargets(_settings, EditionGate.MaxTargets)
        If trimmed > 0 Then SaveSettings()

        Text = "バックアップ見守り工房 (" & EditionGate.DisplayName & ")"
        ClientSize = New Drawing.Size(920, 560)
        MinimumSize = New Drawing.Size(760, 460)
        Font = New Drawing.Font("Yu Gothic UI", 9.0F)
        StartPosition = FormStartPosition.CenterScreen

        BuildUi()
        BuildTray()
        RefreshGrid()
        ApplyTimer()
        SetStatus("監視先 " & _settings.Targets.Count.ToString() & "件。" &
                  "「今すぐ確認」で鮮度と空き容量を確認できます。")
    End Sub

    ' ---------- 画面構築 ----------

    Private Sub BuildUi()
        Dim root As New TableLayoutPanel With {
            .Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 5,
            .Padding = New Padding(10)}
        root.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        root.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        root.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        root.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        root.RowStyles.Add(New RowStyle(SizeType.AutoSize))

        Dim toolbar As New FlowLayoutPanel With {
            .Dock = DockStyle.Fill, .AutoSize = True, .WrapContents = True}
        toolbar.Controls.Add(MakeButton("監視先を追加", AddressOf OnAddTarget))
        toolbar.Controls.Add(MakeButton("編集", AddressOf OnEditTarget))
        toolbar.Controls.Add(MakeButton("削除", AddressOf OnDeleteTarget))
        toolbar.Controls.Add(MakeButton("今すぐ確認", AddressOf OnCheckNow))
        _extraToolbar = New FlowLayoutPanel With {.AutoSize = True, .WrapContents = True}
        toolbar.Controls.Add(_extraToolbar)
        root.Controls.Add(toolbar, 0, 0)

        _editionNotice = New Label With {
            .Dock = DockStyle.Fill, .AutoSize = True,
            .Text = If(EditionGate.IsPro, "",
                       "無料版は監視先1か所までです。監視先無制限・Webhook通知" &
                       "(Teams/Slack/Discord)・メール通知・容量履歴と枯渇予測は有料版の機能です。")}
        root.Controls.Add(_editionNotice, 0, 1)

        _grid.Dock = DockStyle.Fill
        _grid.ReadOnly = True
        _grid.AllowUserToAddRows = False
        _grid.AllowUserToDeleteRows = False
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect
        _grid.MultiSelect = False
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        _grid.RowHeadersVisible = False
        AddColumn("名前", 130)
        AddColumn("パス", 260)
        AddColumn("最終更新", 140)
        AddColumn("経過", 80)
        AddColumn("空き容量", 150)
        AddColumn("空き%", 70)
        AddColumn("最新サイズ", 110)
        AddColumn("状態", 110)
        AddHandler _grid.CellDoubleClick, AddressOf OnEditTarget
        root.Controls.Add(_grid, 0, 2)

        Dim options As New FlowLayoutPanel With {
            .Dock = DockStyle.Fill, .AutoSize = True, .WrapContents = True}
        options.Controls.Add(New Label With {.Text = "自動確認の間隔(分):", .AutoSize = True,
                                             .Padding = New Padding(0, 6, 0, 0)})
        _intervalBox.Minimum = 1
        _intervalBox.Maximum = 1440
        _intervalBox.Value = Math.Max(1, Math.Min(1440, _settings.CheckIntervalMinutes))
        _intervalBox.Width = 70
        AddHandler _intervalBox.ValueChanged, AddressOf OnOptionsChanged
        options.Controls.Add(_intervalBox)
        _notifyBox.Text = "異常時にバルーン通知"
        _notifyBox.Checked = _settings.NotifyOnAlert
        AddHandler _notifyBox.CheckedChanged, AddressOf OnOptionsChanged
        options.Controls.Add(_notifyBox)
        _closeToTrayBox.Text = "閉じたらトレイへ常駐"
        _closeToTrayBox.Checked = _settings.CloseToTray
        AddHandler _closeToTrayBox.CheckedChanged, AddressOf OnOptionsChanged
        options.Controls.Add(_closeToTrayBox)
        _startMinimizedBox.Text = "起動時にトレイへ最小化"
        _startMinimizedBox.Checked = _settings.StartMinimized
        AddHandler _startMinimizedBox.CheckedChanged, AddressOf OnOptionsChanged
        options.Controls.Add(_startMinimizedBox)
        root.Controls.Add(options, 0, 3)

        _statusLabel = New Label With {.Dock = DockStyle.Fill, .AutoSize = True}
        root.Controls.Add(_statusLabel, 0, 4)

        Controls.Add(root)
    End Sub

    Private Sub AddColumn(title As String, fillWeight As Integer)
        _grid.Columns.Add(New DataGridViewTextBoxColumn With {
            .HeaderText = title, .FillWeight = fillWeight})
    End Sub

    Protected Function MakeButton(text As String, handler As EventHandler) As Button
        Dim button As New Button With {.Text = text, .AutoSize = True,
                                       .Padding = New Padding(8, 4, 8, 4)}
        AddHandler button.Click, handler
        Return button
    End Function

    Private Sub BuildTray()
        _tray.Icon = Drawing.SystemIcons.Application
        _tray.Text = "バックアップ見守り工房 (" & EditionGate.DisplayName & ")"
        _tray.Visible = True
        Dim menu As New ContextMenuStrip()
        menu.Items.Add("開く", Nothing, Sub() RestoreFromTray())
        menu.Items.Add("今すぐ確認", Nothing, Sub() RunCheck())
        menu.Items.Add(New ToolStripSeparator())
        menu.Items.Add("終了", Nothing, Sub()
                                           _reallyExit = True
                                           Close()
                                       End Sub)
        _tray.ContextMenuStrip = menu
        AddHandler _tray.DoubleClick, Sub() RestoreFromTray()
    End Sub

    ' ---------- ライフサイクル ----------

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        If _startMinimized OrElse _settings.StartMinimized Then
            WindowState = FormWindowState.Minimized
            Hide()
        End If
        RunCheck()
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If Not _reallyExit AndAlso _settings.CloseToTray AndAlso
           e.CloseReason = CloseReason.UserClosing Then
            e.Cancel = True
            Hide()
            _tray.ShowBalloonTip(3000, "バックアップ見守り工房",
                                 "トレイに常駐しています。終了はトレイメニューからどうぞ。",
                                 ToolTipIcon.Info)
            Return
        End If
        _tray.Visible = False
        _tray.Dispose()
        MyBase.OnFormClosing(e)
    End Sub

    Private Sub RestoreFromTray()
        Show()
        WindowState = FormWindowState.Normal
        Activate()
    End Sub

    ' ---------- 監視先の操作 ----------

    Private Function SelectedTarget() As WatchTarget
        If _grid.CurrentRow Is Nothing Then Return Nothing
        Dim index = _grid.CurrentRow.Index
        If index < 0 OrElse index >= _settings.Targets.Count Then Return Nothing
        Return _settings.Targets(index)
    End Function

    Private Sub OnAddTarget(sender As Object, e As EventArgs)
        If Not SettingsStore.CanAddTarget(_settings.Targets.Count, EditionGate.MaxTargets) Then
            MessageBox.Show(Me,
                "無料版は監視先1か所までです。" & vbLf &
                "監視先を無制限に使える有料版をご検討ください。",
                "無料版の上限", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        Using dialog As New TargetEditForm(Nothing)
            If dialog.ShowDialog(Me) = DialogResult.OK Then
                _settings.Targets.Add(dialog.ResultTarget)
                SaveSettings()
                RefreshGrid()
                RunCheck()
            End If
        End Using
    End Sub

    Private Sub OnEditTarget(sender As Object, e As EventArgs)
        Dim target = SelectedTarget()
        If target Is Nothing Then
            SetStatus("編集する監視先を選んでください。")
            Return
        End If
        Using dialog As New TargetEditForm(target)
            If dialog.ShowDialog(Me) = DialogResult.OK Then
                Dim index = _settings.Targets.IndexOf(target)
                _settings.Targets(index) = dialog.ResultTarget
                SaveSettings()
                RefreshGrid()
                RunCheck()
            End If
        End Using
    End Sub

    Private Sub OnDeleteTarget(sender As Object, e As EventArgs)
        Dim target = SelectedTarget()
        If target Is Nothing Then
            SetStatus("削除する監視先を選んでください。")
            Return
        End If
        If MessageBox.Show(Me, "監視先「" & target.Name & "」を削除しますか?",
                           "確認", MessageBoxButtons.YesNo,
                           MessageBoxIcon.Question) <> DialogResult.Yes Then Return
        _settings.Targets.Remove(target)
        SaveSettings()
        RefreshGrid()
        SetStatus("監視先を削除しました。")
    End Sub

    ' ---------- 確認と通知 ----------

    Private Sub OnCheckNow(sender As Object, e As EventArgs)
        RunCheck()
    End Sub

    ''' <summary>全監視先を確認する(走査はバックグラウンド、結果反映はUIスレッド)。</summary>
    Protected Sub RunCheck()
        If _checking Then Return
        If _settings.Targets.Count = 0 Then
            RefreshGrid()
            SetStatus("監視先がありません。「監視先を追加」から登録してください。")
            Return
        End If
        _checking = True
        SetStatus("確認中...")
        Dim targets = _settings.Targets.Select(Function(t) t.Clone()).ToList()
        Task.Run(Function() BackupChecker.CheckAll(targets, DateTime.Now)).
            ContinueWith(Sub(task)
                             If IsDisposed Then Return
                             BeginInvoke(Sub() OnCheckFinished(task))
                         End Sub)
    End Sub

    Private Sub OnCheckFinished(task As Task(Of List(Of CheckResult)))
        _checking = False
        If task.IsFaulted Then
            SetStatus("確認に失敗しました: " &
                      If(task.Exception Is Nothing, "", task.Exception.GetBaseException().Message))
            Return
        End If
        _results = task.Result
        RefreshGrid()
        Dim alerts = BackupChecker.CollectAlerts(_results)
        Dim nowText = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)
        If alerts.Count = 0 Then
            SetStatus(nowText & " 確認完了: すべて正常です。")
        Else
            SetStatus(nowText & " 確認完了: 要確認 " & alerts.Count.ToString() & "件")
            If _settings.NotifyOnAlert AndAlso EditionGate.CanTrayNotify Then
                _tray.ShowBalloonTip(10000, "バックアップ見守り工房",
                                     BackupChecker.BuildAlertText(alerts),
                                     ToolTipIcon.Warning)
            End If
        End If
        OnCheckCompleted(_results, alerts)
    End Sub

    ''' <summary>確認完了後の拡張点。有料版が履歴記録と外部通知を行う。</summary>
    Protected Overridable Sub OnCheckCompleted(results As List(Of CheckResult),
                                               alerts As List(Of AlertItem))
    End Sub

    ' ---------- 表示・設定 ----------

    Protected Sub RefreshGrid()
        _grid.Rows.Clear()
        Dim byId As New Dictionary(Of String, CheckResult)()
        For Each result In _results
            If result.Target IsNot Nothing Then byId(result.Target.Id) = result
        Next
        For Each target In _settings.Targets
            Dim result As CheckResult = Nothing
            byId.TryGetValue(target.Id, result)
            Dim lastUpdateText = "-"
            Dim ageText = "-"
            Dim freeText = "-"
            Dim percentText = "-"
            Dim latestSizeText = "-"
            Dim statusText = If(target.Enabled, "未確認", "無効")
            If result IsNot Nothing Then
                If result.LastUpdate.HasValue Then
                    lastUpdateText = result.LastUpdate.Value.ToString(
                        "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                Else
                    lastUpdateText = "(なし)"
                End If
                ageText = BackupChecker.FormatAge(result.AgeDays)
                If result.FreeBytes.HasValue Then
                    freeText = BackupChecker.FormatBytes(result.FreeBytes.Value) &
                               " / " & BackupChecker.FormatBytes(
                                   result.TotalBytes.GetValueOrDefault())
                    percentText = BackupChecker.FormatPercent(
                        result.FreePercent.GetValueOrDefault())
                End If
                If result.LatestFileSizeBytes.HasValue Then
                    latestSizeText = BackupChecker.FormatBytes(
                        result.LatestFileSizeBytes.Value)
                End If
                statusText = result.StatusText
            End If
            _grid.Rows.Add(target.Name, target.Path, lastUpdateText, ageText,
                           freeText, percentText, latestSizeText, statusText)
        Next
    End Sub

    Private Sub OnOptionsChanged(sender As Object, e As EventArgs)
        _settings.CheckIntervalMinutes = CInt(_intervalBox.Value)
        _settings.NotifyOnAlert = _notifyBox.Checked
        _settings.CloseToTray = _closeToTrayBox.Checked
        _settings.StartMinimized = _startMinimizedBox.Checked
        SaveSettings()
        ApplyTimer()
    End Sub

    Private Sub ApplyTimer()
        _timer.Stop()
        RemoveHandler _timer.Tick, AddressOf OnTimerTick
        AddHandler _timer.Tick, AddressOf OnTimerTick
        _timer.Interval = Math.Max(1, _settings.CheckIntervalMinutes) * 60 * 1000
        _timer.Start()
    End Sub

    Private Sub OnTimerTick(sender As Object, e As EventArgs)
        RunCheck()
    End Sub

    Protected Sub SaveSettings()
        Try
            SettingsStore.SaveSettings(SettingsStore.DefaultSettingsPath(), _settings)
        Catch ex As Exception
            SetStatus("設定の保存に失敗しました: " & ex.Message)
        End Try
    End Sub

    Protected Sub SetStatus(text As String)
        If _statusLabel IsNot Nothing Then _statusLabel.Text = text
    End Sub

End Class
