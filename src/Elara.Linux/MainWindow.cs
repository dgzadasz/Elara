using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Elara.Core;
using Elara.Pages;
using Elara.UI;

namespace Elara;

/// <summary>Shared window frame: ELARA draws its own title bar, with resize edges, like the Windows edition.</summary>
public class ElaraWindow : Window
{
    protected readonly Grid Frame = new();

    public ElaraWindow()
    {
        SystemDecorations = SystemDecorations.None;
        Background = Ui.Brush("BgBrush");
        Foreground = Ui.Brush("TextBrush");
        Icon = new WindowIcon(Ui.Res("Assets/logo.png"));
        var root = new Grid();
        root.Children.Add(Frame);
        foreach (var (edge, h, v, cursor) in new[]
        {
            (WindowEdge.West, HorizontalAlignment.Left, VerticalAlignment.Stretch, StandardCursorType.LeftSide),
            (WindowEdge.East, HorizontalAlignment.Right, VerticalAlignment.Stretch, StandardCursorType.RightSide),
            (WindowEdge.North, HorizontalAlignment.Stretch, VerticalAlignment.Top, StandardCursorType.TopSide),
            (WindowEdge.South, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, StandardCursorType.BottomSide),
            (WindowEdge.SouthEast, HorizontalAlignment.Right, VerticalAlignment.Bottom, StandardCursorType.BottomRightCorner),
        })
        {
            bool corner = edge == WindowEdge.SouthEast;
            var grip = new Border
            {
                Background = Brushes.Transparent, HorizontalAlignment = h, VerticalAlignment = v, Cursor = new Cursor(cursor),
                Width = h == HorizontalAlignment.Stretch ? double.NaN : corner ? 14 : 5, Height = v == VerticalAlignment.Stretch ? double.NaN : corner ? 14 : 5,
            };
            grip.PointerPressed += (_, e) => { if (CanResize) BeginResizeDrag(edge, e); };
            root.Children.Add(grip);
        }
        Content = root;
    }

    /// <summary>The draggable top strip with minimize, maximize and close.</summary>
    protected Control TitleBar(bool maximize = true)
    {
        var bar = new Grid { Height = 44, Background = Brushes.Transparent, ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        bar.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount == 2 && maximize) WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            else BeginMoveDrag(e);
        };
        var buttons = Ui.Row();
        Button B(string glyph, Action a) { var b = new Button { Content = Ui.Icon(glyph, 14, "MutedBrush") }; b.Classes.Add("chrome"); b.Click += (_, _) => a(); return b; }
        buttons.Children.Add(B(Ic.Minus, () => WindowState = WindowState.Minimized));
        if (maximize) buttons.Children.Add(B(Ic.Square, () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized));
        buttons.Children.Add(B(Ic.X, Close));
        buttons.Margin = new Thickness(0, 6, 10, 0);
        buttons.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(buttons, 1);
        bar.Children.Add(buttons);
        return bar;
    }

    /// <summary>Renders the window to a PNG (documentation screenshots and CI checks).</summary>
    public void Snapshot(string file)
    {
        var size = new PixelSize((int)Bounds.Width, (int)Bounds.Height);
        using var bmp = new RenderTargetBitmap(size, new Vector(96, 96));
        bmp.Render(this);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        bmp.Save(file);
    }
}

public sealed class MainWindow : ElaraWindow
{
    public static MainWindow? Current { get; private set; }

    sealed record Leaf(string Key, string Label, Func<object?, Control> Create);
    sealed record Group(string Label, string Glyph, Leaf[] Items);

    static readonly Group[] Navigation =
    [
        new("Overview", Ic.Home, [new("overview", "Overview", _ => new OverviewPage())]),
        new("Deskspace", Ic.Monitor,
        [
            new("desktop", "Desktop", _ => new DesktopPage()),
            new("widgets", "Widgets", _ => new WidgetsPage()),
            new("wallpapers", "Wallpapers", _ => new WallpapersPage()),
            new("themes", "Themes", _ => new ThemesPage()),
            new("dock", "Dock", _ => new DockPage()),
            new("taskbar", "Top Bar", _ => new TopBarPage()),
            new("start", "App Menu", _ => new AppMenuPage()),
        ]),
        new("Device Hub", Ic.Mouse,
        [
            new("mydevices", "My Devices", _ => new MyDevicesPage()),
            new("battery", "Battery", _ => new BatteryPage()),
            new("devicesettings", "Device Settings", _ => new DeviceSettingsPage()),
        ]),
        new("Community", Ic.Users,
        [
            new("community-themes", "Themes", _ => CommunityPage.Themes()),
            new("community-widgets", "Widgets", _ => CommunityPage.Widgets()),
            new("community-wallpapers", "Wallpapers", _ => CommunityPage.Wallpapers()),
        ]),
        new("Settings", Ic.Settings,
        [
            new("settings-general", "General", _ => new GeneralPage()),
            new("settings-appearance", "Appearance", _ => new AppearancePage()),
            new("settings-integrations", "Integrations", _ => new IntegrationsPage()),
            new("settings-updates", "Updates", _ => new UpdatesPage()),
        ]),
    ];

    static readonly Dictionary<string, (string Parent, Func<object?, Control> Create)> Hidden = new()
    {
        ["device"] = ("mydevices", arg => new DeviceDetailPage(arg as string ?? "")),
    };

    readonly Dictionary<string, ToggleButton> _items = [];
    readonly ContentControl _host = new();
    readonly TextBlock _crumb = Ui.Text("", "small");
    readonly Border _toast;
    readonly TextBlock _toastText = Ui.Raw("", "body");
    readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(3.6) };
    string _current = "";

    public MainWindow()
    {
        Current = this;
        Title = "ELARA";
        Width = 1360; Height = 880; MinWidth = 980; MinHeight = 640;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        Frame.ColumnDefinitions = new ColumnDefinitions("290,*");
        Frame.Children.Add(Sidebar());

        var right = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        var top = new Grid();
        top.Children.Add(TitleBar());
        _crumb.Margin = new Thickness(84, 14, 0, 0);
        _crumb.IsHitTestVisible = false;
        top.Children.Add(_crumb);
        right.Children.Add(top);
        Grid.SetRow(_host, 1);
        _host.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(220) }];
        right.Children.Add(_host);

        _toast = new Border
        {
            Background = Ui.Hex("#F4F4F5"), CornerRadius = new CornerRadius(18), Padding = new Thickness(20, 12), Margin = new Thickness(0, 0, 0, 28),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Opacity = 0, IsHitTestVisible = false,
            Child = _toastText, MaxWidth = 640,
            Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(200) }],
        };
        _toastText.Foreground = Ui.Hex("#0A0A0B");
        Grid.SetRowSpan(_toast, 2);
        right.Children.Add(_toast);
        _toastTimer.Tick += (_, _) => { _toast.Opacity = 0; _toastTimer.Stop(); };

        Grid.SetColumn(right, 1);
        Frame.Children.Add(right);

        Navigate("overview");
        _ = DeviceScan.ScanAsync();
        Opened += async (_, _) =>
        {
            if (Program.Has("--minimized")) WindowState = WindowState.Minimized;
            WidgetHost.RestoreAll();
            if (Program.CaptureDir is { } dir) { await Capture(dir); return; }
            if (Settings.Current.AutoUpdates && (Settings.Current.LastUpdateCheck is null || DateTime.Now - Settings.Current.LastUpdateCheck > TimeSpan.FromHours(20)))
            {
                try { if (await Updates.CheckAsync() is not null && Updates.Available is { } r) Toast(L.F("ELARA {0} is available. Open Settings → Updates.", r.Version.ToString(3))); }
                catch (Exception ex) { Log.Warn($"update check: {ex.Message}"); }
            }
        };
    }

    Control Sidebar()
    {
        var col = new StackPanel { Margin = new Thickness(18, 20, 18, 0) };
        var logo = Ui.Row(new Image { Source = Ui.Res("Assets/logo.png"), Width = 26, Height = 26 }, Ui.Raw("ELARA", "h3", new Thickness(12, 0, 0, 0)));
        logo.Margin = new Thickness(12, 8, 0, 30);
        col.Children.Add(logo);

        foreach (var g in Navigation)
        {
            if (g.Items.Length == 1)
            {
                col.Children.Add(Item(g.Items[0], g.Glyph, 0));
                col.Children.Add(new Border { Height = 14 });
                continue;
            }
            var children = new StackPanel { Margin = new Thickness(0, 2, 0, 10) };
            var chevron = Ui.Icon(Ic.ChevronDown, 13, "FaintBrush");
            var head = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(14, 9) };
            head.Classes.Add("flat");
            var hg = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            hg.Children.Add(Ui.Icon(g.Glyph, 17, "SoftBrush"));
            var ht = Ui.Text(g.Label, "body", new Thickness(14, 0, 0, 0));
            ht.FontWeight = FontWeight.Medium;
            Grid.SetColumn(ht, 1); hg.Children.Add(ht);
            Grid.SetColumn(chevron, 2); hg.Children.Add(chevron);
            head.Content = hg;
            head.Click += (_, _) => { children.IsVisible = !children.IsVisible; chevron.Text = children.IsVisible ? Ic.ChevronDown : Ic.ChevronRight; };
            col.Children.Add(head);
            foreach (var leaf in g.Items) children.Children.Add(Item(leaf, null, 1));
            col.Children.Add(children);
        }

        var status = Ui.Stack(
            Ui.Row(new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Background = Ui.Brush("GoodBrush") }, Ui.Text(DesktopEnv.Name, "small", new Thickness(10, 0, 0, 0))),
            Ui.Raw($"v{AppInfo.V} · Linux" + (DesktopEnv.Session is "x11" or "wayland" ? $" · {DesktopEnv.Session}" : ""), "small", new Thickness(17, 4, 0, 0)));
        status.Margin = new Thickness(36, 14, 0, 22);
        var foot = new Border { Child = status, Background = Ui.Brush("BgBrush"), BorderBrush = Ui.Hex("#141417"), BorderThickness = new Thickness(0, 1, 0, 0) };

        var grid = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), Background = Ui.Brush("BgBrush") };
        grid.Children.Add(new ScrollViewer { Content = col, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden, ClipToBounds = true });
        Grid.SetRow(foot, 1);
        grid.Children.Add(foot);
        var border = new Border { Child = grid, BorderBrush = Ui.Hex("#141417"), BorderThickness = new Thickness(0, 0, 1, 0) };
        return border;
    }

    ToggleButton Item(Leaf leaf, string? glyph, int level)
    {
        var content = glyph is null
            ? (Control)Ui.Text(leaf.Label, "body", new Thickness(32, 0, 0, 0))
            : Ui.Row(Ui.Icon(glyph, 17, "SoftBrush"), Ui.Text(leaf.Label, "body", new Thickness(14, 0, 0, 0)).Also(t => t.FontWeight = FontWeight.Medium));
        var b = new ToggleButton { Content = content };
        b.Classes.Add("nav");
        b.Click += (_, _) => Navigate(leaf.Key);
        _items[leaf.Key] = b;
        return b;
    }

    public void Navigate(string key, object? arg = null)
    {
        Func<object?, Control>? make = null;
        string crumb = "", select = key;
        foreach (var g in Navigation)
            foreach (var l in g.Items)
                if (l.Key == key) { make = l.Create; crumb = g.Items.Length == 1 ? L.T(l.Label) : $"{L.T(g.Label)}  /  {L.T(l.Label)}"; }
        if (make is null && Hidden.TryGetValue(key, out var h))
        {
            make = h.Create; select = h.Parent;
            crumb = $"{L.T("Device Hub")}  /  {L.T("My Devices")}";
        }
        if (make is null) return;
        foreach (var (k, b) in _items) b.IsChecked = k == select;
        _crumb.Text = crumb;
        _current = key;
        Control page;
        try { page = make(arg); }
        catch (Exception ex) { Log.Error($"open {key}", ex); page = new TextBlock { Text = ex.Message, Margin = new Thickness(84, 30) }; }
        if (Settings.Current.ReduceMotion) { _host.Content = page; return; }
        _host.Opacity = 0;
        page.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse("translateY(12px)");
        page.Transitions = [new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(260), Easing = new CubicEaseOut() }];
        _host.Content = page;
        Dispatcher.UIThread.Post(() => { _host.Opacity = 1; page.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse("translateY(0px)"); }, DispatcherPriority.Background);
    }

    public void Refresh() => Navigate(_current);

    public void Toast(string text)
    {
        _toastText.Text = text;
        _toast.Opacity = 1;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    /// <summary>A modal question drawn over the window. Returns true when the user confirms.</summary>
    public Task<bool> ConfirmAsync(string title, string text, string yes, bool danger = false)
    {
        var tcs = new TaskCompletionSource<bool>();
        var overlay = new Grid { Background = Ui.Hex("#B3000000") };
        Grid.SetColumnSpan(overlay, 2);
        void Done(bool v) { Frame.Children.Remove(overlay); tcs.TrySetResult(v); }
        var no = Ui.Ghost("Cancel", () => Done(false));
        var ok = danger ? Ui.Danger(yes, () => Done(true)) : Ui.Primary(yes, () => Done(true));
        ok.Margin = new Thickness(10, 0, 0, 0);
        var buttons = Ui.Row(no, ok);
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        buttons.Margin = new Thickness(0, 26, 0, 0);
        var card = Ui.Surface(Ui.Stack(Ui.Text(title, "h2"), Ui.Text(text, "muted", new Thickness(0, 10, 0, 0)), buttons));
        card.Width = 520;
        card.HorizontalAlignment = HorizontalAlignment.Center;
        card.VerticalAlignment = VerticalAlignment.Center;
        card.Background = Ui.Brush("SurfaceBrush");
        overlay.Children.Add(card);
        Frame.Children.Add(overlay);
        return tcs.Task;
    }

    /// <summary>Opens a page as an overlay panel (wallpaper preview, image link).</summary>
    public Action Overlay(Control content, double width = 980)
    {
        var overlay = new Grid { Background = Ui.Hex("#CC000000") };
        Grid.SetColumnSpan(overlay, 2);
        void Close() => Frame.Children.Remove(overlay);
        overlay.PointerPressed += (_, e) => { if (e.Source == overlay) Close(); };
        var card = Ui.Surface(content);
        card.MaxWidth = width;
        card.Margin = new Thickness(40);
        card.HorizontalAlignment = HorizontalAlignment.Center;
        card.VerticalAlignment = VerticalAlignment.Center;
        card.Background = Ui.Brush("SurfaceBrush");
        overlay.Children.Add(card);
        Frame.Children.Add(overlay);
        return Close;
    }

    async Task Capture(string dir)
    {
        await DeviceScan.ScanAsync();
        var keys = Navigation.SelectMany(g => g.Items).Select(l => l.Key).ToList();
        foreach (var k in keys)
        {
            Navigate(k);
            await Task.Delay(k == "wallpapers" ? 6000 : 900);
            Snapshot(Path.Combine(dir, k + ".png"));
        }
        Log.Info($"captured {keys.Count} pages into {dir}");
        Close();
    }
}
