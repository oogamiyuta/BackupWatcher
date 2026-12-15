Imports System.IO
Imports System.Text

Public Module Diagnostics

    Public Function SaveCrashLog(ex As Exception) As String
        Try
            Dim dir = Path.Combine(SettingsStore.SettingsDirectory(), "logs")
            Directory.CreateDirectory(dir)
            Dim logPath = Path.Combine(dir, $"crash-{DateTime.Now:yyyyMMdd-HHmmss}.log")
            Dim sb As New StringBuilder()
            sb.AppendLine($"日時: {DateTime.Now:yyyy-MM-dd HH:mm:ss}")
            sb.AppendLine($"版: {EditionGate.DisplayName}")
            sb.AppendLine(ex.ToString())
            File.WriteAllText(logPath, sb.ToString(), Encoding.UTF8)
            Return logPath
        Catch
            Return ""
        End Try
    End Function

End Module

''' <summary>
''' 秘密情報(Webhook URL・パスワードなど)をログや画面に出すときのマスク。
''' 平文のままログへ出さないための共通部品。
''' </summary>
Public Module SecretMask

    ''' <summary>秘密文字列を「****末尾4文字」形式にする。</summary>
    Public Function MaskSecret(secret As String) As String
        If String.IsNullOrEmpty(secret) Then Return "(未設定)"
        If secret.Length <= 4 Then Return "****"
        Return "****" & secret.Substring(secret.Length - 4)
    End Function

    ''' <summary>URLはスキームとホストだけ残してパス以降をマスクする。</summary>
    Public Function MaskUrl(url As String) As String
        If String.IsNullOrWhiteSpace(url) Then Return "(未設定)"
        Dim uri As Uri = Nothing
        If Uri.TryCreate(url.Trim(), UriKind.Absolute, uri) Then
            Return uri.Scheme & "://" & uri.Host & "/****"
        End If
        Return MaskSecret(url.Trim())
    End Function

    ''' <summary>本文中に含まれる秘密文字列をすべてマスクへ置き換える。</summary>
    Public Function MaskText(text As String, ParamArray secrets As String()) As String
        If String.IsNullOrEmpty(text) Then Return If(text, "")
        Dim masked = text
        If secrets IsNot Nothing Then
            For Each secret In secrets
                If Not String.IsNullOrEmpty(secret) Then
                    masked = masked.Replace(secret, MaskSecret(secret))
                End If
            Next
        End If
        Return masked
    End Function

End Module
