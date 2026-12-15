Imports System.IO
Imports System.Text

''' <summary>
''' 自動検証(無料版)。異常判定の境界、最終更新の走査、容量計算、
''' 設定の保存往復と版の上限、秘密マスクを確認し、架空サンプルを生成する。
''' </summary>
Public Module SelfTestRunner

    Private _passed As Integer
    Private _failed As Integer
    Private ReadOnly _log As New StringBuilder()

    Public Function Run(outputDir As String) As Integer
        _passed = 0
        _failed = 0
        _log.Clear()
        Directory.CreateDirectory(outputDir)

        TestEvaluate()
        TestFindLatestUpdate(outputDir)
        TestCheck(outputDir)
        TestFormat()
        TestSettings(outputDir)
        TestEditionGates()
        TestSecretMask()
        TestSamples(outputDir)

        Dim summary = $"selftest: {_passed} passed, {_failed} failed"
        _log.AppendLine(summary)
        Console.WriteLine(_log.ToString())
        File.WriteAllText(Path.Combine(outputDir, "selftest-report.txt"),
                          _log.ToString(), New UTF8Encoding(False))
        Return If(_failed = 0, 0, 1)
    End Function

    Private Sub Check(name As String, condition As Boolean, Optional detail As String = "")
        If condition Then
            _passed += 1
            _log.AppendLine($"PASS {name}")
        Else
            _failed += 1
            _log.AppendLine($"FAIL {name} {detail}")
        End If
    End Sub

    Private Sub CheckEqual(name As String, expected As String, actual As String)
        Check(name, String.Equals(expected, actual, StringComparison.Ordinal),
              $"(expected=[{expected}] actual=[{actual}])")
    End Sub

    Private Function MakeTarget(Optional staleDays As Integer = 3,
                                Optional minFree As Double = 10.0) As WatchTarget
        Return New WatchTarget With {
            .Name = "サンプルバックアップ", .Path = "D:\BackupSample",
            .StaleDays = staleDays, .MinFreePercent = minFree, .Enabled = True}
    End Function

    ' ---------- 異常判定 ----------

    Private Sub TestEvaluate()
        Dim now As New DateTime(2026, 12, 15, 12, 0, 0)
        Dim target = MakeTarget()

        Dim ok = BackupChecker.EvaluateAlerts(target, True, now.AddHours(-1), now, 50.0)
        Check("判定 正常は通知なし", ok.Count = 0)

        Dim missing = BackupChecker.EvaluateAlerts(target, False, Nothing, now, Nothing)
        Check("判定 監視先なし", missing.Count = 1 AndAlso missing(0).Kind = AlertKind.Missing)

        Dim noFiles = BackupChecker.EvaluateAlerts(target, True, Nothing, now, 50.0)
        Check("判定 ファイルなし", noFiles.Count = 1 AndAlso noFiles(0).Kind = AlertKind.NoFiles)

        Dim justBefore = BackupChecker.EvaluateAlerts(
            target, True, now.AddDays(-3).AddMinutes(1), now, 50.0)
        Check("判定 しきい値直前は正常", justBefore.Count = 0)

        Dim exactly = BackupChecker.EvaluateAlerts(target, True, now.AddDays(-3), now, 50.0)
        Check("判定 ちょうど3日で更新なし",
              exactly.Count = 1 AndAlso exactly(0).Kind = AlertKind.Stale AndAlso
              exactly(0).Message.Contains("3日間更新なし"))

        Dim stale5 = BackupChecker.EvaluateAlerts(target, True, now.AddDays(-5.7), now, 50.0)
        Check("判定 5.7日は5日間と表示",
              stale5.Count = 1 AndAlso stale5(0).Message.Contains("5日間更新なし"))

        Dim lowSpace = BackupChecker.EvaluateAlerts(target, True, now, now, 9.9)
        Check("判定 空き9.9%は不足",
              lowSpace.Count = 1 AndAlso lowSpace(0).Kind = AlertKind.LowSpace AndAlso
              lowSpace(0).Message.Contains("10.0%未満"))

        Dim edgeSpace = BackupChecker.EvaluateAlerts(target, True, now, now, 10.0)
        Check("判定 空きちょうど10%は正常", edgeSpace.Count = 0)

        Dim both = BackupChecker.EvaluateAlerts(target, True, now.AddDays(-10), now, 1.0)
        Check("判定 更新なし+空き不足は2件", both.Count = 2)

        Dim disabled = BackupChecker.EvaluateAlerts(
            MakeTarget(0, 0), True, now.AddDays(-100), now, 0.1)
        Check("判定 しきい値0は無効", disabled.Count = 0)

        Dim noSpaceInfo = BackupChecker.EvaluateAlerts(target, True, now, now, Nothing)
        Check("判定 容量不明は空き判定なし", noSpaceInfo.Count = 0)

        Dim future = BackupChecker.EvaluateAlerts(target, True, now.AddDays(1), now, 50.0)
        Check("判定 未来の更新日時は正常", future.Count = 0)
    End Sub

    ' ---------- 最終更新の走査 ----------

    Private Sub TestFindLatestUpdate(outputDir As String)
        Dim root = Path.Combine(outputDir, "scan-sample")
        If Directory.Exists(root) Then Directory.Delete(root, True)
        Directory.CreateDirectory(Path.Combine(root, "sub"))
        Dim oldFile = Path.Combine(root, "old.bak")
        Dim newFile = Path.Combine(root, "sub", "new.bak")
        File.WriteAllText(oldFile, "old")
        File.WriteAllText(newFile, "new")
        Dim oldTime As New DateTime(2026, 12, 10, 9, 0, 0)
        Dim newTime As New DateTime(2026, 12, 14, 9, 0, 0)
        File.SetLastWriteTime(oldFile, oldTime)
        File.SetLastWriteTime(newFile, newTime)

        Dim latest = BackupChecker.FindLatestUpdate(root)
        Check("走査 サブフォルダ含む最新", latest.HasValue AndAlso latest.Value = newTime)

        Dim singleFile = BackupChecker.FindLatestUpdate(oldFile)
        Check("走査 ファイル指定", singleFile.HasValue AndAlso singleFile.Value = oldTime)

        Dim emptyDir = Path.Combine(outputDir, "empty-sample")
        Directory.CreateDirectory(emptyDir)
        Check("走査 空フォルダはNothing",
              Not BackupChecker.FindLatestUpdate(emptyDir).HasValue)
        Check("走査 存在しないパスはNothing",
              Not BackupChecker.FindLatestUpdate(
                  Path.Combine(outputDir, "no-such-place")).HasValue)
        Check("走査 空文字はNothing",
              Not BackupChecker.FindLatestUpdate("").HasValue)
    End Sub

    ' ---------- 確認全体 ----------

    Private Sub TestCheck(outputDir As String)
        Dim root = Path.Combine(outputDir, "scan-sample")
        Dim now As New DateTime(2026, 12, 15, 12, 0, 0)
        Dim target = MakeTarget()
        target.Path = root
        Dim result = BackupChecker.Check(target, now)
        Check("確認 存在する", result.Exists)
        Check("確認 最終更新が取れる", result.LastUpdate.HasValue)
        Check("確認 経過日数", result.AgeDays.HasValue AndAlso
              Math.Abs(result.AgeDays.Value - 1.125) < 0.01)
        Check("確認 容量が取れる", result.FreeBytes.HasValue AndAlso
              result.TotalBytes.HasValue AndAlso result.FreePercent.HasValue)
        Check("確認 空き%の範囲", result.FreePercent.Value >= 0 AndAlso
              result.FreePercent.Value <= 100)

        Dim missingTarget = MakeTarget()
        missingTarget.Path = Path.Combine(outputDir, "no-such-place")
        Dim missingResult = BackupChecker.Check(missingTarget, now)
        Check("確認 監視先なしは異常",
              Not missingResult.IsOk AndAlso missingResult.Alerts.Count = 1)

        Dim disabledTarget = MakeTarget()
        disabledTarget.Path = root
        disabledTarget.Enabled = False
        Dim all = BackupChecker.CheckAll({target, disabledTarget}, now)
        Check("確認 無効な監視先は対象外", all.Count = 1)

        Dim report = BackupChecker.BuildReport({result, missingResult})
        Check("レポート 名前と状態を含む",
              report.Contains("サンプルバックアップ") AndAlso report.Contains("状態:"))
        Dim alertText = BackupChecker.BuildAlertText(missingResult.Alerts)
        Check("通知文 1件分", alertText.Contains("見つかりません"))
        CheckEqual("通知文 空は空文字", "", BackupChecker.BuildAlertText(New List(Of AlertItem)()))
    End Sub

    ' ---------- 整形・容量計算 ----------

    Private Sub TestFormat()
        CheckEqual("整形 0B", "0 B", BackupChecker.FormatBytes(0))
        CheckEqual("整形 512B", "512 B", BackupChecker.FormatBytes(512))
        CheckEqual("整形 1KB", "1.0 KB", BackupChecker.FormatBytes(1024))
        CheckEqual("整形 1.5GB", "1.5 GB",
                   BackupChecker.FormatBytes(CLng(1.5 * 1024 * 1024 * 1024)))
        CheckEqual("整形 負数は0", "0 B", BackupChecker.FormatBytes(-100))
        CheckEqual("整形 %", "12.3%", BackupChecker.FormatPercent(12.34))
        CheckEqual("整形 経過なし", "-", BackupChecker.FormatAge(Nothing))
        Check("整形 経過時間", BackupChecker.FormatAge(0.5).Contains("時間"))
        Check("整形 経過日数", BackupChecker.FormatAge(2.5).Contains("日"))

        Dim space As New DriveSpaceInfo With {.TotalBytes = 200, .FreeBytes = 50}
        Check("容量 空き%計算", Math.Abs(space.FreePercent - 25.0) < 0.001)
        Dim zero As New DriveSpaceInfo With {.TotalBytes = 0, .FreeBytes = 0}
        Check("容量 総量0は0%", zero.FreePercent = 0.0)
    End Sub

    ' ---------- 設定 ----------

    Private Sub TestSettings(outputDir As String)
        Dim settingsPath = Path.Combine(outputDir, "settings-roundtrip.json")
        Dim settings As New AppSettings With {
            .CheckIntervalMinutes = 30, .StartMinimized = True,
            .CloseToTray = False, .NotifyOnAlert = False}
        settings.Targets.Add(MakeTarget())
        SettingsStore.SaveSettings(settingsPath, settings)
        Dim loaded = SettingsStore.LoadSettings(settingsPath)
        Check("設定 往復 間隔", loaded.CheckIntervalMinutes = 30)
        Check("設定 往復 フラグ", loaded.StartMinimized AndAlso
              Not loaded.CloseToTray AndAlso Not loaded.NotifyOnAlert)
        Check("設定 往復 監視先", loaded.Targets.Count = 1 AndAlso
              loaded.Targets(0).Name = "サンプルバックアップ" AndAlso
              loaded.Targets(0).StaleDays = 3)

        Dim brokenPath = Path.Combine(outputDir, "settings-broken.json")
        File.WriteAllText(brokenPath, "{壊れたJSON", New UTF8Encoding(False))
        Dim fallback = SettingsStore.LoadSettings(brokenPath)
        Check("設定 壊れたJSONは既定", fallback IsNot Nothing AndAlso
              fallback.Targets.Count = 0 AndAlso fallback.CheckIntervalMinutes = 60)

        CheckEqual("検証 正常", "", SettingsStore.ValidateTarget(MakeTarget()))
        Dim noName = MakeTarget() : noName.Name = " "
        Check("検証 名前なし", SettingsStore.ValidateTarget(noName) <> "")
        Dim noPath = MakeTarget() : noPath.Path = ""
        Check("検証 パスなし", SettingsStore.ValidateTarget(noPath) <> "")
        Dim badDays = MakeTarget() : badDays.StaleDays = -1
        Check("検証 日数範囲外", SettingsStore.ValidateTarget(badDays) <> "")
        Dim badPercent = MakeTarget() : badPercent.MinFreePercent = 101
        Check("検証 %範囲外", SettingsStore.ValidateTarget(badPercent) <> "")

        Check("上限 無料版1件まで追加可", SettingsStore.CanAddTarget(0, 1))
        Check("上限 無料版2件目は不可", Not SettingsStore.CanAddTarget(1, 1))
        Check("上限 無制限は常に追加可", SettingsStore.CanAddTarget(999, 0))

        Dim many As New AppSettings()
        many.Targets.Add(MakeTarget())
        many.Targets.Add(MakeTarget())
        many.Targets.Add(MakeTarget())
        Dim removed = SettingsStore.TrimTargets(many, 1)
        Check("上限 超過分を切り捨て", removed = 2 AndAlso many.Targets.Count = 1)
        Check("上限 無制限は切り捨てなし", SettingsStore.TrimTargets(many, 0) = 0)
    End Sub

    ' ---------- 版とマスク ----------

    Private Sub TestEditionGates()
        Check("版 無料版", EditionGate.Current = Edition.Free AndAlso Not EditionGate.IsPro)
        Check("版 監視先上限1", EditionGate.MaxTargets = 1)
        Check("版 トレイ通知可", EditionGate.CanTrayNotify AndAlso EditionGate.CanRunResident)
        Check("版 Discordは有料版のみ", Not EditionGate.CanDiscordNotify)
        Check("版 メールは有料版のみ", Not EditionGate.CanMailNotify)
        Check("版 履歴グラフは有料版のみ", Not EditionGate.CanHistoryGraph)
    End Sub

    Private Sub TestSecretMask()
        CheckEqual("マスク 未設定", "(未設定)", SecretMask.MaskSecret(""))
        CheckEqual("マスク 短い秘密", "****", SecretMask.MaskSecret("abc"))
        CheckEqual("マスク 末尾4文字", "****wxyz", SecretMask.MaskSecret("abcdefghwxyz"))
        CheckEqual("マスク URLはホストのみ", "https://discord.com/****",
                   SecretMask.MaskUrl("https://discord.com/api/webhooks/1234567890/sample-token"))
        Check("マスク URLにトークンが残らない",
              Not SecretMask.MaskUrl(
                  "https://discord.com/api/webhooks/1234567890/sample-token").
                  Contains("sample-token"))
        Dim masked = SecretMask.MaskText("送信失敗: token=sample-secret-value です",
                                         "sample-secret-value")
        Check("マスク 本文中の秘密を置換",
              Not masked.Contains("sample-secret-value") AndAlso masked.Contains("****"))
    End Sub

    ' ---------- サンプル生成(架空) ----------

    Private Sub TestSamples(outputDir As String)
        Dim sampleSettings As New AppSettings With {.CheckIntervalMinutes = 60}
        sampleSettings.Targets.Add(New WatchTarget With {
            .Name = "外付けHDDバックアップ", .Path = "D:\BackupSample",
            .StaleDays = 3, .MinFreePercent = 10.0, .Enabled = True})
        Dim samplePath = Path.Combine(outputDir, "sample-settings.json")
        SettingsStore.SaveSettings(samplePath, sampleSettings)
        Check("サンプル 設定JSON生成", File.Exists(samplePath))

        Dim now As New DateTime(2026, 12, 15, 12, 0, 0)
        Dim staleTarget = MakeTarget()
        Dim staleResult As New CheckResult With {
            .Target = staleTarget, .CheckedAt = now, .Exists = True,
            .LastUpdate = now.AddDays(-5), .AgeDays = 5.0,
            .TotalBytes = 1000000000000L, .FreeBytes = 50000000000L,
            .FreePercent = 5.0}
        staleResult.Alerts = BackupChecker.EvaluateAlerts(
            staleTarget, True, staleResult.LastUpdate, now, staleResult.FreePercent)
        Dim reportPath = Path.Combine(outputDir, "sample-check-report.txt")
        File.WriteAllText(reportPath, BackupChecker.BuildReport({staleResult}),
                          New UTF8Encoding(False))
        Check("サンプル レポート生成", File.Exists(reportPath) AndAlso
              staleResult.Alerts.Count = 2)
    End Sub

End Module
