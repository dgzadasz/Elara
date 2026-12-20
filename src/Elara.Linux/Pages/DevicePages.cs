using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Elara.Core;
using Elara.UI;

namespace Elara.Pages;

static class DeviceUi
{
    /// <summary>The user's own image for this model, or ELARA's illustration for its kind.</summary>
    public static Control Picture(Device d, double height, bool compact = false)
    {
        var host = new Panel { Height = height };
        if (!compact)
            host.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(22),
                Background = new RadialGradientBrush { GradientStops = { new GradientStop(Color.FromArgb(30, 255, 255, 255), 0), new GradientStop(Color.FromArgb(0, 255, 255, 255), 1) } },
            });
        Avalonia.Media.Imaging.Bitmap? bmp = null;
        if (Settings.Current.DeviceImages.TryGetValue(d.ModelKey, out var custom) && File.Exists(custom)) bmp = Ui.File(custom, (int)(height * 2.4));
        host.Children.Add(new Image { Source = bmp ?? Ui.Res(d.Illustration), Stretch = Stretch.Uniform, Margin = new Thickness(compact ? 0 : height * 0.1) });
        return host;
    }

    public static string Status(Device d) => $"{L.T(Device.CategoryName(d.Category))} · {L.T(d.Connection)}" + (d.Battery is { } b ? $" · {b}%" : "");
}

public sealed class MyDevicesPage : PageBase
{
    static string _filter = "All";

    public MyDevicesPage() : base("DEVICE HUB", "My Devices", "Every peripheral Linux can see, identified by its own name. Select one for everything ELARA knows about it.")
    {
        DeviceScan.Changed += OnChanged;
        DetachedFromVisualTree += (_, _) => DeviceScan.Changed -= OnChanged;
        Start();
    }

    void OnChanged() => Avalonia.Threading.Dispatcher.UIThread.Post(Rebuild);

    protected override void Build()
    {
        var list = DeviceScan.Last;
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 0, 0, 22) };
        var chips = new WrapPanel();
        var groups = new (string Label, Func<Device, bool> Match)[]
        {
            ("All", _ => true), ("Headsets", d => d.Category == DeviceCategory.Headset), ("Mice", d => d.Category == DeviceCategory.Mouse),
            ("Keyboards", d => d.Category == DeviceCategory.Keyboard), ("Controllers", d => d.Category == DeviceCategory.Controller),
            ("Other", d => d.Category is not (DeviceCategory.Headset or DeviceCategory.Mouse or DeviceCategory.Keyboard or DeviceCategory.Controller)),
        };
        foreach (var (label, match) in groups)
        {
            var n = list.Count(match);
            if (n == 0 && label != "All") continue;
            var b = new ToggleButton { Content = $"{L.T(label)}  {n}", IsChecked = _filter == label, Margin = new Thickness(0, 0, 8, 8) };
            b.Classes.Add("chip");
            b.Click += (_, _) => { _filter = label; Rebuild(); };
            chips.Children.Add(b);
        }
        head.Children.Add(chips);
        var scan = Ui.Row(Ui.Raw(DeviceScan.LastScan == default ? "" : L.F("Scanned {0}", DeviceScan.LastScan.ToString("HH:mm")) + "  ·  ", "small"), Ui.Link("Scan again", async () => await DeviceScan.ScanAsync()));
        Grid.SetColumn(scan, 1);
        head.Children.Add(scan);
        Add(head);

        var shown = list.Where(groups.First(g => g.Label == _filter).Match).ToList();
        if (shown.Count == 0)
        {
            Add(Ui.Surface(Ui.Stack(Ui.Icon(Ic.Usb, 26, "FaintBrush").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center),
                Ui.Text(OperatingSystem.IsLinux() ? "No peripherals found" : "Device scanning works on Linux", "h3", new Thickness(0, 14, 0, 4)).Also(t => t.TextAlignment = TextAlignment.Center),
                Ui.Text("ELARA reads USB devices from sysfs, Bluetooth from BlueZ and batteries from UPower. Connect a device and scan again.", "muted").Also(t => t.TextAlignment = TextAlignment.Center)), new Thickness(40, 56)));
            return;
        }

        var featured = shown.Where(d => d.Battery is not null || d.Known is not null).OrderByDescending(d => d.Battery is not null).Take(2).ToList();
        foreach (var d in featured)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("300,*") };
            g.Children.Add(DeviceUi.Picture(d, 200));
            var info = Ui.Stack(Ui.Raw($"{(d.Known?.Vendor ?? d.Vendor).ToUpperInvariant()} · {L.T(Device.CategoryName(d.Category)).ToUpperInvariant()}", "label"),
                Ui.Raw(d.Title, "h2", new Thickness(0, 8, 0, 8)),
                Ui.Row(new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Background = Ui.Brush("GoodBrush") }, Ui.Raw($"{L.T("Connected")} · {L.T(d.Connection)}", "muted", new Thickness(10, 0, 0, 0))));
            if (d.Battery is { } bat)
                info.Children.Add(Ui.Stack(Ui.Raw($"{bat}%" + (d.Charging ? " · " + L.T("Charging") : ""), "h3", new Thickness(0, 18, 0, 6)), new ProgressBar { Minimum = 0, Maximum = 100, Value = bat, Width = 260, HorizontalAlignment = HorizontalAlignment.Left }));
            info.VerticalAlignment = VerticalAlignment.Center;
            info.Margin = new Thickness(30, 0, 0, 0);
            Grid.SetColumn(info, 1);
            g.Children.Add(info);
            var card = new Button { Padding = new Thickness(0), Margin = new Thickness(0, 0, 0, 16), HorizontalAlignment = HorizontalAlignment.Stretch, Content = Ui.Surface(g, new Thickness(20)) };
            card.Classes.Add("flat");
            card.Click += (_, _) => MainWindow.Current?.Navigate("device", d.Id);
            Add(card);
        }

        var rest = shown.Except(featured).ToList();
        if (rest.Count == 0) return;
        Add(Ui.Section(featured.Count > 0 ? "EVERYTHING ELSE" : "DEVICES"));
        var rows = new List<Control>();
        foreach (var d in rest)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("72,*,Auto"), Margin = new Thickness(0, 12) };
            g.Children.Add(DeviceUi.Picture(d, 44, compact: true));
            var t = Ui.Stack(Ui.Raw(d.Title, "body"), Ui.Raw(DeviceUi.Status(d), "muted", new Thickness(0, 2, 0, 0)));
            t.VerticalAlignment = VerticalAlignment.Center;
            t.Margin = new Thickness(12, 0, 0, 0);
            Grid.SetColumn(t, 1); g.Children.Add(t);
            var chev = Ui.Icon(Ic.ChevronRight, 14, "FaintBrush");
            Grid.SetColumn(chev, 2); g.Children.Add(chev);
            var b = new Button { Content = g, HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(6, 0) };
            b.Classes.Add("flat");
            b.Click += (_, _) => MainWindow.Current?.Navigate("device", d.Id);
            rows.Add(b);
        }
        Add(Ui.Group(rows));
    }
}

public sealed class DeviceDetailPage : PageBase
{
    readonly string _id;

    public DeviceDetailPage(string id) : base("DEVICE HUB", DeviceScan.Last.FirstOrDefault(d => d.Id == id)?.Title ?? "Device", "")
    {
        _id = id;
        Start();
    }

    protected override void Build()
    {
        var d = DeviceScan.Last.FirstOrDefault(x => x.Id == _id);
        if (d is null) { Add(Ui.Text("This device is no longer connected.", "muted")); return; }

        var hero = new Grid { ColumnDefinitions = new ColumnDefinitions("380,*") };
        hero.Children.Add(DeviceUi.Picture(d, 260));
        var info = Ui.Stack(Ui.Raw(DeviceUi.Status(d), "muted"));
        if (d.Known is { } k) info.Children.Add(Ui.Raw(L.F("Identified as {0}", k.FullName), "body", new Thickness(0, 8, 0, 0)));
        if (d.Battery is { } b) info.Children.Add(Ui.Stack(Ui.Raw($"{b}%", "title", new Thickness(0, 18, 0, 6)), new ProgressBar { Minimum = 0, Maximum = 100, Value = b, Width = 280, HorizontalAlignment = HorizontalAlignment.Left }));
        info.VerticalAlignment = VerticalAlignment.Center;
        info.Margin = new Thickness(36, 0, 0, 0);
        Grid.SetColumn(info, 1);
        hero.Children.Add(info);
        Add(hero);

        Add(Ui.Section("PICTURE"));
        var hasCustom = Settings.Current.DeviceImages.ContainsKey(d.ModelKey);
        var actions = Ui.Row(Ui.Ghost("Choose image…", async () => await Choose(d), Ic.ImagePlus));
        if (hasCustom) actions.Children.Add(Ui.Ghost("Use ELARA's illustration", () => { Settings.Current.DeviceImages.Remove(d.ModelKey); Settings.Current.Save(); Rebuild(); }).Also(x => x.Margin = new Thickness(10, 0, 0, 0)));
        Add(Ui.Group(Ui.Setting(hasCustom ? "Your own image" : "ELARA's illustration",
            hasCustom ? "Your own image. It applies to every device of this model." : "ELARA's illustration for this kind of device. Use a PNG with a transparent background for your own.", actions, Ic.Image)));

        if (d.Category is DeviceCategory.Mouse or DeviceCategory.Keyboard)
        {
            Add(Ui.Section("SETTINGS"));
            Add(Ui.Group(Ui.Setting(d.Category == DeviceCategory.Mouse ? "Pointer speed and scrolling" : "Key repeat", "Shared by all devices of this kind.", Ui.Ghost("Open Device Settings", () => MainWindow.Current?.Navigate("devicesettings")), Ic.Sliders),
                Ui.Setting("Buttons, DPI and lighting", "Gaming mice and keyboards are configured by Piper (libratbag) on Linux.", Ui.Ghost("Open Integrations", () => MainWindow.Current?.Navigate("settings-integrations")), Ic.Puzzle)));
        }

        Add(Ui.Section("TECHNICAL"));
        var rows = new List<Control>
        {
            Ui.Setting("Name reported by the device", d.Name, null),
            Ui.Setting("Detected through", d.Source, null),
        };
        if (d.Vendor.Length > 0) rows.Add(Ui.Setting("Manufacturer", d.Vendor, null));
        if (d.Vid is not null) rows.Add(Ui.Setting("USB ID", $"{d.Vid}:{d.Pid}", null));
        if (d.Mac is not null) rows.Add(Ui.Setting("Bluetooth address", d.Mac, null));
        if (d.Interfaces.Count > 0) rows.Add(Ui.Setting("USB interfaces (class/subclass/protocol)", string.Join(", ", d.Interfaces), null));
        Add(Ui.Group(rows));
    }

    async Task Choose(Device d)
    {
        if (MainWindow.Current?.StorageProvider is not { } sp) return;
        var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions { Title = L.T("Choose image…"), FileTypeFilter = [new FilePickerFileType(L.T("Images")) { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp"] }] });
        if (files.FirstOrDefault()?.TryGetLocalPath() is not { } p) return;
        if (!RemoteImages.IsImage(p)) { MainWindow.Current?.Toast(L.T("That file is not an image ELARA can read.")); return; }
        var dest = Path.Combine(Paths.Dir(Path.Combine(Paths.Data, "device-images")), d.ModelKey.Replace(':', '-').Replace('/', '-') + Path.GetExtension(p));
        File.Copy(p, dest, true);
        Settings.Current.DeviceImages[d.ModelKey] = dest;
        Settings.Current.Save();
        Rebuild();
    }
}

public sealed class BatteryPage : PageBase
{
    public BatteryPage() : base("DEVICE HUB", "Battery", "Your computer's battery and the wireless devices that report theirs.") => Start();

    protected override void Build()
    {
        var lap = DeviceScan.Laptop();
        if (lap is not null)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            g.Children.Add(Ui.Stack(Ui.Text("THIS COMPUTER", "label"), Ui.Raw($"{lap.Percent}%", "title", new Thickness(0, 8, 0, 4)),
                Ui.Raw(L.T(lap.State) + (lap.TimeLeft is { } t ? " · " + t : ""), "muted"),
                new ProgressBar { Minimum = 0, Maximum = 100, Value = lap.Percent, Width = 420, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 16, 0, 0) }));
            if (lap.Health is { } h)
            {
                var hs = Ui.Stack(Ui.Text("HEALTH", "label"), Ui.Raw($"{h:0}%", "h2", new Thickness(0, 8, 0, 0)), Ui.Text("Capacity compared with new.", "small"));
                Grid.SetColumn(hs, 1); g.Children.Add(hs);
            }
            Add(Ui.Surface(g));
        }
        else Add(Ui.Notice(Ic.Info, L.T("This computer has no battery, or Linux does not report it."), "InfoBrush"));

        var power = Sh.Has("powerprofilesctl") ? Sh.Run("powerprofilesctl", "get").Out : "";
        if (power.Length > 0)
        {
            Add(Ui.Section("POWER MODE"));
            var modes = new[] { "power-saver", "balanced", "performance" };
            var available = Sh.Run("powerprofilesctl", "list").Out;
            var labels = modes.Where(m => available.Contains(m)).ToArray();
            Add(Ui.Group(Ui.Setting("Power mode", "Uses power-profiles-daemon, like the system menu.",
                G.Segments(labels.Select(m => m switch { "power-saver" => "Power saver", "balanced" => "Balanced", _ => "Performance" }).ToArray(), Array.IndexOf(labels, power),
                    i => { if (Sh.Run("powerprofilesctl", "set", labels[i]).Code != 0) MainWindow.Current?.Toast(L.T("The desktop refused the change.")); }), Ic.Power)));
        }

        Add(Ui.Section("WIRELESS DEVICES"));
        var devs = DeviceScan.Last.Where(d => d.Battery is not null).ToList();
        if (devs.Count == 0) { Add(Ui.Text("No connected device reports its battery. Many Bluetooth and Logitech devices do; 2.4 GHz receivers from other brands often don't.", "muted")); return; }
        Add(Ui.Group(devs.Select(d => (Control)Ui.Setting(d.Title, DeviceUi.Status(d),
            new ProgressBar { Minimum = 0, Maximum = 100, Value = d.Battery!.Value, Width = 160 }))));
    }
}

public sealed class DeviceSettingsPage : PageBase
{
    public DeviceSettingsPage() : base("DEVICE HUB", "Device Settings", "Mouse, touchpad and keyboard settings that apply to every device of each kind.") => Start();

    protected override void Build()
    {
        const string M = "org.gnome.desktop.peripherals.mouse", T = "org.gnome.desktop.peripherals.touchpad", K = "org.gnome.desktop.peripherals.keyboard";
        if (DesktopEnv.Kind != Shell.Gnome) Add(G.NotOn(L.T("Device Settings")));
        var speed = DesktopEnv.GetDouble(M, "speed");
        var accel = DesktopEnv.GetString(M, "accel-profile");
        Add(Ui.Section("MOUSE"));
        Add(Ui.Group(
            Ui.Setting("Pointer speed", null, speed is null ? G.Unavailable() : G.Slider(-1, 1, speed.Value, 0.05, v => DesktopEnv.SetDouble(M, "speed", v)), Ic.Mouse),
            Ui.Setting("Acceleration", "Flat moves the pointer exactly as far as the mouse. Gamers usually prefer it.",
                accel is null ? G.Unavailable() : G.Segments(["Default", "Flat", "Adaptive"], accel switch { "flat" => 1, "adaptive" => 2, _ => 0 }, i => DesktopEnv.SetString(M, "accel-profile", i switch { 1 => "flat", 2 => "adaptive", _ => "default" })), Ic.Sliders),
            G.Switch("Natural scrolling", "Content moves with your fingers.", M, "natural-scroll", Ic.Mouse),
            G.Switch("Left-handed", "Swap the primary and secondary buttons.", M, "left-handed", Ic.Mouse)));
        Add(Ui.Section("TOUCHPAD"));
        Add(Ui.Group(
            G.Switch("Tap to click", null, T, "tap-to-click", Ic.Mouse),
            G.Switch("Natural scrolling", null, T, "natural-scroll", Ic.Mouse),
            G.Switch("Disable while typing", null, T, "disable-while-typing", Ic.Keyboard)));
        var delay = DesktopEnv.GetDouble(K, "delay");
        Add(Ui.Section("KEYBOARD"));
        Add(Ui.Group(
            G.Switch("Key repeat", "Holding a key types it again.", K, "repeat", Ic.Keyboard),
            Ui.Setting("Repeat delay", delay is null ? null : L.F("{0} ms", delay), delay is null ? G.Unavailable() : G.Slider(150, 900, delay.Value, 25, v => { DesktopEnv.Set($"gsettings|{K}|delay", $"uint32 {(int)v}"); Rebuild(); }), Ic.Clock)));
    }
}
