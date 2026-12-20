using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Elara.Core;
using Elara.UI;

namespace Elara.Setup;

/// <summary>
/// Frame shared by the installer, the updater and the uninstaller: the same surfaces, type, motion and
/// buttons as the app itself. Left: logo and the list of steps. Right: the current step.
/// </summary>
public abstract class SetupShell : Window
{
    readonly StackPanel _steps = new();
    readonly ContentControl _host = new();
    readonly TranslateTransform _hostShift = new();
    readonly Border _stepMarker = new() { Width = 3, Height = 18, CornerRadius = new CornerRadius(2), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    readonly TranslateTransform _markerY = new();
    protected readonly StackPanel Footer = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    protected readonly TextBlock FooterNote = new() { FontSize = 12, Foreground = Ui.Brush("FaintBrush"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly string[] _stepNames;
    int _current = -1;
    protected bool CloseAllowed = true;

    protected SetupShell(string[] steps)
    {
        _stepNames = steps;
        Title = "ELARA Setup";
        Width = 900;
        Height = 600;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = Ui.Res<FontFamily>("UiFont");
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        try { Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/elara.ico")); } catch { }

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });
        root.ColumnDefinitions.Add(new ColumnDefinition());

        // left rail
        var rail = new Grid { Margin = new Thickness(34, 34, 20, 30) };
        rail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rail.RowDefinitions.Add(new RowDefinition());
        rail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var brand = Ui.Row(new Image { Source = new BitmapImage(new Uri("pack://application:,,,/Assets/logo.png")), Width = 30, Height = 30 },
                           new TextBlock { Text = "ELARA", FontFamily = Ui.Res<FontFamily>("DisplayFont"), FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = Ui.Brush("TextBrush"), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        rail.Children.Add(brand);
        var stepsHost = new Grid { Margin = new Thickness(0, 46, 0, 0) };
        _stepMarker.RenderTransform = _markerY;
        _stepMarker.Opacity = 0;
        stepsHost.Children.Add(_steps);
        stepsHost.Children.Add(_stepMarker);
        for (int i = 0; i < steps.Length; i++)
            _steps.Children.Add(new TextBlock { Text = steps[i], FontSize = 13, Height = 32, Padding = new Thickness(16, 7, 0, 0), Foreground = Ui.Brush("FaintBrush") });
        Grid.SetRow(stepsHost, 1);
        rail.Children.Add(stepsHost);
        var ver = Ui.Text($"Version {SetupEngine.CurrentLabel}", "Muted");
        ver.Foreground = Ui.Brush("FaintBrush");
        Grid.SetRow(ver, 2);
        rail.Children.Add(ver);
        root.Children.Add(rail);

        // content panel: one raised surface
        var panel = new Grid();
        panel.RowDefinitions.Add(new RowDefinition());
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _host.RenderTransform = _hostShift;
        _host.Margin = new Thickness(44, 46, 44, 10);
        panel.Children.Add(_host);
        var foot = new Grid { Margin = new Thickness(44, 0, 30, 28) };
        foot.ColumnDefinitions.Add(new ColumnDefinition());
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        foot.Children.Add(FooterNote);
        Grid.SetColumn(Footer, 1);
        foot.Children.Add(Footer);
        Grid.SetRow(foot, 1);
        panel.Children.Add(foot);
        var surface = new Border { Style = Ui.Res<Style>("Surface"), Padding = new Thickness(0), Margin = new Thickness(0, 14, 14, 14), Child = panel };
        Grid.SetColumn(surface, 1);
        root.Children.Add(surface);

        var close = new Button { Content = "\uE8BB", Style = Ui.Res<Style>("CaptionButton"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 22, 26, 0), Width = 36, Height = 30, FontSize = 10 };
        close.Click += (_, _) => TryClose();
        Grid.SetColumn(close, 1);
        root.Children.Add(close);

        var frame = new Border
        {
            CornerRadius = new CornerRadius(28), Margin = new Thickness(18),
            Background = new SolidColorBrush(Color.FromRgb(10, 10, 11)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)), BorderThickness = new Thickness(1),
            Effect = AppSettings.Current.ReduceEffects ? null : (System.Windows.Media.Effects.Effect)Ui.Res<object>("SoftShadow"),
            Child = root,
        };
        frame.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource is not TextBox) try { DragMove(); } catch { } };
        Content = frame;
        Width += 36;
        Height += 36;

        Loc.Watch(frame);
        frame.FlowDirection = Loc.Current.Rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        Opacity = 0;
        Loaded += (_, _) =>
        {
            if (Motion.Enabled) { BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(320))); }
            else Opacity = 1;
        };
    }

    protected virtual void TryClose() { if (CloseAllowed) Close(); }

    /// <summary>Moves the step marker and swaps the content with a short slide.</summary>
    protected void Show(int step, UIElement content, int direction = 1)
    {
        if (step >= 0 && step < _stepNames.Length && step != _current)
        {
            for (int i = 0; i < _steps.Children.Count; i++)
            {
                var t = (TextBlock)_steps.Children[i];
                t.Foreground = Ui.Brush(i == step ? "TextBrush" : i < step ? "MutedBrush" : "FaintBrush");
                t.FontWeight = i == step ? FontWeights.SemiBold : FontWeights.Normal;
            }
            var y = step * 32 + 7;
            if (_current < 0 || !Motion.Enabled) { _markerY.Y = y; _stepMarker.Opacity = 1; }
            else _markerY.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, TimeSpan.FromMilliseconds(340)) { EasingFunction = Motion.InOut });
            _current = step;
        }
        _host.Content = content;
        if (Motion.Enabled)
        {
            _host.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = Motion.Out });
            _hostShift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(18 * direction, 0, TimeSpan.FromMilliseconds(380)) { EasingFunction = Motion.Out });
        }
    }

    protected void SetFooter(string note, params Button[] buttons)
    {
        FooterNote.Text = note;
        Footer.Children.Clear();
        for (int i = 0; i < buttons.Length; i++)
        {
            if (i > 0) buttons[i].Margin = new Thickness(10, 0, 0, 0);
            Footer.Children.Add(buttons[i]);
        }
    }

    // ---- shared pieces ----------------------------------------------------------------------

    protected static StackPanel Heading(string eyebrow, string title, string text)
    {
        var sp = new StackPanel();
        if (eyebrow.Length > 0) sp.Children.Add(Ui.Text(eyebrow, "Label", new Thickness(0, 0, 0, 12)));
        var t = Ui.Text(title, "PageTitle");
        t.FontSize = 30;
        sp.Children.Add(t);
        if (text.Length > 0) sp.Children.Add(Ui.Text(text, "PageSubtitle"));
        return sp;
    }

    protected static Grid Option(string title, string text, CheckBox toggle)
    {
        var g = new Grid { Margin = new Thickness(0, 0, 0, 2) };
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(Ui.Stack(Ui.Text(title, "Body"), Ui.Text(text, "Muted", new Thickness(0, 2, 0, 0))).Spaced(new Thickness(0, 11, 20, 11)));
        Grid.SetColumn(toggle, 1);
        g.Children.Add(toggle);
        return g;
    }

    /// <summary>Selectable card used for choices like the uninstall level.</summary>
    protected static Border Choice(string title, string text, bool selected, Action pick)
    {
        var dot = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(selected ? 5 : 1.5), BorderBrush = Ui.Brush(selected ? "TextBrush" : "FaintBrush"), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 16, 0) };
        var row = new DockPanel();
        DockPanel.SetDock(dot, Dock.Left);
        row.Children.Add(dot);
        row.Children.Add(Ui.Stack(Ui.Text(title, "H2"), Ui.Text(text, "Muted", new Thickness(0, 4, 0, 0))));
        var card = new Border
        {
            CornerRadius = new CornerRadius(18), Padding = new Thickness(20, 16, 20, 16), Margin = new Thickness(0, 0, 0, 10),
            Background = new SolidColorBrush(Color.FromArgb(selected ? (byte)0x16 : (byte)0x08, 255, 255, 255)), Child = row,
        };
        Blocks.OnClick(card, pick);
        return card;
    }

    /// <summary>Thin progress track whose fill glides to each new value.</summary>
    protected sealed class ProgressTrack : Grid
    {
        readonly Border _fill = new() { CornerRadius = new CornerRadius(3), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        readonly Border _sheen = new() { CornerRadius = new CornerRadius(3), Width = 120, HorizontalAlignment = HorizontalAlignment.Left, Opacity = 0 };
        double _value;

        public ProgressTrack()
        {
            Height = 6;
            Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(0x1A, 255, 255, 255)) });
            Children.Add(_fill);
            _sheen.Background = new LinearGradientBrush(Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0x70, 255, 255, 255), 0) { GradientStops = { new GradientStop(Color.FromArgb(0, 255, 255, 255), 1) } };
            _sheen.RenderTransform = new TranslateTransform();
            Children.Add(_sheen);
            ClipToBounds = true;
            SizeChanged += (_, _) => Apply(false);
        }

        public double Value { get => _value; set { _value = Math.Clamp(value, 0, 1); Apply(true); } }

        public bool Busy
        {
            set
            {
                var tt = (TranslateTransform)_sheen.RenderTransform;
                if (value && Motion.Enabled)
                {
                    _sheen.Opacity = 1;
                    tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-140, Math.Max(300, ActualWidth) + 20, TimeSpan.FromMilliseconds(1300)) { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Motion.InOut });
                }
                else { tt.BeginAnimation(TranslateTransform.XProperty, null); _sheen.Opacity = 0; }
            }
        }

        void Apply(bool animate)
        {
            var w = ActualWidth * _value;
            if (animate && Motion.Enabled) _fill.BeginAnimation(WidthProperty, new DoubleAnimation(w, TimeSpan.FromMilliseconds(420)) { EasingFunction = Motion.Out });
            else { _fill.BeginAnimation(WidthProperty, null); _fill.Width = w; }
        }
    }

    protected static StackPanel CheckList(IEnumerable<(string Title, bool Ok, string Detail)> rows)
    {
        var sp = new StackPanel();
        foreach (var (title, ok, detail) in rows)
        {
            var mark = Ui.Icon(ok ? "\uE73E" : "\uE711", 13, ok ? "GoodBrush" : "BadBrush");
            mark.VerticalAlignment = VerticalAlignment.Top;
            mark.Margin = new Thickness(0, 3, 14, 0);
            var row = Ui.Row(mark, Ui.Stack(Ui.Text(title, "Body"), Ui.Text(detail, "Muted", new Thickness(0, 2, 0, 0))));
            row.Margin = new Thickness(0, 0, 0, 14);
            sp.Children.Add(row);
        }
        return sp;
    }

    protected void Restart(string args, bool elevated)
    {
        try
        {
            Process.Start(new ProcessStartInfo(SetupEngine.SelfPath, args) { UseShellExecute = true, Verb = elevated ? "runas" : "" });
            CloseAllowed = true;
            Close();
        }
        catch (System.ComponentModel.Win32Exception) { /* the user said no to the permission prompt */ }
    }

    /// <summary>For documentation screenshots: renders the window as it is now.</summary>
    protected void Snapshot(string name)
    {
        if (App.CaptureDir is null) return;
        UpdateLayout();
        var root = (FrameworkElement)Content;
        var dpi = VisualTreeHelper.GetDpi(this);
        var bmp = new RenderTargetBitmap((int)(root.ActualWidth * dpi.DpiScaleX) + 36, (int)(root.ActualHeight * dpi.DpiScaleY) + 36, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
        bmp.Render(root);
        Directory.CreateDirectory(App.CaptureDir);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(Path.Combine(App.CaptureDir, name + ".png"));
        enc.Save(fs);
    }
}

/// <summary>The installer. Also handles "already installed" (update, reinstall, open) so ELARA is never installed twice.</summary>
public sealed class InstallWindow : SetupShell
{
    static readonly string[] Steps = ["Welcome", "About ELARA", "Location", "Options", "Requirements", "Files", "Install", "Shortcuts", "Finish"];
    readonly InstallOptions _o = new();
    readonly InstalledProduct? _existing = SetupEngine.Detect();
    bool _launch = true;

    public InstallWindow(InstallScope? scope = null) : base(Steps)
    {
        Title = "ELARA Setup";
        if (scope is { } s) { _o.Scope = s; _o.Directory = SetupEngine.DefaultDirectory(s); }
        Loaded += async (_, _) =>
        {
            Welcome();
            if (App.CaptureDir is not null) await CaptureTour();
        };
    }

    void Welcome()
    {
        var hero = new StackPanel();
        hero.Children.Add(Ui.Text("YOUR WINDOWS. YOUR EXPERIENCE.", "Label", new Thickness(0, 0, 0, 16)));
        var t = Ui.Text("Welcome to ELARA", "Display");
        t.FontSize = 42;
        hero.Children.Add(t);
        hero.Children.Add(Ui.Text("Personalize your desktop and see every device you plug in, from one quiet place. Setup takes less than a minute.", "PageSubtitle"));

        if (_existing is null)
        {
            hero.Children.Add(Ui.Text("ELARA is not installed on this PC yet.", "Muted", new Thickness(0, 34, 0, 0)));
            Show(0, hero);
            SetFooter("", Ui.Ghost("Cancel", TryClose), Ui.Primary("Get started", About));
            return;
        }

        var cmp = SetupEngine.Compare(SetupEngine.Current, _existing.Version);
        var where = $"Installed in {_existing.Directory}";
        if (cmp > 0)
        {
            hero.Children.Add(Status("\uE895", $"ELARA {_existing.Version.ToString(3)} is installed", $"This updates it to {SetupEngine.CurrentLabel}. Your settings, themes, wallpapers and restore points stay as they are.\n{where}"));
            Show(0, hero);
            SetFooter("", Ui.Ghost("Cancel", TryClose), Ui.Primary($"Update to {SetupEngine.CurrentLabel}", () => _ = RunUpdate()));
        }
        else if (cmp == 0)
        {
            hero.Children.Add(Status("\uE73E", $"ELARA {_existing.Version.ToString(3)} is already installed", $"{where}. You can open it, repair it by copying the program files again, or remove it."));
            Show(0, hero);
            SetFooter("", Ui.Ghost("Uninstall…", () => Restart("--uninstall", false, _existing.ExePath)), Ui.Ghost("Repair", () => _ = RunUpdate()), Ui.Primary("Open ELARA", () => { Launch(_existing.ExePath); Close(); }));
        }
        else
        {
            hero.Children.Add(Status("\uE7BA", $"A newer ELARA is installed ({_existing.Version.ToString(3)})", $"This setup has {SetupEngine.CurrentLabel}, which is older. Nothing will be changed. {where}."));
            Show(0, hero);
            SetFooter("", Ui.Ghost("Close", TryClose), Ui.Primary("Open ELARA", () => { Launch(_existing.ExePath); Close(); }));
        }
    }

    static Border Status(string glyph, string title, string text)
    {
        var row = Ui.Row(Ui.IconTile(glyph, 40), Ui.Stack(Ui.Text(title, "H2"), Ui.Text(text, "Muted", new Thickness(0, 4, 0, 0))).Spaced(new Thickness(16, 0, 0, 0)));
        ((FrameworkElement)row.Children[1]).MaxWidth = 470;
        return new Border { CornerRadius = new CornerRadius(18), Background = new SolidColorBrush(Color.FromArgb(0x0C, 255, 255, 255)), Padding = new Thickness(18), Margin = new Thickness(0, 30, 0, 0), Child = row };
    }

    void About()
    {
        var sp = Heading("ABOUT", "One app, two halves", "Everything ELARA changes in Windows can be undone, and it never pretends a feature works when it doesn't.");
        var list = new StackPanel { Margin = new Thickness(0, 28, 0, 0) };
        foreach (var (g, title, text) in new[]
        {
            ("\uE771", "Deskspace", "Wallpapers, taskbar, Start, widgets, dock and one-click modes for the whole desktop."),
            ("\uE772", "Device Hub", "Mice, keyboards, headsets, controllers and Bluetooth devices, with battery when they report it."),
            ("\uE81C", "Restore and safety", "A restore point before every change, so you can always go back."),
        })
        {
            var row = Ui.Row(Ui.IconTile(g, 38), Ui.Stack(Ui.Text(title, "H2"), Ui.Text(text, "Muted", new Thickness(0, 3, 0, 0))).Spaced(new Thickness(16, 0, 0, 0)));
            ((FrameworkElement)row.Children[1]).MaxWidth = 460;
            row.Margin = new Thickness(0, 0, 0, 20);
            list.Children.Add(row);
        }
        sp.Children.Add(list);
        Show(1, sp);
        SetFooter("", Ui.Ghost("Back", () => { Welcome(); }), Ui.Primary("Next", Location));
    }

    void Location()
    {
        var sp = Heading("LOCATION", "Where should ELARA live?", "");
        sp.Children.Add(Ui.Text("Install for", "Label", new Thickness(0, 28, 0, 10)));
        sp.Children.Add(Ui.Segments(["Just me", "Everyone on this PC"], _o.Scope == InstallScope.CurrentUser ? 0 : 1, i =>
        {
            var scope = i == 0 ? InstallScope.CurrentUser : InstallScope.AllUsers;
            if (scope == InstallScope.AllUsers && !SetupEngine.IsElevated)
            {
                Restart("--setup --scope all", true);
                return;
            }
            _o.Scope = scope;
            _o.Directory = SetupEngine.DefaultDirectory(scope);
            Location();
        }).Spaced(new Thickness(0)));
        ((FrameworkElement)sp.Children[^1]).HorizontalAlignment = HorizontalAlignment.Left;
        sp.Children.Add(Ui.Text(_o.Scope == InstallScope.CurrentUser
            ? "No administrator rights needed. Only your account sees ELARA."
            : SetupEngine.IsElevated ? "Installed in Program Files for every account." : "Windows asks for permission first.", "Muted", new Thickness(0, 10, 0, 0)));

        sp.Children.Add(Ui.Text("Folder", "Label", new Thickness(0, 28, 0, 10)));
        var box = new TextBox { Style = Ui.Res<Style>("Field"), Text = _o.Directory, Width = 420 };
        box.TextChanged += (_, _) => _o.Directory = box.Text.Trim();
        var browse = Ui.Ghost("Browse…", () =>
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Choose where to install ELARA" };
            if (dlg.ShowDialog(this) == true) box.Text = Path.Combine(dlg.FolderName, SetupEngine.ProductKey);
        });
        sp.Children.Add(Ui.Row(box, browse.Spaced(new Thickness(10, 0, 0, 0))));
        sp.Children.Add(Ui.Text("ELARA keeps your settings separately, in your user folder, so they survive updates.", "Muted", new Thickness(0, 10, 0, 0)));
        Show(2, sp);
        SetFooter("", Ui.Ghost("Back", About), Ui.Primary("Next", () =>
        {
            if (!Path.IsPathFullyQualified(_o.Directory)) { FooterNote.Text = "Enter a full folder path, like C:\\Apps\\ELARA."; return; }
            Options();
        }));
    }

    void Options()
    {
        var sp = Heading("OPTIONS", "Make it yours", "Only what you turn on here is set up. Nothing else changes in Windows.");
        var list = new StackPanel { Margin = new Thickness(0, 24, 0, 0) };
        list.Children.Add(Option("Desktop shortcut", "An ELARA icon on your desktop.", Ui.Switch(_o.DesktopShortcut, v => _o.DesktopShortcut = v)));
        list.Children.Add(Option("Start menu shortcut", "Find ELARA by searching in Start.", Ui.Switch(_o.StartMenuShortcut, v => _o.StartMenuShortcut = v)));
        list.Children.Add(Option("Start with Windows", "Opens minimized so widgets and battery alerts keep running.", Ui.Switch(_o.StartWithWindows, v => _o.StartWithWindows = v)));
        list.Children.Add(Option("Check for updates automatically", "Looks for new versions on GitHub. Nothing is installed without asking.", Ui.Switch(_o.AutoUpdates, v => _o.AutoUpdates = v)));
        sp.Children.Add(new Border { Style = Ui.Res<Style>("Group"), Child = list, Margin = new Thickness(0, 24, 0, 0) });
        Show(3, sp);
        SetFooter("", Ui.Ghost("Back", Location), Ui.Primary("Next", Requirements));
    }

    void Requirements()
    {
        var checks = SetupEngine.CheckRequirements(_o.Directory);
        var ok = checks.All(c => c.Ok);
        var sp = Heading("REQUIREMENTS", ok ? "This PC is ready" : "Something needs attention", ok ? "Everything ELARA needs is in place." : "Fix the item below, then check again.");
        sp.Children.Add(CheckList(checks).Spaced(new Thickness(0, 28, 0, 0)));
        Show(4, sp);
        SetFooter("", Ui.Ghost("Back", Options), ok ? Ui.Primary("Install", () => _ = RunInstall()) : Ui.Primary("Check again", Requirements));
    }

    // ---- running ----------------------------------------------------------------------------

    (StackPanel Page, TextBlock Title, TextBlock Detail, ProgressTrack Bar) ProgressPage(string heading)
    {
        var sp = Heading("INSTALLING", heading, "");
        var title = Ui.Text("Preparing", "H1", new Thickness(0, 60, 0, 0));
        var detail = Ui.Text("", "Muted", new Thickness(0, 6, 0, 22));
        var bar = new ProgressTrack();
        sp.Children.Add(title);
        sp.Children.Add(detail);
        sp.Children.Add(bar);
        return (sp, title, detail, bar);
    }

    async Task RunInstall()
    {
        var (page, title, detail, bar) = ProgressPage("Installing ELARA");
        Show(5, page);
        SetFooter("Please keep this window open.");
        CloseAllowed = false;
        bar.Busy = true;
        try
        {
            // the installer carries everything ELARA needs: nothing is downloaded, the package is verified instead
            title.Text = "Checking the package";
            detail.Text = "ELARA is self-contained: nothing has to be downloaded.";
            bar.Value = 0.12;
            var hash = await Task.Run(() => SetupEngine.HashHex(SetupEngine.SelfPath));
            var sums = Path.Combine(Path.GetDirectoryName(SetupEngine.SelfPath)!, "SHA256SUMS.txt");
            if (File.Exists(sums) && !File.ReadAllText(sums).Contains(hash, StringComparison.OrdinalIgnoreCase))
                throw new IOException("This installer does not match its SHA256SUMS.txt. Download it again from the official release page.");
            detail.Text = $"SHA-256 {hash[..16]}…";
            await Task.Delay(App.CaptureDir is null ? 450 : 0);

            var progress = new Progress<SetupStep>(s =>
            {
                title.Text = s.Title;
                detail.Text = s.Detail;
                (int step, double v) = s.Title switch
                {
                    "Preparing" => (5, 0.25), "Copying ELARA" => (5, 0.45), "Registering" => (6, 0.65),
                    "Shortcuts" => (7, 0.8), "Configuring" => (7, 0.9), "Rolling back" => (6, 0.5), _ => (6, 0.7),
                };
                bar.Value = v;
                Show(step, page);
            });
            await SetupEngine.InstallAsync(_o, progress);
            bar.Value = 1;
            bar.Busy = false;
            await Task.Delay(App.CaptureDir is null ? 350 : 0);
            Done($"ELARA {SetupEngine.CurrentLabel} is installed in {_o.Directory}.", Path.Combine(_o.Directory, "Elara.exe"));
        }
        catch (Exception ex)
        {
            bar.Busy = false;
            Failed(ex, () => _ = RunInstall(), "Nothing was left behind: every change made so far was undone.");
        }
        finally { CloseAllowed = true; }
    }

    async Task RunUpdate()
    {
        if (_existing is null) return;
        var (page, title, detail, bar) = ProgressPage(SetupEngine.Compare(SetupEngine.Current, _existing.Version) > 0 ? $"Updating to {SetupEngine.CurrentLabel}" : "Repairing ELARA");
        Show(6, page);
        SetFooter("Your settings stay as they are.");
        CloseAllowed = false;
        bar.Busy = true;
        try
        {
            var progress = new Progress<SetupStep>(s =>
            {
                title.Text = s.Title;
                detail.Text = s.Detail;
                bar.Value = s.Title switch { "Checking versions" => 0.15, "Waiting for ELARA to close" => 0.25, "Backing up" => 0.4, "Copying the new version" => 0.7, "Finishing" => 0.9, _ => bar.Value };
            });
            await SetupEngine.UpdateAsync(_existing.Directory, progress);
            bar.Value = 1;
            bar.Busy = false;
            Done($"ELARA {SetupEngine.CurrentLabel} is ready. Your settings were kept.", _existing.ExePath);
        }
        catch (Exception ex)
        {
            bar.Busy = false;
            Failed(ex, () => _ = RunUpdate(), "Your previous version was put back, so ELARA still works as before.");
        }
        finally { CloseAllowed = true; }
    }

    void Done(string text, string exe)
    {
        var sp = Heading("DONE", "ELARA is ready", text);
        var open = new CheckBox { Style = Ui.Res<Style>("Switch"), IsChecked = _launch };
        open.Click += (_, _) => _launch = open.IsChecked == true;
        sp.Children.Add(new Border { Style = Ui.Res<Style>("Group"), Margin = new Thickness(0, 34, 0, 0), Child = Option("Open ELARA now", "You can find it in Start any time.", open) });
        Show(8, sp);
        SetFooter("", Ui.Primary("Finish", () => { if (_launch) Launch(exe); Close(); }));
    }

    void Failed(Exception ex, Action retry, string safety)
    {
        Log.Error("setup failed", ex);
        var sp = Heading("SOMETHING WENT WRONG", "Setup could not finish", safety);
        var box = new Border { CornerRadius = new CornerRadius(16), Background = new SolidColorBrush(Color.FromArgb(0x14, 0xF0, 0x85, 0x85)), Padding = new Thickness(18, 14, 18, 14), Margin = new Thickness(0, 28, 0, 0),
            Child = Ui.Row(Ui.Icon("\uE783", 14, "BadBrush"), Ui.Text(ex.Message, "Body", new Thickness(12, 0, 0, 0))) };
        ((TextBlock)((StackPanel)box.Child).Children[1]).MaxWidth = 480;
        sp.Children.Add(box);
        Show(-1, sp);
        SetFooter("", Ui.Ghost("Close", TryClose), Ui.Primary("Try again", retry));
    }

    void Restart(string args, bool elevated, string exe)
    {
        try { Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true, Verb = elevated ? "runas" : "" }); Close(); }
        catch (System.ComponentModel.Win32Exception) { }
    }

    static void Launch(string exe)
    {
        try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! }); }
        catch (Exception ex) { Log.Warn($"could not start ELARA: {ex.Message}"); }
    }

    /// <summary>--capture: renders every screen of the installer, without installing anything.</summary>
    async Task CaptureTour()
    {
        async Task Shot(string n, Action a) { a(); await Task.Delay(120); Snapshot(n); }
        await Shot("setup-1-welcome", Welcome);
        await Shot("setup-2-about", About);
        await Shot("setup-3-location", Location);
        await Shot("setup-4-options", Options);
        await Shot("setup-5-requirements", Requirements);
        var (page, title, detail, bar) = ProgressPage("Installing ELARA");
        title.Text = "Copying ELARA";
        detail.Text = "Writing Elara.exe and checking it";
        await Shot("setup-6-progress", () => { Show(5, page); SetFooter("Please keep this window open."); });
        bar.Value = 0.45;
        await Task.Delay(100);
        Snapshot("setup-6-progress");
        await Shot("setup-7-done", () => Done("ELARA 0.2.0 is installed in C:\\Users\\you\\AppData\\Local\\Programs\\ELARA.", ""));
        Application.Current.Shutdown();
    }
}

/// <summary>The uninstaller: normal (keeps your data) or complete (everything ELARA created, nothing else).</summary>
public sealed class UninstallWindow : SetupShell
{
    static readonly string[] Steps = ["Choose", "Review", "Remove", "Done"];
    readonly InstalledProduct? _product;
    UninstallMode _mode = UninstallMode.Normal;
    bool _restore;

    public UninstallWindow(InstalledProduct? product) : base(Steps)
    {
        Title = "Uninstall ELARA";
        _product = product;
        Loaded += async (_, _) =>
        {
            if (_product is null)
            {
                Show(0, Heading("UNINSTALL", "ELARA is not installed", "There is no installation of ELARA registered on this PC. If you use the portable version, delete its folder to remove it."));
                SetFooter("", Ui.Primary("Close", TryClose));
                return;
            }
            Choose();
            if (App.CaptureDir is not null) await CaptureTour();
        };
    }

    void Choose()
    {
        var sp = Heading("UNINSTALL", "Remove ELARA", $"Version {_product!.Version.ToString(3)} · {_product.Directory}");
        var choices = new StackPanel { Margin = new Thickness(0, 26, 0, 0) };
        choices.Children.Add(Choice("Normal uninstall", "Removes the app, its shortcuts and its entries. Your settings, themes, wallpapers and restore points stay, ready if you install ELARA again.", _mode == UninstallMode.Normal, () => { _mode = UninstallMode.Normal; Choose(); }));
        choices.Children.Add(Choice("Complete uninstall", "Removes everything ELARA installed or created on this PC: program, shortcuts, startup entry, registry entries, settings, logs, caches and downloaded pictures.", _mode == UninstallMode.Complete, () => { _mode = UninstallMode.Complete; Choose(); }));
        sp.Children.Add(choices);
        if (RestoreEngine.List().Count > 0)
        {
            var sw = Ui.Switch(_restore, v => _restore = v);
            sp.Children.Add(Option("Put Windows back the way it was", "Applies the oldest restore point, from before ELARA changed anything.", sw).Spaced(new Thickness(4, 6, 0, 0)));
        }
        Show(0, sp);
        SetFooter("", Ui.Ghost("Cancel", TryClose), Ui.Primary("Next", Review));
    }

    void Review()
    {
        var plan = SetupEngine.Plan(_product!, _mode);
        var sp = _mode == UninstallMode.Complete
            ? Heading("COMPLETE UNINSTALL", "Remove everything?", "You chose to remove ELARA completely. This will delete the files, settings and components that belong to the program on this computer.")
            : Heading("NORMAL UNINSTALL", "Ready to remove ELARA", "Your personal data stays on this PC.");
        var list = new StackPanel { Margin = new Thickness(0, 22, 0, 0) };
        void Row(string glyph, string brush, string text)
        {
            var icon = Ui.Icon(glyph, 12, brush);
            icon.VerticalAlignment = VerticalAlignment.Top;
            icon.Margin = new Thickness(0, 3, 12, 0);
            var t = Ui.Text(text, "Body");
            t.MaxWidth = 500;
            list.Children.Add(Ui.Row(icon, t).Spaced(new Thickness(0, 0, 0, 10)));
        }
        foreach (var r in plan.Remove) Row("\uE74D", "SoftBrush", r);
        foreach (var k in plan.Keep) Row("\uE73E", "GoodBrush", k);
        foreach (var s in plan.Skipped) Row("\uE946", "MutedBrush", s);
        if (_restore) Row("\uE81C", "SoftBrush", "Windows settings go back to the oldest restore point.");
        sp.Children.Add(new ScrollViewer { Content = list, MaxHeight = 250, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        sp.Children.Add(Ui.Text("Only items ELARA recorded as its own are removed. Files you added to its folders are kept and listed at the end.", "Muted", new Thickness(0, 10, 0, 0)));
        Show(1, sp);
        var go = Ui.Primary(_mode == UninstallMode.Complete ? "Remove everything" : "Uninstall", () => _ = Run());
        if (_mode == UninstallMode.Complete) go.Background = Ui.Brush("BadBrush");
        SetFooter("", Ui.Ghost("Back", Choose), go);
    }

    async Task Run()
    {
        var sp = Heading("REMOVING", "Removing ELARA", "");
        var title = Ui.Text("Preparing", "H1", new Thickness(0, 60, 0, 0));
        var detail = Ui.Text("", "Muted", new Thickness(0, 6, 0, 22));
        var bar = new ProgressTrack();
        sp.Children.Add(title);
        sp.Children.Add(detail);
        sp.Children.Add(bar);
        Show(2, sp);
        SetFooter("");
        CloseAllowed = false;
        bar.Busy = true;
        try
        {
            if (SetupEngine.RunningFrom(_product!.Directory).Count > 0)
            {
                title.Text = "Waiting for ELARA to close";
                detail.Text = "ELARA was asked to close. Save anything you were doing in it.";
                if (!await SetupEngine.CloseRunningAsync(_product.Directory, TimeSpan.FromSeconds(20)))
                    throw new InvalidOperationException("ELARA is still open. Close it (including the tray icon) and try again.");
            }
            var mode = _mode;
            var restore = _restore;
            int n = 0;
            var progress = new Progress<SetupStep>(s => { title.Text = s.Title; detail.Text = s.Detail; bar.Value = Math.Min(0.95, ++n * 0.17); });
            var report = await Task.Run(() => SetupEngine.Uninstall(_product, mode, restore, progress));
            bar.Value = 1;
            bar.Busy = false;
            await Task.Delay(300);
            Finished(report);
        }
        catch (Exception ex)
        {
            bar.Busy = false;
            var e = Heading("SOMETHING WENT WRONG", "ELARA could not be removed", ex.Message);
            Show(-1, e);
            SetFooter("", Ui.Ghost("Close", TryClose), Ui.Primary("Try again", () => _ = Run()));
        }
        finally { CloseAllowed = true; }
    }

    void Finished(List<string> report)
    {
        var sp = Heading("DONE", _mode == UninstallMode.Complete ? "ELARA was removed completely" : "ELARA was removed",
            _mode == UninstallMode.Complete ? "Nothing that belonged to ELARA is left on this PC." : "Your settings are still here if you install ELARA again.");
        if (report.Count > 0)
        {
            var list = new StackPanel { Margin = new Thickness(0, 24, 0, 0) };
            foreach (var r in report) list.Children.Add(Ui.Text("· " + r, "Muted", new Thickness(0, 0, 0, 6)));
            sp.Children.Add(list);
        }
        Show(3, sp);
        SetFooter("", Ui.Primary("Close", () =>
        {
            SetupEngine.ScheduleSelfCleanup(_mode == UninstallMode.Complete);
            Close();
        }));
        Closed += (_, _) => { };
    }

    async Task CaptureTour()
    {
        async Task Shot(string n, Action a) { a(); await Task.Delay(120); Snapshot(n); }
        await Shot("uninstall-1-choose", Choose);
        _mode = UninstallMode.Complete;
        await Shot("uninstall-2-choose-complete", Choose);
        await Shot("uninstall-3-review", Review);
        Application.Current.Shutdown();
    }
}

/// <summary>Started by the in-app updater with the downloaded setup: applies the update and reopens ELARA.</summary>
public sealed class UpdateWindow : SetupShell
{
    readonly string _dir;
    readonly int _waitPid;

    public UpdateWindow(string dir, int waitPid) : base(["Download", "Verify", "Update", "Done"])
    {
        Title = "Updating ELARA";
        _dir = dir;
        _waitPid = waitPid;
        Loaded += (_, _) => _ = Run();
    }

    async Task Run()
    {
        var sp = Heading("UPDATE", $"Updating ELARA to {SetupEngine.CurrentLabel}", "Your settings, themes and restore points stay as they are.");
        var title = Ui.Text("Waiting for ELARA to close", "H1", new Thickness(0, 60, 0, 0));
        var detail = Ui.Text("", "Muted", new Thickness(0, 6, 0, 22));
        var bar = new ProgressTrack();
        sp.Children.Add(title);
        sp.Children.Add(detail);
        sp.Children.Add(bar);
        Show(1, sp);
        SetFooter("Downloaded and verified by ELARA.");
        CloseAllowed = false;
        bar.Busy = true;
        try
        {
            if (_waitPid > 0)
            {
                try { using var p = Process.GetProcessById(_waitPid); await p.WaitForExitAsync(new CancellationTokenSource(TimeSpan.FromSeconds(30)).Token); }
                catch (ArgumentException) { /* already gone */ }
            }
            Show(2, sp);
            var progress = new Progress<SetupStep>(s =>
            {
                title.Text = s.Title;
                detail.Text = s.Detail;
                bar.Value = s.Title switch { "Checking versions" => 0.2, "Backing up" => 0.45, "Copying the new version" => 0.75, "Finishing" => 0.92, _ => bar.Value };
            });
            await SetupEngine.UpdateAsync(_dir, progress);
            bar.Value = 1;
            bar.Busy = false;
            title.Text = "Done";
            detail.Text = "Opening ELARA…";
            Show(3, sp);
            await Task.Delay(700);
            Process.Start(new ProcessStartInfo(Path.Combine(_dir, "Elara.exe")) { UseShellExecute = true, WorkingDirectory = _dir });
            CloseAllowed = true;
            Close();
        }
        catch (Exception ex)
        {
            bar.Busy = false;
            Log.Error("update failed", ex);
            title.Text = "The update did not finish";
            detail.Text = ex.Message + " The previous version was kept.";
            CloseAllowed = true;
            SetFooter("", Ui.Ghost("Open ELARA", () => { Process.Start(new ProcessStartInfo(Path.Combine(_dir, "Elara.exe")) { UseShellExecute = true }); Close(); }), Ui.Primary("Try again", () => _ = Run()));
        }
    }
}
