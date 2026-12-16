"""Heuristische Scan-Regeln – portiert aus der C#-App (MailCheckAI)."""
import re
from .models import Finding, ParsedEmail, extract_address, host_of

THREAT_PHRASES = [
    (r"konto (gesperrt|deaktiviert|gesperrt|prüfen|verifizieren|blockiert)", 12, "Phishing", "Konto-Aufforderung (sperren/verifizieren)"),
    (r"sofort (handeln|prüfen|bestätigen|aktivieren|klicken)", 10, "Phishing", "Sofort-Handlungs-Aufforderung"),
    (r"passwort (ändern|zurücksetzen|bestätigen|prüfen)", 8, "Phishing", "Passwort-Anforderung"),
    (r"(rechnung|zahlung|überweisung) (beglaubigen|beilegen|vornehmen|leisten)", 6, "Betrug", "Zahlungs-/Geld-Aufforderung"),
    (r"(gewinn|lotto|erbschaft|vererbt|geschenkt)", 5, "Betrug", "Gewinn-/Erbschaft-Serie"),
    (r"(steuernachzahlung|finanzamt|zollzahlung|strafzahlung|mahnung)", 6, "Phishing", "Behoerden-/Mahn-Tarnung"),
    (r"bitte (ihr|ihre|senden sie) (passwort|login|zugangsdaten|pin|tan)", 10, "Phishing", "Zugangsdaten-Anforderung"),
    (r"(unten|im anhang).{0,30}(datei|anhang|rechnung)|öffnen sie (die|den) (datei|anhang)", 5, "Malware", "Aufforderung zum Oeffnen eines Anhangs"),
    (r"(whatsapp|telegram|signal) (kontakt|schreiben|nachricht)", 6, "Betrug", "Messenger-Kontakt-Anfrage"),
]

CALM_PHRASES = [
    (r"(lieber admin|it-abteilung|sehr geehrte (it|damen|herren))", -4, "Kontext", "Ansprache an IT/Admin – typisch für eine Melde-Mail"),
]

SUSPICIOUS_TLDS = (
    ".xyz", ".top", ".click", ".link", ".info", ".biz", ".buzz", ".icu",
    ".country", ".gq", ".ml", ".cf", ".tk", ".work", ".fit", ".rest",
    ".monster", ".quest", ".cyou", ".shop",
)

BRANDS = [
    ("Microsoft", "microsoft.com"), ("Amazon", "amazon."), ("PayPal", "paypal.com"),
    ("Google", "google.com"), ("Apple", "apple.com"), ("Instagram", "instagram.com"),
    ("Netflix", "netflix.com"), ("DHL", "dhl."), ("Hermes", "hermes."),
    ("UPS", "ups.com"), ("DPD", "dpd."), ("Telegram", "telegram."),
    ("Postbank", "postbank."), ("Sparkasse", "sparkasse."), ("Volksbank", "volksbank."),
    ("1&1", "1und1."), ("Ionos", "ionos."), ("OpenAI", "openai.com"),
]

FREE_PROVIDERS = ("@gmail.com", "@hotmail.com", "@web.de", "@gmx.de", "@outlook.com")


def _domain(address: str) -> str:
    addr = extract_address(address)
    return addr.rsplit("@", 1)[-1].lower() if "@" in addr else ""


def scan_heuristics(mail: ParsedEmail, trusted_domains: list[str] | None = None) -> tuple[int, list[Finding]]:
    findings: list[Finding] = []
    score = 0

    def add(weight: int, category: str, text: str):
        nonlocal score
        score += weight
        findings.append(Finding(category, text, weight))

    body = mail.body_text or ""
    headers = mail.headers

    # --- Authentifizierung ---
    auth = (headers.get("authentication-results", "")).lower()
    if auth:
        if "spf=fail" in auth or "spf=softfail" in auth:
            add(25, "Spoofing", "SPF-Pruefung fehlgeschlagen – Absender nicht authorisiert")
        elif "dkim=fail" in auth:
            add(20, "Spoofing", "DKIM-Signatur ungueltig")
        elif "dmarc=fail" in auth:
            add(25, "Spoofing", "DMARC-Pruefung fehlgeschlagen")
        elif "spf=pass" in auth and "dkim=pass" in auth:
            add(-10, "Authentifizierung", "SPF und DKIM positiv – größerer Vertrauensvorschuss")
    elif body.strip():
        add(3, "Authentifizierung", "Keine SPF/DKIM/DMARC-Informationen in den Headern vorhanden")

    # --- Reply-To ---
    from_addr = extract_address(mail.sender)
    reply_addr = extract_address(mail.reply_to)
    if reply_addr and from_addr and reply_addr.lower() != from_addr.lower():
        add(12, "Spoofing", f"Reply-To ({reply_addr}) stimmt nicht mit Absender ({from_addr}) überein")

    # --- Display-Name-Spoofing ---
    display = (mail.sender or "").split("<")[0].strip().strip('"')
    if display and from_addr:
        for brand, domain in BRANDS:
            if brand.lower() in display.lower() and domain.lower() not in from_addr.lower():
                add(20, "Spoofing", f"Absender-Name '{display}' suggeriert {brand}, kommt aber von {from_addr}")
                break

    # --- Vertrauenswuerdige / interne Absender-Domaene staerk dämpfen ---
    from_domain = _domain(mail.sender)
    trusted = {t.strip().lstrip(".").lower() for t in (trusted_domains or []) if t.strip()}
    recip_domains = {_domain(x) for x in re.split(r"[,;]", mail.to or "") if x.strip()}
    is_trusted = bool(from_domain) and (
        from_domain in trusted
        or any(from_domain.endswith("." + d) for d in trusted)
        or from_domain in recip_domains)
    if is_trusted:
        add(-20, "Kontext", f"Absender-Domaene '{from_domain}' ist vertrauenswürdig/intern – regulaerer Verkehr")

    # --- Free-Provider als Geschaefts-Absender ---
    if not is_trusted and any(from_addr.lower().endswith(p) for p in FREE_PROVIDERS):
        if re.search(r"(rechnung|buchhaltung|geschäftsstelle|firmenkontakt|versicherung|bank)", body, re.IGNORECASE):
            add(10, "Spoofing", "Geschaeftsähnliche Mail von kostenloser Mail-Adresse")

    # --- Links ---
    for link in mail.links[:30]:
        host = host_of(link)
        if re.fullmatch(r"\d+\.\d+\.\d+\.\d+", host):
            add(20, "Malicious Link", f"Link zeigt direkt auf eine IP-Adresse: {host}")
        if "xn--" in host:
            add(18, "Malicious Link", f"Punycode-IDN-Domaene (Unicode-Tarnung): {host}")
        if host.endswith(SUSPICIOUS_TLDS):
            add(8, "Malicious Link", f"Link-Domaene mit beruechtigter TLD: {host}")
        if re.search(r"(microsoft|paypal|amazon|google|apple|dhl)[-._](login|verify|secure|account|kunden)", host, re.IGNORECASE):
            add(15, "Malicious Link", f"Verdaechtige Domain-Imitation: {host}")
        if len(link) > 150:
            add(2, "Malicious Link", "Sehr langer Link (URL-Verschleierung möglich)")

    # --- Anhaenge ---
    for att in mail.attachments:
        fname = att.filename or ""
        low = fname.lower()
        if att.dangerous:
            if low.endswith((".exe", ".scr", ".js", ".lnk", ".hta")):
                w = 25
            elif low.endswith((".zip", ".iso", ".rar", ".7z", ".one")):
                w = 15
            else:
                w = 18
            add(w, "Malware", f"Gefaehrlicher Dateityp im Anhang: {fname}")
        parts = fname.split(".")
        if len(parts) >= 3 and any(p.lower() in {"exe", "scr", "js", "zip", "com", "bat", "vbs", "lnk", "html"} for p in parts[1:-1]):
            add(15, "Malware", f"Doppelte Dateiendung (Tarnung): {fname}")

    # --- Persoenliche Anrede als mildes Gruen-Signal ---
    if not is_trusted and re.search(r"(^|\n)\s*(hallo|hi|servus|hey|moin|lieber|liebe|guten tag)[\s,!]", body, re.IGNORECASE):
        add(-5, "Kontext", "Persoenliche Anrede – wirkt wie regelmaessiger Geschaefts-/Privatverkehr")

    # --- Phrasen (bei vertrauenswuerdigen Absendern übersprungen) ---
    if not is_trusted:
        for pattern, weight, category, text in THREAT_PHRASES:
            if re.search(pattern, body, re.IGNORECASE):
                add(weight, category, text)
    for pattern, weight, category, text in CALM_PHRASES:
        if re.search(pattern, body, re.IGNORECASE):
            add(weight, category, text)

    # --- Header-Metadaten (nur für nicht vertrauenswuerdige Absender) ---
    if is_trusted:
        return max(0, min(100, score)), findings
    xmailer = headers.get("x-mailer", "")
    if re.search(r"(php|mass|bulk|sendy|mailwizz)", xmailer, re.IGNORECASE):
        add(4, "Spam", f"Massenversand-Hinweis im Header (X-Mailer: {xmailer})")
    if not headers.get("list-unsubscribe") and re.search(r"(werbeflyer|newsletter|angebot|sale|rabatt)", body, re.IGNORECASE):
        add(4, "Spam", "Werblicher Inhalt ohne Abmeldemöglichkeit")
    xspam = headers.get("x-spam-status", "")
    if "yes" in xspam.lower():
        add(10, "Spam", "Vorfilter hat die Mail als Spam eingestuft")

    # --- Bulk / Betreff ---
    recipients = [a for a in re.split(r"[,;]", (mail.to or "") + "," + re.sub(r"^.*?<", "", mail.headers.get("cc", ""))) if a.strip()]
    if len(recipients) > 10:
        add(5, "Spam", f"Mail an {len(recipients)} Empfaenger (Massenversand)")
    if re.search(r"(ACHTUNG:|WICHTIG:|GEFAHR:|DRINGEND:|SOFORT:)", mail.subject or "", re.IGNORECASE):
        add(4, "Phishing", "Angst-/Dringlichkeits-Betreffzeile")

    return max(0, min(100, score)), findings