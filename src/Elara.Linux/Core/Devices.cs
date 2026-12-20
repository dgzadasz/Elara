using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Elara.Core;

public enum DeviceCategory { Headset, Mouse, Keyboard, Controller, Microphone, Receiver, Audio, Camera, BluetoothAdapter, Other }

public sealed class Device
{
    public string Id { get; init; } = "";
    public string Name { get; set; } = "";
    public string Vendor { get; set; } = "";
    public DeviceCategory Category { get; set; } = DeviceCategory.Other;
    public string Connection { get; set; } = "USB";
    public string? Vid { get; set; }
    public string? Pid { get; set; }
    public string? Mac { get; set; }
    public int? Battery { get; set; }
    public bool Charging { get; set; }
    public string Source { get; set; } = "";
    public List<string> Interfaces { get; } = [];
    public KnownModel? Known => ModelCatalog.Match(this);
    public string Title => Known?.FullName ?? Name;
    public string ModelKey => Vid is not null ? $"{Vid}:{Pid}" : Name;

    public string Illustration => "Assets/devices/" + Category switch
    {
        DeviceCategory.Headset => "headset", DeviceCategory.Mouse => "mouse", DeviceCategory.Keyboard => "keyboard",
        DeviceCategory.Controller => "controller", DeviceCategory.Microphone => "microphone", DeviceCategory.Receiver => "receiver",
        DeviceCategory.Audio => "speaker", DeviceCategory.Camera => "camera", DeviceCategory.BluetoothAdapter => "bluetooth", _ => "usb",
    } + ".png";

    public static string CategoryName(DeviceCategory c) => c switch
    {
        DeviceCategory.Headset => "Headset", DeviceCategory.Mouse => "Mouse", DeviceCategory.Keyboard => "Keyboard",
        DeviceCategory.Controller => "Controller", DeviceCategory.Microphone => "Microphone", DeviceCategory.Receiver => "Receiver",
        DeviceCategory.Audio => "Speaker", DeviceCategory.Camera => "Camera", DeviceCategory.BluetoothAdapter => "Bluetooth adapter", _ => "Other",
    };
}

public sealed record KnownModel(string Vendor, string Model, string Type, List<string> Usb, List<string> Names)
{
    public string FullName => Model.StartsWith(Vendor, StringComparison.OrdinalIgnoreCase) ? Model : $"{Vendor} {Model}";
}

/// <summary>The same model list as the Windows edition, plus ~/.config/elara/devices.json for your own.</summary>
public static class ModelCatalog
{
    static List<KnownModel>? _all;

    static List<KnownModel> All => _all ??= Load();

    static List<KnownModel> Load()
    {
        var list = new List<KnownModel>();
        void Read(string json)
        {
            foreach (var m in JsonNode.Parse(json)!["models"]!.AsArray())
                list.Add(new((string)m!["vendor"]!, (string)m["model"]!, (string?)m["type"] ?? "Other",
                    m["usb"]?.AsArray().Select(x => ((string)x!).ToUpperInvariant()).ToList() ?? [],
                    m["names"]?.AsArray().Select(x => (string)x!).ToList() ?? []));
        }
        try
        {
            var user = Path.Combine(Paths.Config, "devices.json");
            if (File.Exists(user)) Read(File.ReadAllText(user));
        }
        catch (Exception ex) { Log.Warn($"devices.json: {ex.Message}"); }
        try { Read(Res.Text("DeviceHub/models.json")); } catch (Exception ex) { Log.Warn($"models.json: {ex.Message}"); }
        return list;
    }

    public static KnownModel? Match(Device d)
    {
        if (d.Vid is not null && All.FirstOrDefault(m => m.Usb.Contains($"{d.Vid}:{d.Pid}".ToUpperInvariant())) is { } byId) return byId;
        return All.FirstOrDefault(m => m.Names.Any(n => n.Equals(d.Name, StringComparison.OrdinalIgnoreCase)));
    }
}

/// <summary>
/// Finds peripherals the Linux way: USB devices in sysfs, Bluetooth devices from BlueZ (bluetoothctl)
/// and batteries from UPower. Read-only.
/// </summary>
public static class DeviceScan
{
    public static List<Device> Last { get; private set; } = [];
    public static DateTime LastScan { get; private set; }
    public static event Action? Changed;

    public static async Task<List<Device>> ScanAsync()
    {
        var list = await Task.Run(Scan);
        Last = list;
        LastScan = DateTime.Now;
        Changed?.Invoke();
        return list;
    }

    static List<Device> Scan()
    {
        var list = new List<Device>();
        if (!OperatingSystem.IsLinux()) return Preview();
        try { list.AddRange(Usb()); } catch (Exception ex) { Log.Warn($"usb scan: {ex.Message}"); }
        try { list.AddRange(Bluetooth()); } catch (Exception ex) { Log.Warn($"bluetooth scan: {ex.Message}"); }
        try { ApplyUPower(list); } catch (Exception ex) { Log.Warn($"upower: {ex.Message}"); }
        foreach (var d in list)
            if (d.Known is { } k && Enum.TryParse<DeviceCategory>(k.Type, out var c)) d.Category = c;
        return list.OrderBy(d => d.Category).ThenBy(d => d.Name).ToList();
    }

    static string? Read(string dir, string file)
    {
        try { var p = Path.Combine(dir, file); return File.Exists(p) ? File.ReadAllText(p).Trim() : null; } catch { return null; }
    }

    static IEnumerable<Device> Usb()
    {
        const string root = "/sys/bus/usb/devices";
        if (!Directory.Exists(root)) yield break;
        foreach (var dir in Directory.GetDirectories(root))
        {
            var name = Path.GetFileName(dir);
            if (name.Contains(':') || name.StartsWith("usb")) continue; // interfaces and root hubs
            var vid = Read(dir, "idVendor")?.ToUpperInvariant();
            var pid = Read(dir, "idProduct")?.ToUpperInvariant();
            if (vid is null || pid is null || vid == "1D6B") continue;
            if (Read(dir, "bDeviceClass") == "09") continue; // hubs

            var ifaces = Directory.GetDirectories(dir, name + ":*").Select(i => (Class: Read(i, "bInterfaceClass") ?? "", Sub: Read(i, "bInterfaceSubClass") ?? "", Proto: Read(i, "bInterfaceProtocol") ?? "")).ToList();
            var product = Read(dir, "product") ?? $"USB device {vid}:{pid}";
            var maker = Read(dir, "manufacturer") ?? "";
            var d = new Device { Id = $"usb-{vid}-{pid}-{name}", Name = product, Vendor = maker, Vid = vid, Pid = pid, Source = "USB" };
            foreach (var i in ifaces) d.Interfaces.Add($"{i.Class}/{i.Sub}/{i.Proto}");
            d.Category = Classify(product, ifaces);
            bool wireless = Regex.IsMatch(product, @"receiver|dongle|wireless|2\.4|unifying|lightspeed|nano", RegexOptions.IgnoreCase);
            d.Connection = d.Category == DeviceCategory.BluetoothAdapter ? "USB" : wireless ? "2.4 GHz wireless" : "USB";
            if (d.Category is DeviceCategory.Other && ifaces.All(i => i.Class is "08" or "09" or "0b" or "ff" or "")) continue; // storage, card readers, vendor-only
            yield return d;
        }
    }

    static DeviceCategory Classify(string product, List<(string Class, string Sub, string Proto)> ifaces)
    {
        var p = product.ToLowerInvariant();
        if (ifaces.Any(i => i.Class == "e0" && i.Sub == "01" && i.Proto == "01") || p.Contains("bluetooth")) return DeviceCategory.BluetoothAdapter;
        if (Regex.IsMatch(p, "controller|gamepad|joystick|dualshock|dualsense|xbox|joy-con")) return DeviceCategory.Controller;
        if (Regex.IsMatch(p, "headset|headphone|earbud|elite|h3|arctis|cloud|kraken")) return DeviceCategory.Headset;
        if (Regex.IsMatch(p, "webcam|camera|brio|c920|c922")) return DeviceCategory.Camera;
        if (Regex.IsMatch(p, @"\bmic|microphone|yeti|quadcast|wave")) return DeviceCategory.Microphone;
        if (Regex.IsMatch(p, "receiver|dongle|unifying|lightspeed")) return DeviceCategory.Receiver;
        if (Regex.IsMatch(p, "mouse|mice|g502|deathadder|viper")) return DeviceCategory.Mouse;
        if (Regex.IsMatch(p, "keyboard|keeb|monsgeek|keychron")) return DeviceCategory.Keyboard;
        bool audio = ifaces.Any(i => i.Class == "01"), video = ifaces.Any(i => i.Class == "0e");
        bool kbd = ifaces.Any(i => i.Class == "03" && i.Proto == "01"), mouse = ifaces.Any(i => i.Class == "03" && i.Proto == "02");
        if (video) return DeviceCategory.Camera;
        if (audio) return ifaces.Any(i => i.Class == "03") ? DeviceCategory.Headset : DeviceCategory.Audio;
        if (mouse && !kbd) return DeviceCategory.Mouse;
        if (kbd && !mouse) return DeviceCategory.Keyboard;
        if (kbd && mouse) return p.Contains("wireless") ? DeviceCategory.Receiver : DeviceCategory.Keyboard;
        return DeviceCategory.Other;
    }

    static IEnumerable<Device> Bluetooth()
    {
        if (!Sh.Has("bluetoothctl")) yield break;
        var (code, o) = Sh.Run("bluetoothctl", "devices", "Connected");
        if (code != 0) yield break;
        foreach (var line in o.Split('\n'))
        {
            var m = Regex.Match(line, @"Device ([0-9A-F:]{17}) (.+)", RegexOptions.IgnoreCase);
            if (!m.Success) continue;
            var mac = m.Groups[1].Value.ToUpperInvariant();
            var info = Sh.Run("bluetoothctl", "info", mac).Out;
            var icon = Regex.Match(info, @"Icon: (\S+)").Groups[1].Value;
            var d = new Device { Id = "bt-" + mac.Replace(":", ""), Name = m.Groups[2].Value.Trim(), Mac = mac, Connection = "Bluetooth", Source = "BlueZ" };
            d.Category = icon switch
            {
                "input-mouse" => DeviceCategory.Mouse, "input-keyboard" => DeviceCategory.Keyboard, "input-gaming" => DeviceCategory.Controller,
                "audio-headset" or "audio-headphones" => DeviceCategory.Headset, "audio-card" => DeviceCategory.Audio, "camera-video" => DeviceCategory.Camera,
                _ => Classify(d.Name, []),
            };
            var bat = Regex.Match(info, @"Battery Percentage: 0x[0-9a-f]+ \((\d+)\)", RegexOptions.IgnoreCase);
            if (bat.Success) d.Battery = int.Parse(bat.Groups[1].Value);
            var vid = Regex.Match(info, @"Modalias: \w+:v([0-9A-F]{4})p([0-9A-F]{4})", RegexOptions.IgnoreCase);
            if (vid.Success) { d.Vid = vid.Groups[1].Value.ToUpperInvariant(); d.Pid = vid.Groups[2].Value.ToUpperInvariant(); }
            yield return d;
        }
    }

    /// <summary>UPower knows the battery of many wireless peripherals (Logitech, Sony, Bluetooth HID).</summary>
    static void ApplyUPower(List<Device> list)
    {
        if (!Sh.Has("upower")) return;
        foreach (var path in Sh.Run("upower", "-e").Out.Split('\n').Select(p => p.Trim()).Where(p => p.Length > 0 && !p.EndsWith("DisplayDevice")))
        {
            var info = Sh.Run("upower", "-i", path).Out;
            string Field(string k) => Regex.Match(info, $@"^\s*{k}:\s*(.+)$", RegexOptions.Multiline).Groups[1].Value.Trim();
            var pct = Field("percentage").TrimEnd('%');
            if (!double.TryParse(pct, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var level)) continue;
            var type = Regex.Match(info, @"^\s{2}(\S[\w-]*)\s*$", RegexOptions.Multiline).Groups[1].Value; // e.g. "mouse", "keyboard", "battery"
            if (type is "battery" or "line-power" or "ups") continue; // the laptop's own battery is on the Battery page
            var model = Field("model");
            var serial = Field("serial").ToUpperInvariant();
            var native = Field("native-path");
            var match = list.FirstOrDefault(d => d.Mac is not null && (serial == d.Mac || native.Contains(d.Mac.Replace(":", "_"), StringComparison.OrdinalIgnoreCase)))
                     ?? list.FirstOrDefault(d => model.Length > 2 && (d.Name.Contains(model, StringComparison.OrdinalIgnoreCase) || model.Contains(d.Name, StringComparison.OrdinalIgnoreCase)));
            if (match is null)
            {
                match = new Device { Id = "upower-" + Path.GetFileName(path), Name = model.Length > 0 ? model : type, Vendor = Field("vendor"), Connection = "2.4 GHz wireless", Source = "UPower" };
                match.Category = type switch
                {
                    "mouse" => DeviceCategory.Mouse, "keyboard" => DeviceCategory.Keyboard, "gaming-input" => DeviceCategory.Controller,
                    "headset" or "headphones" => DeviceCategory.Headset, _ => DeviceCategory.Other,
                };
                list.Add(match);
            }
            match.Battery = (int)Math.Round(level);
            match.Charging = Field("state") is "charging" or "fully-charged";
        }
    }

    public sealed record SystemBattery(int Percent, string State, string? TimeLeft, double? Health);

    /// <summary>The computer's own battery, from /sys/class/power_supply.</summary>
    public static SystemBattery? Laptop()
    {
        const string root = "/sys/class/power_supply";
        if (!Directory.Exists(root)) return null;
        foreach (var dir in Directory.GetDirectories(root))
        {
            if (Read(dir, "type") != "Battery" || Read(dir, "scope") == "Device") continue;
            if (!int.TryParse(Read(dir, "capacity"), out var cap)) continue;
            double? health = null;
            if (double.TryParse(Read(dir, "energy_full"), out var full) && double.TryParse(Read(dir, "energy_full_design"), out var design) && design > 0) health = full / design * 100;
            else if (double.TryParse(Read(dir, "charge_full"), out var cf) && double.TryParse(Read(dir, "charge_full_design"), out var cd) && cd > 0) health = cf / cd * 100;
            string? left = null;
            var info = Sh.Run("upower", "-i", "/org/freedesktop/UPower/devices/battery_" + Path.GetFileName(dir)).Out;
            var t = Regex.Match(info, @"time to (?:empty|full):\s*(.+)$", RegexOptions.Multiline);
            if (t.Success) left = t.Groups[1].Value.Trim();
            return new(cap, Read(dir, "status") ?? "Unknown", left, health);
        }
        return null;
    }

    /// <summary>Outside Linux (development preview) there is nothing to scan.</summary>
    static List<Device> Preview() => [];
}
