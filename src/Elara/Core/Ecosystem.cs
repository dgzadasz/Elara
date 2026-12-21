using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Elara.Deskspace;
using Elara.DeviceHub;
using Microsoft.Win32;

namespace Elara.Core;

static class Hash
{
    public static string Of(Stream s) => Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant();
    public static string Of(ZipArchiveEntry e) { using var s = e.Open(); return Of(s); }
    public static string OfFile(string path) { using var s = File.OpenRead(path); return Of(s); }

    /// <summary>A zip entry name that cannot leave its folder.</summary>
    public static bool SafeName(string name) =>
        name.Length is > 0 and < 200 && !name.Contains("..") && !Path.IsPathRooted(name) && !name.StartsWith('/') && !name.Contains(':');
}

// ======================================================================================
// Backup: one .elarabackup zip with a manifest of SHA-256 hashes; restore part or all of it.
// ======================================================================================

public sealed record BackupPart(string Id, string Name, string Description);

public sealed class BackupManifest
{
    public string Format { get; set; } = "elara-backup";
    public int FormatVersion { get; set; } = 1;
    public string AppVersion { get; set; } = "";
    public DateTime Created { get; set; } = DateTime.Now;
    public string Machine { get; set; } = "";
    public List<string> Parts { get; set; } = [];
    public Dictionary<string, string> Files { get; set; } = [];
}

public static class Backup
{
    public static readonly BackupPart[] Parts =
    [
        new("preferences", "Preferences", "Language, startup, notifications, Home layout and other app settings."),
        new("desktop", "Desktop", "Widgets, Setup Studio setups, wallpaper favorites and rotation, animated wallpaper choices."),
        new("automation", "Profiles and automations", "ELARA profiles, automations and their history."),
        new("devices", "Devices", "Device profiles, pictures you chose and connection history."),
        new("performance", "Performance", "FPS overlay and stretched resolution settings."),
        new("themes", "Installed themes", "Themes you imported."),
    ];

    /// <summary>Which settings belong to which part. Anything not listed is a preference.</summary>
    static readonly Dictionary<string, string[]> Properties = new()
    {
        ["desktop"] = ["Widgets", "Setups", "Packages", "ActiveSetup", "FavoriteWallpapers", "WallpaperHistory", "Rotation", "Animated", "ActiveMode"],
        ["automation"] = ["Profiles", "ActiveProfile", "Quiet", "Automations", "AutomationHistory"],
        ["devices"] = ["DeviceProfiles", "ConnectionHistory", "DeviceImages", "KnownDevices", "LightweightVendors", "DeviceNotifications"],
        ["performance"] = ["Overlay", "Stretched"],
    };

    static IEnumerable<string> PropsOf(string part) => part == "preferences"
        ? typeof(AppSettings).GetProperties().Select(p => p.Name).Where(n => !Properties.Values.Any(v => v.Contains(n)))
        : Properties.GetValueOrDefault(part, []);

    public static void Create(string file, IEnumerable<string> parts)
    {
        var chosen = parts.ToList();
        AppSettings.Current.Save();
        if (File.Exists(file)) File.Delete(file);
        var m = new BackupManifest { AppVersion = UpdateManager.Current.ToString(3), Machine = Environment.MachineName, Parts = chosen };
        using var zip = ZipFile.Open(file, ZipArchiveMode.Create);

        void AddFile(string source, string name)
        {
            if (!File.Exists(source)) return;
            zip.CreateEntryFromFile(source, name);
            m.Files[name] = Hash.OfFile(source);
        }
        void AddFolder(string folder, string prefix)
        {
            if (!Directory.Exists(folder)) return;
            foreach (var f in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                AddFile(f, prefix + "/" + Path.GetRelativePath(folder, f).Replace('\\', '/'));
        }

        AddFile(AppPaths.SettingsFile, "settings.json");
        if (chosen.Contains("desktop")) AddFolder(Path.Combine(AppPaths.Root, "setups"), "setups");
        if (chosen.Contains("devices")) AddFolder(AppPaths.DeviceImages, "device-images");
        if (chosen.Contains("themes")) AddFolder(AppPaths.Themes, "themes");

        var entry = zip.CreateEntry("manifest.json");
        using (var w = new StreamWriter(entry.Open())) w.Write(JsonSerializer.Serialize(m, new JsonSerializerOptions { WriteIndented = true }));
        Log.Info($"backup created: {file}, {m.Files.Count} files");
    }

    /// <summary>Opens a backup and checks every file against its hash. Throws when anything is off.</summary>
    public static BackupManifest Verify(string file)
    {
        using var zip = ZipFile.OpenRead(file);
        var me = zip.GetEntry("manifest.json") ?? throw new InvalidDataException(Loc.T("Not an ELARA backup: manifest.json is missing."));
        BackupManifest m;
        using (var r = new StreamReader(me.Open())) m = JsonSerializer.Deserialize<BackupManifest>(r.ReadToEnd()) ?? throw new InvalidDataException(Loc.T("The backup could not be read."));
        if (m.Format != "elara-backup" || m.FormatVersion != 1) throw new InvalidDataException(Loc.T("Unsupported backup format."));
        foreach (var e in zip.Entries.Where(e => e.FullName != "manifest.json"))
        {
            if (!Hash.SafeName(e.FullName)) throw new InvalidDataException(string.Format(Loc.T("Unsafe path inside backup: {0}"), e.FullName));
            if (!m.Files.TryGetValue(e.FullName, out var expected)) throw new InvalidDataException(string.Format(Loc.T("File not listed in the manifest: {0}"), e.FullName));
            if (Hash.Of(e) != expected) throw new InvalidDataException(string.Format(Loc.T("File was changed or damaged: {0}"), e.FullName));
        }
        foreach (var name in m.Files.Keys)
            if (zip.GetEntry(name) is null) throw new InvalidDataException(string.Format(Loc.T("File missing from backup: {0}"), name));
        return m;
    }

    /// <summary>Restores only the chosen parts. A restore point of the current settings is written first.</summary>
    public static void Restore(string file, IEnumerable<string> parts)
    {
        var m = Verify(file);
        var chosen = parts.Where(m.Parts.Contains).ToList();
        File.Copy(AppPaths.SettingsFile, Path.Combine(AppPaths.Backups, $"settings-before-restore-{DateTime.Now:yyyyMMdd-HHmmss}.json"), true);

        using var zip = ZipFile.OpenRead(file);
        AppSettings from;
        using (var r = new StreamReader(zip.GetEntry("settings.json")!.Open()))
            from = JsonSerializer.Deserialize<AppSettings>(r.ReadToEnd()) ?? throw new InvalidDataException(Loc.T("The backup could not be read."));
        var cur = AppSettings.Current;
        foreach (var part in chosen)
            foreach (var name in PropsOf(part))
                if (typeof(AppSettings).GetProperty(name) is { CanWrite: true } prop) prop.SetValue(cur, prop.GetValue(from));

        void Extract(string prefix, string folder)
        {
            foreach (var e in zip.Entries.Where(e => e.FullName.StartsWith(prefix + "/") && e.Length > 0))
            {
                var target = Path.GetFullPath(Path.Combine(folder, e.FullName[(prefix.Length + 1)..]));
                if (!target.StartsWith(Path.GetFullPath(folder), StringComparison.OrdinalIgnoreCase)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                e.ExtractToFile(target, true);
            }
        }
        if (chosen.Contains("desktop")) Extract("setups", Path.Combine(AppPaths.Root, "setups"));
        if (chosen.Contains("devices")) Extract("device-images", AppPaths.DeviceImages);
        if (chosen.Contains("themes")) Extract("themes", AppPaths.Themes);
        cur.Save();
        Log.Info($"backup restored: {string.Join(",", chosen)}");
    }
}

// ======================================================================================
// Packages: .elarapkg, the format for sharing setups and profiles. Data only, hashed, with declared permissions.
// ======================================================================================

public sealed class PackageManifest
{
    public string Format { get; set; } = "elara-package";
    public int FormatVersion { get; set; } = 1;
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Author { get; set; } = "";
    public string Version { get; set; } = "1.0.0";
    public string Description { get; set; } = "";
    /// <summary>setup or profile.</summary>
    public string Type { get; set; } = "setup";
    public List<string> Permissions { get; set; } = [];
    public Dictionary<string, string> Files { get; set; } = [];
    public DateTime Created { get; set; } = DateTime.Now;
}

public sealed class InstalledPackage
{
    public PackageManifest Manifest { get; set; } = new();
    public DateTime Installed { get; set; } = DateTime.Now;
    /// <summary>What was created by installing, so uninstall removes exactly that.</summary>
    public List<string> SetupIds { get; set; } = [];
    public List<string> ProfileIds { get; set; } = [];
}

public static class Packages
{
    public static readonly Dictionary<string, string> PermissionText = new()
    {
        ["wallpaper"] = "Change your wallpaper",
        ["windows-look"] = "Change dark mode, transparency and taskbar",
        ["widgets"] = "Replace your desktop widgets",
        ["power-plan"] = "Switch the Windows power plan",
        ["overlay"] = "Turn the FPS overlay on or off",
        ["notifications"] = "Silence ELARA pop-ups",
    };

    static readonly string[] ImageExt = [".jpg", ".jpeg", ".png", ".bmp", ".webp"];
    public static List<InstalledPackage> Installed => AppSettings.Current.Packages;

    static List<string> PermissionsFor(DesktopSetup s)
    {
        var p = new List<string> { "windows-look" };
        if (s.Wallpaper is not null) p.Insert(0, "wallpaper");
        if (s.Widgets.Count > 0) p.Add("widgets");
        return p;
    }

    public static void ExportSetup(DesktopSetup s, string file, string author, string description) =>
        Write(file, new PackageManifest { Type = "setup", Name = s.Name, Author = author, Description = description, Permissions = PermissionsFor(s) }, s, null);

    public static void ExportProfile(ElaraProfile p, string file, string author, string description)
    {
        var setup = Setups.All.FirstOrDefault(x => x.Id == p.SetupId);
        var perms = setup is null ? new List<string>() : PermissionsFor(setup);
        if (p.PowerPlan is not null) perms.Add("power-plan");
        if (p.Overlay is not null) perms.Add("overlay");
        if (p.Quiet is not null) perms.Add("notifications");
        Write(file, new PackageManifest { Type = "profile", Name = p.Name, Author = author, Description = description, Permissions = perms }, setup, p);
    }

    static void Write(string file, PackageManifest m, DesktopSetup? setup, ElaraProfile? profile)
    {
        m.Id = $"{Slug(m.Author)}.{Slug(m.Name)}";
        if (File.Exists(file)) File.Delete(file);
        using var zip = ZipFile.Open(file, ZipArchiveMode.Create);
        void Text(string name, string content)
        {
            var bytes = Encoding.UTF8.GetBytes(content);
            using (var s = zip.CreateEntry(name).Open()) s.Write(bytes);
            m.Files[name] = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        }
        if (setup is not null)
        {
            var copy = setup.Copy(setup.Name);
            copy.Animated = null;
            if (setup.Wallpaper is not null && File.Exists(setup.Wallpaper))
            {
                var name = "wallpaper" + Path.GetExtension(setup.Wallpaper).ToLowerInvariant();
                zip.CreateEntryFromFile(setup.Wallpaper, name);
                m.Files[name] = Hash.OfFile(setup.Wallpaper);
                copy.Wallpaper = name;
            }
            else copy.Wallpaper = null;
            Text("setup.json", JsonSerializer.Serialize(copy));
        }
        if (profile is not null)
        {
            var pc = new ElaraProfile { Name = profile.Name, PowerPlan = KnownPlan(profile.PowerPlan), Overlay = profile.Overlay, WallpaperRotation = profile.WallpaperRotation, Quiet = profile.Quiet };
            Text("profile.json", JsonSerializer.Serialize(pc));
        }
        using (var w = new StreamWriter(zip.CreateEntry("package.json").Open())) w.Write(JsonSerializer.Serialize(m, new JsonSerializerOptions { WriteIndented = true }));
        Log.Info($"package written: {m.Id}");
    }

    /// <summary>Only the three power plans every Windows PC has travel in a package; custom plan ids mean nothing elsewhere.</summary>
    static string? KnownPlan(string? id) => id is PowerPlans.Balanced or PowerPlans.High or PowerPlans.Ultimate ? id : null;

    static string Slug(string s)
    {
        var t = new string(s.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
        return t.Length == 0 ? "unnamed" : t.Length > 40 ? t[..40] : t;
    }

    /// <summary>Reads and verifies a package without installing it.</summary>
    public static PackageManifest Inspect(string file)
    {
        using var zip = ZipFile.OpenRead(file);
        var me = zip.GetEntry("package.json") ?? throw new InvalidDataException(Loc.T("Not an ELARA package: package.json is missing."));
        PackageManifest m;
        using (var r = new StreamReader(me.Open())) m = JsonSerializer.Deserialize<PackageManifest>(r.ReadToEnd()) ?? throw new InvalidDataException(Loc.T("The package could not be read."));
        if (m.Format != "elara-package" || m.FormatVersion != 1 || m.Type is not ("setup" or "profile")) throw new InvalidDataException(Loc.T("Unsupported package format."));
        if (string.IsNullOrWhiteSpace(m.Name) || m.Name.Length > 60 || m.Author.Length > 60 || m.Description.Length > 500) throw new InvalidDataException(Loc.T("The package name, author or description is invalid."));
        if (m.Permissions.Any(p => !PermissionText.ContainsKey(p))) throw new InvalidDataException(Loc.T("The package asks for a permission ELARA doesn't know."));
        string[] allowed = ["setup.json", "profile.json"];
        foreach (var e in zip.Entries.Where(e => e.FullName != "package.json"))
        {
            bool ok = allowed.Contains(e.FullName) || (!e.FullName.Contains('/') && ImageExt.Contains(Path.GetExtension(e.FullName).ToLowerInvariant()) && e.Length <= 40L * 1024 * 1024);
            if (!ok) throw new InvalidDataException(string.Format(Loc.T("Rejected file inside package: {0}"), e.FullName));
            if (!m.Files.TryGetValue(e.FullName, out var h) || Hash.Of(e) != h) throw new InvalidDataException(string.Format(Loc.T("File was changed or damaged: {0}"), e.FullName));
        }
        // declared permissions must cover what the content does
        if (zip.GetEntry("setup.json") is { } se)
        {
            using var r = new StreamReader(se.Open());
            var s = JsonSerializer.Deserialize<DesktopSetup>(r.ReadToEnd()) ?? throw new InvalidDataException(Loc.T("The package could not be read."));
            if (PermissionsFor(s).Except(m.Permissions).Any()) throw new InvalidDataException(Loc.T("The package does more than its permissions say."));
        }
        if (zip.GetEntry("profile.json") is { } pe)
        {
            using var r = new StreamReader(pe.Open());
            var p = JsonSerializer.Deserialize<ElaraProfile>(r.ReadToEnd()) ?? throw new InvalidDataException(Loc.T("The package could not be read."));
            if ((p.PowerPlan is not null && !m.Permissions.Contains("power-plan")) || (p.Overlay is not null && !m.Permissions.Contains("overlay")) || (p.Quiet is not null && !m.Permissions.Contains("notifications"))
                || (p.PowerPlan is not null && KnownPlan(p.PowerPlan) is null))
                throw new InvalidDataException(Loc.T("The package does more than its permissions say."));
        }
        return m;
    }

    /// <summary>Installs a verified package. Nothing is applied: the setup and profile appear in their pages.</summary>
    public static InstalledPackage Install(string file)
    {
        var m = Inspect(file);
        Installed.RemoveAll(p => p.Manifest.Id == m.Id && Uninstall(p));
        var inst = new InstalledPackage { Manifest = m };
        string? setupId = null;
        using (var zip = ZipFile.OpenRead(file))
        {
            if (zip.GetEntry("setup.json") is { } se)
            {
                // reuse the setup importer's own checks by repacking into its format
                var tmp = Path.Combine(Path.GetTempPath(), $"elara-pkg-{Guid.NewGuid():N}.elarasetup");
                using (var outZip = ZipFile.Open(tmp, ZipArchiveMode.Create))
                {
                    DesktopSetup s;
                    using (var r = new StreamReader(se.Open())) s = JsonSerializer.Deserialize<DesktopSetup>(r.ReadToEnd())!;
                    if (s.Wallpaper is not null && zip.GetEntry(s.Wallpaper) is { } img)
                        using (var src = img.Open()) using (var dst = outZip.CreateEntry(s.Wallpaper).Open()) src.CopyTo(dst);
                    using var w = new StreamWriter(outZip.CreateEntry("setup.json").Open());
                    w.Write(JsonSerializer.Serialize(new { Format = "elara-setup", FormatVersion = 1, Setup = s }));
                }
                try { var imported = Setups.Import(tmp); setupId = imported.Id; inst.SetupIds.Add(imported.Id); }
                finally { File.Delete(tmp); }
            }
            if (zip.GetEntry("profile.json") is { } pe)
            {
                ElaraProfile p;
                using (var r = new StreamReader(pe.Open())) p = JsonSerializer.Deserialize<ElaraProfile>(r.ReadToEnd())!;
                p.Id = Guid.NewGuid().ToString("N")[..10];
                p.SetupId = setupId;
                Profiles.Save(p);
                inst.ProfileIds.Add(p.Id);
            }
        }
        Installed.Add(inst);
        AppSettings.Current.Save();
        Notifications.Post("Marketplace", "Package installed", m.Name);
        return inst;
    }

    public static bool Uninstall(InstalledPackage p)
    {
        foreach (var id in p.ProfileIds) if (Profiles.Find(id) is { } pr) Profiles.Delete(pr);
        foreach (var id in p.SetupIds) if (Setups.All.FirstOrDefault(s => s.Id == id) is { } s) Setups.Delete(s);
        Installed.Remove(p);
        AppSettings.Current.Save();
        return true;
    }

    public static string SelfTest()
    {
        var sb = new StringBuilder();
        var dir = Path.Combine(Path.GetTempPath(), "elara-pkg-test");
        Directory.CreateDirectory(dir);
        var s = Setups.CaptureCurrent("Pkg test");
        Setups.Save(s);
        var prof = new ElaraProfile { Name = "Pkg profile", SetupId = s.Id, PowerPlan = PowerPlans.High, Overlay = true };
        Profiles.Save(prof);
        var file = Path.Combine(dir, "t.elarapkg");
        ExportProfile(prof, file, "Tester", "test");
        var m = Inspect(file);
        sb.AppendLine($"package: {m.Id} type={m.Type} perms=[{string.Join(",", m.Permissions)}] files={m.Files.Count}");
        var inst = Install(file);
        sb.AppendLine($"installed: setups={inst.SetupIds.Count} profiles={inst.ProfileIds.Count} linked={Profiles.Find(inst.ProfileIds[0])?.SetupId == inst.SetupIds[0]}");
        Uninstall(inst);
        sb.AppendLine($"uninstalled: profile gone={Profiles.Find(inst.ProfileIds[0]) is null}");

        // tamper: change one byte of profile.json content but keep the manifest
        var bad = Path.Combine(dir, "bad.elarapkg");
        File.Copy(file, bad, true);
        using (var z = ZipFile.Open(bad, ZipArchiveMode.Update))
        {
            z.GetEntry("profile.json")!.Delete();
            using var w = new StreamWriter(z.CreateEntry("profile.json").Open());
            w.Write(JsonSerializer.Serialize(new ElaraProfile { Name = "evil", PowerPlan = PowerPlans.Ultimate, Overlay = true }));
        }
        try { Inspect(bad); sb.AppendLine("tampered package: ACCEPTED (bad)"); } catch (InvalidDataException ex) { sb.AppendLine($"tampered package: rejected ({ex.Message})"); }

        Profiles.Delete(prof); Setups.Delete(s);

        var bk = Path.Combine(dir, "t.elarabackup");
        Backup.Create(bk, Backup.Parts.Select(p => p.Id));
        var bm = Backup.Verify(bk);
        sb.AppendLine($"backup: {bm.Files.Count} files, parts={bm.Parts.Count}, verified");
        var before = AppSettings.Current.MonitorIntervalSeconds;
        AppSettings.Current.MonitorIntervalSeconds = 7;
        Backup.Restore(bk, ["preferences"]);
        sb.AppendLine($"selective restore of preferences: interval back to {AppSettings.Current.MonitorIntervalSeconds} (expect {before})");
        using (var z = ZipFile.Open(bk, ZipArchiveMode.Update))
        {
            z.GetEntry("settings.json")!.Delete();
            using var w = new StreamWriter(z.CreateEntry("settings.json").Open());
            w.Write("{}");
        }
        try { Backup.Verify(bk); sb.AppendLine("damaged backup: ACCEPTED (bad)"); } catch (InvalidDataException ex) { sb.AppendLine($"damaged backup: rejected ({ex.Message})"); }
        return sb.ToString();
    }
}

// ======================================================================================
// Diagnostics: checks that look at real state and show the evidence they found.
// ======================================================================================

public enum Severity { Ok, Info, Warning, Problem }

public sealed record DiagnosticResult(string Area, string Title, Severity Severity, string Evidence, string? Fix = null, string? FixPage = null);

public static class Diagnostics
{
    public static List<DiagnosticResult> Run()
    {
        var r = new List<DiagnosticResult>();
        void Check(string area, Func<DiagnosticResult> f)
        {
            try { r.Add(f()); }
            catch (Exception ex) { r.Add(new(area, area, Severity.Warning, string.Format(Loc.T("The check itself failed: {0}"), ex.Message))); }
        }

        Check("Windows", () => new("Windows", "Windows version", SystemInfo.IsWindows11 ? Severity.Ok : Severity.Info,
            $"{SystemInfo.ProductName} {SystemInfo.DisplayVersion}, build {SystemInfo.Build}",
            SystemInfo.IsWindows11 ? null : Loc.T("Some taskbar options need Windows 11.")));

        Check("ELARA", () =>
        {
            try { JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.SettingsFile)); }
            catch (Exception ex) { return new("ELARA", "Settings file", Severity.Problem, ex.Message, Loc.T("Restore a backup in Settings › Backup.")); }
            return new("ELARA", "Settings file", Severity.Ok, $"{AppPaths.SettingsFile} · {new FileInfo(AppPaths.SettingsFile).Length / 1024} KB");
        });

        Check("ELARA", () =>
        {
            var since = DateTime.Now.AddDays(-1);
            var errors = Directory.Exists(AppPaths.Logs)
                ? Directory.EnumerateFiles(AppPaths.Logs, "*.log").Where(f => File.GetLastWriteTime(f) > since)
                    .SelectMany(f => { try { using var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); using var sr = new StreamReader(fs); return sr.ReadToEnd().Split('\n'); } catch { return []; } })
                    .Where(l => l.Contains("ERROR")).ToList()
                : [];
            return new("ELARA", "Errors in the last 24 hours", errors.Count == 0 ? Severity.Ok : errors.Count < 5 ? Severity.Info : Severity.Warning,
                errors.Count == 0 ? Loc.T("No errors logged.") : $"{errors.Count} · {errors[^1].Trim()}", errors.Count == 0 ? null : Loc.T("Open the logs folder for details."));
        });

        Check("ELARA", () =>
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            var v = k?.GetValue("Elara") as string;
            if (v is null) return new("ELARA", "Start with Windows", Severity.Info, Loc.T("Off."));
            var exe = v.Split('"', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            return File.Exists(exe)
                ? new("ELARA", "Start with Windows", Severity.Ok, exe)
                : new("ELARA", "Start with Windows", Severity.Problem, string.Format(Loc.T("Points to a file that doesn't exist: {0}"), exe), Loc.T("Turn it off and on again in Settings › General."), "settings-general");
        });

        Check("PC", () =>
        {
            var d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
            double freeGb = d.TotalFreeSpace / 1073741824.0, pct = d.TotalFreeSpace * 100.0 / d.TotalSize;
            return new("PC", "Free space on the system drive", pct < 5 ? Severity.Problem : pct < 12 ? Severity.Warning : Severity.Ok,
                string.Format(Loc.T("{0:0} GB free ({1:0}%) on {2}"), freeGb, pct, d.Name), pct < 12 ? Loc.T("Windows and games slow down when the system drive is almost full.") : null);
        });

        Check("PC", () =>
        {
            var procs = System.Diagnostics.Process.GetProcesses();
            int n = procs.Length;
            foreach (var p in procs) p.Dispose();
            return new("PC", "Running processes", n > 350 ? Severity.Info : Severity.Ok, n.ToString(), n > 350 ? Loc.T("Many background apps. The Optimization page can help.") : null, n > 350 ? "optimization" : null);
        });

        Check("Deskspace", () =>
        {
            var missing = Setups.All.Where(s => s.Wallpaper is not null && !File.Exists(s.Wallpaper)).Select(s => s.Name).ToList();
            return new("Deskspace", "Setup files", missing.Count == 0 ? Severity.Ok : Severity.Warning,
                missing.Count == 0 ? string.Format(Loc.T("{0} setups, all files present."), Setups.All.Count) : string.Format(Loc.T("Wallpaper missing in: {0}"), string.Join(", ", missing)),
                missing.Count == 0 ? null : Loc.T("Edit the setup and choose a wallpaper again."), missing.Count == 0 ? null : "setups");
        });

        Check("Deskspace", () =>
        {
            var a = AppSettings.Current.Animated;
            if (!a.Enabled) return new("Deskspace", "Animated wallpaper", Severity.Info, Loc.T("Off."));
            return File.Exists(a.Path)
                ? new("Deskspace", "Animated wallpaper", Severity.Ok, Path.GetFileName(a.Path))
                : new("Deskspace", "Animated wallpaper", Severity.Problem, string.Format(Loc.T("File not found: {0}"), a.Path), Loc.T("Pick another video in Wallpapers › Animated."), "wallpapers");
        });

        Check("Automation", () =>
        {
            var broken = Automations.All.Where(a => a.Enabled && (
                (a.Action == AutomationAction.ApplyProfile && Profiles.Find(a.Target) is null) ||
                (a.Action == AutomationAction.ApplySetup && Setups.All.All(s => s.Id != a.Target)))).Select(a => a.Name).ToList();
            var failed = Automations.History.Count(h => !h.Ok && h.Time > DateTime.Now.AddDays(-7));
            var sev = broken.Count > 0 ? Severity.Problem : failed > 0 ? Severity.Warning : Severity.Ok;
            var ev = broken.Count > 0 ? string.Format(Loc.T("Pointing to something deleted: {0}"), string.Join(", ", broken))
                   : string.Format(Loc.T("{0} automations, {1} failures in the last 7 days."), Automations.All.Count, failed);
            return new("Automation", "Automations", sev, ev, sev == Severity.Ok ? null : Loc.T("Open Automations and fix or remove them."), sev == Severity.Ok ? null : "automations");
        });

        Check("Devices", () =>
        {
            var scan = DeviceService.LastScan;
            return new("Devices", "Device detection", scan is null ? Severity.Warning : Severity.Ok,
                scan is null ? Loc.T("No scan finished yet.") : string.Format(Loc.T("{0} devices, last scan {1:HH:mm}."), DeviceService.Devices.Count, scan));
        });

        Check("Devices", () =>
        {
            var low = DeviceService.Devices.Where(d => d.Battery?.Percent is < 20).Select(d => $"{d.Name} {d.Battery!.Percent}%").ToList();
            return new("Devices", "Peripheral batteries", low.Count == 0 ? Severity.Ok : Severity.Warning,
                low.Count == 0 ? Loc.T("Nothing below 20%.") : string.Join(", ", low), low.Count == 0 ? null : Loc.T("Charge them soon."));
        });

        return r;
    }

    public static string Report(List<DiagnosticResult> results)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"ELARA {UpdateManager.Current.ToString(3)} diagnostic report · {DateTime.Now:yyyy-MM-dd HH:mm}");
        sb.AppendLine($"{SystemInfo.ProductName} {SystemInfo.DisplayVersion} build {SystemInfo.Build}");
        sb.AppendLine();
        foreach (var g in results.GroupBy(x => x.Area))
        {
            sb.AppendLine($"[{g.Key}]");
            foreach (var x in g)
            {
                sb.AppendLine($"  {x.Severity,-8} {x.Title}: {x.Evidence}");
                if (x.Fix is not null) sb.AppendLine($"           → {x.Fix}");
            }
            sb.AppendLine();
        }
        // the machine name and user folder stay out of a report people may share
        return sb.ToString().Replace(Environment.MachineName, "<pc>").Replace(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "%USERPROFILE%");
    }
}
