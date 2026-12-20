using System.Windows;
using System.Windows.Threading;
using Elara.Core;

namespace Elara;

public partial class App : Application
{
    Mutex? _single;

    public static bool StartMinimized { get; private set; }
    public static string? CaptureDir { get; private set; }
    public static string? ForcedLanguage { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        for (int i = 0; i < e.Args.Length; i++)
        {
            if (e.Args[i] == "--minimized") StartMinimized = true;
            if (e.Args[i] == "--capture" && i + 1 < e.Args.Length) CaptureDir = e.Args[++i];
            if (e.Args[i] == "--lang" && i + 1 < e.Args.Length) ForcedLanguage = e.Args[++i];
        }

        _single = new Mutex(true, @"Local\Elara.SingleInstance", out bool first);
        if (!first && CaptureDir is null)
        {
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnUiException;
        AppDomain.CurrentDomain.UnhandledException += (_, a) => Log.Error("unhandled", a.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, a) => { Log.Error("unobserved task", a.Exception); a.SetObserved(); };

        Log.Info($"ELARA {typeof(App).Assembly.GetName().Version} starting on {SystemInfo.ProductName} build {SystemInfo.Build} (portable={AppPaths.IsPortable})");
        base.OnStartup(e);

        // documentation screenshots are English unless a language is asked for
        if (ForcedLanguage is not null || CaptureDir is not null) AppSettings.Current.Language = ForcedLanguage ?? "en";
        try { Loc.Init(); } catch (Exception ex) { Log.Error("language setup failed, using English", ex); }

        var window = new MainWindow();
        MainWindow = window;
        if (StartMinimized) window.WindowState = WindowState.Minimized;
        window.Show();
    }

    void OnUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("ui exception", e.Exception);
        Notifications.Post("ELARA", "Unexpected error", e.Exception.Message);
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log.Info("ELARA closing");
        _single?.Dispose();
        base.OnExit(e);
    }
}
