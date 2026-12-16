using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using MailCheckAI.Models;
using MimeKit;

namespace MailCheckAI.Services;

/// <summary>
/// Parst .eml/.mime Dateien (MimeKit) und .msg Dateien (über Outlook COM, falls installiert).
/// </summary>
public static class EmailParser
{
    public static ParsedEmail Parse(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        return ext switch
        {
            ".msg" => ParseMsg(filePath),
            _ => ParseEml(filePath)
        };
    }

    // ---------- EML / MIME ----------
    public static ParsedEmail ParseEml(string filePath)
    {
        var mime = MimeKit.MimeMessage.Load(filePath);
        var mail = new ParsedEmail
        {
            Subject = mime.Subject is { Length: > 0 } ? mime.Subject : "(kein Betreff)",
            From = mime.From.FirstOrDefault()?.ToString() ?? "",
            ReplyTo = mime.ReplyTo.FirstOrDefault()?.ToString() ?? "",
            To = string.Join(", ", mime.To.Select(a => a.ToString())),
            Cc = string.Join(", ", mime.Cc.Select(a => a.ToString())),
            Date = mime.Date.ToString("dd.MM.yyyy HH:mm"),
            MessageId = mime.MessageId ?? "",
            RawHeaders = string.Join("\r\n", mime.Headers.Select(h => $"{h.Field}: {h.Value}"))
        };

        foreach (var h in mime.Headers)
            mail.Headers[h.Field] = h.Value;

        string? html = null;
        var sb = new StringBuilder();
        ExtractText(mime.Body!, sb, ref html);
        if (html != null && (sb.Length == 0 || html.Length > sb.Length * 2))
        {
            mail.IsHtml = true;
            mail.BodyText = StripHtml(html);
            CollectLinks(mail, html); // Links auch aus href-Attributen sammeln
        }
        else
        {
            mail.BodyText = sb.ToString();
            CollectLinks(mail);
        }

        foreach (var att in mime.Attachments.OfType<MimePart>())
        {
            long size = 0;
            try { size = att.Content?.Stream?.Length ?? 0; }
            catch { try { size = att.Content?.Open().Length ?? 0; } catch { } }

            var info = new AttachmentInfo
            {
                FileName = att.FileName ?? "unbenannt",
                ContentType = att.ContentType.MediaSubtype,
                Size = size
            };
            info.IsDangerous = IsDangerousExtension(info.FileName);
            mail.Attachments.Add(info);
        }

        CollectLinks(mail);
        return mail;
    }

    private static void ExtractText(MimeEntity entity, StringBuilder sb, ref string? html)
    {
        if (entity is TextPart tp)
        {
            if (tp.IsHtml && html is null) html = tp.Text;
            else if (!tp.IsHtml) sb.AppendLine(tp.Text);
        }
        else if (entity is Multipart multipart)
        {
            foreach (var part in multipart) ExtractText(part, sb, ref html);
        }
    }

    // ---------- MSG (Outlook COM) ----------
    public static ParsedEmail ParseMsg(string filePath)
    {
        var mail = new ParsedEmail();
        try
        {
            var outlookType = Type.GetTypeFromProgID("Outlook.Application");
            if (outlookType is null)
                throw new InvalidOperationException("Outlook/MAPI ist nicht installiert. Bitte .eml Datei verwenden.");

            dynamic outlook = Activator.CreateInstance(outlookType)!;
            dynamic ns = outlook.GetNamespace("MAPI");
            dynamic msg = ns.OpenSharedItem(filePath);

            mail.Subject = Safe(() => (string)msg.Subject) ?? "(kein Betreff)";
            mail.From = Safe(() => (string)msg.SenderEmailAddress) ?? "";
            mail.To = Safe(() => (string)msg.To) ?? "";
            mail.Cc = Safe(() => (string)msg.CC) ?? "";
            mail.Date = Safe(() => ((DateTime)msg.ReceivedTime).ToString("dd.MM.yyyy HH:mm")) ?? "";
            mail.BodyText = Safe(() => (string)msg.Body) ?? "";

            // Transport-Header (PR_TRANSPORT_MESSAGE_HEADERS = 0x007D)
            string? transportHeaders = null;
            try
            {
                dynamic pa = msg.PropertyAccessor;
                transportHeaders = Safe(() => (string)pa.GetProperty("http://schemas.microsoft.com/mapi/proptag/0x007D001E"));
            }
            catch { /* PropertyAccessor nicht verfuegbar */ }

            if (!string.IsNullOrWhiteSpace(transportHeaders))
            {
                mail.RawHeaders = transportHeaders;
                foreach (var line in transportHeaders.Split('\n'))
                {
                    var idx = line.IndexOf(':');
                    if (idx > 0) mail.Headers[line[..idx].Trim()] = line[(idx + 1)..].Trim();
                }
            }

            // Anhaenge
            try
            {
                foreach (dynamic att in msg.Attachments)
                {
                    var name = Safe(() => (string)att.FileName) ?? "unbenannt";
                    var size = Safe(() => (long)att.Size) ?? 0;
                    mail.Attachments.Add(new AttachmentInfo
                    {
                        FileName = name,
                        ContentType = Path.GetExtension(name).TrimStart('.'),
                        Size = size,
                        IsDangerous = IsDangerousExtension(name)
                    });
                }
            }
            catch { /* keine Attachments */ }

            CollectLinks(mail);
            return mail;
        }
        catch (Exception ex)
        {
            // Fallback: als Text lesen (bei einfachen MSG-Dateien teilweise hilfreich)
            try
            {
                mail.Subject = "(msg-Konvertierung fehlgeschlagen)";
                mail.BodyText = "Die .msg-Datei konnte nicht über Outlook geöffnet werden: " + ex.Message +
                                "\r\n\r\nBitte die E-Mail als .eml exportieren (Outlook: Datei > Speichern unter).";
            }
            catch { mail.BodyText = ex.Message; }
            return mail;
        }
    }

    private static T? Safe<T>(Func<T> f) where T : struct
    { try { return f(); } catch { return null; } }
    private static string? Safe(Func<string?> f) { try { return f(); } catch { return null; } }

    // ---------- Helfer ----------
    private static readonly string[] DangerousExtensions =
    {
        ".exe", ".dll", ".scr", ".bat", ".cmd", ".com", ".pif", ".msi", ".vbs", ".vbe", ".js",
        ".jse", ".wsf", ".wsh", ".mshta", ".cpl", ".hta", ".jar", ".lnk", ".reg", ".ps1",
        ".iso", ".img", ".vhd", ".chm", ".zip", ".rar", ".7z", ".docm", ".xlsm", ".pptm",
        ".dotm", ".xll", ".one", ".url"
    };

    public static bool IsDangerousExtension(string fileName)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        return DangerousExtensions.Contains(ext);
    }

    // Doppelte Endungen wie "rechnung.pdf.exe"
    public static bool HasDoubleExtension(string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);
        return !string.IsNullOrEmpty(ext) && Path.GetExtension(name + ext).Contains('.') && ext.Length > 1
            && DangerousExtensions.Contains(Path.GetExtension(name).ToLowerInvariant());
    }

    public static void CollectLinks(ParsedEmail mail, string extraText = "")
    {
        var hay = mail.BodyText + "\n" + extraText;
        var matches = Regex.Matches(hay, @"https?://[^\s<>""']+", RegexOptions.IgnoreCase);
        foreach (Match m in matches)
        {
            var url = m.Value.TrimEnd('.', ',', ';', ')');
            if (!mail.Links.Contains(url)) mail.Links.Add(url);
        }
        // zusaetzlich: href-Attribute
        foreach (Match m in Regex.Matches(hay, "href=[\"']?(https?://[^\"'>\\s]+)", RegexOptions.IgnoreCase))
        {
            var url = m.Groups[1].Value;
            if (!mail.Links.Contains(url)) mail.Links.Add(url);
        }
    }

    public static string StripHtml(string html)
    {
        var text = Regex.Replace(html, @"<(br|p|div|tr)\s*/?>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "<[^>]+>", " ");
        text = System.Net.WebUtility.HtmlDecode(text);
        text = Regex.Replace(text, @"[ \t]{2,}", " ");
        return text.Trim();
    }
}