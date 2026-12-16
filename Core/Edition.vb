' 無料版/有料版の出し分け(無料版ビルド)。
' 無料版: 監視先1か所、最終更新日時と空き容量の確認、
' 「○日間更新なし」「空き○%未満」のトレイ/バルーン通知、常駐。
' 有料版(BOOTHで販売予定): 監視先無制限、Discord Webhook通知、
' メール通知(SMTP)、容量推移の履歴記録とグラフ表示。
' 有料版の実装はこのリポジトリには含まれず、無料版では案内表示のみ行う。
' 版はビルドで固定され、実行時の切替はない。

Public Enum Edition
    Free = 0
    Pro = 1
End Enum

Public Module EditionGate

    Public ReadOnly Property Current As Edition
        Get
            Return Edition.Free
        End Get
    End Property

    Public ReadOnly Property IsPro As Boolean
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property DisplayName As String
        Get
            Return "無料版"
        End Get
    End Property

    ''' <summary>監視先の上限。0以下は無制限。</summary>
    Public ReadOnly Property MaxTargets As Integer
        Get
            Return 1
        End Get
    End Property

    ' --- 無料版で使えるもの ---
    Public ReadOnly Property CanTrayNotify As Boolean
        Get
            Return True
        End Get
    End Property

    Public ReadOnly Property CanRunResident As Boolean
        Get
            Return True
        End Get
    End Property

    ' --- 有料版のみ(無料版では案内表示だけ) ---
    Public ReadOnly Property CanDiscordNotify As Boolean
        Get
            Return False
        End Get
    End Property

    ''' <summary>Teams・Slack・DiscordへのWebhook通知(有料版のみ)。</summary>
    Public ReadOnly Property CanWebhookNotify As Boolean
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property CanMailNotify As Boolean
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property CanHistoryGraph As Boolean
        Get
            Return False
        End Get
    End Property

End Module
