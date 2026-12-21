using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Elara.Core;
using Elara.DeviceHub;
using Elara.Pages;
using Elara.UI;
using Elara.Widgets;

namespace Elara;

public partial class MainWindow : Window
{
    sealed record Leaf(string Key, string Label, Func<object?, UserControl> Create);
    sealed record Group(string Label, string Glyph, Leaf[] Items);

    static readonly Group[] Navigation =
    [
        new("Overview", "\uE80F", [new("overview", "Overview", _ => new OverviewPage())]),
        new("Deskspace", "\uE771",
        [
            new("desktop", "Desktop", _ => new DesktopPage()),
            new("widgets", "Widgets", _ => new WidgetsPage()),
            new("wallpapers", "Wallpapers", _ => new WallpapersPage()),
            new("setups", "Setup Studio", _ => new SetupStudioPage()),
            new("themes", "Themes", _ => new ThemesPage()),
            new("dock", "Dock", _ => new DockPage()),
            new("taskbar", "Taskbar", _ => new TaskbarPage()),
            new("start", "Start Menu", _ => new StartMenuPage()),
        ]),
        new("Device Hub", "\uE772",
        [
            new("mydevices", "My Devices", _ => new MyDevicesPage()),
            new("battery", "Battery", _ => new BatteryPage()),
            new("history", "Connection history", _ => new ConnectionHistoryPage()),
            new("devicesettings", "Device Settings", _ => new DeviceSettingsPage()),
        ]),
        new("Performance", "\uEC4A",
        [
            new("optimization", "Optimization", _ => new OptimizationPage()),
            new("monitor", "System Monitor", _ => new SystemMonitorPage()),
            new("fps", "FPS & Games", _ => new FpsPage()),
        ]),
        new("Automation", "\uE945",
        [
            new("profiles", "Profiles", _ => new ProfilesPage()),
            new("automations", "Automations", _ => new AutomationsPage()),
        ]),
        new("Ecosystem", "\uE7B8",
        [
            new("marketplace", "Marketplace", _ => new MarketplacePage()),
            new("backup", "Backup", _ => new BackupPage()),
            new("diagnostics", "Diagnostics", _ => new DiagnosticsPage()),
        ]),
        new("Community", "\uE716",
        [
            new("community-themes", "Themes", _ => new CommunityThemesPage()),
            new("community-widgets", "Widgets", _ => CommunityPage.Widgets()),
            new("community-wallpapers", "Wallpapers", _ => CommunityPage.Wallpapers()),
        ]),
        new("Settings", "\uE713",
        [
            new("settings-general", "General", _ => new GeneralSettingsPage()),
            new("settings-appearance", "Appearance", _ => new AppearanceSettingsPage()),
            new("settings-integrations", "Integrations", _ => new IntegrationsPage()),
            new("settings-updates", "Updates", _ => new UpdatesPage()),
        ]),
    ];

    // routes that are reachable but not listed in the sidebar
    static readonly Dictionary<string, (string Parent, Func<object?, UserControl> Create)> Hidden = new()
    {
        ["device"] = ("mydevices", arg => new DeviceDetailPage(arg as string ?? "")),
    };

    readonly Dictionary<string, RadioButton> _items = [];
    readonly Dictionary<string, (ToggleButton Head, FrameworkElement Children)> _groups = [];
    readonly DispatcherTimer _deviceDebounce = new() { Interval = TimeSpan.FromMilliseconds(1500) };
    readonly DispatcherTimer _poll = new();
    readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(3.6) };
    RadioButton? _selected;
    DateTime _indicatorBusyUntil;
    bool _closing;
    bool _syncing;

    public static MainWindow? Current => Application.Current?.MainWindow as MainWindow;
    public string CurrentKey { get; private set; } = "";

    public MainWindow()
    {
        InitializeComponent();
        if (App.CaptureDir is not null)
        {
            // screenshots render off screen and never take focus from what the user is doing
            ShowActivated = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -32000;
            Top = 0;
        }
        VersionText.Text = $"v{UpdateManager.Current.ToString(3)} · {SystemInfo.ProductName}";
        BuildNav();
        ApplyLanguage();
        Loc.Watch(Root);
        Loc.Changed += () =>
        {
            Nav.Children.Clear();
            _items.Clear();
            _groups.Clear();
            BuildNav();
            ApplyLanguage();
            var key = CurrentKey;
            CurrentKey = "";
            Navigate(key.Length == 0 ? "overview" : Hidden.ContainsKey(key) ? Hidden[key].Parent : key);
        };

        StateChanged += (_, _) =>
        {
            Root.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
            MaxButton.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
        };

        Notifications.Posted += ShowToast;
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            Motion.Animate(Toast, OpacityProperty, 0, 220);
            Motion.Animate(ToastY, TranslateTransform.YProperty, 16, 260);
        };

        _deviceDebounce.Tick += async (_, _) => { _deviceDebounce.Stop(); await DeviceService.ScanAsync(); };
        _poll.Interval = TimeSpan.FromMinutes(Math.Clamp(AppSettings.Current.ScanMinutes, 1, 30));
        _poll.Tick += async (_, _) => await DeviceService.ScanAsync();
        DeviceService.Changed += UpdateServiceStatus;
        Nav.LayoutUpdated += (_, _) => { if (DateTime.Now > _indicatorBusyUntil) PlaceIndicator(false); };

        Loaded += async (_, _) =>
        {
            if (Motion.Enabled)
            {
                Root.Opacity = 0;
                Motion.Animate(Root, OpacityProperty, 1, 380);
                Motion.Animate(RootScale, ScaleTransform.ScaleXProperty, 1, 480, 0, 0.985);
                Motion.Animate(RootScale, ScaleTransform.ScaleYProperty, 1, 480, 0, 0.985);
            }
            var last = AppSettings.Current.LastPage;
            Navigate(App.CaptureDir is null && last is not null && Navigation.Any(g => g.Items.Any(i => i.Key == last)) ? last : "overview");
            if (App.CaptureDir is null) { WidgetHost.Start(); GameOverlay.Apply(); Elara.Deskspace.AnimatedWallpaper.Apply(); Elara.Deskspace.WallpaperRotation.Apply(); Stretched.Apply(); Automations.Start(); }
            await DeviceService.ScanAsync();
            _poll.Start();
            if (App.CaptureDir is not null) { await CaptureAll(App.CaptureDir); return; }
            _ = AutoCheckUpdates();
        };
    }

    void ApplyLanguage()
    {
        Root.FlowDirection = Loc.Current.Rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        Language = System.Windows.Markup.XmlLanguage.GetLanguage(Loc.Current.Code);
        NumberSubstitution.SetSubstitution(Root, NumberSubstitutionMethod.European);
    }

    public void SetScanInterval(int minutes) => _poll.Interval = TimeSpan.FromMinutes(Math.Clamp(minutes, 1, 30));

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook((IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled) =>
        {
            if (msg == 0x0219) { _deviceDebounce.Stop(); _deviceDebounce.Start(); }
            return IntPtr.Zero;
        });
    }

    // ---- navigation -----------------------------------------------------------

    void BuildNav()
    {
        foreach (var g in Navigation)
        {
            if (g.Items.Length == 1)
            {
                var single = MakeItem(g.Items[0], "NavItem", g.Glyph);
                single.Margin = new Thickness(0, 0, 0, 10);
                Nav.Children.Add(single);
                continue;
            }

            var head = new ToggleButton { Content = g.Label, Tag = g.Glyph, Style = (Style)FindResource("NavGroup"), Margin = new Thickness(0, 2, 0, 0) };
            var children = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            foreach (var leaf in g.Items) children.Children.Add(MakeItem(leaf, "NavSubItem", null));
            var holder = new Border { Child = children, ClipToBounds = true, LayoutTransform = new ScaleTransform(1, 0), Opacity = 0 };
            head.Checked += (_, _) => Expand(holder, true);
            head.Unchecked += (_, _) => Expand(holder, false);
            _groups[g.Label] = (head, holder);
            Nav.Children.Add(head);
            Nav.Children.Add(holder);
        }
    }

    RadioButton MakeItem(Leaf leaf, string style, string? glyph)
    {
        var b = new RadioButton { Content = leaf.Label, Tag = glyph, Style = (Style)FindResource(style) };
        b.Checked += (_, _) => { if (!_syncing && CurrentKey != leaf.Key) Show(leaf.Key, null); };
        _items[leaf.Key] = b;
        return b;
    }

    static void Expand(FrameworkElement holder, bool open)
    {
        var scale = (ScaleTransform)holder.LayoutTransform;
        if (!Motion.Enabled)
        {
            scale.ScaleY = open ? 1 : 0;
            holder.Opacity = open ? 1 : 0;
            return;
        }
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(open ? 1 : 0, TimeSpan.FromMilliseconds(open ? 260 : 200)) { EasingFunction = Motion.InOut });
        holder.BeginAnimation(OpacityProperty, new DoubleAnimation(open ? 1 : 0, TimeSpan.FromMilliseconds(open ? 320 : 140)) { EasingFunction = Motion.Out });
    }

    public void Navigate(string key, object? arg = null)
    {
        if (Hidden.ContainsKey(key) || !_items.TryGetValue(key, out var b)) { Show(key, arg); return; }
        if (b.IsChecked == true) Show(key, arg);
        else b.IsChecked = true;
    }

    void Show(string key, object? arg)
    {
        Func<object?, UserControl>? create = null;
        string navKey = key;
        string crumb = "";
        foreach (var g in Navigation)
        {
            var leaf = g.Items.FirstOrDefault(i => i.Key == key);
            if (leaf is null) continue;
            create = leaf.Create;
            crumb = g.Items.Length == 1 ? "" : $"{g.Label}  /  {leaf.Label}";
        }
        if (create is null && Hidden.TryGetValue(key, out var hidden))
        {
            create = hidden.Create;
            navKey = hidden.Parent;
            crumb = "Device Hub  /  My Devices  /  Device";
        }
        if (create is null) return;

        CurrentKey = key;
        if (App.CaptureDir is null && !Hidden.ContainsKey(key) && AppSettings.Current.LastPage != key) { AppSettings.Current.LastPage = key; AppSettings.Current.Save(); }
        Crumb.Text = string.Join("  /  ", crumb.Split("  /  ", StringSplitOptions.RemoveEmptyEntries).Select(Loc.T));

        // sync sidebar: select the item and open its group
        if (_items.TryGetValue(navKey, out var item))
        {
            if (item.IsChecked != true) { _syncing = true; item.IsChecked = true; _syncing = false; }
            _selected = item;
            foreach (var (label, grp) in _groups)
                if (Navigation.First(n => n.Label == label).Items.Any(i => i.Key == navKey)) grp.Head.IsChecked = true;
            Dispatcher.BeginInvoke(() => PlaceIndicator(true), DispatcherPriority.Loaded);
        }

        UserControl page;
        try { page = create(arg); }
        catch (Exception ex)
        {
            Log.Error($"page {key} failed to load", ex);
            page = new UserControl { Content = Blocks.Empty("\uE783", "This page could not load", "The details were written to the log. Everything else keeps working.") };
        }
        PageHost.Content = page;
        if (!Motion.Enabled) return;
        PageHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(280)) { EasingFunction = Motion.Out });
        PageShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(420)) { EasingFunction = Motion.Out });
    }

    void PlaceIndicator(bool animate)
    {
        if (_selected is null || !_selected.IsVisible || _selected.ActualHeight <= 0) { NavIndicator.Opacity = 0; return; }
        Point p;
        try { p = _selected.TranslatePoint(new Point(0, 0), NavHost); } catch { return; }
        var h = _selected.ActualHeight;
        if (Math.Abs(NavIndicatorY.Y - p.Y) < 0.5 && Math.Abs(NavIndicator.Height - h) < 0.5 && NavIndicator.Opacity > 0.99) return;

        if (animate && Motion.Enabled && NavIndicator.Opacity > 0)
        {
            _indicatorBusyUntil = DateTime.Now.AddMilliseconds(420);
            NavIndicatorY.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(p.Y, TimeSpan.FromMilliseconds(360)) { EasingFunction = Motion.InOut });
            NavIndicator.BeginAnimation(HeightProperty, new DoubleAnimation(h, TimeSpan.FromMilliseconds(360)) { EasingFunction = Motion.InOut });
        }
        else
        {
            NavIndicatorY.BeginAnimation(TranslateTransform.YProperty, null);
            NavIndicator.BeginAnimation(HeightProperty, null);
            NavIndicatorY.Y = p.Y;
            NavIndicator.Height = h;
        }
        NavIndicator.Opacity = 1;
    }

    // ---- feedback ---------------------------------------------------------------

    void ShowToast(ElaraNotification n)
    {
        if (AppSettings.Current.Quiet && n.Source != "Profiles") return;
        ToastTitle.Text = Loc.T(n.Title);
        ToastText.Text = Loc.T(n.Message);
        Motion.Animate(Toast, OpacityProperty, 1, 200);
        Motion.Animate(ToastY, TranslateTransform.YProperty, 0, 320);
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    void UpdateServiceStatus()
    {
        var ok = DeviceService.LastScan is not null;
        ServiceText.Text = ok ? "All services running" : "Starting";
        ServiceDot.Background = (Brush)FindResource(ok ? "GoodBrush" : "WarnBrush");
    }

    /// <summary>Modal dialog. Returns true when the user confirms.</summary>
    public Task<bool> ConfirmAsync(string title, string text, string confirm, string cancel = "Cancel")
    {
        var tcs = new TaskCompletionSource<bool>();
        var ok = Ui.Primary(confirm, () => { CloseOverlay(); tcs.TrySetResult(true); });
        var no = Ui.Ghost(cancel, () => { CloseOverlay(); tcs.TrySetResult(false); });
        no.Margin = new Thickness(0, 0, 10, 0);
        var body = new Border
        {
            Width = 460, Padding = new Thickness(30, 28, 30, 26), Style = (Style)FindResource("Surface"),
            Effect = (System.Windows.Media.Effects.Effect)FindResource("SoftShadow"),
            Child = Ui.Stack(
                Ui.Text(title, "H1"),
                Ui.Text(text, "Muted", new Thickness(0, 10, 0, 24)),
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { no, ok } }),
        };
        ShowOverlay(body, () => tcs.TrySetResult(false));
        return tcs.Task;
    }

    Action? _onOverlayDismiss;

    public void ShowOverlay(UIElement content, Action? onDismiss = null)
    {
        _onOverlayDismiss = onDismiss;
        OverlayHost.Content = content;
        Overlay.Visibility = Visibility.Visible;
        Overlay.MouseLeftButtonDown += OverlayBackdropClick;
        Motion.Animate(Overlay, OpacityProperty, 1, 200, 0, 0);
        Motion.Animate(OverlayScale, ScaleTransform.ScaleXProperty, 1, 300, 0, 0.96);
        Motion.Animate(OverlayScale, ScaleTransform.ScaleYProperty, 1, 300, 0, 0.96);
    }

    void OverlayBackdropClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource != Overlay) return;
        _onOverlayDismiss?.Invoke();
        CloseOverlay();
    }

    public void CloseOverlay()
    {
        Overlay.MouseLeftButtonDown -= OverlayBackdropClick;
        _onOverlayDismiss = null;
        if (!Motion.Enabled) { Overlay.Visibility = Visibility.Collapsed; OverlayHost.Content = null; return; }
        var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(160));
        a.Completed += (_, _) => { Overlay.Visibility = Visibility.Collapsed; OverlayHost.Content = null; };
        Overlay.BeginAnimation(OpacityProperty, a);
    }

    // ---- global search (Ctrl+K) ---------------------------------------------------

    public void OpenSearch()
    {
        var pages = Navigation.SelectMany(g => g.Items.Select(i => new SearchHit(
            g.Items.Length == 1 ? Loc.T(i.Label) : $"{Loc.T(i.Label)}", g.Items.Length == 1 ? Loc.T("Page") : Loc.T("Page"), g.Glyph, i.Key))).ToList();
        // a page with the same name in two groups (Themes, Widgets) shows its group
        foreach (var dup in pages.GroupBy(p => p.Title).Where(x => x.Count() > 1).SelectMany(x => x).ToList())
        {
            var g = Navigation.First(n => n.Items.Any(i => i.Key == dup.PageKey));
            pages[pages.IndexOf(dup)] = dup with { Title = $"{dup.Title} · {Loc.T(g.Label)}" };
        }
        var palette = new SearchPalette(pages, hit =>
        {
            CloseOverlay();
            Navigate(hit.PageKey, hit.Arg);
        });
        Loc.Watch(palette);
        ShowOverlay(palette);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control && Overlay.Visibility != Visibility.Visible)
        {
            OpenSearch();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && Overlay.Visibility == Visibility.Visible)
        {
            _onOverlayDismiss?.Invoke();
            CloseOverlay();
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    async Task AutoCheckUpdates()
    {
        var s = AppSettings.Current;
        if (!s.AutoCheckUpdates || !UpdateManager.RepoLooksValid(s.UpdateRepo)) return;
        if (s.LastUpdateCheck is DateTime last && (DateTime.Now - last).TotalHours < 12) return;
        try
        {
            var r = await UpdateManager.CheckAsync();
            if (r is not null) Notifications.Post("Updates", $"ELARA {r.Version.ToString(3)} is available", "Open Settings / Updates to review it");
        }
        catch (Exception ex) { Log.Info($"automatic update check skipped: {ex.Message}"); }
    }

    // ---- screenshots for docs: Elara.exe --capture <folder> -----------------------

    async Task CaptureAll(string dir)
    {
        Directory.CreateDirectory(dir);
        WindowState = WindowState.Normal;
        Width = 1360; Height = 860;
        var keys = Navigation.SelectMany(n => n.Items).Select(i => i.Key).ToList();
        var first = DeviceService.Devices.FirstOrDefault(d => d.Category == DeviceCategory.Keyboard) ?? DeviceService.Devices.FirstOrDefault(d => d.Category is not (DeviceCategory.Other or DeviceCategory.UsbDevice));
        foreach (var key in keys.Append("device"))
        {
            if (key == "device" && first is null) continue;
            Navigate(key, key == "device" ? first!.Key : null);
            await Task.Delay(1400);
            if (double.TryParse(Environment.GetEnvironmentVariable("ELARA_CAPTURE_SCROLL"), out var scroll) && FindScroll(PageHost) is { } sv)
            {
                sv.ScrollToVerticalOffset(scroll);
                await Task.Delay(400);
            }
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            const double scale = 1.5;
            var rtb = new RenderTargetBitmap((int)(Root.ActualWidth * scale), (int)(Root.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            rtb.Render(Root);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using var fs = File.Create(Path.Combine(dir, key + ".png"));
            enc.Save(fs);
        }
        // the search palette, with a query typed in
        Navigate("overview");
        await Task.Delay(800);
        OpenSearch();
        await Task.Delay(300);
        if (OverlayHost.Content is SearchPalette sp && FindChild<TextBox>(sp) is { } tb) tb.Text = "mon";
        await Task.Delay(700);
        {
            var rtb = new RenderTargetBitmap((int)(ActualWidth * 1.5), (int)(ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
            rtb.Render((Visual)Content);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using var fs = File.Create(Path.Combine(dir, "search.png"));
            enc.Save(fs);
        }
        // the automation editor
        CloseOverlay();
        Navigate("automations");
        await Task.Delay(600);
        if (PageHost.Content is AutomationsPage ap) ap.OpenNew();
        await Task.Delay(800);
        {
            var rtb = new RenderTargetBitmap((int)(ActualWidth * 1.5), (int)(ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
            rtb.Render((Visual)Content);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using var fs = File.Create(Path.Combine(dir, "automation-editor.png"));
            enc.Save(fs);
        }
        Application.Current.Shutdown();
    }

    static T? FindChild<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is T t) return t;
            if (FindChild<T>(c) is { } found) return found;
        }
        return null;
    }

    static ScrollViewer? FindScroll(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is ScrollViewer sv) return sv;
            if (FindScroll(c) is { } found) return found;
        }
        return null;
    }

    void Search_Click(object sender, RoutedEventArgs e) => OpenSearch();

    void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    void Close_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_closing && Motion.Enabled)
        {
            e.Cancel = true;
            _closing = true;
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180));
            a.Completed += (_, _) => Close();
            Root.BeginAnimation(OpacityProperty, a);
            Motion.Animate(RootScale, ScaleTransform.ScaleXProperty, 0.985, 180);
            Motion.Animate(RootScale, ScaleTransform.ScaleYProperty, 0.985, 180);
            return;
        }
        WidgetHost.CloseAll();
        GameOverlay.Shutdown();
        Elara.Deskspace.AnimatedWallpaper.Shutdown();
        Stretched.Shutdown();
        FrameMonitor.Shutdown();
        base.OnClosing(e);
    }
}
