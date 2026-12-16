using System.IO.Compression;
using MailCheckAI.Models;
using MailCheckAI.Services;

// Smoke-Test: laedt die echte User/Machine-Config (LLM falls konfiguriert)
ConfigService.Load();
var config = ConfigService.Current;
Console.WriteLine($"LLM aktiv: {config.Llm.Enabled} | Endpoint: {config.Llm.Endpoint} -> {LlmClient.NormalizeEndpoint(config.Llm.Endpoint)}");
if (string.IsNullOrEmpty(config.Admin.Recipient)) config.Admin.Recipient = "it-admin@example.com";

var files = GetFiles(args.Length > 0 ? args[0] : ".");
if (files.Length == 0)
{
    Console.WriteLine("Keine .eml-Dateien gefunden.");
    return 1;
}

foreach (var file in files)
{
    Console.WriteLine("==================================================");
    Console.WriteLine("DATEI: " + Path.GetFileName(file));
    var result = await AnalysisOrchestrator.AnalyzeFileAsync(file, config);
    Console.WriteLine($"Score      : {result.Score}/100");
    Console.WriteLine($"Kategorie  : {result.CategoryLabel} ({result.Category})");
    Console.WriteLine($"Quelle     : {result.Source}");
    Console.WriteLine($"Von        : {result.Mail.From}");
    Console.WriteLine($"Betreff    : {result.Mail.Subject}");
    Console.WriteLine($"Anhänge    : {string.Join(", ", result.Mail.Attachments.Select(a => a.FileName))}");
    Console.WriteLine($"Links      : {result.Mail.Links.Count}");
    Console.WriteLine("Befunde:");
    foreach (var f in result.Findings)
        Console.WriteLine($"  [{f.Category}] (+{f.Weight}) {f.Description}");
    Console.WriteLine("Zusammenfassung: " + result.Summary);
    Console.WriteLine("Tipps:");
    foreach (var t in result.Tips) Console.WriteLine("  - " + t);
    Console.WriteLine("Massnahmen:");
    foreach (var a in result.Actions) Console.WriteLine("  - " + a);

    if (result.Category != RiskCategory.None)
    {
        var zip = CreateZipOnly(result);
        Console.WriteLine($"Evidence-ZIP : {zip} ({new FileInfo(zip).Length} Bytes)");
        File.Delete(zip);
    }
}
return 0;

static string[] GetFiles(string dir) =>
    Directory.GetFiles(dir, "*.eml", SearchOption.AllDirectories).OrderBy(f => f).ToArray();

static string CreateZipOnly(AnalysisResult r)
{
    // Nur ZIP-Erzeugung testen (kein Versand)
    var zipPath = Path.Combine(Path.GetTempPath(), $"SmokeTest_{Guid.NewGuid():N}.zip");
    using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
    {
        if (File.Exists(r.FilePath))
            archive.CreateEntryFromFile(r.FilePath, "Original" + Path.GetExtension(r.FilePath));
        var entry = archive.CreateEntry("Analysebericht.txt");
        using var w = new StreamWriter(entry.Open());
        w.WriteLine($"Score {r.Score}/100 – {r.CategoryLabel}");
    }
    return zipPath;
}