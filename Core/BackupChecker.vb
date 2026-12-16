Imports System.Globalization
Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports System.Threading

''' <summary>
''' バックアップ鮮度・容量の確認ロジック。UIから分離し、selftestで検証する。
''' </summary>
Public Module BackupChecker

    ''' <summary>配下を走査するファイル数の上限(巨大フォルダ対策)。</summary>
    Public Const MaxScanFiles As Integer = 200000

    ''' <summary>
    ''' 異常判定(純粋関数)。境界: 経過日数がStaleDays以上で「更新なし」、
    ''' 空き%がMinFreePercent未満で「空き不足」。しきい値0以下はその判定を無効化。
    ''' </summary>
    Public Function EvaluateAlerts(target As WatchTarget, exists As Boolean,
                                   lastUpdate As DateTime?, now As DateTime,
                                   freePercent As Double?) As List(Of AlertItem)
        Return EvaluateAlerts(target, exists, lastUpdate, now, freePercent,
                              rootReachable:=True, latestFile:=Nothing,
                              previousFile:=Nothing, zipProblem:="")
    End Function

    ''' <summary>
    ''' 異常判定(拡張)。rootReachable=Falseなら鮮度超過ではなく「到達不可」として
    ''' 区別し、最新ファイルの実体異常(0バイト・最小サイズ・急減・ZIP破損)も判定する。
    ''' 実行予定曜日が設定されていれば、単純な経過日数ではなく
    ''' 直近の予定時刻+許容遅延を基準に鮮度を判定する(週末の誤報防止)。
    ''' </summary>
    Public Function EvaluateAlerts(target As WatchTarget, exists As Boolean,
                                   lastUpdate As DateTime?, now As DateTime,
                                   freePercent As Double?,
                                   rootReachable As Boolean,
                                   latestFile As LatestFileInfo,
                                   previousFile As LatestFileInfo,
                                   zipProblem As String) As List(Of AlertItem)
        Dim alerts As New List(Of AlertItem)()
        If target Is Nothing Then Return alerts
        Dim displayName = If(String.IsNullOrWhiteSpace(target.Name), "(名前なし)", target.Name.Trim())

        If Not exists Then
            If Not rootReachable Then
                alerts.Add(New AlertItem With {
                    .TargetId = target.Id, .TargetName = displayName,
                    .Kind = AlertKind.Unreachable,
                    .Message = displayName &
                        ": 監視先へ到達できません(NAS・ドライブ未接続の可能性があります)"})
            Else
                alerts.Add(New AlertItem With {
                    .TargetId = target.Id, .TargetName = displayName,
                    .Kind = AlertKind.Missing,
                    .Message = displayName & ": 監視先が見つかりません(" & target.Path & ")"})
            End If
            Return alerts
        End If

        If Not lastUpdate.HasValue Then
            alerts.Add(New AlertItem With {
                .TargetId = target.Id, .TargetName = displayName,
                .Kind = AlertKind.NoFiles,
                .Message = displayName & ": ファイルが見つかりません(更新なし)"})
        ElseIf HasSchedule(target) Then
            Dim expected = LatestExpectedRun(target, now)
            If expected.HasValue AndAlso
               now > expected.Value.AddHours(Math.Max(0.0, target.ScheduleGraceHours)) AndAlso
               lastUpdate.Value < expected.Value.AddHours(-ScheduleEarlyWindowHours) Then
                alerts.Add(New AlertItem With {
                    .TargetId = target.Id, .TargetName = displayName,
                    .Kind = AlertKind.Stale,
                    .Message = displayName & ": 予定(" &
                        expected.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) &
                        ")分のバックアップがありません(最終更新 " &
                        lastUpdate.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) & ")"})
            End If
        ElseIf target.StaleDays > 0 Then
            Dim ageDays = (now - lastUpdate.Value).TotalDays
            If ageDays >= target.StaleDays Then
                alerts.Add(New AlertItem With {
                    .TargetId = target.Id, .TargetName = displayName,
                    .Kind = AlertKind.Stale,
                    .Message = displayName & ": " &
                        Math.Floor(ageDays).ToString(CultureInfo.InvariantCulture) &
                        "日間更新なし(最終更新 " &
                        lastUpdate.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) & ")"})
            End If
        End If

        ' --- 最新ファイルの実体異常(鮮度が新しくても見逃さない) ---
        If latestFile IsNot Nothing Then
            If latestFile.SizeBytes <= 0 Then
                alerts.Add(New AlertItem With {
                    .TargetId = target.Id, .TargetName = displayName,
                    .Kind = AlertKind.ZeroByte,
                    .Message = displayName & ": 最新バックアップが0バイトです(" &
                        IO.Path.GetFileName(latestFile.Path) & ")"})
            ElseIf target.MinLatestSizeBytes > 0 AndAlso
                   latestFile.SizeBytes < target.MinLatestSizeBytes Then
                alerts.Add(New AlertItem With {
                    .TargetId = target.Id, .TargetName = displayName,
                    .Kind = AlertKind.TooSmall,
                    .Message = displayName & ": 最新バックアップが小さすぎます(" &
                        FormatBytes(latestFile.SizeBytes) & " < 最小 " &
                        FormatBytes(target.MinLatestSizeBytes) & ")"})
            End If
            If latestFile.SizeBytes > 0 AndAlso previousFile IsNot Nothing AndAlso
               previousFile.SizeBytes > 0 AndAlso target.ShrinkThresholdPercent > 0 Then
                Dim ratioPercent = latestFile.SizeBytes * 100.0 / previousFile.SizeBytes
                If ratioPercent < target.ShrinkThresholdPercent Then
                    alerts.Add(New AlertItem With {
                        .TargetId = target.Id, .TargetName = displayName,
                        .Kind = AlertKind.SizeShrunk,
                        .Message = displayName & ": 最新バックアップのサイズが急減しています(" &
                            FormatBytes(previousFile.SizeBytes) & " -> " &
                            FormatBytes(latestFile.SizeBytes) & "、前回の" &
                            FormatPercent(ratioPercent) & ")"})
                End If
            End If
            If Not String.IsNullOrEmpty(zipProblem) Then
                alerts.Add(New AlertItem With {
                    .TargetId = target.Id, .TargetName = displayName,
                    .Kind = AlertKind.CorruptArchive,
                    .Message = displayName & ": 最新バックアップ(ZIP)が壊れている可能性があります(" &
                        zipProblem & ")"})
            End If
        End If

        If target.MinFreePercent > 0 AndAlso freePercent.HasValue AndAlso
           freePercent.Value < target.MinFreePercent Then
            alerts.Add(New AlertItem With {
                .TargetId = target.Id, .TargetName = displayName,
                .Kind = AlertKind.LowSpace,
                .Message = displayName & ": 空き容量が" &
                    FormatPercent(target.MinFreePercent) & "未満です(現在 " &
                    FormatPercent(freePercent.Value) & ")"})
        End If

        Return alerts
    End Function

    ''' <summary>予定時刻より少し早く始まったバックアップも予定分として認める幅(時間)。</summary>
    Public Const ScheduleEarlyWindowHours As Double = 2.0

    ''' <summary>実行予定曜日が設定されているか。</summary>
    Public Function HasSchedule(target As WatchTarget) As Boolean
        Return target IsNot Nothing AndAlso target.ScheduleDays IsNot Nothing AndAlso
               target.ScheduleDays.Any(Function(d) d >= 0 AndAlso d <= 6)
    End Function

    ''' <summary>予定時刻文字列(HH:mm)を解析する。不正ならFalse。</summary>
    Public Function TryParseScheduleTime(text As String, ByRef hour As Integer,
                                         ByRef minute As Integer) As Boolean
        hour = 0 : minute = 0
        If String.IsNullOrWhiteSpace(text) Then Return False
        Dim parts = text.Trim().Split(":"c)
        If parts.Length <> 2 Then Return False
        If Not Integer.TryParse(parts(0), NumberStyles.None,
                                CultureInfo.InvariantCulture, hour) Then Return False
        If Not Integer.TryParse(parts(1), NumberStyles.None,
                                CultureInfo.InvariantCulture, minute) Then Return False
        Return hour >= 0 AndAlso hour <= 23 AndAlso minute >= 0 AndAlso minute <= 59
    End Function

    ''' <summary>
    ''' now以前で直近の実行予定時刻。予定曜日がなければNothing。
    ''' 例: 月〜金22:00設定で月曜朝なら、金曜22:00が直近の予定になる。
    ''' </summary>
    Public Function LatestExpectedRun(target As WatchTarget, now As DateTime) As DateTime?
        If Not HasSchedule(target) Then Return Nothing
        Dim hour As Integer, minute As Integer
        If Not TryParseScheduleTime(target.ScheduleTime, hour, minute) Then Return Nothing
        For daysAgo = 0 To 14
            Dim day = now.Date.AddDays(-daysAgo)
            If Not target.ScheduleDays.Contains(CInt(day.DayOfWeek)) Then Continue For
            Dim candidate = day.AddHours(hour).AddMinutes(minute)
            If candidate <= now Then Return candidate
        Next
        Return Nothing
    End Function

    ''' <summary>UNCパス(\\server\share\...)かどうか。</summary>
    Public Function IsUncPath(path As String) As Boolean
        Return Not String.IsNullOrWhiteSpace(path) AndAlso
               path.TrimStart().StartsWith("\\", StringComparison.Ordinal)
    End Function

    ''' <summary>
    ''' 監視先のルート(ドライブ/共有)へ到達できるか。
    ''' ドライブ文字はDriveInfo.IsReady、UNCは共有ルートの存在で判定する。
    ''' 相対パスや通常フォルダは到達可能として扱う(見つからなければMissing)。
    ''' </summary>
    Public Function IsRootReachable(path As String) As Boolean
        Try
            If String.IsNullOrWhiteSpace(path) Then Return False
            Dim trimmed = path.Trim()
            If IsUncPath(trimmed) Then
                Dim root = IO.Path.GetPathRoot(trimmed)
                If String.IsNullOrEmpty(root) Then Return False
                Return Directory.Exists(root)
            End If
            Dim fullRoot = IO.Path.GetPathRoot(IO.Path.GetFullPath(trimmed))
            If String.IsNullOrEmpty(fullRoot) Then Return True
            Dim drive As New DriveInfo(fullRoot)
            Return drive.IsReady
        Catch
            Return False
        End Try
    End Function

    ''' <summary>
    ''' 最新ファイルがZIPの場合の整合性確認。問題なければ空文字、
    ''' 開けない/エントリ0件なら理由を返す。ZIP以外は空文字。
    ''' </summary>
    Public Function CheckZipIntegrity(filePath As String) As String
        Try
            If String.IsNullOrWhiteSpace(filePath) Then Return ""
            If Not String.Equals(IO.Path.GetExtension(filePath), ".zip",
                                 StringComparison.OrdinalIgnoreCase) Then Return ""
            If Not File.Exists(filePath) Then Return ""
            Using stream = File.OpenRead(filePath)
                Using archive As New ZipArchive(stream, ZipArchiveMode.Read)
                    If archive.Entries.Count = 0 Then Return "エントリが0件です"
                End Using
            End Using
            Return ""
        Catch ex As InvalidDataException
            Return "ZIPとして開けません"
        Catch ex As IOException
            ' 書き込み中などで開けない場合は破損と断定しない
            Return ""
        Catch ex As Exception
            Return "ZIPとして開けません"
        End Try
    End Function

    ''' <summary>
    ''' 監視先の最終更新日時。ファイルならその更新日時、フォルダなら
    ''' 配下(サブフォルダ含む)で最も新しいファイルの更新日時。
    ''' 見つからなければNothing。
    ''' </summary>
    Public Function FindLatestUpdate(path As String) As DateTime?
        If String.IsNullOrWhiteSpace(path) Then Return Nothing
        If File.Exists(path) Then
            Return File.GetLastWriteTime(path)
        End If
        If Not Directory.Exists(path) Then Return Nothing

        Dim latest As DateTime? = Nothing
        Dim count As Integer = 0
        Try
            For Each filePath In Directory.EnumerateFiles(
                    path, "*", SearchOption.AllDirectories)
                count += 1
                If count > MaxScanFiles Then Exit For
                Try
                    Dim t = File.GetLastWriteTime(filePath)
                    If Not latest.HasValue OrElse t > latest.Value Then latest = t
                Catch
                    ' 読めないファイルは飛ばす
                End Try
            Next
        Catch
            ' 走査途中のエラーでは、そこまでの結果を返す
        End Try
        Return latest
    End Function

    ''' <summary>
    ''' 最新ファイルと2番目に新しいファイルの情報(サイズ急減の比較用)。
    ''' 見つからなければどちらもNothing。
    ''' </summary>
    Public Sub FindLatestFiles(path As String,
                               ByRef latest As LatestFileInfo,
                               ByRef previous As LatestFileInfo)
        latest = Nothing
        previous = Nothing
        If String.IsNullOrWhiteSpace(path) Then Return
        Dim foundLatest As LatestFileInfo = Nothing
        Dim foundPrevious As LatestFileInfo = Nothing
        Dim consider As Action(Of String) =
            Sub(filePath)
                Try
                    Dim info As New FileInfo(filePath)
                    Dim item As New LatestFileInfo With {
                        .Path = filePath,
                        .LastWriteTime = info.LastWriteTime,
                        .SizeBytes = info.Length}
                    If foundLatest Is Nothing OrElse item.LastWriteTime > foundLatest.LastWriteTime Then
                        foundPrevious = foundLatest
                        foundLatest = item
                    ElseIf foundPrevious Is Nothing OrElse
                           item.LastWriteTime > foundPrevious.LastWriteTime Then
                        foundPrevious = item
                    End If
                Catch
                    ' 読めないファイルは飛ばす
                End Try
            End Sub
        If File.Exists(path) Then
            consider(path)
            latest = foundLatest
            previous = foundPrevious
            Return
        End If
        If Not Directory.Exists(path) Then Return
        Dim count As Integer = 0
        Try
            For Each filePath In Directory.EnumerateFiles(
                    path, "*", SearchOption.AllDirectories)
                count += 1
                If count > MaxScanFiles Then Exit For
                consider(filePath)
            Next
        Catch
            ' 走査途中のエラーでは、そこまでの結果を返す
        End Try
        latest = foundLatest
        previous = foundPrevious
    End Sub

    ''' <summary>監視先が属するドライブ(または共有)の容量。取得できなければNothing。</summary>
    Public Function GetDriveSpace(path As String) As DriveSpaceInfo
        Try
            If String.IsNullOrWhiteSpace(path) Then Return Nothing
            Dim root = IO.Path.GetPathRoot(IO.Path.GetFullPath(path))
            If String.IsNullOrEmpty(root) Then Return Nothing
            Dim drive As New DriveInfo(root)
            If Not drive.IsReady Then Return Nothing
            Return New DriveSpaceInfo With {
                .TotalBytes = drive.TotalSize,
                .FreeBytes = drive.AvailableFreeSpace}
        Catch
            Return Nothing
        End Try
    End Function

    ''' <summary>監視先1件を確認する。到達不可の場合は設定回数だけ再試行してから通知対象にする。</summary>
    Public Function Check(target As WatchTarget, now As DateTime) As CheckResult
        Return Check(target, now, Nothing, Nothing, Nothing)
    End Function

    ''' <summary>
    ''' 確認(差し替え口付き)。existsProbe/rootProbe/sleepActionを渡すと
    ''' selftestで実NAS・実待機なしに再試行を検証できる。
    ''' </summary>
    Public Function Check(target As WatchTarget, now As DateTime,
                          existsProbe As Func(Of String, Boolean),
                          rootProbe As Func(Of String, Boolean),
                          sleepAction As Action(Of TimeSpan)) As CheckResult
        Dim result As New CheckResult With {.Target = target, .CheckedAt = now}
        If target Is Nothing Then
            result.ErrorMessage = "監視先が指定されていません"
            Return result
        End If
        Dim existsOf As Func(Of String, Boolean) = existsProbe
        If existsOf Is Nothing Then
            existsOf = Function(p) File.Exists(p) OrElse Directory.Exists(p)
        End If
        Dim rootOf As Func(Of String, Boolean) = rootProbe
        If rootOf Is Nothing Then rootOf = Function(p) IsRootReachable(p)
        Dim sleep As Action(Of TimeSpan) = sleepAction
        If sleep Is Nothing Then sleep = Sub(span) Thread.Sleep(span)
        Try
            result.Exists = existsOf(target.Path)
            Dim rootReachable = result.Exists OrElse rootOf(target.Path)
            ' 到達不可なら、数分間隔で設定回数だけ再試行してから異常にする
            Dim retryLimit = Math.Max(0, Math.Min(10, target.UnreachableRetryCount))
            While Not result.Exists AndAlso Not rootReachable AndAlso
                  result.RetryAttempts < retryLimit
                Dim intervalMinutes = Math.Max(0, Math.Min(60,
                    target.UnreachableRetryIntervalMinutes))
                If intervalMinutes > 0 Then sleep(TimeSpan.FromMinutes(intervalMinutes))
                result.RetryAttempts += 1
                result.Exists = existsOf(target.Path)
                rootReachable = result.Exists OrElse rootOf(target.Path)
            End While

            Dim latest As LatestFileInfo = Nothing
            Dim previous As LatestFileInfo = Nothing
            Dim zipProblem = ""
            If result.Exists Then
                FindLatestFiles(target.Path, latest, previous)
                If latest IsNot Nothing Then
                    result.LastUpdate = latest.LastWriteTime
                    result.LatestFileSizeBytes = latest.SizeBytes
                    If target.CheckZipIntegrity Then
                        zipProblem = CheckZipIntegrity(latest.Path)
                    End If
                End If
                If previous IsNot Nothing Then
                    result.PreviousFileSizeBytes = previous.SizeBytes
                End If
                Dim space = GetDriveSpace(target.Path)
                If space IsNot Nothing Then
                    result.TotalBytes = space.TotalBytes
                    result.FreeBytes = space.FreeBytes
                    result.FreePercent = space.FreePercent
                End If
            End If
            If result.LastUpdate.HasValue Then
                result.AgeDays = Math.Max(0.0, (now - result.LastUpdate.Value).TotalDays)
            End If
            result.Alerts = EvaluateAlerts(target, result.Exists,
                                           result.LastUpdate, now, result.FreePercent,
                                           rootReachable, latest, previous, zipProblem)
        Catch ex As Exception
            result.ErrorMessage = ex.Message
        End Try
        Return result
    End Function

    ''' <summary>有効な監視先をすべて確認する。</summary>
    Public Function CheckAll(targets As IEnumerable(Of WatchTarget),
                             now As DateTime) As List(Of CheckResult)
        Dim results As New List(Of CheckResult)()
        If targets Is Nothing Then Return results
        For Each target In targets
            If target IsNot Nothing AndAlso target.Enabled Then
                results.Add(Check(target, now))
            End If
        Next
        Return results
    End Function

    ''' <summary>全結果から通知対象だけを集める。</summary>
    Public Function CollectAlerts(results As IEnumerable(Of CheckResult)) As List(Of AlertItem)
        Dim alerts As New List(Of AlertItem)()
        If results Is Nothing Then Return alerts
        For Each result In results
            If result IsNot Nothing Then alerts.AddRange(result.Alerts)
        Next
        Return alerts
    End Function

    ''' <summary>通知本文(1行1件)。</summary>
    Public Function BuildAlertText(alerts As IEnumerable(Of AlertItem)) As String
        Dim sb As New StringBuilder()
        If alerts IsNot Nothing Then
            For Each alert In alerts
                If sb.Length > 0 Then sb.AppendLine()
                sb.Append(alert.Message)
            Next
        End If
        Return sb.ToString()
    End Function

    ''' <summary>確認レポート(テキスト)。</summary>
    Public Function BuildReport(results As IEnumerable(Of CheckResult)) As String
        Dim sb As New StringBuilder()
        sb.AppendLine("バックアップ見守り工房 確認レポート")
        If results IsNot Nothing Then
            For Each result In results
                If result Is Nothing OrElse result.Target Is Nothing Then Continue For
                sb.AppendLine("- " & result.Target.Name & " (" & result.Target.Path & ")")
                sb.AppendLine("  状態: " & result.StatusText)
                sb.AppendLine("  最終更新: " &
                    If(result.LastUpdate.HasValue,
                       result.LastUpdate.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                       "(なし)"))
                sb.AppendLine("  空き容量: " &
                    If(result.FreeBytes.HasValue,
                       FormatBytes(result.FreeBytes.Value) & " / " &
                       FormatBytes(result.TotalBytes.GetValueOrDefault()) &
                       " (" & FormatPercent(result.FreePercent.GetValueOrDefault()) & ")",
                       "(取得できません)"))
                sb.AppendLine("  最新ファイルサイズ: " &
                    If(result.LatestFileSizeBytes.HasValue,
                       FormatBytes(result.LatestFileSizeBytes.Value) &
                       If(result.PreviousFileSizeBytes.HasValue,
                          " (前回 " & FormatBytes(result.PreviousFileSizeBytes.Value) & ")",
                          ""),
                       "(なし)"))
                For Each alert In result.Alerts
                    sb.AppendLine("  ! " & alert.Message)
                Next
                If Not String.IsNullOrEmpty(result.ErrorMessage) Then
                    sb.AppendLine("  エラー: " & result.ErrorMessage)
                End If
            Next
        End If
        Return sb.ToString()
    End Function

    ''' <summary>バイト数を読みやすい単位にする。</summary>
    Public Function FormatBytes(bytes As Long) As String
        If bytes < 0 Then bytes = 0
        Dim units = {"B", "KB", "MB", "GB", "TB", "PB"}
        Dim value As Double = bytes
        Dim i As Integer = 0
        While value >= 1024.0 AndAlso i < units.Length - 1
            value /= 1024.0
            i += 1
        End While
        If i = 0 Then Return bytes.ToString(CultureInfo.InvariantCulture) & " B"
        Return value.ToString("0.0", CultureInfo.InvariantCulture) & " " & units(i)
    End Function

    ''' <summary>割合を「12.3%」形式にする。</summary>
    Public Function FormatPercent(percent As Double) As String
        Return percent.ToString("0.0", CultureInfo.InvariantCulture) & "%"
    End Function

    ''' <summary>経過日数を「約3.2日」形式にする。</summary>
    Public Function FormatAge(ageDays As Double?) As String
        If Not ageDays.HasValue Then Return "-"
        If ageDays.Value < 1.0 Then
            Return "約" & (ageDays.Value * 24.0).ToString("0.0", CultureInfo.InvariantCulture) & "時間"
        End If
        Return "約" & ageDays.Value.ToString("0.0", CultureInfo.InvariantCulture) & "日"
    End Function

End Module
