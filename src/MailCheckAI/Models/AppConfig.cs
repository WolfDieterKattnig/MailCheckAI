namespace MailCheckAI.Models;

/// <summary>Gesamtkonfiguration – geschichtet: Defaults -> Machine (Admin) -> User.</summary>
public class AppConfig
{
    public LlmConfig Llm { get; set; } = new();
    public SenderConfig Sender { get; set; } = new();
    public AdminConfig Admin { get; set; } = new();
    public ThreatConfig Threat { get; set; } = new();

    public AppConfig Clone() => (AppConfig)MemberwiseClone();
}

public class LlmConfig
{
    /// <summary>OpenAI-kompatibler Chat-Completions-Endpoint, z.B. https://api.openai.com/v1/chat/completions</summary>
    public string Endpoint { get; set; } = "https://api.openai.com/v1/chat/completions";
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "gpt-4o-mini";
    public int TimeoutSeconds { get; set; } = 90;
    /// <summary>Wenn false: nur lokale Heuristik-Analyse (offline).</summary>
    public bool Enabled { get; set; } = true;
}

public enum SenderMode { Mapi, Smtp }

public class SenderConfig
{
    /// <summary>Mapi = lokaler Outlook/MAPI-Client (Standard), Smtp = eigener Mailserver.</summary>
    public SenderMode Mode { get; set; } = SenderMode.Mapi;

    /// <summary>
    /// Fuer MAPI: Index des Outlook-Kontos für den Versand (-1 = Standardkonto des Profils).
    /// Wird über "Outlook-Konten erkennen" in den Einstellungen gesetzt.
    /// </summary>
    public int MapiAccountIndex { get; set; } = -1;

    public SmtpConfig Smtp { get; set; } = new();
}

public class SmtpConfig
{
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public bool UseSsl { get; set; } = true;
    public string User { get; set; } = "";
    public string Password { get; set; } = "";
    public string From { get; set; } = "";
}

public class AdminConfig
{
    /// <summary>Empfaengeradresse der IT-Admin-Meldung (Pflicht-feld für den Admin).</summary>
    public string Recipient { get; set; } = "";
    /// <summary>
    /// Schwelle für den automatischen Admin-Versand (ohne Rückfrage):
    /// 0 = nie, 1 = ab C/Gelb, 2 = ab B/Orange, 3 = ab A/Rot.
    /// null = nicht gesetzt (Merge: Machine-Config bleibt gültig; Effective-Wert 1).
    /// </summary>
    public int? AutoSendLevel { get; set; }

    /// <summary>Effektive Schwelle; ohne Konfiguration gilt „ab C/Gelb“.</summary>
    public int EffectiveAutoSendLevel => AutoSendLevel ?? 1;
    /// <summary>Original-Mail (.eml/.msg) als ZIP an die Admin-Mail anhängen.</summary>
    public bool AttachOriginal { get; set; } = true;
    /// <summary>Dem Nutzer nach der Analyse empfehlen, die Mail zu löschen.</summary>
    public bool AdviseDelete { get; set; } = true;
}

public class ThreatConfig
{
    public int HighThreshold { get; set; } = 80;    // A: >= 80  (Rot)
    public int MediumThreshold { get; set; } = 40;  // B: 40-79 (Orange)
    public int LowThreshold { get; set; } = 10;     // C: 10-39 (Gelb), D: < 10 (Grueun)

    /// <summary>Vertrauenswürdige Absender-Domänen (interne Domäne, bekannte Partner). Mails davon werden stark gedämpft: generische Phasen-/Spam-Strafen entfallen.</summary>
    public List<string> TrustedDomains { get; set; } = new();
}

public enum RiskCategory
{
    High = 0,     // A  Rot
    Medium = 1,   // B  Orange
    Low = 2,      // C  Gelb
    None = 3      // D  Grueen
}