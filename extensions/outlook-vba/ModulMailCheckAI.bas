Attribute VB_Name = "ModulMailCheckAI"
' ===================================================================
'  MailCheckAI – Outlook-VBA-Modul (Office 2019 / klassisches Outlook)
'  Version 2 – robuster für das Hauptfenster (Explorer-Selektion)
'
'  Prüft die aktuell geöffnete E-Mail – oder alle markierten Mails im
'  Hauptfenster – indem sie als .msg gespeichert und an die
'  MailCheckAI-App übergeben wird.
'
'  Einrichtung:
'    1. Outlook öffnen, Alt+F11 (VBA-Editor)
'    2. Altes Modul löschen oder ersetzen: Einfügen -> Modul,
'       diesen Inhalt einfügen
'    3. APP_PFAD bei Bedarf anpassen
'    4. Makro "PruefeMails" auf die Symbolleiste für den Schnellzugriff legen
'
'  Fehler: Statt still zu scheitern, zeigt das Makro jetzt eine MsgBox
'  mit Err.Number/Err.Description – bitte bei Fehlern exakt notieren.
' ===================================================================
Option Explicit

' Pfad zur installierten App (Installer-Standard). Abweichenden Pfad anpassen:
Private Const APP_PFAD As String = "C:\Program Files\MailCheckAI\MailCheckAI.exe"

' Prüft die offene Mail oder alle markierten Mails (max. 10).
Public Sub PruefeMails()
    On Error GoTo Catch

    Dim insp As Object
    Dim expl As Object
    Dim sel As Object
    Dim item As Object
    Dim paths(1 To 10) As String
    Dim n As Long
    Dim i As Long
    Dim tmp As String
    Dim args As String
    Dim rc As Long

    ' ---------- 1) Offenes Mailfenster (Inspector) hat Vorrang ----------
    On Error Resume Next
    Set insp = Application.ActiveInspector
    On Error GoTo Catch

    If Not insp Is Nothing Then
        If Not insp.CurrentItem Is Nothing Then
            If insp.CurrentItem.Class = 43 Then  ' olMail
                tmp = SaveAsMsg(insp.CurrentItem)
                If Len(tmp) > 0 Then
                    n = 1
                    paths(1) = tmp
                End If
            End If
        End If
    End If

    ' ---------- 2) Hauptfenster: markierte Mails (max. 10) ----------
    If n = 0 Then
        Set expl = Application.ActiveExplorer
        If expl Is Nothing Then
            MsgBox "Kein Outlook-Fenster (Inspector oder Explorer) gefunden.", _
                   vbExclamation, "MailCheckAI"
            Exit Sub
        End If

        Set sel = expl.Selection
        If sel Is Nothing Then
            MsgBox "Selection ist Nothing (interner Fehler).", vbExclamation, "MailCheckAI"
            Exit Sub
        End If
        If sel.Count = 0 Then
            MsgBox "Keine Mail markiert." & vbCrLf & _
                   "Bitte im Hauptfenster eine oder mehrere Mails auswählen" & vbCrLf & _
                   "(für mehrere: Strg+Klick), dann Makro erneut starten.", _
                   vbExclamation, "MailCheckAI"
            Exit Sub
        End If

        For i = 1 To sel.Count
            If i > 10 Then Exit For
            Set item = sel(i)
            If Not item Is Nothing Then
                If item.Class = 43 Then  ' olMail
                    tmp = SaveAsMsg(item)
                    If Len(tmp) > 0 Then
                        n = n + 1
                        paths(n) = tmp
                    End If
                End If
            End If
        Next i

        If n = 0 Then
            MsgBox "Die Auswahl enthält keine E-Mails." & vbCrLf & _
                   "Erste Markierung: Class=" & item.Class & " (erwartet 43 = olMail).", _
                   vbExclamation, "MailCheckAI"
            Exit Sub
        End If
    End If

    ' ---------- App starten / über Pipe erreichen ----------
    For i = 1 To n
        args = args & " """ & paths(i) & """"
    Next i

    Dim sh As Object
    Set sh = CreateObject("WScript.Shell")
    rc = sh.Run("""" & APP_PFAD & """ " & args, 1, False)
    If rc <> 0 Then
        MsgBox "MailCheckAI wurde nicht gestartet (Code " & rc & ")." & vbCrLf & _
               "Pfad in APP_PFAD prüfen: " & APP_PFAD, vbCritical, "MailCheckAI"
    End If
    Exit Sub

Catch:
    MsgBox "Fehler " & Err.Number & " in PruefeMails:" & vbCrLf & Err.Description, _
           vbCritical, "MailCheckAI"
End Sub

' Speichert ein MailItem als .msg in %TEMP% und gibt den Pfad zurück.
Private Function SaveAsMsg(ByVal item As Object) As String
    Dim p As String
    On Error GoTo Fail
    p = Environ$("TEMP") & "\MailCheckAI_" & _
        Format(Now, "yyyymmdd_hhnnss") & "_" & CLng(Timer * 100) & ".msg"
    item.SaveAs p, 3  ' olMSG
    SaveAsMsg = p
    Exit Function
Fail:
    SaveAsMsg = ""
    Debug.Print "SaveAsMsg fehlgeschlagen: " & Err.Number & " " & Err.Description
End Function