using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Elara.Core;
using Elara.DeviceHub;
using Elara.UI;
using Microsoft.Win32;

namespace Elara.Pages;

static class DeviceUi
{
    /// <summary>The device picture: user image, real photo of the model, or a neutral icon plate.</summary>
    public static FrameworkElement Stage(DeviceInfo d, double height, double radius = 22, bool compact = false) => DeviceArt.Visual(d, height, radius, compact);

    /// <summary>"Sony DualSense" when the model is known exactly, otherwise the name Windows reports.</summary>
    public static string Title(DeviceInfo d) => d.Known?.FullName ?? d.Name;

    public static (string Label, string Brush) State(BatteryReading? b, bool connected = true)
    {
        if (!connected) return ("Disconnected", "FaintBrush");
        if (b is null) return ("Unknown", "FaintBrush");
        if (b.Level == "Wired") return ("Connected", "SoftBrush");
        if (b.Percent is int p)
        {
            if (b.Charging == true) return p >= 100 ? ("Fully charged", "GoodBrush") : ("Charging", "GoodBrush");
            if (p <= 20) return ("Low battery", "BadBrush");
            return ("On battery", "SoftBrush");
        }
        return b.Level switch
        {
            "Full" => ("Fully charged", "GoodBrush"),
            "Low" or "Empty" => ("Low battery", "BadBrush"),
            null => ("Unknown", "FaintBrush"),
            _ => ("On battery", "SoftBrush"),
        };
    }

    public static BatteryRing Ring(BatteryReading? b, double size, double thickness, bool connected = true)
    {
        var (_, brush) = State(b, connected);
        var ring = new BatteryRing { Width = size, Height = size, Thickness = thickness, Fill = Ui.Brush(brush == "SoftBrush" ? "TextBrush" : brush) };
        var level = b?.Percent is int p ? p / 100.0
                  : b?.Level switch { "Full" => 1.0, "Medium" => 0.6, "Low" => 0.25, "Empty" => 0.05, _ => 0.0 };
        ring.Indeterminate = b is null || (b.Percent is null && b.Level is null or "Wired");
        ring.Loaded += (_, _) => ring.AnimateTo(level);
        return ring;
    }

    public static void OpenSettings(string uri)
    {
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Warn($"could not open {uri}: {ex.Message}"); }
    }
}

public sealed class MyDevicesPage : PageBase
{
    static string _filter = "All";
    static readonly (string Label, Func<DeviceInfo, bool> Match)[] Filters =
    [
        ("All", _ => true),
        ("Headsets", d => d.Category == DeviceCategory.Headset),
        ("Mice", d => d.Category == DeviceCategory.Mouse),
        ("Keyboards", d => d.Category == DeviceCategory.Keyboard),
        ("Controllers", d => d.Category == DeviceCategory.Controller),
        ("Microphones", d => d.Category == DeviceCategory.Microphone),
        ("Receivers", d => d.Category == DeviceCategory.Receiver),
        ("Bluetooth", d => d.Connection is ConnectionType.Bluetooth or ConnectionType.BluetoothLE || d.Category == DeviceCategory.BluetoothAdapter),
        ("Other", d => d.Category is DeviceCategory.Audio or DeviceCategory.Camera or DeviceCategory.UsbDevice),
    ];

    public MyDevicesPage() : base("DEVICE HUB", "My Devices", "Every peripheral Windows can see, identified by its own name. Select one for everything ELARA knows about it.") => Build();

    protected override void OnShown() => DeviceService.Changed += Rebuild;
    protected override void OnHidden() => DeviceService.Changed -= Rebuild;

    protected override void Build()
    {
        var all = DeviceService.Devices.Where(d => d.Category != DeviceCategory.Other).ToList();

        var bar = new Grid { Margin = new Thickness(0, 0, 0, 30) };
        bar.ColumnDefinitions.Add(new ColumnDefinition());
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var chips = new WrapPanel();
        var group = Guid.NewGuid().ToString("N");
        foreach (var f in Filters)
        {
            var count = all.Count(f.Match);
            if (count == 0 && f.Label != "All") continue;
            var r = new RadioButton { Content = $"{f.Label}  {count}", Style = Ui.Res<Style>("Chip"), GroupName = group, IsChecked = _filter == f.Label, Margin = new Thickness(0, 0, 4, 6) };
            var label = f.Label;
            r.Click += (_, _) => { _filter = label; Rebuild(); };
            chips.Children.Add(r);
        }
        bar.Children.Add(chips);
        var scan = new Button { Content = DeviceService.Scanning ? "Scanning…" : $"Scanned {DeviceService.LastScan:HH:mm}  ·  Scan again", Style = Ui.Res<Style>("LinkButton"), VerticalAlignment = VerticalAlignment.Center };
        scan.Click += (_, _) => _ = DeviceService.ScanAsync();
        Grid.SetColumn(scan, 1);
        bar.Children.Add(scan);
        Add(bar);

        var match = Filters.FirstOrDefault(f => f.Label == _filter).Match ?? (_ => true);
        var list = all.Where(match).ToList();
        if (list.Count == 0)
        {
            Add(Blocks.Empty("\uE772", DeviceService.LastScan is null ? "Looking for devices" : "Nothing here",
                DeviceService.LastScan is null ? "This takes a second." : "Plug something in. ELARA notices it on its own."));
            return;
        }

        // the devices that say the most (a real photo, a battery) lead; everything else sits in one quiet list
        var featured = list.OrderByDescending(d => (d.Battery is not null ? 2 : 0) + (d.Known is not null ? 1 : 0))
                           .Where(d => d.Battery is not null || d.Known is not null).Take(2).ToList();
        if (featured.Count > 0)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 28) };
            for (int i = 0; i < 2; i++) row.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < featured.Count; i++)
            {
                var f = Feature(featured[i]);
                f.Margin = new Thickness(i == 0 ? 0 : 10, 0, i == 0 ? 10 : 0, 0);
                Grid.SetColumn(f, i);
                if (featured.Count == 1) Grid.SetColumnSpan(f, 2);
                row.Children.Add(f);
            }
            Add(row);
        }
        var rest = list.Except(featured).ToList();
        if (rest.Count > 0)
        {
            if (featured.Count > 0) Section("EVERYTHING ELSE");
            var listBody = new StackPanel();
            for (int i = 0; i < rest.Count; i++) listBody.Children.Add(Line(rest[i], i < rest.Count - 1));
            Add(new Border { Style = Ui.Res<Style>("Group"), Child = listBody });
        }
    }

    static Border Feature(DeviceInfo d)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(DeviceUi.Stage(d, 200, 20));

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(26, 0, 8, 0) };
        info.Children.Add(Ui.Text(string.Join(" · ", new[] { d.Vendor, d.CategoryLabel }.Where(s => s.Length > 0)).ToUpperInvariant(), "Label"));
        var name = Ui.Text(DeviceUi.Title(d), "H1", new Thickness(0, 8, 0, 0));
        name.MaxHeight = 56;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        info.Children.Add(name);
        info.Children.Add(Ui.Row(Ui.Dot(d.StatusLabel == "Connected" ? "GoodBrush" : "WarnBrush", 6), Ui.Text($"{d.StatusLabel} · {d.ConnectionLabel}", "Muted", new Thickness(8, 0, 0, 0))).Spaced(new Thickness(0, 10, 0, 0)));
        if (d.Battery is not null)
        {
            var (state, brush) = DeviceUi.State(d.Battery);
            info.Children.Add(Ui.Row(DeviceUi.Ring(d.Battery, 30, 3.5), Ui.Stack(Ui.Text(d.BatteryLabel, "H2"), Ui.Text(state, "Muted").Tint(brush)).Spaced(new Thickness(12, 0, 0, 0))).Spaced(new Thickness(0, 18, 0, 0)));
        }
        Grid.SetColumn(info, 1);
        g.Children.Add(info);

        var card = new Border { Style = Ui.Res<Style>("Surface"), Padding = new Thickness(14), Child = g };
        Motion.Lift(card, 4);
        Blocks.OnClick(card, () => MainWindow.Current?.Navigate("device", d.Key));
        return card;
    }

    static Grid Line(DeviceInfo d, bool divider)
    {
        var g = new Grid { Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var hover = new Border { CornerRadius = new CornerRadius(14), Background = Ui.Brush("HoverBrush"), Opacity = 0, Margin = new Thickness(-10, 2, -10, 2) };
        Grid.SetColumnSpan(hover, 4);
        g.Children.Add(hover);

        var pic = DeviceUi.Stage(d, 46, 13, compact: true);
        pic.Width = 46;
        pic.HorizontalAlignment = HorizontalAlignment.Left;
        pic.Margin = new Thickness(0, 12, 0, 12);
        g.Children.Add(pic);

        var name = Ui.Text(DeviceUi.Title(d), "Body");
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.TextWrapping = TextWrapping.NoWrap;
        var info = Ui.Stack(name, Ui.Text(string.Join(" · ", new[] { d.Vendor, d.CategoryLabel, d.ConnectionLabel }.Where(s => s.Length > 0)), "Muted", new Thickness(0, 2, 0, 0)));
        info.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(info, 1);
        g.Children.Add(info);

        if (d.Battery is not null)
        {
            var bat = Ui.Row(Ui.Text(d.BatteryLabel, "Body", new Thickness(0, 0, 10, 0)), DeviceUi.Ring(d.Battery, 20, 3));
            bat.VerticalAlignment = VerticalAlignment.Center;
            bat.Margin = new Thickness(16, 0, 16, 0);
            Grid.SetColumn(bat, 2);
            g.Children.Add(bat);
        }
        var chevron = Ui.Icon("\uE76C", 11, "FaintBrush");
        Grid.SetColumn(chevron, 3);
        g.Children.Add(chevron);

        if (divider)
        {
            var line = new Border { Height = 1, Background = Ui.Brush("LineBrush"), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(64, 0, 0, 0) };
            Grid.SetColumnSpan(line, 4);
            g.Children.Add(line);
        }
        g.MouseEnter += (_, _) => Motion.Animate(hover, UIElement.OpacityProperty, 1, 140);
        g.MouseLeave += (_, _) => Motion.Animate(hover, UIElement.OpacityProperty, 0, 200);
        Blocks.OnClick(g, () => MainWindow.Current?.Navigate("device", d.Key));
        return g;
    }
}

public sealed class DeviceDetailPage : PageBase
{
    readonly string _key;

    public DeviceDetailPage(string key) : base("DEVICE HUB", Find(key)?.Name ?? "Device", "") { _key = key; Build(); }

    static DeviceInfo? Find(string key) => DeviceService.Devices.FirstOrDefault(d => d.Key == key);

    protected override void OnShown() => DeviceService.Changed += Rebuild;
    protected override void OnHidden() => DeviceService.Changed -= Rebuild;

    protected override void Build()
    {
        var d = Find(_key);
        var back = new Button { Content = "\u2190  My Devices", Style = Ui.Res<Style>("LinkButton"), Margin = new Thickness(0, -20, 0, 24), HorizontalAlignment = HorizontalAlignment.Left };
        back.Click += (_, _) => MainWindow.Current?.Navigate("mydevices");
        Add(back);

        if (d is null)
        {
            Add(Blocks.Empty("\uE7BA", "This device is not connected", "It was unplugged or turned off. ELARA shows it again as soon as Windows sees it."));
            return;
        }

        // hero: picture on a stage, identity and battery beside it
        var hero = new Grid();
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5, GridUnitType.Star) });
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Star) });
        hero.Children.Add(DeviceUi.Stage(d, 330, 28));

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(36, 0, 0, 0) };
        info.Children.Add(Ui.Text(string.Join(" · ", new[] { d.Vendor, d.CategoryLabel }.Where(s => s.Length > 0)).ToUpperInvariant(), "Label"));
        if (d.Known is { } known)
            info.Children.Add(Ui.Row(Ui.Icon("\uE73E", 12, "GoodBrush"), Ui.Text($"Identified as {known.FullName}", "Body", new Thickness(8, 0, 0, 0))).Spaced(new Thickness(0, 10, 0, 0)));
        info.Children.Add(Ui.Text(d.IdLabel.Length > 0 ? d.IdLabel : d.ConnectionLabel, "Muted", new Thickness(0, 8, 0, 0)));
        var status = Ui.Row(Ui.Dot(d.StatusLabel == "Connected" ? "GoodBrush" : "WarnBrush", 8), Ui.Text($"{d.StatusLabel} · {d.ConnectionLabel}", "Body", new Thickness(10, 0, 0, 0)));
        status.Margin = new Thickness(0, 18, 0, 26);
        info.Children.Add(status);

        var (state, stateBrush) = DeviceUi.State(d.Battery);
        var ringBox = new Grid { Width = 128, Height = 128, HorizontalAlignment = HorizontalAlignment.Left };
        ringBox.Children.Add(DeviceUi.Ring(d.Battery, 128, 6));
        var center = Ui.Stack(Ui.Text(d.Battery?.Label ?? "—", "Value"));
        ((TextBlock)center.Children[0]).HorizontalAlignment = HorizontalAlignment.Center;
        center.VerticalAlignment = VerticalAlignment.Center;
        ringBox.Children.Add(center);
        var batteryBlock = Ui.Row(ringBox, Ui.Stack(
            Ui.Text("BATTERY", "Label"),
            Ui.Text(state, "H1", new Thickness(0, 6, 0, 0)).Tint(stateBrush),
            Ui.Text(d.Battery is null ? "Not reported to Windows" : $"{d.Battery.Source} · {d.Battery.Time:HH:mm}", "Muted", new Thickness(0, 4, 0, 0))).Spaced(new Thickness(24, 0, 0, 0)));
        ((FrameworkElement)batteryBlock.Children[1]).VerticalAlignment = VerticalAlignment.Center;
        info.Children.Add(batteryBlock);
        Grid.SetColumn(info, 1);
        hero.Children.Add(info);
        Add(hero);

        Add(Blocks.Divider(36, 8));

        // Windows settings for this kind of device, and the profile that remembers them
        var adapters = Adapters.For(d).ToList();
        if (adapters.Count > 0)
        {
            Section("WINDOWS SETTINGS");
            foreach (var a in adapters)
                foreach (var st in a.Settings)
                {
                    FrameworkElement control;
                    int now = a.Read(st.Id);
                    if (st.Choices is { } ch)
                        control = Ui.Segments(ch, Math.Clamp(now - st.Min, 0, ch.Length - 1), i => a.Write(st.Id, st.Min + i));
                    else
                    {
                        var value = Ui.Text(now.ToString(), "Body", new Thickness(14, 0, 0, 0));
                        value.Width = 30;
                        var slider = new Slider { Minimum = st.Min, Maximum = st.Max, Value = now, Width = 220, IsSnapToTickEnabled = true, TickFrequency = 1, VerticalAlignment = VerticalAlignment.Center, Style = Ui.Res<Style>("ThinSlider") };
                        slider.ValueChanged += (_, e) => { a.Write(st.Id, (int)e.NewValue); value.Text = ((int)e.NewValue).ToString(); };
                        control = Ui.Row(slider, value);
                    }
                    Add(Ui.Setting(st.Name, st.Description, control));
                }
            var profile = DeviceProfiles.For(d.Key);
            Add(Ui.Setting("Device profile",
                profile is null ? "Save these settings for this device. ELARA applies them every time it connects."
                                : string.Format(Loc.T("Saved with {0} settings."), profile.Values.Count),
                Ui.Row(
                    Ui.Ghost(profile is null ? "Save profile" : "Update profile", () => { DeviceProfiles.SaveCurrent(d); Rebuild(); }),
                    profile is null ? new Border() : Ui.Ghost("Remove", () => { DeviceProfiles.Delete(d.Key); Rebuild(); }).Spaced(new Thickness(8, 0, 0, 0)))));
            if (profile is not null)
                Add(Ui.Setting("Apply when connected", "", Ui.Switch(profile.AutoApply, v => { profile.AutoApply = v; AppSettings.Current.Save(); })));
        }

        var events = AppSettings.Current.ConnectionHistory.Where(e => e.Key == d.Key).Take(6).ToList();
        if (events.Count > 0)
        {
            Section("RECENT CONNECTIONS");
            for (int i = 0; i < events.Count; i++)
                Add(Ui.Setting(Loc.T(events[i].Connected ? "Connected" : "Disconnected"), "", Ui.Text(events[i].Time.ToString("g"), "Muted"), divider: i < events.Count - 1));
        }

        // companion software or the basic-hub notice
        var sw = d.Software;
        bool light = sw is not null && AppSettings.Current.LightweightVendors.Contains(sw.Vendor);
        if (sw is not null && !light)
        {
            Section("COMPANION APP");
            Add(Ui.Text($"Recognized as {sw.Vendor}. {sw.App} is the official app for advanced settings like DPI, lighting, macros or EQ on supported models.", "Body"));
            var get = Ui.Primary($"Get {sw.App}", async () =>
            {
                if (MainWindow.Current is { } w && await w.ConfirmAsync($"Open {sw.Vendor}'s download page?",
                        $"Your browser opens {new Uri(sw.Url).Host}. ELARA does not download or install anything itself.", "Open page"))
                    DeviceUi.OpenSettings(sw.Url);
            });
            var keep = Ui.Ghost("Keep using ELARA only", () =>
            {
                AppSettings.Current.LightweightVendors.Add(sw.Vendor);
                AppSettings.Current.Save();
                Rebuild();
            });
            Add(Ui.Row(get, keep.Spaced(new Thickness(10, 0, 0, 0))).Spaced(new Thickness(0, 16, 0, 0)));
        }
        else
        {
            bool basic = d.Battery is null;
            Section(basic ? "BASIC HUB" : "LIGHTWEIGHT MODE");
            var note = light
                ? $"You chose to manage this {sw!.Vendor} device with ELARA only. Settings that need {sw.App} are not available here."
                : basic
                    ? "This device doesn't report battery, DPI or lighting to Windows, and no official companion app is known for it. ELARA shows what Windows knows and the controls Windows offers."
                    : "No official companion app is known for this device. Battery comes straight from Windows.";
            var warn = Ui.Row(Ui.Icon("\uE946", 15, "WarnBrush"), Ui.Text(note, "Body", new Thickness(12, 0, 0, 0)));
            ((TextBlock)warn.Children[1]).MaxWidth = 760;
            Add(warn);
            if (light)
            {
                var undo = new Button { Content = $"Show {sw!.App} again", Style = Ui.Res<Style>("LinkButton"), Margin = new Thickness(27, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
                undo.Click += (_, _) => { AppSettings.Current.LightweightVendors.Remove(sw.Vendor); AppSettings.Current.Save(); Rebuild(); };
                Add(undo);
            }
        }

        // real controls Windows offers for this kind of device
        Section("WINDOWS CONTROLS");
        var shortcuts = new List<(string, string, string)>();
        if (d.Category is DeviceCategory.Headset or DeviceCategory.Audio or DeviceCategory.Microphone || d.Capabilities.Contains("Audio output") || d.Capabilities.Contains("Microphone"))
        {
            shortcuts.Add(("Volume and output", "Pick this device for sound and set its volume.", "ms-settings:sound"));
            if (d.Capabilities.Contains("Microphone") || d.Category == DeviceCategory.Microphone)
                shortcuts.Add(("Microphone", "Input level and default microphone.", "ms-settings:sound"));
        }
        if (d.Category == DeviceCategory.Mouse) shortcuts.Add(("Pointer speed and buttons", "Primary button, scrolling and pointer speed.", "ms-settings:mousetouchpad"));
        if (d.Category == DeviceCategory.Keyboard) shortcuts.Add(("Typing and layout", "Repeat rate, layouts and shortcuts.", "ms-settings:typing"));
        if (d.Category == DeviceCategory.Controller) shortcuts.Add(("Game controller test", "Buttons and axes, calibrated by Windows.", "joy.cpl"));
        if (d.Category == DeviceCategory.Camera) shortcuts.Add(("Camera", "Brightness, contrast and default camera.", "ms-settings:camera"));
        if (d.Connection is ConnectionType.Bluetooth or ConnectionType.BluetoothLE) shortcuts.Add(("Bluetooth", "Pair, rename or remove this device.", "ms-settings:bluetooth"));
        shortcuts.Add(("All devices", "Windows' own device list.", "ms-settings:connecteddevices"));
        for (int i = 0; i < shortcuts.Count; i++)
        {
            var (t, desc, uri) = shortcuts[i];
            var open = new Button { Content = "Open  \u2197", Style = Ui.Res<Style>("LinkButton") };
            open.Click += (_, _) => DeviceUi.OpenSettings(uri);
            Add(Ui.Setting(t, desc, open, divider: i < shortcuts.Count - 1));
        }

        var vendorOnly = d.Category switch
        {
            DeviceCategory.Mouse => new[] { "DPI", "Polling rate", "Button mapping", "Macros", "Onboard profiles" },
            DeviceCategory.Keyboard => new[] { "Lighting", "Key remapping", "Macros", "Onboard profiles" },
            DeviceCategory.Headset => new[] { "Equalizer", "Sidetone", "Audio profiles", "Charging state" },
            DeviceCategory.Controller => new[] { "Deadzones", "Trigger response", "Button profiles" },
            _ => [],
        };
        if (vendorOnly.Length > 0)
        {
            Section("NOT AVAILABLE WITHOUT A VENDOR PROTOCOL");
            var chips = new WrapPanel();
            foreach (var f in vendorOnly) chips.Children.Add(Ui.Pill(f, "FaintBrush", "#0FFFFFFF").Spaced(new Thickness(0, 0, 8, 8)));
            Add(chips);
            Add(Ui.Text("These settings live inside the device's firmware. ELARA only talks to devices through documented protocols and never sends unknown commands, so they stay off until an adapter exists for this model.", "Muted", new Thickness(0, 6, 0, 0)));
        }

        Section("PICTURE");
        var kind = DeviceArt.Kind(d);
        string current = kind == ArtKind.Custom
            ? "Your own image. It applies to every device of this model."
            : "ELARA's illustration for this kind of device. Use a PNG with a transparent background for your own.";
        var choose = Ui.Ghost("Choose image…", () =>
        {
            var dlg = new OpenFileDialog { Title = $"Picture for {d.Name}", Filter = "Images|*.png;*.jpg;*.jpeg;*.webp|Transparent PNG|*.png" };
            if (dlg.ShowDialog() != true) return;
            DeviceArt.SetCustom(d, dlg.FileName);
            Rebuild();
        });
        var fromLink = Ui.Ghost("Image from a link…", () => AskLink(d));
        var pictureRow = Ui.Row(choose, fromLink.Spaced(new Thickness(10, 0, 0, 0)));
        if (kind == ArtKind.Custom)
            pictureRow.Children.Add(new Button { Content = "Use ELARA's illustration", Style = Ui.Res<Style>("LinkButton"), Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }
                .Tap(() => { DeviceArt.Reset(d); Rebuild(); }));
        Add(Ui.Setting("Device picture", current, null, divider: false));
        Add(pictureRow.Spaced(new Thickness(0, 4, 0, 0)));

        Section("TECHNICAL");
        void Fact(string label, string value, bool last = false) { if (value.Length > 0) Add(Ui.Setting(label, value, null, divider: !last)); }
        Fact("Identity", d.IdLabel);
        Fact("Interfaces", string.Join(", ", d.Interfaces.Distinct()));
        Fact("Capabilities", d.CapabilityLabel);
        Fact("Adapter", light || sw is null ? "Generic (Windows only)" : $"Generic · {sw.App} available");
        var copy = new Button { Content = "Copy", Style = Ui.Res<Style>("LinkButton"), IsEnabled = d.InstanceId.Length > 0 };
        copy.Click += (_, _) => { Clipboard.SetText(d.InstanceId); Notifications.Post("Device Hub", "Copied", "Instance id is on the clipboard"); };
        Add(Ui.Setting("Instance id", d.InstanceId, copy, divider: false));
    }

    void AskLink(DeviceInfo d)
    {
        var w = MainWindow.Current;
        if (w is null) return;
        var box = new TextBox { Style = Ui.Res<Style>("Field"), Width = 460, Margin = new Thickness(0, 18, 0, 0) };
        var status = Ui.Text("", "Muted", new Thickness(2, 10, 0, 0));
        Button? ok = null;
        ok = Ui.Primary("Use this image", async () =>
        {
            ok!.IsEnabled = false;
            status.Text = "Downloading…";
            try { await DeviceArt.SetFromLinkAsync(d, box.Text); w.CloseOverlay(); Rebuild(); }
            catch (Exception ex) { status.Text = ex.Message; ok.IsEnabled = true; }
        });
        var cancel = Ui.Ghost("Cancel", w.CloseOverlay);
        var body = Ui.Stack(
            Ui.Text("Image from a link", "H1"),
            Ui.Text("Paste the address of a product picture, for example from the maker's page (right-click the picture, Copy image address). ELARA downloads it once and keeps it on this PC.", "Muted", new Thickness(0, 8, 0, 0)),
            box, status,
            Ui.Row(cancel, ok.Spaced(new Thickness(10, 0, 0, 0))).Spaced(new Thickness(0, 22, 0, 0)));
        ((FrameworkElement)body.Children[^1]).HorizontalAlignment = HorizontalAlignment.Right;
        body.MaxWidth = 520;
        w.ShowOverlay(new Border { Style = Ui.Res<Style>("Surface"), Padding = new Thickness(30, 26, 30, 24), Child = body });
        box.Focus();
    }
}

public sealed class BatteryPage : PageBase
{
    public BatteryPage() : base("DEVICE HUB", "Battery", "Every battery in one place. When a device doesn't report it, ELARA says so instead of guessing.") => Build();

    protected override void OnShown() => DeviceService.Changed += Rebuild;
    protected override void OnHidden() => DeviceService.Changed -= Rebuild;

    protected override void Build()
    {
        var present = DeviceService.Devices.Where(d => d.Battery is not null).ToList();
        var presentKeys = present.Select(d => d.Key).ToHashSet();
        var gone = BatteryMonitor.LastKnown.Where(kv => !presentKeys.Contains(kv.Key)).Select(kv => kv.Value).ToList();
        var sys = BatteryMonitor.SystemBattery();

        var wrap = new WrapPanel { Margin = new Thickness(0, 0, -40, 0) };
        if (sys is not null) wrap.Children.Add(Gauge("This PC", "Windows power status", sys, true, null));
        foreach (var d in present) wrap.Children.Add(Gauge(d.Name, d.ConnectionLabel, d.Battery!, true, d.Key));
        foreach (var (d, r) in gone) wrap.Children.Add(Gauge(d.Name, "Last seen " + r.Time.ToString("HH:mm"), r, false, null));
        if (wrap.Children.Count == 0)
            Add(Blocks.Empty("\uE83F", "No batteries to show", "None of the connected devices report battery to Windows right now."));
        else Add(wrap);

        var silent = DeviceService.Devices.Where(d => d.Battery is null && d.Category is DeviceCategory.Headset or DeviceCategory.Mouse or DeviceCategory.Keyboard or DeviceCategory.Controller).ToList();
        if (silent.Count > 0)
        {
            Section("WITHOUT BATTERY DATA");
            for (int i = 0; i < silent.Count; i++)
            {
                var why = silent[i].Connection switch
                {
                    ConnectionType.Wireless24 => "2.4 GHz receivers use vendor protocols.",
                    ConnectionType.Usb => "Wired, or the device keeps battery to its own software.",
                    ConnectionType.Bluetooth or ConnectionType.BluetoothLE => "The device doesn't report battery to Windows.",
                    _ => "Not exposed to Windows.",
                };
                Add(Ui.Setting(silent[i].Name, why, null, divider: i < silent.Count - 1));
            }
        }

        Section("ALERTS");
        Add(Ui.Setting("Battery notifications", "Notify once when a device drops below a threshold.",
            Ui.Switch(AppSettings.Current.BatteryNotifications, v => { AppSettings.Current.BatteryNotifications = v; AppSettings.Current.Save(); })));
        var row = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
        foreach (var t in new[] { 50, 30, 20, 10 })
        {
            var on = AppSettings.Current.BatteryThresholds.Contains(t);
            var chip = new System.Windows.Controls.Primitives.ToggleButton { IsChecked = on, Margin = new Thickness(0, 0, 8, 0), Cursor = System.Windows.Input.Cursors.Hand };
            chip.Template = ChipTemplate();
            chip.Content = $"{t}%";
            chip.Click += (_, _) =>
            {
                var list = AppSettings.Current.BatteryThresholds;
                if (chip.IsChecked == true && !list.Contains(t)) list.Add(t);
                if (chip.IsChecked != true) list.Remove(t);
                AppSettings.Current.Save();
            };
            row.Children.Add(chip);
        }
        Add(row);
    }

    internal static ControlTemplate ChipTemplate()
    {
        var t = new ControlTemplate(typeof(System.Windows.Controls.Primitives.ToggleButton));
        var b = new FrameworkElementFactory(typeof(Border), "b");
        b.SetValue(Border.CornerRadiusProperty, new CornerRadius(16));
        b.SetValue(Border.PaddingProperty, new Thickness(16, 7, 16, 7));
        b.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(18, 255, 255, 255)));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        b.AppendChild(cp);
        t.VisualTree = b;
        var on = new Trigger { Property = System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, Value = true };
        on.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(244, 244, 245)), "b"));
        on.Setters.Add(new Setter(Control.ForegroundProperty, new SolidColorBrush(Color.FromRgb(10, 10, 11))));
        t.Triggers.Add(on);
        var off = new Trigger { Property = System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, Value = false };
        off.Setters.Add(new Setter(Control.ForegroundProperty, new SolidColorBrush(Color.FromRgb(142, 142, 150))));
        t.Triggers.Add(off);
        return t;
    }

    static StackPanel Gauge(string name, string sub, BatteryReading b, bool connected, string? key)
    {
        var (state, brush) = DeviceUi.State(b, connected);
        var box = new Grid { Width = 168, Height = 168 };
        box.Children.Add(DeviceUi.Ring(connected ? b : null, 168, 7, connected));
        var center = Ui.Stack(Ui.Text(connected ? b.Label : "—", "PageTitle"), Ui.Text(state, "Muted", new Thickness(0, 2, 0, 0)).Tint(brush));
        foreach (UIElement c in center.Children) ((TextBlock)c).HorizontalAlignment = HorizontalAlignment.Center;
        center.VerticalAlignment = VerticalAlignment.Center;
        box.Children.Add(center);

        var footer = sub;
        if (key is not null)
        {
            var est = BatteryMonitor.Estimate(key);
            if (est is TimeSpan e) footer += $" · about {(int)e.TotalHours}h {e.Minutes}m left";
        }
        var title = Ui.Text(name, "Body", new Thickness(0, 18, 0, 0));
        title.TextAlignment = TextAlignment.Center;
        title.MaxWidth = 200;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.TextWrapping = TextWrapping.NoWrap;
        var f = Ui.Text(footer, "Muted", new Thickness(0, 3, 0, 0));
        f.TextAlignment = TextAlignment.Center;
        var sp = Ui.Stack(box, title, f);
        sp.Width = 210;
        sp.Margin = new Thickness(0, 0, 40, 40);
        sp.Opacity = connected ? 1 : 0.55;
        return sp;
    }
}

public sealed class DeviceSettingsPage : PageBase
{
    public DeviceSettingsPage() : base("DEVICE HUB", "Device Settings", "How ELARA watches your peripherals.") => Build();

    protected override void Build()
    {
        var s = AppSettings.Current;
        Section("DETECTION");
        Add(Ui.Setting("Device notifications", "New, disconnected and reconnected peripherals.",
            Ui.Switch(s.DeviceNotifications, v => { s.DeviceNotifications = v; s.Save(); })));
        var minutes = new[] { 1, 3, 5, 10 };
        Add(Ui.Setting("Battery refresh", "Plug and unplug are instant. This sets how often battery levels are re-read.",
            Ui.Segments(minutes.Select(m => $"{m} min").ToArray(), Math.Max(0, Array.IndexOf(minutes, s.ScanMinutes)), i =>
            {
                s.ScanMinutes = minutes[i];
                s.Save();
                MainWindow.Current?.SetScanInterval(minutes[i]);
            })));
        Add(Ui.Setting("Companion apps", s.LightweightVendors.Count == 0 ? "ELARA suggests official apps for recognized brands." : $"Hidden for: {string.Join(", ", s.LightweightVendors)}",
            s.LightweightVendors.Count == 0 ? null : new Button { Content = "Show all again", Style = Ui.Res<Style>("LinkButton") }.Tap(() => { s.LightweightVendors.Clear(); s.Save(); Rebuild(); }), divider: false));

        Section("WHAT ELARA CAN READ");
        var rows = new (string, string, Support)[]
        {
            ("USB, HID, Bluetooth, Bluetooth LE", "Windows PnP enumeration, VID/PID and the name the device reports.", Support.Available),
            ("Bluetooth battery", "When the device reports it to Windows.", Support.Partial),
            ("Xbox compatible controllers", "Battery level through XInput.", Support.Available),
            ("2.4 GHz receivers", "Detected and named. Battery needs vendor adapters.", Support.Partial),
            ("DPI, polling rate, lighting, macros, EQ", "Firmware features. Vendor adapters or the official app.", Support.External),
        };
        for (int i = 0; i < rows.Length; i++) Add(Ui.Setting(rows[i].Item1, rows[i].Item2, Ui.Badge(rows[i].Item3), divider: i < rows.Length - 1));
    }
}

public static class TextExtensions
{
    public static TextBlock Tint(this TextBlock t, string brushKey)
    {
        t.Foreground = Ui.Brush(brushKey);
        return t;
    }
}

/// <summary>Every connect and disconnect ELARA saw, newest first.</summary>
public sealed class ConnectionHistoryPage : PageBase
{
    public ConnectionHistoryPage() : base("DEVICE HUB", "Connection history", "Every peripheral that connected or disconnected while ELARA was running. Kept on this PC only.") => Build();

    protected override void OnShown() => DeviceService.Changed += Rebuild;
    protected override void OnHidden() => DeviceService.Changed -= Rebuild;

    protected override void Build()
    {
        var h = AppSettings.Current.ConnectionHistory;
        if (h.Count == 0)
        {
            Add(Blocks.Empty("\uE81C", "Nothing yet", "Plug in or turn on a peripheral and it shows up here."));
            return;
        }
        Add(Ui.Ghost("Clear history", () => { h.Clear(); AppSettings.Current.Save(); Rebuild(); }));
        foreach (var day in h.Take(150).GroupBy(e => e.Time.Date))
        {
            Section(day.Key == DateTime.Today ? Loc.T("TODAY") : day.Key.ToString("D").ToUpper());
            var list = day.ToList();
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                var row = Ui.Row(Ui.Dot(e.Connected ? "GoodBrush" : "FaintBrush", 8), Ui.Text(Loc.T(e.Connected ? "Connected" : "Disconnected"), "Muted", new Thickness(10, 0, 18, 0)), Ui.Text(e.Time.ToString("t"), "Muted"));
                Add(Ui.Setting(e.Name, Loc.T(e.Category), row, divider: i < list.Count - 1));
            }
        }
    }
}
