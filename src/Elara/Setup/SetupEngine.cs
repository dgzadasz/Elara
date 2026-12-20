using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using Elara.Core;
using Microsoft.Win32;

namespace Elara.Setup;

public enum InstallScope { CurrentUser, AllUsers }
public enum UninstallMode { Normal, Complete }

public sealed class InstallOptions
{
    public InstallScope Scope { get; set; } = InstallScope.CurrentUser;
    public string Directory { get; set; } = SetupEngine.DefaultDirectory(InstallScope.CurrentUser);
    public bool DesktopShortcut { get; set; } = true;
    public bool StartMenuShortcut { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public bool AutoUpdates { get; set; } = true;
}

/// <summary>Everything the installer created. The uninstaller removes only what is listed here.</summary>
public sealed class Inventory
{
    public string Product { get; set; } = "ELARA";
    public string Version { get; set; } = "";
    public InstallScope Scope { get; set; }
    public string Directory { get; set; } = "";
    public DateTime Installed { get; set; }
    public DateTime Updated { get; set; }
    public List<string> Files { get; set; } = [];
    public List<string> Shortcuts { get; set; } = [];
    public List<RegistryItem> Registry { get; set; } = [];
    /// <summary>ELARA creates no services, scheduled tasks or shared dependencies; kept explicit so the uninstaller can say so.</summary>
    public List<string> Services { get; set; } = [];
    public List<string> ScheduledTasks { get; set; } = [];
    public List<string> Dependencies { get; set; } = [];
}

public sealed record RegistryItem(string Hive, string Key, string? Value);

public sealed record InstalledProduct(string Directory, Version Version, InstallScope Scope, string ExePath, Inventory? Inventory);

public sealed record SetupStep(string Title, string Detail);

/// <summary>
/// Install, update and uninstall share this engine. The setup program is ELARA itself: it copies its
/// own executable into place, so the installed app, the installer and the updater are always the same build.
/// </summary>
public static class SetupEngine
{
    public const string ProductKey = "ELARA";
    public const string InventoryFile = "elara-install.json";
    const string UninstallRoot = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + ProductKey;
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const long RequiredBytes = 250L * 1024 * 1024;

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Version Current => typeof(App).Assembly.GetName().Version ?? new Version(0, 0, 0);
    public static string CurrentLabel => Current.ToString(3);
    public static string SelfPath => Environment.ProcessPath ?? throw new InvalidOperationException("Unknown executable path.");

    /// <summary>Test hook for the rollback path: set ELARA_SETUP_FAIL=after-copy to make an install or update fail late.</summary>
    static void FaultPoint(string name)
    {
        if (string.Equals(Environment.GetEnvironmentVariable("ELARA_SETUP_FAIL"), name, StringComparison.OrdinalIgnoreCase))
            throw new IOException($"Simulated failure at '{name}' (ELARA_SETUP_FAIL).");
    }

    public static string DefaultDirectory(InstallScope scope) => scope == InstallScope.AllUsers
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), ProductKey)
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", ProductKey);

    public static bool IsElevated
    {
        get
        {
            using var id = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    // ---- detection --------------------------------------------------------------------------

    public static InstalledProduct? Detect()
    {
        foreach (var (hive, scope) in new[] { (Registry.CurrentUser, InstallScope.CurrentUser), (Registry.LocalMachine, InstallScope.AllUsers) })
        {
            try
            {
                using var k = hive.OpenSubKey(UninstallRoot);
                if (k?.GetValue("InstallLocation") is not string dir || dir.Length == 0) continue;
                var exe = Path.Combine(dir, "Elara.exe");
                if (!File.Exists(exe)) continue;
                var inventory = ReadInventory(dir);
                var version = FileVersion(exe) ?? (Version.TryParse(k.GetValue("DisplayVersion") as string, out var v) ? v : new Version(0, 0, 0));
                return new InstalledProduct(dir, version, scope, exe, inventory);
            }
            catch (Exception ex) { Log.Warn($"setup detect ({scope}): {ex.Message}"); }
        }
        return null;
    }

    public static Inventory? ReadInventory(string dir)
    {
        try
        {
            var f = Path.Combine(dir, InventoryFile);
            return File.Exists(f) ? JsonSerializer.Deserialize<Inventory>(File.ReadAllText(f)) : null;
        }
        catch (Exception ex) { Log.Warn($"inventory unreadable: {ex.Message}"); return null; }
    }

    public static Version? FileVersion(string exe)
    {
        try
        {
            var fv = FileVersionInfo.GetVersionInfo(exe);
            return new Version(fv.FileMajorPart, fv.FileMinorPart, fv.FileBuildPart);
        }
        catch { return null; }
    }

    static Version Short(Version v) => new(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build));
    public static int Compare(Version a, Version b) => Short(a).CompareTo(Short(b));

    /// <summary>Running copies of ELARA started from a folder (the setup process itself is ignored).</summary>
    public static List<Process> RunningFrom(string dir)
    {
        var list = new List<Process>();
        var self = Environment.ProcessId;
        foreach (var p in Process.GetProcessesByName("Elara"))
        {
            try
            {
                if (p.Id == self) continue;
                var path = p.MainModule?.FileName;
                if (path is not null && Path.GetDirectoryName(path)!.TrimEnd('\\').Equals(dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    list.Add(p);
            }
            catch { /* access denied: not ours to judge */ }
        }
        return list;
    }

    /// <summary>Asks running copies to close (like clicking X). Never kills them.</summary>
    public static async Task<bool> CloseRunningAsync(string dir, TimeSpan timeout)
    {
        var procs = RunningFrom(dir);
        foreach (var p in procs)
        {
            try { p.CloseMainWindow(); } catch { }
        }
        var until = DateTime.Now + timeout;
        while (DateTime.Now < until)
        {
            if (RunningFrom(dir).Count == 0) return true;
            await Task.Delay(250);
        }
        return RunningFrom(dir).Count == 0;
    }

    // ---- requirements -----------------------------------------------------------------------

    public static List<(string Check, bool Ok, string Detail)> CheckRequirements(string dir)
    {
        var list = new List<(string, bool, string)>();
        list.Add(("Windows 10 2004 or newer", SystemInfo.Build >= 19041, $"{SystemInfo.ProductName} build {SystemInfo.Build}"));
        list.Add(("64-bit Windows", Environment.Is64BitOperatingSystem, Environment.Is64BitOperatingSystem ? "x64" : "32-bit is not supported"));
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))!);
            var free = drive.AvailableFreeSpace;
            list.Add(("Free space", free >= RequiredBytes, $"{free / 1073741824.0:0.0} GB free on {drive.Name.TrimEnd('\\')}, 250 MB needed"));
        }
        catch (Exception ex) { list.Add(("Free space", false, ex.Message)); }
        list.Add(("Folder can be written", CanWrite(dir, out var why), why));
        return list;
    }

    static bool CanWrite(string dir, out string detail)
    {
        try
        {
            var probe = dir;
            while (!System.IO.Directory.Exists(probe)) probe = Path.GetDirectoryName(probe) ?? throw new IOException("No existing parent folder.");
            var test = Path.Combine(probe, $".elara-write-test-{Guid.NewGuid():N}");
            File.WriteAllText(test, "");
            File.Delete(test);
            detail = "OK";
            return true;
        }
        catch (UnauthorizedAccessException) { detail = "Needs administrator rights. Choose 'All users' or another folder."; return false; }
        catch (Exception ex) { detail = ex.Message; return false; }
    }

    // ---- install ----------------------------------------------------------------------------

    public static async Task<Inventory> InstallAsync(InstallOptions o, IProgress<SetupStep> progress)
    {
        var dir = Path.GetFullPath(o.Directory);
        var hive = o.Scope == InstallScope.AllUsers ? Registry.LocalMachine : Registry.CurrentUser;
        var inv = new Inventory { Version = CurrentLabel, Scope = o.Scope, Directory = dir, Installed = DateTime.Now, Updated = DateTime.Now };
        var created = new List<Action>();            // undo steps, run in reverse if anything fails
        bool dirExisted = System.IO.Directory.Exists(dir);

        try
        {
            progress.Report(new("Preparing", "Creating the installation folder"));
            System.IO.Directory.CreateDirectory(dir);
            if (!dirExisted) created.Add(() => TryDeleteEmptyDir(dir));

            progress.Report(new("Copying ELARA", "Writing Elara.exe and checking it"));
            var exe = Path.Combine(dir, "Elara.exe");
            await CopyVerifiedAsync(SelfPath, exe);
            created.Add(() => TryDelete(exe));
            inv.Files.Add("Elara.exe");
            FaultPoint("after-copy");

            progress.Report(new("Registering", "Adding ELARA to Installed apps"));
            WriteUninstallEntry(hive, dir, exe);
            created.Add(() => { try { hive.DeleteSubKeyTree(UninstallRoot, false); } catch { } });
            inv.Registry.Add(new(HiveName(hive), UninstallRoot, null));

            if (o.StartMenuShortcut || o.DesktopShortcut) progress.Report(new("Shortcuts", "Creating the shortcuts you chose"));
            if (o.StartMenuShortcut)
            {
                var folder = Environment.GetFolderPath(o.Scope == InstallScope.AllUsers ? Environment.SpecialFolder.CommonPrograms : Environment.SpecialFolder.Programs);
                var lnk = Path.Combine(folder, "ELARA.lnk");
                Shortcut.Create(lnk, exe, dir, "YOUR WINDOWS. YOUR EXPERIENCE.");
                created.Add(() => TryDelete(lnk));
                inv.Shortcuts.Add(lnk);
            }
            if (o.DesktopShortcut)
            {
                var folder = Environment.GetFolderPath(o.Scope == InstallScope.AllUsers ? Environment.SpecialFolder.CommonDesktopDirectory : Environment.SpecialFolder.DesktopDirectory);
                var lnk = Path.Combine(folder, "ELARA.lnk");
                Shortcut.Create(lnk, exe, dir, "YOUR WINDOWS. YOUR EXPERIENCE.");
                created.Add(() => TryDelete(lnk));
                inv.Shortcuts.Add(lnk);
            }

            progress.Report(new("Configuring", "Applying your choices"));
            if (o.StartWithWindows)
            {
                using var run = Registry.CurrentUser.CreateSubKey(RunKey, true);
                run.SetValue("Elara", $"\"{exe}\" --minimized");
                created.Add(() => { using var r = Registry.CurrentUser.OpenSubKey(RunKey, true); r?.DeleteValue("Elara", false); });
                inv.Registry.Add(new("HKCU", RunKey, "Elara"));
            }
            AppSettings.Current.AutoCheckUpdates = o.AutoUpdates;
            AppSettings.Current.StartWithWindows = o.StartWithWindows;
            AppSettings.Current.Save();

            WriteInventory(dir, inv);
            created.Add(() => TryDelete(Path.Combine(dir, InventoryFile)));
            inv.Files.Add(InventoryFile);
            WriteInventory(dir, inv);

            Log.Info($"installed {CurrentLabel} to {dir} ({o.Scope})");
            return inv;
        }
        catch (Exception ex)
        {
            Log.Error("install failed, rolling back", ex);
            progress.Report(new("Rolling back", "Removing what was added so far"));
            for (int i = created.Count - 1; i >= 0; i--)
            {
                try { created[i](); } catch (Exception undo) { Log.Warn($"rollback step failed: {undo.Message}"); }
            }
            throw;
        }
    }

    static void WriteUninstallEntry(RegistryKey hive, string dir, string exe)
    {
        using var k = hive.CreateSubKey(UninstallRoot, true);
        k.SetValue("DisplayName", "ELARA");
        k.SetValue("DisplayVersion", CurrentLabel);
        k.SetValue("Publisher", "dgzadasz");
        k.SetValue("DisplayIcon", $"\"{exe}\",0");
        k.SetValue("InstallLocation", dir);
        k.SetValue("UninstallString", $"\"{exe}\" --uninstall");
        k.SetValue("QuietUninstallString", $"\"{exe}\" --uninstall --silent --mode normal");
        k.SetValue("URLInfoAbout", "https://github.com/" + AppSettings.Current.UpdateRepo);
        k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
        k.SetValue("EstimatedSize", (int)(new FileInfo(exe).Length / 1024), RegistryValueKind.DWord);
        k.SetValue("NoModify", 1, RegistryValueKind.DWord);
        k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    static void WriteInventory(string dir, Inventory inv) =>
        File.WriteAllText(Path.Combine(dir, InventoryFile), JsonSerializer.Serialize(inv, Json));

    // ---- update -----------------------------------------------------------------------------

    /// <summary>
    /// Replaces the installed Elara.exe with this build. The old file is kept in backup\ until the new
    /// one is in place and verified; any failure puts the old one back.
    /// </summary>
    public static async Task UpdateAsync(string dir, IProgress<SetupStep> progress)
    {
        dir = Path.GetFullPath(dir);
        var exe = Path.Combine(dir, "Elara.exe");
        if (!File.Exists(exe)) throw new FileNotFoundException("ELARA is not installed in this folder.", exe);

        var installed = FileVersion(exe) ?? new Version(0, 0, 0);
        progress.Report(new("Checking versions", $"Installed {installed.ToString(3)}, this update {CurrentLabel}"));
        if (Compare(Current, installed) < 0)
            throw new InvalidOperationException($"A newer version ({installed.ToString(3)}) is already installed.");

        if (RunningFrom(dir).Count > 0)
        {
            progress.Report(new("Waiting for ELARA to close", "Your settings stay as they are"));
            if (!await CloseRunningAsync(dir, TimeSpan.FromSeconds(20)))
                throw new InvalidOperationException("ELARA is still open. Close it and try again.");
        }

        var backupDir = Path.Combine(dir, "backup");
        System.IO.Directory.CreateDirectory(backupDir);
        var backup = Path.Combine(backupDir, $"Elara-{installed.ToString(3)}.exe");
        var staged = Path.Combine(dir, "Elara.exe.new");

        progress.Report(new("Backing up", $"Keeping a copy of version {installed.ToString(3)}"));
        File.Copy(exe, backup, true);

        try
        {
            progress.Report(new("Copying the new version", "Writing and verifying the new Elara.exe"));
            await CopyVerifiedAsync(SelfPath, staged);
            File.Replace(staged, exe, null);
            FaultPoint("after-copy");

            var now = FileVersion(exe);
            if (now is null || Compare(now, Current) != 0) throw new IOException("The new file did not report the expected version.");

            progress.Report(new("Finishing", "Updating the installation record"));
            var inv = ReadInventory(dir);
            if (inv is not null)
            {
                inv.Version = CurrentLabel;
                inv.Updated = DateTime.Now;
                var rel = Path.Combine("backup", Path.GetFileName(backup));
                inv.Files.RemoveAll(f => f.StartsWith("backup", StringComparison.OrdinalIgnoreCase));
                inv.Files.Add(rel);
                WriteInventory(dir, inv);
                var hive = inv.Scope == InstallScope.AllUsers ? Registry.LocalMachine : Registry.CurrentUser;
                using var k = hive.OpenSubKey(UninstallRoot, true);
                k?.SetValue("DisplayVersion", CurrentLabel);
                k?.SetValue("EstimatedSize", (int)(new FileInfo(exe).Length / 1024), RegistryValueKind.DWord);
            }
            // only the most recent backup is kept
            foreach (var old in System.IO.Directory.GetFiles(backupDir, "Elara-*.exe"))
                if (!old.Equals(backup, StringComparison.OrdinalIgnoreCase)) TryDelete(old);

            Log.Info($"updated {dir} from {installed.ToString(3)} to {CurrentLabel}");
        }
        catch (Exception ex)
        {
            Log.Error("update failed, restoring the previous version", ex);
            progress.Report(new("Restoring", $"Putting version {installed.ToString(3)} back"));
            TryDelete(staged);
            File.Copy(backup, exe, true);
            throw;
        }
    }

    // ---- uninstall --------------------------------------------------------------------------

    public sealed record RemovalPlan(List<string> Remove, List<string> Keep, List<string> Skipped);

    /// <summary>What an uninstall would touch, for the confirmation screen. Computed, never guessed.</summary>
    public static RemovalPlan Plan(InstalledProduct p, UninstallMode mode)
    {
        var remove = new List<string>();
        var keep = new List<string>();
        var skipped = new List<string>();
        var inv = p.Inventory;
        remove.Add($"Program files in {p.Directory}");
        foreach (var s in inv?.Shortcuts ?? []) if (File.Exists(s)) remove.Add($"Shortcut {s}");
        remove.Add("ELARA entry in Installed apps");
        if (RunValuePointsTo(p.Directory)) remove.Add("Start with Windows entry");
        var data = DataRoot();
        if (mode == UninstallMode.Complete)
        {
            if (System.IO.Directory.Exists(data)) remove.Add($"Settings, logs, restore points, themes, wallpapers and pictures in {data}");
            var cache = ExtractionCache();
            if (cache is not null) remove.Add($"Runtime cache in {cache}");
        }
        else if (System.IO.Directory.Exists(data)) keep.Add($"Your settings and data in {data}");
        skipped.Add("No services, scheduled tasks or shared components were installed, so none are removed.");
        return new(remove, keep, skipped);
    }

    /// <summary>Removes ELARA. Only paths and keys that belong to it are touched; anything unknown is left and reported.</summary>
    public static List<string> Uninstall(InstalledProduct p, UninstallMode mode, bool restoreWindows, IProgress<SetupStep> progress)
    {
        var report = new List<string>();
        var dir = Path.GetFullPath(p.Directory);
        var inv = p.Inventory ?? new Inventory { Directory = dir, Files = ["Elara.exe", InventoryFile] };
        var hive = p.Scope == InstallScope.AllUsers ? Registry.LocalMachine : Registry.CurrentUser;

        if (restoreWindows)
        {
            progress.Report(new("Restoring Windows", "Putting back the look you had before ELARA"));
            try
            {
                var first = RestoreEngine.List().LastOrDefault();
                if (first is not null) { RestoreEngine.Restore(first); report.Add($"Windows settings restored to \"{first.Reason}\"."); }
            }
            catch (Exception ex) { report.Add($"Windows settings could not be restored: {ex.Message}"); }
        }

        progress.Report(new("Removing shortcuts", "Only the shortcuts the installer created"));
        foreach (var s in inv.Shortcuts)
        {
            if (!File.Exists(s)) continue;
            var target = Shortcut.Target(s);
            if (target is null || target.Equals(Path.Combine(dir, "Elara.exe"), StringComparison.OrdinalIgnoreCase)) TryDelete(s);
            else report.Add($"Kept {s}: it now points to {target}.");
        }

        progress.Report(new("Removing program files", dir));
        foreach (var f in inv.Files.Append("Elara.exe.new").Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var full = Path.GetFullPath(Path.Combine(dir, f));
            if (!full.StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
            // a file that is still closing can be locked for a moment
            for (int attempt = 0; attempt < 10 && File.Exists(full); attempt++)
            {
                TryDelete(full);
                if (File.Exists(full)) Thread.Sleep(300);
            }
            if (File.Exists(full)) report.Add($"Could not remove {full}: it is in use. Delete it after restarting.");
        }
        foreach (var old in SafeFiles(Path.Combine(dir, "backup"), "Elara-*.exe")) TryDelete(old);
        TryDeleteEmptyDir(Path.Combine(dir, "backup"));
        // portable data inside the program folder belongs to ELARA too
        if (mode == UninstallMode.Complete) RemoveDataFolder(Path.Combine(dir, "data"), report);
        if (!TryDeleteEmptyDir(dir) && System.IO.Directory.Exists(dir))
            report.Add($"Kept {dir}: it contains files ELARA did not create.");

        progress.Report(new("Cleaning the registry", "Only ELARA's own entries"));
        try { hive.DeleteSubKeyTree(UninstallRoot, false); } catch (Exception ex) { report.Add($"Installed apps entry: {ex.Message}"); }
        foreach (var r in inv.Registry.Where(r => r.Value is not null))
        {
            var h = r.Hive == "HKLM" ? Registry.LocalMachine : Registry.CurrentUser;
            try { using var k = h.OpenSubKey(r.Key, true); k?.DeleteValue(r.Value!, false); } catch { }
        }
        if (RunValuePointsTo(dir))
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey, true);
            run?.DeleteValue("Elara", false);
        }

        if (mode == UninstallMode.Complete)
        {
            progress.Report(new("Removing your ELARA data", "Settings, logs, restore points and caches"));
            Log.Info("complete uninstall: removing data folder");
            RemoveDataFolder(DataRoot(), report);
            var cache = ExtractionCache();
            if (cache is not null) report.Add("The runtime cache is removed after this window closes.");
        }

        return report;
    }

    static bool RunValuePointsTo(string dir)
    {
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey);
            return run?.GetValue("Elara") is string v && v.Contains(Path.Combine(dir, "Elara.exe"), StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    public static string DataRoot() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Elara");

    /// <summary>The folder .NET unpacks ELARA's native libraries into. Named after the app, so it is ours.</summary>
    public static string? ExtractionCache()
    {
        var p = Path.Combine(Path.GetTempPath(), ".net", "Elara");
        return System.IO.Directory.Exists(p) ? p : null;
    }

    static readonly string[] KnownData = ["settings.json", "logs", "backups", "wallpapers", "themes", "updates", "device-images", "languages", "cache", "devices.json"];

    /// <summary>Deletes only the entries ELARA creates in its data folder; anything else stays and is reported.</summary>
    static void RemoveDataFolder(string root, List<string> report)
    {
        if (!System.IO.Directory.Exists(root)) return;
        foreach (var name in KnownData)
        {
            var path = Path.Combine(root, name);
            try
            {
                if (File.Exists(path)) File.Delete(path);
                else if (System.IO.Directory.Exists(path)) System.IO.Directory.Delete(path, true);
            }
            catch (Exception ex) { report.Add($"Could not remove {path}: {ex.Message}"); }
        }
        if (!TryDeleteEmptyDir(root))
            report.Add($"Kept {root}: it contains files ELARA did not create.");
    }

    /// <summary>After the uninstaller exits: removes its temporary copy and the runtime cache.</summary>
    public static void ScheduleSelfCleanup(bool includeCache)
    {
        var self = SelfPath;
        var tempDir = Path.GetDirectoryName(self)!;
        var parts = new List<string> { "ping 127.0.0.1 -n 4 > nul" };
        if (tempDir.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase) && Path.GetFileName(tempDir).StartsWith("elara-uninstall-", StringComparison.OrdinalIgnoreCase))
            parts.Add($"rd /s /q \"{tempDir}\"");
        var cache = includeCache ? ExtractionCache() : null;
        if (cache is not null) parts.Add($"rd /s /q \"{cache}\"");
        if (parts.Count == 1) return;
        Process.Start(new ProcessStartInfo("cmd.exe", "/c " + string.Join(" & ", parts)) { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
    }

    /// <summary>The uninstaller cannot delete the exe it runs from, so it continues from a temporary copy.</summary>
    public static string CopyToTemp()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"elara-uninstall-{Guid.NewGuid():N}");
        System.IO.Directory.CreateDirectory(dir);
        var copy = Path.Combine(dir, "Elara-uninstall.exe");
        File.Copy(SelfPath, copy, true);
        return copy;
    }

    // ---- helpers ----------------------------------------------------------------------------

    public static async Task CopyVerifiedAsync(string source, string target)
    {
        var temp = target + ".partial";
        await using (var src = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        await using (var dst = new FileStream(temp, FileMode.Create, FileAccess.Write))
            await src.CopyToAsync(dst);
        if (!HashOf(source).SequenceEqual(HashOf(temp)))
        {
            TryDelete(temp);
            throw new IOException("The copied file does not match the original. Nothing was changed.");
        }
        File.Move(temp, target, true);
    }

    public static byte[] HashOf(string file)
    {
        using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return SHA256.HashData(s);
    }

    public static string HashHex(string file) => Convert.ToHexString(HashOf(file)).ToLowerInvariant();

    static IEnumerable<string> SafeFiles(string dir, string pattern) =>
        System.IO.Directory.Exists(dir) ? System.IO.Directory.GetFiles(dir, pattern) : [];

    static string HiveName(RegistryKey k) => k == Registry.LocalMachine ? "HKLM" : "HKCU";

    static void TryDelete(string file)
    {
        try { if (File.Exists(file)) File.Delete(file); } catch (Exception ex) { Log.Warn($"could not delete {file}: {ex.Message}"); }
    }

    static bool TryDeleteEmptyDir(string dir)
    {
        try
        {
            if (!System.IO.Directory.Exists(dir)) return true;
            if (System.IO.Directory.EnumerateFileSystemEntries(dir).Any()) return false;
            System.IO.Directory.Delete(dir);
            return true;
        }
        catch { return false; }
    }
}

/// <summary>.lnk files through the Windows Script Host shell object.</summary>
static class Shortcut
{
    public static void Create(string lnk, string target, string workDir, string description)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Windows Script Host is not available.");
        dynamic shell = Activator.CreateInstance(type)!;
        try
        {
            dynamic s = shell.CreateShortcut(lnk);
            s.TargetPath = target;
            s.WorkingDirectory = workDir;
            s.Description = description;
            s.IconLocation = target + ",0";
            s.Save();
            Marshal.FinalReleaseComObject(s);
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }

    public static string? Target(string lnk)
    {
        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type is null) return null;
            dynamic shell = Activator.CreateInstance(type)!;
            try
            {
                dynamic s = shell.CreateShortcut(lnk);
                string t = s.TargetPath;
                Marshal.FinalReleaseComObject(s);
                return t;
            }
            finally { Marshal.FinalReleaseComObject(shell); }
        }
        catch { return null; }
    }
}
