using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Elara.Core;

namespace Elara.Deskspace;

public sealed class AnimatedSettings
{
    public bool Enabled { get; set; }
    /// <summary>Video or GIF used on every monitor without its own choice.</summary>
    public string Path { get; set; } = "";
    /// <summary>Monitor device name (\\.\DISPLAY1) to a file, or "" for the normal still wallpaper on that monitor.</summary>
    public Dictionary<string, string> PerMonitor { get; set; } = [];
    public List<string> Library { get; set; } = [];
    public bool PauseFullscreen { get; set; } = true;
    public bool PauseOnBattery { get; set; } = true;
    public bool Muted { get; set; } = true;
    public double Volume { get; set; } = 0.3;
    /// <summary>0 fill the screen, 1 fit inside it.</summary>
    public int Fit { get; set; }
}

public sealed record MonitorInfo(string Device, Int32Rect Bounds, bool Primary, int Number)
{
    public string Label => $"{Number}{(Primary ? "*" : "")}  {Bounds.Width} × {Bounds.Height}";
}

/// <summary>
/// Video and GIF wallpapers. Each monitor gets a borderless window placed inside the desktop itself, between
/// the icons and the still wallpaper, the way Wallpaper Engine and Lively do it. Windows 11 24H2 and newer
/// keep the icons and the wallpaper inside Progman; older builds use a separate WorkerW window. Both work.
/// </summary>
public static class AnimatedWallpaper
{
    public static readonly string[] Extensions = [".mp4", ".webm", ".mkv", ".mov", ".wmv", ".avi", ".m4v", ".gif"];

    static readonly List<Player> Players = [];
    static readonly DispatcherTimer Watchdog = new() { Interval = TimeSpan.FromSeconds(1.5) };
    static bool _started;

    public static AnimatedSettings Settings => AppSettings.Current.Animated;
    public static bool Running => Players.Count > 0;
    public static string Status { get; private set; } = "";

    static AnimatedWallpaper() => Watchdog.Tick += (_, _) => Check();

    public static bool IsAnimated(string path) => Extensions.Contains(System.IO.Path.GetExtension(path).ToLowerInvariant());

    public static string? FileFor(MonitorInfo m)
    {
        var s = Settings;
        if (s.PerMonitor.TryGetValue(m.Device, out var own)) return own.Length == 0 ? null : own;
        return s.Path.Length == 0 ? null : s.Path;
    }

    /// <summary>Starts, stops or reloads after a settings change.</summary>
    public static void Apply()
    {
        if (App.CaptureDir is not null) return;
        if (!_started) LiveGallery.SweepLeftovers();
        StopPlayers(repaint: false);
        var s = Settings;
        if (!s.Enabled)
        {
            Watchdog.Stop();
            if (_started) RepaintStill();
            _started = false;
            Status = "";
            return;
        }
        var monitors = Monitors();
        foreach (var m in monitors)
        {
            var file = FileFor(m);
            if (file is null) continue;
            if (!File.Exists(file)) { Log.Warn($"animated wallpaper missing: {file}"); continue; }
            try { Players.Add(new Player(m, file)); }
            catch (Exception ex) { Log.Error($"animated wallpaper on {m.Device}", ex); }
        }
        _started = true;
        Status = Players.Count == 0 ? "No video chosen" : "";
        Watchdog.Start();
        Log.Info($"animated wallpaper: {Players.Count} monitor(s)");
    }

    /// <summary>elara --wallpaper-test &lt;video&gt;: plays it for a few seconds, logs where the window sits and saves a screenshot next to the log.</summary>
    public static void SelfTest(string file, string outDir)
    {
        Directory.CreateDirectory(outDir);
        AppSettings.Current.Animated = new AnimatedSettings { Enabled = true, Path = file, PauseFullscreen = Environment.GetEnvironmentVariable("ELARA_TEST_NOPAUSE") != "1" };
        Apply();
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            var lines = Players.Select(p => p.Describe()).ToList();
            lines.Insert(0, $"players: {Players.Count}, status '{Status}'");
            try { SaveScreen(System.IO.Path.Combine(outDir, "screen.png")); } catch (Exception ex) { lines.Add("screen failed: " + ex.Message); }
            File.WriteAllLines(System.IO.Path.Combine(outDir, "wallpaper.txt"), lines);
            Shutdown();
            Application.Current.Shutdown(0);
        };
        t.Start();
    }

    internal static void SaveScreen(string path)
    {
        int x = GetSystemMetrics(76), y = GetSystemMetrics(77), w = GetSystemMetrics(78), h = GetSystemMetrics(79);
        var screen = GetDC(IntPtr.Zero);
        var mem = CreateCompatibleDC(screen);
        var bmp = CreateCompatibleBitmap(screen, w, h);
        var old = SelectObject(mem, bmp);
        BitBlt(mem, 0, 0, w, h, screen, x, y, 0x00CC0020 | 0x40000000);
        SelectObject(mem, old);
        var src = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(new TransformedBitmap(src, new ScaleTransform(0.5, 0.5))));
        using (var fs = File.Create(path)) enc.Save(fs);
        DeleteObject(bmp); DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen);
    }

    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);

    public static void Shutdown()
    {
        Watchdog.Stop();
        StopPlayers(repaint: _started);
        _started = false;
    }

    static void StopPlayers(bool repaint)
    {
        foreach (var p in Players) p.Dispose();
        Players.Clear();
        if (repaint) RepaintStill();
    }

    /// <summary>Windows redraws the still wallpaper where the video was.</summary>
    static void RepaintStill()
    {
        if (WinTweaks.GetWallpaper() is { } still) WinTweaks.SetWallpaperRaw(still);
    }

    // ---- pause rules and recovery after Explorer restarts --------------------------------

    static void Check()
    {
        var s = Settings;
        bool battery = s.PauseOnBattery && OnBattery();
        var fg = GetForegroundWindow();
        bool lost = false;
        foreach (var p in Players)
        {
            if (!p.Attached) { lost = true; break; }
            bool covered = s.PauseFullscreen && CoversMonitor(fg, p.Monitor);
            p.SetPaused(battery || covered);
        }
        Status = battery ? "Paused: on battery" : Players.Any(p => p.Paused) ? "Paused while a fullscreen app is open" : "";
        if (lost)
        {
            Log.Info("desktop was recreated (Explorer restarted); reattaching animated wallpaper");
            Apply();
        }
    }

    static bool OnBattery() => GetSystemPowerStatus(out var st) && st.ACLineStatus == 0;

    static bool CoversMonitor(IntPtr hwnd, MonitorInfo m)
    {
        if (hwnd == IntPtr.Zero || hwnd == GetShellWindow()) return false;
        var cls = new StringBuilder(64);
        GetClassName(hwnd, cls, cls.Capacity);
        if (cls.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return false;
        if (!GetWindowRect(hwnd, out var r)) return false;
        var b = m.Bounds;
        return r.Left <= b.X && r.Top <= b.Y && r.Right >= b.X + b.Width && r.Bottom >= b.Y + b.Height;
    }

    // ---- monitors ------------------------------------------------------------------------

    public static List<MonitorInfo> Monitors()
    {
        var list = new List<(string, Int32Rect, bool)>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr dc, ref RECT rc, IntPtr data) =>
        {
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (GetMonitorInfo(h, ref mi))
                list.Add((mi.szDevice, new Int32Rect(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right - mi.rcMonitor.Left, mi.rcMonitor.Bottom - mi.rcMonitor.Top), (mi.dwFlags & 1) != 0));
            return true;
        }, IntPtr.Zero);
        return list.OrderByDescending(m => m.Item3).ThenBy(m => m.Item2.X)
            .Select((m, i) => new MonitorInfo(m.Item1, m.Item2, m.Item3, i + 1)).ToList();
    }

    // ---- where the video window goes ---------------------------------------------------

    /// <summary>The parent window and the sibling the video sits right below (the icons), or zero on older builds.</summary>
    static (IntPtr Parent, IntPtr Below) FindDesktop()
    {
        var progman = FindWindow("Progman", null);
        // asks Explorer to create the WorkerW that sits behind the icons
        SendMessageTimeout(progman, 0x052C, (IntPtr)0xD, (IntPtr)1, 0x0002, 1000, out _);

        // Windows 11 24H2 and newer: Progman holds the icons (SHELLDLL_DefView) and the wallpaper (WorkerW)
        var defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        if (defView != IntPtr.Zero && FindWindowEx(progman, IntPtr.Zero, "WorkerW", null) != IntPtr.Zero)
            return (progman, defView);

        // older builds: the WorkerW right after the top-level window that holds the icons
        IntPtr worker = IntPtr.Zero;
        EnumWindows((top, _) =>
        {
            if (FindWindowEx(top, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                worker = FindWindowEx(IntPtr.Zero, top, "WorkerW", null);
            return true;
        }, IntPtr.Zero);
        return (worker != IntPtr.Zero ? worker : progman, IntPtr.Zero);
    }

    sealed class Player : IDisposable
    {
        public MonitorInfo Monitor { get; }
        public bool Paused { get; private set; }
        readonly Window _window;
        readonly MediaElement? _video;
        readonly GifPlayer? _gif;
        IntPtr _parent;

        public Player(MonitorInfo monitor, string file)
        {
            Monitor = monitor;
            var s = Settings;
            var stretch = s.Fit == 1 ? Stretch.Uniform : Stretch.UniformToFill;
            UIElement content;
            if (System.IO.Path.GetExtension(file).Equals(".gif", StringComparison.OrdinalIgnoreCase))
            {
                _gif = new GifPlayer(file, stretch);
                content = _gif.View;
            }
            else
            {
                _video = new MediaElement
                {
                    LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, Stretch = stretch,
                    IsMuted = s.Muted, Volume = s.Volume, Source = new Uri(file), ScrubbingEnabled = false,
                };
                _video.MediaEnded += (_, _) => { _video.Position = TimeSpan.Zero; _video.Play(); };
                _video.MediaFailed += (_, e) => Log.Warn($"video wallpaper failed: {e.ErrorException?.Message}");
                content = _video;
            }
            _window = new Window
            {
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false,
                Background = Brushes.Black, Content = content, Left = -32000, Top = -32000, Width = 200, Height = 200, Title = "ELARA wallpaper",
            };
            _window.SourceInitialized += (_, _) => Attach();
            _window.Show();
            _video?.Play();
            _gif?.Play();
        }

        IntPtr Handle => new WindowInteropHelper(_window).Handle;

        void Attach()
        {
            var h = Handle;
            var (parent, below) = FindDesktop();
            _parent = parent;
            // child window, no caption or popup frame; layered so the raised desktop composes it
            SetWindowLong(h, -16, (GetWindowLong(h, -16) & ~unchecked((int)0x80C00000)) | 0x40000000);
            SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80000 | 0x80 | 0x08000000);
            SetLayeredWindowAttributes(h, 0, 255, 2);
            SetParent(h, parent);
            // monitor rectangle in the parent's coordinates
            var pts = new POINT[] { new() { X = Monitor.Bounds.X, Y = Monitor.Bounds.Y } };
            MapWindowPoints(IntPtr.Zero, parent, pts, 1);
            SetWindowPos(h, below == IntPtr.Zero ? IntPtr.Zero : below, pts[0].X, pts[0].Y, Monitor.Bounds.Width, Monitor.Bounds.Height,
                0x0010 | 0x0040 | (below == IntPtr.Zero ? 0x0004u : 0u));
        }

        public string Describe()
        {
            var h = Handle;
            var cls = new StringBuilder(64); GetClassName(_parent, cls, 64);
            var order = new List<string>();
            for (var c = GetWindow(_parent, 5); c != IntPtr.Zero; c = GetWindow(c, 2))
            {
                var n = new StringBuilder(64); GetClassName(c, n, 64);
                order.Add(c == h ? "ELARA" : n.ToString());
            }
            GetWindowRect(h, out var r);
            return $"{Monitor.Device}: parent {cls}, children [{string.Join(", ", order)}], visible {IsWindowVisible(h)}, rect {r.Left},{r.Top} {r.Right - r.Left}x{r.Bottom - r.Top}, video position {_video?.Position.TotalSeconds:0.0}s";
        }

        public bool Attached => IsWindow(_parent) && GetParent(Handle) == _parent;

        public void SetPaused(bool paused)
        {
            if (paused == Paused) return;
            Paused = paused;
            if (paused) { _video?.Pause(); _gif?.Pause(); }
            else { _video?.Play(); _gif?.Play(); }
        }

        public void Dispose()
        {
            try { _video?.Stop(); _video?.Close(); } catch { }
            _gif?.Pause();
            try { _window.Close(); } catch { }
        }
    }

    // ---- native ---------------------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MONITORINFOEX { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice; }
    [StructLayout(LayoutKind.Sequential)] struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }
    delegate bool MonitorEnumProc(IntPtr h, IntPtr dc, ref RECT rc, IntPtr data);
    delegate bool EnumWindowsProc(IntPtr h, IntPtr l);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? name);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc proc, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern int MapWindowPoints(IntPtr from, IntPtr to, [In, Out] POINT[] pts, int n);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorEnumProc proc, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr h, ref MONITORINFOEX mi);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS st);
}

/// <summary>Plays an animated GIF with each frame's own delay, position and disposal.</summary>
public sealed class GifPlayer
{
    readonly BitmapDecoder _decoder;
    readonly RenderTargetBitmap _canvas;
    readonly DispatcherTimer _timer = new();
    readonly List<(BitmapSource Frame, Rect Rect, TimeSpan Delay, int Disposal)> _frames = [];
    int _index;
    Rect? _clearNext;

    public Image View { get; }

    public GifPlayer(string file, Stretch stretch)
    {
        _decoder = new GifBitmapDecoder(new Uri(file), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        int w = 0, h = 0;
        try
        {
            var meta = (BitmapMetadata)_decoder.Metadata;
            w = Convert.ToInt32(meta.GetQuery("/logscrdesc/Width"));
            h = Convert.ToInt32(meta.GetQuery("/logscrdesc/Height"));
        }
        catch { }
        foreach (var f in _decoder.Frames)
        {
            int x = 0, y = 0, delay = 10, disposal = 0;
            if (f.Metadata is BitmapMetadata m)
            {
                try
                {
                    x = Convert.ToInt32(m.GetQuery("/imgdesc/Left")); y = Convert.ToInt32(m.GetQuery("/imgdesc/Top"));
                    delay = Convert.ToInt32(m.GetQuery("/grctlext/Delay")); disposal = Convert.ToInt32(m.GetQuery("/grctlext/Disposal"));
                }
                catch { }
            }
            if (w == 0) { w = f.PixelWidth; h = f.PixelHeight; }
            _frames.Add((f, new Rect(x, y, f.PixelWidth, f.PixelHeight), TimeSpan.FromMilliseconds(Math.Max(20, delay * 10)), disposal));
        }
        _canvas = new RenderTargetBitmap(Math.Max(1, w), Math.Max(1, h), 96, 96, PixelFormats.Pbgra32);
        View = new Image { Source = _canvas, Stretch = stretch };
        RenderOptions.SetBitmapScalingMode(View, BitmapScalingMode.HighQuality);
        _timer.Tick += (_, _) => Step();
        Step();
    }

    public void Play() { if (_frames.Count > 1) _timer.Start(); }
    public void Pause() => _timer.Stop();

    void Step()
    {
        if (_frames.Count == 0) return;
        if (_index == 0) _canvas.Clear();
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            if (_clearNext is { } clear) dc.DrawRectangle(Brushes.Black, null, clear);
            var (frame, rect, _, _) = _frames[_index];
            dc.DrawImage(frame, rect);
        }
        _canvas.Render(dv);
        var cur = _frames[_index];
        _clearNext = cur.Disposal == 2 ? cur.Rect : null;
        _timer.Interval = cur.Delay;
        _index = (_index + 1) % _frames.Count;
    }
}

/// <summary>Thumbnails from the Windows shell, the same ones File Explorer shows for videos.</summary>
public static class ShellThumbnail
{
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr phbm); }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(string path, IntPtr bc, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);

    static readonly Dictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static ImageSource? Get(string path, int size = 320)
    {
        if (Cache.TryGetValue(path, out var hit)) return hit;
        ImageSource? img = null;
        try
        {
            SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out var factory);
            if (factory.GetImage(new SIZE { cx = size, cy = size }, 0x0, out var hbm) == 0 && hbm != IntPtr.Zero)
            {
                var src = Imaging.CreateBitmapSourceFromHBitmap(hbm, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                img = src;
                DeleteObject(hbm);
            }
            Marshal.ReleaseComObject(factory);
        }
        catch (Exception ex) { Log.Warn($"thumbnail {path}: {ex.Message}"); }
        Cache[path] = img;
        return img;
    }
}
