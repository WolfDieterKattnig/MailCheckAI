# MailCheckAI für Office 2019 / klassisches Outlook

Outlook 365 „Family" (privates Konto, new Outlook) erlaubt kein Sideloaden
benutzerdefinierter Add-ins. **Office 2019 (klassisches Outlook)** ist hier die
zuverlässige Bühne – und zwar auf drei Wegen:

## Weg 1 – Drag & Drop funktioniert hier schon

Klassisches Outlook erlaubt Drag & Drop von Nachrichten auf den Desktop/Explorer
(es entsteht eine `.msg`). Mail **auf das MailCheckAI-Icon** ziehen = fertige
Prüfung. Ohne jede Konfiguration.

## Weg 2 – VBA-Makro (empfohlen, ein Klick in Outlook)

`ModulMailCheckAI.bas` enthält ein Makro, das die **offene** oder die
**markierten** Mails als `.msg` sichert und an die MailCheckAI-App übergibt
(läuft die App schon, nimmt sie die Mails per Named Pipe entgegen).

Einrichtung:

1. Outlook 2019 öffnen → `Alt` + `F11` (VBA-Editor)
2. **Einfügen → Modul** → Inhalt von `ModulMailCheckAI.bas` einfügen
3. Ggf. `APP_PFAD` anpassen (Installationsort der App)
4. Makro auf die **Symbolleiste für den Schnellzugriff** legen:
   Datei → Optionen → Symbolleiste für den Schnellzugriff →
   „Befehle auswählen: **Makros**" → `PruefeMails` hinzufügen
5. Mail öffnen oder markieren → Klick auf die Toolbar-Schaltfläche

**Makro-Richtlinie:** Falls die Firmen-IT Makros per Richtlinie blockiert,
ist Weg 2 gesperrt → dann Weg 1 oder Weg 3.

## Weg 3 – PowerShell (ohne VBA, ohne Makro-Richtlinie)

```powershell
powershell -ExecutionPolicy Bypass -File check-aktuelle.ps1
```

Nutzt dieselbe COM-Schnittstelle; lässt sich z.B. auch als Verknüpfung oder
aus einer Outlook-Symbolleiste (als „Befehlszeile") starten.

## Warum kein Office-Add-in (Pane) in Office 2019?

Technisch möglich, aber Sideloaden läuft auch dort über
**vertrauenswürdige Kataloge / Trust Center** bzw. IT-Deployment – und genau
das sperren Firmen-Richtlinien typischerweise. Das Pane-Add-in
(`extensions/outlook-plugin/`) bleibt damit die Option für Tenant-Umgebungen,
in denen IT das freigibt.

## Auto-Versand bleibt unverändert

Unabhängig vom Weg gilt die konfigurierte Schwelle
(`Admin.AutoSendLevel`: nie / Gelb / Orange / Rot) – bei Erreichen der
Schwelle geht der Bericht mit ZIP der Original-Mail automatisch an die
IT-Admin-Adresse.