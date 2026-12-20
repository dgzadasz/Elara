using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Elara.Core;

namespace Elara.DeviceHub;

/// <summary>
/// Read-only detection. Uses Windows PnP enumeration (Win32_PnPEntity), groups every interface of a
/// physical USB device by VID/PID, names it with the descriptor string the device itself reports,
/// and reads battery only through documented sources (Bluetooth battery property, XInput).
/// No vendor commands are ever sent.
/// </summary>
public static partial class DeviceScanner
{
    sealed record Raw(string Name, string Manufacturer, string Class, string Id, string Status);

    const string BatteryKey = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
    const string BusNameKey = "{540B947E-8B40-45BC-A8A2-6A0B894CBDA2} 4"; // DEVPKEY_Device_BusReportedDeviceDesc

    static readonly string[] HubNoise = ["Root Hub", "Host Controller", "USB Hub", "Hub USB", "Billboard", "UCM-UCSI", "Connector Manager"];

    static readonly string[] BluetoothNoise =
        ["RFCOMM", "Personal Area Network", "Avrcp", "Generic Attribute", "Generic Access", "Enumerator", "Microsoft Bluetooth", "Rede Pessoal"];

    // Audio endpoint owners that are never peripherals (built-in codecs, virtual devices).
    static readonly string[] InternalAudio = ["High Definition", "Streaming", "Realtek", "Intel", "AMD", "NVIDIA", "Display Audio", "Virtual"];

    public static List<DeviceInfo> Scan()
    {
        var raw = Enumerate();
        var batteries = ReadProperty(raw.Where(r => r.Id.StartsWith("BTH", StringComparison.OrdinalIgnoreCase)), BatteryKey);
        var usbParents = raw.Where(r => UsbParent().IsMatch(r.Id.ToUpperInvariant()) && !HubNoise.Any(n => r.Name.Contains(n, StringComparison.OrdinalIgnoreCase)));
        var busNames = ReadProperty(usbParents, BusNameKey, byVidPid: true);

        var devices = new Dictionary<string, DeviceInfo>();
        var endpoints = new List<Raw>();

        foreach (var r in raw)
        {
            if (string.IsNullOrWhiteSpace(r.Name)) continue;
            var id = r.Id.ToUpperInvariant();

            if (r.Class == "AudioEndpoint") { endpoints.Add(r); continue; }

            var usb = UsbIds().Match(id);
            bool onUsbBus = usb.Success && (id.StartsWith(@"USB\") || id.StartsWith(@"HID\"));
            if (onUsbBus && !id.Contains("{00001124-") && !id.Contains("{00001812-"))
            {
                if (HubNoise.Any(n => r.Name.Contains(n, StringComparison.OrdinalIgnoreCase))) continue;
                var vid = usb.Groups[1].Value;
                var pid = usb.Groups[2].Value;
                var key = $"USB|{vid}|{pid}";
                if (!devices.TryGetValue(key, out var d))
                {
                    d = new DeviceInfo
                    {
                        Vid = vid, Pid = pid, Connection = ConnectionType.Usb, Status = r.Status,
                        Name = busNames.TryGetValue($"{vid}:{pid}", out var bn) && !string.IsNullOrWhiteSpace(bn) ? bn.Trim() : "",
                        InstanceId = r.Id, Manufacturer = r.Manufacturer,
                    };
                    devices[key] = d;
                }
                if (!d.Interfaces.Contains(r.Class)) d.Interfaces.Add(r.Class);
                if (UsbParent().IsMatch(id)) d.InstanceId = r.Id;
                if (d.Name.Length == 0 || IsGeneric(d.Name)) d.Name = IsGeneric(r.Name) && d.Name.Length > 0 ? d.Name : r.Name.Trim();
                if (!r.Status.Equals("OK", StringComparison.OrdinalIgnoreCase)) d.Status = r.Status;
                continue;
            }

            if (id.StartsWith(@"BTHENUM\DEV_") || id.StartsWith(@"BTHLE\DEV_") || id.StartsWith(@"HID\{00001124-") || id.StartsWith(@"HID\{00001812-"))
            {
                if (BluetoothNoise.Any(n => r.Name.Contains(n, StringComparison.OrdinalIgnoreCase))) continue;
                var mac = LastMac(id);
                var key = $"BT|{mac ?? r.Id}";
                if (!devices.TryGetValue(key, out var d))
                {
                    d = new DeviceInfo
                    {
                        Name = r.Name.Trim(), Mac = mac, Status = r.Status, InstanceId = r.Id, Manufacturer = r.Manufacturer,
                        Connection = id.StartsWith(@"BTHLE\") || id.Contains("{00001812-") ? ConnectionType.BluetoothLE : ConnectionType.Bluetooth,
                    };
                    var bt = BtIds().Match(id);
                    if (bt.Success) { d.Vid = bt.Groups[1].Value; d.Pid = bt.Groups[2].Value; }
                    devices[key] = d;
                }
                if (!d.Interfaces.Contains(r.Class)) d.Interfaces.Add(r.Class);
                if (IsGeneric(d.Name) && !IsGeneric(r.Name)) d.Name = r.Name.Trim();
                if (mac is not null && batteries.TryGetValue(mac, out var pct) && int.TryParse(pct, out var p) && p is >= 0 and <= 100)
                    d.Battery = new BatteryReading { Percent = p, Source = "Bluetooth battery property" };
                continue;
            }

            // the local Bluetooth radio itself
            if (r.Class == "Bluetooth" && id.StartsWith(@"USB\") is false && r.Name.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase)
                && !BluetoothNoise.Any(n => r.Name.Contains(n, StringComparison.OrdinalIgnoreCase)) && !id.StartsWith("BTH"))
            {
                devices[$"RADIO|{r.Id}"] = new DeviceInfo
                {
                    Name = r.Name.Trim(), Category = DeviceCategory.BluetoothAdapter, Connection = ConnectionType.Internal,
                    Status = r.Status, InstanceId = r.Id, Interfaces = { r.Class },
                };
            }
        }

        foreach (var d in devices.Values) Categorize(d);
        MergeAudioEndpoints(devices, endpoints);
        AddXInput(devices);
        foreach (var d in devices.Values) Describe(d);

        return devices.Values
            .Where(d => d.Name.Length > 0)
            .OrderBy(d => d.Category).ThenBy(d => d.Name)
            .ToList();
    }

    static List<Raw> Enumerate()
    {
        var raw = new List<Raw>();
        using var searcher = new ManagementObjectSearcher(
            "SELECT Name, Manufacturer, PNPClass, DeviceID, Status FROM Win32_PnPEntity WHERE Present = TRUE");
        foreach (ManagementObject mo in searcher.Get())
        {
            using (mo)
            {
                raw.Add(new Raw(
                    mo["Name"] as string ?? "",
                    mo["Manufacturer"] as string ?? "",
                    mo["PNPClass"] as string ?? "",
                    mo["DeviceID"] as string ?? "",
                    mo["Status"] as string ?? ""));
            }
        }
        return raw;
    }

    /// <summary>Windows uses translated placeholder names for class drivers ("HID-compliant mouse", "Mouse compatível com HID"...).</summary>
    static bool IsGeneric(string name)
    {
        var n = name.ToLowerInvariant();
        string[] generic = ["hid", "usb", "composite", "compuesto", "composto", "dispositivo", "device", "input", "entrada", "audio device"];
        return generic.Count(n.Contains) >= 2 || n.Length == 0;
    }

    static void Categorize(DeviceInfo d)
    {
        if (d.Category == DeviceCategory.BluetoothAdapter) return;
        var n = d.Name.ToLowerInvariant();
        bool Has(params string[] words) => words.Any(n.Contains);
        bool If(string cls) => d.Interfaces.Contains(cls);

        d.Category =
            Has("gamepad", "dualsense", "dualshock", "joystick", "xbox", "pro controller", "game controller", "8bitdo") || If("XnaComposite") || If("XboxComposite") ? DeviceCategory.Controller
            : Has("headset", "headphone", "earbud", "buds", "airpods", "fone", "auricular", "casque", "arctis", "hyperx cloud", "wh-", "wf-") ? DeviceCategory.Headset
            : Has("microphone", "microfone", "micrófono", "yeti", "quadcast", " mic") ? DeviceCategory.Microphone
            : Has("mouse", "trackball", "souris", "ratón") ? DeviceCategory.Mouse
            : Has("keyboard", "teclado", "keychron", "clavier") ? DeviceCategory.Keyboard
            : Has("receiver", "receptor", "unifying", "lightspeed", "bolt", "dongle") ? DeviceCategory.Receiver
            : Has("camera", "webcam", "câmera") || If("Camera") || If("Image") ? DeviceCategory.Camera
            : Has("speaker", "soundbar", "alto-falante") ? DeviceCategory.Audio
            : If("MEDIA") || If("Media") ? DeviceCategory.Audio
            : If("Mouse") && !If("Keyboard") ? DeviceCategory.Mouse
            : If("Keyboard") ? DeviceCategory.Keyboard
            : d.Connection == ConnectionType.Usb ? DeviceCategory.UsbDevice
            : DeviceCategory.Other;

        if (d.Connection == ConnectionType.Usb &&
            (Has("dongle", "receiver", "receptor", "wireless", "2.4g", "lightspeed", "unifying") || DeviceCatalog.IsKnownReceiver(d.Vid, d.Pid)))
            d.Connection = ConnectionType.Wireless24;
    }

    /// <summary>
    /// "Fones de ouvido (2- Fuxi-H3 )" or "Headphones (WH-1000XM4 Stereo)" belong to the device named inside
    /// the parentheses. Endpoints only add capabilities; they never become devices on their own unless nothing owns them.
    /// </summary>
    static void MergeAudioEndpoints(Dictionary<string, DeviceInfo> devices, List<Raw> endpoints)
    {
        foreach (var ep in endpoints)
        {
            var name = ep.Name;
            int open = name.IndexOf('('), close = name.LastIndexOf(')');
            var kind = open > 0 ? name[..open].Trim().ToLowerInvariant() : "";
            var inner = open >= 0 && close > open ? name[(open + 1)..close] : name;
            inner = EndpointPrefix().Replace(inner, "").Trim();

            if (InternalAudio.Any(x => inner.Contains(x, StringComparison.OrdinalIgnoreCase))) continue;

            bool isMic = kind.Contains("micro") || kind.Contains("mic");
            bool isHeadphones = kind.Contains("fone") || kind.Contains("headphone") || kind.Contains("headset") || kind.Contains("auricular") || kind.Contains("casque");

            var owner = devices.Values.FirstOrDefault(d => d.Name.Length > 1 &&
                (inner.StartsWith(d.Name, StringComparison.OrdinalIgnoreCase) || d.Name.StartsWith(inner, StringComparison.OrdinalIgnoreCase)));

            if (owner is null)
            {
                // a Bluetooth audio device whose PnP node we filtered out
                if (!inner.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase) && !kind.Contains("hands")) continue;
                owner = new DeviceInfo { Name = inner, Connection = ConnectionType.Bluetooth, Status = ep.Status, Category = DeviceCategory.Audio };
                devices[$"EP|{inner}"] = owner;
            }

            var cap = isMic ? "Microphone" : "Audio output";
            if (!owner.Capabilities.Contains(cap)) owner.Capabilities.Add(cap);
            if (!owner.Interfaces.Contains("AudioEndpoint")) owner.Interfaces.Add("AudioEndpoint");
            if (isHeadphones && owner.Category is DeviceCategory.Audio or DeviceCategory.UsbDevice or DeviceCategory.Other)
                owner.Category = DeviceCategory.Headset;
        }
    }

    static void Describe(DeviceInfo d)
    {
        void Add(string c) { if (!d.Capabilities.Contains(c)) d.Capabilities.Insert(0, c); }
        switch (d.Category)
        {
            case DeviceCategory.Mouse: Add("Pointer input"); break;
            case DeviceCategory.Keyboard: Add("Key input"); break;
            case DeviceCategory.Controller: Add("Axes"); Add("Buttons"); break;
            case DeviceCategory.Receiver: Add("HID receiver"); break;
        }
        if (d.Interfaces.Contains("HIDClass") && d.Category is DeviceCategory.Headset or DeviceCategory.Audio && !d.Capabilities.Contains("Media keys"))
            d.Capabilities.Add("Media keys");
        if (d.Battery is not null && !d.Capabilities.Contains("Battery")) d.Capabilities.Add("Battery");
    }

    // ---- device properties via Win32_PnPEntity.GetDeviceProperties ---------------------

    static Dictionary<string, string> ReadProperty(IEnumerable<Raw> nodes, string key, bool byVidPid = false)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in nodes)
        {
            string? mapKey;
            if (byVidPid)
            {
                var m = UsbIds().Match(r.Id.ToUpperInvariant());
                mapKey = m.Success ? $"{m.Groups[1].Value}:{m.Groups[2].Value}" : null;
            }
            else mapKey = LastMac(r.Id.ToUpperInvariant());
            if (mapKey is null || result.ContainsKey(mapKey)) continue;

            try
            {
                var escaped = r.Id.Replace("\\", "\\\\").Replace("\"", "\\\"");
                using var mo = new ManagementObject($"Win32_PnPEntity.DeviceID=\"{escaped}\"");
                using var input = mo.GetMethodParameters("GetDeviceProperties");
                input["devicePropertyKeys"] = new[] { key };
                using var output = mo.InvokeMethod("GetDeviceProperties", input, null);
                if (output?["deviceProperties"] is not ManagementBaseObject[] props) continue;
                foreach (var p in props)
                {
                    using (p)
                    {
                        if (p["Data"] is { } data && Convert.ToUInt32(p["Type"]) != 0)
                            result[mapKey] = Convert.ToString(data) ?? "";
                    }
                }
            }
            catch (Exception ex) { Log.Warn($"property {key} failed for {r.Name}: {ex.Message}"); }
        }
        return result;
    }

    static string? LastMac(string id)
    {
        var matches = MacRx().Matches(id);
        for (int i = matches.Count - 1; i >= 0; i--)
        {
            var v = matches[i].Value;
            if (v != "000000000000" && !v.All(c => c == 'F')) return v;
        }
        return null;
    }

    // ---- XInput (Xbox compatible controllers) -------------------------------

    [StructLayout(LayoutKind.Sequential)]
    struct XInputGamepad { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }

    [StructLayout(LayoutKind.Sequential)]
    struct XInputState { public uint Packet; public XInputGamepad Pad; }

    [StructLayout(LayoutKind.Sequential)]
    struct XInputBattery { public byte Type; public byte Level; }

    [DllImport("xinput1_4.dll")] static extern int XInputGetState(int index, out XInputState state);
    [DllImport("xinput1_4.dll")] static extern int XInputGetBatteryInformation(int index, byte devType, out XInputBattery info);

    static void AddXInput(Dictionary<string, DeviceInfo> devices)
    {
        try
        {
            for (int i = 0; i < 4; i++)
            {
                if (XInputGetState(i, out _) != 0) continue;
                XInputGetBatteryInformation(i, 0, out var b);
                var reading = b.Type switch
                {
                    1 => new BatteryReading { Level = "Wired", Source = "XInput" },
                    2 or 3 => new BatteryReading { Level = b.Level switch { 0 => "Empty", 1 => "Low", 2 => "Medium", _ => "Full" }, Source = "XInput" },
                    _ => null,
                };

                var pad = devices.Values.FirstOrDefault(d => d.Category == DeviceCategory.Controller && d.Battery is null);
                if (pad is null)
                {
                    pad = new DeviceInfo { Name = $"Xbox compatible controller (slot {i + 1})", Category = DeviceCategory.Controller, Connection = ConnectionType.Unknown, Status = "OK" };
                    devices[$"XINPUT|{i}"] = pad;
                }
                pad.Battery ??= reading;
                if (!pad.Interfaces.Contains("XInput")) pad.Interfaces.Add("XInput");
            }
        }
        catch (DllNotFoundException) { /* no XInput on this system */ }
    }

    [GeneratedRegex(@"VID_([0-9A-F]{4})&PID_([0-9A-F]{4})")]
    private static partial Regex UsbIds();

    [GeneratedRegex(@"^USB\\VID_[0-9A-F]{4}&PID_[0-9A-F]{4}\\")]
    private static partial Regex UsbParent();

    [GeneratedRegex(@"VID&[0-9A-F]{2}([0-9A-F]{4})_PID&([0-9A-F]{4})")]
    private static partial Regex BtIds();

    [GeneratedRegex(@"(?<![0-9A-F])[0-9A-F]{12}(?![0-9A-F])")]
    private static partial Regex MacRx();

    [GeneratedRegex(@"^\s*\d+\s*-\s*")]
    private static partial Regex EndpointPrefix();
}
