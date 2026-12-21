using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Elara.Core;

public sealed class StretchedSettings
{
    public bool Enabled { get; set; }
    /// <summary>Process names (without .exe) that switch the resolution while they run.</summary>
    public List<string> Games { get; set; } = ["VALORANT-Win64-Shipping"];
    public int Width { get; set; } = 1568;
    public int Height { get; set; } = 1080;
}

public readonly record struct DisplayMode(int Width, int Height, int Hz)
{
    public override string ToString() => $"{Width} × {Height}";
}

/// <summary>
/// Stretched resolution for games played in windowed fullscreen: while a chosen game runs, the main monitor
/// switches to a lower resolution stretched to fill the screen, and switches back when the game closes.
/// The change is never written to the registry, so a crash or a restart always brings the normal
/// resolution back. Nothing in the game is touched.
/// </summary>
public static class Stretched
{
    static readonly DispatcherTimer Timer = new() { Interval = TimeSpan.FromSeconds(2) };
    static bool _active;
    static string? _game;

    public static StretchedSettings Settings => AppSettings.Current.Stretched;
    public static bool Active => _active;
    public static string? ActiveGame => _game;
    public static event Action? Changed;

    static Stretched() => Timer.Tick += (_, _) => Check();

    public static void Apply()
    {
        if (App.CaptureDir is not null) return;
        if (Settings.Enabled) { Timer.Start(); Check(); }
        else { Timer.Stop(); Restore(); }
    }

    public static void Shutdown()
    {
        Timer.Stop();
        Restore();
    }

    static void Check()
    {
        var s = Settings;
        string? running = null;
        foreach (var g in s.Games)
        {
            var procs = Process.GetProcessesByName(g);
            if (procs.Length > 0) running = g;
            foreach (var p in procs) p.Dispose();
            if (running is not null) break;
        }
        if (running is not null && !_active)
        {
            if (Switch(s.Width, s.Height, stretch: true, out var error))
            {
                _active = true;
                _game = running;
                Log.Info($"stretched {s.Width}x{s.Height} on for {running}");
                Notifications.Post("Performance", "Stretched resolution on", $"{s.Width} × {s.Height}");
            }
            else
            {
                Log.Warn($"stretched {s.Width}x{s.Height} failed: {error}");
                Notifications.Post("Performance", "Could not switch the resolution", error);
                s.Enabled = false;
                AppSettings.Current.Save();
                Timer.Stop();
            }
            Changed?.Invoke();
        }
        else if (running is null && _active)
        {
            Restore();
        }
    }

    public static void Restore()
    {
        if (!_active) return;
        // back to what the registry holds: the resolution the user chose in Windows
        ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
        _active = false;
        Log.Info($"stretched off ({_game} closed)");
        _game = null;
        Changed?.Invoke();
    }

    /// <summary>Tries a resolution for a few seconds, from the settings page.</summary>
    public static async Task<string?> PreviewAsync(int width, int height, int seconds = 6)
    {
        if (_active) return null;
        if (!Switch(width, height, true, out var error)) return error;
        await Task.Delay(TimeSpan.FromSeconds(seconds));
        if (!_active) ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
        return null;
    }

    static bool Switch(int width, int height, bool stretch, out string error)
    {
        var dm = NewMode();
        EnumDisplaySettings(null, ENUM_CURRENT_SETTINGS, ref dm);
        int hz = dm.dmDisplayFrequency;
        dm = NewMode();
        dm.dmPelsWidth = width;
        dm.dmPelsHeight = height;
        dm.dmDisplayFrequency = hz;
        dm.dmDisplayFixedOutput = stretch ? DMDFO_STRETCH : 0;
        dm.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY | DM_DISPLAYFIXEDOUTPUT;
        // CDS_TEST first: nothing changes if the monitor or driver refuses
        int test = ChangeDisplaySettingsEx(null, ref dm, IntPtr.Zero, CDS_TEST, IntPtr.Zero);
        if (test != 0)
        {
            // some drivers refuse the scaling flag and stretch on their own (GPU scaling set to full panel)
            dm.dmFields &= ~DM_DISPLAYFIXEDOUTPUT;
            test = ChangeDisplaySettingsEx(null, ref dm, IntPtr.Zero, CDS_TEST, IntPtr.Zero);
        }
        if (test != 0)
        {
            dm.dmFields &= ~DM_DISPLAYFREQUENCY;
            test = ChangeDisplaySettingsEx(null, ref dm, IntPtr.Zero, CDS_TEST, IntPtr.Zero);
        }
        if (test != 0) { error = Describe(test); return false; }
        int r = ChangeDisplaySettingsEx(null, ref dm, IntPtr.Zero, CDS_FULLSCREEN, IntPtr.Zero);
        error = r == 0 ? "" : Describe(r);
        return r == 0;
    }

    static string Describe(int code) => code switch
    {
        -2 => Loc.T("Your monitor or graphics driver doesn't offer this resolution. Create it as a custom resolution in AMD Software, NVIDIA Control Panel or Intel Graphics."),
        1 => Loc.T("Windows needs a restart for this resolution."),
        _ => string.Format(Loc.T("Windows refused the change (code {0})."), code),
    };

    public static DisplayMode Current()
    {
        var dm = NewMode();
        EnumDisplaySettings(null, ENUM_CURRENT_SETTINGS, ref dm);
        return new DisplayMode(dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency);
    }

    /// <summary>The resolution saved in Windows (what comes back after a game).</summary>
    public static DisplayMode Native()
    {
        var dm = NewMode();
        EnumDisplaySettings(null, ENUM_REGISTRY_SETTINGS, ref dm);
        return new DisplayMode(dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency);
    }

    /// <summary>Every resolution the main monitor offers, largest first.</summary>
    public static List<DisplayMode> Modes()
    {
        var set = new Dictionary<(int, int), int>();
        var dm = NewMode();
        for (int i = 0; EnumDisplaySettings(null, i, ref dm); i++)
        {
            if (dm.dmBitsPerPel < 32) continue;
            var key = (dm.dmPelsWidth, dm.dmPelsHeight);
            set[key] = Math.Max(set.GetValueOrDefault(key), dm.dmDisplayFrequency);
            dm = NewMode();
        }
        return set.Select(kv => new DisplayMode(kv.Key.Item1, kv.Key.Item2, kv.Value))
            .OrderByDescending(m => m.Height).ThenByDescending(m => m.Width).ToList();
    }

    /// <summary>elara --stretch-test &lt;file&gt;: lists modes and checks (without switching) whether the chosen one is accepted.</summary>
    public static string SelfTest()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"current {Current()} @{Current().Hz}, native {Native()}");
        var modes = Modes();
        sb.AppendLine($"modes ({modes.Count}): {string.Join(", ", modes.Select(m => m.ToString()))}");
        foreach (var (w, h) in new[] { (1568, 1080), (1440, 1080), (1280, 1024), (1280, 960) })
        {
            var dm = NewMode();
            EnumDisplaySettings(null, ENUM_CURRENT_SETTINGS, ref dm);
            int hz = dm.dmDisplayFrequency;
            dm = NewMode();
            dm.dmPelsWidth = w; dm.dmPelsHeight = h; dm.dmDisplayFrequency = hz; dm.dmDisplayFixedOutput = DMDFO_STRETCH;
            dm.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY | DM_DISPLAYFIXEDOUTPUT;
            int a = ChangeDisplaySettingsEx(null, ref dm, IntPtr.Zero, CDS_TEST, IntPtr.Zero);
            dm.dmFields &= ~DM_DISPLAYFIXEDOUTPUT;
            int b = ChangeDisplaySettingsEx(null, ref dm, IntPtr.Zero, CDS_TEST, IntPtr.Zero);
            sb.AppendLine($"test {w}x{h}@{hz}: with stretch flag {a}, without {b}");
        }
        return sb.ToString();
    }

    // ---- native ----------------------------------------------------------------------------

    const int ENUM_CURRENT_SETTINGS = -1, ENUM_REGISTRY_SETTINGS = -2;
    const int DM_PELSWIDTH = 0x80000, DM_PELSHEIGHT = 0x100000, DM_DISPLAYFREQUENCY = 0x400000, DM_DISPLAYFIXEDOUTPUT = 0x20000000;
    const int DMDFO_STRETCH = 2;
    const int CDS_TEST = 0x2, CDS_FULLSCREEN = 0x4;

    static DEVMODE NewMode() => new() { dmSize = (short)Marshal.SizeOf<DEVMODE>() };

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields;
        public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string? device, int mode, ref DEVMODE dm);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string? device, ref DEVMODE dm, IntPtr hwnd, int flags, IntPtr param);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string? device, IntPtr dm, IntPtr hwnd, int flags, IntPtr param);
}
