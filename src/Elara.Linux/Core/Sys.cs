using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Elara.Core;

/// <summary>Where ELARA keeps things, following the XDG base directory spec.</summary>
public static class Paths
{
    static string Xdg(string var, string fallback)
    {
        var v = Environment.GetEnvironmentVariable(var);
        return string.IsNullOrWhiteSpace(v) ? Path.Combine(Home, fallback) : v;
    }

    public static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static string Config => Dir(Path.Combine(Xdg("XDG_CONFIG_HOME", ".config"), "elara"));
    public static string Data => Dir(Path.Combine(Xdg("XDG_DATA_HOME", ".local/share"), "elara"));
    public static string Cache => Dir(Path.Combine(Xdg("XDG_CACHE_HOME", ".cache"), "elara"));
    public static string DataHome => Xdg("XDG_DATA_HOME", ".local/share");
    public static string ConfigHome => Xdg("XDG_CONFIG_HOME", ".config");
    public static string Wallpapers => Dir(Path.Combine(Data, "wallpapers"));
    public static string Logs => Dir(Path.Combine(Data, "logs"));

    /// <summary>The program file itself. An AppImage reports its mount point, so prefer $APPIMAGE.</summary>
    public static string Exe => Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } a ? a : Environment.ProcessPath ?? "elara";

    public static string Dir(string p) { Directory.CreateDirectory(p); return p; }
}

public static class Log
{
    static readonly object Gate = new();
    public static string? Folder { get; set; }
    public static void Info(string m) => Write("INFO", m);
    public static void Warn(string m) => Write("WARN", m);
    public static void Error(string m, Exception? ex = null) => Write("ERROR", ex is null ? m : $"{m}: {ex}");

    static void Write(string level, string m)
    {
        try
        {
            lock (Gate)
            {
                var dir = Paths.Dir(Folder ?? Paths.Logs);
                File.AppendAllText(Path.Combine(dir, $"elara-{DateTime.Now:yyyyMMdd}.log"), $"{DateTime.Now:HH:mm:ss} {level} {m}{Environment.NewLine}");
            }
        }
        catch { }
    }
}

public sealed class Settings
{
    public string Language { get; set; } = "auto";
    public bool AutoUpdates { get; set; } = true;
    public DateTime? LastUpdateCheck { get; set; }
    public bool ReduceMotion { get; set; }
    public bool StartWithSystem { get; set; }
    public List<string> Favorites { get; set; } = [];
    public List<string> History { get; set; } = [];
    public string? ActiveTheme { get; set; }
    public Dictionary<string, string> DeviceImages { get; set; } = [];
    public List<WidgetState> Widgets { get; set; } = [];

    public static Settings Current { get; private set; } = Load();
    static string File_ => Path.Combine(Paths.Config, "settings.json");
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    static Settings Load()
    {
        try { if (File.Exists(File_)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(File_)) ?? new(); }
        catch (Exception ex) { Log.Warn($"settings unreadable, using defaults: {ex.Message}"); }
        return new();
    }

    public void Save()
    {
        try { File.WriteAllText(File_, JsonSerializer.Serialize(this, Json)); }
        catch (Exception ex) { Log.Error("settings save", ex); }
    }
}

public sealed class WidgetState
{
    public string Kind { get; set; } = "clock";
    public int X { get; set; } = 80;
    public int Y { get; set; } = 80;
}

/// <summary>Runs system tools. Everything ELARA changes on Linux goes through the desktop's own tools.</summary>
public static class Sh
{
    static readonly Dictionary<string, bool> Found = [];

    public static bool Has(string tool)
    {
        if (!OperatingSystem.IsLinux()) return false;
        lock (Found)
        {
            if (Found.TryGetValue(tool, out var f)) return f;
            var path = (Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin:/bin").Split(':');
            return Found[tool] = path.Any(p => File.Exists(Path.Combine(p, tool)));
        }
    }

    public static (int Code, string Out) Run(string file, params string[] args)
    {
        if (!Has(file)) return (127, "");
        try
        {
            var psi = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!;
            var o = p.StandardOutput.ReadToEndAsync();
            var e = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(15000)) { try { p.Kill(true); } catch { } return (124, ""); }
            if (p.ExitCode != 0) Log.Warn($"{file} {string.Join(' ', args)} → {p.ExitCode} {e.Result.Trim()}");
            return (p.ExitCode, o.Result.Trim());
        }
        catch (Exception ex) { Log.Warn($"{file}: {ex.Message}"); return (126, ""); }
    }

    public static async Task<(int Code, string Out)> RunAsync(string file, params string[] args)
        => await Task.Run(() => RunLong(file, args));

    /// <summary>Like Run, without the 15 second limit (package installs).</summary>
    static (int, string) RunLong(string file, string[] args)
    {
        if (!Has(file)) return (127, "");
        var psi = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var o = p.StandardOutput.ReadToEndAsync();
        var e = p.StandardError.ReadToEndAsync();
        p.WaitForExit();
        Log.Info($"{file} {string.Join(' ', args)} → {p.ExitCode} {e.Result.Trim()[..Math.Min(300, e.Result.Trim().Length)]}");
        return (p.ExitCode, o.Result.Trim());
    }

    public static void Open(string target)
    {
        try
        {
            if (OperatingSystem.IsLinux()) Process.Start(new ProcessStartInfo("xdg-open", target) { UseShellExecute = false });
            else Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex) { Log.Warn($"open {target}: {ex.Message}"); }
    }

    public static void Start(string file, params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(file) { UseShellExecute = false };
            foreach (var a in args) psi.ArgumentList.Add(a);
            Process.Start(psi);
        }
        catch (Exception ex) { Log.Warn($"start {file}: {ex.Message}"); }
    }
}

/// <summary>Embedded files shared with the Windows edition.</summary>
public static class Res
{
    static readonly Assembly Me = typeof(Res).Assembly;
    public static Stream Open(string path) => Me.GetManifestResourceStream(path) ?? throw new FileNotFoundException(path);
    public static bool Exists(string path) => Me.GetManifestResourceInfo(path) is not null;
    public static string Text(string path) { using var r = new StreamReader(Open(path)); return r.ReadToEnd(); }
}

public sealed record LanguageInfo(string Code, string Name, string English, bool Rtl, int Coverage);

/// <summary>
/// The same language files as the Windows edition: the English text is the key. The system language
/// comes from $LC_ALL / $LC_MESSAGES / $LANG, and the user can pick another one in Settings.
/// </summary>
public static class L
{
    static Dictionary<string, string> _table = [];
    public static List<LanguageInfo> All { get; } = LoadIndex();
    public static LanguageInfo Current { get; private set; } = All[0];

    static List<LanguageInfo> LoadIndex()
    {
        try
        {
            var arr = JsonNode.Parse(Res.Text("Languages/index.json"))!.AsArray();
            return arr.Select(n => new LanguageInfo((string)n!["code"]!, (string)n["name"]!, (string)n["english"]!, (bool)n["rtl"]!, (int)n["coverage"]!)).ToList();
        }
        catch { return [new("en", "English", "English", false, 100)]; }
    }

    public static string SystemCode()
    {
        var raw = new[] { "LC_ALL", "LC_MESSAGES", "LANG" }.Select(Environment.GetEnvironmentVariable).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v) && v != "C" && v != "POSIX");
        var name = raw is null ? CultureInfo.CurrentUICulture.Name : raw.Split('.')[0].Split('@')[0].Replace('_', '-');
        return Resolve(name);
    }

    static string Resolve(string name)
    {
        if (All.FirstOrDefault(l => l.Code.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } exact) return exact.Code;
        var lang = name.Split('-')[0];
        if (lang == "pt") return name.EndsWith("PT", StringComparison.OrdinalIgnoreCase) ? "pt-PT" : "pt-BR";
        return All.FirstOrDefault(l => l.Code.Split('-')[0].Equals(lang, StringComparison.OrdinalIgnoreCase))?.Code ?? "en";
    }

    public static void Apply(string setting)
    {
        var code = setting == "auto" ? SystemCode() : Resolve(setting);
        Current = All.FirstOrDefault(l => l.Code == code) ?? All[0];
        _table = [];
        if (Current.Code != "en")
        {
            try { _table = JsonSerializer.Deserialize<Dictionary<string, string>>(Res.Text($"Languages/{Current.Code}.json")) ?? []; }
            catch (Exception ex) { Log.Warn($"language {code}: {ex.Message}"); }
        }
    }

    public static string T(string english) => _table.TryGetValue(english, out var t) && t.Length > 0 ? t : english;
    public static string F(string english, params object[] args) => string.Format(T(english), args);
}

/// <summary>
/// Every desktop setting ELARA changes is recorded here with its previous value first, so
/// "Restore" can put the system back exactly as it was.
/// </summary>
public static class Journal
{
    static string File_ => Path.Combine(Paths.Config, "restore.json");

    public static Dictionary<string, string> Load()
    {
        try { if (File.Exists(File_)) return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(File_)) ?? []; }
        catch { }
        return [];
    }

    public static void Remember(string key, string previous)
    {
        var d = Load();
        if (d.ContainsKey(key)) return; // keep the oldest value: that is the user's own
        d[key] = previous;
        File.WriteAllText(File_, JsonSerializer.Serialize(d, new JsonSerializerOptions { WriteIndented = true }));
    }

    public static int Count => Load().Count;

    public static int RestoreAll()
    {
        int n = 0;
        foreach (var (key, value) in Load())
            if (DesktopEnv.RawSet(key, value)) n++;
        try { File.Delete(File_); } catch { }
        return n;
    }
}

public static class AppInfo
{
    public static Version Version { get; } = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 3, 0);
    public static string V => Version.ToString(3);
}
