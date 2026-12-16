using System.Text.RegularExpressions;
using MailCheckAI.Models;

namespace MailCheckAI.Services;

/// <summary>
/// Lokale Heuristik-Analyse (funktioniert offline): Header-Pruefung, Links, Anhaenge,
/// Display-Name-Spoofing, Phishing-Phrasen, Authentication-Results.
/// Liefert einen Grob-Score 0..100 plus einzelne Funde.
/// </summary>
public static class HeuristicAnalyzer
{
    private static readonly (string Pattern, int Weight, string Category, string Text)[] ThreatPhrases =
    {
        ("konto (gesperrt|deaktiviert|gesperrt|prüfen|verifizieren|blockiert)", 12, "Phishing", "Konto-Aufforderung (sperren/verifizieren)"),
        ("sofort (handeln|prüfen|bestätigen|aktivieren|klicken)", 10, "Phishing", "Sofort-Handlungs-Aufforderung"),
        ("passwort (ändern|zurücksetzen|bestätigen|prüfen)", 8, "Phishing", "Passwort-Anforderung"),
        ("(rechnung|zahlung|überweisung) (beglaubigen|beilegen|vornehmen|leisten|aufforderung)", 6, "Betrug", "Zahlungs-/Geld-Aufforderung"),
        ("(gewinn|lotto|erbschaft|vererbt|unglaublich|gratis)", 5, "Betrug", "Gewinn-/Erbschaft-Serie"),
        ("(steuernachzahlung|finanzamt|zollzahlung|strafzahlung|mahnung)", 6, "Phishing", "Behoerden-/Mahn-Tarnung"),
        ("bitte (ihr|ihre|senden sie) (passwort|login|zugangsdaten|pin|tan)", 10, "Phishing", "Zugangsdaten-Anforderung"),
        ("(unten|im anhang).{0,30}(datei|anhang|rechnung)|öffnen sie (die|den) (datei|anhang)", 5, "Malware", "Aufforderung zum Oeffnen eines Anhangs"),
        ("(whatsapp|telegram|signal) (kontakt|schreiben|nachricht)", 6, "Betrug", "Messenger-Kontakt-Anfrage"),
        ("(acre|aktie|bitcoin|krypto).{0,40}(verdoppelt|gewinn|invest)", 8, "Betrug", "Investbetrugs-Muster"),
    };

    private static readonly (string Pattern, int Weight, string Category, string Text)[] CalmPhrases =
    {
        ("(lieber admin|it-abteilung|sehr geehrte (it|damen|herren))", -4, "Kontext", "Ansprache an IT/Admin – typisch für eine Melde-Mail"),
    };

    private static readonly string[] SuspiciousTlds =
    {
        ".xyz", ".top", ".click", ".link", ".info", ".biz", ".buzz", ".icu", ".country",
        ".gq", ".ml", ".cf", ".tk", ".work", ".fit", ".rest", ".monster", ".quest", ".cyou", ".shop"
    };

    private static readonly (string Name, string Domain)[] BrandList =
    {
        ("Microsoft", "microsoft.com"), ("Amazon", "amazon."), ("PayPal", "paypal.com"),
        ("Google", "google.com"), ("Apple", "apple.com"), ("Instagram", "instagram.com"),
        ("Netflix", "netflix.com"), ("DHL", "dhl."), ("Hermes", "hermes."), ("UPS", "ups.com"),
        ("DPD", "dpd."), ("Telegram", "telegram."), ("Postbank", "postbank."), ("Sparkasse", "sparkasse."),
        ("Volksbank", "volksbank."), ("1&1", "1und1."), ("Ionos", "ionos."), ("OpenAI", "openai.com"),
        ("Stepstone", "stepstone."), ("Bank", "bank")
    };

    public static (int Score, List<Finding> Findings) Analyze(ParsedEmail mail, AppConfig? config = null)
    {
        var findings = new List<Finding>();
        int score = 0;

        void Add(int weight, string category, string text)
        {
            score += weight;
            findings.Add(new Finding { Category = category, Description = text, Weight = weight });
        }

        var body = mail.BodyText ?? "";
        var headers = mail.Headers;
        string headerBlob = mail.RawHeaders ?? "";

        // --- Authentifizierung (SPF / DKIM / DMARC) ---
        var authResult = GetHeader(headers, headerBlob, "Authentication-Results");
        if (!string.IsNullOrEmpty(authResult))
        {
            var ar = authResult.ToLowerInvariant();
            if (ar.Contains("spf=fail") || ar.Contains("spf=softfail")) Add(25, "Spoofing", "SPF-Pruefung fehlgeschlagen – Absender nicht authorisiert");
            else if (ar.Contains("dkim=fail")) Add(20, "Spoofing", "DKIM-Signatur ungueltig");
            else if (ar.Contains("dmarc=fail")) Add(25, "Spoofing", "DMARC-Pruefung fehlgeschlagen");
            else if (ar.Contains("spf=pass") && ar.Contains("dkim=pass"))
            {
                Add(-10, "Authentifizierung", "SPF und DKIM positiv – größerer Vertrauensvorschuss");
                if (ar.Contains("dmarc=pass")) Add(-5, "Authentifizierung", "DMARC positiv");
            }
        }
        else if (!string.IsNullOrWhiteSpace(body))
        {
            Add(3, "Authentifizierung", "Keine SPF/DKIM/DMARC-Informationen in den Headern vorhanden");
        }

        // --- Reply-To weicht von From ab ---
        var fromAddr = ExtractAddress(mail.From);
        if (!string.IsNullOrWhiteSpace(mail.ReplyTo) && !string.IsNullOrWhiteSpace(fromAddr)
            && !ExtractAddress(mail.ReplyTo).Equals(fromAddr, StringComparison.OrdinalIgnoreCase))
            Add(12, "Spoofing", $"Reply-To ({ExtractAddress(mail.ReplyTo)}) stimmt nicht mit Absender ({fromAddr}) überein");

        // --- Display-Name-Spoofing ---
        var fromDisplay = (mail.From ?? "").Split('<')[0].Trim().Trim('"');
        if (!string.IsNullOrEmpty(fromDisplay) && !string.IsNullOrEmpty(fromAddr))
        {
            foreach (var (name, domain) in BrandList)
            {
                if (name == "Bank") continue;
                if (fromDisplay.Contains(name, StringComparison.OrdinalIgnoreCase)
                    && !fromAddr.Contains(domain, StringComparison.OrdinalIgnoreCase))
                {
                    Add(20, "Spoofing", $"Absender-Name '{fromDisplay}' suggeriert {name}, kommt aber von {fromAddr}");
                    break;
                }
            }
        }

        // --- Vertrauenswürdige / interne Absender-Domaene staerk dämpfen ---
        var fromDomain = DomainOf(fromAddr);
        var trustedDomains = (config?.Threat.TrustedDomains ?? new List<string>())
            .Select(d => d.Trim().TrimStart('.').ToLowerInvariant())
            .Where(d => d.Length > 0).ToList();
        var recipientDomains = new[] { mail.To, mail.Cc }
            .SelectMany(t => (t ?? "").Split(',', ';', StringSplitOptions.RemoveEmptyEntries))
            .Select(DomainOf).Where(d => d.Length > 0).ToHashSet();
        var isTrusted = fromDomain.Length > 0 &&
            (trustedDomains.Contains(fromDomain) ||
             trustedDomains.Any(d => fromDomain.EndsWith("." + d, StringComparison.Ordinal)) ||
             recipientDomains.Contains(fromDomain));
        if (isTrusted)
            Add(-20, "Kontext", $"Absender-Domaene '{fromDomain}' ist vertrauenswürdig/intern – regulaerer Verkehr");

        // --- Freitext-Provider als Geschaefts-Absender ---
        if (!isTrusted && (fromAddr.EndsWith("@gmail.com", StringComparison.OrdinalIgnoreCase) ||
            fromAddr.EndsWith("@hotmail.com", StringComparison.OrdinalIgnoreCase) ||
            fromAddr.EndsWith("@web.de", StringComparison.OrdinalIgnoreCase) ||
            fromAddr.EndsWith("@gmx.de", StringComparison.OrdinalIgnoreCase) ||
            fromAddr.EndsWith("@outlook.com", StringComparison.OrdinalIgnoreCase)))
        {
            if (Regex.IsMatch(body, "(rechnung|buchhaltung|geschäftsstelle|firmenkontakt|versicherung|bank|banking)", RegexOptions.IgnoreCase))
                Add(10, "Spoofing", "Geschaeftsähnliche Mail von kostenloser Mail-Adresse (gmail/hotmail/...)");
        }

        // --- Persoenliche Anrede als mildes Gruen-Signal ---
        if (!isTrusted && Regex.IsMatch(body, @"(^|\n)\s*(hallo|hi|servus|hey|moin|lieber|liebe|guten tag)[\s,!]", RegexOptions.IgnoreCase))
            Add(-5, "Kontext", "Persoenliche Anrede – wirkt wie regelmaessiger Geschaefts-/Privatverkehr");

        // --- Links prüfen ---
        foreach (var link in mail.Links.Take(30))
        {
            if (TryGetHost(link, out var host))
            {
                var hostLower = host.ToLowerInvariant();
                if (Regex.IsMatch(hostLower, @"^\d+\.\d+\.\d+\.\d+$"))
                    Add(20, "Malicious Link", $"Link zeigt direkt auf eine IP-Adresse: {host}");
                if (hostLower.Contains("xn--", StringComparison.Ordinal))
                    Add(18, "Malicious Link", $"Punycode-IDN-Domaene (mögliche Unicode-Tarnung): {host}");
                if (SuspiciousTlds.Any(t => hostLower.EndsWith(t, StringComparison.Ordinal)))
                    Add(8, "Malicious Link", $"Link-Domaene mit für Phishing beruechtigter TLD: {host}");
                if (Regex.IsMatch(hostLower, @"(microsoft|paypal|amazon|google|apple|dhl)[-._](login|verify|secure|account|kunden)", RegexOptions.IgnoreCase))
                    Add(15, "Malicious Link", $"Verdaechtige Domain-Imitation: {host}");
            }
            // Lange Links sind bei Teams/SharePoint/Newsletter normal – nur ein sehr schwaches Signal.
            if (link.Length > 150)
                Add(2, "Malicious Link", "Sehr langer Link (URL-Verschleierung möglich)");

            // Linktext-Dissonanz (HTML-Anchor)
            var escaped = Regex.Escape(link);
            foreach (Match m in Regex.Matches(body, "<a[^>]+href=[\"']?" + escaped + "[\"']?[^>]*>([^<]+)<", RegexOptions.IgnoreCase))
            {
                var anchorText = m.Groups[1].Value.Trim();
                if (TryGetHost(anchorText, out var anchorHost) && TryGetHost(link, out var realHost)
                    && !anchorHost.Equals(realHost, StringComparison.OrdinalIgnoreCase))
                    Add(15, "Malicious Link", $"Linktext '{anchorText}' zeigt auf reale Domain {realHost}");
            }
        }

        // --- Anhaenge ---
        foreach (var att in mail.Attachments)
        {
            var fname = att.FileName ?? "";
            if (att.IsDangerous)
            {
                var w = fname.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                        fname.EndsWith(".scr", StringComparison.OrdinalIgnoreCase) ||
                        fname.EndsWith(".js", StringComparison.OrdinalIgnoreCase) ||
                        fname.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ||
                        fname.EndsWith(".hta", StringComparison.OrdinalIgnoreCase) ? 25 :
                        fname.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                        fname.EndsWith(".iso", StringComparison.OrdinalIgnoreCase) ||
                        fname.EndsWith(".rar", StringComparison.OrdinalIgnoreCase) ||
                        fname.EndsWith(".7z", StringComparison.OrdinalIgnoreCase) ||
                        fname.EndsWith(".one", StringComparison.OrdinalIgnoreCase) ? 15 : 18;
                Add(w, "Malware", $"Gefaehrlicher Dateityp im Anhang: {fname}");
            }
            if (HasDoubleExtension(fname))
                Add(15, "Malware", $"Doppelte Dateiendung (Tarnung): {fname}");
            if (Regex.IsMatch(fname, "(rechnung|überweisung|lieferschein|zoll|strafe|packet|scan)", RegexOptions.IgnoreCase)
                && !fname.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
                && !att.IsDangerous)
                Add(8, "Malware", $"Anhang '{fname}' nutzt typische Kodoer-Datei (nicht-PDF)");
        }

        // --- Phrasen im Text (bei vertrauenswuerdigen Absendern übersprungen,
        //     da dort reguläre Geschäftsbriefe wie "im Anhang die Rechnung" sonst falsch anschlagen) ---
        if (!isTrusted)
            foreach (var (pattern, weight, category, text) in ThreatPhrases)
                if (Regex.IsMatch(body, pattern, RegexOptions.IgnoreCase)) Add(weight, category, text);

        // --- HTML-Formular mit Passwortfeld ---
        if (Regex.IsMatch(body, "<form[^>]+(password|passwort)", RegexOptions.IgnoreCase))
            Add(12, "Phishing", "E-Mail enthaelt ein Passwort-Eingabeformular");

        // --- Header-Metadaten (nur für nicht vertrauenswuerdige Absender) ---
        if (isTrusted) goto skipMeta;
        var xMailer = GetHeader(headers, headerBlob, "X-Mailer");
        if (!string.IsNullOrEmpty(xMailer) && Regex.IsMatch(xMailer, "(php|mass|bulk|sendy|mailwizz)", RegexOptions.IgnoreCase))
            Add(4, "Spam", $"Massenversand-Hinweis im Header (X-Mailer: {xMailer})");

        var listUnsub = GetHeader(headers, headerBlob, "List-Unsubscribe");
        if (string.IsNullOrEmpty(listUnsub) && Regex.IsMatch(body, "(werbeflyer|newsletter|angebot|sale|rabatt|action)", RegexOptions.IgnoreCase))
            Add(4, "Spam", "Werblicher Inhalt ohne Abmeldemöglichkeit (List-Unsubscribe fehlt)");

        var xSpam = GetHeader(headers, headerBlob, "X-Spam-Status");
        if (!string.IsNullOrEmpty(xSpam) && xSpam.Contains("Yes", StringComparison.OrdinalIgnoreCase))
            Add(10, "Spam", "Vorfilter hat die Mail als Spam eingestuft (X-Spam-Status: Yes)");

        // --- Viele Empfaenger (Bulk) ---
        var rcptCount = new[] { mail.To, mail.Cc }.Select(t => (t ?? "").Split(',', ';', StringSplitOptions.RemoveEmptyEntries)).Sum(a => a.Length);
        if (rcptCount > 10) Add(5, "Spam", $"Mail an {rcptCount} Empfaenger (Massenversand)");

        // --- Dringlichkeits-Betreff ---
        if (Regex.IsMatch(mail.Subject ?? "", "(ACHTUNG:|WICHTIG:|GEFAHR:|DRINGEND:|SOFORT:|LETzte CHANCE)", RegexOptions.IgnoreCase))
            Add(4, "Phishing", "Angst-/Dringlichkeits-Betreffzeile");

        // --- Leerer Koerper ---
        if (string.IsNullOrWhiteSpace(body) && mail.Attachments.Count > 0)
            Add(4, "Unklar", "Kein Textkoerper – nur Anhang (bei ungebetener Mail verdaechtig)");
        skipMeta:

        // --- Melde-Mails dämpfen ---
        foreach (var (pattern, weight, category, text) in CalmPhrases)
            if (Regex.IsMatch(body, pattern, RegexOptions.IgnoreCase)) Add(weight, category, text);

        return (Math.Clamp(score, 0, 100), findings);
    }

    private static string GetHeader(Dictionary<string, string> headers, string blob, string name)
    {
        foreach (var kv in headers)
            if (kv.Key.Equals(name, StringComparison.OrdinalIgnoreCase)) return kv.Value;
        foreach (var line in blob.Split('\n'))
            if (line.StartsWith(name, StringComparison.OrdinalIgnoreCase))
                return line[(line.IndexOf(':') + 1)..].Trim();
        return "";
    }

    /// <summary>Ist der Absender vertrauenswürdig (TrustedDomains-Konfig oder interne Domäne)?</summary>
    public static bool IsTrustedSender(ParsedEmail mail, AppConfig? config)
    {
        var fromAddr = ExtractAddress(mail.From);
        var fromDomain = DomainOf(fromAddr);
        if (fromDomain.Length == 0) return false;
        var trusted = (config?.Threat.TrustedDomains ?? new List<string>())
            .Select(d => d.Trim().TrimStart('.').ToLowerInvariant())
            .Where(d => d.Length > 0).ToList();
        if (trusted.Contains(fromDomain)) return true;
        if (trusted.Any(d => fromDomain.EndsWith("." + d, StringComparison.Ordinal))) return true;
        var recip = new[] { mail.To, mail.Cc }
            .SelectMany(t => (t ?? "").Split(',', ';', StringSplitOptions.RemoveEmptyEntries))
            .Select(DomainOf).Where(d => d.Length > 0).ToHashSet();
        return recip.Contains(fromDomain);
    }

    public static string DomainOf(string? address)
    {
        var addr = ExtractAddress(address);
        int at = addr.LastIndexOf('@');
        return at >= 0 && at < addr.Length - 1 ? addr[(at + 1)..].ToLowerInvariant() : "";
    }

    public static string ExtractAddress(string? fromHeader)
    {
        if (string.IsNullOrEmpty(fromHeader)) return "";
        var m = Regex.Match(fromHeader, "<([^>]+)>");
        if (m.Success) return m.Groups[1].Value.Trim();
        var trimmed = fromHeader.Trim();
        return trimmed.Contains('@') ? trimmed : "";
    }

    public static bool TryGetHost(string? url, out string host)
    {
        host = "";
        if (string.IsNullOrEmpty(url)) return false;
        try
        {
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Host))
            {
                host = uri.Host;
                return true;
            }
        }
        catch { }
        return false;
    }

    private static bool HasDoubleExtension(string fileName)
    {
        var parts = (fileName ?? "").Split('.');
        if (parts.Length < 3) return false;
        var knownDangerous = new[] { "exe", "scr", "js", "zip", "com", "bat", "cmd", "vbs", "lnk", "docm", "html" };
        for (int i = 1; i < parts.Length - 1; i++)
            if (knownDangerous.Contains(parts[i].ToLowerInvariant())) return true;
        return false;
    }
}