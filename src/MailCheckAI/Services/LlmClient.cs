using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MailCheckAI.Models;

namespace MailCheckAI.Services;

/// <summary>
/// LLM-Analyse über einen OpenAI-kompatiblen Chat-Completions-Endpoint.
/// Erwartet strukturiertes JSON zurück (score, kategorie, gründe, hinweise, maßnahmen).
/// </summary>
public class LlmClient
{
    // Fuer Loopback-Endpoints (z.B. http://127.0.0.1/v1) darf der System-Proxy
    // nicht vorgeschaltet werden, sonst schlaegt die Verbindung fehl.
    private static readonly HttpClient Http = CreateClient(bypassProxy: false);
    private static readonly HttpClient HttpNoProxy = CreateClient(bypassProxy: true);

    private static HttpClient CreateClient(bool bypassProxy)
    {
        var handler = new HttpClientHandler();
        if (bypassProxy) handler.UseProxy = false;
        return new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    }

    /// <summary>
    /// Normalisiert den Endpoint: akzeptiert Basis-URLs wie http://127.0.0.1/v1
    /// oder http://127.0.0.1 und hängt ggf. /chat/completions an.
    /// </summary>
    public static string NormalizeEndpoint(string endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint)) return endpoint;
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)) return endpoint;
        var path = uri.AbsolutePath.TrimEnd('/');
        if (path.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            return endpoint;
        var suffix = path.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)
            ? "chat/completions" : "v1/chat/completions";
        return new UriBuilder(uri) { Path = path + "/" + suffix }.Uri.ToString();
    }

    private static bool IsLoopback(string? host)
    {
        if (string.IsNullOrEmpty(host)) return false;
        host = host.Trim().ToLowerInvariant().Trim('[', ']');
        return host == "localhost" || host == "::1" || host.StartsWith("127.");
    }

    private record LlmResponse(
        [property: JsonPropertyName("score")] int Score,
        [property: JsonPropertyName("risk_level")] string RiskLevel,
        [property: JsonPropertyName("summary")] string Summary,
        [property: JsonPropertyName("findings")] List<LlmFinding>? Findings,
        [property: JsonPropertyName("tips")] List<string>? Tips,
        [property: JsonPropertyName("actions")] List<string>? Actions);

    private record LlmFinding(
        [property: JsonPropertyName("category")] string Category,
        [property: JsonPropertyName("description")] string Description,
        [property: JsonPropertyName("weight")] int Weight);

    private const string SystemPrompt = """
Du bist ein E-Mail-Sicherheitsexperte (Phishing/Malware/Spam-Analyse) für eine deutsche IT-Abteilung.
Analysiere die E-Mail und bewerte das Bedrohungsrisiko auf einer Skala von 0 bis 100:
  0-9   = sicher (kein Risiko)
  10-39 = geringes Risiko
  40-79 = mittleres Risiko
  80-100 = hohes Risiko (Phishing, Malware, Betrug, kompromittierter Absender)

Beruecksichtige: Absender-Spoofing, SPF/DKIM/DMARC, Reply-To-Abweichung, Links (IP-Hosts,
Punycode, Tarn-Domains, Linktext-Dissonanz), gefährliche Anhaenge, dringende Handlungsaufforderungen,
Passwort-/Zahlungsansaetze, Rechtschreibfehler, Business Email Compromise, Banking/BITD.

Wichtige Kalibrierung gegen Falsch-Positive:
- Fehlende SPF/DKIM/DMARC-Header allein sind KEIN Risiko-Indiz (viele legitime Mails,
  z.B. interne Weiterleitungen oder einfache Text-Mails, haben keine). Sie senken nur
  das Vertrauen leicht, erhoeHEN den Score aber nicht über 9 hinaus, wenn kein weiterer
  harter Indiz vorliegt.
- Normaler Geschaeftsverkehr (Rechnungen, Terminabsprachen, Statusmeldungen, Newsletter
  mit Abmeldelink), auch mit Anhang-Rechnung oder Team-Link, ist KEIN Risiko.
- Erhoehe den Score nur bei KONKRETEN Indizien (Tarn-Domains, IP-Links, fremde Domains
  im Namen bekannter Marken, Credenz-/Zahlungsansaetze, gefährliche Dateitypen,
  Reply-To-Fremddomaene bei Marken-Absender). Ohne jeden solchen Indiz: Score 0-9.

Antworte AUSSCHLIESSLICH mit validem JSON in exakt diesem Schema (keine Markdown-Codeblocks):
{
  "score": <integer 0-100>,
  "risk_level": "high" | "medium" | "low" | "none",
  "summary": "<2-3 Saetze deutsche Zusammenfassung>",
  "findings": [ { "category": "<Phishing|Malware|Malicious Link|Spam|Spoofing|Betrug|Sonstiges>", "description": "<deutscher Grund>", "weight": <beitrag 0-40> } ],
  "tips": ["<Nutzer-Tipp 1>", "<Tipp 2>"],
  "actions": ["<Massnahme 1>", "<Massnahme 2>"]
}
""";

    public record LlmResult(bool Success, int Score, string RiskLevel, string Summary,
        List<Finding> Findings, List<string> Tips, List<string> Actions, string? Error);

    public static async Task<LlmResult> AnalyzeAsync(ParsedEmail mail, AppConfig config, CancellationToken ct = default)
    {
        var llm = config.Llm;
        if (!llm.Enabled || string.IsNullOrWhiteSpace(llm.ApiKey) || string.IsNullOrWhiteSpace(llm.Endpoint))
            return new LlmResult(false, 0, "", "", new(), new(), new(), "KI nicht konfiguriert (API-Key/Endpoint fehlen) – nur Heuristik aktiv.");

        var userPrompt = BuildUserPrompt(mail, config);
        var url = NormalizeEndpoint(llm.Endpoint);
        var http = IsLoopback(new UriBuilder(url).Host) ? HttpNoProxy : Http;

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(llm.TimeoutSeconds));

            // Versuch 1: mit response_format=json_object; manche lokale Provider
            // (Ollama, LM Studio, ...) kennen das Feld nicht -> Versuch 2 ohne.
            (HttpResponseMessage Resp, string Body) = await SendOnceAsync(http, url, llm, userPrompt, withResponseFormat: true, cts.Token);
            if (!Resp.IsSuccessStatusCode &&
                (int)Resp.StatusCode is 400 or 404 or 415 or 422)
            {
                Resp.Dispose();
                (Resp, _) = await SendOnceAsync(http, url, llm, userPrompt, withResponseFormat: false, cts.Token);
            }

            var body = await Resp.Content.ReadAsStringAsync(cts.Token);
            if (!Resp.IsSuccessStatusCode)
                return new LlmResult(false, 0, "", "", new(), new(), new(),
                    $"LLM-API Fehler {(int)Resp.StatusCode} bei {url}: {Truncate(body, 300)}");

            using var doc = JsonDocument.Parse(body);
            var content = doc.RootElement
                .GetProperty("choices")[0].GetProperty("message").GetProperty("content")
                .ToString();

            var parsed = JsonSerializer.Deserialize<LlmResponse>(ExtractJson(content), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (parsed is null)
                return new LlmResult(false, 0, "", "", new(), new(), new(), "LLM-Antwort nicht parsebar.");

            var findings = (parsed.Findings ?? new()).Select(f => new Finding
            {
                Category = f.Category,
                Description = f.Description,
                Weight = Math.Clamp(f.Weight, 0, 40)
            }).ToList();

            return new LlmResult(true, Math.Clamp(parsed.Score, 0, 100), parsed.RiskLevel ?? "",
                parsed.Summary ?? "", findings, parsed.Tips ?? new(), parsed.Actions ?? new(), null);
        }
        catch (OperationCanceledException)
        {
            return new LlmResult(false, 0, "", "", new(), new(), new(), $"LLM-Timeout nach {llm.TimeoutSeconds}s.");
        }
        catch (Exception ex)
        {
            return new LlmResult(false, 0, "", "", new(), new(), new(), "LLM-Fehler: " + ex.Message);
        }
    }

    private static async Task<(HttpResponseMessage Resp, string Body)> SendOnceAsync(
        HttpClient http, string url, LlmConfig llm, string userPrompt, bool withResponseFormat, CancellationToken ct)
    {
        object payload = withResponseFormat
            ? new
            {
                model = llm.Model,
                temperature = 0.1,
                response_format = new { type = "json_object" },
                messages = new object[]
                {
                    new { role = "system", content = SystemPrompt },
                    new { role = "user", content = userPrompt }
                }
            }
            : new
            {
                model = llm.Model,
                temperature = 0.1,
                messages = new object[]
                {
                    new { role = "system", content = SystemPrompt },
                    new { role = "user", content = userPrompt }
                }
            };

        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", llm.ApiKey);
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        var resp = await http.SendAsync(req, ct);
        return (resp, await resp.Content.ReadAsStringAsync(ct));
    }

    /// <summary>Verbindungs-/Konfig-Test für die Einstellungen: minimale Anfrage an den Endpoint.</summary>
    public static async Task<(bool Ok, string Message)> TestAsync(AppConfig config, CancellationToken ct = default)
    {
        var llm = config.Llm;
        if (!llm.Enabled) return (false, "KI-Analyse ist deaktiviert.");
        if (string.IsNullOrWhiteSpace(llm.ApiKey)) return (false, "Kein API-Key hinterlegt.");
        if (string.IsNullOrWhiteSpace(llm.Endpoint)) return (false, "Kein Endpoint hinterlegt.");

        var url = NormalizeEndpoint(llm.Endpoint);
        var http = IsLoopback(new UriBuilder(url).Host) ? HttpNoProxy : Http;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(Math.Min(llm.TimeoutSeconds, 30)));
            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", llm.ApiKey);
            req.Content = new StringContent(JsonSerializer.Serialize(new
            {
                model = llm.Model,
                max_tokens = 8,
                messages = new object[] { new { role = "user", content = "Antworte nur mit: OK" } }
            }), Encoding.UTF8, "application/json");

            using var resp = await http.SendAsync(req, cts.Token);
            var body = await resp.Content.ReadAsStringAsync(cts.Token);
            if (!resp.IsSuccessStatusCode)
                return (false, $"Fehler {(int)resp.StatusCode} bei {url}: {Truncate(body, 200)}");
            return (true, $"Verbunden: {url} (Modell '{llm.Model}') antwortet.");
        }
        catch (OperationCanceledException)
        {
            return (false, $"Timeout/Verbindungsabbruch bei {url}.");
        }
        catch (Exception ex)
        {
            return (false, $"Verbindungsfehler bei {url}: {ex.Message}");
        }
    }

    private static string BuildUserPrompt(ParsedEmail mail, AppConfig config)
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== E-MAIL METADATEN ===");
        sb.AppendLine($"Von:        {mail.From}");
        if (!string.IsNullOrWhiteSpace(mail.ReplyTo) && mail.ReplyTo != mail.From)
            sb.AppendLine($"Reply-To:    {mail.ReplyTo}");
        sb.AppendLine($"An:         {mail.To}");
        if (!string.IsNullOrWhiteSpace(mail.Cc)) sb.AppendLine($"Cc:         {mail.Cc}");
        sb.AppendLine($"Datum:      {mail.Date}");
        sb.AppendLine($"Betreff:    {mail.Subject}");
        sb.AppendLine($"Message-ID: {mail.MessageId}");

        var importantHeaders = new[] { "Authentication-Results", "Received-SPF", "X-Spam-Status", "X-Spam-Score",
            "X-Mailer", "List-Unsubscribe", "Return-Path", "DKIM-Signature" };
        sb.AppendLine("=== WICHTIGE HEADER ===");
        foreach (var h in importantHeaders)
        {
            foreach (var kv in mail.Headers)
                if (kv.Key.Equals(h, StringComparison.OrdinalIgnoreCase))
                    sb.AppendLine($"{kv.Key}: {Truncate(kv.Value, 300)}");
        }

        if (mail.Attachments.Count > 0)
        {
            sb.AppendLine("=== ANHAENGE ===");
            foreach (var a in mail.Attachments)
                sb.AppendLine($"- {a.FileName} ({a.ContentType}, {a.Size / 1024.0:F0} KB){(a.IsDangerous ? " [GEFÄHRLICHER TYP]" : "")}");
        }

        if (mail.Links.Count > 0)
        {
            sb.AppendLine("=== ENTHALTENE LINKS ===");
            foreach (var l in mail.Links.Take(20)) sb.AppendLine("- " + Truncate(l, 200));
        }

        sb.AppendLine("=== NACHRICHTENTEXT (gekuerzt) ===");
        sb.AppendLine(Truncate(mail.BodyPreview, 4000));

        if (HeuristicAnalyzer.IsTrustedSender(mail, config))
            sb.AppendLine("=== KONTEXT-HINWEIS ===\n" +
                "Die Absender-Domaene ist in der Konfiguration als vertrauenswürdig/intern hinterlegt " +
                "(oder identisch mit der Empfaenger-Domaene). Bewerte zurückhaltend: nur harte Indizien " +
                "(klarer Spoofing-Nachweis, ge faehrliche Anhaenge, Links auf bösartige/fremde Domains, " +
                "Kredenz- oder Zahlungsansaetze) gehen als Risiko ein. Fehlende SPF/DKIM/DMARC-Header, " +
                "formale Unregelmäßigkeiten oder neutrale Geschäftsinhalte sind bei vertrauenswuerdigen " +
                "Absendern KEIN Risikosignal und sollen den Score nicht erhoeHEN.");
        return sb.ToString();
    }

    private static string ExtractJson(string text)
    {
        text = text.Trim();
        if (text.StartsWith("```"))
        {
            var firstBrace = text.IndexOf('{');
            var lastBrace = text.LastIndexOf('}');
            if (firstBrace >= 0 && lastBrace > firstBrace)
                text = text[(firstBrace)..(lastBrace + 1)];
        }
        return text;
    }

    private static string Truncate(string s, int max) =>
        string.IsNullOrEmpty(s) || s.Length <= max ? s : s[..max] + " ...";
}