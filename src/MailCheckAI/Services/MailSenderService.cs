using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Mail;
using System.Text;
using MailCheckAI.Models;

namespace MailCheckAI.Services;

/// <summary>
/// Erzeugt den Analysebericht, packt Original + Bericht als ZIP und sendet die
/// Admin-Benachrichtigung via MAPI (Outlook, Standard) oder SMTP.
/// </summary>
public static class MailSenderService
{
    /// <summary>Erstellt ZIP mit Original-Mail + Bericht. Gibt PFAD zurück.</summary>
    public static string CreateEvidenceZip(AnalysisResult result)
    {
        var zipPath = Path.Combine(Path.GetTempPath(), $"MailCheckAI_{Guid.NewGuid():N}.zip");
        using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            // Original-Mail
            if (File.Exists(result.FilePath))
                archive.CreateEntryFromFile(result.FilePath, "Original" + Path.GetExtension(result.FilePath));

            // Analysebericht
            var reportEntry = archive.CreateEntry("Analysebericht.txt");
            using var w = new StreamWriter(reportEntry.Open(), new UTF8Encoding(true));
            w.WriteLine("MailCheckAI – Analysebericht");
            w.WriteLine("================================");
            w.WriteLine($"Geprüft am : {DateTime.Now:dd.MM.yyyy HH:mm:ss}");
            w.WriteLine($"Datei       : {Path.GetFileName(result.FilePath)}");
            w.WriteLine($"Score       : {result.Score}/100  ({result.CategoryLabel})");
            w.WriteLine($"Analyse     : {result.Source}");
            w.WriteLine();
            w.WriteLine("--- E-Mail-Info ---");
            w.WriteLine($"Von:        {result.Mail.From}");
            if (!string.IsNullOrWhiteSpace(result.Mail.ReplyTo)) w.WriteLine($"Reply-To:    {result.Mail.ReplyTo}");
            w.WriteLine($"An:         {result.Mail.To}");
            w.WriteLine($"Datum:      {result.Mail.Date}");
            w.WriteLine($"Betreff:    {result.Mail.Subject}");
            w.WriteLine();
            w.WriteLine("--- Befunde ---");
            foreach (var f in result.Findings)
                w.WriteLine($"[{f.Category}] {f.Description} (Gewicht {f.Weight})");
            w.WriteLine();
            w.WriteLine("--- Zusammenfassung ---");
            w.WriteLine(result.Summary);
            w.WriteLine();
            w.WriteLine("--- Tipps ---");
            foreach (var t in result.Tips) w.WriteLine("- " + t);
            w.WriteLine();
            w.WriteLine("--- Massnahmen ---");
            foreach (var a in result.Actions) w.WriteLine("- " + a);
        }
        return zipPath;
    }

    public static (bool Success, string Error) SendAdminMail(AnalysisResult result, AppConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.Admin.Recipient))
            return (false, "Keine Empfaengeradresse für die IT konfiguriert (Einstellungen öffnen).");

        var subject = BuildSubject(result);
        var body = BuildBody(result, config);

        string? zipPath = null;
        try
        {
            if (config.Admin.AttachOriginal && File.Exists(result.FilePath))
                zipPath = CreateEvidenceZip(result);

            return config.Sender.Mode switch
            {
                SenderMode.Smtp when !string.IsNullOrWhiteSpace(config.Sender.Smtp.Host) =>
                    SendViaSmtp(config, subject, body, zipPath),
                _ => SendViaMapi(config, subject, body, zipPath)
            };
        }
        finally
        {
            try { if (zipPath != null && File.Exists(zipPath)) File.Delete(zipPath); } catch { }
        }
    }

    private static string BuildSubject(AnalysisResult r)
    {
        var marker = r.Category switch
        {
            RiskCategory.High => "[HOHES RISIKO]",
            RiskCategory.Medium => "[MITTLERES RISIKO]",
            RiskCategory.Low => "[GERINGES RISIKO]",
            _ => "[INFO]"
        };
        return $"MailCheckAI {marker} Verdaechtige E-Mail zur Pruefung – Score {r.Score}/100";
    }

    private static string BuildBody(AnalysisResult r, AppConfig config)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Lieber Admin,");
        sb.AppendLine();
        sb.AppendLine("ich habe dieses verdächtige Mail bekommen und gelöscht.");
        sb.AppendLine("Kannst du es bitte trotzdem prüfen?");
        sb.AppendLine();
        sb.AppendLine($"MailCheckAI-Einschaetzung: {r.CategoryLabel} (Score {r.Score}/100, Analyse: {r.Source})");
        sb.AppendLine();
        sb.AppendLine("Betroffene E-Mail:");
        sb.AppendLine($"  Von:     {r.Mail.From}");
        sb.AppendLine($"  Betreff: {r.Mail.Subject}");
        sb.AppendLine($"  Datum:   {r.Mail.Date}");
        sb.AppendLine();
        if (!string.IsNullOrWhiteSpace(r.Summary))
        {
            sb.AppendLine("Zusammenfassung:");
            sb.AppendLine("  " + r.Summary);
            sb.AppendLine();
        }
        if (r.Findings.Count > 0)
        {
            sb.AppendLine("Befunde:");
            foreach (var f in r.Findings.Take(10))
                sb.AppendLine($"  - [{f.Category}] {f.Description}");
            sb.AppendLine();
        }
        if (config.Admin.AttachOriginal)
            sb.AppendLine("Die Original-Mail ist als ZIP (Original + Analysebericht) an diese E-Mail angehängt.");
        sb.AppendLine();
        sb.AppendLine($"-- Automated report by MailCheckAI auf {Environment.MachineName} ({DateTime.Now:dd.MM.yyyy HH:mm})");
        return sb.ToString();
    }

    // ---------- MAPI (Outlook COM) ----------

    /// <summary>
    /// Liest die in Outlook-Profil eingerichteten Konten (Anzeigename + SMTP-Adresse).
    /// Gibt leere Liste zurück, wenn kein Outlook / kein Konto vorhanden ist.
    /// </summary>
    public static List<(string Display, string Address)> GetMapiAccounts()
    {
        var result = new List<(string, string)>();
        try
        {
            var outlookType = Type.GetTypeFromProgID("Outlook.Application");
            if (outlookType is null) return result;
            dynamic outlook = Activator.CreateInstance(outlookType)!;
            dynamic accounts = outlook.Session.Accounts;
            for (int i = 1; i <= accounts.Count; i++)
            {
                dynamic acc = accounts.Item(i);
                string addr = "";
                try { addr = (string)acc.SmtpAddress; } catch { try { addr = acc.DisplayName; } catch { } }
                string disp = "";
                try { disp = (string)acc.DisplayName; } catch { disp = addr; }
                if (!string.IsNullOrWhiteSpace(addr) || !string.IsNullOrWhiteSpace(disp))
                    result.Add((string.IsNullOrWhiteSpace(disp) ? addr : disp, addr));
            }
        }
        catch { /* kein Outlook / COM nicht verfuegbar */ }
        return result;
    }

    private static (bool Success, string Error) SendViaMapi(AppConfig config, string subject, string body, string? zipPath)
    {
        try
        {
            var outlookType = Type.GetTypeFromProgID("Outlook.Application");
            if (outlookType is null)
                return (false, "Kein MAPI-Client (Outlook) installiert. Bitte SMTP in den Einstellungen konfigurieren.");

            dynamic outlook = Activator.CreateInstance(outlookType)!;

            // Konto prüfen: ohne eingerichtetes Konto schlaegt Send() mit
            // "Mailadresse nicht konfiguriert" fehl.
            int accountCount = 0;
            try { accountCount = (int)outlook.Session.Accounts.Count; } catch { }
            if (accountCount == 0)
                return (false, "MAPI: In deinem Outlook-Profil ist kein Mailkonto eingerichtet. " +
                               "Bitte in Outlook ein Konto einrichten ODER in den Einstellungen den SMTP-Versand verwenden.");

            dynamic mailItem = outlook.CreateItem(0); // olMailItem
            mailItem.To = config.Admin.Recipient; // Empfaenger: ohne sie wirft Outlook "Empfanger müssen angegeben werden"
            mailItem.Subject = subject;
            mailItem.Body = body;
            if (zipPath != null && File.Exists(zipPath))
                mailItem.Attachments.Add(zipPath);

            // Explizites Konto wählen, wenn in den Einstellungen eines gewählt wurde
            // (umgeht fehlendes/kaputtes Standardkonto).
            var idx = config.Sender.MapiAccountIndex;
            if (idx >= 0 && idx < accountCount)
            {
                try { mailItem.SendUsingAccount = outlook.Session.Accounts.Item(idx + 1); }
                catch { /* Standardkonto verwenden */ }
            }

            try
            {
                mailItem.Send(); // Senden ohne Rückfrage
            }
            catch (Exception sendEx)
            {
                // Zweiter Versuch mit explizitem (erstem) Konto
                try
                {
                    mailItem.SendUsingAccount = outlook.Session.Accounts.Item(1);
                    mailItem.Send();
                }
                catch
                {
                    return (false, "MAPI-Versand fehlgeschlagen: " + sendEx.Message +
                                   " – bitte prüfe das Outlook-Profil oder verwende SMTP.");
                }
            }
            return (true, "");
        }
        catch (Exception ex)
        {
            return (false, "MAPI-Versand fehlgeschlagen: " + ex.Message);
        }
    }

    // ---------- SMTP ----------
    private static (bool Success, string Error) SendViaSmtp(AppConfig config, string subject, string body, string? zipPath)
    {
        var smtp = config.Sender.Smtp;
        try
        {
            using var client = new SmtpClient(smtp.Host, smtp.Port)
            {
                EnableSsl = smtp.UseSsl,
                Timeout = 30000
            };
            if (!string.IsNullOrEmpty(smtp.User))
                client.Credentials = new NetworkCredential(smtp.User, smtp.Password);

            var from = !string.IsNullOrWhiteSpace(smtp.From) ? smtp.From : smtp.User;
            using var msg = new MailMessage(from, config.Admin.Recipient, subject, body)
            {
                IsBodyHtml = false
            };
            if (zipPath != null && File.Exists(zipPath))
                msg.Attachments.Add(new Attachment(zipPath));

            client.Send(msg);
            return (true, "");
        }
        catch (Exception ex)
        {
            return (false, "SMTP-Versand fehlgeschlagen: " + ex.Message);
        }
    }
}