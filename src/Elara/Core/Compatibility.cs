using Microsoft.Win32;

namespace Elara.Core;

public enum Support { Available, Partial, External, Unsupported, Planned }

public sealed record FeatureStatus(string Area, string Feature, Support Support, string Note);

public static class SystemInfo
{
    public static int Build { get; } = ReadBuild();
    public static bool IsWindows11 => Build >= 22000;

    public static string ProductName => IsWindows11 ? "Windows 11" : "Windows 10";

    public static string DisplayVersion
    {
        get
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            return k?.GetValue("DisplayVersion") as string ?? k?.GetValue("ReleaseId") as string ?? "";
        }
    }

    public static string Edition
    {
        get
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            return k?.GetValue("EditionID") as string ?? "";
        }
    }

    static int ReadBuild()
    {
        // Environment.OSVersion is reliable on .NET 5+ (no manifest lie)
        return Environment.OSVersion.Version.Build;
    }
}

public static class Compatibility
{
    public static IReadOnlyList<FeatureStatus> All()
    {
        bool w11 = SystemInfo.IsWindows11;
        return
        [
            new("Deskspace", "Static wallpaper", Support.Available, "SystemParametersInfo"),
            new("Deskspace", "Apps / system dark mode", Support.Available, "Personalize registry values"),
            new("Deskspace", "Transparency effects", Support.Available, "Personalize registry values"),
            new("Deskspace", "Show / hide desktop icons", Support.Available, "Shell desktop view"),
            new("Deskspace", "Animated and video wallpaper", Support.Available, "Video and GIF behind the desktop icons"),
            new("Taskbar", "Alignment (left / center)", w11 ? Support.Available : Support.Unsupported, w11 ? "TaskbarAl" : "Windows 11 only"),
            new("Taskbar", "Small buttons", w11 ? Support.Unsupported : Support.Available, w11 ? "Removed by Microsoft on Windows 11" : "TaskbarSmallIcons"),
            new("Taskbar", "Search box mode", Support.Available, "SearchboxTaskbarMode"),
            new("Taskbar", "Task View button", Support.Available, "ShowTaskViewButton"),
            new("Taskbar", "Accent color on taskbar", Support.Partial, "Only visible when Windows mode is dark"),
            new("Taskbar", "Custom transparency / height", Support.External, "Needs third-party shell mods (ex: TranslucentTB, Windhawk)"),
            new("Start", "Layout (more pins / more recommendations)", w11 ? Support.Available : Support.Unsupported, w11 ? "Start_Layout, 22H2+" : "Windows 11 only"),
            new("Start", "Recently opened items", Support.Available, "Start_TrackDocs / Start_TrackProgs"),
            new("Start", "Replacing the Start menu", Support.External, "ELARA will never replace the shell silently"),
            new("Modes", "One Click Windows Modes", Support.Available, "Backup + full undo before every apply"),
            new("Widgets", "Desktop widgets", Support.Planned, "Phase 3"),
            new("Dock", "Dock Studio", Support.Planned, "Phase 3"),
            new("Devices", "Device detection (USB / HID / Bluetooth)", Support.Available, "PnP enumeration, VID/PID"),
            new("Devices", "Bluetooth battery", Support.Partial, "Only when the device reports it to Windows"),
            new("Devices", "Xbox / XInput controller battery", Support.Available, "Level only (empty/low/medium/full)"),
            new("Devices", "2.4 GHz receiver battery", Support.External, "Proprietary protocols, needs vendor adapters (Phase 8)"),
            new("Devices", "DPI, polling rate, RGB, macros", Support.External, "Vendor adapters (Phase 8)"),
            new("Community", "Community themes", Support.Planned, "Phase 9"),
        ];
    }

    public static string Label(Support s) => s switch
    {
        Support.Available => "Available",
        Support.Partial => "Partial",
        Support.External => "External dependency",
        Support.Unsupported => "Not supported",
        _ => "Planned",
    };
}
