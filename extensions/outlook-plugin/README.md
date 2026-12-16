# MailCheckAI Outlook-Add-in (Outlook 365 / Outlook on the web)

**Warum ein Add-in?** Outlook 365 (new Outlook / Outlook on the web) blockiert
Drag & Drop von Nachrichten auf Desktop-Programme. Dieses Add-in fügt in der
Lese-Ansicht eine Taskpane hinzu, die die geöffnete Mail **lokal** an die
MailCheckAI-App sendet (`http://127.0.0.1:8478/analyze`) und das Ergebnis
(analyse, Score, Befunde, Tipps) direkt in Outlook anzeigt.

Es verlässt dabei **keine** Daten den Rechner: Die App lauscht nur auf
127.0.0.1, und die Analyse (Heuristik + konfiguriertes LLM) läuft ebenfalls lokal.

## Voraussetzungen

1. **MailCheckAI-App läuft** auf demselben PC (Loopback-API ab dieser Version
   automatisch aktiv, Port 8478).
2. **HTTPS-Hosting** von `pane.html` und `manifest.xml` – Outlook akzeptiert
   nur HTTPS-Quellen für Add-ins. Einfache Optionen:
   - GitHub Pages (Repository pushen, Pages aktivieren), oder
   - jeder eigene Webserver mit gültigem Zertifikat, oder
   - `ngrok http 8443` / `cloudflared tunnel` für schnelle Tests.

## Installation (Sideload)

1. Ordner-Inhalt (`pane.html`, `manifest.xml`) auf den HTTPS-Server legen,
   z. B. `https://beispiel.github.io/mailcheckai-addin/`.
2. In `manifest.xml` die `SourceLocation` anpassen:
   `https://beispiel.github.io/mailcheckai-addin/pane.html`
3. Manifest bereitstellen:
   - **Outlook on the web / new Outlook:** Sideload benutzerdefinierter
     Add-ins muss in der Microsoft-365-Admin-Center-Richtlinie
     („Sideload custom add-ins" bzw. zentrale Bereitstellung) erlaubt sein.
     Danach: Outlook → *Add-ins abrufen* → eigenes Manifest einbinden,
     oder die App über das Admin-Center zentral zuweisen.
   - **Klassisches Outlook (Windows):** über vertrauenswürdige
     Add-in-Kataloge bzw. Deployment durch die IT.
   - Die genauen Schritte abhängig von Ihrer Outlook-Version stehen in der
     Microsoft-Dokumentation zu „Sideloading Office Add-ins".
4. In Outlook eine Mail öffnen → die Pane „MailCheckAI – Mail-Prüfer"
   erscheint rechts und prüft automatisch. Alternativ Button **„Jetzt prüfen"**.

## Was wird übertragen?

Aus dem Outlook-Item werden Header (From/To/Subject/Date + alle Internet-Header),
der Klartext-Body und die Anhangs-Liste (Name/Typ) zu einer `.eml` rekonstruiert
und per POST an die lokale App gesendet. **Anhangsinhalte** können aus
Sicherheitsgründen nicht out-of-process gelesen werden – die App prüft sie
daher nicht mit (Dateinamen/-typen werden aber als Befund übergeben).

## Test ohne Outlook

Die API lässt sich auch direkt testen:

```bash
curl -s http://127.0.0.1:8478/health
curl -s -X POST --data-binary @phishing.eml http://127.0.0.1:8478/analyze
```

## Grenzen / Roadmap

- ohne HTTPS-Hosting bzw. freigegebenen Sideload nicht einsetzbar → für kurze
  Wege: Mail über „Speichern unter" ablegen und per Doppelklick öffnen
  (Dateiverknüpfung `.eml`/`.msg` kann im Installer aktiviert werden).
- Geplante Erweiterung: Exchange-REST-basierter Abruf (Graph) statt Item-Kontext.