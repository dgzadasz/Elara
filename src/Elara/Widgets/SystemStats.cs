using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Elara.Widgets;

/// <summary>
/// One shared 1 Hz sampler for every widget. It only runs while at least one widget is listening.
/// </summary>
public static class SystemStats
{
    static readonly DispatcherTimer Timer = new() { Interval = TimeSpan.FromSeconds(1) };
    static int _listeners;
    static event Action? TickInternal;

    public static double Cpu { get; private set; }
    public static double RamUsed { get; private set; }
    public static double RamTotalGb { get; private set; }
    public static double RamUsedGb { get; private set; }
    public static double DownBytesPerSec { get; private set; }
    public static double UpBytesPerSec { get; private set; }
    public static List<double> CpuHistory { get; } = [];

    static ulong _idle, _kernel, _user;
    static long _rx, _tx;
    static DateTime _netTime;

    static SystemStats()
    {
        Timer.Tick += (_, _) => { Sample(); TickInternal?.Invoke(); };
    }

    public static void Subscribe(Action a)
    {
        TickInternal += a;
        if (++_listeners == 1) { Sample(); Timer.Start(); }
    }

    public static void Unsubscribe(Action a)
    {
        TickInternal -= a;
        if (--_listeners <= 0) { _listeners = 0; Timer.Stop(); }
    }

    static void Sample()
    {
        if (GetSystemTimes(out var idle, out var kernel, out var user))
        {
            ulong i = idle.Value, k = kernel.Value, u = user.Value;
            if (_kernel != 0)
            {
                var total = (k - _kernel) + (u - _user);
                var busy = total - (i - _idle);
                Cpu = total == 0 ? 0 : Math.Clamp(busy * 100.0 / total, 0, 100);
                CpuHistory.Add(Cpu);
                if (CpuHistory.Count > 60) CpuHistory.RemoveAt(0);
            }
            _idle = i; _kernel = k; _user = u;
        }

        var mem = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (GlobalMemoryStatusEx(ref mem))
        {
            RamUsed = mem.MemoryLoad;
            RamTotalGb = mem.TotalPhys / 1073741824.0;
            RamUsedGb = (mem.TotalPhys - mem.AvailPhys) / 1073741824.0;
        }

        try
        {
            long rx = 0, tx = 0;
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var s = ni.GetIPStatistics();
                rx += s.BytesReceived;
                tx += s.BytesSent;
            }
            var now = DateTime.UtcNow;
            if (_netTime != default)
            {
                var sec = Math.Max((now - _netTime).TotalSeconds, 0.001);
                DownBytesPerSec = Math.Max(0, (rx - _rx) / sec);
                UpBytesPerSec = Math.Max(0, (tx - _tx) / sec);
            }
            _rx = rx; _tx = tx; _netTime = now;
        }
        catch { /* adapters can disappear mid-read */ }
    }

    public static string Rate(double bytesPerSec) => bytesPerSec switch
    {
        >= 1_048_576 => $"{bytesPerSec / 1_048_576:0.0} MB/s",
        >= 1024 => $"{bytesPerSec / 1024:0} KB/s",
        _ => $"{bytesPerSec:0} B/s",
    };

    [StructLayout(LayoutKind.Sequential)]
    struct FileTime { public uint Low, High; public ulong Value => ((ulong)High << 32) | Low; }

    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatus
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
}
