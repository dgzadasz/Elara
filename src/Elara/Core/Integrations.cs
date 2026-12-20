using System.Diagnostics;
using Microsoft.Win32;

namespace Elara.Core;

/// <summary>A customization tool ELARA knows about, and what it found of it on this PC.</summary>
public sealed record Integration(
    string Name, string Purpose, string Publisher, string? WingetId, string? StoreUrl, string Homepage,
    string ElaraRoute, string ElaraLabel,
    bool Installed, string? UninstallCommand, string? Launcher)
{
    public bool CanInstall => WingetId is not null || StoreUrl is not null;
}

/// <summary>
/// Detects well known customization tools and installs, opens or removes them on request.
/// Installs go through winget (Windows Package Manager) from the publisher's own package, and only
/// after the user confirms; removal uses winget or the program's own uninstaller.
/// </summary>
public static class Integrations
{
    sealed record Known(string Match, string Name, string Purpose, string Publisher, string? Winget, string? Store, string Home, string Route, string RouteLabel);

    static readonly Known[] All =
    [
        new("TranslucentTB", "TranslucentTB", "Taskbar transparency and blur", "Charles Milette", "CharlesMilette.TranslucentTB", null, "https://github.com/TranslucentTB/TranslucentTB", "taskbar", "Taskbar"),
        new("Windhawk", "Windhawk", "Taskbar and Start mods (height, look, behavior)", "Ramen Software", "RamenSoftware.Windhawk", null, "https://windhawk.net/", "taskbar", "Taskbar"),
        new("Open-Shell", "Open-Shell", "Classic Start menu replacement", "Open-Shell", "Open-Shell.Open-Shell-Menu", null, "https://github.com/Open-Shell/Open-Shell-Menu", "start", "Start Menu"),
        new("StartAllBack", "StartAllBack", "Start menu and taskbar replacement (paid, trial available)", "StartIsBack", "StartIsBack.StartAllBack", null, "https://www.startallback.com/", "start", "Start Menu"),
        new("ExplorerPatcher", "ExplorerPatcher", "Taskbar and Start restoration", "valinet", "valinet.ExplorerPatcher", null, "https://github.com/valinet/ExplorerPatcher", "taskbar", "Taskbar"),
        new("Rainmeter", "Rainmeter", "Desktop skins and widgets", "Rainmeter", "Rainmeter.Rainmeter", null, "https://www.rainmeter.net/", "widgets", "Widgets"),
        new("Wallpaper Engine", "Wallpaper Engine", "Animated wallpapers (paid, sold on Steam)", "Wallpaper Engine Team", null, "steam://store/431960", "https://www.wallpaperengine.io/", "wallpapers", "Wallpapers"),
        new("Lively", "Lively Wallpaper", "Animated and video wallpapers", "rocksdanister", "rocksdanister.LivelyWallpaper", null, "https://www.rocksdanister.com/lively/", "wallpapers", "Wallpapers"),
    ];

    sealed record Entry(string Name, string? Uninstall, string? Icon, string? Location);

    public static List<Integration> Detect()
    {
        var entries = new List<Entry>();
        void Scan(RegistryKey root, string path)
        {
            using var k = root.OpenSubKey(path);
            if (k is null) return;
            foreach (var sub in k.GetSubKeyNames())
            {
                using var s = k.OpenSubKey(sub);
                if (s?.GetValue("DisplayName") is string n)
                    entries.Add(new(n, s.GetValue("QuietUninstallString") as string ?? s.GetValue("UninstallString") as string, s.GetValue("DisplayIcon") as string, s.GetValue("InstallLocation") as string));
            }
        }
        try
        {
            Scan(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            Scan(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall");
            Scan(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Uninstall");
        }
        catch (Exception ex) { Log.Warn($"integration scan: {ex.Message}"); }

        // Store apps register a package folder instead
        var packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
        string[] storeDirs = Directory.Exists(packages) ? Directory.GetDirectories(packages).Select(Path.GetFileName).OfType<string>().ToArray() : [];

        return All.Select(k =>
        {
            var e = entries.FirstOrDefault(x => x.Name.Contains(k.Match, StringComparison.OrdinalIgnoreCase));
            bool store = storeDirs.Any(d => d.Contains(k.Match.Replace(" ", ""), StringComparison.OrdinalIgnoreCase));
            return new Integration(k.Name, k.Purpose, k.Publisher, k.Winget, k.Store, k.Home, k.Route, k.RouteLabel,
                e is not null || store, e?.Uninstall, e is null && !store ? null : FindLauncher(k.Match, e));
        }).ToList();
    }

    /// <summary>The program's own Start menu shortcut, or the exe its uninstall entry points to.</summary>
    static string? FindLauncher(string match, Entry? e)
    {
        foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.Programs), Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms) })
        {
            try
            {
                var lnk = Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories)
                    .Where(f => Path.GetFileNameWithoutExtension(f).Contains(match, StringComparison.OrdinalIgnoreCase)
                             && !Path.GetFileName(f).Contains("uninstall", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(f => f.Length).FirstOrDefault();
                if (lnk is not null) return lnk;
            }
            catch { }
        }
        var icon = e?.Icon?.Split(',')[0].Trim('"');
        if (icon is not null && icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(icon) && !Path.GetFileName(icon).Contains("unins", StringComparison.OrdinalIgnoreCase)) return icon;
        return null;
    }

    public static bool WingetAvailable
    {
        get
        {
            var p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "winget.exe");
            return File.Exists(p);
        }
    }

    /// <summary>Installs through winget. Windows may show its own permission prompt. Returns winget's exit code.</summary>
    public static Task<int> InstallAsync(Integration i)
    {
        if (i.WingetId is null) throw new InvalidOperationException($"{i.Name} is not available through winget.");
        return Winget($"install --id {i.WingetId} -e --source winget --accept-package-agreements --accept-source-agreements --disable-interactivity");
    }

    /// <summary>Removes through winget when the package is known there, otherwise with the program's own uninstaller.</summary>
    public static async Task<int> UninstallAsync(Integration i)
    {
        if (i.WingetId is not null && WingetAvailable)
        {
            var code = await Winget($"uninstall --id {i.WingetId} -e --accept-source-agreements --disable-interactivity");
            if (code == 0) return 0;
        }
        if (i.UninstallCommand is null) throw new InvalidOperationException($"No uninstaller was found for {i.Name}. Remove it from Windows Settings → Apps.");
        var (file, args) = Split(i.UninstallCommand);
        using var p = Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true });
        if (p is null) return -1;
        await p.WaitForExitAsync();
        return p.ExitCode;
    }

    public static void Open(Integration i)
    {
        if (i.Launcher is null) throw new InvalidOperationException($"ELARA could not find how to start {i.Name}. Open it from Start.");
        Process.Start(new ProcessStartInfo(i.Launcher) { UseShellExecute = true });
    }

    public static void OpenStore(Integration i)
    {
        var target = i.StoreUrl ?? i.Homepage;
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
    }

    static async Task<int> Winget(string args)
    {
        Log.Info($"winget {args}");
        var psi = new ProcessStartInfo("winget", args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("winget could not be started.");
        var output = p.StandardOutput.ReadToEndAsync();
        await p.WaitForExitAsync();
        var text = await output;
        Log.Info($"winget exit {p.ExitCode}: {text[Math.Max(0, text.Length - 400)..].Replace('\r', ' ').Replace('\n', ' ')}");
        return p.ExitCode;
    }

    static (string File, string Args) Split(string command)
    {
        command = command.Trim();
        if (command.StartsWith('"'))
        {
            var end = command.IndexOf('"', 1);
            if (end > 0) return (command[1..end], command[(end + 1)..].Trim());
        }
        var exe = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe > 0 ? (command[..(exe + 4)], command[(exe + 4)..].Trim()) : (command, "");
    }
}
