using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Elara.Core;

namespace Elara.Widgets;

public sealed class OverlaySettings
{
    public bool Enabled { get; set; }
    public bool OnlyInGames { get; set; } = true;
    /// <summary>0 top left, 1 top right, 2 bottom left, 3 bottom right.</summary>
    public int Corner { get; set; }
    public List<string> Metrics { get; set; } = ["Fps", "FrameTime", "Low1", "Cpu", "Gpu", "GpuTemp", "Ram"];
    /// <summary>0 small, 1 medium, 2 large.</summary>
    public int Size { get; set; } = 1;
    public double Opacity { get; set; } = 0.85;
    public bool Vertical { get; set; }
    public bool ColorFps { get; set; } = true;
    public bool Hotkey { get; set; } = true;
}

public static class OverlayMetric
{
    public static readonly (string Key, string Label)[] All =
    [
        ("Fps", "FPS"), ("FrameTime", "Frame time"), ("Low1", "1% low"), ("Cpu", "CPU"), ("Gpu", "GPU"),
        ("GpuTemp", "GPU temperature"), ("Vram", "VRAM"), ("Ram", "RAM"), ("Clock", "Clock"),
    ];
}

/// <summary>The numbers the overlay shows, read once per tick.</summary>
public sealed record OverlaySnapshot(FrameStats? Frames, string? Game, double Cpu, double Ram, double? Gpu, double? GpuTemp, double? VramGb);

/// <summary>The overlay's look. Used by the overlay window and by the live preview in FPS &amp; Games.</summary>
public sealed class OverlayView : Border
{
    readonly OverlaySettings _s;
    readonly Dictionary<string, (TextBlock Value, TextBlock? Unit)> _cells = [];

    public OverlayView(OverlaySettings s)
    {
        _s = s;
        CornerRadius = new CornerRadius(8);
        Padding = new Thickness(12, 8, 12, 8);
        Background = new SolidColorBrush(Color.FromArgb((byte)(Math.Clamp(s.Opacity, 0.2, 1) * 255), 10, 10, 12));
        BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255));
        BorderThickness = new Thickness(1);
        var scale = s.Size switch { 0 => 0.85, 2 => 1.35, _ => 1.0 };
        LayoutTransform = new ScaleTransform(scale, scale);
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        var panel = new StackPanel { Orientation = s.Vertical ? Orientation.Vertical : Orientation.Horizontal };
        foreach (var (key, label) in OverlayMetric.All.Where(m => s.Metrics.Contains(m.Key)))
        {
            var name = new TextBlock
            {
                Text = key switch { "FrameTime" => "MS", "Low1" => "1% LOW", "GpuTemp" => "GPU °C", "Clock" => "", _ => label.ToUpperInvariant() },
                FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0xA3)),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0),
            };
            var value = new TextBlock
            {
                Text = "—", FontSize = 15, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
                FontFamily = new FontFamily("Consolas"), VerticalAlignment = VerticalAlignment.Center,
            };
            var cell = new StackPanel { Orientation = Orientation.Horizontal, Margin = s.Vertical ? new Thickness(0, 2, 0, 2) : new Thickness(0, 0, 14, 0) };
            if (name.Text.Length > 0) cell.Children.Add(name);
            cell.Children.Add(value);
            if (s.Vertical) { name.Width = 58; }
            panel.Children.Add(cell);
            _cells[key] = (value, null);
        }
        if (!s.Vertical && panel.Children.Count > 0 && panel.Children[^1] is FrameworkElement last) last.Margin = new Thickness(0);
        if (panel.Children.Count == 0) panel.Children.Add(new TextBlock { Text = "Choose what to show", Foreground = Brushes.White, FontSize = 12 });
        Child = panel;
    }

    static readonly Brush Good = new SolidColorBrush(Color.FromRgb(0x4A, 0xDE, 0x80));
    static readonly Brush Fair = new SolidColorBrush(Color.FromRgb(0xFA, 0xCC, 0x15));
    static readonly Brush Poor = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71));

    public void Show(OverlaySnapshot d)
    {
        void Set(string key, string text, Brush? brush = null)
        {
            if (!_cells.TryGetValue(key, out var c)) return;
            c.Value.Text = text;
            c.Value.Foreground = brush ?? Brushes.White;
        }
        var f = d.Frames;
        Brush? FpsBrush(double fps) => !_s.ColorFps ? null : fps >= 60 ? Good : fps >= 30 ? Fair : Poor;
        Set("Fps", f is null ? "—" : $"{f.Fps:0}", f is null ? null : FpsBrush(f.Fps));
        Set("FrameTime", f is null ? "—" : $"{f.FrameMs:0.0}");
        Set("Low1", f is null ? "—" : $"{f.Low1:0}", f is null ? null : FpsBrush(f.Low1));
        Set("Cpu", $"{d.Cpu:0}%");
        Set("Gpu", d.Gpu is { } g ? $"{g:0}%" : "—");
        Set("GpuTemp", d.GpuTemp is { } t ? $"{t:0}" : "—", d.GpuTemp is { } t2 && _s.ColorFps ? t2 >= 85 ? Poor : t2 >= 75 ? Fair : null : null);
        Set("Vram", d.VramGb is { } v ? $"{v:0.0} GB" : "—");
        Set("Ram", $"{d.Ram:0}%");
        Set("Clock", DateTime.Now.ToString("HH:mm"));
    }
}

/// <summary>
/// The in-game counter: a small click-through window kept above other windows. It shows over borderless
/// and windowed games; games in exclusive fullscreen draw over every window, the overlay included.
/// </summary>
public static class GameOverlay
{
    static Window? _window;
    static OverlayView? _view;
    static readonly DispatcherTimer Timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    static bool _hiddenByHotkey, _hotkeyRegistered, _acquired;
    static int _gpuUsers;

    public static OverlaySettings Settings => AppSettings.Current.Overlay;
    public static bool HotkeyAvailable => _hotkeyRegistered;
    public static event Action<OverlaySnapshot>? Sampled;

    /// <summary>Programs that present frames all the time but are not games.</summary>
    static readonly HashSet<string> NotGames = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "dwm", "Elara", "ELARA-Setup", "chrome", "msedge", "firefox", "opera", "opera_gx", "brave", "vivaldi", "arc", "discord", "spotify",
        "steamwebhelper", "steam", "EpicGamesLauncher", "Battle.net", "RiotClientUx", "RiotClientServices", "Code", "devenv", "Teams", "ms-teams", "slack", "obs64",
        "ApplicationFrameHost", "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost", "TextInputHost", "LockApp", "vlc", "mpc-hc64", "Video.UI",
        "Microsoft.Media.Player", "Photos", "WhatsApp", "Telegram", "Notion", "Figma", "powershell", "WindowsTerminal", "cmd",
    };

    static GameOverlay()
    {
        Timer.Tick += (_, _) => Tick();
    }

    /// <summary>Starts, stops or rebuilds the overlay after a settings change.</summary>
    public static void Apply()
    {
        if (App.CaptureDir is not null) return;
        var s = Settings;
        bool wantFrames = s.Enabled && (s.OnlyInGames || s.Metrics.Any(m => m is "Fps" or "FrameTime" or "Low1"));
        if (wantFrames && !_acquired) { FrameMonitor.Acquire(); _acquired = true; }
        if (!wantFrames && _acquired) { FrameMonitor.Release(); _acquired = false; }

        if (!s.Enabled)
        {
            Timer.Stop();
            UnregisterHotkey();
            _window?.Close();
            _window = null;
            _view = null;
            if (_gpuUsers > 0) { GpuMonitor.Release(); _gpuUsers = 0; }
            if (Sampled is null) StopStats();
            return;
        }

        if (_gpuUsers == 0) { GpuMonitor.Acquire(); _gpuUsers = 1; }
        StartStats();
        if (_window is null)
        {
            _window = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, Topmost = true,
                ShowInTaskbar = false, ShowActivated = false, ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight,
                Title = "ELARA overlay", Left = -10000, Top = -10000, Focusable = false,
            };
            _window.SourceInitialized += (_, _) =>
            {
                var hwnd = new WindowInteropHelper(_window).Handle;
                // layered + transparent: clicks go through to the game; tool window + no-activate: never in Alt+Tab, never steals focus
                SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) | 0x80000 | 0x20 | 0x80 | 0x08000000);
                HwndSource.FromHwnd(hwnd)?.AddHook(Hook);
            };
            _window.Show();
            _window.Visibility = Visibility.Hidden;
        }
        _view = new OverlayView(s);
        _window.Content = _view;
        UnregisterHotkey();
        if (s.Hotkey) RegisterHotkey();
        Timer.Start();
        Tick();
    }

    // ---- the shared 1 Hz system sampler (CPU and RAM) ---------------------------------

    static readonly Action Noop = () => { };
    static bool _stats;
    static void StartStats() { if (!_stats) { SystemStats.Subscribe(Noop); _stats = true; } }
    static void StopStats() { if (_stats) { SystemStats.Unsubscribe(Noop); _stats = false; } }

    /// <summary>Lets the FPS &amp; Games page show live numbers while it is open.</summary>
    public static void Watch(Action<OverlaySnapshot> onSample)
    {
        Sampled += onSample;
        StartStats();
        GpuMonitor.Acquire();
        FrameMonitor.Acquire();
        if (!Timer.IsEnabled) Timer.Start();
    }

    public static void Unwatch(Action<OverlaySnapshot> onSample)
    {
        Sampled -= onSample;
        GpuMonitor.Release();
        FrameMonitor.Release();
        if (!Settings.Enabled) { Timer.Stop(); if (Sampled is null) StopStats(); }
    }

    static void Tick()
    {
        var fg = GetForegroundWindow();
        GetWindowThreadProcessId(fg, out var pid);
        string? name = null;
        try { name = Process.GetProcessById((int)pid).ProcessName; } catch { }

        var frames = pid > 0 && FrameMonitor.State == FrameState.Running ? FrameMonitor.For((int)pid) : null;
        bool excluded = name is null || NotGames.Contains(name) || pid == Environment.ProcessId;
        bool fullscreen = IsFullscreen(fg);
        bool isGame = !excluded && (frames is { Fps: >= 10 } || (FrameMonitor.State != FrameState.Running && fullscreen));
        // any app in fullscreen counts too (games, videos, browsers), except ELARA itself and the desktop
        bool fullscreenApp = fullscreen && name is not null && pid != Environment.ProcessId && name is not ("explorer" or "dwm" or "LockApp" or "SearchHost" or "StartMenuExperienceHost" or "ShellExperienceHost");
        if (!isGame && frames is not null && excluded && !fullscreenApp) frames = null;

        var snap = new OverlaySnapshot(frames, isGame || fullscreenApp ? frames?.Process ?? name : null, SystemStats.Cpu, SystemStats.RamUsed, GpuMonitor.Usage, GpuMonitor.Temperature, GpuMonitor.VramUsedGb);
        Sampled?.Invoke(snap);

        if (_window is null || _view is null) return;
        var s = Settings;
        bool show = s.Enabled && !_hiddenByHotkey && (!s.OnlyInGames || isGame || fullscreenApp);
        if (!show)
        {
            if (_window.Visibility == Visibility.Visible) _window.Visibility = Visibility.Hidden;
            return;
        }
        _view.Show(snap);
        if (_window.Visibility != Visibility.Visible) _window.Visibility = Visibility.Visible;
        _window.UpdateLayout();
        Place(fg, s.Corner);
    }

    /// <summary>Puts the overlay in the chosen corner of the monitor the active window is on, in physical pixels.</summary>
    static void Place(IntPtr fg, int corner)
    {
        if (_window is null) return;
        var hwnd = new WindowInteropHelper(_window).Handle;
        var mon = MonitorFromWindow(fg == IntPtr.Zero ? hwnd : fg, 2);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(mon, ref mi)) return;
        GetWindowRect(hwnd, out var own);
        int w = own.Right - own.Left, h = own.Bottom - own.Top;
        var r = mi.rcMonitor;
        const int margin = 16;
        int x = corner is 1 or 3 ? r.Right - w - margin : r.Left + margin;
        int y = corner is 2 or 3 ? r.Bottom - h - margin : r.Top + margin;
        // HWND_TOPMOST again every tick: some games make their own window topmost
        SetWindowPos(hwnd, (IntPtr)(-1), x, y, 0, 0, 0x0001 | 0x0010 | 0x0200);
    }

    static bool IsFullscreen(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || hwnd == GetShellWindow() || hwnd == GetDesktopWindow()) return false;
        var cls = new System.Text.StringBuilder(64);
        GetClassName(hwnd, cls, cls.Capacity);
        if (cls.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd") return false;
        if (!GetWindowRect(hwnd, out var rc)) return false;
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref mi)) return false;
        var m = mi.rcMonitor;
        return rc.Left <= m.Left && rc.Top <= m.Top && rc.Right >= m.Right && rc.Bottom >= m.Bottom;
    }

    /// <summary>elara --overlay-test &lt;folder&gt;: turns the overlay on for a few seconds, then logs what it saw and saves a screenshot.</summary>
    public static void SelfTest(string outDir)
    {
        Directory.CreateDirectory(outDir);
        AppSettings.Current.Overlay = new OverlaySettings { Enabled = true };
        Apply();
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            var fg = GetForegroundWindow();
            GetWindowThreadProcessId(fg, out var pid);
            string name = "?";
            try { name = Process.GetProcessById((int)pid).ProcessName; } catch { }
            var hwnd = _window is null ? IntPtr.Zero : new WindowInteropHelper(_window).Handle;
            GetWindowRect(hwnd, out var r);
            var lines = new List<string>
            {
                $"foreground {name}, fullscreen {IsFullscreen(fg)}, frame monitor {FrameMonitor.State}, fps {(pid > 0 ? FrameMonitor.For((int)pid)?.Fps.ToString("0") : null) ?? "-"}",
                $"overlay visible {_window?.Visibility}, rect {r.Left},{r.Top} {r.Right - r.Left}x{r.Bottom - r.Top}",
            };
            int idx = 0, ownIdx = -1, fgIdx = -1;
            for (var w = GetTopWindow(IntPtr.Zero); w != IntPtr.Zero && idx < 2000; w = GetNextWindow(w, 2), idx++)
            {
                if (w == hwnd) ownIdx = idx;
                if (w == fg) fgIdx = idx;
            }
            lines.Add($"z-order: overlay #{ownIdx}, game #{fgIdx}; game exstyle 0x{GetWindowLong(fg, -20):X}, overlay exstyle 0x{GetWindowLong(hwnd, -20):X}");
            var cls = new System.Text.StringBuilder(64); GetClassName(fg, cls, 64);
            lines.Add($"game class {cls}, game rect {GetRectText(fg)}");
            try { Elara.Deskspace.AnimatedWallpaper.SaveScreen(Path.Combine(outDir, "screen.png")); } catch (Exception ex) { lines.Add("screen failed: " + ex.Message); }
            File.WriteAllLines(Path.Combine(outDir, "overlay.txt"), lines);
            Shutdown();
            Application.Current.Shutdown(0);
        };
        t.Start();
    }

    static string GetRectText(IntPtr h) { GetWindowRect(h, out var r); return $"{r.Left},{r.Top} {r.Right - r.Left}x{r.Bottom - r.Top}"; }
    [DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr h);
    [DllImport("user32.dll", EntryPoint = "GetWindow")] static extern IntPtr GetNextWindow(IntPtr h, uint cmd);

    // ---- Ctrl+Alt+F shows or hides the overlay -----------------------------------------

    const int HotkeyId = 0xE1A;

    static void RegisterHotkey()
    {
        if (_window is null) return;
        var hwnd = new WindowInteropHelper(_window).Handle;
        _hotkeyRegistered = RegisterHotKey(hwnd, HotkeyId, 0x0001 | 0x0002 | 0x4000, 0x46);
        if (!_hotkeyRegistered) Log.Warn("overlay hotkey Ctrl+Alt+F is taken by another program");
    }

    static void UnregisterHotkey()
    {
        if (_window is null || !_hotkeyRegistered) return;
        UnregisterHotKey(new WindowInteropHelper(_window).Handle, HotkeyId);
        _hotkeyRegistered = false;
    }

    static IntPtr Hook(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == 0x0312 && w.ToInt32() == HotkeyId)
        {
            _hiddenByHotkey = !_hiddenByHotkey;
            handled = true;
            Tick();
        }
        return IntPtr.Zero;
    }

    public static void Shutdown()
    {
        UnregisterHotkey();
        _window?.Close();
        _window = null;
    }

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT rc);
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder s, int max);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}
