using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;
using Microsoft.Win32;

namespace Elara.Core;

public enum FrameState { Off, Running, NeedsAccess, Failed }

public sealed record FrameStats(int Pid, string Process, double Fps, double FrameMs, double Low1, string Api);

/// <summary>
/// Counts the frames every program presents, the way PresentMon and the Xbox Game Bar do: it listens to
/// the Present events Windows' graphics stack already publishes (DXGI, Direct3D 9 and the kernel graphics
/// driver for Vulkan and OpenGL). Nothing is injected into games. Starting a session needs administrator
/// rights or membership in the built-in "Performance Log Users" group.
/// </summary>
public static class FrameMonitor
{
    static readonly Guid Dxgi = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
    static readonly Guid D3D9 = new("783ACA0A-790E-4D7F-8451-AA850511C6B9");
    static readonly Guid DxgKrnl = new("802EC45A-1E99-4B83-9920-87C98277BA9D");
    const string SessionPrefix = "ElaraFrames";
    // one session per running copy, so a second ELARA (or a test run) never stops another one's
    static readonly string SessionName = $"{SessionPrefix}-{Environment.ProcessId}";

    sealed class Track
    {
        public double Last = -1;           // ms, event clock
        public DateTime LastSeen;          // wall clock, for freshness
        public double PreferredSeen = -1e9; // last DXGI/D3D9 event; kernel events are ignored while these arrive
        public string Api = "";
        public readonly Queue<double> Recent = new();   // intervals of about the last second
        public readonly Queue<double> Long = new();     // up to 2000 intervals for the 1% low
        public double RecentSum;
        public string Name = "";
    }

    static readonly object Lock = new();
    static readonly Dictionary<int, Track> Tracks = [];
    static TraceEventSession? _session;
    static int _users;

    public static FrameState State { get; private set; }
    public static string? Error { get; private set; }

    public static void Acquire()
    {
        if (++_users == 1 || State is FrameState.Off or FrameState.Failed) Start();
    }

    public static void Release()
    {
        if (--_users > 0) return;
        _users = 0;
        Stop();
    }

    /// <summary>Tries again, for example after the user was added to Performance Log Users.</summary>
    public static void Retry()
    {
        Stop();
        if (_users > 0) Start();
    }

    public static void Shutdown() { _users = 0; Stop(); }

    static bool ProcessAlive(int pid)
    {
        try { return !System.Diagnostics.Process.GetProcessById(pid).HasExited; } catch { return false; }
    }

    static void Start()
    {
        if (_session is not null) return;
        try
        {
            // a session left behind by a crash keeps the name busy
            try
            {
                // sessions left behind by a crash keep running; stop those whose ELARA is gone
                foreach (var name in TraceEventSession.GetActiveSessionNames().Where(n => n.StartsWith(SessionPrefix + "-")))
                    if (!int.TryParse(name[(SessionPrefix.Length + 1)..], out var owner) || !ProcessAlive(owner))
                        TraceEventSession.GetActiveSession(name)?.Stop(true);
            }
            catch { }
            var s = new TraceEventSession(SessionName) { StopOnDispose = true, BufferSizeMB = 8 };
            s.EnableProvider(Dxgi, TraceEventLevel.Informational, ulong.MaxValue, new TraceEventProviderOptions { EventIDsToEnable = [42, 55] });
            s.EnableProvider(D3D9, TraceEventLevel.Informational, ulong.MaxValue, new TraceEventProviderOptions { EventIDsToEnable = [1] });
            s.EnableProvider(DxgKrnl, TraceEventLevel.Informational, 0x1 | 0x8000000, new TraceEventProviderOptions { EventIDsToEnable = [184] });
            s.Source.AllEvents += OnEvent;
            _session = s;
            State = FrameState.Running;
            Error = null;
            new Thread(() =>
            {
                try { s.Source.Process(); }
                catch (Exception ex) { Log.Warn($"frame monitor stopped: {ex.Message}"); }
            }) { IsBackground = true, Name = "ELARA frames" }.Start();
            Log.Info("frame monitor started");
        }
        catch (UnauthorizedAccessException)
        {
            State = FrameState.NeedsAccess;
            Error = null;
            Log.Info("frame monitor: no access to trace sessions");
        }
        catch (Exception ex)
        {
            State = ex.HResult == unchecked((int)0x80070005) ? FrameState.NeedsAccess : FrameState.Failed;
            Error = ex.Message;
            Log.Warn($"frame monitor failed: {ex.Message}");
            _session?.Dispose();
            _session = null;
        }
    }

    static void Stop()
    {
        var s = _session;
        _session = null;
        if (s is not null)
        {
            try { s.Dispose(); } catch { }
            Log.Info("frame monitor stopped");
        }
        lock (Lock) Tracks.Clear();
        if (State == FrameState.Running) State = FrameState.Off;
    }

    static void OnEvent(TraceEvent e)
    {
        int pid = e.ProcessID;
        if (pid <= 4) return;
        double t = e.TimeStampRelativeMSec;
        bool preferred = e.ProviderGuid != DxgKrnl;
        lock (Lock)
        {
            if (!Tracks.TryGetValue(pid, out var k)) Tracks[pid] = k = new Track();
            if (preferred) k.PreferredSeen = t;
            else if (t - k.PreferredSeen < 2000) return;
            k.Api = e.ProviderGuid == Dxgi ? "DirectX" : e.ProviderGuid == D3D9 ? "Direct3D 9" : "Vulkan/OpenGL";
            if (k.Last >= 0)
            {
                var dt = t - k.Last;
                if (dt > 0 && dt < 1000)
                {
                    k.Recent.Enqueue(dt);
                    k.RecentSum += dt;
                    while (k.RecentSum > 1000 && k.Recent.Count > 1) k.RecentSum -= k.Recent.Dequeue();
                    k.Long.Enqueue(dt);
                    if (k.Long.Count > 2000) k.Long.Dequeue();
                }
                else if (dt >= 1000) { k.Recent.Clear(); k.RecentSum = 0; }
            }
            k.Last = t;
            k.LastSeen = DateTime.UtcNow;
        }
    }

    /// <summary>Frame numbers for a process, or null when it has not presented a frame in the last two seconds.</summary>
    public static FrameStats? For(int pid)
    {
        lock (Lock)
        {
            if (!Tracks.TryGetValue(pid, out var k) || k.Recent.Count < 2 || DateTime.UtcNow - k.LastSeen > TimeSpan.FromSeconds(2.5)) return null;
            double avg = k.RecentSum / k.Recent.Count;
            var sorted = k.Long.OrderByDescending(x => x).ToArray();
            int n = Math.Max(1, sorted.Length / 100);
            double worst = sorted.Take(n).Average();
            if (k.Name.Length == 0) k.Name = FriendlyName(pid);
            return new FrameStats(pid, k.Name, 1000 / avg, avg, 1000 / worst, k.Api);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, System.Text.StringBuilder name, ref int size);

    /// <summary>"VALORANT" rather than "VALORANT-Win64-Shipping": the product name in the game's exe, read without opening the game itself.</summary>
    public static string FriendlyName(int pid)
    {
        string fallback;
        try
        {
            var proc = Process.GetProcessById(pid);
            var title = proc.MainWindowTitle.Trim();
            fallback = title.Length is > 0 and <= 40 ? title
                : System.Text.RegularExpressions.Regex.Replace(proc.ProcessName, @"([-_](Win64|Win32|x64|DX11|DX12|Shipping))+$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }
        catch { return "?"; }
        var h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (h == IntPtr.Zero) return fallback;
        try
        {
            var sb = new System.Text.StringBuilder(1024);
            int size = sb.Capacity;
            if (!QueryFullProcessImageName(h, 0, sb, ref size)) return fallback;
            var info = FileVersionInfo.GetVersionInfo(sb.ToString());
            var name = new[] { info.ProductName, info.FileDescription }.FirstOrDefault(n => !string.IsNullOrWhiteSpace(n) && n.Length <= 40 && !n.Contains("Unreal", StringComparison.OrdinalIgnoreCase));
            return name?.Trim() ?? fallback;
        }
        catch { return fallback; }
        finally { CloseHandle(h); }
    }

    public static List<FrameStats> All()
    {
        List<int> pids;
        lock (Lock) pids = Tracks.Keys.ToList();
        return pids.Select(For).OfType<FrameStats>().OrderByDescending(f => f.Fps).ToList();
    }

    /// <summary>
    /// Adds the current user to "Performance Log Users" (SID S-1-5-32-559, so it works in every language),
    /// the same access the Xbox Game Bar asks for. Windows asks for administrator permission once; the change
    /// counts after signing out and back in.
    /// </summary>
    public static bool RequestAccess()
    {
        var user = $"{Environment.UserDomainName}\\{Environment.UserName}".Replace("'", "''");
        try
        {
            using var p = Process.Start(new ProcessStartInfo("powershell.exe",
                $"-NoProfile -ExecutionPolicy Bypass -Command \"Add-LocalGroupMember -SID 'S-1-5-32-559' -Member '{user}' -ErrorAction SilentlyContinue; exit 0\"")
            { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden })!;
            p.WaitForExit();
            Log.Info($"performance log users: exit {p.ExitCode}");
            return p.ExitCode == 0;
        }
        catch (Win32Exception) { return false; }
    }
}

/// <summary>GPU load, video memory and temperature without drivers or admin rights: Windows' own GPU counters and D3DKMT.</summary>
public static class GpuMonitor
{
    public static double? Usage { get; private set; }
    public static double? VramUsedGb { get; private set; }
    public static double? VramTotalGb { get; private set; }
    public static double? Temperature { get; private set; }
    public static string Name { get; private set; } = "";

    static System.Threading.Timer? _timer;
    static int _users;
    static Dictionary<string, CounterSample>? _last;
    static uint _adapter;
    static bool _tempTried;

    public static void Acquire()
    {
        if (++_users > 1) return;
        VramTotalGb ??= ReadVramTotal();
        _timer = new System.Threading.Timer(_ => Sample(), null, 0, 1000);
    }

    public static void Release()
    {
        if (--_users > 0) return;
        _users = 0;
        _timer?.Dispose();
        _timer = null;
        _last = null;
    }

    static void Sample()
    {
        try
        {
            var data = new PerformanceCounterCategory("GPU Engine").ReadCategory()["Utilization Percentage"];
            var now = new Dictionary<string, CounterSample>();
            if (data is not null) foreach (InstanceData d in data.Values) now[d.InstanceName] = d.Sample;
            if (_last is not null)
            {
                // Task Manager's figure: busiest engine, summed over the processes using it
                var engines = new Dictionary<string, double>();
                foreach (var (name, s) in now)
                {
                    if (!_last.TryGetValue(name, out var old)) continue;
                    var i = name.IndexOf("_luid_", StringComparison.Ordinal);
                    var key = i >= 0 ? name[(i + 1)..] : name;
                    engines[key] = engines.GetValueOrDefault(key) + CounterSample.Calculate(old, s);
                }
                Usage = engines.Count == 0 ? 0 : Math.Clamp(engines.Values.Max(), 0, 100);
            }
            _last = now;

            var mem = new PerformanceCounterCategory("GPU Adapter Memory").ReadCategory()["Dedicated Usage"];
            if (mem is not null)
            {
                long max = 0;
                foreach (InstanceData d in mem.Values) max = Math.Max(max, d.RawValue);
                VramUsedGb = max / 1073741824.0;
            }
        }
        catch (Exception ex) { Usage = null; Log.Warn($"gpu counters: {ex.Message}"); }

        Temperature = ReadTemperature();
    }

    // ---- temperature through D3DKMT (the same source as Task Manager) ----------------

    [StructLayout(LayoutKind.Sequential)] struct Enum2 { public uint Count; public IntPtr Adapters; }
    [StructLayout(LayoutKind.Sequential)] struct QueryInfo { public uint Adapter; public int Type; public IntPtr Data; public uint Size; }
    [DllImport("gdi32.dll")] static extern int D3DKMTEnumAdapters2(ref Enum2 e);
    [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref QueryInfo q);
    const int AdapterPerfData = 62;

    static double? Query(uint adapter)
    {
        var buf = Marshal.AllocHGlobal(64);
        try
        {
            for (int i = 0; i < 64; i++) Marshal.WriteByte(buf, i, 0);
            var q = new QueryInfo { Adapter = adapter, Type = AdapterPerfData, Data = buf, Size = 64 };
            if (D3DKMTQueryAdapterInfo(ref q) != 0) return null;
            var deci = (uint)Marshal.ReadInt32(buf, 56);
            return deci is > 0 and < 1500 ? deci / 10.0 : null;
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    static double? ReadTemperature()
    {
        try
        {
            if (_adapter != 0) return Query(_adapter);
            if (_tempTried) return null;
            _tempTried = true;
            var e = new Enum2();
            if (D3DKMTEnumAdapters2(ref e) != 0 || e.Count == 0) return null;
            const int size = 20;
            e.Adapters = Marshal.AllocHGlobal(size * (int)e.Count);
            try
            {
                if (D3DKMTEnumAdapters2(ref e) != 0) return null;
                for (int i = 0; i < e.Count; i++)
                {
                    var h = (uint)Marshal.ReadInt32(e.Adapters, i * size);
                    if (Query(h) is { } t) { _adapter = h; return t; }
                }
            }
            finally { Marshal.FreeHGlobal(e.Adapters); }
        }
        catch (Exception ex) { Log.Warn($"gpu temperature: {ex.Message}"); }
        return null;
    }

    static double? ReadVramTotal()
    {
        try
        {
            using var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (cls is null) return null;
            long best = 0;
            foreach (var sub in cls.GetSubKeyNames().Where(n => n.All(char.IsDigit)))
            {
                using var k = cls.OpenSubKey(sub);
                if (k?.GetValue("HardwareInformation.qwMemorySize") is long v && v > best)
                {
                    best = v;
                    Name = k.GetValue("DriverDesc") as string ?? "";
                }
            }
            return best > 0 ? best / 1073741824.0 : null;
        }
        catch { return null; }
    }
}

/// <summary>elara --frames-test &lt;file&gt;: measures for four seconds without opening a window and writes what it saw.</summary>
public static class GameStatsTest
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

    public static string Run()
    {
        var sb = new System.Text.StringBuilder();
        FrameMonitor.Acquire();
        GpuMonitor.Acquire();
        sb.AppendLine($"frame monitor: {FrameMonitor.State} {FrameMonitor.Error}");
        Thread.Sleep(4000);
        GetWindowThreadProcessId(GetForegroundWindow(), out var pid);
        string fg; try { fg = Process.GetProcessById((int)pid).ProcessName; } catch { fg = "?"; }
        sb.AppendLine($"foreground: {fg} ({pid}) -> {FrameMonitor.For((int)pid)?.ToString() ?? "no frames"}");
        foreach (var f in FrameMonitor.All().Take(8)) sb.AppendLine($"  {f.Process} ({f.Pid}): {f.Fps:0.0} fps, {f.FrameMs:0.00} ms, 1% low {f.Low1:0}, {f.Api}");
        sb.AppendLine($"gpu: {GpuMonitor.Name} usage {GpuMonitor.Usage:0.0}% temp {GpuMonitor.Temperature} vram {GpuMonitor.VramUsedGb:0.00}/{GpuMonitor.VramTotalGb:0.0} GB");
        FrameMonitor.Shutdown();
        GpuMonitor.Release();
        return sb.ToString();
    }
}
