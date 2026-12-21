using System.Runtime.InteropServices;
using System.Windows;
using Elara.Core;

namespace Elara.DeviceHub;

public static class DeviceService
{
    static readonly SemaphoreSlim Gate = new(1, 1);
    static bool _firstScan = true;

    public static IReadOnlyList<DeviceInfo> Devices { get; private set; } = [];
    public static DateTime? LastScan { get; private set; }
    public static bool Scanning { get; private set; }
    public static event Action? Changed;

    public static async Task ScanAsync()
    {
        if (!await Gate.WaitAsync(0)) return;
        Scanning = true;
        try
        {
            var list = await Task.Run(DeviceScanner.Scan);
            var previous = Devices;
            // an exactly identified model knows its own type better than the interfaces it exposes
            // (a DualShock 4 has an audio interface but is a controller)
            foreach (var d in list)
                if (d.Known is { } m && Enum.TryParse<DeviceCategory>(m.Type, out var cat)) d.Category = cat;
            Devices = list;
            LastScan = DateTime.Now;
            if (!_firstScan)
            {
                Diff(previous, list);
                var oldKeys = previous.Select(d => d.Key).ToHashSet();
                var newKeys = list.Select(d => d.Key).ToHashSet();
                bool Real(DeviceInfo d) => d.Category != DeviceCategory.Other;
                Application.Current?.Dispatcher.Invoke(() => DeviceProfiles.OnChanges(
                    list.Where(d => Real(d) && !oldKeys.Contains(d.Key)).ToList(),
                    previous.Where(d => Real(d) && !newKeys.Contains(d.Key)).ToList()));
            }
            else if (App.CaptureDir is null)
                Application.Current?.Dispatcher.Invoke(() =>
                {
                    foreach (var d in list) if (DeviceProfiles.For(d.Key) is { AutoApply: true } p) DeviceProfiles.Apply(p);
                });
            Remember(list);
            _firstScan = false;
            BatteryMonitor.Track(list);
            Log.Info($"device scan: {list.Count} devices");
        }
        catch (Exception ex) { Log.Error("device scan failed", ex); }
        finally
        {
            Scanning = false;
            Gate.Release();
            Application.Current?.Dispatcher.BeginInvoke(() => Changed?.Invoke());
        }
    }

    static void Diff(IReadOnlyList<DeviceInfo> before, IReadOnlyList<DeviceInfo> after)
    {
        if (!AppSettings.Current.DeviceNotifications) return;
        var oldKeys = before.Select(d => d.Key).ToHashSet();
        var newKeys = after.Select(d => d.Key).ToHashSet();
        var known = AppSettings.Current.KnownDevices.ToHashSet();

        foreach (var d in after.Where(d => !oldKeys.Contains(d.Key) && d.Category != DeviceCategory.Other))
            Notifications.Post("Device Hub", known.Contains(d.Key) ? "Device reconnected" : "New device detected", d.Name);

        foreach (var d in before.Where(d => !newKeys.Contains(d.Key) && d.Category != DeviceCategory.Other))
            Notifications.Post("Device Hub", "Device disconnected", d.Name);
    }

    static void Remember(IEnumerable<DeviceInfo> list)
    {
        var s = AppSettings.Current;
        var changed = false;
        foreach (var d in list)
        {
            if (s.KnownDevices.Contains(d.Key)) continue;
            s.KnownDevices.Add(d.Key);
            changed = true;
        }
        if (changed) s.Save();
    }
}

public sealed record BatterySample(DateTime Time, int Percent);

public static class BatteryMonitor
{
    static readonly Dictionary<string, List<BatterySample>> History = [];
    static readonly Dictionary<string, int> LastAlert = [];

    /// <summary>Devices that reported battery during this session, kept so a disconnected one can still be shown.</summary>
    public static Dictionary<string, (DeviceInfo Device, BatteryReading Reading)> LastKnown { get; } = [];

    public static IReadOnlyList<BatterySample> HistoryOf(string key) =>
        History.TryGetValue(key, out var h) ? h : [];

    public static void Track(IEnumerable<DeviceInfo> devices)
    {
        foreach (var d in devices)
        {
            if (d.Battery is not null) LastKnown[d.Key] = (d, d.Battery);
            if (d.Battery?.Percent is not int pct) continue;
            if (!History.TryGetValue(d.Key, out var list)) History[d.Key] = list = [];
            if (list.Count == 0 || list[^1].Percent != pct || (DateTime.Now - list[^1].Time).TotalMinutes > 10)
                list.Add(new BatterySample(DateTime.Now, pct));
            if (list.Count > 500) list.RemoveAt(0);
            CheckAlert(d.Key, d.Name, pct);
        }
        CheckSystemBattery();
    }

    static void CheckAlert(string key, string name, int pct)
    {
        var s = AppSettings.Current;
        if (!s.BatteryNotifications) return;
        var crossed = s.BatteryThresholds.OrderBy(t => t).FirstOrDefault(t => pct <= t);
        if (crossed == 0) { LastAlert.Remove(key); return; }
        if (LastAlert.TryGetValue(key, out var last) && last <= crossed) return;
        LastAlert[key] = crossed;
        Notifications.Post("Battery", $"{name} at {pct}%", $"Below your {crossed}% alert");
    }

    /// <summary>
    /// Only estimates when there are at least 30 minutes of steady discharge in this session.
    /// Returns null otherwise: no guessing.
    /// </summary>
    public static TimeSpan? Estimate(string key)
    {
        var h = HistoryOf(key);
        if (h.Count < 3) return null;
        var first = h[0];
        var last = h[^1];
        var minutes = (last.Time - first.Time).TotalMinutes;
        var drop = first.Percent - last.Percent;
        if (minutes < 30 || drop <= 0) return null;
        return TimeSpan.FromMinutes(last.Percent / (drop / minutes));
    }

    // ---- this PC --------------------------------------------------------

    [StructLayout(LayoutKind.Sequential)]
    struct PowerStatus { public byte AC; public byte Flag; public byte Percent; public byte SaverOn; public int LifeTime; public int FullLifeTime; }

    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out PowerStatus status);

    public static BatteryReading? SystemBattery()
    {
        if (!GetSystemPowerStatus(out var s)) return null;
        if (s.Flag == 128 || s.Percent == 255) return null; // no system battery
        return new BatteryReading { Percent = s.Percent, Charging = s.AC == 1, Source = "Windows power status" };
    }

    static void CheckSystemBattery()
    {
        if (SystemBattery() is { Percent: int p, Charging: false })
            CheckAlert("__system__", "This PC", p);
    }
}
