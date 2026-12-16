using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using MailCheckAI.Services;

namespace MailCheckAI;

public partial class App : Application
{
    private const string PipeName = "MailCheckAI_Pipe_4A7B";
    private static Mutex? _mutex;
    private static bool _ownsMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        _mutex = new Mutex(true, "MailCheckAI_SingleInstance", out bool createdNew);
        _ownsMutex = createdNew;

        if (!createdNew)
        {
            // Laufende Instanz: Argumente über Pipe übergeben
            try
            {
                using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
                client.Connect(2000);
                using var w = new StreamWriter(client, new UTF8Encoding(false));
                w.WriteLine(string.Join("\n", e.Args));
                w.Flush();
            }
            catch { /* Primary nicht erreichbar – normale Instanz starten */ }
            Shutdown();
            return;
        }

        ConfigService.Load();

        // Loopback-API fuer Outlook-Add-in / Skripte (nur 127.0.0.1)
        LoopbackApi.Start();

        // Pipe-Server: Dateiziehungen auf das Icon / Verknuepfungen_öffnen
        _ = Task.Run(async () =>
        {
            while (true)
            {
                try
                {
                    using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync();
                    using var r = new StreamReader(server, Encoding.UTF8);
                    var line = await r.ReadLineAsync();
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        var args = line.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                        Dispatcher.Invoke(() =>
                        {
                            var win = MailCheckAI.MainWindow.Instance;
                            win?.AnalyzeFromArgs(args);
                        });
                    }
                }
                catch { /* Instanz beendet */ }
            }
        });

        base.OnStartup(e);

        // Startschalter für Tests/Diagnose: Einstellungen direkt öffnen.
        if (e.Args.Any(a => a.Equals("--settings", StringComparison.OrdinalIgnoreCase)))
            new SettingsWindow().Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Nur freigeben, wenn dieser Prozess der Mutex-Besitzer ist
        // (Zweit-Instanzuebergabe per Pipe sonst mit Exception abgestuerzt).
        try { if (_ownsMutex) _mutex?.ReleaseMutex(); } catch { }
        base.OnExit(e);
    }
}