using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MailCheckAI.Models;
using MailCheckAI.Services;
using Microsoft.Win32;

namespace MailCheckAI;

public partial class MainWindow : Window
{
    public static MainWindow? Instance { get; private set; }

    private AnalysisResult? _current;
    private CancellationTokenSource? _cts;
    private readonly List<HistoryItem> _history = new();

    public MainWindow()
    {
        Instance = this;
        InitializeComponent();
        StartSpinner();

        // Verknuepfte Dateien (Desktop-Icon mit "Eigenschaft > Ziel: ... %1")
        if (Environment.GetCommandLineArgs().Length > 1)
            AnalyzeFromArgs(Environment.GetCommandLineArgs()[1..]);
    }

    // ---------------- Drag & Drop ----------------

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
        DropZone.BorderBrush = (System.Windows.Media.Brush)FindResource(
            e.Effects == DragDropEffects.Copy ? "Accent" : "BorderSoft");
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files)
            AnalyzeFromArgs(files);
    }

    private void BtnPickFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "E-Mail-Datei wählen",
            Filter = "E-Mail-Dateien (*.eml;*.msg;*.mime)|*.eml;*.msg;*.mime|Alle Dateien (*.*)|*.*",
            Multiselect = true
        };
        if (dlg.ShowDialog(this) == true)
            AnalyzeFromArgs(dlg.FileNames);
    }

    // ---------------- Oeffentliche Einstiegspunkte ----------------

    public void AnalyzeFromArgs(string[] args)
    {
        var files = args
            .Where(a => !string.IsNullOrWhiteSpace(a) && File.Exists(a))
            .Where(a => new[] { ".eml", ".msg", ".mime", ".txt" }.Contains(Path.GetExtension(a).ToLowerInvariant()))
            .Distinct()
            .ToList();

        foreach (var f in files) _ = AnalyzeFileAsync(f);
        if (files.Count > 0) Activate();
    }

    private async Task AnalyzeFileAsync(string filePath)
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();

        Placeholder.Visibility = Visibility.Collapsed;
        ResultScroll.Visibility = Visibility.Collapsed;
        AnalyzingPanel.Visibility = Visibility.Visible;
        AnalyzingFile.Text = Path.GetFileName(filePath);
        SetStatus("Pruefe: " + Path.GetFileName(filePath));
        DropHint.Text = "";

        try
        {
            var progress = new Progress<string>(msg => Dispatcher.Invoke(() => AnalyzingText.Text = msg));
            var result = await AnalysisOrchestrator.AnalyzeFileAsync(filePath, ConfigService.Current, progress, _cts.Token);
            ShowResult(result);
        }
        catch (Exception ex)
        {
            AnalyzingPanel.Visibility = Visibility.Collapsed;
            Placeholder.Visibility = Visibility.Visible;
            SetStatus("Fehler bei der Analyse: " + ex.Message);
            MessageBox.Show(this, "Die Datei konnte nicht analysiert werden:\n\n" + ex.Message,
                "MailCheckAI", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ---------------- Ergebnis anzeigen ----------------

    private void ShowResult(AnalysisResult result)
    {
        _current = result;
        AnalyzingPanel.Visibility = Visibility.Collapsed;
        ResultScroll.Visibility = Visibility.Visible;
        ResultScroll.ScrollToTop();

        var (brush, icon, sub) = result.Category switch
        {
            RiskCategory.High => ((SolidColorBrush)FindResource("RiskHigh"), "\uE7BA",
                "Bitte nicht öffnen! Diese E-Mail hoechstwahrscheinlich gefährlich (Phishing/Malware/Betrug)."),
            RiskCategory.Medium => ((SolidColorBrush)FindResource("RiskMedium"), "\uE7BA",
                "Vorsicht! Diese E-Mail enthaelt mehrere unsichere Indikatoren."),
            RiskCategory.Low => ((SolidColorBrush)FindResource("RiskLow"), "\uE7BA",
                "Diese E-Mail wirkt unauffaellig, einige kleine Auffaelligkeiten wurden gefunden."),
            _ => ((SolidColorBrush)FindResource("RiskNone"), "\uE73E",
                "Diese E-Mail wirkt sicher. Keine bedrohlichen Muster erkannt.")
        };

        RiskBanner.Background = brush;
        RiskIcon.Text = icon;
        RiskIcon.Foreground = Brushes.White;
        RiskLabel.Text = result.CategoryLabel;
        RiskLabel.Foreground = Brushes.White;
        RiskSub.Text = sub;
        RiskSub.Foreground = Brushes.White;
        ScoreText.Text = result.Score.ToString();
        ScoreText.Foreground = Brushes.White;
        ScoreBar.Foreground = brush;
        ScoreBar.Value = result.Score;
        ScoreSource.Text = "Analyse: " + result.Source;

        InfoFrom.Text = string.IsNullOrWhiteSpace(result.Mail.From) ? "(unbekannt)" : result.Mail.From;
        InfoDate.Text = string.IsNullOrWhiteSpace(result.Mail.Date) ? "(unbekannt)" : result.Mail.Date;
        InfoSubject.Text = result.Mail.Subject;
        var extras = new List<string>();
        if (result.Mail.Attachments.Count > 0)
            extras.Add(result.Mail.Attachments.Count + " Anhang/Anhänge: " +
                       string.Join(", ", result.Mail.Attachments.Select(a => a.FileName).Take(5)));
        if (result.Mail.Links.Count > 0)
            extras.Add(result.Mail.Links.Count + " Link(s)");
        if (!string.IsNullOrWhiteSpace(result.Mail.ReplyTo) &&
            HeuristicAnalyzer.ExtractAddress(result.Mail.ReplyTo) != HeuristicAnalyzer.ExtractAddress(result.Mail.From))
            extras.Add("Reply-To weicht ab: " + result.Mail.ReplyTo);
        InfoExtras.Text = extras.Count > 0 ? string.Join("  •  ", extras) : "Keine Anhaenge oder Links enthalten";

        SummaryText.Text = result.Summary;

        FindingsList.ItemsSource = result.Findings;
        FindingsCard.Visibility = result.Findings.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        TipsList.ItemsSource = result.Tips;
        ActionsList.ItemsSource = result.Actions;

        // Admin-Aktion: nur bei Risiko A/B/C
        bool needsAdmin = result.Category != RiskCategory.None;
        AdminActionCard.Visibility = needsAdmin ? Visibility.Visible : Visibility.Collapsed;
        SendStatusText.Text = "";

        if (needsAdmin)
        {
            var cfg = ConfigService.Current;
            if (string.IsNullOrWhiteSpace(cfg.Admin.Recipient))
            {
                AdminActionText.Text = "Keine IT-Empfaengeradresse konfiguriert. Bitte unter Einstellungen hinterlegen.";
                BtnSendAdmin.IsEnabled = true;
            }
            else if (AutoSendAtLevel(cfg, result))
            {
                AdminActionText.Text = $"Automatische Meldung an IT-Admin ({cfg.Admin.Recipient}) wird gesendet ...";
                _ = SendToAdminAsync(true);
            }
            else
            {
                AdminActionText.Text = $"Meldung an IT-Admin ({cfg.Admin.Recipient}) mit ZIP der Original-Mail.";
            }
        }

        // Verlauf
        _history.Insert(0, new HistoryItem
        {
            Display = $"{result.CategoryLabel} – {Trunc(result.Mail.Subject, 42)}",
            Brush = brush,
            FilePath = result.FilePath,
            Result = result
        });
        if (_history.Count > 50) _history.RemoveAt(_history.Count - 1);
        HistoryList.ItemsSource = null;
        HistoryList.ItemsSource = _history;

        SetStatus($"Fertig: {result.CategoryLabel} (Score {result.Score}/100) – {Path.GetFileName(result.FilePath)}");
    }

    /// <summary>Prueft, ob das Ergebnis die konfigurierte Auto-Versand-Schwelle erreicht.</summary>
    private static bool AutoSendAtLevel(AppConfig cfg, AnalysisResult result)
    {
        int level = cfg.Admin.EffectiveAutoSendLevel;
        if (level <= 0) return false; // 0 = nie
        // Severity-Rang: A/Rot=3, B/Orange=2, C/Gelb=1, D=0
        int rank = 3 - (int)result.Category;
        return rank >= level;
    }

    // ---------------- Admin-Versand ----------------

    private async void BtnSendAdmin_Click(object sender, RoutedEventArgs e) => await SendToAdminAsync(false);

    private async Task SendToAdminAsync(bool automatic)
    {
        if (_current is null) return;
        BtnSendAdmin.IsEnabled = false;
        SetStatus("Sende Meldung an IT-Admin ...");

        var (success, error) = await Task.Run(() => MailSenderService.SendAdminMail(_current, ConfigService.Current));

        _current.AdminMailSent = success;
        _current.AdminMailError = error;

        if (success)
        {
            SendStatusText.Foreground = (Brush)FindResource("RiskNone");
            SendStatusText.Text = (automatic ? "Automatisch gesendet: " : "Gesendet: ") +
                $"Meldung inkl. ZIP (Original + Bericht) an IT-Admin ({ConfigService.Current.Admin.Recipient}).";
            SetStatus("IT-Admin wurde benachrichtigt.");
        }
        else
        {
            SendStatusText.Foreground = (Brush)FindResource("RiskHigh");
            SendStatusText.Text = "Versand fehlgeschlagen: " + error +
                (automatic ? " — bitte manuell über die Schaltflaeche senden oder Einstellungen prüfen." : "");
            SetStatus("Admin-Versand fehlgeschlagen: " + error);
        }
        BtnSendAdmin.IsEnabled = true;
    }

    // ---------------- Verlauf ----------------

    private void HistoryList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (HistoryList.SelectedItem is HistoryItem item)
            ShowResult(item.Result);
    }

    // ---------------- Einstellungen ----------------

    private void BtnSettings_Click(object sender, RoutedEventArgs e)
    {
        var win = new SettingsWindow { Owner = this };
        win.ShowDialog();
        ConfigService.Load();
        SetStatus("Konfiguration neu geladen. " + DescribeConfig());
    }

    private string DescribeConfig()
    {
        var c = ConfigService.Current;
        var ki = c.Llm.Enabled && !string.IsNullOrWhiteSpace(c.Llm.ApiKey) ? $"KI aktiv ({c.Llm.Model})" : "KI deaktiviert (nur Heuristik)";
        var versand = c.Sender.Mode == SenderMode.Mapi ? "MAPI/Outlook" :
            string.IsNullOrWhiteSpace(c.Sender.Smtp.Host) ? "MAPI/Outlook (SMTP nicht konfiguriert)" : "SMTP " + c.Sender.Smtp.Host;
        var admin = string.IsNullOrWhiteSpace(c.Admin.Recipient) ? "KEINE Admin-Adresse!" : "Admin: " + c.Admin.Recipient;
        return $"{ki} | Versand: {versand} | {admin}";
    }

    // ---------------- Helfer ----------------

    private void SetStatus(string text) => StatusText.Text = text;

    private void StartSpinner()
    {
        var anim = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.6))
        {
            RepeatBehavior = RepeatBehavior.Forever
        };
        SpinTransform.BeginAnimation(RotateTransform.AngleProperty, anim);
    }

    private static string Trunc(string s, int n) => s.Length <= n ? s : s[..n] + "...";

    private class HistoryItem
    {
        public string Display { get; set; } = "";
        public Brush Brush { get; set; } = Brushes.Gray;
        public string FilePath { get; set; } = "";
        public AnalysisResult Result { get; set; } = new();
    }
}