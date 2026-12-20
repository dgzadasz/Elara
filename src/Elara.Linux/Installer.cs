using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Elara.Core;
using Elara.UI;

namespace Elara.Installer;

/// <summary>The installer frame: step rail on the left, the current step on the right.</summary>
public abstract class SetupShell : ElaraWindow
{
    readonly string[] _steps;
    readonly StackPanel _rail = new();
    readonly ContentControl _page = new() { Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(200) }] };
    readonly StackPanel _footer = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 10 };

    protected SetupShell(string title, string[] steps)
    {
        _steps = steps;
        Title = title;
        Width = 900; Height = 600; CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Frame.ColumnDefinitions = new ColumnDefinitions("250,*");

        var left = new StackPanel { Margin = new Thickness(28, 30, 20, 0) };
        left.Children.Add(Ui.Row(new Image { Source = Ui.Res("Assets/logo.png"), Width = 24, Height = 24 }, Ui.Raw("ELARA", "h3", new Thickness(10, 0, 0, 0))));
        left.Children.Add(Ui.Text(title, "small", new Thickness(34, 2, 0, 30)));
        left.Children.Add(_rail);
        Frame.Children.Add(new Border { Background = Ui.Hex("#0D0D0F"), Child = left });

        var right = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        right.Children.Add(TitleBar(maximize: false));
        _page.Margin = new Thickness(44, 0, 44, 0);
        Grid.SetRow(_page, 1);
        right.Children.Add(_page);
        _footer.Margin = new Thickness(44, 0, 44, 32);
        Grid.SetRow(_footer, 2);
        right.Children.Add(_footer);
        Grid.SetColumn(right, 1);
        Frame.Children.Add(right);
    }

    protected void Show(int step, Control content)
    {
        _rail.Children.Clear();
        for (int i = 0; i < _steps.Length; i++)
        {
            var dot = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = Ui.Hex(i < step ? "#8E8E96" : i == step ? "#F4F4F5" : "#2A2A30"), Margin = new Thickness(0, 0, 14, 0) };
            var t = Ui.Text(_steps[i], "body");
            t.Foreground = Ui.Brush(i == step ? "TextBrush" : i < step ? "MutedBrush" : "FaintBrush");
            _rail.Children.Add(Ui.Row(dot, t).Also(r => r.Margin = new Thickness(6, 0, 0, 16)));
        }
        _page.Opacity = 0;
        _page.Content = new ScrollViewer { Content = content };
        Dispatcher.UIThread.Post(() => _page.Opacity = 1, DispatcherPriority.Background);
    }

    protected void Footer(params Control[] buttons)
    {
        _footer.Children.Clear();
        foreach (var b in buttons) _footer.Children.Add(b);
    }

    protected static StackPanel Heading(string title, string text) => Ui.Stack(Ui.Text(title, "h2"), Ui.Text(text, "muted", new Thickness(0, 8, 0, 24)));

    protected static Grid Option(string title, string desc, bool value, Action<bool> set) => Ui.Setting(title, desc, Ui.Switch(value, set));

    protected static (ProgressBar Bar, TextBlock Text, StackPanel Panel) Progress()
    {
        var bar = new ProgressBar { Minimum = 0, Maximum = 1, Margin = new Thickness(0, 30, 0, 12) };
        var text = Ui.Text("", "muted");
        return (bar, text, Ui.Stack(bar, text));
    }

    protected async Task CaptureSteps(string dir, string prefix, params Action[] steps)
    {
        int i = 1;
        foreach (var s in steps)
        {
            s();
            await Task.Delay(700);
            Snapshot(Path.Combine(dir, $"{prefix}-{i++}.png"));
        }
        Close();
    }
}

public sealed class SetupWindow : SetupShell
{
    static readonly string[] Steps = ["Welcome", "Options", "Requirements", "Install", "Finish"];
    readonly InstallOptions _o = new();

    public SetupWindow() : base(L.T("Setup"), Steps.Select(L.T).ToArray())
    {
        Welcome();
        Opened += async (_, _) =>
        {
            if (Program.CaptureDir is { } dir)
                await CaptureSteps(dir, "setup", Welcome, Options, Requirements, () => Done(true));
        };
    }

    void Welcome()
    {
        var inv = Setup.Installed();
        var body = Heading(L.F("ELARA {0} for Linux", AppInfo.V), L.T("Personalize your desktop and see all your peripherals in one place. ELARA installs for your user only and never needs root."));
        var cancel = Ui.Ghost("Cancel", Close);
        if (inv is null)
        {
            body.Children.Add(Ui.Group(
                Ui.Setting("Where", Setup.Dir, null, Ic.Folder),
                Ui.Setting("What it adds", L.T("A launcher in ~/.local/bin, a menu entry and an icon. Only what you choose below."), null, Ic.Package),
                Ui.Setting("Undo", L.T("Uninstall removes exactly what was installed, listed in an inventory."), null, Ic.History)));
            Footer(cancel, Ui.Primary("Next", Options));
        }
        else
        {
            var cmp = Setup.Compare(inv.Version);
            var msg = cmp > 0 ? L.F("ELARA {0} is installed. This will update it to {1} and keep your settings.", inv.Version, AppInfo.V)
                    : cmp == 0 ? L.F("ELARA {0} is already installed.", inv.Version)
                    : L.F("A newer ELARA ({0}) is already installed. Nothing will be changed.", inv.Version);
            body.Children.Add(Ui.Notice(Ic.Info, msg, "InfoBrush"));
            var open = Ui.Ghost("Open ELARA", () => { Sh.Start(Setup.InstalledExe); Close(); });
            if (cmp > 0) Footer(cancel, Ui.Primary("Update", () => Run(update: true)));
            else if (cmp == 0) Footer(Ui.Ghost("Uninstall", () => { Sh.Start(Setup.InstalledExe, "--uninstall"); Close(); }), Ui.Ghost("Repair", Options), Ui.Primary("Open ELARA", () => { Sh.Start(Setup.InstalledExe); Close(); }));
            else Footer(cancel, open);
        }
        Show(0, body);
    }

    void Options()
    {
        var body = Heading(L.T("Options"), L.T("Choose what ELARA adds to your system. You can change these later in Settings."));
        body.Children.Add(Ui.Group(
            Option("Menu entry", "Find ELARA in your applications menu.", _o.MenuEntry, v => _o.MenuEntry = v),
            Option("Desktop shortcut", L.F("An icon in {0}.", Setup.DesktopFolder), _o.DesktopShortcut, v => _o.DesktopShortcut = v),
            Option("Start with the system", "ELARA opens minimized when you sign in, to keep widgets on screen.", _o.StartWithSystem, v => _o.StartWithSystem = v),
            Option("Check for updates automatically", "Once a day, from GitHub. Nothing installs without asking.", _o.AutoUpdates, v => _o.AutoUpdates = v)));
        Footer(Ui.Ghost("Back", Welcome), Ui.Primary("Next", Requirements));
        Show(1, body);
    }

    void Requirements()
    {
        var body = Heading(L.T("Requirements"), L.T("ELARA checked this computer."));
        var req = Setup.Requirements();
        body.Children.Add(Ui.Group(req.Select(r => (Control)Ui.Setting(r.Message, null, Ui.Icon(r.Ok ? Ic.Check : Ic.X, 16, r.Ok ? "GoodBrush" : "BadBrush")))));
        var pkg = Setup.VerifyPackage();
        body.Children.Add(Ui.Text(pkg switch { true => "The package matches its SHA-256 checksum.", false => "The package does NOT match its checksum. Download it again.", _ => "No checksum file next to the package; it will be checked after copying." },
            "muted", new Thickness(4, 14, 0, 0)));
        var next = Ui.Primary("Install", () => Run(update: false));
        next.IsEnabled = req.All(r => r.Ok) && pkg != false;
        Footer(Ui.Ghost("Back", Options), next);
        Show(2, body);
    }

    async void Run(bool update)
    {
        var (bar, text, panel) = Progress();
        var body = Heading(update ? L.T("Updating") : L.T("Installing"), L.T("This takes a few seconds."));
        body.Children.Add(panel);
        Footer();
        Show(3, body);
        var p = new Progress<(double V, string S)>(x => { bar.Value = x.V; text.Text = L.T(x.S); });
        try
        {
            if (update) await Setup.UpdateAsync(Paths.Exe, p);
            else await Setup.InstallAsync(_o, p);
            Done(true);
        }
        catch (Exception ex) { Log.Error("setup", ex); Done(false, ex.Message); }
    }

    void Done(bool ok, string? error = null)
    {
        if (!ok)
        {
            var b = Heading(L.T("Installation failed"), L.T("Everything that was done has been undone. Your system is as it was."));
            b.Children.Add(Ui.Notice(Ic.Alert, error ?? "", "BadBrush"));
            Footer(Ui.Ghost("Close", Close), Ui.Primary("Try again", Requirements));
            Show(4, b);
            return;
        }
        var body = Heading(L.T("ELARA is ready"), L.T("It's in your applications menu, and you can start it from a terminal with: elara"));
        bool open = true;
        body.Children.Add(Ui.Group(Option("Open ELARA now", "", true, v => open = v)));
        Footer(Ui.Primary("Finish", () => { if (open && Program.CaptureDir is null) Sh.Start(Setup.InstalledExe); Close(); }));
        Show(4, body);
    }
}

public sealed class UninstallWindow : SetupShell
{
    static readonly string[] Steps = ["Choose", "Review", "Remove", "Done"];
    UninstallMode _mode = UninstallMode.Normal;
    bool _restore;

    public UninstallWindow() : base(L.T("Uninstall"), Steps.Select(L.T).ToArray())
    {
        Closed += (_, _) => Program.CleanUpHandOff();
        Choose();
        Opened += async (_, _) =>
        {
            if (Program.CaptureDir is { } dir)
                await CaptureSteps(dir, "uninstall", Choose, () => { _mode = UninstallMode.Complete; Review(); });
        };
    }

    Control Card(UninstallMode mode, string title, string text)
    {
        var b = new ToggleButton { IsChecked = _mode == mode, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(20, 16), Margin = new Thickness(0, 0, 0, 12), CornerRadius = new CornerRadius(18) };
        b.Classes.Add("nav");
        b.Content = Ui.Stack(Ui.Text(title, "h3"), Ui.Text(text, "muted", new Thickness(0, 4, 0, 0)));
        b.Click += (_, _) => { _mode = mode; Choose(); };
        return b;
    }

    void Choose()
    {
        var body = Heading(L.T("Remove ELARA"), L.T("Choose how much to remove."));
        body.Children.Add(Card(UninstallMode.Normal, "Normal", "Removes the program, launcher, menu entry and shortcuts. Your settings, wallpapers and device images stay, ready for a reinstall."));
        body.Children.Add(Card(UninstallMode.Complete, "Complete", "Removes everything ELARA created on this computer, including settings, downloaded wallpapers, logs and cache."));
        if (Journal.Count > 0)
            body.Children.Add(Ui.Group(Option("Restore my desktop settings", L.F("Put back the {0} settings ELARA changed.", Journal.Count), _restore, v => _restore = v)));
        Footer(Ui.Ghost("Cancel", Close), Ui.Primary("Next", Review));
        Show(0, body);
    }

    void Review()
    {
        var body = Heading(L.T("Review"), L.T("These are the items that will be removed."));
        if (_mode == UninstallMode.Complete)
            body.Children.Add(Ui.Notice(Ic.Alert, L.T("You chose to remove ELARA completely. This will delete the files, settings and components that belong to the program on this computer."), "BadBrush"));
        var plan = Setup.Plan(_mode);
        body.Children.Add(Ui.Group(plan.Count == 0 ? [Ui.Setting("Nothing installed was found.", null, null)] : plan.Select(p => (Control)Ui.Setting(p, null, null, Directory.Exists(p) ? Ic.Folder : Ic.Package))));
        body.Children.Add(Ui.Text("ELARA never touches system files or files it didn't create.", "muted", new Thickness(4, 14, 0, 0)));
        var go = _mode == UninstallMode.Complete ? Ui.Danger(L.T("Remove everything"), Run) : Ui.Primary("Uninstall", Run);
        Footer(Ui.Ghost("Back", Choose), go);
        Show(1, body);
    }

    async void Run()
    {
        var (bar, text, panel) = Progress();
        bar.IsIndeterminate = true;
        text.Text = L.T("Removing…");
        var body = Heading(L.T("Removing ELARA"), "");
        body.Children.Add(panel);
        Footer();
        Show(2, body);
        var report = await Task.Run(() => Setup.Uninstall(_mode, _restore));
        var done = Heading(L.T("ELARA was removed"), _mode == UninstallMode.Complete ? L.T("Nothing of ELARA is left on this computer.") : L.T("Your settings were kept for a future reinstall."));
        done.Children.Add(Ui.Group(report.Take(40).Select(r => (Control)Ui.Raw(r, "small", new Thickness(0, 8)))));
        Footer(Ui.Primary("Close", Close));
        Show(3, done);
    }
}
