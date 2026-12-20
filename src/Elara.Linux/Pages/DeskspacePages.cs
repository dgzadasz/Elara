using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Elara.Core;
using Elara.UI;

namespace Elara.Pages;

/// <summary>Setting rows bound to gsettings keys. A key this system doesn't have shows as unavailable instead of a dead switch.</summary>
static class G
{
    public static Control Unavailable(string why = "Not available on this desktop") => Ui.Pill(why, "FaintBrush", "#0FFFFFFF");

    public static Grid Switch(string title, string? desc, string schema, string key, string? glyph = null, bool invert = false)
    {
        var v = DesktopEnv.GetBool(schema, key);
        Control c = v is null ? Unavailable() : Ui.Switch(v.Value ^ invert, on =>
        {
            if (!DesktopEnv.SetBool(schema, key, on ^ invert)) MainWindow.Current?.Toast(L.T("The desktop refused the change."));
        });
        return Ui.Setting(title, desc, c, glyph);
    }

    public static Control Segments(string[] labels, int selected, Action<int> pick)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        for (int i = 0; i < labels.Length; i++)
        {
            int n = i;
            var b = new ToggleButton { Content = L.T(labels[i]), IsChecked = i == selected };
            b.Classes.Add("chip");
            b.Click += (_, _) =>
            {
                foreach (var o in row.Children.OfType<ToggleButton>()) o.IsChecked = o == b;
                pick(n);
            };
            row.Children.Add(b);
        }
        return row;
    }

    public static Slider Slider(double min, double max, double value, double step, Action<double> done)
    {
        var s = new Slider { Minimum = min, Maximum = max, Value = value, Width = 240, TickFrequency = step, IsSnapToTickEnabled = true };
        s.PointerCaptureLost += (_, _) => done(s.Value);
        s.KeyUp += (_, _) => done(s.Value);
        return s;
    }

    public static Control NotOn(string what) =>
        Ui.Notice(Ic.Info, L.F("{0} settings are made for GNOME (Ubuntu, Fedora, Pop!_OS, Debian GNOME). On {1}, ELARA shows what it can read and leaves the rest to your desktop's own settings.", what, DesktopEnv.Name), "InfoBrush");
}

public sealed class DesktopPage : PageBase
{
    public DesktopPage() : base("DESKSPACE", "Desktop", "How your desktop looks and moves. Every change is recorded first, so Restore puts it back exactly as it was.") => Start();

    protected override void Build()
    {
        const string I = DesktopEnv.Interface;
        if (DesktopEnv.Kind != Shell.Gnome) Add(G.NotOn(L.T("Desktop")));

        var dark = DesktopEnv.DarkMode;
        Add(Ui.Section("APPEARANCE"));
        var rows = new List<Control>
        {
            Ui.Setting("Dark mode", "Apps that follow the system style switch with it.",
                dark is null ? G.Unavailable() : Ui.Switch(dark.Value, on => { DesktopEnv.SetDark(on); }), Ic.Moon),
        };
        if (DesktopEnv.AccentSupported)
        {
            var current = DesktopEnv.GetString(I, "accent-color");
            var swatches = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            for (int i = 0; i < DesktopEnv.Accents.Length; i++)
            {
                var name = DesktopEnv.Accents[i];
                var dot = new Button { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Padding = new Thickness(0), Background = Ui.Hex(DesktopEnv.AccentHex[i]),
                    BorderBrush = Ui.Brush("TextBrush"), BorderThickness = new Thickness(name == current ? 2 : 0) };
                ToolTip.SetTip(dot, L.T(name));
                dot.Click += (_, _) => { DesktopEnv.SetString(I, "accent-color", name); Rebuild(); };
                swatches.Children.Add(dot);
            }
            rows.Add(Ui.Setting("Accent color", "Buttons, selections and switches.", swatches, Ic.Palette));
        }
        else rows.Add(Ui.Setting("Accent color", "Needs GNOME 47 or newer.", G.Unavailable(), Ic.Palette));
        var scale = DesktopEnv.GetDouble(I, "text-scaling-factor");
        rows.Add(Ui.Setting("Text size", scale is null ? null : L.F("{0}% of normal", Math.Round(scale.Value * 100)),
            scale is null ? G.Unavailable() : G.Slider(0.8, 1.5, scale.Value, 0.05, v => { DesktopEnv.SetDouble(I, "text-scaling-factor", v); Rebuild(); }), Ic.Layout));
        Add(Ui.Group(rows));

        Add(Ui.Section("MOTION AND COMFORT"));
        Add(Ui.Group(
            G.Switch("Animations", "Turn off for a snappier, calmer desktop.", I, "enable-animations", Ic.Sparkles),
            G.Switch("Night Light", "Warmer colors in the evening.", "org.gnome.settings-daemon.plugins.color", "night-light-enabled", Ic.Sun),
            G.Switch("Hot corner", "Push the pointer to the top-left corner to open the overview.", I, "enable-hot-corners", Ic.Layers),
            G.Switch("Do not disturb", "Hide notification banners.", "org.gnome.desktop.notifications", "show-banners", Ic.Moon, invert: true)));

        Add(Ui.Section("WINDOWS"));
        var layout = DesktopEnv.GetString("org.gnome.desktop.wm.preferences", "button-layout");
        Add(Ui.Group(
            Ui.Setting("Window buttons", "Which buttons windows show in their title bar.",
                layout is null ? G.Unavailable() : G.Segments(["Close only", "Minimize and close", "All three"],
                    layout.Contains("maximize") ? 2 : layout.Contains("minimize") ? 1 : 0,
                    i => DesktopEnv.SetString("org.gnome.desktop.wm.preferences", "button-layout", i switch { 0 => "appmenu:close", 1 => "appmenu:minimize,close", _ => "appmenu:minimize,maximize,close" })), Ic.Window),
            G.Switch("Center new windows", "New windows open in the middle of the screen.", "org.gnome.mutter", "center-new-windows", Ic.Square)));

        Add(Ui.Section("RESTORE"));
        var n = Journal.Count;
        var restore = Ui.Ghost("Restore everything", async () =>
        {
            if (MainWindow.Current is { } w && await w.ConfirmAsync(L.T("Restore your desktop?"), L.F("{0} settings go back to the values they had before ELARA changed them.", n), L.T("Restore")))
            {
                var done = Journal.RestoreAll();
                w.Toast(L.F("{0} settings restored.", done));
                Rebuild();
            }
        }, Ic.History);
        restore.IsEnabled = n > 0;
        Add(Ui.Group(Ui.Setting(n == 0 ? "Nothing to restore" : L.F("{0} changes recorded", n), "ELARA keeps the original value of everything it changes.", restore, Ic.History)));
    }
}

public sealed record LookPreset(string Id, string Name, string Tagline, string[] Palette, bool Dark, string Accent, bool Animations);

public sealed class ThemesPage : PageBase
{
    public static readonly LookPreset[] All =
    [
        new("clean-white", "Clean White", "Bright, airy and calm.", ["#F7F7F5", "#E7E6E1", "#FFFFFF"], false, "slate", true),
        new("dark-minimal", "Dark Minimal", "Deep blacks. Nothing extra.", ["#09090A", "#16161A", "#2A2A30"], true, "slate", true),
        new("purple-future", "Purple Future", "Translucent violet with depth.", ["#0E0518", "#2E0F5C", "#8B5CF6"], true, "purple", true),
        new("cyberpunk", "Cyberpunk", "Neon magenta and cyan at night.", ["#05010D", "#FF2E88", "#00E5FF"], true, "pink", true),
        new("soft-beige", "Soft Beige", "Warm neutrals, soft light.", ["#F2ECE3", "#DCCDB8", "#FFF8EE"], false, "orange", true),
        new("productivity", "Productivity", "Focus layout, zero clutter.", ["#151B24", "#243041", "#3B4D66"], true, "blue", false),
        new("gaming", "Gaming", "High contrast, red on black.", ["#080808", "#3A0710", "#FF2D3D"], true, "red", true),
        new("glassmorphism", "Glassmorphism", "Frosted glass over color blooms.", ["#121A3A", "#7C3AED", "#EC4899"], true, "purple", true),
        new("monochrome", "Monochrome", "Pure grayscale, editorial.", ["#0F0F0F", "#3C3C3C", "#D6D6D6"], true, "slate", false),
        new("ultra-clean", "Ultra Clean", "Nothing on screen but you.", ["#FAFAFA", "#EFEFEF", "#FFFFFF"], false, "slate", false),
    ];

    LookPreset _selected;

    public ThemesPage() : base("DESKSPACE", "Themes", "Ten complete looks: light or dark style, accent color, motion and a matching wallpaper. Each one can be undone from Desktop → Restore.")
    {
        _selected = All.FirstOrDefault(t => t.Id == Settings.Current.ActiveTheme) ?? All[1];
        Start();
    }

    static IBrush Art(LookPreset t) => new RadialGradientBrush
    {
        Center = new RelativePoint(0.75, 0.2, RelativeUnit.Relative), GradientOrigin = new RelativePoint(0.75, 0.2, RelativeUnit.Relative),
        RadiusX = new RelativeScalar(0.9, RelativeUnit.Relative), RadiusY = new RelativeScalar(0.9, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse(t.Palette[2]), 0), new GradientStop(Color.Parse(t.Palette[1]), 0.45), new GradientStop(Color.Parse(t.Palette[0]), 1) },
    };

    protected override void Build()
    {
        var hero = new Grid { ColumnDefinitions = new ColumnDefinitions("*,360") };
        var preview = new Border { Height = 340, CornerRadius = new CornerRadius(22), Background = Art(_selected), ClipToBounds = true };
        var bar = new Border { Height = 26, VerticalAlignment = VerticalAlignment.Top, Background = Ui.Hex(_selected.Dark ? "#CC000000" : "#CCFFFFFF") };
        var win = new Border { Width = 300, Height = 180, CornerRadius = new CornerRadius(14), Background = Ui.Hex(_selected.Dark ? "#E6202024" : "#F2FFFFFF"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var acc = Array.IndexOf(DesktopEnv.Accents, _selected.Accent);
        win.Child = new Border { Width = 90, Height = 28, CornerRadius = new CornerRadius(14), Background = Ui.Hex(DesktopEnv.AccentHex[Math.Max(0, acc)]), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(16) };
        preview.Child = new Panel { Children = { bar, win } };
        hero.Children.Add(preview);

        var active = Settings.Current.ActiveTheme == _selected.Id;
        var side = Ui.Stack(Ui.Text(active ? "ACTIVE" : "PREVIEW", "label"), Ui.Text(_selected.Name, "h2", new Thickness(0, 8, 0, 0)), Ui.Text(_selected.Tagline, "muted", new Thickness(0, 6, 0, 18)));
        foreach (var c in new[] { _selected.Dark ? "Dark style" : "Light style", L.F("Accent: {0}", L.T(_selected.Accent)), _selected.Animations ? "Animations on" : "Animations off", "Matching wallpaper" })
            side.Children.Add(Ui.Row(Ui.Icon(Ic.Check, 12, "MutedBrush"), Ui.Text(c, "body", new Thickness(10, 0, 0, 0))).Also(r => r.Margin = new Thickness(0, 0, 0, 9)));
        var apply = Ui.Primary(active ? "Re-apply" : "Apply theme", () => { Apply(_selected); Rebuild(); });
        apply.Margin = new Thickness(0, 16, 0, 0);
        apply.HorizontalAlignment = HorizontalAlignment.Left;
        apply.IsEnabled = DesktopEnv.Kind is Shell.Gnome or Shell.Kde or Shell.Xfce or Shell.Cinnamon;
        side.Children.Add(apply);
        side.Margin = new Thickness(36, 4, 0, 0);
        Grid.SetColumn(side, 1);
        hero.Children.Add(side);
        Add(hero);

        Add(Ui.Section("ALL THEMES"));
        var wrap = new WrapPanel();
        foreach (var t in All)
        {
            var tile = new Button { Width = 200, Padding = new Thickness(0), Margin = new Thickness(0, 0, 14, 14), VerticalAlignment = VerticalAlignment.Top };
            tile.Classes.Add("flat");
            tile.Content = Ui.Stack(
                new Border { Height = 112, CornerRadius = new CornerRadius(16), Background = Art(t), BorderBrush = t.Id == _selected.Id ? Ui.Brush("TextBrush") : Brushes.Transparent, BorderThickness = new Thickness(2) },
                Ui.Text(t.Name, "body", new Thickness(4, 10, 0, 2)), Ui.Text(t.Tagline, "small", new Thickness(4, 0, 0, 8)));
            tile.Click += (_, _) => { _selected = t; Rebuild(); };
            wrap.Children.Add(tile);
        }
        Add(wrap);

        if (DesktopEnv.Kind == Shell.Gnome)
        {
            Add(Ui.Section("INSTALLED ON THIS SYSTEM"));
            Add(Ui.Group(
                Picker("App style (GTK)", "Themes in /usr/share/themes and ~/.themes.", DesktopEnv.GtkThemes(), "gtk-theme", Ic.Window),
                Picker("Icons", "Icon packs installed on this system.", DesktopEnv.IconThemes(), "icon-theme", Ic.Grid),
                Picker("Pointer", "Cursor themes installed on this system.", DesktopEnv.CursorThemes(), "cursor-theme", Ic.Mouse)));
        }
    }

    static Grid Picker(string title, string desc, List<string> items, string key, string glyph)
    {
        var current = DesktopEnv.GetString(DesktopEnv.Interface, key);
        if (items.Count == 0 || current is null) return Ui.Setting(title, desc, G.Unavailable(), glyph);
        var box = new ComboBox { ItemsSource = items, SelectedItem = items.Contains(current) ? current : null };
        box.SelectionChanged += (_, _) => { if (box.SelectedItem is string s) DesktopEnv.SetString(DesktopEnv.Interface, key, s); };
        return Ui.Setting(title, desc, box, glyph);
    }

    public static void Apply(LookPreset t)
    {
        DesktopEnv.SetDark(t.Dark);
        if (DesktopEnv.AccentSupported) DesktopEnv.SetString(DesktopEnv.Interface, "accent-color", t.Accent);
        if (DesktopEnv.Supports(DesktopEnv.Interface, "enable-animations")) DesktopEnv.SetBool(DesktopEnv.Interface, "enable-animations", t.Animations);
        var file = RenderArt(t);
        DesktopEnv.SetWallpaper(file);
        Settings.Current.ActiveTheme = t.Id;
        Settings.Current.Save();
        MainWindow.Current?.Toast(L.F("{0} applied.", t.Name));
    }

    /// <summary>Draws the theme's wallpaper (soft color blooms) at 2560×1440 and saves it as PNG.</summary>
    static string RenderArt(LookPreset t)
    {
        var file = System.IO.Path.Combine(Paths.Dir(System.IO.Path.Combine(Paths.Data, "themes")), t.Id + ".png");
        var size = new PixelSize(2560, 1440);
        var canvas = new Canvas { Width = size.Width, Height = size.Height, Background = Ui.Hex(t.Palette[0]) };
        void Bloom(double x, double y, double r, string color, byte alpha)
        {
            var c = Color.Parse(color);
            var e = new Ellipse
            {
                Width = r * 2, Height = r * 2,
                Fill = new RadialGradientBrush { GradientStops = { new GradientStop(Color.FromArgb(alpha, c.R, c.G, c.B), 0), new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1) } },
            };
            Canvas.SetLeft(e, x - r); Canvas.SetTop(e, y - r);
            canvas.Children.Add(e);
        }
        Bloom(1900, 300, 1100, t.Palette[2], 170);
        Bloom(500, 1200, 1000, t.Palette[1], 200);
        Bloom(1300, 800, 700, t.Palette[1], 90);
        canvas.Measure(new Size(size.Width, size.Height));
        canvas.Arrange(new Rect(0, 0, size.Width, size.Height));
        using var bmp = new RenderTargetBitmap(size, new Vector(96, 96));
        bmp.Render(canvas);
        bmp.Save(file);
        return file;
    }
}

public sealed class DockPage : PageBase
{
    public DockPage() : base("DESKSPACE", "Dock", "The app dock of Ubuntu and of the Dash to Dock extension: where it sits, how big it is and when it hides.") => Start();

    protected override void Build()
    {
        const string D = DesktopEnv.Dock;
        if (!DesktopEnv.Supports(D, "dock-position"))
        {
            Add(Ui.Notice(Ic.Info, DesktopEnv.Kind == Shell.Gnome
                ? L.T("No dock was found. Ubuntu includes one; on other GNOME systems install the Dash to Dock extension with Extension Manager, then come back here.")
                : L.F("On {0} the dock or panel is set up in your desktop's own settings.", DesktopEnv.Name), "InfoBrush"));
            Add(Ui.Ghost("Open Integrations", () => MainWindow.Current?.Navigate("settings-integrations"), Ic.Puzzle));
            return;
        }
        var pos = DesktopEnv.GetString(D, "dock-position") ?? "LEFT";
        var size = DesktopEnv.GetDouble(D, "dash-max-icon-size") ?? 48;
        Add(Ui.Section("PLACEMENT"));
        Add(Ui.Group(
            Ui.Setting("Position", "Edge of the screen the dock sits on.", G.Segments(["Left", "Bottom", "Right"], pos switch { "BOTTOM" => 1, "RIGHT" => 2, _ => 0 },
                i => DesktopEnv.SetString(D, "dock-position", i switch { 1 => "BOTTOM", 2 => "RIGHT", _ => "LEFT" })), Ic.Dock),
            Ui.Setting("Icon size", L.F("{0} px", size), G.Slider(16, 64, size, 2, v => { DesktopEnv.Set($"gsettings|{D}|dash-max-icon-size", ((int)v).ToString()); Rebuild(); }), Ic.Grid),
            G.Switch("Panel mode", "Stretch the dock along the whole edge.", D, "extend-height", Ic.PanelTop)));
        Add(Ui.Section("BEHAVIOR"));
        Add(Ui.Group(
            G.Switch("Hide automatically", "The dock slides away when a window touches it.", D, "dock-fixed", Ic.Layers, invert: true),
            G.Switch("Show trash", null, D, "show-trash", Ic.Trash),
            G.Switch("Show drives", "USB sticks and mounted disks.", D, "show-mounts", Ic.Usb)));
    }
}

public sealed class TopBarPage : PageBase
{
    public TopBarPage() : base("DESKSPACE", "Top Bar", "The clock and indicators at the top of the screen.") => Start();

    protected override void Build()
    {
        const string I = DesktopEnv.Interface;
        if (DesktopEnv.Kind != Shell.Gnome) Add(G.NotOn(L.T("Top Bar")));
        var fmt = DesktopEnv.GetString(I, "clock-format");
        Add(Ui.Section("CLOCK"));
        Add(Ui.Group(
            Ui.Setting("Time format", null, fmt is null ? G.Unavailable() : G.Segments(["24-hour", "12-hour"], fmt == "12h" ? 1 : 0, i => DesktopEnv.SetString(I, "clock-format", i == 1 ? "12h" : "24h")), Ic.Clock),
            G.Switch("Show seconds", null, I, "clock-show-seconds", Ic.Clock),
            G.Switch("Show weekday", null, I, "clock-show-weekday", Ic.Clock),
            G.Switch("Show date", null, I, "clock-show-date", Ic.Clock),
            G.Switch("Week numbers in the calendar", null, "org.gnome.desktop.calendar", "show-weekdate", Ic.Grid)));
        Add(Ui.Section("INDICATORS"));
        Add(Ui.Group(G.Switch("Battery percentage", "Show the number next to the battery icon.", I, "show-battery-percentage", Ic.Battery)));
    }
}

public sealed class AppMenuPage : PageBase
{
    public AppMenuPage() : base("DESKSPACE", "App Menu", "Your pinned apps and the app grid.") => Start();

    static string NameOf(string desktopId)
    {
        foreach (var dir in new[] { System.IO.Path.Combine(Paths.DataHome, "applications"), "/usr/share/applications", "/var/lib/flatpak/exports/share/applications", System.IO.Path.Combine(Paths.DataHome, "flatpak/exports/share/applications") })
        {
            var f = System.IO.Path.Combine(dir, desktopId);
            if (!File.Exists(f)) continue;
            var line = File.ReadLines(f).FirstOrDefault(l => l.StartsWith("Name="));
            if (line is not null) return line[5..];
        }
        return desktopId.Replace(".desktop", "");
    }

    static List<string>? Favorites()
    {
        if (!DesktopEnv.Supports("org.gnome.shell", "favorite-apps")) return null;
        var raw = DesktopEnv.RawGet("gsettings|org.gnome.shell|favorite-apps") ?? "[]";
        return raw.Replace("@as ", "").Trim('[', ']').Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim().Trim('\'')).Where(s => s.Length > 0).ToList();
    }

    static void Save(List<string> f) => DesktopEnv.Set("gsettings|org.gnome.shell|favorite-apps", "[" + string.Join(", ", f.Select(x => $"'{x}'")) + "]");

    protected override void Build()
    {
        var fav = Favorites();
        if (fav is null) { Add(G.NotOn(L.T("App Menu"))); return; }
        Add(Ui.Section("PINNED APPS"));
        var rows = new List<Control>();
        for (int i = 0; i < fav.Count; i++)
        {
            int n = i;
            var actions = Ui.Row();
            var up = Ui.Ghost("Move up", () => { (fav[n - 1], fav[n]) = (fav[n], fav[n - 1]); Save(fav); Rebuild(); });
            up.IsEnabled = n > 0;
            actions.Children.Add(up);
            actions.Children.Add(Ui.Ghost("Unpin", () => { fav.RemoveAt(n); Save(fav); Rebuild(); }).Also(b => b.Margin = new Thickness(8, 0, 0, 0)));
            rows.Add(Ui.Setting(NameOf(fav[i]), fav[i], actions, Ic.Window));
        }
        if (rows.Count == 0) rows.Add(Ui.Setting("No pinned apps", "Right-click an app in the overview and choose Pin to Dash.", null, Ic.Window));
        Add(Ui.Group(rows));
        Add(Ui.Section("APP GRID"));
        Add(Ui.Group(Ui.Setting("Reset app grid", "Put the app grid back in alphabetical order and dissolve custom folders.",
            Ui.Ghost("Reset", async () =>
            {
                if (MainWindow.Current is { } w && await w.ConfirmAsync(L.T("Reset the app grid?"), L.T("Your own order and folders in the app grid are removed. Pinned apps stay."), L.T("Reset")))
                {
                    if (DesktopEnv.RawGet("gsettings|org.gnome.shell|app-picker-layout") is { } old) Journal.Remember("gsettings|org.gnome.shell|app-picker-layout", old);
                    Sh.Run("gsettings", "reset", "org.gnome.shell", "app-picker-layout");
                    w.Toast(L.T("App grid reset."));
                }
            }), Ic.Grid)));
    }
}
