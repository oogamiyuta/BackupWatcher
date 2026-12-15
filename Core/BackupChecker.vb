Imports System.Globalization
Imports System.IO
Imports System.Text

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
        Dim alerts As New List(Of AlertItem)()
        If target Is Nothing Then Return alerts
        Dim displayName = If(String.IsNullOrWhiteSpace(target.Name), "(名前なし)", target.Name.Trim())

        If Not exists Then
            alerts.Add(New AlertItem With {
                .TargetId = target.Id, .TargetName = displayName,
                .Kind = AlertKind.Missing,
                .Message = displayName & ": 監視先が見つかりません(" & target.Path & ")"})
            Return alerts
        End If

        If Not lastUpdate.HasValue Then
            alerts.Add(New AlertItem With {
                .TargetId = target.Id, .TargetName = displayName,
                .Kind = AlertKind.NoFiles,
                .Message = displayName & ": ファイルが見つかりません(更新なし)"})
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

    ''' <summary>監視先1件を確認する。</summary>
    Public Function Check(target As WatchTarget, now As DateTime) As CheckResult
        Dim result As New CheckResult With {.Target = target, .CheckedAt = now}
        If target Is Nothing Then
            result.ErrorMessage = "監視先が指定されていません"
            Return result
        End If
        Try
            result.Exists = File.Exists(target.Path) OrElse Directory.Exists(target.Path)
            If result.Exists Then
                result.LastUpdate = FindLatestUpdate(target.Path)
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
                                           result.LastUpdate, now, result.FreePercent)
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
