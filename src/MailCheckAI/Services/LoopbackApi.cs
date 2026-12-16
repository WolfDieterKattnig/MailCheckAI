using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using MailCheckAI.Models;

namespace MailCheckAI.Services;

/// <summary>
/// Lokale Loopback-API (nur 127.0.0.1) fuer Outlook-Add-ins und Skripte:
///   GET  /health          -> Status
///   POST /analyze         -> Body = rohes .eml/.msg; Antwort = Analyse-JSON
/// Damit lassen sich Mails aus Outlook 365 pruefen, auch wenn Drag & Drop
/// von Microsoft gesperrt ist (Add-in sendet die Mail hierher).
/// </summary>
public static class LoopbackApi
{
    public const string Prefix = "http://127.0.0.1:8478/";

    public static void Start()
    {
        Task.Run(RunAsync);
    }

    private static async Task RunAsync()
    {
        HttpListener? listener = null;
        try
        {
            listener = new HttpListener();
            listener.Prefixes.Add(Prefix);
            listener.Start();
        }
        catch
        {
            return; // Port belegt oder Rechte fehlen – App bleibt nutzbar
        }

        while (listener.IsListening)
        {
            HttpListenerContext ctx;
            try { ctx = await listener.GetContextAsync(); }
            catch { break; }

            try
            {
                await HandleAsync(ctx);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"LoopbackApi Fehler: {ex.Message}");
                try { await WriteJsonAsync(ctx, 500, new { error = ex.Message }); } catch { }
            }
        }
    }

    private static async Task HandleAsync(HttpListenerContext ctx)
    {
        // CORS fuer Add-in-Panes (lokal, kein Datenabfluss nach aussen)
        ctx.Response.AddHeader("Access-Control-Allow-Origin", "*");
        ctx.Response.AddHeader("Access-Control-Allow-Headers", "Content-Type");

        if (ctx.Request.HttpMethod == "OPTIONS")
        {
            ctx.Response.StatusCode = 204;
            ctx.Response.Close();
            return;
        }

        string path = ctx.Request.Url?.AbsolutePath.TrimEnd('/').ToLowerInvariant() ?? "";

        if (ctx.Request.HttpMethod == "GET" && (path == "/health" || path == ""))
        {
            await WriteJsonAsync(ctx, 200, new
            {
                status = "ok",
                app = "MailCheckAI",
                version = "1.0.0",
                endpoints = new[] { "GET /health", "POST /analyze" }
            });
            return;
        }

        if (ctx.Request.HttpMethod == "POST" && path == "/analyze")
        {
            using var ms = new MemoryStream();
            await ctx.Request.InputStream.CopyToAsync(ms);
            byte[] bytes = ms.ToArray();
            if (bytes.Length == 0)
            {
                await WriteJsonAsync(ctx, 400, new { error = "Leerer Request-Body (erwartet rohes .eml/.msg)." });
                return;
            }

            string ext = GuessExtension(bytes);
            string tmp = Path.Combine(Path.GetTempPath(), $"MailCheckAI_api_{Guid.NewGuid():N}{ext}");
            await File.WriteAllBytesAsync(tmp, bytes);

            try
            {
                var config = ConfigService.Current;
                AnalysisResult result = await AnalysisOrchestrator.AnalyzeFileAsync(tmp, config);
                await WriteJsonAsync(ctx, 200, ToJson(result, tmp));
            }
            finally
            {
                try { File.Delete(tmp); } catch { }
            }
            return;
        }

        await WriteJsonAsync(ctx, 404, new { error = $"Unbekannter Endpoint: {ctx.Request.HttpMethod} {path}" });
    }

    private static string GuessExtension(byte[] bytes)
    {
        // .msg ist OLE (D0 CF 11 E0), .eml ist Text
        if (bytes.Length > 8 && bytes[0] == 0xD0 && bytes[1] == 0xCF && bytes[2] == 0x11 && bytes[3] == 0xE0)
            return ".msg";
        return ".eml";
    }

    private static object ToJson(AnalysisResult r, string sourcePath) => new
    {
        source = Path.GetFileName(sourcePath),
        score = r.Score,
        category = r.Category.ToString(),
        categoryLabel = r.CategoryLabel,
        summary = r.Summary,
        findings = r.Findings.Select(f => new { category = f.Category, description = f.Description, weight = f.Weight }),
        tips = r.Tips,
        actions = r.Actions,
        mail = new
        {
            subject = r.Mail.Subject,
            from = r.Mail.From,
            date = r.Mail.Date,
            attachments = r.Mail.Attachments.Select(a => new { name = a.FileName, type = a.ContentType, dangerous = a.IsDangerous }),
            links = r.Mail.Links.Take(20)
        }
    };

    private static async Task WriteJsonAsync(HttpListenerContext ctx, int code, object payload)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(payload, new JsonSerializerOptions { WriteIndented = false });
        ctx.Response.StatusCode = code;
        ctx.Response.ContentType = "application/json; charset=utf-8";
        ctx.Response.ContentLength64 = json.Length;
        await ctx.Response.OutputStream.WriteAsync(json);
        ctx.Response.Close();
    }
}