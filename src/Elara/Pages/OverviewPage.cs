using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Elara.Core;
using Elara.Deskspace;
using Elara.DeviceHub;
using Elara.UI;
using Elara.Widgets;

namespace Elara.Pages;

public sealed class OverviewPage : PageBase
{
    public OverviewPage() : base("YOUR WINDOWS. YOUR EXPERIENCE.", Greeting(), "") => Build();

    /// <summary>The Home's sections, in the order and with the visibility the user picked.</summary>
    public static readonly (string Id, string Name)[] Sections =
    [
        ("hero", "Desktop"),
        ("stats", "Summary"),
        ("people", "Devices and activity"),
        ("system", "This PC"),
        ("modules", "Modules"),
    ];

    static string Greeting()
    {
        var hello = DateTime.Now.Hour switch { < 5 => "Good night", < 12 => "Good morning", < 18 => "Good afternoon", _ => "Good evening" };
        var name = App.CaptureDir is null ? FirstName() : null;
        return name is null ? Loc.T(hello + ".") : string.Format(Loc.T(hello + ", {0}."), name);
    }

    /// <summary>First name from the Windows account (display name when there is one), nothing sent anywhere.</summary>
    static string? FirstName()
    {
        try
        {
            var sb = new System.Text.StringBuilder(256);
            uint size = 256;
            var full = GetUserNameEx(3, sb, ref size) && sb.Length > 0 ? sb.ToString() : Environment.UserName;
            var first = full.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            return string.IsNullOrWhiteSpace(first) ? null : char.ToUpper(first[0]) + first[1..];
        }
        catch { return null; }
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct MemStatus { public uint Length, Load; public ulong Total, Avail, TotalPage, AvailPage, TotalVirtual, AvailVirtual, AvailExtended; }
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemStatus m);

    [System.Runtime.InteropServices.DllImport("secur32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern bool GetUserNameEx(int format, System.Text.StringBuilder name, ref uint size);

    static List<string> Order()
    {
        var saved = AppSettings.Current.HomeOrder.Where(id => Sections.Any(x => x.Id == id)).ToList();
        saved.AddRange(Sections.Select(x => x.Id).Where(id => !saved.Contains(id)));
        return saved;
    }

    protected override void OnShown() => DeviceService.Changed += Rebuild;
    protected override void OnHidden() => DeviceService.Changed -= Rebuild;

    protected override void Build()
    {
        var hidden = AppSettings.Current.HomeHidden;
        bool first = true;
        foreach (var id in Order())
        {
            if (hidden.Contains(id)) continue;
            if (!first) Add(Blocks.Divider(40, 32));
            first = false;
            switch (id)
            {
                case "hero": BuildHero(); break;
                case "stats": BuildStats(); break;
                case "people": BuildPeople(); break;
                case "system": BuildSystem(); break;
                case "modules": BuildModules(); break;
            }
        }
        var customize = new Button { Content = Loc.T("Customize Home") + "  \u2192", Style = Ui.Res<Style>("LinkButton") };
        customize.Click += (_, _) => Customize();
        customize.HorizontalAlignment = HorizontalAlignment.Left;
        customize.Margin = new Thickness(0, 40, 0, 0);
        Add(customize);
    }

    void BuildHero()
    {
        var devices = Peripherals();
        var mode = Modes.Active;
        var widgets = AppSettings.Current.Widgets.Count;

        // hero: one sentence that describes the whole environment, next to the real desktop
        var sentence = $"{(mode is null ? "Your own setup" : mode.Name)} is active, " +
                       $"{widgets} widget{(widgets == 1 ? "" : "s")} on the desktop and " +
                       $"{devices.Count} peripheral{(devices.Count == 1 ? "" : "s")} connected.";
        var left = Ui.Stack(Ui.Text(sentence, "H1"));
        left.Children[0].SetValue(TextBlock.FontWeightProperty, FontWeights.Normal);
        ((TextBlock)left.Children[0]).Foreground = Ui.Brush("SoftBrush");
        ((TextBlock)left.Children[0]).FontSize = 22;
        var actions = Ui.Row(
            Ui.Primary("Open Desktop Studio", () => MainWindow.Current?.Navigate("desktop")),
            Ui.Ghost("Browse themes", () => MainWindow.Current?.Navigate("themes")).Spaced(new Thickness(10, 0, 0, 0)));
        actions.Margin = new Thickness(0, 28, 0, 0);
        left.Children.Add(actions);
        left.Margin = new Thickness(0, 0, 48, 0);
        left.VerticalAlignment = VerticalAlignment.Center;

        var preview = new DesktopPreview(PreviewState.Live(), 290);
        Blocks.OnClick(preview, () => MainWindow.Current?.Navigate("desktop"));
        Motion.Lift(preview, 3);
        var hero = new Grid { Margin = new Thickness(0, -12, 0, 0) };
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5, GridUnitType.Star) });
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6, GridUnitType.Star) });
        hero.Children.Add(left);
        Grid.SetColumn(preview, 1);
        hero.Children.Add(preview);
        Add(hero);
    }

    void BuildStats()
    {
        var devices = Peripherals();
        var mode = Modes.Active;
        var widgets = AppSettings.Current.Widgets.Count;
        var lowest = devices.Where(d => d.Battery?.Percent is not null).OrderBy(d => d.Battery!.Percent).FirstOrDefault();
        var sys = BatteryMonitor.SystemBattery();
        Add(Blocks.StatStrip(
            ("THEME", mode?.Name ?? "Custom", mode?.Tagline ?? "No one-click mode applied"),
            ("WIDGETS", widgets.ToString(), widgets == 0 ? "Desktop is clean" : "Live on the desktop"),
            ("PERIPHERALS", DeviceService.LastScan is null ? "…" : devices.Count.ToString(), $"{DeviceService.Devices.Count} devices detected"),
            ("BATTERY", lowest?.BatteryLabel ?? sys?.Label ?? "—", lowest?.Name ?? (sys is not null ? "This PC" : "Nothing reports battery"))));
    }

    void BuildPeople()
    {
        var devices = Peripherals();
        // devices | activity
        var devList = new StackPanel();
        devList.Children.Add(Blocks.SectionHeader("Your devices", null, Link("All devices", "mydevices")));
        foreach (var d in devices.Take(5)) devList.Children.Add(DeviceLine(d));
        if (devices.Count == 0)
            devList.Children.Add(Ui.Text(DeviceService.LastScan is null ? "Looking for your peripherals…" : "No peripherals connected.", "Muted"));

        var activity = new StackPanel();
        activity.Children.Add(Blocks.SectionHeader("Recent activity"));
        var items = Notifications.Items.Take(6).ToList();
        for (int i = 0; i < items.Count; i++) activity.Children.Add(TimelineRow(items[i], i == items.Count - 1));
        if (items.Count == 0) activity.Children.Add(Ui.Text("Quiet so far. Theme changes, new devices and battery alerts appear here.", "Muted"));

        Add(Ui.Columns(64, (devList, 6), (activity, 5)));
    }

    void BuildSystem()
    {
        var mem = new MemStatus { Length = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MemStatus>() };
        GlobalMemoryStatusEx(ref mem);
        double total = mem.Total / 1073741824.0, used = (mem.Total - mem.Avail) / 1073741824.0;
        var drive = DriveInfo.GetDrives().FirstOrDefault(d => d.IsReady && d.Name.StartsWith(Path.GetPathRoot(Environment.SystemDirectory) ?? "C"));
        var up = TimeSpan.FromMilliseconds(Environment.TickCount64);
        Add(Blocks.SectionHeader("This PC", null, Link("System Monitor", "monitor")));
        Add(Blocks.StatStrip(
            ("WINDOWS", $"{SystemInfo.ProductName}", $"{SystemInfo.DisplayVersion} · build {SystemInfo.Build}"),
            ("MEMORY", $"{mem.Load}%", $"{used:0.0} / {total:0.0} GB"),
            ("DISK", drive is null ? "—" : $"{(drive.TotalSize - drive.TotalFreeSpace) * 100.0 / drive.TotalSize:0}%", drive is null ? "Not reported" : $"{drive.TotalFreeSpace / 1073741824.0:0} GB free on {drive.Name.TrimEnd('\\')}"),
            ("UP FOR", up.TotalDays >= 1 ? $"{(int)up.TotalDays} d {up.Hours} h" : $"{up.Hours} h {up.Minutes} min", "Since Windows started")));
    }

    void BuildModules()
    {
        var widgets = AppSettings.Current.Widgets.Count;
        var modules = new WrapPanel();
        void Module(string name, bool? ok, string state)
        {
            var row = Ui.Row(Ui.Dot(ok switch { true => "GoodBrush", false => "WarnBrush", _ => "FaintBrush" }, 6),
                Ui.Text(name, "Body", new Thickness(9, 0, 6, 0)), Ui.Text(state, "Muted"));
            row.Margin = new Thickness(0, 0, 36, 10);
            modules.Children.Add(row);
        }
        Module("Deskspace", true, "ready");
        Module("Widgets", widgets > 0 ? true : null, widgets > 0 ? $"{widgets} running" : "idle");
        Module("Device detection", DeviceService.LastScan is not null, DeviceService.LastScan is null ? "starting" : $"scanned {DeviceService.LastScan:HH:mm}");
        Module("Battery monitor", AppSettings.Current.BatteryNotifications, AppSettings.Current.BatteryNotifications ? "watching" : "alerts off");
        Module("Restore engine", true, $"{RestoreEngine.List().Count} restore points");
        Module("Updates", AppSettings.Current.AutoCheckUpdates ? true : null, UpdateManager.Available is null ? "up to date" : "update available");
        Add(Ui.Stack(Ui.Text("MODULES", "Label", new Thickness(0, 0, 0, 14)), modules));
    }

    void Customize()
    {
        var order = Order();
        var hidden = AppSettings.Current.HomeHidden;
        var list = new StackPanel();
        void Render()
        {
            list.Children.Clear();
            for (int i = 0; i < order.Count; i++)
            {
                var id = order[i];
                int at = i;
                var name = Sections.First(x => x.Id == id).Name;
                var up = Ui.Ghost("\u2191", () => { if (at > 0) { (order[at - 1], order[at]) = (order[at], order[at - 1]); Save(); Render(); } });
                var down = Ui.Ghost("\u2193", () => { if (at < order.Count - 1) { (order[at + 1], order[at]) = (order[at], order[at + 1]); Save(); Render(); } });
                up.IsEnabled = at > 0; down.IsEnabled = at < order.Count - 1;
                down.Margin = new Thickness(6, 0, 12, 0);
                var sw = Ui.Switch(!hidden.Contains(id), v => { if (v) hidden.Remove(id); else if (!hidden.Contains(id)) hidden.Add(id); Save(); });
                list.Children.Add(Ui.Setting(name, "", Ui.Row(up, down, sw), divider: at < order.Count - 1));
            }
        }
        void Save()
        {
            AppSettings.Current.HomeOrder = [.. order];
            AppSettings.Current.Save();
        }
        Render();
        var panel = new Border
        {
            Style = Ui.Res<Style>("Surface"), Width = 560, Padding = new Thickness(30),
            Child = Ui.Stack(Ui.Text("Customize Home", "H1"), Ui.Text("Choose what the Home shows and in which order.", "Muted", new Thickness(0, 6, 0, 18)), list,
                Ui.Primary("Done", () => MainWindow.Current?.CloseOverlay()).Spaced(new Thickness(0, 22, 0, 0))),
        };
        Loc.Watch(panel);
        MainWindow.Current?.ShowOverlay(panel, Rebuild);
    }

    internal static List<DeviceInfo> Peripherals() => DeviceService.Devices
        .Where(d => d.Category is not (DeviceCategory.Other or DeviceCategory.UsbDevice or DeviceCategory.BluetoothAdapter))
        .ToList();

    static Button Link(string text, string key)
    {
        var b = new Button { Content = text + "  \u2192", Style = Ui.Res<Style>("LinkButton") };
        b.Click += (_, _) => MainWindow.Current?.Navigate(key);
        return b;
    }

    internal static Grid DeviceLine(DeviceInfo d)
    {
        var g = new Grid { Margin = new Thickness(0, 0, 0, 6), Background = Brushes.Transparent };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var pic = DeviceArt.Visual(d, 44, 12, compact: true);
        pic.Width = 44;
        pic.HorizontalAlignment = HorizontalAlignment.Left;
        g.Children.Add(pic);
        var name = Ui.Text(d.Name, "Body");
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.TextWrapping = TextWrapping.NoWrap;
        var info = Ui.Stack(name, Ui.Text($"{d.CategoryLabel} · {d.ConnectionLabel}", "Muted", new Thickness(0, 2, 0, 0)));
        info.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(info, 1);
        g.Children.Add(info);

        var right = BatteryInline(d.Battery);
        Grid.SetColumn(right, 2);
        g.Children.Add(right);

        var hover = new Border { CornerRadius = new CornerRadius(18), Background = Ui.Brush("HoverBrush"), Opacity = 0, Margin = new Thickness(-12, -4, -12, -4) };
        Grid.SetColumnSpan(hover, 3);
        g.Children.Insert(0, hover);
        g.MouseEnter += (_, _) => Motion.Animate(hover, OpacityProperty, 1, 140);
        g.MouseLeave += (_, _) => Motion.Animate(hover, OpacityProperty, 0, 200);
        Blocks.OnClick(g, () => MainWindow.Current?.Navigate("device", d.Key));
        g.Height = 58;
        return g;
    }

    internal static FrameworkElement BatteryInline(BatteryReading? b)
    {
        if (b is null) return Ui.Text("", "Muted");
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Width = 76 };
        var t = Ui.Text(b.Label, "Body");
        t.HorizontalAlignment = HorizontalAlignment.Right;
        sp.Children.Add(t);
        if (b.Percent is int p)
        {
            var track = new Grid { Height = 3, Margin = new Thickness(0, 6, 0, 0) };
            track.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = Ui.Brush("Line2Brush") });
            var fill = new Border { CornerRadius = new CornerRadius(2), Background = Ui.Brush(p <= 20 ? "BadBrush" : "TextBrush"), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            track.Children.Add(fill);
            sp.Children.Add(track);
            Motion.Animate(fill, WidthProperty, 76 * p / 100.0, 700, 200, 0);
        }
        return sp;
    }

    static Grid TimelineRow(ElaraNotification n, bool last)
    {
        var g = new Grid { MinHeight = 52 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (!last) g.Children.Add(new Border { Width = 1, Background = Ui.Brush("LineBrush"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(3.5, 12, 0, 0) });
        g.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = Ui.Brush("SoftBrush"), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) });
        var text = Ui.Stack(Ui.Text(n.Title, "Body"), Ui.Text($"{n.Source} · {n.Message}", "Muted", new Thickness(0, 2, 0, 12)));
        Grid.SetColumn(text, 1);
        g.Children.Add(text);
        var time = Ui.Text(n.TimeLabel, "Muted");
        Grid.SetColumn(time, 2);
        g.Children.Add(time);
        return g;
    }
}
