using System.Runtime.InteropServices;
using Elara.Core;

namespace Elara.DeviceHub;

/// <summary>One setting a device adapter can read and change, always through a documented Windows API.</summary>
public sealed record AdapterSetting(string Id, string Name, string Description, int Min, int Max, string[]? Choices = null);

/// <summary>
/// A way to control a kind of device. Only real integrations live here: what Windows itself exposes.
/// Hardware-side features (DPI stored on the mouse, RGB, macros) need the vendor's protocol and stay with the vendor's app.
/// </summary>
public interface IDeviceAdapter
{
    string Id { get; }
    string Name { get; }
    bool Supports(DeviceInfo d);
    IReadOnlyList<AdapterSetting> Settings { get; }
    int Read(string setting);
    void Write(string setting, int value);
    /// <summary>Features people expect for this kind of device that ELARA cannot provide, and why.</summary>
    IReadOnlyList<string> NotAvailable { get; }
}

public static class Adapters
{
    public static readonly IDeviceAdapter[] All = [new PointerAdapter(), new KeyboardAdapter()];

    public static IEnumerable<IDeviceAdapter> For(DeviceInfo d) => All.Where(a => a.Supports(d));

    [DllImport("user32.dll", SetLastError = true)] internal static extern bool SystemParametersInfo(uint action, uint param, ref int value, uint flags);
    [DllImport("user32.dll", SetLastError = true)] internal static extern bool SystemParametersInfo(uint action, uint param, IntPtr value, uint flags);
    [DllImport("user32.dll", SetLastError = true)] internal static extern bool SystemParametersInfo(uint action, uint param, int[] value, uint flags);
    [DllImport("user32.dll")] internal static extern bool SwapMouseButton(bool swap);
    [DllImport("user32.dll")] internal static extern int GetSystemMetrics(int index);
    internal const uint Persist = 0x01 | 0x02; // SPIF_UPDATEINIFILE | SPIF_SENDCHANGE

    internal static int Get(uint action)
    {
        int v = 0;
        SystemParametersInfo(action, 0, ref v, 0);
        return v;
    }
}

/// <summary>Windows pointer settings. They apply to every mouse, so profiles switch them when a mouse connects.</summary>
sealed class PointerAdapter : IDeviceAdapter
{
    public string Id => "windows-pointer";
    public string Name => "Windows pointer";
    public bool Supports(DeviceInfo d) => d.Category == DeviceCategory.Mouse;

    public IReadOnlyList<AdapterSetting> Settings { get; } =
    [
        new("speed", "Pointer speed", "Windows pointer speed, 1 to 20. 10 is the default.", 1, 20),
        new("precision", "Enhance pointer precision", "Mouse acceleration. Most players turn it off.", 0, 1, ["Off", "On"]),
        new("scroll", "Lines per scroll", "How far one wheel notch scrolls.", 1, 20),
        new("swap", "Primary button", "Swap for left-handed use.", 0, 1, ["Left", "Right"]),
    ];

    public IReadOnlyList<string> NotAvailable { get; } = ["DPI", "Polling rate", "Lighting", "Button remapping"];

    public int Read(string setting) => setting switch
    {
        "speed" => Adapters.Get(0x0070),                       // SPI_GETMOUSESPEED
        "precision" => Mouse()[2] != 0 ? 1 : 0,               // SPI_GETMOUSE: thresholds + acceleration
        "scroll" => Adapters.Get(0x0068),                     // SPI_GETWHEELSCROLLLINES
        "swap" => Adapters.GetSystemMetrics(23) != 0 ? 1 : 0, // SM_SWAPBUTTON
        _ => 0,
    };

    public void Write(string setting, int value)
    {
        switch (setting)
        {
            case "speed": Adapters.SystemParametersInfo(0x0071, 0, (IntPtr)Math.Clamp(value, 1, 20), Adapters.Persist); break;
            case "precision":
                var m = value != 0 ? new[] { 6, 10, 1 } : new[] { 0, 0, 0 };
                Adapters.SystemParametersInfo(0x0004, 0, m, Adapters.Persist);
                break;
            case "scroll": Adapters.SystemParametersInfo(0x0069, (uint)Math.Clamp(value, 1, 20), IntPtr.Zero, Adapters.Persist); break;
            case "swap": Adapters.SwapMouseButton(value != 0); Microsoft.Win32.Registry.SetValue(@"HKEY_CURRENT_USER\Control Panel\Mouse", "SwapMouseButtons", value != 0 ? "1" : "0"); break;
        }
    }

    static int[] Mouse()
    {
        var m = new int[3];
        Adapters.SystemParametersInfo(0x0003, 0, m, 0);
        return m;
    }
}

/// <summary>Windows keyboard repeat settings.</summary>
sealed class KeyboardAdapter : IDeviceAdapter
{
    public string Id => "windows-keyboard";
    public string Name => "Windows keyboard";
    public bool Supports(DeviceInfo d) => d.Category == DeviceCategory.Keyboard;

    public IReadOnlyList<AdapterSetting> Settings { get; } =
    [
        new("delay", "Repeat delay", "Wait before a held key repeats.", 0, 3, ["Short", "Medium", "Long", "Longest"]),
        new("rate", "Repeat rate", "How fast a held key repeats, 0 to 31.", 0, 31),
    ];

    public IReadOnlyList<string> NotAvailable { get; } = ["Lighting", "Macros", "Key remapping on the keyboard"];

    public int Read(string setting) => setting switch
    {
        "delay" => Adapters.Get(0x0016), // SPI_GETKEYBOARDDELAY
        "rate" => Adapters.Get(0x000A),  // SPI_GETKEYBOARDSPEED
        _ => 0,
    };

    public void Write(string setting, int value)
    {
        if (setting == "delay") Adapters.SystemParametersInfo(0x0017, (uint)Math.Clamp(value, 0, 3), IntPtr.Zero, Adapters.Persist);
        else if (setting == "rate") Adapters.SystemParametersInfo(0x000B, (uint)Math.Clamp(value, 0, 31), IntPtr.Zero, Adapters.Persist);
    }
}

/// <summary>Settings saved for one device, applied when it connects.</summary>
public sealed class DeviceProfile
{
    public string DeviceKey { get; set; } = "";
    public string DeviceName { get; set; } = "";
    public bool AutoApply { get; set; } = true;
    /// <summary>"adapter/setting" → value.</summary>
    public Dictionary<string, int> Values { get; set; } = [];
}

public sealed record ConnectionEvent(DateTime Time, string Key, string Name, string Category, bool Connected);

public static class DeviceProfiles
{
    public static DeviceProfile? For(string key) => AppSettings.Current.DeviceProfiles.FirstOrDefault(p => p.DeviceKey == key);

    /// <summary>Saves what Windows uses right now as this device's profile.</summary>
    public static DeviceProfile SaveCurrent(DeviceInfo d)
    {
        var p = For(d.Key) ?? new DeviceProfile { DeviceKey = d.Key };
        p.DeviceName = d.Name;
        p.Values.Clear();
        foreach (var a in Adapters.For(d))
            foreach (var s in a.Settings) p.Values[$"{a.Id}/{s.Id}"] = a.Read(s.Id);
        if (!AppSettings.Current.DeviceProfiles.Contains(p)) AppSettings.Current.DeviceProfiles.Add(p);
        AppSettings.Current.Save();
        return p;
    }

    public static int Apply(DeviceProfile p)
    {
        int n = 0;
        foreach (var (id, value) in p.Values)
        {
            var parts = id.Split('/');
            var a = Adapters.All.FirstOrDefault(x => x.Id == parts[0]);
            if (a is null || parts.Length != 2 || a.Settings.All(s => s.Id != parts[1])) continue;
            try { a.Write(parts[1], value); n++; } catch (Exception ex) { Log.Warn($"profile {id}: {ex.Message}"); }
        }
        Log.Info($"device profile applied: {p.DeviceName}, {n} setting(s)");
        return n;
    }

    public static void Delete(string key)
    {
        AppSettings.Current.DeviceProfiles.RemoveAll(p => p.DeviceKey == key);
        AppSettings.Current.Save();
    }

    /// <summary>Called by the device scan with what appeared and disappeared.</summary>
    internal static void OnChanges(IEnumerable<DeviceInfo> connected, IEnumerable<DeviceInfo> disconnected)
    {
        var h = AppSettings.Current.ConnectionHistory;
        var now = DateTime.Now;
        foreach (var d in disconnected) { h.Insert(0, new ConnectionEvent(now, d.Key, d.Name, d.CategoryLabel, false)); Automations.DeviceChanged(d, false); }
        foreach (var d in connected)
        {
            h.Insert(0, new ConnectionEvent(now, d.Key, d.Name, d.CategoryLabel, true));
            if (For(d.Key) is { AutoApply: true } p && Apply(p) > 0)
                Notifications.Post("Device Hub", "Device profile applied", d.Name);
            Automations.DeviceChanged(d, true);
        }
        if (h.Count > 300) h.RemoveRange(300, h.Count - 300);
        AppSettings.Current.Save();
    }

    public static string SelfTest()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var a in Adapters.All)
            foreach (var s in a.Settings) sb.AppendLine($"{a.Id}/{s.Id} = {a.Read(s.Id)}");
        // write back the same value: proves the write path without changing anything
        var ptr = Adapters.All[0];
        var speed = ptr.Read("speed");
        ptr.Write("speed", speed);
        sb.AppendLine($"rewrite speed: {(ptr.Read("speed") == speed ? "ok" : "changed!")}");
        sb.AppendLine($"history entries: {AppSettings.Current.ConnectionHistory.Count}");
        return sb.ToString();
    }
}
