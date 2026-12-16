using MailCheckAI.Models;

namespace MailCheckAI.Services;

/// <summary>Komplette Analyse-Pipeline: Parsen -> Heuristik -> KI -> Fusion.</summary>
public static class AnalysisOrchestrator
{
    public static async Task<AnalysisResult> AnalyzeFileAsync(string filePath, AppConfig config,
        IProgress<string>? progress = null, CancellationToken ct = default)
    {
        progress?.Report("E-Mail wird gelesen ...");
        var mail = EmailParser.Parse(filePath);

        progress?.Report("Heuristische Pruefung (offline) ...");
        var (heurScore, heurFindings) = HeuristicAnalyzer.Analyze(mail, config);

        LlmClient.LlmResult? llmResult = null;
        if (config.Llm.Enabled && !string.IsNullOrWhiteSpace(config.Llm.ApiKey))
        {
            progress?.Report($"KI-Analyse ({config.Llm.Model}) ...");
            llmResult = await LlmClient.AnalyzeAsync(mail, config, ct);
        }
        else
        {
            progress?.Report("KI deaktiviert – nur Heuristik.");
        }

        progress?.Report("Ergebnis wird zusammengefuegt ...");
        return RiskEngine.Combine(mail, heurScore, heurFindings, llmResult, config);
    }
}