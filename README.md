# MailCheckAI

**KI-gestützte Diagnose und Einschätzung von E-Mails auf Spam, Phishing, Malware,
bösartige Links und andere Bedrohungen – als installierbare Windows-Desktop-App.**

E-Mail per Drag & Drop auf das Icon ziehen → sofortige Farbbewertung
(Grün / Gelb / Orange / Rot) mit Score, Begründungen, Tipps und automatischer
Meldung an die IT-Administration.

---

## Features

| Feature | Beschreibung |
|---|---|
| 🎨 **4 Risikokategorien** | A **Rot** (Score ≥ 80), B **Orange** (40–79), C **Gelb** (10–39), D **Grün** (< 10) |
| 🧠 **KI-Analyse** | OpenAI-kompatibler LLM-Endpoint (ChatGPT, Azure OpenAI, Ollama, LM Studio …) |
| 🔍 **Heuristik-Fallback** | Volle Analyse auch **ohne** KI / offline (SPF/DKIM/DMARC, Spoofing, Links, Anhänge, Phrasen) |
| 📊 **Gefahren-Score** | 0–100 mit Balkenanzeige und Kategorienlabel |
| 📋 **Befunde** | Jeder Fund mit Kategorie, Beschreibung und Gewichtung |
| 💡 **Tips & Maßnahmen** | Kontextabhängige Handlungsempfehlungen für den Nutzer |
| 📤 **IT-Admin-Meldung** | Automatisch (ohne Rückfrage) ab gewählter Risikostufe (Dropdown: nie / Gelb / Orange / Rot) – inkl. **ZIP mit Original-Mail + Analysebericht** |
| ✉️ **MAPI-Standard** | Versand über den Standard-Mailclient (Outlook) – alternativ konfigurierbarer SMTP-Server |
| 🖱️ **Drag & Drop** | Auf das App-Fenster **oder** auf das Desktop-Icon (auch bei laufender App dank Named Pipe) |
| ⚙️ **Admin-Config** | Zentrale Vorbereitungs-Konfiguration unter `C:\ProgramData\MailCheckAI\config.json` |
| 🕘 **Verlauf** | Letzte 50 Prüfungen mit Farbpunkten, Doppelklick = erneute Anzeige |
| 📮 **Lokale API** | `http://127.0.0.1:8478` (`POST /analyze`) für Outlook-Add-in & Skripte – Outlook 365 ohne Drag & Drop |
| 🔗 **Dateiverknüpfung** | `.eml`/`.msg` per Doppelklick prüfen (optionaler Installer-Task) |

---

## Installation

### Für Nutzer (empfohlen: Installer)

1. `MailCheckAI-Setup-1.0.0.exe` aus `dist\` ausführen (Admin-Rechte).
2. Desktop-Icon wird installiert (Task standardmäßig aktiviert).
3. **E-Mail-Datei (.eml/.msg) auf das Icon ziehen** – fertig.

> Der Installer legt zusätzlich eine Konfigurationsvorlage unter
> `C:\ProgramData\MailCheckAI\config.json` an (wird bei Updates **nicht** überschrieben).

### Ohne Installer (portabel)

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
# danach: dist\publish\MailCheckAI.exe
```

Voraussetzungen zum *Bauen*: .NET 9 SDK. Zum *Ausführen* ist **nichts** nötig
(self-contained Single-File-Publish).

---

## Konfiguration

Drei Ebenen (spätere gewinnt):

1. **Defaults** im Code
2. **Machine-Wide (Admin):** `C:\ProgramData\MailCheckAI\config.json`
3. **User:** `%AppData%\MailCheckAI\config.json` (In-App-Editor „Einstellungen“)

### Zentrale Vorbereitung durch den Admin

```powershell
# Als Admin, im Ordner docs\admin:
powershell -ExecutionPolicy Bypass -File deploy-config.ps1 `
    -Recipient "it-admin@firma.de" `
    -ApiKey "sk-..." `
    -SmtpHost "smtp.firma.de"
```

Das Skript setzt die Datei unter `C:\ProgramData\MailCheckAI\` ab und schränkt
NTFS-Rechte so ein, dass Normaluser nur **lesen** können.

### Konfigurationsfelder

```jsonc
{
  "Llm": {
    "Endpoint": "https://api.openai.com/v1/chat/completions", // OpenAI-kompatibel
    "ApiKey":   "sk-...",
    "Model":    "gpt-4o-mini",
    "TimeoutSeconds": 90,
    "Enabled":  true            // false = nur lokale Heuristik (offline)
  },
  "Sender": {
    "Mode": "Mapi",             // "Mapi" (Standard, Outlook) | "Smtp"
    "Smtp": { "Host": "smtp.firma.de", "Port": 587, "UseSsl": true,
              "User": "mailcheck@firma.de", "Password": "***", "From": "mailcheck@firma.de" }
  },
  "Admin": {
    "Recipient": "it-admin@firma.de",  // Empfänger der Bedrohungsmeldung
    "AutoSendLevel": 1,                // 0=nie, 1=ab Gelb, 2=ab Orange, 3=ab Rot
    "AttachOriginal": true,            // Original-Mail als ZIP anhängen
    "AdviseDelete": true               // Nutzer zur Löschung auffordern (Kategorie A)
  },
  "Threat": { "HighThreshold": 80, "MediumThreshold": 40, "LowThreshold": 10,
              "TrustedDomains": ["firma.de"] }
}
```

**Endpoint-Toleranz:** Es genügt die Basis-URL anzugeben, z.B. `http://127.0.0.1/v1`
oder `http://127.0.0.1` – `/chat/completions` wird automatisch ergänzt.
Für Loopback-Endpoints (`127.x`, `localhost`) wird der System-Proxy umgangen.
Unterstützt werden auch Provider, die `response_format: json_object` nicht kennen
(automatischer Retry ohne dieses Feld). In den Einstellungen gibt es einen
**„Verbindung testen“**-Button.

**Falsch-Positives vermeiden:** Mails von vertrauenswürdigen Domänen
(`Threat.TrustedDomains`, z.B. interne Domäne) und interne Absender (Absender-
Domäne = Empfänger-Domäne) werden stark gedämpft; generische Phasen-Treffer
(„im Anhang die Rechnung“, „Mahnung“) schlagen dort nicht mehr an. Persönliche
Anreden und SPF/DKIM/DMARC=pass wirken ebenfalls dämpfend.

### LLM-Endpoints (Beispiele)

| Anbieter | Endpoint |
|---|---|
| OpenAI | `https://api.openai.com/v1/chat/completions` |
| Azure OpenAI | `https://<resource>.openai.azure.com/openai/deployments/<deploy>/chat/completions?api-version=2024-02-01` |
| Ollama (lokal) | `http://localhost:11434/v1/chat/completions` (Key beliebig) |
| LM Studio | `http://localhost:1234/v1/chat/completions` |

---

## Ablauf einer Prüfung

1. **Drag & Drop** (oder Doppelklick auf Icon, Datei auswählen, Kontextmenü „Senden an“)
2. **Parser**: `.eml` via MimeKit, `.msg` via Outlook COM
3. **Heuristik** (offline): Authentication-Results, Reply-To-Abweichung,
   Display-Name-Spoofing, Link-Analyse (IP-Hosts, Punycode, TLD-Ruf,
   Domain-Imitation, Linktext-Dissonanz), Anhänge (gef&auml;hrliche Endungen,
   doppelte Endungen), Phishing-Phrasen, Bulk-Muster, Dringlichkeits-Betreff
4. **KI-Analyse** (optional): strukturiertes JSON mit Score, Befunden, Tipps
5. **Fusion**: 65 % KI / 35 % Heuristik; starke Heuristik-Funde ziehen nach oben
6. **Anzeige** in 4 Farbkategorien + Score
7. **Bei A/B/C**: automatische Mail an den IT-Admin (MAPI/SMTP),
   Betreff `[HOHES RISIKO] …`, Text „Lieber Admin, ich habe dieses verdächtige
   Mail bekommen. Kannst du es bitte prüfen und mir sagen, ob es sicher ist?“
   + ZIP (Original + Analysebericht) + lösch-Empfehlung

---

## Projektstruktur

```
MailCheckAI/
├── src/MailCheckAI/          # WPF-App (.NET 9)
│   ├── Models/               # AppConfig, AnalysisResult, ParsedEmail
│   └── Services/             # Parser, Heuristik, LLM, Risiko-Engine, Versand
├── installer/MailCheckAI.iss # Inno-Setup-Skript
├── docs/admin/               # Admin-Config-Vorlage + Deployment-Skript
├── tools/                    # Icon-Generator, Smoke-Test
├── extensions/               # Ausbaustufen (Outlook-Plugin, Python-Framework)
├── build.ps1                 # Publish + optional installer
└── MailCheckAI.sln
```

## Bauen & Testen

```powershell
# App bauen
dotnet build src/MailCheckAI/MailCheckAI.csproj -c Release

# Vollständiger Build + Installer
powershell -ExecutionPolicy Bypass -File build.ps1 -Installer

# Heuristik-Pipeline ohne UI testen (Samples in tools/SmokeTest/samples)
cd tools/SmokeTest && dotnet run
```

---

## Outlook 365: Mails prüfen ohne Drag & Drop

Outlook 365 (new Outlook / Outlook on the web) blockiert Drag & Drop von
Nachrichten auf Desktop-Programme. Drei Wege, trotzdem schnell zu prüfen:

1. **Speichern + Doppelklick** (schnellster Weg): Mail über „Speichern unter“
   als `.eml`/`.msg` ablegen und per Doppelklick öffnen. Dafür im Installer den
   Task **„Dateiverknüpfung registrieren“** aktivieren (`.eml`/`.msg` → MailCheckAI).
2. **Outlook-Add-in** (`extensions/outlook-plugin/`): Taskpane in der Lese-Ansicht,
   das die geöffnete Mail lokal an die App sendet und das Ergebnis in Outlook
   anzeigt. Benötigt HTTPS-Hosting des Manifests (Details im Plugin-README).
3. **Lokale API direkt**: eigene Skripte/Regeln können Mails per HTTP übergeben.

**Office 2019 / klassisches Outlook:** dort gibt es zusätzlich
`extensions/outlook-vba/` – Drag & Drop funktioniert im klassischen Outlook
grundsätzlich, und ein VBA-Makro bzw. PowerShell-Skript übergibt offene oder
markierte Mails per Klick an die App (kein Sideload/Trust-Center nötig).

### Lokale API (nur 127.0.0.1)

```bash
curl -s http://127.0.0.1:8478/health
curl -s -X POST --data-binary @verdaechtige.eml http://127.0.0.1:8478/analyze
```

Antwort: JSON mit `score`, `category`, `categoryLabel`, `summary`, `findings`,
`tips`, `actions`. Die App startet die API automatisch beim Programmstart.

## Ausbaustufen

Siehe [`extensions/`](extensions/):

1. **Outlook-Plugin** – Add-in für Outlook (Web-Add-in / VSTO), das jede
   eingehende Mail automatisch prüft und im Pane die Bewertung anzeigt.
2. **Phishing-Detection-Framework (Python)** – wiederverwendbares Scanner-
   Paket + FastAPI-Microservice, an den auch andere Tools (Gateways,
   SOAR, Ticketsysteme) anbinden können.

---

## Hinweise

- `.msg`-Dateien werden über Outlook COM gelesen (Outlook erforderlich).
  Alternativ in Outlook „Datei → Speichern unter → .eml“ verwenden.
- Die App sends **keine** Daten an Dritte außer dem konfigurierten LLM-Endpoint
  und der konfigurierten Admin-Adresse.
- Der API-Key wird unverschlüsselt in der User-Config gespeichert; für
  Firmenumgebungen wird die Machine-Config mit eingeschränkten NTFS-Rechten
  (deploy-config.ps1) oder ein lokales LLM (Ollama) empfohlen.