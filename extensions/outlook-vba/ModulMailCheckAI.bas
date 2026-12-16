Attribute VB_Name = "ModulMailCheckAI"
' ===================================================================
'  MailCheckAI – Outlook-VBA-Modul (Office 2019 / klassisches Outlook)
'
'  Prüft die aktuell geöffnete E-Mail – oder alle markierten Mails im
'  Posteingang – indem sie als .msg gespeichert und an die
'  MailCheckAI-App übergeben wird (Drag & Drop-Ersatz bzw. Vollintegration).
'
'  Einrichtung:
'    1. Outlook 2019 öffnen, Alt+F11 (VBA-Editor)
'    2. Einfügen -> Modul, diesen Inhalt einfügen
'    3. APP_PFAD bei Bedarf anpassen
'    4. Makro "PruefeMails" auf die Symbolleiste für den Schnellzugriff legen
'       (Datei -> Optionen -> Symbolleiste für den Schnellzugriff ->
'        Befehle auswählen: "Makros" -> PruefeMails hinzufügen)
'
'  Hinweis: Wird die App bereits ausgeführt, nimmt sie die Mails über die
'  Named Pipe entgegen (Single-Instance) – kein zweites Fenster.
' ===================================================================
Option Explicit

' Pfad zur installierten App (Installer-Standard). Abweichenden Pfad anpassen:
Private Const APP_PFAD As String = "C:\Program Files\MailCheckAI\MailCheckAI.exe"

' Prüft die offene Mail oder alle markierten Mails (max. 10).
Public Sub PruefeMails()
    Dim olApp As Object
    Dim insp As Object
    Dim sel As Object
    Dim item As Object
    Dim tmpPath As String
    Dim args As String
    Dim i As Long
    Dim paths(1 To 10) As String
    Dim n As Long

    On Error Resume Next
    Set olApp = GetObject(, "Outlook.Application")
    If olApp Is Nothing Then Set olApp = CreateObject("Outlook.Application")
    On Error GoTo 0

    args = ""
    n = 0

    ' 1) Offenes Inspektor-Fenster hat Vorrang
    Set insp = Nothing
    On Error Resume Next
    Set insp = olApp.ActiveInspector
    On Error GoTo 0
    If Not insp Is Nothing Then
        If TypeOf insp.CurrentItem Is Object Then
            Set item = insp.CurrentItem
            If item.Class = 43 Then ' olMail
                paths(1) = SaveAsMsg(item)
                If Len(paths(1)) > 0 Then n = 1
            End If
        End If
    End If

    ' 2) Sonst: markierte Mails (max. 10)
    If n = 0 Then
        Set sel = olApp.ActiveExplorer.Selection
        For i = 1 To sel.Count
            If i > 10 Then Exit For
            Set item = sel(i)
            If item.Class = 43 Then
                tmpPath = SaveAsMsg(item)
                If Len(tmpPath) > 0 Then
                    n = n + 1
                    paths(n) = tmpPath
                End If
            End If
        Next i
    End If

    If n = 0 Then
        MsgBox "Keine Mail zum Prüfen gefunden." & vbCrLf & _
               "Bitte eine E-Mail öffnen oder im Posteingang markieren.", _
               vbExclamation, "MailCheckAI"
        Exit Sub
    End If

    For i = 1 To n
        args = args & " """ & paths(i) & """"
    Next i

    Dim sh As Object
    Set sh = CreateObject("WScript.Shell")
    Dim rc As Long
    rc = sh.Run("""" & APP_PFAD & """ " & args, 1, False)
    If rc <> 0 Then
        MsgBox "MailCheckAI wurde nicht gestartet (Code " & rc & ")." & vbCrLf & _
               "Pfad in ModulMailCheckAI (APP_PFAD) prüfen." & vbCrLf & _
               "Gesucht: " & APP_PFAD, vbCritical, "MailCheckAI"
    End If
End Sub

' Speichert ein MailItem als .msg in %TEMP% und gibt den Pfad zurück.
Private Function SaveAsMsg(ByVal item As Object) As String
    Dim p As String
    p = Environ$("TEMP") & "\MailCheckAI_" & _
        Format(Now, "yyyymmdd_hhnnss") & "_" & CLng(Timer * 100) & ".msg"
    On Error Resume Next
    item.SaveAs p, 3 ' olMSG
    If Err.Number <> 0 Then
        SaveAsMsg = ""
        Err.Clear
    Else
        SaveAsMsg = p
    End If
    On Error GoTo 0
End Function