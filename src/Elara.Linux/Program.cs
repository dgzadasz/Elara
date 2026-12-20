using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Elara.Core;

namespace Elara;

public static class Program
{
    public static string[] Args { get; private set; } = [];
    public static string? CaptureDir { get; private set; }

    static string? Arg(string name) { var i = Array.IndexOf(Args, name); return i >= 0 && i + 1 < Args.Length ? Args[i + 1] : null; }
    public static bool Has(string flag) => Args.Contains(flag);

    [STAThread]
    public static int Main(string[] args)
    {
        Args = args;
        if (Has("--version")) { Console.WriteLine($"ELARA {AppInfo.V}"); return 0; }
        if (Has("--help")) { Console.WriteLine(Help); return 0; }

        L.Apply(Arg("--lang") ?? Settings.Current.Language);
        CaptureDir = Arg("--capture");
        if (Has("--setup") || Has("--uninstall") || Has("--update")) Log.Folder = Path.Combine(Path.GetTempPath(), "elara-setup");

        if (HandOff() is { } code) return code;
        if (Has("--silent")) return RunSilent();
        if (Has("--selftest")) return SelfTest.Run();

        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("unhandled", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => { Log.Error("task", e.Exception); e.SetObserved(); };
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    /// <summary>
    /// A single-file program reads parts of itself from disk while it runs, so the uninstaller can't
    /// delete the copy it runs from. It continues from a temporary copy, which removes itself at the end.
    /// </summary>
    static int? HandOff()
    {
        if (!Has("--uninstall") || Has("--handoff") || !OperatingSystem.IsLinux()) return null;
        if (!Path.GetFullPath(Paths.Exe).StartsWith(Setup.Dir + "/")) return null;
        var dir = Paths.Dir(Path.Combine(Path.GetTempPath(), "elara-uninstall-" + Guid.NewGuid().ToString("N")[..8]));
        var copy = Path.Combine(dir, "elara");
        File.Copy(Paths.Exe, copy);
        File.SetUnixFileMode(copy, (UnixFileMode)0b111_101_101);
        var psi = new System.Diagnostics.ProcessStartInfo(copy) { UseShellExecute = false };
        foreach (var a in Args) psi.ArgumentList.Add(a);
        psi.ArgumentList.Add("--handoff");
        psi.Environment.Remove("APPIMAGE");
        using var p = System.Diagnostics.Process.Start(psi)!;
        if (!Has("--silent")) return 0;
        p.WaitForExit();
        return p.ExitCode;
    }

    /// <summary>The temporary uninstaller copy deletes its folder shortly after it exits.</summary>
    public static void CleanUpHandOff()
    {
        if (!Has("--handoff")) return;
        var dir = Path.GetDirectoryName(Environment.ProcessPath ?? "");
        if (dir is null || !Path.GetFileName(dir).StartsWith("elara-uninstall-")) return;
        Sh.Start("sh", "-c", $"sleep 3; rm -rf '{dir}'");
    }

    const string Help = """
        ELARA for Linux
          elara                     open ELARA
          elara --setup             install for this user (menu entry, launcher, shortcuts)
          elara --uninstall         remove ELARA (choose normal or complete)
          elara --version           print the version
        Silent (for scripts):
          elara --setup --silent [--no-menu] [--no-desktop] [--autostart] [--no-updates]
          elara --update <file> --silent
          elara --uninstall --silent --mode normal|complete [--restore]
        """;

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .WithInterFont()
        .With(new FontManagerOptions
        {
            DefaultFamilyName = "fonts:Inter#Inter",
            FontFallbacks = [new FontFallback { FontFamily = new FontFamily("Noto Sans") }, new FontFallback { FontFamily = new FontFamily("DejaVu Sans") }],
        })
        .With(new X11PlatformOptions { WmClass = "elara" })
        .LogToTrace();

    sealed class Sync<T>(Action<T> a) : IProgress<T> { public void Report(T v) => a(v); }

    static int RunSilent()
    {
        var progress = new Sync<(double, string)>(p => Console.WriteLine($"{p.Item1 * 100,3:0}% {p.Item2}"));
        try
        {
            if (Has("--uninstall"))
            {
                var mode = Arg("--mode") == "complete" ? UninstallMode.Complete : UninstallMode.Normal;
                foreach (var line in Setup.Uninstall(mode, Has("--restore"))) Console.WriteLine(line);
                CleanUpHandOff();
                return 0;
            }
            if (Arg("--update") is { } file)
            {
                Setup.UpdateAsync(file, progress).GetAwaiter().GetResult();
                return 0;
            }
            if (Has("--setup"))
            {
                if (Setup.Installed() is { } inv)
                {
                    var cmp = Setup.Compare(inv.Version);
                    if (cmp < 0) { Console.Error.WriteLine($"ELARA {inv.Version} is installed, which is newer than {AppInfo.V}. Nothing was changed."); return 1; }
                    if (cmp > 0) { Setup.UpdateAsync(Paths.Exe, progress).GetAwaiter().GetResult(); return 0; }
                }
                var bad = Setup.Requirements().Where(r => !r.Ok).Select(r => r.Message).ToList();
                if (bad.Count > 0) { Console.Error.WriteLine("Requirements not met: " + string.Join(", ", bad)); return 1; }
                Setup.InstallAsync(new InstallOptions
                {
                    MenuEntry = !Has("--no-menu"), DesktopShortcut = !Has("--no-desktop"), StartWithSystem = Has("--autostart"), AutoUpdates = !Has("--no-updates"),
                }, progress).GetAwaiter().GetResult();
                return 0;
            }
            Console.Error.WriteLine(Help);
            return 2;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            Log.Error("silent", ex);
            return 1;
        }
    }
}

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desk)
        {
            desk.ShutdownMode = ShutdownMode.OnMainWindowClose;
            if (Program.Has("--setup")) desk.MainWindow = new Installer.SetupWindow();
            else if (Program.Has("--uninstall")) desk.MainWindow = new Installer.UninstallWindow();
            else desk.MainWindow = new MainWindow();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
