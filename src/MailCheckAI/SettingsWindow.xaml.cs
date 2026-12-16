using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MailCheckAI.Models;
using MailCheckAI.Services;

namespace MailCheckAI;

public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
        LoadValues();
    }

    private void LoadValues()
    {
        var c = ConfigService.Current;

        ChkLlmEnabled.IsChecked = c.Llm.Enabled;
        TxtEndpoint.Text = c.Llm.Endpoint;
        PwdApiKey.Password = c.Llm.ApiKey;
        TxtModel.Text = c.Llm.Model;
        TxtTimeout.Text = c.Llm.TimeoutSeconds.ToString();

        CmbMode.SelectedIndex = c.Sender.Mode == SenderMode.Smtp ? 1 : 0;
        _mapiAccountIndex = c.Sender.MapiAccountIndex;
        UpdateMapiHint();
        TxtSmtpHost.Text = c.Sender.Smtp.Host;
        TxtSmtpPort.Text = c.Sender.Smtp.Port.ToString();
        TxtSmtpUser.Text = c.Sender.Smtp.User;
        PwdSmtpPass.Password = c.Sender.Smtp.Password;
        TxtSmtpFrom.Text = c.Sender.Smtp.From;
        ChkSmtpSsl.IsChecked = c.Sender.Smtp.UseSsl;

        TxtAdminRecipient.Text = c.Admin.Recipient;
        CmbAutoSendLevel.SelectedIndex = Math.Clamp(c.Admin.EffectiveAutoSendLevel, 0, 3);
        ChkAttachOriginal.IsChecked = c.Admin.AttachOriginal;
        ChkAdviseDelete.IsChecked = c.Admin.AdviseDelete;

        TxtLow.Text = c.Threat.LowThreshold.ToString();
        TxtMedium.Text = c.Threat.MediumThreshold.ToString();
        TxtHigh.Text = c.Threat.HighThreshold.ToString();

        LlmInfo.Text = "Machine-Config (Admin): " + ConfigService.MachineConfigPath +
                       "\nUser-Config: " + ConfigService.UserConfigPath +
                       "\nDie User-Config überschreibt die Machine-Config.";
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        var c = ConfigService.Current.Clone();

        c.Llm.Enabled = ChkLlmEnabled.IsChecked == true;
        c.Llm.Endpoint = TxtEndpoint.Text.Trim();
        c.Llm.ApiKey = PwdApiKey.Password.Trim();
        c.Llm.Model = TxtModel.Text.Trim();
        int.TryParse(TxtTimeout.Text, out var t); c.Llm.TimeoutSeconds = t > 0 ? t : 90;

        c.Sender.Mode = CmbMode.SelectedIndex == 1 ? SenderMode.Smtp : SenderMode.Mapi;
        // ComboBox-Index 0 = "Standardkonto"; gespeichert wird -1 = Standard, sonst 0-basierter Konto-Index.
        // (Wenn noch keine Konten geladen wurden, bleibt der gespeicherte Wert erhalten.)
        c.Sender.MapiAccountIndex = CmbAccounts.Items.Count == 0
            ? _mapiAccountIndex
            : (CmbAccounts.SelectedIndex <= 0 ? -1 : CmbAccounts.SelectedIndex - 1);
        c.Sender.Smtp.Host = TxtSmtpHost.Text.Trim();
        int.TryParse(TxtSmtpPort.Text, out var p); c.Sender.Smtp.Port = p > 0 ? p : 587;
        c.Sender.Smtp.User = TxtSmtpUser.Text.Trim();
        c.Sender.Smtp.Password = PwdSmtpPass.Password;
        c.Sender.Smtp.From = TxtSmtpFrom.Text.Trim();
        c.Sender.Smtp.UseSsl = ChkSmtpSsl.IsChecked == true;

        c.Admin.Recipient = TxtAdminRecipient.Text.Trim();
        c.Admin.AutoSendLevel = CmbAutoSendLevel.SelectedIndex;
        c.Admin.AttachOriginal = ChkAttachOriginal.IsChecked == true;
        c.Admin.AdviseDelete = ChkAdviseDelete.IsChecked == true;

        int.TryParse(TxtLow.Text, out var lo); c.Threat.LowThreshold = lo > 0 ? lo : 10;
        int.TryParse(TxtMedium.Text, out var md); c.Threat.MediumThreshold = md > 0 ? md : 40;
        int.TryParse(TxtHigh.Text, out var hi); c.Threat.HighThreshold = hi > 0 ? hi : 80;

        if (c.Threat.LowThreshold >= c.Threat.MediumThreshold || c.Threat.MediumThreshold >= c.Threat.HighThreshold)
        {
            MessageBox.Show(this, "Die Schwellenwerte müssen aufsteigen: Gelb < Orange < Rot.",
                "MailCheckAI", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        ConfigService.SaveUserConfig(c);
        SaveStatus.Text = "Gespeichert.";
        DialogResult = true;
        Close();
    }

    private List<(string Display, string Address)> _mapiAccounts = new();
    private int _mapiAccountIndex = -1;

    private void UpdateMapiHint()
    {
        var hint = "MAPI sendet über das Outlook-Profil dieses Nutzers. Ist dort kein Konto eingerichtet, " +
                   "oder willst du ein bestimmtes Konto verwenden: unten Konten erkennen und wählen. " +
                   "Die SMTP-Felder werden nur im SMTP-Modus benutzt.";
        if (_mapiAccounts.Count == 0) hint += " (Noch keine Konten geladen.)";
        else hint += $"{_mapiAccounts.Count} Outlook-Konto(en) erkannt.";
        MapiHint.Text = hint;
    }

    private void BtnLoadAccounts_Click(object sender, RoutedEventArgs e)
    {
        BtnLoadAccounts.IsEnabled = false;
        MapiHint.Text = "Lese Outlook-Konten … (Outlook kann dabei kurz starten)";
        try
        {
            _mapiAccounts = MailSenderService.GetMapiAccounts();
            CmbAccounts.Items.Clear();
            CmbAccounts.Items.Add("Standardkonto des Outlook-Profiles");
            foreach (var (display, address) in _mapiAccounts)
                CmbAccounts.Items.Add(string.IsNullOrWhiteSpace(address) ? display : $"{display} <{address}>");

            int sel = _mapiAccountIndex >= 0 && _mapiAccountIndex < _mapiAccounts.Count ? _mapiAccountIndex + 1 : 0;
            CmbAccounts.SelectedIndex = sel;
            UpdateMapiHint();

            if (_mapiAccounts.Count == 0)
                MapiHint.Text = "Kein Outlook-Konto via COM erkannt. Outlook installieren/einrichten oder SMTP-Versand verwenden.";
        }
        finally
        {
            BtnLoadAccounts.IsEnabled = true;
        }
    }

    private async void BtnTestLlm_Click(object sender, RoutedEventArgs e)
    {
        // Test nutzt die aktuell im Formular eingetragenen Werte (noch nicht gespeichert).
        var c = ConfigService.Current.Clone();
        c.Llm.Enabled = ChkLlmEnabled.IsChecked == true;
        c.Llm.Endpoint = TxtEndpoint.Text.Trim();
        c.Llm.ApiKey = PwdApiKey.Password.Trim();
        c.Llm.Model = TxtModel.Text.Trim();
        int.TryParse(TxtTimeout.Text, out var t); c.Llm.TimeoutSeconds = t > 0 ? t : 90;

        BtnTestLlm.IsEnabled = false;
        LlmTestResult.Text = "Teste Verbindung…";
        LlmTestResult.Foreground = (Brush)FindResource("TextDim");
        try
        {
            var (ok, msg) = await LlmClient.TestAsync(c);
            LlmTestResult.Text = (ok ? "✔ " : "✘ ") + msg;
            LlmTestResult.Foreground = (Brush)FindResource(ok ? "RiskNone" : "RiskHigh");
        }
        finally
        {
            BtnTestLlm.IsEnabled = true;
        }
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}