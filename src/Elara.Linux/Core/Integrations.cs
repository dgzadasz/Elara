namespace Elara.Core;

public sealed record Integration(string Name, string Purpose, string Publisher, string AppId, string Route, string RouteLabel, bool Installed)
{
    public string Page => $"https://flathub.org/apps/{AppId}";
}

/// <summary>
/// Linux counterparts of the Windows integrations, installed from Flathub with Flatpak (per user,
/// no root) after the user confirms, opened with "flatpak run" and removed with "flatpak uninstall".
/// </summary>
public static class Integrations
{
    static readonly (string Name, string Purpose, string Publisher, string Id, string Route, string RouteLabel)[] Known =
    [
        ("Extension Manager", "Install GNOME Shell extensions: docks, panels, blur, menus", "Matthew Jakeman", "com.mattjakeman.ExtensionManager", "dock", "Dock"),
        ("Refine", "Advanced GNOME settings: fonts, window buttons, behavior", "TheEvilSkeleton", "page.tesk.Refine", "desktop", "Desktop"),
        ("Hidamari", "Video and animated wallpapers", "Jeffshee", "io.github.jeffshee.Hidamari", "wallpapers", "Wallpapers"),
        ("Piper", "Gaming mouse buttons, DPI and lighting (libratbag)", "libratbag", "org.freedesktop.Piper", "devicesettings", "Device Settings"),
        ("EasyEffects", "Equalizer and effects for headsets and microphones", "Wellington Wallace", "com.github.wwmm.easyeffects", "mydevices", "My Devices"),
        ("Mission Center", "CPU, memory, disk and GPU monitor", "Mission Center Developers", "io.missioncenter.MissionCenter", "widgets", "Widgets"),
        ("Login Manager Settings", "Customize the GNOME login screen", "Mazhar Hussain", "io.github.realmazharhussain.GdmSettings", "themes", "Themes"),
    ];

    public static bool FlatpakAvailable => Sh.Has("flatpak");

    public static List<Integration> Detect()
    {
        var installed = FlatpakAvailable ? Sh.Run("flatpak", "list", "--app", "--columns=application").Out.Split('\n').Select(s => s.Trim()).ToHashSet() : [];
        return Known.Select(k => new Integration(k.Name, k.Purpose, k.Publisher, k.Id, k.Route, k.RouteLabel, installed.Contains(k.Id))).ToList();
    }

    public static async Task<int> InstallAsync(Integration i)
    {
        await Sh.RunAsync("flatpak", "remote-add", "--user", "--if-not-exists", "flathub", "https://dl.flathub.org/repo/flathub.flatpakrepo");
        return (await Sh.RunAsync("flatpak", "install", "--user", "-y", "--noninteractive", "flathub", i.AppId)).Code;
    }

    public static async Task<int> UninstallAsync(Integration i)
    {
        var r = await Sh.RunAsync("flatpak", "uninstall", "--user", "-y", "--noninteractive", i.AppId);
        if (r.Code != 0) r = await Sh.RunAsync("flatpak", "uninstall", "-y", "--noninteractive", i.AppId); // installed system-wide
        return r.Code;
    }

    public static void Open(Integration i) => Sh.Start("flatpak", "run", i.AppId);
}
