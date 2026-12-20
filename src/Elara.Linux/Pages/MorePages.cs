using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Elara.Core;
using Elara.UI;

namespace Elara.Pages;

public sealed class OverviewPage : PageBase
{
    public OverviewPage() : base("OVERVIEW", L.F("Good {0}", DateTime.Now.Hour switch { < 12 => L.T("morning"), < 18 => L.T("afternoon"), _ => L.T("evening") }), "Your desktop and your devices at a glance.")
    {
        DeviceScan.Changed += OnChanged;
        DetachedFromVisualTree += (_, _) => DeviceScan.Changed -= OnChanged;
        Start();
    }

    void OnChanged() => Avalonia.Threading.Dispatcher.UIThread.Post(Rebuild);

    protected override void Build()
    {
        if (OperatingSystem.IsLinux() && Setup.Installed() is null && !Updates.IsAppImage)
            Add(Ui.Surface(Grid2(Ui.Stack(Ui.Text("ELARA is not installed", "h3"), Ui.Text("Install it to get a menu entry, a launcher and automatic updates. Nothing needs root.", "muted", new Thickness(0, 4, 0, 0))),
                Ui.Primary("Install…", () => Sh.Start(Paths.Exe, "--setup")))).Also(b => b.Margin = new Thickness(0, 0, 0, 18)));

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,24,*") };
        // desktop card
        var wp = DesktopEnv.Wallpaper;
        var desk = Ui.Stack(Ui.Text("DESKTOP", "label"), Ui.Raw(DesktopEnv.Distro, "h2", new Thickness(0, 8, 0, 2)), Ui.Raw($"{DesktopEnv.Name} · {DesktopEnv.Session}", "muted"));
        if (wp is not null && File.Exists(wp)) desk.Children.Add(Ui.RemotePicture(() => Task.FromResult<string?>(wp), 800, 170).Also(p => p.Margin = new Thickness(0, 18, 0, 0)));
        desk.Children.Add(Ui.Row(Ui.Ghost("Wallpapers", () => MainWindow.Current?.Navigate("wallpapers"), Ic.Image), Ui.Ghost("Themes", () => MainWindow.Current?.Navigate("themes"), Ic.Palette).Also(b => b.Margin = new Thickness(10, 0, 0, 0)))
            .Also(r => r.Margin = new Thickness(0, 18, 0, 0)));
        grid.Children.Add(Ui.Surface(desk));

        // devices card
        var devs = DeviceScan.Last;
        var dc = Ui.Stack(Ui.Text("DEVICES", "label"), Ui.Raw(L.F("{0} connected", devs.Count), "h2", new Thickness(0, 8, 0, 12)));
        foreach (var d in devs.Take(5))
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("48,*,Auto"), Margin = new Thickness(0, 6) };
            row.Children.Add(DeviceUi.Picture(d, 34, true));
            var name = Ui.Raw(d.Title, "body").Also(t => { t.Margin = new Thickness(10, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center; t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; });
            Grid.SetColumn(name, 1); row.Children.Add(name);
            if (d.Battery is { } b) row.Children.Add(Ui.Raw($"{b}%", "small").Also(t => { Grid.SetColumn(t, 2); t.VerticalAlignment = VerticalAlignment.Center; }));
            dc.Children.Add(row);
        }
        if (devs.Count == 0) dc.Children.Add(Ui.Text("No peripherals found yet.", "muted"));
        dc.Children.Add(Ui.Ghost("My Devices", () => MainWindow.Current?.Navigate("mydevices"), Ic.Mouse).Also(b => { b.Margin = new Thickness(0, 14, 0, 0); b.HorizontalAlignment = HorizontalAlignment.Left; }));
        var right = Ui.Surface(dc);
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);
        Add(grid);

        Add(Ui.Section("QUICK ACTIONS"));
        var lap = DeviceScan.Laptop();
        var (used, total) = SystemStats.Memory();
        Add(Ui.Group(
            Ui.Setting("Dark mode", null, DesktopEnv.DarkMode is { } dm ? Ui.Switch(dm, on => DesktopEnv.SetDark(on)) : G.Unavailable(), Ic.Moon),
            Ui.Setting("Battery", lap is null ? L.T("No battery") : $"{lap.Percent}% · {L.T(lap.State)}", Ui.Link("Open", () => MainWindow.Current?.Navigate("battery")), Ic.Battery),
            Ui.Setting("Memory", total > 0 ? $"{used:0.0} / {total:0} GB" : "—", null, Ic.Memory),
            Ui.Setting("Restore", Journal.Count == 0 ? L.T("Nothing changed yet") : L.F("{0} changes recorded", Journal.Count), Ui.Link("Open", () => MainWindow.Current?.Navigate("desktop")), Ic.History)));
    }

    static Grid Grid2(Control left, Control right)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        g.Children.Add(left);
        Grid.SetColumn(right, 1);
        g.Children.Add(right);
        return g;
    }
}

public sealed class CommunityPage : PageBase
{
    readonly string _glyph, _emptyTitle, _emptyText;
    readonly (string Text, string Key) _link;

    CommunityPage(string title, string subtitle, string glyph, string emptyTitle, string emptyText, (string, string) link) : base("COMMUNITY", title, subtitle)
    {
        _glyph = glyph; _emptyTitle = emptyTitle; _emptyText = emptyText; _link = link;
        Start();
    }

    public static CommunityPage Themes() => new("Themes", "Looks made by other people.", Ic.Palette, "Community themes are coming",
        "They will use the same safe format as ELARA's own themes, with a full undo. Meanwhile, the ten built-in themes are in Themes.", ("Open Themes", "themes"));

    public static CommunityPage Widgets() => new("Widgets", "Widgets made by other people.", Ic.Grid, "Community widgets are coming",
        "They will use the documented, sandboxed widget format, so a shared widget can never run code on your PC. Meanwhile, the built-in widgets are in Widget Studio.", ("Open Widget Studio", "widgets"));

    public static CommunityPage Wallpapers() => new("Wallpapers", "Wallpapers shared by other people, credited to their authors.", Ic.Image, "Community wallpapers are coming",
        "Every image will carry its author and license. Until then, import your own images in Wallpaper Studio.", ("Open Wallpaper Studio", "wallpapers"));

    protected override void Build() => Add(Ui.Surface(Ui.Stack(
        Ui.Icon(_glyph, 28, "FaintBrush").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center),
        Ui.Text(_emptyTitle, "h3", new Thickness(0, 16, 0, 6)).Also(t => t.TextAlignment = TextAlignment.Center),
        Ui.Text(_emptyText, "muted").Also(t => { t.TextAlignment = TextAlignment.Center; t.MaxWidth = 560; }),
        Ui.Ghost(_link.Text, () => MainWindow.Current?.Navigate(_link.Key)).Also(b => { b.HorizontalAlignment = HorizontalAlignment.Center; b.Margin = new Thickness(0, 20, 0, 0); })), new Thickness(40, 60)));
}

public sealed class GeneralPage : PageBase
{
    public GeneralPage() : base("SETTINGS", "General", "Language, startup, installation and your data.") => Start();

    protected override void Build()
    {
        var s = Settings.Current;
        var langs = new List<string> { L.F("Automatic · {0}", L.All.First(l => l.Code == L.SystemCode()).Name) };
        langs.AddRange(L.All.Select(l => l.Name));
        var box = new ComboBox { ItemsSource = langs, SelectedIndex = s.Language == "auto" ? 0 : Math.Max(0, L.All.FindIndex(l => l.Code == s.Language) + 1), MaxDropDownHeight = 420 };
        box.SelectionChanged += (_, _) =>
        {
            s.Language = box.SelectedIndex <= 0 ? "auto" : L.All[box.SelectedIndex - 1].Code;
            s.Save();
            L.Apply(s.Language);
            MainWindow.Current?.Toast(L.T("Language changed. Restart ELARA to apply it everywhere."));
            MainWindow.Current?.Refresh();
        };
        Add(Ui.Section("LANGUAGE"));
        Add(Ui.Group(Ui.Setting("Language", "ELARA follows your system language until you choose one.", box, Ic.Grid)));

        var inv = Setup.Installed();
        Add(Ui.Section("STARTUP"));
        Add(Ui.Group(Ui.Setting("Start with the system", inv is null ? "Install ELARA first." : "ELARA opens minimized when you sign in.",
            Ui.Switch(s.StartWithSystem, on => Setup.SetAutostart(on), inv is not null), Ic.Power)));

        Add(Ui.Section("INSTALLATION"));
        if (inv is not null)
            Add(Ui.Group(
                Ui.Setting(L.F("Installed version {0}", inv.Version), Setup.Dir, null, Ic.Package),
                Ui.Setting("Uninstall ELARA", "Choose between keeping your settings or removing everything ELARA created.", Ui.Ghost("Uninstall…", () => Sh.Start(Setup.InstalledExe, "--uninstall")), Ic.Trash)));
        else
            Add(Ui.Group(Ui.Setting("Not installed", Updates.IsAppImage ? "Running as an AppImage. Install to add a menu entry and launcher." : "Running from a downloaded file.",
                Ui.Primary("Install…", () => Sh.Start(Paths.Exe, "--setup")), Ic.Package)));

        Add(Ui.Section("DATA"));
        Add(Ui.Group(
            Ui.Setting("Your data", Paths.Data, Ui.Ghost("Open folder", () => Sh.Open(Paths.Data), Ic.Folder), Ic.Folder),
            Ui.Setting("Settings", Paths.Config, Ui.Ghost("Open folder", () => Sh.Open(Paths.Config), Ic.Folder), Ic.Settings)));
    }
}

public sealed class AppearancePage : PageBase
{
    public AppearancePage() : base("SETTINGS", "Appearance", "How ELARA itself looks and moves.") => Start();

    protected override void Build()
    {
        var s = Settings.Current;
        Add(Ui.Group(
            Ui.Setting("Reduce motion", "Pages appear without sliding or fading.", Ui.Switch(s.ReduceMotion, on => { s.ReduceMotion = on; s.Save(); }), Ic.Sparkles),
            Ui.Setting("Style", "ELARA uses its own monochrome dark style on every desktop.", Ui.Pill("Dark", "SoftBrush", "#16FFFFFF"), Ic.Moon)));
    }
}

public sealed class IntegrationsPage : PageBase
{
    static readonly HashSet<string> Busy = [];
    static string _status = "";

    public IntegrationsPage() : base("SETTINGS", "Integrations", "Tools that do what your desktop doesn't expose. Install, open or remove them from here, or let ELARA handle the same job itself.") => Start();

    protected override void Build()
    {
        var list = Integrations.Detect();
        if (!Integrations.FlatpakAvailable)
            Add(Ui.Notice(Ic.Alert, L.T("Flatpak is not installed, so installs open each app's Flathub page instead. Most distributions install it with their package manager (for example: sudo apt install flatpak).")));
        var rows = new List<Control>();
        foreach (var it in list)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 16) };
            bool busy = Busy.Contains(it.AppId);
            var state = busy ? Ui.Pill("Working…", "InfoBrush", "#149DB4FF") : it.Installed ? Ui.Pill("Installed", "GoodBrush", "#1486E3AE") : Ui.Pill("Not installed", "FaintBrush", "#0FFFFFFF");
            state.Margin = new Thickness(10, 0, 0, 0);
            var left = Ui.Stack(Ui.Row(Ui.Raw(it.Name, "body"), state), Ui.Raw($"{L.T(it.Purpose)} · {it.Publisher}", "muted", new Thickness(0, 3, 0, 0)),
                Ui.Link(L.F(it.Installed ? "Configure with ELARA: {0}  →" : "Use ELARA instead: {0}  →", L.T(it.RouteLabel)), () => MainWindow.Current?.Navigate(it.Route)).Also(b => { b.Margin = new Thickness(0, 8, 0, 0); b.HorizontalAlignment = HorizontalAlignment.Left; }));
            left.Margin = new Thickness(0, 0, 24, 0);
            g.Children.Add(left);
            var actions = Ui.Row();
            if (it.Installed)
            {
                actions.Children.Add(Ui.Primary("Open", () => Integrations.Open(it)));
                actions.Children.Add(Ui.Ghost("Uninstall", async () => await Do(it, false)).Also(b => { b.Margin = new Thickness(10, 0, 0, 0); b.IsEnabled = !busy; }));
            }
            else if (Integrations.FlatpakAvailable) actions.Children.Add(Ui.Primary("Install", async () => await Do(it, true)).Also(b => b.IsEnabled = !busy));
            else actions.Children.Add(Ui.Ghost("Get it  ↗", () => Sh.Open(it.Page)));
            Grid.SetColumn(actions, 1);
            g.Children.Add(actions);
            rows.Add(g);
        }
        Add(Ui.Group(rows));
        if (_status.Length > 0) Add(Ui.Raw(_status, "muted", new Thickness(4, 16, 0, 0)));
        Add(Ui.Text("Installs come from Flathub through Flatpak, for your user only and only after you confirm. These are third-party programs: ELARA does not change what they do.", "muted", new Thickness(4, 16, 0, 0)));
    }

    async Task Do(Integration it, bool install)
    {
        if (MainWindow.Current is not { } w) return;
        var ok = install
            ? await w.ConfirmAsync(L.F("Install {0}?", it.Name), L.F("{0} by {1} is installed from Flathub with Flatpak, for your user only. It is a separate program with its own settings.", it.Name, it.Publisher), L.T("Install"))
            : await w.ConfirmAsync(L.F("Uninstall {0}?", it.Name), L.F("{0} is removed with Flatpak. ELARA's own settings are not affected.", it.Name), L.T("Uninstall"));
        if (!ok) return;
        Busy.Add(it.AppId);
        _status = L.F(install ? "Installing {0}…" : "Removing {0}…", it.Name);
        Rebuild();
        try
        {
            var code = install ? await Integrations.InstallAsync(it) : await Integrations.UninstallAsync(it);
            var now = Integrations.Detect().First(x => x.AppId == it.AppId).Installed;
            _status = now == install ? L.F(install ? "{0} was installed." : "{0} was removed.", it.Name) : L.F("{0} did not finish (code {1}). Details are in the log.", it.Name, code);
        }
        catch (Exception ex) { _status = ex.Message; Log.Error("integration", ex); }
        finally { Busy.Remove(it.AppId); Rebuild(); }
    }
}

public sealed class UpdatesPage : PageBase
{
    static string _status = "";
    static bool _busy;
    static double _progress = -1;

    public UpdatesPage() : base("SETTINGS", "Updates", "ELARA checks GitHub Releases. Nothing is downloaded or installed until you confirm.") => Start();

    protected override void Build()
    {
        var s = Settings.Current;
        var r = Updates.Available;
        Add(Ui.Stack(Ui.Text("INSTALLED", "label"), Ui.Raw($"ELARA {AppInfo.V}", "title", new Thickness(0, 8, 0, 0)),
            Ui.Raw(r is not null ? L.F("Version {0} is available.", r.Version.ToString(3)) : s.LastUpdateCheck is { } t ? L.F("Last checked {0}.", t.ToString("dd/MM HH:mm")) : L.T("Not checked yet."), "muted", new Thickness(0, 6, 0, 0))));
        var buttons = Ui.Row(Ui.Primary(_busy ? "Working…" : "Check now", async () => await Check()).Also(b => b.IsEnabled = !_busy));
        if (r is not null) buttons.Children.Add(Ui.Ghost(L.F("Install {0}", r.Version.ToString(3)), async () => await Install(r)).Also(b => { b.Margin = new Thickness(10, 0, 0, 0); b.IsEnabled = !_busy; }));
        buttons.Margin = new Thickness(0, 20, 0, 0);
        Add(buttons);
        if (_progress >= 0) Add(new ProgressBar { Minimum = 0, Maximum = 1, Value = _progress, Width = 420, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 16, 0, 0) });
        if (_status.Length > 0) Add(Ui.Raw(_status, "muted", new Thickness(0, 12, 0, 0)));
        Add(Ui.Section("OPTIONS"));
        Add(Ui.Group(Ui.Setting("Check automatically", "Once a day, when ELARA opens.", Ui.Switch(s.AutoUpdates, on => { s.AutoUpdates = on; s.Save(); }), Ic.Refresh)));
        Add(Ui.Text("Every download is checked against the SHA-256 published with the release. A backup of the current version is kept, and restored if the update fails.", "muted", new Thickness(4, 16, 0, 0)));
    }

    async Task Check()
    {
        _busy = true; _status = L.T("Checking…"); Rebuild();
        try
        {
            var r = await Updates.CheckAsync();
            _status = r is null ? L.T("No Linux build was found in the latest release.") : Updates.Available is null ? L.T("You have the latest version.") : L.F("Version {0} is available.", r.Version.ToString(3));
        }
        catch (Exception ex) { _status = L.F("Could not check: {0}", ex.Message); }
        finally { _busy = false; Rebuild(); }
    }

    async Task Install(LinuxRelease r)
    {
        if (MainWindow.Current is not { } w) return;
        if (!await w.ConfirmAsync(L.F("Install ELARA {0}?", r.Version.ToString(3)), L.T("ELARA downloads the update, checks its SHA-256, installs it and restarts. Your settings are kept."), L.T("Install"))) return;
        _busy = true; _progress = 0; _status = L.T("Downloading…"); Rebuild();
        try
        {
            var file = await Updates.DownloadAsync(r, new Progress<double>(v => { _progress = v; Rebuild(); }));
            _status = L.T("Installing…"); Rebuild();
            await Updates.ApplyAsync(file, new Progress<(double, string)>(_ => { }));
            Updates.Relaunch();
            w.Close();
        }
        catch (Exception ex) { _status = ex.Message; _progress = -1; Log.Error("update", ex); }
        finally { _busy = false; Rebuild(); }
    }
}
