using System.Text.Json;
using Elara.Deskspace;
using Microsoft.Win32;

namespace Elara.Core;

public sealed class RegEntry
{
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Existed { get; set; }
    public string Kind { get; set; } = "";
    public string? Data { get; set; }
}

public sealed class Snapshot
{
    public string Id { get; set; } = "";
    public DateTime Created { get; set; }
    public string Reason { get; set; } = "";
    public List<RegEntry> Entries { get; set; } = [];
    public string? Wallpaper { get; set; }
    public bool? DesktopIcons { get; set; }
    public string? PowerPlan { get; set; }

    public string CreatedLabel => Created.ToString("dd/MM/yyyy HH:mm");
}

/// <summary>
/// Every value ELARA is allowed to touch lives here. Anything outside this list is never written.
/// Snapshots are plain json files in the backups folder, so a user can always inspect them.
/// </summary>
public static class RestoreEngine
{
    public static readonly (string Path, string Name)[] Managed =
    [
        (RegPaths.Personalize, "AppsUseLightTheme"),
        (RegPaths.Personalize, "SystemUsesLightTheme"),
        (RegPaths.Personalize, "EnableTransparency"),
        (RegPaths.Personalize, "ColorPrevalence"),
        (RegPaths.Advanced, "TaskbarAl"),
        (RegPaths.Advanced, "TaskbarSmallIcons"),
        (RegPaths.Advanced, "ShowTaskViewButton"),
        (RegPaths.Advanced, "HideIcons"),
        (RegPaths.Advanced, "Start_Layout"),
        (RegPaths.Advanced, "Start_TrackDocs"),
        (RegPaths.Advanced, "Start_TrackProgs"),
        (RegPaths.Search, "SearchboxTaskbarMode"),
        (RegPaths.Desktop, "WallpaperStyle"),
        (RegPaths.Desktop, "TileWallpaper"),
        // FPS & Games
        (Performance.GameBar, "AutoGameModeEnabled"),
        (Performance.GameConfig, "GameDVR_Enabled"),
        (Performance.GameDvr, "AppCaptureEnabled"),
        (Performance.Mouse, "MouseSpeed"),
        (Performance.Mouse, "MouseThreshold1"),
        (Performance.Mouse, "MouseThreshold2"),
        (Performance.GpuPrefs, "DirectXUserGlobalSettings"),
    ];

    static string? _sessionSnapshot;

    public static void EnsureSessionSnapshot()
    {
        if (_sessionSnapshot is not null) return;
        _sessionSnapshot = Capture("Before changes (session)").Id;
    }

    public static Snapshot Capture(string reason)
    {
        var snap = new Snapshot
        {
            Id = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"),
            Created = DateTime.Now,
            Reason = reason,
            Wallpaper = WinTweaks.GetWallpaper(),
            DesktopIcons = WinTweaks.DesktopIconsVisible(),
            PowerPlan = PowerPlans.ActiveId(),
        };

        foreach (var (path, name) in Managed)
        {
            var e = new RegEntry { Path = path, Name = name };
            using var key = Registry.CurrentUser.OpenSubKey(path);
            var value = key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (key is not null && value is not null)
            {
                var kind = key.GetValueKind(name);
                e.Existed = true;
                e.Kind = kind.ToString();
                e.Data = kind switch
                {
                    RegistryValueKind.Binary => Convert.ToBase64String((byte[])value),
                    _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture),
                };
            }
            snap.Entries.Add(e);
        }

        File.WriteAllText(Path.Combine(AppPaths.Backups, snap.Id + ".json"),
            JsonSerializer.Serialize(snap, new JsonSerializerOptions { WriteIndented = true }));
        Log.Info($"snapshot {snap.Id} created: {reason}");
        return snap;
    }

    public static List<Snapshot> List()
    {
        var list = new List<Snapshot>();
        foreach (var f in Directory.EnumerateFiles(AppPaths.Backups, "*.json"))
        {
            try
            {
                var s = JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(f));
                if (s is not null) list.Add(s);
            }
            catch (Exception ex) { Log.Warn($"skipping broken snapshot {f}: {ex.Message}"); }
        }
        return list.OrderByDescending(s => s.Created).ToList();
    }

    public static Snapshot? Find(string id) => List().FirstOrDefault(s => s.Id == id);

    public static void Restore(Snapshot snap)
    {
        Log.Info($"restoring snapshot {snap.Id} ({snap.Reason})");
        foreach (var e in snap.Entries)
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(e.Path, true);
                if (!e.Existed || e.Data is null)
                {
                    key.DeleteValue(e.Name, false);
                    continue;
                }
                var kind = Enum.Parse<RegistryValueKind>(e.Kind);
                object value = kind switch
                {
                    RegistryValueKind.DWord => int.Parse(e.Data),
                    RegistryValueKind.QWord => long.Parse(e.Data),
                    RegistryValueKind.Binary => Convert.FromBase64String(e.Data),
                    _ => e.Data,
                };
                key.SetValue(e.Name, value, kind);
            }
            catch (Exception ex) { Log.Error($"restore failed for {e.Path}\\{e.Name}", ex); }
        }

        if (!string.IsNullOrEmpty(snap.Wallpaper) && File.Exists(snap.Wallpaper))
            WinTweaks.SetWallpaperRaw(snap.Wallpaper);
        if (snap.DesktopIcons is bool icons)
            WinTweaks.SetDesktopIcons(icons);

        if (snap.PowerPlan is { } plan && plan != PowerPlans.ActiveId()) PowerPlans.SetActive(plan);
        Performance.ApplyMouse();

        WinTweaks.Broadcast();
        Notifications.Post("Deskspace", "Previous state restored", snap.Reason);
    }
}
