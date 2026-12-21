using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Elara.Core;
using Elara.Setup;

namespace Elara;

public partial class App : Application
{
    Mutex? _single;

    public static bool StartMinimized { get; private set; }
    public static string? CaptureDir { get; private set; }
    public static string? ForcedLanguage { get; private set; }

    enum Mode { App, Setup, Uninstall, Update }

    protected override void OnStartup(StartupEventArgs e)
    {
        var args = e.Args;
        string? Arg(string name) { var i = Array.FindIndex(args, a => a.Equals(name, StringComparison.OrdinalIgnoreCase)); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        bool Has(string name) => args.Contains(name, StringComparer.OrdinalIgnoreCase);

        // every ELARA window gets Windows 11's rounded corners (ignored on Windows 10)
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, _) =>
        {
            if (sender is Window { AllowsTransparency: false } w)
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(w).Handle;
                int round = 2; // DWMWCP_ROUND
                if (hwnd != IntPtr.Zero) DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
            }
        }));

        StartMinimized = Has("--minimized");
        CaptureDir = Arg("--capture");
        if (Arg("--wallpaper-test") is { } wallVideo)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Elara.Deskspace.AnimatedWallpaper.SelfTest(wallVideo, Arg("--out") ?? Path.GetTempPath());
            return;
        }
        if (Arg("--stretch-test") is { } stretchOut) { File.WriteAllText(stretchOut, Elara.Core.Stretched.SelfTest()); Shutdown(0); return; }
        if (Arg("--ecosystem-test") is { } ecoOut) { File.WriteAllText(ecoOut, Elara.Core.Packages.SelfTest() + "\n" + Elara.Core.Diagnostics.Report(Elara.Core.Diagnostics.Run())); Shutdown(0); return; }
        if (Arg("--automation-test") is { } autoOut) { File.WriteAllText(autoOut, Elara.Core.Automations.SelfTest()); Shutdown(0); return; }
        if (Arg("--device-test") is { } devOut) { File.WriteAllText(devOut, Elara.DeviceHub.DeviceProfiles.SelfTest()); Shutdown(0); return; }
        if (Arg("--setup-test") is { } setupOut) { File.WriteAllText(setupOut, Elara.Deskspace.Setups.SelfTest()); Shutdown(0); return; }
        if (Arg("--overlay-test") is { } overlayOut)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Elara.Widgets.GameOverlay.SelfTest(overlayOut);
            return;
        }
        if (Arg("--convert-test") is { } convIn)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var outFile = Arg("--out")!;
            _ = Task.Run(async () =>
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                string result;
                try { await Elara.Deskspace.LiveGallery.ConvertAsync(convIn, outFile); result = $"ok {sw.Elapsed.TotalSeconds:0.0}s {new FileInfo(outFile).Length / 1024} KB"; }
                catch (Exception ex) { result = "failed: " + ex.Message; }
                File.WriteAllText(outFile + ".txt", result);
                Dispatcher.Invoke(() => Shutdown(0));
            });
            return;
        }
        if (Arg("--widgets-test") is { } widgetsOut) { File.WriteAllText(widgetsOut, Elara.Widgets.LifeServicesTest.Run()); Shutdown(0); return; }
        if (Arg("--frames-test") is { } framesOut) { File.WriteAllText(framesOut, Elara.Core.GameStatsTest.Run()); Shutdown(0); return; }
        ForcedLanguage = Arg("--lang");

        // the same executable is the app, its installer, its updater and its uninstaller
        var exeName = Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "");
        var mode = Has("--uninstall") ? Mode.Uninstall
                 : Has("--update") ? Mode.Update
                 : Has("--setup") || exeName.Contains("setup", StringComparison.OrdinalIgnoreCase) ? Mode.Setup
                 : Mode.App;
        if (mode != Mode.App) Log.Folder = Path.Combine(Path.GetTempPath(), "elara-setup");

        DispatcherUnhandledException += OnUiException;
        AppDomain.CurrentDomain.UnhandledException += (_, a) => Log.Error("unhandled", a.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, a) => { Log.Error("unobserved task", a.Exception); a.SetObserved(); };
        base.OnStartup(e);

        if (ForcedLanguage is not null || CaptureDir is not null) AppSettings.Current.Language = ForcedLanguage ?? "en";
        try { Loc.Init(); } catch (Exception ex) { Log.Error("language setup failed, using English", ex); }

        if (mode != Mode.App)
        {
            ShutdownMode = ShutdownMode.OnLastWindowClose;
            _single = new Mutex(true, @"Local\Elara.Setup", out bool firstSetup);
            if (!firstSetup && CaptureDir is null) { Shutdown(); return; }
            Log.Info($"setup {SetupEngine.CurrentLabel} started: {string.Join(' ', args)}");
            // the copy that continues an uninstall waits until the installed exe it came from is closed
            if (mode == Mode.Uninstall && int.TryParse(Arg("--wait"), out var parent)) WaitFor(parent);
            if (mode == Mode.Uninstall && HandOverToTempCopy()) { Shutdown(0); return; }
            if (Has("--silent")) { var code = RunSilent(mode, Arg, Has); Shutdown(code); return; }
            Window? w = mode switch
            {
                Mode.Uninstall => new UninstallWindow(SetupEngine.Detect()),
                Mode.Update => new UpdateWindow(Arg("--update") ?? "", int.TryParse(Arg("--wait"), out var pid) ? pid : 0),
                _ => new InstallWindow(Arg("--scope") == "all" ? InstallScope.AllUsers : null),
            };
            if (w is null) { Shutdown(); return; }
            MainWindow = w;
            w.Show();
            return;
        }

        _single = new Mutex(true, @"Local\Elara.SingleInstance", out bool first);
        if (!first && CaptureDir is null)
        {
            Shutdown();
            return;
        }

        Log.Info($"ELARA {typeof(App).Assembly.GetName().Version} starting on {SystemInfo.ProductName} build {SystemInfo.Build} (portable={AppPaths.IsPortable})");
        var window = new MainWindow();
        MainWindow = window;
        if (StartMinimized) window.WindowState = WindowState.Minimized;
        window.Show();
    }

    /// <summary>
    /// The uninstaller cannot delete the file it runs from, so when started from the installed folder it
    /// hands over to a temporary copy of itself, which waits for this process to exit.
    /// </summary>
    static bool HandOverToTempCopy()
    {
        var product = SetupEngine.Detect();
        if (product is null || CaptureDir is not null) return false;
        if (!Path.GetDirectoryName(SetupEngine.SelfPath)!.TrimEnd('\\').Equals(product.Directory.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return false;
        var copy = SetupEngine.CopyToTemp();
        var rest = string.Join(' ', Environment.GetCommandLineArgs().Skip(1).Select(a => a.Contains(' ') ? $"\"{a}\"" : a)) + $" --wait {Environment.ProcessId}";
        Process.Start(new ProcessStartInfo(copy, rest) { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
        return true;
    }

    /// <summary>
    /// Command line setup, for IT and scripts:
    ///   Elara.exe --setup --silent [--dir path] [--scope user|all] [--no-desktop] [--no-startmenu] [--autostart] [--no-updates]
    ///   Elara.exe --uninstall --silent [--mode normal|complete]
    ///   Elara.exe --update dir --silent
    /// Exit code 0 on success, 1 on failure (details in %TEMP%\elara-setup).
    /// </summary>
    int RunSilent(Mode mode, Func<string, string?> arg, Func<string, bool> has)
    {
        var log = new SyncProgress(s => Log.Info($"setup: {s.Title} - {s.Detail}"));
        try
        {
            switch (mode)
            {
                case Mode.Setup:
                {
                    var existing = SetupEngine.Detect();
                    if (existing is not null)
                    {
                        if (SetupEngine.Compare(SetupEngine.Current, existing.Version) < 0) throw new InvalidOperationException($"A newer version ({existing.Version.ToString(3)}) is installed.");
                        Task.Run(() => SetupEngine.UpdateAsync(existing.Directory, log)).GetAwaiter().GetResult();
                        return 0;
                    }
                    var scope = arg("--scope") == "all" ? InstallScope.AllUsers : InstallScope.CurrentUser;
                    var o = new InstallOptions
                    {
                        Scope = scope,
                        Directory = arg("--dir") ?? SetupEngine.DefaultDirectory(scope),
                        DesktopShortcut = !has("--no-desktop"),
                        StartMenuShortcut = !has("--no-startmenu"),
                        StartWithWindows = has("--autostart"),
                        AutoUpdates = !has("--no-updates"),
                    };
                    var failed = SetupEngine.CheckRequirements(o.Directory).Where(c => !c.Ok).ToList();
                    if (failed.Count > 0) throw new InvalidOperationException(string.Join("; ", failed.Select(f => $"{f.Check}: {f.Detail}")));
                    Task.Run(() => SetupEngine.InstallAsync(o, log)).GetAwaiter().GetResult();
                    return 0;
                }
                case Mode.Update:
                    Task.Run(() => SetupEngine.UpdateAsync(arg("--update") ?? throw new ArgumentException("--update needs a folder"), log)).GetAwaiter().GetResult();
                    return 0;
                default:
                {
                    var product = SetupEngine.Detect() ?? throw new InvalidOperationException("ELARA is not installed.");
                    var m = arg("--mode") == "complete" ? UninstallMode.Complete : UninstallMode.Normal;
                    if (SetupEngine.RunningFrom(product.Directory).Count > 0 && !Task.Run(() => SetupEngine.CloseRunningAsync(product.Directory, TimeSpan.FromSeconds(20))).GetAwaiter().GetResult())
                        throw new InvalidOperationException("ELARA is still open.");
                    var report = SetupEngine.Uninstall(product, m, false, log);
                    foreach (var r in report) Log.Info("uninstall: " + r);
                    SetupEngine.ScheduleSelfCleanup(m == UninstallMode.Complete);
                    return 0;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error($"silent {mode} failed", ex);
            return 1;
        }
    }

    static void WaitFor(int pid)
    {
        try { using var p = Process.GetProcessById(pid); p.WaitForExit(20000); }
        catch (ArgumentException) { /* already closed */ }
    }

    /// <summary>Progress that reports on the calling thread (no UI to marshal to in silent mode).</summary>
    sealed class SyncProgress(Action<SetupStep> report) : IProgress<SetupStep>
    {
        public void Report(SetupStep value) => report(value);
    }

    void OnUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("ui exception", e.Exception);
        Notifications.Post("ELARA", "Unexpected error", e.Exception.Message);
        e.Handled = true;
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    protected override void OnExit(ExitEventArgs e)
    {
        Log.Info("ELARA closing");
        Elara.Core.FrameMonitor.Shutdown();
        _single?.Dispose();
        base.OnExit(e);
    }
}
