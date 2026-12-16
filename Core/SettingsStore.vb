Imports System.IO
Imports System.Text
Imports System.Text.Json

''' <summary>アプリ設定(監視先・確認間隔・常駐・通知)。無料版/有料版で共通。</summary>
Public Class AppSettings
    Public Property Targets As New List(Of WatchTarget)()
    ''' <summary>自動確認の間隔(分)。</summary>
    Public Property CheckIntervalMinutes As Integer = 60
    ''' <summary>起動時にトレイへ最小化する。</summary>
    Public Property StartMinimized As Boolean = False
    ''' <summary>ウィンドウを閉じたらトレイへ常駐する(終了しない)。</summary>
    Public Property CloseToTray As Boolean = True
    ''' <summary>異常時にトレイ/バルーン通知する。</summary>
    Public Property NotifyOnAlert As Boolean = True
End Class

''' <summary>設定の読み書き(%AppData%\BackupWatcher)。</summary>
Public Module SettingsStore

    Public ReadOnly JsonOptions As New JsonSerializerOptions With {
        .WriteIndented = True,
        .Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping}

    Public Function SettingsDirectory() As String
        Return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "BackupWatcher")
    End Function

    Public Function DefaultSettingsPath() As String
        Return Path.Combine(SettingsDirectory(), "settings.json")
    End Function

    Public Function LoadSettings(path As String) As AppSettings
        Try
            If File.Exists(path) Then
                Dim loaded = JsonSerializer.Deserialize(Of AppSettings)(
                    File.ReadAllText(path, Encoding.UTF8), JsonOptions)
                If loaded IsNot Nothing Then
                    If loaded.Targets Is Nothing Then loaded.Targets = New List(Of WatchTarget)()
                    Return loaded
                End If
            End If
        Catch
            ' 壊れた設定は既定に戻す
        End Try
        Return New AppSettings()
    End Function

    Public Sub SaveSettings(path As String, settings As AppSettings)
        SaveJson(path, settings)
    End Sub

    Public Sub SaveJson(Of T)(path As String, value As T)
        Directory.CreateDirectory(IO.Path.GetDirectoryName(IO.Path.GetFullPath(path)))
        File.WriteAllText(path, JsonSerializer.Serialize(value, JsonOptions),
                          New UTF8Encoding(False))
    End Sub

    ''' <summary>監視先の入力検証。問題なければ空文字、あれば理由を返す。</summary>
    Public Function ValidateTarget(target As WatchTarget) As String
        If target Is Nothing Then Return "監視先が指定されていません"
        If String.IsNullOrWhiteSpace(target.Name) Then Return "名前を入力してください"
        If String.IsNullOrWhiteSpace(target.Path) Then Return "パスを入力してください"
        If target.StaleDays < 0 OrElse target.StaleDays > 3650 Then
            Return "更新なし日数は0〜3650で入力してください(0で無効)"
        End If
        If target.MinFreePercent < 0 OrElse target.MinFreePercent > 100 Then
            Return "空き容量しきい値は0〜100%で入力してください(0で無効)"
        End If
        If target.ScheduleDays IsNot Nothing Then
            For Each dayOfWeek In target.ScheduleDays
                If dayOfWeek < 0 OrElse dayOfWeek > 6 Then
                    Return "実行予定曜日が正しくありません"
                End If
            Next
            If target.ScheduleDays.Count > 0 Then
                Dim hour As Integer, minute As Integer
                If Not BackupChecker.TryParseScheduleTime(
                        target.ScheduleTime, hour, minute) Then
                    Return "実行予定時刻はHH:mm形式で入力してください"
                End If
                If target.ScheduleGraceHours < 0 OrElse target.ScheduleGraceHours > 168 Then
                    Return "許容遅延は0〜168時間で入力してください"
                End If
            End If
        End If
        If target.UnreachableRetryCount < 0 OrElse target.UnreachableRetryCount > 10 Then
            Return "到達不可時の再試行回数は0〜10で入力してください"
        End If
        If target.UnreachableRetryIntervalMinutes < 0 OrElse
           target.UnreachableRetryIntervalMinutes > 60 Then
            Return "到達不可時の再試行間隔は0〜60分で入力してください"
        End If
        If target.MinLatestSizeBytes < 0 Then
            Return "最小サイズは0以上で入力してください(0で無効)"
        End If
        If target.ShrinkThresholdPercent < 0 OrElse target.ShrinkThresholdPercent > 100 Then
            Return "サイズ急減しきい値は0〜100%で入力してください(0で無効)"
        End If
        Return ""
    End Function

    ''' <summary>あと1件追加できるか(版の上限)。maxTargetsが0以下なら無制限。</summary>
    Public Function CanAddTarget(currentCount As Integer, maxTargets As Integer) As Boolean
        If maxTargets <= 0 Then Return True
        Return currentCount < maxTargets
    End Function

    ''' <summary>
    ''' 版の上限を超えた監視先を取り除く(有料版の設定を無料版で開いた場合など)。
    ''' 取り除いた件数を返す。maxTargetsが0以下なら無制限で何もしない。
    ''' </summary>
    Public Function TrimTargets(settings As AppSettings, maxTargets As Integer) As Integer
        If settings Is Nothing OrElse settings.Targets Is Nothing Then Return 0
        If maxTargets <= 0 Then Return 0
        If settings.Targets.Count <= maxTargets Then Return 0
        Dim removed = settings.Targets.Count - maxTargets
        settings.Targets.RemoveRange(maxTargets, removed)
        Return removed
    End Function

End Module
