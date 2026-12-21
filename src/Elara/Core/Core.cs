using System.Collections.ObjectModel;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;

namespace Elara.Core;

public static class AppPaths
{
    public static bool IsPortable { get; }
    public static string Root { get; }

    static AppPaths()
    {
        var exeDir = AppContext.BaseDirectory;
        IsPortable = File.Exists(Path.Combine(exeDir, "portable.txt"));
        Root = IsPortable
            ? Path.Combine(exeDir, "data")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Elara");
        Directory.CreateDirectory(Root);
    }

    public static string Logs => Sub("logs");
    public static string Backups => Sub("backups");
    public static string Wallpapers => Sub("wallpapers");
    public static string ImportedWallpapers => Sub(Path.Combine("wallpapers", "library"));
    public static string Themes => Sub("themes");
    public static string Updates => Sub("updates");
    public static string DeviceImages => Sub("device-images");
    public static string SettingsFile => Path.Combine(Root, "settings.json");
    public static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Elara.exe");

    static string Sub(string name)
    {
        var p = Path.Combine(Root, name);
        Directory.CreateDirectory(p);
        return p;
    }
}

public static class Log
{
    static readonly object Gate = new();

    /// <summary>Setup, update and uninstall log here instead of the data folder (which an uninstall removes).</summary>
    public static string? Folder { get; set; }

    public static void Info(string msg) => Write("INFO", msg);
    public static void Warn(string msg) => Write("WARN", msg);
    public static void Error(string msg, Exception? ex = null) => Write("ERROR", ex is null ? msg : $"{msg} :: {ex}");

    static void Write(string level, string msg)
    {
        try
        {
            lock (Gate)
            {
                var dir = Folder ?? AppPaths.Logs;
                Directory.CreateDirectory(dir);
                var file = Path.Combine(dir, $"elara-{DateTime.Now:yyyy-MM-dd}.log");
                File.AppendAllText(file, $"{DateTime.Now:HH:mm:ss.fff} [{level}] {msg}{Environment.NewLine}");
            }
        }
        catch { /* logging must never crash the app */ }
    }
}

public sealed class AppSettings
{
    public string ActiveMode { get; set; } = "";
    public string ActiveModeSnapshot { get; set; } = "";
    public bool StartWithWindows { get; set; }
    public bool DeviceNotifications { get; set; } = true;
    public bool BatteryNotifications { get; set; } = true;
    public List<int> BatteryThresholds { get; set; } = [50, 30, 20, 10];
    public List<string> KnownDevices { get; set; } = [];
    public List<Elara.DeviceHub.DeviceProfile> DeviceProfiles { get; set; } = [];
    public List<Elara.DeviceHub.ConnectionEvent> ConnectionHistory { get; set; } = [];
    public int ScanMinutes { get; set; } = 3;
    public Dictionary<string, string> DeviceImages { get; set; } = [];
    public List<string> LightweightVendors { get; set; } = [];
    /// <summary>Interface language code; empty follows the Windows display language.</summary>
    public string Language { get; set; } = "";

    // appearance
    public bool ReduceMotion { get; set; }
    public bool ReduceEffects { get; set; }

    // deskspace
    public List<Elara.Widgets.WidgetConfig> Widgets { get; set; } = [];
    public List<string> FavoriteWallpapers { get; set; } = [];
    public List<string> WallpaperHistory { get; set; } = [];
    public Elara.Deskspace.AnimatedSettings Animated { get; set; } = new();

    // performance
    public Elara.Widgets.OverlaySettings Overlay { get; set; } = new();
    public StretchedSettings Stretched { get; set; } = new();
    public string? LastPage { get; set; }
    public List<ElaraProfile> Profiles { get; set; } = [];
    public string? ActiveProfile { get; set; }
    public bool Quiet { get; set; }
    public List<InstalledPackage> Packages { get; set; } = [];
    public List<Automation> Automations { get; set; } = [];
    public List<AutomationRun> AutomationHistory { get; set; } = [];
    public List<Elara.Deskspace.DesktopSetup> Setups { get; set; } = [];
    public string? ActiveSetup { get; set; }
    public Elara.Deskspace.RotationSettings Rotation { get; set; } = new();
    public List<string> HomeOrder { get; set; } = [];
    public List<string> HomeHidden { get; set; } = [];
    public int MonitorIntervalSeconds { get; set; } = 2;
    public List<string> WinUtilSelection { get; set; } = [];
    public bool WinUtilRestorePoint { get; set; } = true;
    public DateTime? WinUtilLastRun { get; set; }
    public int? WinUtilLastCode { get; set; }

    // updates
    public string UpdateRepo { get; set; } = "dgzadasz/Elara";
    public bool AutoCheckUpdates { get; set; } = true;
    public DateTime? LastUpdateCheck { get; set; }

    public static AppSettings Current { get; } = Load();

    static AppSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.SettingsFile)) ?? new();
        }
        catch (Exception ex) { Log.Error("could not read settings, using defaults", ex); }
        return new();
    }

    public void Save()
    {
        try
        {
            File.WriteAllText(AppPaths.SettingsFile, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { Log.Error("could not save settings", ex); }
    }
}

public static class Startup
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool IsEnabled()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey);
        return k?.GetValue("Elara") is string;
    }

    public static void Set(bool enabled)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey, true);
        if (enabled) k.SetValue("Elara", $"\"{AppPaths.ExePath}\" --minimized");
        else k.DeleteValue("Elara", false);
        Log.Info($"start with windows = {enabled}");
    }
}

public sealed record ElaraNotification(DateTime Time, string Source, string Title, string Message)
{
    public string TimeLabel => Time.ToString("HH:mm");
}

public static class Notifications
{
    public static ObservableCollection<ElaraNotification> Items { get; } = [];
    public static event Action<ElaraNotification>? Posted;

    public static void Post(string source, string title, string message)
    {
        var n = new ElaraNotification(DateTime.Now, source, title, message);
        Log.Info($"notification [{source}] {title} - {message}");
        var app = Application.Current;
        if (app is null) return;
        app.Dispatcher.BeginInvoke(() =>
        {
            Items.Insert(0, n);
            while (Items.Count > 100) Items.RemoveAt(Items.Count - 1);
            Posted?.Invoke(n);
        });
    }
}
