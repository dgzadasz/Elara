using System.IO.Compression;
using System.Text.Json;
using Elara.Core;

namespace Elara.Deskspace;

public sealed record WallpaperItem(string Path, string Title, string Collection, string Source);

/// <summary>
/// Only real files: wallpapers shipped with Windows and images the user imports.
/// Online collections are not bundled; they need a licensed source with attribution.
/// </summary>
public static class WallpaperLibrary
{
    static readonly string[] Extensions = [".jpg", ".jpeg", ".png", ".bmp", ".webp"];

    public static List<WallpaperItem> All()
    {
        var list = new List<WallpaperItem>();
        var windowsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Web", "Wallpaper");
        if (Directory.Exists(windowsDir))
        {
            foreach (var f in SafeFiles(windowsDir))
            {
                var folder = Path.GetFileName(Path.GetDirectoryName(f)) ?? "Windows";
                list.Add(new(f, Pretty(f), folder, "Windows"));
            }
        }
        foreach (var f in SafeFiles(AppPaths.ImportedWallpapers))
            list.Add(new(f, Pretty(f), "Imported", "Imported"));
        return list;
    }

    static IEnumerable<string> SafeFiles(string dir)
    {
        try
        {
            return Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories)
                .Where(f => Extensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .ToList();
        }
        catch (Exception ex)
        {
            Log.Warn($"wallpaper scan {dir}: {ex.Message}");
            return [];
        }
    }

    static string Pretty(string f)
    {
        var n = Path.GetFileNameWithoutExtension(f).Replace('_', ' ').Replace('-', ' ');
        return n.Length > 0 ? char.ToUpper(n[0]) + n[1..] : n;
    }

    public static int Import(IEnumerable<string> files)
    {
        int n = 0;
        foreach (var f in files)
        {
            if (!Extensions.Contains(Path.GetExtension(f).ToLowerInvariant())) continue;
            var target = Path.Combine(AppPaths.ImportedWallpapers, Path.GetFileName(f));
            if (File.Exists(target)) target = Path.Combine(AppPaths.ImportedWallpapers, $"{Path.GetFileNameWithoutExtension(f)}-{DateTime.Now:HHmmss}{Path.GetExtension(f)}");
            File.Copy(f, target);
            n++;
        }
        Log.Info($"imported {n} wallpapers");
        return n;
    }

    public static void Remove(WallpaperItem item)
    {
        if (item.Source != "Imported") return; // never delete Windows files
        File.Delete(item.Path);
        AppSettings.Current.FavoriteWallpapers.Remove(item.Path);
        AppSettings.Current.Save();
    }

    public static void Set(string path)
    {
        WinTweaks.SetWallpaper(path, WinTweaks.GetFit());
        var h = AppSettings.Current.WallpaperHistory;
        h.Remove(path);
        h.Insert(0, path);
        while (h.Count > 30) h.RemoveAt(h.Count - 1);
        AppSettings.Current.Save();
        Notifications.Post("Wallpapers", "Wallpaper changed", Path.GetFileName(path));
    }

    public static bool IsFavorite(string path) => AppSettings.Current.FavoriteWallpapers.Contains(path);

    public static void ToggleFavorite(string path)
    {
        var f = AppSettings.Current.FavoriteWallpapers;
        if (!f.Remove(path)) f.Insert(0, path);
        AppSettings.Current.Save();
    }
}

public sealed class ThemeManifest
{
    public string Format { get; set; } = "elara-theme";
    public int FormatVersion { get; set; } = 1;
    public string Name { get; set; } = "";
    public string Author { get; set; } = "";
    public string Version { get; set; } = "1.0.0";
    public DateTime Created { get; set; } = DateTime.Now;
    public bool Dark { get; set; }
    public bool Transparency { get; set; }
    public bool? CenterTaskbar { get; set; }
    public bool DesktopIcons { get; set; } = true;
    public bool AccentOnTaskbar { get; set; }
    public string? Wallpaper { get; set; }
}

public sealed record InstalledTheme(string Folder, ThemeManifest Manifest)
{
    public string? WallpaperPath => Manifest.Wallpaper is null ? null : Path.Combine(Folder, Manifest.Wallpaper);
}

/// <summary>
/// .elara packages are zip files holding a manifest and at most one image. They are data only:
/// anything else inside the archive makes the import fail. No code is ever executed from a theme.
/// </summary>
public static class ThemePackages
{
    const long MaxImageBytes = 40L * 1024 * 1024;
    static readonly string[] ImageExt = [".jpg", ".jpeg", ".png", ".bmp", ".webp"];

    public static void ExportCurrent(string file, string name, string author)
    {
        var m = new ThemeManifest
        {
            Name = name, Author = author,
            Dark = WinTweaks.SystemDark, Transparency = WinTweaks.Transparency,
            CenterTaskbar = SystemInfo.IsWindows11 ? WinTweaks.TaskbarCentered : null,
            DesktopIcons = WinTweaks.DesktopIconsVisible() ?? true,
            AccentOnTaskbar = WinTweaks.AccentOnTaskbar,
        };
        var wp = WinTweaks.GetWallpaper();
        if (File.Exists(file)) File.Delete(file);
        using var zip = ZipFile.Open(file, ZipArchiveMode.Create);
        if (wp is not null && File.Exists(wp) && ImageExt.Contains(Path.GetExtension(wp).ToLowerInvariant()))
        {
            m.Wallpaper = "wallpaper" + Path.GetExtension(wp).ToLowerInvariant();
            zip.CreateEntryFromFile(wp, m.Wallpaper);
        }
        var entry = zip.CreateEntry("manifest.json");
        using (var w = new StreamWriter(entry.Open()))
            w.Write(JsonSerializer.Serialize(m, new JsonSerializerOptions { WriteIndented = true }));
        Log.Info($"theme exported: {file}");
    }

    public static InstalledTheme Import(string file)
    {
        using var zip = ZipFile.OpenRead(file);
        var manifestEntry = zip.GetEntry("manifest.json") ?? throw new InvalidDataException("Not an ELARA theme: manifest.json is missing.");
        ThemeManifest m;
        using (var r = new StreamReader(manifestEntry.Open()))
            m = JsonSerializer.Deserialize<ThemeManifest>(r.ReadToEnd()) ?? throw new InvalidDataException("Manifest could not be read.");
        if (m.Format != "elara-theme" || m.FormatVersion != 1) throw new InvalidDataException("Unsupported theme format.");
        if (string.IsNullOrWhiteSpace(m.Name) || m.Name.Length > 60) throw new InvalidDataException("Theme name is missing or too long.");

        foreach (var e in zip.Entries)
        {
            if (e.FullName == "manifest.json") continue;
            bool allowed = e.FullName == m.Wallpaper && !e.FullName.Contains('/') && !e.FullName.Contains('\\')
                           && ImageExt.Contains(Path.GetExtension(e.FullName).ToLowerInvariant()) && e.Length <= MaxImageBytes;
            if (!allowed) throw new InvalidDataException($"Rejected file inside package: {e.FullName}");
        }

        var safe = string.Concat(m.Name.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' ? c : '_')).Trim();
        var folder = Path.Combine(AppPaths.Themes, safe);
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        Directory.CreateDirectory(folder);
        if (m.Wallpaper is not null) zip.GetEntry(m.Wallpaper)?.ExtractToFile(Path.Combine(folder, m.Wallpaper));
        File.WriteAllText(Path.Combine(folder, "manifest.json"), JsonSerializer.Serialize(m, new JsonSerializerOptions { WriteIndented = true }));
        Log.Info($"theme imported: {m.Name}");
        Notifications.Post("Community", "Theme installed", m.Name);
        return new InstalledTheme(folder, m);
    }

    public static List<InstalledTheme> Installed()
    {
        var list = new List<InstalledTheme>();
        foreach (var dir in Directory.EnumerateDirectories(AppPaths.Themes))
        {
            try
            {
                var m = JsonSerializer.Deserialize<ThemeManifest>(File.ReadAllText(Path.Combine(dir, "manifest.json")));
                if (m is not null) list.Add(new InstalledTheme(dir, m));
            }
            catch { /* skip broken folders */ }
        }
        return list.OrderByDescending(t => t.Manifest.Created).ToList();
    }

    public static void Apply(InstalledTheme t)
    {
        RestoreEngine.Capture($"Before theme: {t.Manifest.Name}");
        var m = t.Manifest;
        WinTweaks.AppsDark = m.Dark;
        WinTweaks.SystemDark = m.Dark;
        WinTweaks.Transparency = m.Transparency;
        WinTweaks.AccentOnTaskbar = m.AccentOnTaskbar;
        if (SystemInfo.IsWindows11 && m.CenterTaskbar is bool c) WinTweaks.TaskbarCentered = c;
        if (t.WallpaperPath is string wp && File.Exists(wp)) WinTweaks.SetWallpaper(wp, WallpaperFit.Fill);
        WinTweaks.SetDesktopIcons(m.DesktopIcons);
        WinTweaks.Broadcast();
        Notifications.Post("Themes", "Theme applied", m.Name);
    }

    public static void Delete(InstalledTheme t)
    {
        if (Path.GetDirectoryName(t.Folder)?.TrimEnd('\\') == AppPaths.Themes.TrimEnd('\\'))
            Directory.Delete(t.Folder, true);
    }
}
