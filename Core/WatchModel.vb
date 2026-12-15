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

    Public Function Clone() As WatchTarget
        Return New WatchTarget With {
            .Id = Id, .Name = Name, .Path = Path,
            .StaleDays = StaleDays, .MinFreePercent = MinFreePercent,
            .Enabled = Enabled}
    End Function
End Class

Public Enum AlertKind
    Missing = 0
    NoFiles = 1
    Stale = 2
    LowSpace = 3
End Enum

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

    Public ReadOnly Property IsOk As Boolean
        Get
            Return Alerts.Count = 0 AndAlso String.IsNullOrEmpty(ErrorMessage)
        End Get
    End Property

    Public ReadOnly Property StatusText As String
        Get
            If Not String.IsNullOrEmpty(ErrorMessage) Then Return "エラー"
            If Alerts.Count = 0 Then Return "正常"
            Return "要確認(" & Alerts.Count.ToString() & "件)"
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
