namespace Elara.DeviceHub;

public enum DeviceCategory { Headset, Mouse, Keyboard, Controller, Microphone, Receiver, BluetoothAdapter, Audio, Camera, UsbDevice, Other }

public enum ConnectionType { Usb, Bluetooth, BluetoothLE, Wireless24, Internal, Unknown }

public sealed class BatteryReading
{
    public int? Percent { get; init; }
    /// <summary>Used when only a coarse level is available (XInput).</summary>
    public string? Level { get; init; }
    public bool? Charging { get; init; }
    public DateTime Time { get; init; } = DateTime.Now;
    public string Source { get; init; } = "";

    public string Label => Percent is int p ? $"{p}%" : Level ?? "—";
}

public sealed class DeviceInfo
{
    public string Name { get; set; } = "";
    public string Manufacturer { get; set; } = "";
    public string Vid { get; set; } = "";
    public string Pid { get; set; } = "";
    public string PnpClass { get; set; } = "";
    public string InstanceId { get; set; } = "";
    public string Status { get; set; } = "";
    public string? Mac { get; set; }
    public DeviceCategory Category { get; set; }
    public ConnectionType Connection { get; set; }
    public BatteryReading? Battery { get; set; }
    public List<string> Capabilities { get; } = [];
    public List<string> Interfaces { get; } = [];

    public string Key => $"{Name}|{Vid}|{Pid}|{Mac}".ToUpperInvariant();

    public string Vendor => DeviceCatalog.Vendor(Vid) ?? (Manufacturer.StartsWith('(') ? "" : Manufacturer);

    public string IdLabel => Vid.Length > 0 ? $"VID {Vid} · PID {Pid}" : Mac is not null ? $"MAC {FormatMac(Mac)}" : "";

    public string ConnectionLabel => Connection switch
    {
        ConnectionType.Usb => "USB",
        ConnectionType.Bluetooth => "Bluetooth",
        ConnectionType.BluetoothLE => "Bluetooth LE",
        ConnectionType.Wireless24 => "2.4 GHz wireless",
        ConnectionType.Internal => "Built-in",
        _ => "Audio endpoint",
    };

    public string CategoryLabel => Category switch
    {
        DeviceCategory.BluetoothAdapter => "Bluetooth adapter",
        DeviceCategory.UsbDevice => "USB device",
        DeviceCategory.Receiver => "Wireless receiver",
        _ => Category.ToString(),
    };

    public string Glyph => Category switch
    {
        DeviceCategory.Headset => "\uE7F6",
        DeviceCategory.Mouse => "\uE962",
        DeviceCategory.Keyboard => "\uE765",
        DeviceCategory.Controller => "\uE7FC",
        DeviceCategory.Microphone => "\uE720",
        DeviceCategory.Receiver => "\uE88E",
        DeviceCategory.BluetoothAdapter => "\uE702",
        DeviceCategory.Audio => "\uE767",
        DeviceCategory.Camera => "\uE714",
        DeviceCategory.UsbDevice => "\uE88E",
        _ => "\uE772",
    };

    public string Illustration => "pack://application:,,,/Assets/devices/" + Category switch
    {
        DeviceCategory.Headset => "headset",
        DeviceCategory.Mouse => "mouse",
        DeviceCategory.Keyboard => "keyboard",
        DeviceCategory.Controller => "controller",
        DeviceCategory.Microphone => "microphone",
        DeviceCategory.Receiver => "receiver",
        DeviceCategory.Audio => "speaker",
        DeviceCategory.Camera => "camera",
        DeviceCategory.BluetoothAdapter => "bluetooth",
        _ => "usb",
    } + ".png";

    /// <summary>The identified model, when ELARA knows it exactly.</summary>
    public KnownModel? Known => ModelCatalog.Match(this);

    public VendorSoftware? Software => DeviceCatalog.SoftwareFor(Vid);

    public string BatteryLabel => Battery?.Label ?? "";
    public string StatusLabel => Status.Equals("OK", StringComparison.OrdinalIgnoreCase) ? "Connected" : Status;
    public string CapabilityLabel => string.Join("  ·  ", Capabilities);

    static string FormatMac(string m) => m.Length == 12
        ? string.Join(":", Enumerable.Range(0, 6).Select(i => m.Substring(i * 2, 2)))
        : m;
}

public sealed record VendorSoftware(string Vendor, string App, string Url);

/// <summary>Seed of the compatibility database. Only vendor ids that are publicly registered are listed.</summary>
public static class DeviceCatalog
{
    static readonly Dictionary<string, string> Vendors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["046D"] = "Logitech", ["1532"] = "Razer", ["1B1C"] = "Corsair", ["045E"] = "Microsoft",
        ["054C"] = "Sony", ["057E"] = "Nintendo", ["0951"] = "HyperX", ["03F0"] = "HP",
        ["1038"] = "SteelSeries", ["3434"] = "Keychron", ["0B05"] = "ASUS", ["1E7D"] = "ROCCAT",
        ["2516"] = "Cooler Master", ["8087"] = "Intel", ["0BDA"] = "Realtek", ["0A12"] = "CSR",
        ["0CF3"] = "Qualcomm Atheros", ["13D3"] = "IMC Networks", ["04F2"] = "Chicony", ["0C45"] = "Microdia",
        ["046A"] = "Cherry", ["04D9"] = "Holtek", ["258A"] = "Sinowealth", ["1A86"] = "QinHeng",
        ["0D8C"] = "C-Media", ["1395"] = "Sennheiser / EPOS", ["047F"] = "Plantronics", ["0B0E"] = "Jabra",
        ["2DC8"] = "8BitDo", ["0738"] = "Mad Catz", ["0E6F"] = "PDP", ["05AC"] = "Apple",
        ["04E8"] = "Samsung", ["17EF"] = "Lenovo", ["413C"] = "Dell", ["0489"] = "Foxconn",
    };

    /// <summary>Logitech receivers (Unifying, Bolt, Lightspeed).</summary>
    static readonly HashSet<string> Receivers = new(StringComparer.OrdinalIgnoreCase)
    {
        "046D:C52B", "046D:C548", "046D:C539", "046D:C53A", "046D:C53F", "046D:C547", "046D:C541", "046D:C545",
    };

    /// <summary>Official companion apps. Links go to the vendor's own page; ELARA never downloads them by itself.</summary>
    static readonly Dictionary<string, VendorSoftware> Software = new(StringComparer.OrdinalIgnoreCase)
    {
        ["046D"] = new("Logitech", "Logitech G HUB", "https://www.logitechg.com/innovation/g-hub.html"),
        ["1532"] = new("Razer", "Razer Synapse", "https://www.razer.com/synapse-4"),
        ["1B1C"] = new("Corsair", "Corsair iCUE", "https://www.corsair.com/us/en/s/icue"),
        ["1038"] = new("SteelSeries", "SteelSeries GG", "https://steelseries.com/gg"),
        ["0951"] = new("HyperX", "HyperX NGENUITY", "https://hyperx.com/pages/ngenuity"),
        ["3434"] = new("Keychron", "Keychron Launcher", "https://launcher.keychron.com/"),
        ["0B05"] = new("ASUS", "Armoury Crate", "https://rog.asus.com/armoury-crate/"),
        ["2DC8"] = new("8BitDo", "8BitDo Ultimate Software", "https://support.8bitdo.com/"),
    };

    public static VendorSoftware? SoftwareFor(string vid) => vid.Length == 4 && Software.TryGetValue(vid, out var s) ? s : null;

    public static string? Vendor(string vid) => vid.Length == 4 && Vendors.TryGetValue(vid, out var v) ? v : null;

    public static bool IsKnownReceiver(string vid, string pid) => Receivers.Contains($"{vid}:{pid}");
}
