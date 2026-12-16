# Ausbaustufen (Roadmap)

## 1. Outlook-Plugin (`extensions/outlook-plugin/`)

**Ziel:** Jede eingehende E-Mail wird automatisch von der MailCheckAI-Engine
bewertet; das Ergebnis erscheint direkt im Lesebereich/Task-Pane.

**Empfohlener Weg: Office JS Web-Add-in** (Outlook 2016+/Windows/Mac/Web),
weil es keine VSTO-Verteilung und keine Outlook-Versionsspezifik braucht:

- Task-Pane-Add-in zeigt Score + Befunde + „An IT-Admin melden“-Button
- `item.addEventListener` auf `OnNewMail`-Events (Exchange) oder manueller Scan
- Communication mit der lokalen MailCheckAI-Engine via **Named Pipe / HTTP
  localhost** (die WPF-App startet einen kleinen Loopback-Server, oder das
  Add-in ruft direkt den Python-Microservice aus Stufe 2 auf)

**Alternative: VSTO-Add-in (C#)** – tiefere Office-Integration
(Inspector-Custom-Actions, Ribbon-Buttons), Verteilung via ClickOnce/Intune.

Siehe `extensions/outlook-plugin/README.md` für Manifest + Task-Pane-Gerüst.

## 2. Phishing-Detection-Framework (Python) (`extensions/phishing-detector/`)

**Ziel:** Wiederverwendbare Scan-Pipeline als Python-Paket + FastAPI-Service,
anbindbar an:
- E-Mail-Gateways (Postfix milter, Exchange Transport Rules)
- Ticket-/SOAR-Systeme (Webhook bei Score ≥ Schwelle)
- CI/CD für Phishing-Simulationskampagnen

**Architektur:**
```
phishing_detector/
├── scanner.py        # Pipeline: parse → heuristics → llm → fuse
├── heuristics.py     # portiert aus der C#-App (gleiche Regeln)
├── llm.py            # OpenAI-kompatibler Client
├── models.py         # ScanResult, Finding, RiskCategory
├── cli.py            # `phishscan mail.eml`
└── api.py            # FastAPI: POST /scan (multipart), GET /health
```

**Schnittstellen:** identisches JSON-Schema wie die C#-App
(`score`, `risk_level`, `findings[]`, `tips[]`, `actions[]`) → beide Stufen
teilen sich die Logik, Reports und Schwellenwerte.

## 3. Weitere Ideen

- **URL-Detonation:** Links headless in Sandbox öffnen (Playwright) und
  Login-Formulare / Zertifikats-Anomalien melden
- **Federated Learning / IOC-Abgleich:** gemeldete Mails (ZIPs der Admins)
  zentral sammeln, Hashes als Blocklist verteilen
- **Auto-Quarantine-Regeln:** Kategorie A → Outlook-Regel „In Junk verschieben“
  per COM setzen
- **Multi-Language:** UI/Reports EN/DE
- **Signierte Mails (S/MIME) validieren** vor der Analyse