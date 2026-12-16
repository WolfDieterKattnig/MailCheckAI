namespace MailCheckAI.Models;

/// <summary>Ergebnis der Gesamtpanalyse (Heuristik + LLM).</summary>
public class AnalysisResult
{
    public string FilePath { get; set; } = "";
    public ParsedEmail Mail { get; set; } = new();

    public int Score { get; set; }                 // 0..100
    public RiskCategory Category { get; set; }
    public string Summary { get; set; } = "";      // Kurz-Einschaetzung (LLM)
    public List<Finding> Findings { get; set; } = new();
    public List<string> Tips { get; set; } = new();
    public List<string> Actions { get; set; } = new();

    public string Source { get; set; } = "Heuristik"; // "KI" | "Heuristik" | "KI + Heuristik"
    public bool AdminMailSent { get; set; }
    public string AdminMailError { get; set; } = "";

    public string CategoryLabel => Category switch
    {
        RiskCategory.High => "HOHES RISIKO",
        RiskCategory.Medium => "MITTLERES RISIKO",
        RiskCategory.Low => "GERINGES RISIKO",
        _ => "KEIN RISIKO"
    };
}

public class Finding
{
    public string Category { get; set; } = "";   // Phishing, Malware, Malicious Link, Spam, ...
    public string Description { get; set; } = "";
    public int Weight { get; set; }              // Beitrag zum Score
    public string WeightLabel => Weight >= 0 ? $"+{Weight}" : $"{Weight}";
}

/// <summary>Normalisiertes, geparstes E-Mail.</summary>
public class ParsedEmail
{
    public string Subject { get; set; } = "(kein Betreff)";
    public string From { get; set; } = "";
    public string ReplyTo { get; set; } = "";
    public string To { get; set; } = "";
    public string Cc { get; set; } = "";
    public string Date { get; set; } = "";
    public string MessageId { get; set; } = "";
    public string BodyText { get; set; } = "";
    public List<string> Links { get; set; } = new();
    public List<AttachmentInfo> Attachments { get; set; } = new();
    public Dictionary<string, string> Headers { get; set; } = new();
    public string RawHeaders { get; set; } = "";
    public bool IsHtml { get; set; }

    public string BodyPreview => BodyText.Length > 2000 ? BodyText[..2000] + " ..." : BodyText;
}

public class AttachmentInfo
{
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long Size { get; set; }
    public bool IsDangerous { get; set; }
}