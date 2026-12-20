using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using Microsoft.Win32;

namespace Elara.Core;

public sealed record ReleaseInfo(Version Version, string Tag, string Name, string Notes, string PageUrl, string? AssetName, string? AssetUrl, long AssetSize);

/// <summary>
/// Checks GitHub Releases of the configured repository. Nothing is downloaded or installed
/// without the user confirming it first.
/// </summary>
public static class UpdateManager
{
    static readonly HttpClient Http = CreateClient();

    public static Version Current => typeof(App).Assembly.GetName().Version ?? new Version(0, 0, 0);
    public static ReleaseInfo? Available { get; private set; }

    static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Elara-Updater/1.0");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    public static bool RepoLooksValid(string repo) =>
        repo.Count(ch => ch == '/') == 1 && !repo.StartsWith('/') && !repo.EndsWith('/') && !repo.Contains(' ');

    /// <returns>The newer release, or null when up to date.</returns>
    public static async Task<ReleaseInfo?> CheckAsync()
    {
        var repo = AppSettings.Current.UpdateRepo.Trim();
        if (!RepoLooksValid(repo)) throw new InvalidOperationException("Set the repository as owner/name first.");

        using var resp = await Http.GetAsync($"https://api.github.com/repos/{repo}/releases/latest");
        if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
            throw new InvalidOperationException("No published release was found for this repository yet.");
        resp.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V').Split('-')[0], out var version))
            throw new InvalidOperationException($"Release tag '{tag}' is not a version number.");

        string? assetName = null, assetUrl = null;
        long size = 0;
        if (root.TryGetProperty("assets", out var assets))
        {
            // prefer the installer, fall back to the portable zip
            foreach (var pick in new Func<string, bool>[] { n => n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && n.Contains("setup", StringComparison.OrdinalIgnoreCase),
                                                            n => n.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) })
            {
                foreach (var a in assets.EnumerateArray())
                {
                    var n = a.GetProperty("name").GetString() ?? "";
                    if (!pick(n)) continue;
                    assetName = n;
                    assetUrl = a.GetProperty("browser_download_url").GetString();
                    size = a.GetProperty("size").GetInt64();
                    break;
                }
                if (assetUrl is not null) break;
            }
        }

        AppSettings.Current.LastUpdateCheck = DateTime.Now;
        AppSettings.Current.Save();

        var info = new ReleaseInfo(version, tag, root.GetProperty("name").GetString() ?? tag,
            root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "",
            root.GetProperty("html_url").GetString() ?? "", assetName, assetUrl, size);

        Available = Normalize(version) > Normalize(Current) ? info : null;
        Log.Info($"update check: latest {tag}, current {Current}, update={(Available is not null)}");
        return Available;
    }

    static Version Normalize(Version v) => new(v.Major, Math.Max(v.Minor, 0), Math.Max(v.Build, 0));

    public static async Task<string> DownloadAsync(ReleaseInfo r, IProgress<double>? progress = null)
    {
        if (r.AssetUrl is null || r.AssetName is null) throw new InvalidOperationException("This release has no installer or zip attached.");
        if (!r.AssetUrl.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Refusing to download from outside github.com.");

        var target = Path.Combine(AppPaths.Updates, Path.GetFileName(r.AssetName));
        using var resp = await Http.GetAsync(r.AssetUrl, HttpCompletionOption.ResponseHeadersRead);
        resp.EnsureSuccessStatusCode();
        var total = resp.Content.Headers.ContentLength ?? r.AssetSize;
        await using var src = await resp.Content.ReadAsStreamAsync();
        await using var dst = File.Create(target);
        var buffer = new byte[81920];
        long read = 0;
        int n;
        while ((n = await src.ReadAsync(buffer)) > 0)
        {
            await dst.WriteAsync(buffer.AsMemory(0, n));
            read += n;
            if (total > 0) progress?.Report((double)read / total);
        }
        Log.Info($"update downloaded to {target}");
        return target;
    }

    /// <summary>Runs the installer or reveals the zip. Called only after the user confirmed.</summary>
    public static void Launch(string file)
    {
        if (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
            System.Windows.Application.Current.Shutdown();
        }
        else
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = true });
        }
    }

    public static void OpenPage(string url)
    {
        if (url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
}

public sealed record Integration(string Name, string Purpose, bool Installed);

/// <summary>Detects well known customization tools through the Windows uninstall registry. Read-only.</summary>
public static class Integrations
{
    static readonly (string match, string name, string purpose)[] Known =
    [
        ("TranslucentTB", "TranslucentTB", "Taskbar transparency and blur"),
        ("Windhawk", "Windhawk", "Taskbar and Start mods (height, look, behavior)"),
        ("Open-Shell", "Open-Shell", "Classic Start menu replacement"),
        ("StartAllBack", "StartAllBack", "Start menu and taskbar replacement"),
        ("ExplorerPatcher", "ExplorerPatcher", "Taskbar and Start restoration"),
        ("Rainmeter", "Rainmeter", "Desktop skins and widgets"),
        ("Wallpaper Engine", "Wallpaper Engine", "Animated wallpapers"),
        ("Lively Wallpaper", "Lively Wallpaper", "Animated and video wallpapers"),
    ];

    public static List<Integration> Detect()
    {
        var names = new List<string>();
        void Scan(RegistryKey root, string path)
        {
            using var k = root.OpenSubKey(path);
            if (k is null) return;
            foreach (var sub in k.GetSubKeyNames())
            {
                using var s = k.OpenSubKey(sub);
                if (s?.GetValue("DisplayName") is string n) names.Add(n);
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

        return Known.Select(k => new Integration(k.name, k.purpose,
            names.Any(n => n.Contains(k.match, StringComparison.OrdinalIgnoreCase)) ||
            storeDirs.Any(d => d.Contains(k.match.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)))).ToList();
    }
}
