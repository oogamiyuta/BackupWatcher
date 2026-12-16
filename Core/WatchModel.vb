' 監視先と確認結果のモデル。無料版/有料版で共通。

''' <summary>バックアップ監視先1件。</summary>
Public Class WatchTarget
    Public Property Id As String = Guid.NewGuid().ToString("N")
    Public Property Name As String = ""
    ''' <summary>監視するフォルダまたはファイルのパス。</summary>
    Public Property Path As String = ""
    ''' <summary>この日数以上更新がなければ通知する。0以下で無効。</summary>
    Public Property StaleDays As Integer = 3
    ''' <summary>空き容量がこの%未満なら通知する。0以下で無効。</summary>
    Public Property MinFreePercent As Double = 10.0
    Public Property Enabled As Boolean = True
    ''' <summary>実行予定曜日(0=日曜〜6=土曜)。空なら従来のStaleDays判定。</summary>
    Public Property ScheduleDays As New List(Of Integer)()
    ''' <summary>実行予定時刻(HH:mm)。ScheduleDaysが空なら未使用。</summary>
    Public Property ScheduleTime As String = "22:00"
    ''' <summary>予定時刻からの許容遅延(時間)。この時間を過ぎても予定分の
    ''' バックアップがなければ鮮度超過とする。</summary>
    Public Property ScheduleGraceHours As Double = 12.0
    ''' <summary>到達不可時に再試行する回数(0で再試行なし)。</summary>
    Public Property UnreachableRetryCount As Integer = 3
    ''' <summary>到達不可時の再試行間隔(分)。</summary>
    Public Property UnreachableRetryIntervalMinutes As Integer = 2
    ''' <summary>最新ファイルの最小サイズ(バイト)。0以下で無効。0バイトは常時異常。</summary>
    Public Property MinLatestSizeBytes As Long = 0
    ''' <summary>最新が前回ファイルのこの%未満ならサイズ急減。0以下で無効。</summary>
    Public Property ShrinkThresholdPercent As Double = 50.0
    ''' <summary>最新がZIPの場合に開けるか・エントリ数を確認する。</summary>
    Public Property CheckZipIntegrity As Boolean = True

    Public Function Clone() As WatchTarget
        Return New WatchTarget With {
            .Id = Id, .Name = Name, .Path = Path,
            .StaleDays = StaleDays, .MinFreePercent = MinFreePercent,
            .Enabled = Enabled,
            .ScheduleDays = If(ScheduleDays Is Nothing, New List(Of Integer)(),
                               New List(Of Integer)(ScheduleDays)),
            .ScheduleTime = ScheduleTime,
            .ScheduleGraceHours = ScheduleGraceHours,
            .UnreachableRetryCount = UnreachableRetryCount,
            .UnreachableRetryIntervalMinutes = UnreachableRetryIntervalMinutes,
            .MinLatestSizeBytes = MinLatestSizeBytes,
            .ShrinkThresholdPercent = ShrinkThresholdPercent,
            .CheckZipIntegrity = CheckZipIntegrity}
    End Function
End Class

Public Enum AlertKind
    Missing = 0
    NoFiles = 1
    Stale = 2
    LowSpace = 3
    ''' <summary>NAS・ドライブ未接続などで監視先へ到達できない(鮮度超過とは別)。</summary>
    Unreachable = 4
    ZeroByte = 5
    TooSmall = 6
    SizeShrunk = 7
    CorruptArchive = 8
    ''' <summary>空き容量の枯渇予測(有料版が生成する)。</summary>
    SpaceForecast = 9
End Enum

''' <summary>確認結果の分類。正常・鮮度超過・容量不足・到達不可などを区別する。</summary>
Public Enum CheckStatusKind
    Ok = 0
    Stale = 1
    LowSpace = 2
    Unreachable = 3
    Missing = 4
    NoFiles = 5
    Integrity = 6
    [Error] = 7
End Enum

''' <summary>配下で見つけたファイル1件の情報(最新・前回の比較用)。</summary>
Public Class LatestFileInfo
    Public Property Path As String = ""
    Public Property LastWriteTime As DateTime
    Public Property SizeBytes As Long
End Class

''' <summary>通知対象の異常1件。</summary>
Public Class AlertItem
    Public Property TargetId As String = ""
    Public Property TargetName As String = ""
    Public Property Kind As AlertKind
    Public Property Message As String = ""
End Class

''' <summary>監視先1件の確認結果。</summary>
Public Class CheckResult
    Public Property Target As WatchTarget
    Public Property CheckedAt As DateTime
    Public Property Exists As Boolean
    ''' <summary>配下で最も新しいファイルの更新日時。なければNothing。</summary>
    Public Property LastUpdate As DateTime?
    ''' <summary>最終更新からの経過日数。</summary>
    Public Property AgeDays As Double?
    Public Property TotalBytes As Long?
    Public Property FreeBytes As Long?
    ''' <summary>空き容量の割合(%)。</summary>
    Public Property FreePercent As Double?
    Public Property Alerts As New List(Of AlertItem)()
    Public Property ErrorMessage As String = ""
    ''' <summary>最新ファイルのサイズ(バイト)。なければNothing。</summary>
    Public Property LatestFileSizeBytes As Long?
    ''' <summary>2番目に新しいファイルのサイズ(バイト)。なければNothing。</summary>
    Public Property PreviousFileSizeBytes As Long?
    ''' <summary>到達不可で再試行した回数。</summary>
    Public Property RetryAttempts As Integer = 0

    ''' <summary>結果の分類。到達不可・鮮度超過・容量不足・実体異常を区別する。</summary>
    Public ReadOnly Property StatusKind As CheckStatusKind
        Get
            If Not String.IsNullOrEmpty(ErrorMessage) Then Return CheckStatusKind.Error
            If Alerts.Any(Function(a) a.Kind = AlertKind.Unreachable) Then
                Return CheckStatusKind.Unreachable
            End If
            If Alerts.Any(Function(a) a.Kind = AlertKind.Missing) Then
                Return CheckStatusKind.Missing
            End If
            If Alerts.Any(Function(a) a.Kind = AlertKind.ZeroByte OrElse
                                      a.Kind = AlertKind.TooSmall OrElse
                                      a.Kind = AlertKind.SizeShrunk OrElse
                                      a.Kind = AlertKind.CorruptArchive) Then
                Return CheckStatusKind.Integrity
            End If
            If Alerts.Any(Function(a) a.Kind = AlertKind.Stale) Then
                Return CheckStatusKind.Stale
            End If
            If Alerts.Any(Function(a) a.Kind = AlertKind.NoFiles) Then
                Return CheckStatusKind.NoFiles
            End If
            If Alerts.Any(Function(a) a.Kind = AlertKind.LowSpace OrElse
                                      a.Kind = AlertKind.SpaceForecast) Then
                Return CheckStatusKind.LowSpace
            End If
            Return CheckStatusKind.Ok
        End Get
    End Property

    Public ReadOnly Property IsOk As Boolean
        Get
            Return Alerts.Count = 0 AndAlso String.IsNullOrEmpty(ErrorMessage)
        End Get
    End Property

    Public ReadOnly Property StatusText As String
        Get
            Select Case StatusKind
                Case CheckStatusKind.Error : Return "エラー"
                Case CheckStatusKind.Unreachable : Return "到達不可"
                Case CheckStatusKind.Missing : Return "見つかりません"
                Case CheckStatusKind.Integrity : Return "実体異常"
                Case CheckStatusKind.Stale : Return "鮮度超過"
                Case CheckStatusKind.NoFiles : Return "ファイルなし"
                Case CheckStatusKind.LowSpace : Return "容量不足"
                Case Else : Return "正常"
            End Select
        End Get
    End Property
End Class

''' <summary>ドライブ容量情報。</summary>
Public Class DriveSpaceInfo
    Public Property TotalBytes As Long
    Public Property FreeBytes As Long

    Public ReadOnly Property FreePercent As Double
        Get
            If TotalBytes <= 0 Then Return 0.0
            Return FreeBytes * 100.0 / TotalBytes
        End Get
    End Property
End Class
