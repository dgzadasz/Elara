using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Elara.Core;
using Elara.Deskspace;
using Elara.UI;
using Microsoft.Win32;

namespace Elara.Pages;

/// <summary>Desktop Preview Studio: the real desktop, scaled down, reacting to every change. Modes can be tried before applying.</summary>
public sealed class DesktopPage : PageBase
{
    DesktopPreview? _preview;
    WindowsMode? _trying;

    public DesktopPage() : base("DESKSPACE", "Desktop Studio", "Your desktop as it is right now. Try a look, change a detail, see it before Windows does.") => Build();

    void Refresh() => _preview?.Show(_trying is null ? PreviewState.Live() : PreviewState.ForMode(_trying));

    protected override void Build()
    {
        _preview = new DesktopPreview(_trying is null ? PreviewState.Live() : PreviewState.ForMode(_trying), 470);
        Add(_preview);

        // try bar
        var bar = new Grid { Margin = new Thickness(0, 26, 0, 0) };
        bar.ColumnDefinitions.Add(new ColumnDefinition());
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var status = Ui.Stack(
            Ui.Text(_trying is null ? "LIVE" : "PREVIEW · NOTHING CHANGED YET", "Label"),
            Ui.Text(_trying is null ? (Modes.Active?.Name ?? "Your own setup") : _trying.Name, "H1", new Thickness(0, 6, 0, 0)));
        bar.Children.Add(status);
        if (_trying is not null)
        {
            var mode = _trying;
            var buttons = Ui.Row(
                Ui.Ghost("Back to my desktop", () => { _trying = null; Rebuild(); }),
                Ui.Primary($"Apply {mode.Name}", () => { Modes.Apply(mode); _trying = null; Rebuild(); }).Spaced(new Thickness(10, 0, 0, 0)));
            buttons.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(buttons, 1);
            bar.Children.Add(buttons);
        }
        Add(bar);

        var rail = new WrapPanel { Margin = new Thickness(0, 18, 0, 0) };
        foreach (var m in Modes.All)
        {
            var thumb = new Border
            {
                Width = 108, Height = 61, CornerRadius = new CornerRadius(16), ClipToBounds = true,
                Background = new ImageBrush(WallpaperArt.Render(m, 216, 122)) { Stretch = Stretch.UniformToFill },
                BorderBrush = Ui.Brush(_trying?.Id == m.Id ? "TextBrush" : "LineBrush"),
                BorderThickness = new Thickness(_trying?.Id == m.Id ? 2 : 1),
            };
            var item = Ui.Stack(thumb, Ui.Text(m.Name, "Muted", new Thickness(2, 8, 0, 0)));
            item.Margin = new Thickness(0, 0, 14, 14);
            item.ToolTip = $"Preview {m.Name}";
            var mode = m;
            Blocks.OnClick(item, () => { _trying = mode; Rebuild(); });
            Motion.Lift(item, 3);
            rail.Children.Add(item);
        }
        Add(rail);

        Add(Blocks.Divider(30, 8));

        // details: plain rows on the canvas, two columns
        var appearance = Ui.Stack(
            Ui.Text("APPEARANCE", "Label", new Thickness(0, 18, 0, 4)),
            Ui.Setting("Dark mode for apps", "Apps that follow the system theme.",
                Ui.Switch(WinTweaks.AppsDark, v => { WinTweaks.AppsDark = v; WinTweaks.Broadcast(); Refresh(); })),
            Ui.Setting("Dark mode for Windows", "Taskbar, Start and system surfaces.",
                Ui.Switch(WinTweaks.SystemDark, v => { WinTweaks.SystemDark = v; WinTweaks.Broadcast(); Refresh(); })),
            Ui.Setting("Transparency effects", "Acrylic and mica across the system.",
                Ui.Switch(WinTweaks.Transparency, v => { WinTweaks.Transparency = v; WinTweaks.Broadcast(); Refresh(); })),
            Ui.Setting("Desktop icons", "Hide them for a clean desktop. Files are not touched.",
                Ui.Switch(WinTweaks.DesktopIconsVisible() ?? true, v => { WinTweaks.SetDesktopIcons(v); Refresh(); }, WinTweaks.DesktopIconsVisible() is not null), divider: false));

        var fits = Enum.GetValues<WallpaperFit>();
        var wp = WinTweaks.GetWallpaper();
        var wallpaper = Ui.Stack(
            Ui.Text("WALLPAPER", "Label", new Thickness(0, 18, 0, 4)),
            Ui.Setting("Fit", "How the image fills the screen.",
                Ui.Segments(fits.Select(f => f.ToString()).ToArray(), Array.IndexOf(fits, WinTweaks.GetFit()), i =>
                {
                    var path = WinTweaks.GetWallpaper();
                    if (path is not null && File.Exists(path)) { WinTweaks.SetWallpaper(path, fits[i]); Refresh(); }
                })),
            Ui.Setting("Current image", wp is null ? "Solid color" : App.CaptureDir is not null ? "wallpaper.jpg" : Path.GetFileName(wp),
                Ui.Ghost("Open Wallpaper Studio", () => MainWindow.Current?.Navigate("wallpapers"))),
            Ui.Setting("Widgets", $"{AppSettings.Current.Widgets.Count} on the desktop",
                Ui.Ghost("Open Widget Studio", () => MainWindow.Current?.Navigate("widgets")), divider: false));

        Add(Ui.Columns(56, (appearance, 1), (wallpaper, 1)));
    }
}

public sealed class ThemesPage : PageBase
{
    WindowsMode _selected;

    public ThemesPage() : base("DESKSPACE", "Themes", "Ten complete looks. Each one changes every part of Windows that can be changed safely, and comes with a full undo.")
    {
        _selected = Modes.Active ?? Modes.All[1];
        Build();
    }

    protected override void Build()
    {
        var active = Modes.Active;

        var preview = new DesktopPreview(PreviewState.ForMode(_selected), 400, showWidgets: false);

        var side = new StackPanel { Margin = new Thickness(40, 6, 0, 0) };
        side.Children.Add(Ui.Text(_selected.Id == active?.Id ? "ACTIVE" : "PREVIEW", "Label"));
        side.Children.Add(Ui.Text(_selected.Name, "PageTitle", new Thickness(0, 8, 0, 0)));
        side.Children.Add(Ui.Text(_selected.Tagline, "Muted", new Thickness(0, 6, 0, 20)));
        foreach (var c in _selected.Changes)
            side.Children.Add(Ui.Row(Ui.Icon("\uE73E", 11, "MutedBrush"), Ui.Text(c, "Body", new Thickness(10, 0, 0, 0))).Spaced(new Thickness(0, 0, 0, 9)));
        var apply = Ui.Primary(_selected.Id == active?.Id ? "Re-apply" : "Apply theme", () => { Modes.Apply(_selected); Rebuild(); });
        apply.HorizontalAlignment = HorizontalAlignment.Left;
        apply.Margin = new Thickness(0, 18, 0, 0);
        side.Children.Add(apply);
        if (active is not null)
        {
            var undo = new Button { Content = $"Undo {active.Name} and restore my setup", Style = Ui.Res<Style>("LinkButton"), Margin = new Thickness(0, 16, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            undo.Click += (_, _) => { if (!Modes.Undo()) Notifications.Post("Themes", "Nothing to undo", "No backup was found"); Rebuild(); };
            side.Children.Add(undo);
        }

        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        top.Children.Add(preview);
        Grid.SetColumn(side, 1);
        top.Children.Add(side);
        Add(top);

        // gallery: big thumbnails, names below, no boxes
        var gallery = new WrapPanel { Margin = new Thickness(0, 40, -20, 0) };
        foreach (var m in Modes.All)
        {
            var isSel = m.Id == _selected.Id;
            var img = new Border
            {
                Width = 214, Height = 120, CornerRadius = new CornerRadius(14), ClipToBounds = true,
                Background = new ImageBrush(WallpaperArt.Render(m, 428, 240)) { Stretch = Stretch.UniformToFill },
                BorderBrush = Ui.Brush(isSel ? "TextBrush" : "LineBrush"), BorderThickness = new Thickness(isSel ? 2 : 1),
            };
            var name = Ui.Row(Ui.Text(m.Name, "Body"));
            if (m.Id == active?.Id) name.Children.Add(Ui.Dot("GoodBrush", 6).Spaced(new Thickness(8, 1, 0, 0)));
            var item = Ui.Stack(img, name.Spaced(new Thickness(2, 10, 0, 0)), Ui.Text(m.Tagline, "Muted", new Thickness(2, 2, 0, 0)));
            item.Width = 214;
            item.Margin = new Thickness(0, 0, 20, 28);
            var mode = m;
            Blocks.OnClick(item, () => { _selected = mode; Rebuild(); });
            Motion.Lift(item, 4);
            gallery.Children.Add(item);
        }
        Add(gallery);

        Add(Blocks.Divider(12, 28));
        Add(Blocks.SectionHeader("Restore & safety", "A restore point is written before every change. Pick one to go back to it."));
        var points = RestoreEngine.List().Take(6).ToList();
        if (points.Count == 0) Add(Ui.Text("No restore points yet.", "Muted"));
        for (int i = 0; i < points.Count; i++)
        {
            var p = points[i];
            var btn = new Button { Content = "Restore", Style = Ui.Res<Style>("LinkButton") };
            btn.Click += async (_, _) =>
            {
                if (MainWindow.Current is { } w && await w.ConfirmAsync("Restore this point?", $"Windows settings go back to \"{p.Reason}\" ({p.CreatedLabel}).", "Restore"))
                { RestoreEngine.Restore(p); Rebuild(); }
            };
            Add(Ui.Setting(p.Reason, p.CreatedLabel, btn, divider: i < points.Count - 1));
        }
    }
}

public sealed class TaskbarPage : PageBase
{
    DesktopPreview? _preview;

    public TaskbarPage() : base("DESKSPACE", "Taskbar", "Everything Windows officially lets you change, previewed live. Anything that needs another tool says so.") => Build();

    void Changed() { WinTweaks.Broadcast(); _preview?.Show(PreviewState.Live()); }

    protected override void Build()
    {
        bool w11 = SystemInfo.IsWindows11;
        _preview = new DesktopPreview(PreviewState.Live(), 260, showWidgets: false);
        Add(_preview);

        Section("LAYOUT");
        Add(Ui.Setting("Alignment", "Where your apps sit.",
            Ui.Segments(["Left", "Center"], WinTweaks.TaskbarCentered ? 1 : 0, i => { WinTweaks.TaskbarCentered = i == 1; Changed(); }, w11),
            w11 ? Support.Available : Support.Unsupported));
        Add(Ui.Setting("Search", "How search appears on the taskbar.",
            Ui.Segments(["Hidden", "Icon", "Box"], WinTweaks.SearchMode, i => { WinTweaks.SearchMode = i; Changed(); })));
        Add(Ui.Setting("Task View button", "Virtual desktops.",
            Ui.Switch(WinTweaks.TaskViewButton, v => { WinTweaks.TaskViewButton = v; Changed(); })));
        Add(Ui.Setting("Small buttons", w11 ? "Microsoft removed this option on Windows 11." : "Compact taskbar buttons.",
            Ui.Switch(WinTweaks.SmallTaskbarButtons, v => { WinTweaks.SmallTaskbarButtons = v; Changed(); }, !w11),
            w11 ? Support.Unsupported : Support.Available, divider: false));

        Section("APPEARANCE");
        Add(Ui.Setting("Accent color on Start and taskbar", "Only visible while Windows is in dark mode.",
            Ui.Switch(WinTweaks.AccentOnTaskbar, v => { WinTweaks.AccentOnTaskbar = v; Changed(); }), Support.Partial));
        Add(Ui.Setting("Transparency", "Follows Transparency effects in Desktop Studio.",
            Ui.Switch(WinTweaks.Transparency, v => { WinTweaks.Transparency = v; Changed(); })));
        Add(Ui.Setting("Custom opacity, blur and height", "Not exposed by Windows. TranslucentTB or Windhawk can do it, see Settings / Integrations.",
            new Button { Content = "Integrations  \u2192", Style = Ui.Res<Style>("LinkButton") }.Tap(() => MainWindow.Current?.Navigate("settings-integrations")),
            Support.External, divider: false));

        Section("TROUBLESHOOTING");
        Add(Ui.Setting("Changes not showing?", "Some builds refresh the taskbar only after Explorer restarts. Open File Explorer windows will close.",
            Ui.Ghost("Restart Explorer", async () =>
            {
                if (MainWindow.Current is { } w && await w.ConfirmAsync("Restart Explorer?", "The taskbar and desktop reload in a second. Open File Explorer windows will close.", "Restart"))
                    WinTweaks.RestartExplorer();
            }), divider: false));
    }
}

public sealed class StartMenuPage : PageBase
{
    public StartMenuPage() : base("DESKSPACE", "Start Menu", "Shape Start with what Windows provides. ELARA never replaces the shell behind your back.") => Build();

    protected override void Build()
    {
        bool w11 = SystemInfo.IsWindows11;
        var layouts = new[] { ("Default", "Balanced"), ("More pins", "Extra row of apps"), ("More recommendations", "Extra recent items") };

        var row = new WrapPanel();
        for (int i = 0; i < layouts.Length; i++)
        {
            int idx = i;
            bool sel = WinTweaks.StartLayout == i;
            var mock = StartMock(i, sel);
            var item = Ui.Stack(mock, Ui.Text(layouts[i].Item1, "Body", new Thickness(2, 12, 0, 0)), Ui.Text(layouts[i].Item2, "Muted", new Thickness(2, 2, 0, 0)));
            item.Margin = new Thickness(0, 0, 24, 0);
            item.Opacity = w11 ? 1 : 0.4;
            if (w11)
            {
                Blocks.OnClick(item, () => { WinTweaks.StartLayout = idx; Rebuild(); });
                Motion.Lift(item, 3);
            }
            row.Children.Add(item);
        }
        Add(Ui.Row(Ui.Text("LAYOUT", "Label"), w11 ? new Border() : Ui.Badge(Support.Unsupported).Spaced(new Thickness(10, -3, 0, 0))));
        Add(row.Spaced(new Thickness(0, 16, 0, 0)));

        Section("CONTENT");
        Add(Ui.Setting("Recently opened files", "Recent files in Start, Jump Lists and File Explorer.",
            Ui.Switch(WinTweaks.StartRecentFiles, v => WinTweaks.StartRecentFiles = v)));
        Add(Ui.Setting("Recently added and most used apps", "Lets Windows track app launches for Start.",
            Ui.Switch(WinTweaks.StartRecentApps, v => WinTweaks.StartRecentApps = v), divider: false));

        Section("ORGANIZATION");
        Add(Ui.Setting("Groups, categories and favorites", "A launcher inside ELARA with your own groups and quick search. In development.", null, Support.Planned));
        Add(Ui.Setting("Full Start replacement", "Only through external shells like Open-Shell or StartAllBack. Detected in Integrations, never forced.", null, Support.External, divider: false));
    }

    static Border StartMock(int layout, bool selected)
    {
        int pinRows = layout == 1 ? 4 : layout == 2 ? 2 : 3;
        int recRows = layout == 2 ? 3 : layout == 1 ? 1 : 2;
        var sp = new StackPanel { Margin = new Thickness(16) };
        sp.Children.Add(new Border { Height = 10, CornerRadius = new CornerRadius(5), Background = Ui.Brush("Line2Brush"), Margin = new Thickness(0, 0, 0, 14) });
        for (int r = 0; r < pinRows; r++)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 7) };
            for (int c = 0; c < 6; c++) line.Children.Add(new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(4), Background = Ui.Brush("SoftBrush"), Opacity = 0.55, Margin = new Thickness(0, 0, 7, 0) });
            sp.Children.Add(line);
        }
        sp.Children.Add(new Border { Height = 1, Background = Ui.Brush("Line2Brush"), Margin = new Thickness(0, 6, 0, 10) });
        for (int r = 0; r < recRows; r++)
            sp.Children.Add(new Border { Height = 8, Width = 110 - r * 18, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(4), Background = Ui.Brush("Line2Brush"), Margin = new Thickness(0, 0, 0, 7) });
        return new Border
        {
            Width = 180, Height = 210, CornerRadius = new CornerRadius(16), Child = sp,
            Background = Ui.Brush("SurfaceBrush"), BorderBrush = Ui.Brush(selected ? "TextBrush" : "LineBrush"), BorderThickness = new Thickness(selected ? 2 : 1),
        };
    }
}

public sealed class DockPage : PageBase
{
    public DockPage() : base("DESKSPACE", "Dock", "An independent dock that lives next to the taskbar.") => Build();

    protected override void Build()
    {
        Add(Blocks.Empty("\uE8A9", "The Dock is being built",
            "Apps, folders, magnification, auto-hide and profiles arrive together, once they run reliably on every monitor setup. Nothing here is simulated in the meantime."));
        Section("PLANNED");
        var items = new[]
        {
            ("Apps, shortcuts and folders", "Drag to pin, reorder freely."),
            ("Magnification and hover motion", "Smooth, GPU friendly, respects Reduce motion."),
            ("Size, spacing, position, transparency", "Per monitor."),
            ("Auto-hide and profiles", "Switch sets per theme or time of day."),
        };
        for (int i = 0; i < items.Length; i++) Add(Ui.Setting(items[i].Item1, items[i].Item2, null, Support.Planned, divider: i < items.Length - 1));
    }
}

public static class ButtonExtensions
{
    public static Button Tap(this Button b, Action a)
    {
        b.Click += (_, _) => a();
        return b;
    }
}
