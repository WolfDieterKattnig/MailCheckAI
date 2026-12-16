using MailCheckAI.Models;

namespace MailCheckAI.Services;

/// <summary>
/// Kombiniert Heuristik- und LLM-Ergebnis zur finalen Risikoeinschaetzung.
/// Kategorien: A High (>=80), B Medium (40-79), C Low (10-39), D None (<10).
/// </summary>
public static class RiskEngine
{
    public static AnalysisResult Combine(ParsedEmail mail, int heurScore, List<Finding> heurFindings,
        LlmClient.LlmResult? llm, AppConfig config)
    {
        var result = new AnalysisResult { Mail = mail };

        int score;
        var findings = new List<Finding>();
        var tips = new List<string>();
        var actions = new List<string>();
        string summary;

        bool llmOk = llm?.Success == true;

        if (llmOk)
        {
            // LLM hat den groben Ton vorgegeben, Heuristik bestätigt/korrigiert.
            int llmScore = llm!.Score;
            // Wenn Heuristik stark abweicht, Mischwert bilden (Heuristik als Sicherheitsnetz)
            score = (int)Math.Round(0.65 * llmScore + 0.35 * heurScore);
            // Starke Heuristik-Funde können den Score nach oben ziehen
            if (heurScore >= 60 && llmScore < heurScore) score = (int)Math.Round(0.5 * score + 0.5 * heurScore);

            findings.AddRange(llm.Findings);
            // Heuristik-Funde ergaenzen (doppelte Kategorien entfernen)
            foreach (var hf in heurFindings)
                if (!findings.Any(f => f.Category == hf.Category && FuzzySame(f.Description, hf.Description)))
                    findings.Add(hf);

            tips.AddRange(llm.Tips);
            actions.AddRange(llm.Actions);
            summary = llm.Summary;
            result.Source = heurFindings.Count > 0 ? "KI + Heuristik" : "KI";
        }
        else
        {
            score = heurScore;
            findings.AddRange(heurFindings);
            summary = heurScore >= config.Threat.LowThreshold
                ? $"Automatische Heuristik-Analyse ergab {heurScore}/100 Punkten. Eine KI-gestuetzte Detailanalyse ist nicht verfuegbar (siehe Konfiguration)."
                : "Automatische Heuristik-Analyse ergab keine aufgefalligen Muster.";
            result.Source = "Heuristik";

            if (!string.IsNullOrEmpty(llm?.Error))
                actions.Add("KI-Analyse nicht verfuegbar: " + llm.Error);
        }

        score = Math.Clamp(score, 0, 100);
        result.Score = score;
        result.Findings = findings.OrderByDescending(f => f.Weight).ToList();
        result.Summary = summary;

        // Kategorie zuordnen
        result.Category = score >= config.Threat.HighThreshold ? RiskCategory.High
                        : score >= config.Threat.MediumThreshold ? RiskCategory.Medium
                        : score >= config.Threat.LowThreshold ? RiskCategory.Low
                        : RiskCategory.None;

        // Standard-Tipps / Massnahmen je nach Kategorie, falls LLM keine liefert
        if (tips.Count == 0)
        {
            switch (result.Category)
            {
                case RiskCategory.High:
                    tips.Add("Oeffnen Sie die E-Mail und die Anhaenge NICHT und klicken Sie auf keine Links.");
                    tips.Add("Leiten Sie die Mail an die IT-Administration weiter (oder nutzen Sie die Schaltflaeche 'An IT-Admin senden').");
                    break;
                case RiskCategory.Medium:
                    tips.Add("Seien Sie vorsichtig: keine Links klicken, keine Anhänge öffnen, bis die IT das Mail geprüft hat.");
                    break;
                case RiskCategory.Low:
                    tips.Add("Die Mail wirkt unauffaellig. Klicken Sie trotzdem nicht auf ungewoehnliche Links und prüfen Sie Absenderadressen genau.");
                    break;
                default:
                    tips.Add("Die E-Mail wirkt sicher. Boesartige Links oder Anhaenge sollten Sie auch bei scheinbar sicheren Mails grundsaetzlich prüfen.");
                    break;
            }
        }
        if (actions.Count == 0)
        {
            switch (result.Category)
            {
                case RiskCategory.High:
                    actions.Add("Mail nicht öffnen/leeren Papierkorb beachten, an IT-Admin melden und danach löschen.");
                    break;
                case RiskCategory.Medium:
                    actions.Add("An IT-Admin zur Pruefung melden.");
                    break;
                case RiskCategory.Low:
                    actions.Add("Auf Verdachtsmomente achten; bei Zweifel an IT-Admin melden.");
                    break;
                default:
                    actions.Add("Keine Massnahmen noetig.");
                    break;
            }
        }
        if (result.Category == RiskCategory.High && config.Admin.AdviseDelete)
            actions.Insert(0, "EMPFEHLUNG: Loeschen Sie diese E-Mail nach der Meldung an die IT.");

        result.Tips = tips;
        result.Actions = actions;
        return result;
    }

    private static bool FuzzySame(string a, string b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
        a = a.ToLowerInvariant(); b = b.ToLowerInvariant();
        if (a.Contains(b) || b.Contains(a)) return true;
        // grobe Aehnlichkeit über common words
        var aw = a.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(5);
        var bw = b.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(5);
        int common = aw.Intersect(bw).Count();
        return common >= 3;
    }
}