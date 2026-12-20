using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Elara.Core;
using Microsoft.Win32;

namespace Elara.Deskspace;

public static class RegPaths
{
    public const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    public const string Advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    public const string Search = @"Software\Microsoft\Windows\CurrentVersion\Search";
    public const string Desktop = @"Control Panel\Desktop";
}

public enum WallpaperFit { Fill, Fit, Stretch, Center, Span }

/// <summary>
/// Thin, documented wrappers over per-user Windows settings. Only HKCU values from
/// RestoreEngine.Managed are written. No system files, services or drivers are touched.
/// </summary>
public static class WinTweaks
{
    // ---- registry helpers -------------------------------------------------

    public static int? GetDword(string path, string name)
    {
        using var k = Registry.CurrentUser.OpenSubKey(path);
        return k?.GetValue(name) is int v ? v : null;
    }

    public static void SetDword(string path, string name, int value)
    {
        Guard(path, name);
        RestoreEngine.EnsureSessionSnapshot();
        var old = GetDword(path, name);
        using var k = Registry.CurrentUser.CreateSubKey(path, true);
        k.SetValue(name, value, RegistryValueKind.DWord);
        Log.Info($"set HKCU\\{path}\\{name} = {value} (was {old?.ToString() ?? "unset"})");
    }

    static void SetString(string path, string name, string value)
    {
        Guard(path, name);
        RestoreEngine.EnsureSessionSnapshot();
        using var k = Registry.CurrentUser.CreateSubKey(path, true);
        k.SetValue(name, value, RegistryValueKind.String);
        Log.Info($"set HKCU\\{path}\\{name} = \"{value}\"");
    }

    static void Guard(string path, string name)
    {
        if (!RestoreEngine.Managed.Contains((path, name)))
            throw new InvalidOperationException($"{path}\\{name} is not a managed value");
    }

    // ---- appearance -------------------------------------------------------

    public static bool AppsDark
    {
        get => GetDword(RegPaths.Personalize, "AppsUseLightTheme") == 0;
        set => SetDword(RegPaths.Personalize, "AppsUseLightTheme", value ? 0 : 1);
    }

    public static bool SystemDark
    {
        get => GetDword(RegPaths.Personalize, "SystemUsesLightTheme") == 0;
        set => SetDword(RegPaths.Personalize, "SystemUsesLightTheme", value ? 0 : 1);
    }

    public static bool Transparency
    {
        get => GetDword(RegPaths.Personalize, "EnableTransparency") != 0;
        set => SetDword(RegPaths.Personalize, "EnableTransparency", value ? 1 : 0);
    }

    public static bool AccentOnTaskbar
    {
        get => GetDword(RegPaths.Personalize, "ColorPrevalence") == 1;
        set => SetDword(RegPaths.Personalize, "ColorPrevalence", value ? 1 : 0);
    }

    // ---- taskbar ----------------------------------------------------------

    /// <summary>Windows 11 only. Missing value means centered.</summary>
    public static bool TaskbarCentered
    {
        get => GetDword(RegPaths.Advanced, "TaskbarAl") != 0;
        set => SetDword(RegPaths.Advanced, "TaskbarAl", value ? 1 : 0);
    }

    public static bool SmallTaskbarButtons
    {
        get => GetDword(RegPaths.Advanced, "TaskbarSmallIcons") == 1;
        set => SetDword(RegPaths.Advanced, "TaskbarSmallIcons", value ? 1 : 0);
    }

    public static bool TaskViewButton
    {
        get => GetDword(RegPaths.Advanced, "ShowTaskViewButton") != 0;
        set => SetDword(RegPaths.Advanced, "ShowTaskViewButton", value ? 1 : 0);
    }

    /// <summary>0 hidden, 1 icon, 2 box.</summary>
    public static int SearchMode
    {
        get => GetDword(RegPaths.Search, "SearchboxTaskbarMode") ?? (SystemInfo.IsWindows11 ? 1 : 2);
        set => SetDword(RegPaths.Search, "SearchboxTaskbarMode", Math.Clamp(value, 0, 2));
    }

    // ---- start ------------------------------------------------------------

    /// <summary>0 default, 1 more pins, 2 more recommendations (Windows 11 22H2+).</summary>
    public static int StartLayout
    {
        get => GetDword(RegPaths.Advanced, "Start_Layout") ?? 0;
        set => SetDword(RegPaths.Advanced, "Start_Layout", Math.Clamp(value, 0, 2));
    }

    public static bool StartRecentFiles
    {
        get => GetDword(RegPaths.Advanced, "Start_TrackDocs") != 0;
        set => SetDword(RegPaths.Advanced, "Start_TrackDocs", value ? 1 : 0);
    }

    public static bool StartRecentApps
    {
        get => GetDword(RegPaths.Advanced, "Start_TrackProgs") != 0;
        set => SetDword(RegPaths.Advanced, "Start_TrackProgs", value ? 1 : 0);
    }

    // ---- wallpaper --------------------------------------------------------

    const int SPI_SETDESKWALLPAPER = 0x0014;
    const int SPI_GETDESKWALLPAPER = 0x0073;
    const int SPIF_UPDATEINIFILE = 0x01, SPIF_SENDCHANGE = 0x02;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SystemParametersInfo(int action, int param, string? vparam, int flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SystemParametersInfo(int action, int param, StringBuilder vparam, int flags);

    public static string? GetWallpaper()
    {
        var sb = new StringBuilder(520);
        return SystemParametersInfo(SPI_GETDESKWALLPAPER, sb.Capacity, sb, 0) && sb.Length > 0 ? sb.ToString() : null;
    }

    public static WallpaperFit GetFit()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RegPaths.Desktop);
        return (k?.GetValue("WallpaperStyle") as string) switch
        {
            "6" => WallpaperFit.Fit,
            "2" => WallpaperFit.Stretch,
            "0" => WallpaperFit.Center,
            "22" => WallpaperFit.Span,
            _ => WallpaperFit.Fill,
        };
    }

    public static void SetWallpaper(string path, WallpaperFit fit)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("wallpaper not found", path);
        SetString(RegPaths.Desktop, "WallpaperStyle", fit switch
        {
            WallpaperFit.Fit => "6",
            WallpaperFit.Stretch => "2",
            WallpaperFit.Center => "0",
            WallpaperFit.Span => "22",
            _ => "10",
        });
        SetString(RegPaths.Desktop, "TileWallpaper", "0");
        SetWallpaperRaw(path);
    }

    public static void SetWallpaperRaw(string path)
    {
        if (!SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, path, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE))
            Log.Warn($"SystemParametersInfo failed for wallpaper ({Marshal.GetLastWin32Error()})");
        else
            Log.Info($"wallpaper -> {path}");
    }

    // ---- desktop icons ----------------------------------------------------

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindow(string? cls, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? title);
    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

    static IntPtr FindDefView()
    {
        var progman = FindWindow("Progman", null);
        var view = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        if (view != IntPtr.Zero) return view;

        // when a slideshow is running the view gets re-parented into a WorkerW
        var worker = IntPtr.Zero;
        while ((worker = FindWindowEx(IntPtr.Zero, worker, "WorkerW", null)) != IntPtr.Zero)
        {
            view = FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (view != IntPtr.Zero) return view;
        }
        return IntPtr.Zero;
    }

    public static bool? DesktopIconsVisible()
    {
        var view = FindDefView();
        if (view == IntPtr.Zero) return null;
        var list = FindWindowEx(view, IntPtr.Zero, "SysListView32", "FolderView");
        return list == IntPtr.Zero ? null : IsWindowVisible(list);
    }

    public static void SetDesktopIcons(bool show)
    {
        var current = DesktopIconsVisible();
        if (current is null || current == show) return;
        RestoreEngine.EnsureSessionSnapshot();
        // 0x7402 is the shell's own "Show desktop icons" command, it also persists HideIcons
        SendMessage(FindDefView(), 0x0111, (IntPtr)0x7402, IntPtr.Zero);
        Log.Info($"desktop icons -> {(show ? "visible" : "hidden")}");
    }

    // ---- refresh ----------------------------------------------------------

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessageTimeout(IntPtr hwnd, int msg, IntPtr w, string l, int flags, int timeout, out IntPtr result);

    public static void Broadcast()
    {
        foreach (var area in new[] { "ImmersiveColorSet", "TraySettings", "WindowsThemeElement" })
            SendMessageTimeout((IntPtr)0xFFFF, 0x001A, IntPtr.Zero, area, 0x0002, 800, out _);
    }

    /// <summary>Only ever called from an explicit user click.</summary>
    public static void RestartExplorer()
    {
        Log.Info("restarting explorer on user request");
        foreach (var p in Process.GetProcessesByName("explorer"))
        {
            try { p.Kill(); } catch (Exception ex) { Log.Warn($"could not stop explorer: {ex.Message}"); }
        }
        Thread.Sleep(1200);
        if (Process.GetProcessesByName("explorer").Length == 0)
            Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
    }
}
