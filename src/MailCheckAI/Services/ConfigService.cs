using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using MailCheckAI.Models;

namespace MailCheckAI.Services;

/// <summary>
/// Geschichtete Konfiguration:
///  1. Defaults (im Code)
///  2. Machine-Wide:  C:\ProgramData\MailCheckAI\config.json  (vom Admin vorbereitet)
///  3. User:          %AppData%\MailCheckAI\config.json      (In-App-Editor)
/// Die User-Konfiguration gewinnt; leere Felder fallen auf die Machine-Konfiguration zurück.
/// </summary>
public static class ConfigService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static string MachineConfigPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "MailCheckAI", "config.json");

    public static string UserConfigPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MailCheckAI", "config.json");

    public static AppConfig Current { get; private set; } = new();

    public static void Load()
    {
        var config = new AppConfig();

        // 1) Defaults bleiben stehen. 2) Machine-Config (Admin)
        if (File.Exists(MachineConfigPath))
            Merge(config, LoadFile(MachineConfigPath));

        // App-Verzeichnis-Config (portabel, fürs Testing)
        var local = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        if (File.Exists(local))
            Merge(config, LoadFile(local));

        // 3) User-Config gewinnt
        if (File.Exists(UserConfigPath))
            Merge(config, LoadFile(UserConfigPath));

        Current = config;
    }

    public static void SaveUserConfig(AppConfig config)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(UserConfigPath)!);
        File.WriteAllText(UserConfigPath, JsonSerializer.Serialize(config, JsonOpts));
        Current = config;
    }

    private static AppConfig? LoadFile(string path)
    {
        try { return JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path), JsonOpts); }
        catch { return null; }
    }

    /// <summary>Ueberschreibt nur gesetzte (nicht-null/nicht-leere) Werte der Quelle.</summary>
    private static void Merge(AppConfig target, AppConfig? source)
    {
        if (source is null) return;
        if (!string.IsNullOrWhiteSpace(source.Llm.Endpoint)) target.Llm.Endpoint = source.Llm.Endpoint;
        if (!string.IsNullOrWhiteSpace(source.Llm.ApiKey)) target.Llm.ApiKey = source.Llm.ApiKey;
        if (!string.IsNullOrWhiteSpace(source.Llm.Model)) target.Llm.Model = source.Llm.Model;
        if (source.Llm.TimeoutSeconds > 0) target.Llm.TimeoutSeconds = source.Llm.TimeoutSeconds;
        target.Llm.Enabled = source.Llm.Enabled;

        target.Sender.Mode = source.Sender.Mode;
        if (!string.IsNullOrWhiteSpace(source.Sender.Smtp.Host)) target.Sender.Smtp.Host = source.Sender.Smtp.Host;
        if (source.Sender.Smtp.Port > 0) target.Sender.Smtp.Port = source.Sender.Smtp.Port;
        if (!string.IsNullOrWhiteSpace(source.Sender.Smtp.User)) target.Sender.Smtp.User = source.Sender.Smtp.User;
        if (!string.IsNullOrWhiteSpace(source.Sender.Smtp.Password)) target.Sender.Smtp.Password = source.Sender.Smtp.Password;
        if (!string.IsNullOrWhiteSpace(source.Sender.Smtp.From)) target.Sender.Smtp.From = source.Sender.Smtp.From;
        target.Sender.Smtp.UseSsl = source.Sender.Smtp.UseSsl;

        if (!string.IsNullOrWhiteSpace(source.Admin.Recipient)) target.Admin.Recipient = source.Admin.Recipient;
        // null = im User-Config nicht gesetzt -> Machine-Wert bleibt gueltig
        target.Admin.AutoSendLevel = source.Admin.AutoSendLevel;
        target.Admin.AttachOriginal = source.Admin.AttachOriginal;
        target.Admin.AdviseDelete = source.Admin.AdviseDelete;

        if (source.Threat.HighThreshold > 0) target.Threat.HighThreshold = source.Threat.HighThreshold;
        if (source.Threat.MediumThreshold > 0) target.Threat.MediumThreshold = source.Threat.MediumThreshold;
        if (source.Threat.LowThreshold > 0) target.Threat.LowThreshold = source.Threat.LowThreshold;
    }
}