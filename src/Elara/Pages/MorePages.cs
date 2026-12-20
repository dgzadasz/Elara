using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Elara.Core;
using Elara.Deskspace;
using Elara.UI;
using Microsoft.Win32;

namespace Elara.Pages;

public sealed class CommunityThemesPage : PageBase
{
    public CommunityThemesPage() : base("COMMUNITY", "Themes", "Share your setup as a single .elara file, or install one from someone else. Packages hold settings and one image, never code.") => Build();

    protected override void Build()
    {
        var actions = Ui.Row(
            Ui.Primary("Export my setup…", Export),
            Ui.Ghost("Install a package…", Import).Spaced(new Thickness(10, 0, 0, 0)));
        Add(actions);

        Section("INSTALLED");
        var installed = ThemePackages.Installed();
        if (installed.Count == 0)
        {
            Add(Blocks.Empty("\uE790", "No packages installed", "Export your current look to share it, or install a .elara file someone sent you."));
        }
        else
        {
            var wrap = new WrapPanel { Margin = new Thickness(0, 0, -20, 0) };
            foreach (var t in installed) wrap.Children.Add(PackageTile(t));
            Add(wrap);
        }

        Section("ONLINE GALLERY");
        Add(Ui.Setting("Browse and update community themes", "The package format is ready. The online gallery opens once moderation and hosting are in place.", null, Support.Planned, divider: false));
    }

    StackPanel PackageTile(InstalledTheme t)
    {
        var pic = t.WallpaperPath is string wp && File.Exists(wp)
            ? Blocks.Picture(wp, 560, 150, 14)
            : new Border { Height = 150, CornerRadius = new CornerRadius(14), Background = Ui.Brush("SurfaceBrush") };
        pic.Width = 266;
        var m = t.Manifest;
        var apply = new Button { Content = "Apply", Style = Ui.Res<Style>("LinkButton"), Margin = new Thickness(0, 0, 16, 0) };
        apply.Click += async (_, _) =>
        {
            if (MainWindow.Current is { } w && await w.ConfirmAsync($"Apply {m.Name}?", "A restore point is created first, so you can go back from Themes.", "Apply"))
                ThemePackages.Apply(t);
        };
        var del = new Button { Content = "Remove", Style = Ui.Res<Style>("LinkButton") };
        del.Click += async (_, _) =>
        {
            if (MainWindow.Current is { } w && await w.ConfirmAsync($"Remove {m.Name}?", "The package is deleted from ELARA. Your current Windows look does not change.", "Remove"))
            { ThemePackages.Delete(t); Rebuild(); }
        };
        var sp = Ui.Stack(pic,
            Ui.Text(m.Name, "Body", new Thickness(2, 12, 0, 0)),
            Ui.Text($"{(m.Author.Length > 0 ? m.Author + " · " : "")}v{m.Version} · {(m.Dark ? "Dark" : "Light")}", "Muted", new Thickness(2, 2, 0, 8)),
            Ui.Row(apply, del).Spaced(new Thickness(2, 0, 0, 0)));
        sp.Width = 266;
        sp.Margin = new Thickness(0, 0, 20, 28);
        Motion.Lift(sp, 3);
        return sp;
    }

    void Export()
    {
        var dlg = new SaveFileDialog { Title = "Export theme", Filter = "ELARA theme|*.elara", FileName = $"{Modes.Active?.Name ?? "My setup"}.elara" };
        if (dlg.ShowDialog() != true) return;
        ThemePackages.ExportCurrent(dlg.FileName, Path.GetFileNameWithoutExtension(dlg.FileName), Environment.UserName);
        Notifications.Post("Community", "Theme exported", Path.GetFileName(dlg.FileName));
    }

    void Import()
    {
        var dlg = new OpenFileDialog { Title = "Install theme", Filter = "ELARA theme|*.elara" };
        if (dlg.ShowDialog() != true) return;
        try { ThemePackages.Import(dlg.FileName); Rebuild(); }
        catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException or IOException)
        {
            Log.Warn($"theme import rejected: {ex.Message}");
            Notifications.Post("Community", "Package rejected", ex.Message);
        }
    }
}

public sealed class CommunityPage : PageBase
{
    readonly string _glyph, _emptyTitle, _emptyText;
    readonly (string Text, string Key)? _link;

    CommunityPage(string title, string subtitle, string glyph, string emptyTitle, string emptyText, (string, string)? link) : base("COMMUNITY", title, subtitle)
    {
        _glyph = glyph; _emptyTitle = emptyTitle; _emptyText = emptyText; _link = link;
        Build();
    }

    public static CommunityPage Widgets() => new("Widgets", "Widgets made by other people.", "\uECA5",
        "Community widgets are coming",
        "They will use the documented, sandboxed widget format, so a shared widget can never run code on your PC. Meanwhile, the built-in widgets are in Widget Studio.",
        ("Open Widget Studio", "widgets"));

    public static CommunityPage Wallpapers() => new("Wallpapers", "Wallpapers shared by other people, credited to their authors.", "\uEB9F",
        "Community wallpapers are coming",
        "Every image will carry its author and license. Until then, import your own images in Wallpaper Studio.",
        ("Open Wallpaper Studio", "wallpapers"));

    protected override void Build()
    {
        Button? action = null;
        if (_link is { } l) action = Ui.Ghost(l.Text, () => MainWindow.Current?.Navigate(l.Key));
        Add(Blocks.Empty(_glyph, _emptyTitle, _emptyText, action));
    }
}

public sealed class GeneralSettingsPage : PageBase
{
    public GeneralSettingsPage() : base("SETTINGS", "General", "Startup, notifications and where ELARA keeps its data.") => Build();

    protected override void Build()
    {
        var s = AppSettings.Current;
        Section("STARTUP");
        Add(Ui.Setting("Start with Windows", "Starts minimized. Widgets, device and battery monitoring keep running.",
            Ui.Switch(Startup.IsEnabled(), v => { Startup.Set(v); s.StartWithWindows = v; s.Save(); })));
        Add(Ui.Setting("Device notifications", "New, disconnected and reconnected peripherals.",
            Ui.Switch(s.DeviceNotifications, v => { s.DeviceNotifications = v; s.Save(); })));
        Add(Ui.Setting("Battery notifications", "Thresholds live on the Battery page.",
            Ui.Switch(s.BatteryNotifications, v => { s.BatteryNotifications = v; s.Save(); }), divider: false));

        Section("INSTALLATION");
        var installed = Elara.Setup.SetupEngine.Detect();
        if (installed is not null)
        {
            Add(Ui.Setting($"Installed · version {installed.Version.ToString(3)}", installed.Directory, Open("Open folder", installed.Directory)));
            var remove = new Button { Content = "Uninstall…", Style = Ui.Res<Style>("LinkButton") };
            remove.Click += (_, _) =>
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(installed.ExePath, "--uninstall") { UseShellExecute = true }); }
                catch (Exception ex) { Notifications.Post("ELARA", "Could not start the uninstaller", ex.Message); }
            };
            Add(Ui.Setting("Uninstall ELARA", "Choose between a normal uninstall that keeps your settings and a complete one that removes everything ELARA created.", remove, divider: false));
        }
        else
            Add(Ui.Setting(AppPaths.IsPortable ? "Portable copy" : "Not installed", "This copy runs without being installed. Run ELARA-Setup.exe to install it with shortcuts, updates and a clean uninstaller.", null, divider: false));

        Section("DATA");
        Add(Ui.Setting("Your data", AppPaths.Root, Open("Open folder", AppPaths.Root)));
        Add(Ui.Setting("Backups", "Restore points are plain JSON files.", Open("Open", AppPaths.Backups)));
        Add(Ui.Setting("Logs", "One file per day. Attach it when reporting a bug.", Open("Open", AppPaths.Logs), divider: false));

        Section("COMPATIBILITY  ·  " + $"{SystemInfo.ProductName} {SystemInfo.DisplayVersion} · build {SystemInfo.Build}".ToUpperInvariant());
        var all = Compatibility.All();
        for (int i = 0; i < all.Count; i++)
            Add(Ui.Setting($"{all[i].Area} — {all[i].Feature}", all[i].Note, Ui.Badge(all[i].Support), divider: i < all.Count - 1));

        Section("ABOUT");
        Add(Ui.Text($"ELARA {UpdateManager.Current.ToString(3)} · YOUR WINDOWS. YOUR EXPERIENCE.", "Body"));
        Add(Ui.Text("Copyright © 2026 dgzadasz. All rights reserved.", "Muted", new Thickness(0, 4, 0, 0)));
    }

    static Button Open(string text, string path) => new Button { Content = text + "  \u2197", Style = Ui.Res<Style>("LinkButton") }
        .Tap(() => Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true }));
}

public sealed class AppearanceSettingsPage : PageBase
{
    public AppearanceSettingsPage() : base("SETTINGS", "Appearance", "How ELARA itself looks and moves.") => Build();

    protected override void Build()
    {
        var s = AppSettings.Current;
        Section("LANGUAGE");
        var current = Loc.IsAuto ? $"Automatic · {Loc.Current.Name}" : Loc.Current.Name;
        Add(Ui.Setting("Language", "ELARA starts in the language Windows uses. Pick another one any time.",
            Ui.Ghost(current, OpenPicker)));
        Add(Ui.Setting("Your own translation", "Drop a language file in this folder to fix or add translations. Same format as the built-in ones.",
            new Button { Content = "Open folder  \u2197", Style = Ui.Res<Style>("LinkButton") }.Tap(() =>
            {
                Directory.CreateDirectory(Loc.CustomFolder);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Loc.CustomFolder}\"") { UseShellExecute = true });
            }), divider: false));

        Section("MOTION");
        Add(Ui.Setting("Reduce motion", "Turns off page transitions, hover movement and animated gauges. ELARA also follows Windows' own animation setting.",
            Ui.Switch(s.ReduceMotion, v => { s.ReduceMotion = v; s.Save(); })));
        Add(Ui.Setting("Reduce visual effects", "Removes shadows and glows. Useful on older or low-power PCs.",
            Ui.Switch(s.ReduceEffects, v => { s.ReduceEffects = v; s.Save(); }), divider: false));

        Section("THEME");
        Add(Ui.Setting("ELARA theme", "Monochrome dark, by design. A light variant is planned.", null, Support.Planned, divider: false));    }

    static void OpenPicker()
    {
        var w = MainWindow.Current;
        if (w is null) return;
        var list = new StackPanel();
        var search = new TextBox { Style = Ui.Res<Style>("Field"), Margin = new Thickness(0, 18, 0, 14) };

        void Fill()
        {
            list.Children.Clear();
            var q = search.Text.Trim();
            var rows = new List<(string Code, string Name, string Sub)> { ("", "Automatic", $"Follows Windows · {Loc.Languages.FirstOrDefault(l => l.Code == Loc.Detect())?.Name}") };
            rows.AddRange(Loc.Languages.Select(l => (l.Code, l.Name, l.Name == l.English ? l.CoverageLabel : $"{l.English} · {l.CoverageLabel}")));
            foreach (var (code, name, sub) in rows)
            {
                if (q.Length > 0 && !(name.Contains(q, StringComparison.CurrentCultureIgnoreCase) || sub.Contains(q, StringComparison.CurrentCultureIgnoreCase) || code.StartsWith(q, StringComparison.OrdinalIgnoreCase))) continue;
                bool selected = code.Length == 0 ? Loc.IsAuto : !Loc.IsAuto && Loc.Current.Code == code;
                var row = new Grid { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 2) };
                var bg = new Border { CornerRadius = new CornerRadius(18), Background = Ui.Brush(selected ? "Surface2Brush" : "HoverBrush"), Opacity = selected ? 1 : 0 };
                row.Children.Add(bg);
                var texts = Ui.Stack(Ui.Text(name, "Body"), Ui.Text(sub, "Muted", new Thickness(0, 2, 0, 0)));
                texts.Margin = new Thickness(14, 10, 14, 10);
                row.Children.Add(texts);
                if (selected)
                {
                    var check = Ui.Icon("\uE73E", 13, "TextBrush");
                    check.HorizontalAlignment = HorizontalAlignment.Right;
                    check.Margin = new Thickness(0, 0, 16, 0);
                    row.Children.Add(check);
                }
                else
                {
                    row.MouseEnter += (_, _) => bg.Opacity = 1;
                    row.MouseLeave += (_, _) => bg.Opacity = 0;
                }
                Blocks.OnClick(row, () => { w.CloseOverlay(); Loc.Set(code.Length == 0 ? null : code); });
                list.Children.Add(row);
            }
        }
        search.TextChanged += (_, _) => Fill();
        Fill();

        var scroll = new ScrollViewer { Content = list, Height = 440, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var panel = new Border
        {
            Width = 520, Padding = new Thickness(28), CornerRadius = new CornerRadius(26), Background = Ui.Brush("SurfaceBrush"),
            BorderBrush = Ui.Brush("LineBrush"), BorderThickness = new Thickness(1),
            Child = Ui.Stack(
                Ui.Text("Language", "H1"),
                Ui.Text($"{Loc.Languages.Count} languages. Portuguese and English are complete; the others translate menus and common actions, and show the rest in English.", "Muted", new Thickness(0, 6, 0, 0)),
                search, scroll),
        };
        w.ShowOverlay(panel);
        search.Focus();
    }
}

public sealed class IntegrationsPage : PageBase
{
    static readonly HashSet<string> Busy = [];
    static string _status = "";

    public IntegrationsPage() : base("SETTINGS", "Integrations", "Tools that do what Windows doesn't expose. Install, open or remove them from here, or let ELARA handle the same job itself.") => Build();

    protected override void Build()
    {
        var list = Integrations.Detect();
        if (!Integrations.WingetAvailable)
            Add(Ui.Row(Ui.Icon("\uE946", 14, "WarnBrush"), Ui.Text("winget (App Installer) is not on this PC, so installs open the publisher's page instead. Get App Installer from the Microsoft Store to install with one click.", "Body", new Thickness(12, 0, 0, 0))).Spaced(new Thickness(0, 0, 0, 18)));

        var group = new StackPanel();
        for (int i = 0; i < list.Count; i++) group.Children.Add(Row(list[i], i < list.Count - 1));
        Add(new Border { Style = Ui.Res<Style>("Group"), Child = group });
        if (_status.Length > 0) Add(Ui.Text(_status, "Muted", new Thickness(2, 16, 0, 0)));
        Add(Ui.Text("Installs come from each publisher's official package through winget, Windows' own package manager, and only after you confirm. Windows may ask for permission. These are third-party programs: ELARA does not change what they do.", "Muted", new Thickness(2, 16, 0, 0)));
    }

    Grid Row(Integration it, bool divider)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var state = Busy.Contains(it.Name) ? Ui.Pill("Working…", "InfoBrush", "#149DB4FF")
                  : it.Installed ? Ui.Pill("Installed", "GoodBrush", "#1486E3AE") : Ui.Pill("Not installed", "FaintBrush", "#0FFFFFFF");
        state.Margin = new Thickness(10, 0, 0, 0);
        var left = Ui.Stack(Ui.Row(Ui.Text(it.Name, "Body"), state), Ui.Text($"{it.Purpose} · {it.Publisher}", "Muted", new Thickness(0, 3, 0, 0)));
        var elara = new Button { Content = $"Use ELARA instead: {it.ElaraLabel}  \u2192", Style = Ui.Res<Style>("LinkButton"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        if (it.Installed) elara.Content = $"Configure with ELARA: {it.ElaraLabel}  \u2192";
        elara.Click += (_, _) => MainWindow.Current?.Navigate(it.ElaraRoute);
        left.Children.Add(elara);
        left.Margin = new Thickness(0, 16, 24, 16);
        g.Children.Add(left);

        var actions = Ui.Row();
        actions.VerticalAlignment = VerticalAlignment.Center;
        bool busy = Busy.Contains(it.Name);
        if (it.Installed)
        {
            if (it.Launcher is not null) actions.Children.Add(Ui.Primary("Open", () => Integrations.Open(it)));
            var remove = Ui.Ghost("Uninstall", () => _ = Uninstall(it));
            remove.IsEnabled = !busy;
            actions.Children.Add(remove.Spaced(new Thickness(10, 0, 0, 0)));
        }
        else
        {
            var install = it.WingetId is not null && Integrations.WingetAvailable
                ? Ui.Primary("Install", () => _ = Install(it))
                : Ui.Ghost(it.StoreUrl is not null ? "Get on Steam  \u2197" : "Get it  \u2197", () => Integrations.OpenStore(it));
            install.IsEnabled = !busy;
            actions.Children.Add(install);
        }
        Grid.SetColumn(actions, 1);
        g.Children.Add(actions);

        if (divider)
        {
            var line = new Border { Height = 1, Background = new SolidColorBrush(Color.FromArgb(0x0E, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Bottom };
            Grid.SetColumnSpan(line, 2);
            g.Children.Add(line);
        }
        return g;
    }

    async Task Install(Integration it)
    {
        if (MainWindow.Current is not { } w) return;
        if (!await w.ConfirmAsync($"Install {it.Name}?",
                $"{it.Name} by {it.Publisher} is installed from its official package with winget. It is a separate program with its own settings and uninstaller. Windows may ask for permission.", "Install")) return;
        await Run(it, "Installing", async () => await Integrations.InstallAsync(it), "installed");
    }

    async Task Uninstall(Integration it)
    {
        if (MainWindow.Current is not { } w) return;
        if (!await w.ConfirmAsync($"Uninstall {it.Name}?", $"{it.Name} is removed with its own uninstaller. Its settings may be removed too. ELARA's own settings are not affected.", "Uninstall")) return;
        await Run(it, "Removing", async () => await Integrations.UninstallAsync(it), "removed");
    }

    async Task Run(Integration it, string verb, Func<Task<int>> work, string done)
    {
        Busy.Add(it.Name);
        _status = $"{verb} {it.Name}…";
        Rebuild();
        try
        {
            var code = await work();
            var now = Integrations.Detect().First(x => x.Name == it.Name);
            bool ok = done == "installed" ? now.Installed : !now.Installed;
            _status = ok ? $"{it.Name} was {done}." : $"{it.Name} was not {done} (code {code}). Details are in the log.";
            Notifications.Post("Integrations", ok ? $"{it.Name} {done}" : $"{it.Name} not {done}", _status);
        }
        catch (Exception ex)
        {
            _status = ex.Message;
            Log.Error($"integration {it.Name} failed", ex);
        }
        finally
        {
            Busy.Remove(it.Name);
            Rebuild();
        }
    }
}

public sealed class UpdatesPage : PageBase
{
    string _status = "";
    bool _busy;
    double _progress = -1;

    public UpdatesPage() : base("SETTINGS", "Updates", "ELARA checks GitHub Releases. Nothing is downloaded or installed until you confirm.") => Build();

    protected override void Build()
    {
        var s = AppSettings.Current;
        var r = UpdateManager.Available;

        var head = Ui.Stack(
            Ui.Text("INSTALLED", "Label"),
            Ui.Text($"ELARA {UpdateManager.Current.ToString(3)}", "PageTitle", new Thickness(0, 8, 0, 0)),
            Ui.Text(r is not null ? $"Version {r.Version.ToString(3)} is available." :
                    s.LastUpdateCheck is DateTime t ? $"Last checked {t:dd/MM HH:mm}." : "Not checked yet.", "Muted", new Thickness(0, 6, 0, 0)));
        Add(head);

        var buttons = Ui.Row();
        var check = Ui.Primary(_busy ? "Checking…" : "Check now", async () => await Check());
        check.IsEnabled = !_busy;
        buttons.Children.Add(check);
        if (r is not null)
        {
            var install = Ui.Ghost(r.AssetName is null ? "Open release page" : $"Download {r.AssetName}", async () => await Install(r));
            install.IsEnabled = !_busy;
            buttons.Children.Add(install.Spaced(new Thickness(10, 0, 0, 0)));
        }
        buttons.Margin = new Thickness(0, 22, 0, 0);
        Add(buttons);

        if (_progress >= 0)
        {
            var track = new Grid { Height = 3, Width = 360, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 18, 0, 0) };
            track.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = Ui.Brush("Line2Brush") });
            track.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = Ui.Brush("TextBrush"), Width = 360 * _progress, HorizontalAlignment = HorizontalAlignment.Left });
            Add(track);
        }
        if (_status.Length > 0) Add(Ui.Text(_status, "Muted", new Thickness(0, 14, 0, 0)));

        if (r is not null && r.Notes.Trim().Length > 0)
        {
            Section($"WHAT'S NEW IN {r.Tag}".ToUpperInvariant());
            var notes = Ui.Text(r.Notes.Trim(), "Body");
            notes.MaxWidth = 760;
            notes.HorizontalAlignment = HorizontalAlignment.Left;
            Add(notes);
        }

        Section("SOURCE");
        var repo = new TextBox { Style = Ui.Res<Style>("Field"), Text = s.UpdateRepo, Width = 280 };
        repo.LostFocus += (_, _) =>
        {
            var v = repo.Text.Trim();
            if (v == s.UpdateRepo) return;
            s.UpdateRepo = v;
            s.Save();
            _status = UpdateManager.RepoLooksValid(v) ? "Repository saved." : "Use the format owner/name, for example dgzadasz/Elara.";
            Rebuild();
        };
        Add(Ui.Setting("GitHub repository", "Where releases are published (owner/name).", repo));
        Add(Ui.Setting("Check automatically", "At most twice a day, when ELARA starts. You still confirm every install.",
            Ui.Switch(s.AutoCheckUpdates, v => { s.AutoCheckUpdates = v; s.Save(); }), divider: false));
    }

    async Task Check()
    {
        _busy = true; _status = ""; Rebuild();
        try
        {
            var r = await UpdateManager.CheckAsync();
            _status = r is null ? "You're on the latest version." : $"ELARA {r.Version.ToString(3)} is ready to download.";
        }
        catch (Exception ex)
        {
            _status = ex is System.Net.Http.HttpRequestException ? "Could not reach GitHub. Check your connection." : ex.Message;
            Log.Warn($"update check failed: {ex.Message}");
        }
        _busy = false;
        Rebuild();
    }

    async Task Install(ReleaseInfo r)
    {
        var w = MainWindow.Current;
        if (w is null) return;
        if (r.AssetUrl is null) { UpdateManager.OpenPage(r.PageUrl); return; }

        var size = r.AssetSize > 0 ? $" ({r.AssetSize / 1048576.0:0.0} MB)" : "";
        if (!await w.ConfirmAsync($"Download ELARA {r.Version.ToString(3)}?", $"{r.AssetName}{size} from github.com. You'll be asked again before anything is installed.", "Download")) return;

        _busy = true; _progress = 0; _status = "Downloading…"; Rebuild();
        try
        {
            var file = await UpdateManager.DownloadAsync(r, new Progress<double>(p => { if (p - _progress < 0.02 && p < 1) return; _progress = p; Rebuild(); }));
            _busy = false; _progress = -1;
            bool exe = file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
            _status = "Downloaded.";
            Rebuild();
            if (await w.ConfirmAsync(exe ? "Install now?" : "Open the download?",
                    exe ? "ELARA closes and the installer starts. Your settings, widgets and backups are kept." : "The portable zip is shown in File Explorer. Replace your ELARA folder with its contents.",
                    exe ? "Install" : "Show file"))
                UpdateManager.Launch(file);
        }
        catch (Exception ex)
        {
            _busy = false; _progress = -1;
            _status = $"Download failed: {ex.Message}";
            Log.Warn($"update download failed: {ex.Message}");
            Rebuild();
        }
    }
}
