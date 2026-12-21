using System.IO.Compression;
using System.Text.Json;
using System.Windows.Threading;
using Elara.Core;
using Elara.Widgets;

namespace Elara.Deskspace;

/// <summary>A complete desktop: wallpaper, Windows look and widget layout, saved under a name.</summary>
public sealed class DesktopSetup
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Name { get; set; } = "";
    public DateTime Created { get; set; } = DateTime.Now;
    public string? Wallpaper { get; set; }
    public WallpaperFit Fit { get; set; } = WallpaperFit.Fill;
    /// <summary>Video or GIF wallpaper; when set it plays over the still one.</summary>
    public string? Animated { get; set; }
    public bool Dark { get; set; } = true;
    public bool Transparency { get; set; } = true;
    public bool AccentOnTaskbar { get; set; }
    public bool? CenterTaskbar { get; set; }
    public bool DesktopIcons { get; set; } = true;
    public List<WidgetConfig> Widgets { get; set; } = [];

    public DesktopSetup Copy(string name)
    {
        var json = JsonSerializer.Serialize(this);
        var c = JsonSerializer.Deserialize<DesktopSetup>(json)!;
        c.Id = Guid.NewGuid().ToString("N")[..10];
        c.Name = name;
        c.Created = DateTime.Now;
        foreach (var w in c.Widgets) w.Id = Guid.NewGuid().ToString("N")[..10];
        return c;
    }
}

/// <summary>Saves, applies, exports and imports desktop setups. One engine for the Setup Studio, profiles and automations.</summary>
public static class Setups
{
    static readonly string[] ImageExt = [".jpg", ".jpeg", ".png", ".bmp", ".webp"];
    const long MaxImageBytes = 40L * 1024 * 1024;

    public static List<DesktopSetup> All => AppSettings.Current.Setups;

    static string Folder(string id)
    {
        var p = Path.Combine(AppPaths.Root, "setups", id);
        Directory.CreateDirectory(p);
        return p;
    }

    /// <summary>What the desktop looks like right now, as a new setup. The wallpaper is copied so the setup keeps working if the original moves.</summary>
    public static DesktopSetup CaptureCurrent(string name)
    {
        var s = new DesktopSetup
        {
            Name = name,
            Dark = WinTweaks.SystemDark,
            Transparency = WinTweaks.Transparency,
            AccentOnTaskbar = WinTweaks.AccentOnTaskbar,
            CenterTaskbar = SystemInfo.IsWindows11 ? WinTweaks.TaskbarCentered : null,
            DesktopIcons = WinTweaks.DesktopIconsVisible() ?? true,
            Fit = WinTweaks.GetFit(),
            Widgets = AppSettings.Current.Widgets.Select(w => w.Clone()).ToList(),
            Animated = AppSettings.Current.Animated.Enabled && AppSettings.Current.Animated.Path.Length > 0 ? AppSettings.Current.Animated.Path : null,
        };
        s.Wallpaper = KeepWallpaper(s.Id, WinTweaks.GetWallpaper());
        return s;
    }

    static string? KeepWallpaper(string id, string? path)
    {
        if (path is null || !File.Exists(path) || !ImageExt.Contains(Path.GetExtension(path).ToLowerInvariant())) return null;
        var target = Path.Combine(Folder(id), "wallpaper" + Path.GetExtension(path).ToLowerInvariant());
        if (!string.Equals(Path.GetFullPath(path), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) File.Copy(path, target, true);
        return target;
    }

    public static void SetWallpaper(DesktopSetup s, string path) => s.Wallpaper = KeepWallpaper(s.Id, path);

    public static void Save(DesktopSetup s)
    {
        var all = All;
        var i = all.FindIndex(x => x.Id == s.Id);
        if (i >= 0) all[i] = s; else all.Insert(0, s);
        AppSettings.Current.Save();
    }

    public static void Delete(DesktopSetup s)
    {
        All.RemoveAll(x => x.Id == s.Id);
        AppSettings.Current.Save();
        try { Directory.Delete(Path.Combine(AppPaths.Root, "setups", s.Id), true); } catch { }
    }

    public static DesktopSetup Duplicate(DesktopSetup s)
    {
        var c = s.Copy($"{s.Name} 2");
        if (s.Wallpaper is not null) c.Wallpaper = KeepWallpaper(c.Id, s.Wallpaper);
        Save(c);
        return c;
    }

    /// <summary>Applies everything it can and returns what could not be applied, with the reason. A restore point is taken first.</summary>
    public static List<string> Apply(DesktopSetup s)
    {
        var problems = new List<string>();
        RestoreEngine.Capture($"Before setup: {s.Name}");

        WinTweaks.AppsDark = s.Dark;
        WinTweaks.SystemDark = s.Dark;
        WinTweaks.Transparency = s.Transparency;
        WinTweaks.AccentOnTaskbar = s.AccentOnTaskbar;
        if (s.CenterTaskbar is bool c)
        {
            if (SystemInfo.IsWindows11) WinTweaks.TaskbarCentered = c;
            else problems.Add(Loc.T("Taskbar alignment needs Windows 11."));
        }
        WinTweaks.SetDesktopIcons(s.DesktopIcons);

        if (s.Wallpaper is not null)
        {
            if (File.Exists(s.Wallpaper)) WinTweaks.SetWallpaper(s.Wallpaper, s.Fit);
            else problems.Add(Loc.T("The wallpaper file is missing."));
        }

        var anim = AppSettings.Current.Animated;
        if (s.Animated is not null && File.Exists(s.Animated))
        {
            if (!anim.Library.Contains(s.Animated, StringComparer.OrdinalIgnoreCase)) anim.Library.Add(s.Animated);
            anim.Path = s.Animated;
            anim.Enabled = true;
        }
        else
        {
            if (s.Animated is not null) problems.Add(Loc.T("The animated wallpaper file is missing."));
            anim.Enabled = false;
        }
        AppSettings.Current.Save();
        AnimatedWallpaper.Apply();

        WidgetHost.RemoveAll();
        foreach (var w in s.Widgets)
        {
            var spec = WidgetCatalog.Get(w.Kind);
            if (spec.Unavailable is not null) { problems.Add(string.Format(Loc.T("Widget {0} is not available on this PC."), Loc.T(spec.Name))); continue; }
            var copy = w.Clone();
            copy.Id = Guid.NewGuid().ToString("N")[..10];
            WidgetHost.Add(copy);
        }

        WinTweaks.Broadcast();
        AppSettings.Current.ActiveSetup = s.Id;
        AppSettings.Current.Save();
        Log.Info($"setup applied: {s.Name}, {problems.Count} problem(s)");
        Notifications.Post("Deskspace", "Setup applied", s.Name);
        return problems;
    }

    // ---- .elarasetup packages: a manifest and at most one image, never code ----------------

    public static void Export(DesktopSetup s, string file)
    {
        if (File.Exists(file)) File.Delete(file);
        using var zip = ZipFile.Open(file, ZipArchiveMode.Create);
        var copy = s.Copy(s.Name);
        copy.Animated = null; // videos stay local: they can be large and belong to the user
        if (s.Wallpaper is not null && File.Exists(s.Wallpaper))
        {
            var name = "wallpaper" + Path.GetExtension(s.Wallpaper).ToLowerInvariant();
            zip.CreateEntryFromFile(s.Wallpaper, name);
            copy.Wallpaper = name;
        }
        else copy.Wallpaper = null;
        var entry = zip.CreateEntry("setup.json");
        using var w = new StreamWriter(entry.Open());
        w.Write(JsonSerializer.Serialize(new SetupPackage { Setup = copy }, new JsonSerializerOptions { WriteIndented = true }));
        Log.Info($"setup exported: {file}");
    }

    public static DesktopSetup Import(string file)
    {
        using var zip = ZipFile.OpenRead(file);
        var manifest = zip.GetEntry("setup.json") ?? throw new InvalidDataException(Loc.T("Not an ELARA setup: setup.json is missing."));
        SetupPackage pkg;
        using (var r = new StreamReader(manifest.Open()))
            pkg = JsonSerializer.Deserialize<SetupPackage>(r.ReadToEnd()) ?? throw new InvalidDataException(Loc.T("The setup could not be read."));
        if (pkg.Format != "elara-setup" || pkg.FormatVersion != 1 || pkg.Setup is null) throw new InvalidDataException(Loc.T("Unsupported setup format."));
        var s = pkg.Setup;
        if (string.IsNullOrWhiteSpace(s.Name) || s.Name.Length > 60) throw new InvalidDataException(Loc.T("The setup name is missing or too long."));
        if (s.Widgets.Count > 30) throw new InvalidDataException(Loc.T("Too many widgets in this setup."));
        foreach (var e in zip.Entries)
        {
            if (e.FullName == "setup.json") continue;
            bool ok = e.FullName == s.Wallpaper && !e.FullName.Contains('/') && !e.FullName.Contains('\\')
                      && ImageExt.Contains(Path.GetExtension(e.FullName).ToLowerInvariant()) && e.Length <= MaxImageBytes;
            if (!ok) throw new InvalidDataException(string.Format(Loc.T("Rejected file inside package: {0}"), e.FullName));
        }
        s.Id = Guid.NewGuid().ToString("N")[..10];
        s.Animated = null;
        foreach (var w in s.Widgets) w.Id = Guid.NewGuid().ToString("N")[..10];
        if (s.Wallpaper is not null && zip.GetEntry(s.Wallpaper) is { } img)
        {
            var target = Path.Combine(Folder(s.Id), s.Wallpaper);
            img.ExtractToFile(target, true);
            s.Wallpaper = target;
        }
        else s.Wallpaper = null;
        Save(s);
        Log.Info($"setup imported: {s.Name}");
        return s;
    }

    /// <summary>Round trip without touching the desktop: capture, export, import, compare, and reject a hostile package.</summary>
    public static string SelfTest()
    {
        var sb = new System.Text.StringBuilder();
        var dir = Path.Combine(Path.GetTempPath(), "elara-setup-test");
        Directory.CreateDirectory(dir);
        var a = CaptureCurrent("Test setup");
        sb.AppendLine($"captured: dark={a.Dark} transparency={a.Transparency} center={a.CenterTaskbar} icons={a.DesktopIcons} widgets={a.Widgets.Count} wallpaper={(a.Wallpaper is null ? "none" : Path.GetFileName(a.Wallpaper))}");
        var file = Path.Combine(dir, "t.elarasetup");
        Export(a, file);
        sb.AppendLine($"exported: {new FileInfo(file).Length / 1024} KB");
        var b = Import(file);
        bool same = a.Dark == b.Dark && a.Transparency == b.Transparency && a.CenterTaskbar == b.CenterTaskbar && a.DesktopIcons == b.DesktopIcons
                    && a.Widgets.Count == b.Widgets.Count && (a.Wallpaper is null) == (b.Wallpaper is null) && (b.Wallpaper is null || File.Exists(b.Wallpaper));
        sb.AppendLine($"imported: {b.Name}, matches={same}");
        var dup = Duplicate(b);
        sb.AppendLine($"duplicate: {dup.Name}, new id={dup.Id != b.Id}");
        var bad = Path.Combine(dir, "bad.elarasetup");
        if (File.Exists(bad)) File.Delete(bad);
        using (var z = ZipFile.Open(bad, ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(z.CreateEntry("setup.json").Open())) w.Write(JsonSerializer.Serialize(new SetupPackage { Setup = new DesktopSetup { Name = "x" } }));
            using (var w = new StreamWriter(z.CreateEntry("run.exe").Open())) w.Write("MZ");
        }
        try { Import(bad); sb.AppendLine("hostile package: ACCEPTED (bad)"); }
        catch (InvalidDataException ex) { sb.AppendLine($"hostile package: rejected ({ex.Message})"); }
        Delete(b); Delete(dup);
        sb.AppendLine($"rotation pool: {WallpaperRotation.Pool().Count} images");
        return sb.ToString();
    }

    sealed class SetupPackage
    {
        public string Format { get; set; } = "elara-setup";
        public int FormatVersion { get; set; } = 1;
        public DesktopSetup? Setup { get; set; }
    }
}

public sealed class RotationSettings
{
    public bool Enabled { get; set; }
    public int Minutes { get; set; } = 30;
    /// <summary>0 favorites, 1 my library, 2 everything ELARA knows (library, collection downloads, history).</summary>
    public int Source { get; set; }
    public bool Shuffle { get; set; } = true;
    public string? Last { get; set; }
    public DateTime? LastChange { get; set; }
}

/// <summary>Changes the still wallpaper on a timer, from favorites, the library or everything. Skips files that no longer exist.</summary>
public static class WallpaperRotation
{
    static readonly DispatcherTimer Timer = new() { Interval = TimeSpan.FromMinutes(1) };
    static readonly Random Rng = new();
    public static RotationSettings Settings => AppSettings.Current.Rotation;

    static WallpaperRotation() => Timer.Tick += (_, _) => Check();

    public static void Apply()
    {
        if (App.CaptureDir is not null) return;
        if (Settings.Enabled) { Timer.Start(); Check(); } else Timer.Stop();
    }

    public static List<string> Pool()
    {
        var s = Settings;
        IEnumerable<string> files = s.Source switch
        {
            0 => AppSettings.Current.FavoriteWallpapers,
            1 => WallpaperLibrary.All().Where(w => w.Source == "Imported").Select(w => w.Path),
            _ => WallpaperLibrary.All().Select(w => w.Path).Concat(AppSettings.Current.FavoriteWallpapers).Concat(AppSettings.Current.WallpaperHistory),
        };
        return files.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    static void Check()
    {
        var s = Settings;
        if (s.LastChange is { } t && DateTime.Now - t < TimeSpan.FromMinutes(Math.Max(1, s.Minutes))) return;
        Next();
    }

    /// <summary>Shows the next wallpaper now. Returns false when the chosen source is empty.</summary>
    public static bool Next()
    {
        var s = Settings;
        var pool = Pool();
        if (pool.Count == 0) return false;
        string pick;
        if (s.Shuffle && pool.Count > 1) { do pick = pool[Rng.Next(pool.Count)]; while (pick == s.Last); }
        else { var i = s.Last is null ? -1 : pool.IndexOf(s.Last); pick = pool[(i + 1) % pool.Count]; }
        WinTweaks.SetWallpaper(pick, WinTweaks.GetFit());
        s.Last = pick;
        s.LastChange = DateTime.Now;
        AppSettings.Current.Save();
        Log.Info($"rotation: {Path.GetFileName(pick)}");
        return true;
    }
}
