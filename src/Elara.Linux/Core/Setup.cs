using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace Elara.Core;

public sealed class InstallOptions
{
    public bool MenuEntry { get; set; } = true;
    public bool DesktopShortcut { get; set; } = true;
    public bool StartWithSystem { get; set; }
    public bool AutoUpdates { get; set; } = true;
}

public sealed class Inventory
{
    public string Version { get; set; } = "";
    public DateTime Installed { get; set; }
    public List<string> Files { get; set; } = [];
}

public enum UninstallMode { Normal, Complete }

/// <summary>
/// Installs ELARA for the current user without root, the way the Windows edition installs per user:
/// the program in ~/.local/opt/elara, a launcher in ~/.local/bin, a menu entry and icon, optional
/// desktop shortcut and autostart. Every file it creates is listed in an inventory, and the
/// uninstaller removes exactly those.
/// </summary>
public static class Setup
{
    public static string Dir => Path.Combine(Paths.Home, ".local", "opt", "elara");
    public static string InstalledExe => Path.Combine(Dir, "elara");
    static string InventoryFile => Path.Combine(Dir, "elara-install.json");
    static string BinLink => Path.Combine(Paths.Home, ".local", "bin", "elara");
    static string MenuFile => Path.Combine(Paths.DataHome, "applications", "elara.desktop");
    static string IconFile => Path.Combine(Paths.DataHome, "icons", "hicolor", "256x256", "apps", "elara.png");
    static string AutostartFile => Path.Combine(Paths.ConfigHome, "autostart", "elara.desktop");

    public static string DesktopFolder
    {
        get
        {
            var (code, o) = Sh.Run("xdg-user-dir", "DESKTOP");
            return code == 0 && o.Length > 0 ? o : Path.Combine(Paths.Home, "Desktop");
        }
    }

    public static Inventory? Installed()
    {
        try { return File.Exists(InventoryFile) ? JsonSerializer.Deserialize<Inventory>(File.ReadAllText(InventoryFile)) : null; }
        catch { return null; }
    }

    public static bool RunningInstalled => Path.GetFullPath(Paths.Exe) == Path.GetFullPath(InstalledExe);

    public static int Compare(string installed) => Version.TryParse(installed, out var v) ? AppInfo.Version.CompareTo(v) : 1;

    public static (bool Ok, string Message)[] Requirements()
    {
        var free = new DriveInfo(Path.GetPathRoot(Paths.Home) ?? "/").AvailableFreeSpace;
        return
        [
            (OperatingSystem.IsLinux(), "Linux"),
            (System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.X64, "64-bit (x86_64)"),
            (free > 250L * 1024 * 1024, "250 MB free space"),
            (Writable(Path.Combine(Paths.Home, ".local")), "Your home folder is writable"),
        ];
    }

    static bool Writable(string dir)
    {
        try { Directory.CreateDirectory(dir); var t = Path.Combine(dir, ".elara-test"); File.WriteAllText(t, ""); File.Delete(t); return true; }
        catch { return false; }
    }

    public static string Hash(string file)
    {
        using var s = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant();
    }

    /// <summary>If a SHA256SUMS file sits next to the program, the program must match it.</summary>
    public static bool? VerifyPackage()
    {
        var dir = Path.GetDirectoryName(Paths.Exe)!;
        var sums = new[] { "SHA256SUMS-linux.txt", "SHA256SUMS.txt" }.Select(f => Path.Combine(dir, f)).FirstOrDefault(File.Exists);
        if (sums is null) return null;
        var name = Path.GetFileName(Paths.Exe);
        var line = File.ReadLines(sums).Select(l => l.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries)).FirstOrDefault(p => p.Length == 2 && p[1].Trim().TrimStart('*') == name);
        return line is null ? null : line[0].Equals(Hash(Paths.Exe), StringComparison.OrdinalIgnoreCase);
    }

    public static async Task InstallAsync(InstallOptions o, IProgress<(double, string)> p)
    {
        var undo = new List<string>();
        var inv = new Inventory { Version = AppInfo.V, Installed = DateTime.Now };
        void Track(string f) { undo.Add(f); inv.Files.Add(f); }
        try
        {
            p.Report((0.05, "Checking the package"));
            if (VerifyPackage() == false) throw new InvalidDataException("The package does not match its SHA-256 checksum. Download it again.");

            p.Report((0.15, "Copying ELARA"));
            Directory.CreateDirectory(Dir);
            var tmp = InstalledExe + ".new";
            await Task.Run(() => File.Copy(Paths.Exe, tmp, true));
            if (Hash(tmp) != Hash(Paths.Exe)) throw new IOException("The copy is damaged.");
            File.Move(tmp, InstalledExe, true);
            File.SetUnixFileMode(InstalledExe, (UnixFileMode)0b111_101_101);
            Track(InstalledExe);
            if (Environment.GetEnvironmentVariable("ELARA_SETUP_FAIL") == "after-copy") throw new IOException("Test failure after copy.");

            p.Report((0.5, "Adding the launcher"));
            Directory.CreateDirectory(Path.GetDirectoryName(BinLink)!);
            if (File.Exists(BinLink) || new FileInfo(BinLink).LinkTarget is not null) File.Delete(BinLink);
            File.CreateSymbolicLink(BinLink, InstalledExe);
            Track(BinLink);

            Directory.CreateDirectory(Path.GetDirectoryName(IconFile)!);
            await using (var src = Res.Open("Assets/logo.png")) await using (var dst = File.Create(IconFile)) await src.CopyToAsync(dst);
            Track(IconFile);

            p.Report((0.7, "Creating shortcuts"));
            if (o.MenuEntry) { WriteDesktopFile(MenuFile, ""); Track(MenuFile); }
            if (o.DesktopShortcut)
            {
                var f = Path.Combine(DesktopFolder, "elara.desktop");
                WriteDesktopFile(f, "");
                Sh.Run("gio", "set", f, "metadata::trusted", "true");
                Track(f);
            }
            if (o.StartWithSystem) { WriteDesktopFile(AutostartFile, " --minimized"); Track(AutostartFile); }
            Sh.Run("update-desktop-database", Path.GetDirectoryName(MenuFile)!);

            p.Report((0.9, "Saving settings"));
            var s = Settings.Current;
            s.AutoUpdates = o.AutoUpdates;
            s.StartWithSystem = o.StartWithSystem;
            s.Save();
            inv.Files.Add(InventoryFile);
            File.WriteAllText(InventoryFile, JsonSerializer.Serialize(inv, new JsonSerializerOptions { WriteIndented = true }));
            p.Report((1, "Done"));
            Log.Info($"installed {inv.Version} with {inv.Files.Count} files");
        }
        catch
        {
            foreach (var f in Enumerable.Reverse(undo)) { try { File.Delete(f); } catch { } }
            Log.Warn("install failed, changes undone");
            throw;
        }
    }

    static void WriteDesktopFile(string path, string extraArgs)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $"""
            [Desktop Entry]
            Type=Application
            Name=ELARA
            GenericName=Desktop and device hub
            Comment=Personalize your desktop and see all your peripherals in one place
            Exec="{InstalledExe}"{extraArgs}
            Icon=elara
            Terminal=false
            Categories=Settings;DesktopSettings;HardwareSettings;
            Keywords=wallpaper;theme;devices;battery;mouse;headset;
            StartupWMClass=elara

            """);
        File.SetUnixFileMode(path, (UnixFileMode)0b111_101_101);
    }

    /// <summary>Replaces the installed program with a newer one, keeping a backup and restoring it on failure.</summary>
    public static async Task UpdateAsync(string newFile, IProgress<(double, string)> p)
    {
        var inv = Installed() ?? throw new InvalidOperationException("ELARA is not installed.");
        var backupDir = Paths.Dir(Path.Combine(Dir, "backup"));
        var backup = Path.Combine(backupDir, $"elara-{inv.Version}");
        p.Report((0.1, "Backing up the current version"));
        File.Copy(InstalledExe, backup, true);
        try
        {
            p.Report((0.4, "Installing the new version"));
            var staged = InstalledExe + ".new";
            await Task.Run(() => File.Copy(newFile, staged, true));
            File.SetUnixFileMode(staged, (UnixFileMode)0b111_101_101);
            var v = ReadVersion(staged) ?? throw new InvalidDataException("The new file is not a working ELARA build.");
            if (Version.Parse(v) <= Version.Parse(inv.Version)) throw new InvalidDataException($"Version {v} is not newer than {inv.Version}.");
            File.Move(staged, InstalledExe, true); // rename is atomic, the running copy keeps its own inode
            inv.Version = v;
            File.WriteAllText(InventoryFile, JsonSerializer.Serialize(inv, new JsonSerializerOptions { WriteIndented = true }));
            foreach (var old in Directory.GetFiles(backupDir).Where(f => f != backup)) File.Delete(old);
            p.Report((1, "Done"));
            Log.Info($"updated to {v}");
        }
        catch
        {
            File.Copy(backup, InstalledExe, true);
            Log.Warn("update failed, previous version restored");
            throw;
        }
    }

    /// <summary>Asks an ELARA binary for its version (it prints it and exits).</summary>
    public static string? ReadVersion(string exe)
    {
        try
        {
            var psi = new ProcessStartInfo(exe, "--version") { RedirectStandardOutput = true, UseShellExecute = false };
            psi.Environment["APPIMAGE_EXTRACT_AND_RUN"] = "1";
            using var proc = Process.Start(psi)!;
            var o = proc.StandardOutput.ReadToEnd().Trim();
            if (!proc.WaitForExit(20000)) { proc.Kill(); return null; }
            var parts = o.Split(' ');
            return parts.Length == 2 && parts[0] == "ELARA" && Version.TryParse(parts[1], out _) ? parts[1] : null;
        }
        catch { return null; }
    }

    // ---------- uninstall ----------

    static readonly string[] KnownData = ["settings.json", "restore.json", "devices.json", "wallpapers", "logs", "device-images", "themes"];

    public static List<string> Plan(UninstallMode mode)
    {
        var list = (Installed()?.Files ?? []).Where(File.Exists).ToList();
        if (File.Exists(AutostartFile) && !list.Contains(AutostartFile)) list.Add(AutostartFile);
        if (Directory.Exists(Path.Combine(Dir, "backup"))) list.Add(Path.Combine(Dir, "backup"));
        if (mode == UninstallMode.Complete)
        {
            list.Add(Paths.Config);
            list.Add(Path.Combine(Paths.DataHome, "elara"));
            list.Add(Path.Combine(Paths.Home, ".cache", "elara"));
        }
        return list;
    }

    public static List<string> Uninstall(UninstallMode mode, bool restoreDesktop)
    {
        var report = new List<string>();
        if (restoreDesktop) report.Add(L.F("{0} desktop settings restored", Journal.RestoreAll()));
        foreach (var f in (Installed()?.Files ?? []).Append(AutostartFile))
        {
            // only files under ELARA's own names
            if (!f.EndsWith("elara") && !f.EndsWith("elara.desktop") && !f.EndsWith("elara.png") && !f.EndsWith("elara-install.json")) continue;
            try { if (File.Exists(f) || new FileInfo(f).LinkTarget is not null) { File.Delete(f); report.Add(L.F("Removed {0}", f)); } }
            catch (Exception ex) { report.Add(L.F("Could not remove {0}: {1}", f, ex.Message)); }
        }
        try { if (Directory.Exists(Path.Combine(Dir, "backup"))) Directory.Delete(Path.Combine(Dir, "backup"), true); } catch { }
        try { if (Directory.Exists(Dir) && !Directory.EnumerateFileSystemEntries(Dir).Any()) Directory.Delete(Dir); } catch { }
        Sh.Run("update-desktop-database", Path.GetDirectoryName(MenuFile)!);

        if (mode == UninstallMode.Complete)
        {
            Log.Folder = Path.GetTempPath();
            RemoveKnown(Paths.Config, report);
            RemoveKnown(Path.Combine(Paths.DataHome, "elara"), report);
            var cache = Path.Combine(Paths.Home, ".cache", "elara");
            try { if (Directory.Exists(cache)) { Directory.Delete(cache, true); report.Add(L.F("Removed {0}", cache)); } } catch { }
        }
        Log.Info($"uninstalled ({mode})");
        return report;
    }

    static void RemoveKnown(string dir, List<string> report)
    {
        if (!Directory.Exists(dir)) return;
        foreach (var e in Directory.EnumerateFileSystemEntries(dir))
        {
            var name = Path.GetFileName(e);
            if (!KnownData.Contains(name)) { report.Add(L.F("Kept {0} (not created by ELARA)", e)); continue; }
            try { if (Directory.Exists(e)) Directory.Delete(e, true); else File.Delete(e); } catch (Exception ex) { report.Add(L.F("Could not remove {0}: {1}", e, ex.Message)); }
        }
        try { if (!Directory.EnumerateFileSystemEntries(dir).Any()) { Directory.Delete(dir); report.Add(L.F("Removed {0}", dir)); } } catch { }
    }

    public static void SetAutostart(bool on)
    {
        if (on && Installed() is not null) WriteDesktopFile(AutostartFile, " --minimized");
        else if (!on && File.Exists(AutostartFile)) File.Delete(AutostartFile);
        Settings.Current.StartWithSystem = on;
        Settings.Current.Save();
    }
}
