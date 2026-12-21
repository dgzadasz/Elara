using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Elara.Core;
using Elara.UI;
using Elara.Widgets;

namespace Elara.Pages;

public sealed class OptimizationPage : PageBase
{
    static bool _running;
    static string _status = "";

    public OptimizationPage() : base("PERFORMANCE", "Optimization",
        "Speed up Windows with Chris Titus Tech's WinUtil (christitus.com). Pick the tweaks here; ELARA runs WinUtil with exactly that selection.") => Build();

    static HashSet<string> Selection => [.. AppSettings.Current.WinUtilSelection];

    static void Save(IEnumerable<string> keys)
    {
        AppSettings.Current.WinUtilSelection = keys.Distinct().ToList();
        AppSettings.Current.Save();
    }

    protected override void Build()
    {
        var s = AppSettings.Current;
        var sel = Selection;

        var head = Ui.Stack(
            Ui.Text("POWERED BY WINUTIL", "Label"),
            Ui.Text("Chris Titus Tech's Windows Utility", "PageTitle", new Thickness(0, 8, 0, 0)),
            Ui.Text("Open source (MIT), used by millions. It is downloaded fresh from christitus.com every time and runs with administrator rights after Windows asks you.", "Muted", new Thickness(0, 6, 0, 0)));
        var links = Ui.Row(
            new Button { Content = "Source code on GitHub  \u2197", Style = Ui.Res<Style>("LinkButton") }.Tap(() => Process.Start(new ProcessStartInfo(WinUtil.Source) { UseShellExecute = true })),
            new Button { Content = "Open the full WinUtil  \u2197", Style = Ui.Res<Style>("LinkButton"), Margin = new Thickness(22, 0, 0, 0) }.Tap(async () =>
            {
                if (MainWindow.Current is { } w && await w.ConfirmAsync("Open WinUtil?",
                        "WinUtil opens in its own window with every tweak, app installs, Windows Update settings and an undo for its tweaks. Windows will ask for administrator permission.", "Open"))
                    WinUtil.OpenFull();
            }));
        links.Margin = new Thickness(0, 14, 0, 0);
        head.Children.Add(links);
        Add(new Border { Style = Ui.Res<Style>("Surface"), Padding = new Thickness(28), Child = head, Margin = new Thickness(0, 0, 0, 10) });

        Section("PRESETS");
        var presets = new WrapPanel();
        foreach (var (name, text) in new[]
        {
            ("Minimal", "Four safe changes for every PC."), ("Standard", "WinUtil's balanced default."),
            ("Advanced", "Deeper changes for power users."), ("Gaming", "ELARA's pick for more FPS and less background work."),
        })
        {
            var keys = WinUtil.Presets[name];
            bool active = sel.SetEquals(keys);
            var b = new Button { Style = Ui.Res<Style>(active ? "PrimaryButton" : "GhostButton"), Margin = new Thickness(0, 0, 10, 10), Padding = new Thickness(18, 12, 18, 12) };
            b.Content = Ui.Stack(Ui.Text(name, "Body"), Ui.Text(text, "Muted"));
            b.Click += (_, _) => { Save(keys); Rebuild(); };
            presets.Children.Add(b);
        }
        Add(presets);

        Section("SAFETY");
        Add(Ui.Setting("Create a restore point first", "WinUtil makes a Windows restore point before changing anything. Strongly recommended.",
            Ui.Switch(s.WinUtilRestorePoint, v => { s.WinUtilRestorePoint = v; s.Save(); })));

        void List(string label, bool advanced)
        {
            Section(label);
            foreach (var t in WinUtil.Catalog.Where(t => t.Advanced == advanced))
                Add(Ui.Setting(t.Title, t.Description, Ui.Switch(sel.Contains(t.Key), on =>
                {
                    var now = Selection;
                    if (on) now.Add(t.Key); else now.Remove(t.Key);
                    Save(now);
                }, !_running)));
        }
        List("ESSENTIAL", false);
        List("ADVANCED (CAUTION)", true);

        var count = Selection.Count;
        var apply = Ui.Primary(_running ? "WinUtil is running…" : count == 0 ? "Choose tweaks" : $"Apply {count} tweaks with WinUtil", async () => await Apply());
        apply.IsEnabled = !_running && count > 0;
        apply.HorizontalAlignment = HorizontalAlignment.Left;
        apply.Margin = new Thickness(0, 26, 0, 0);
        Add(apply);
        if (_status.Length > 0) Add(Ui.Text(_status, "Muted", new Thickness(0, 12, 0, 0)));
        else if (s.WinUtilLastRun is { } last) Add(Ui.Text(s.WinUtilLastCode == 0 ? $"Last run {last:dd/MM HH:mm}, finished." : $"Last run {last:dd/MM HH:mm}, code {s.WinUtilLastCode}.", "Muted", new Thickness(0, 12, 0, 0)));
        Add(Ui.Text("To undo WinUtil tweaks, open the full WinUtil and use Undo Selected Tweaks, or go back with the restore point. ELARA's own Restore covers only ELARA's settings.", "Muted", new Thickness(0, 16, 0, 0)));
    }

    async Task Apply()
    {
        if (MainWindow.Current is not { } w) return;
        var keys = Selection;
        if (!await w.ConfirmAsync($"Apply {keys.Count} tweaks?",
                AppSettings.Current.WinUtilRestorePoint
                    ? "ELARA downloads WinUtil from christitus.com and runs it as administrator with your selection. A PowerShell window shows the progress. A restore point is created first. Some changes need a restart."
                    : "ELARA downloads WinUtil from christitus.com and runs it as administrator with your selection. A PowerShell window shows the progress. No restore point will be created. Some changes need a restart.", "Apply")) return;
        _running = true;
        _status = "Waiting for administrator permission…";
        Rebuild();
        try
        {
            var r = await WinUtil.ApplyAsync(keys, AppSettings.Current.WinUtilRestorePoint);
            _status = r.Cancelled ? "Cancelled: administrator permission was not given. Nothing changed."
                : r.Code == 0 && r.Skipped.Count > 0 ? $"Done: WinUtil applied {r.Applied.Count} tweaks and skipped {r.Skipped.Count} that are no longer in WinUtil. Restart Windows to finish."
                : r.Code == 0 ? $"Done: WinUtil applied {r.Applied.Count} tweaks. Restart Windows to finish."
                : $"WinUtil finished with code {r.Code}. Some tweaks may not have been applied; see the PowerShell window or WinUtil's log.";
            Notifications.Post("Optimization", r.Code == 0 && !r.Cancelled ? "Optimization finished" : "Optimization did not finish", _status);
        }
        catch (Exception ex)
        {
            _status = ex.Message;
            Log.Error("winutil", ex);
        }
        finally
        {
            _running = false;
            Rebuild();
        }
    }
}

public sealed class FpsPage : PageBase
{
    OverlayView? _preview;
    TextBlock? _liveGame;
    readonly Action<OverlaySnapshot> _onSample;

    public FpsPage() : base("PERFORMANCE", "FPS & Games",
        "An FPS counter over your games, and the Windows settings that affect frame rate and input delay.")
    {
        _onSample = snap =>
        {
            _preview?.Show(snap);
            if (_liveGame is not null)
                _liveGame.Text = snap.Frames is { } f ? string.Format(Loc.T("Measuring {0}: {1} FPS ({2})"), snap.Game ?? f.Process, Math.Round(f.Fps), f.Api)
                    : FrameMonitor.State switch
                    {
                        FrameState.Running => Loc.T("Measuring frames. Open a game to see its FPS here."),
                        FrameState.NeedsAccess => Loc.T("FPS needs permission to read Windows' frame events (see below)."),
                        FrameState.Failed => Loc.T("FPS measurement could not start. Details are in the log."),
                        _ => "",
                    };
        };
        Loaded += (_, _) => GameOverlay.Watch(_onSample);
        Unloaded += (_, _) => GameOverlay.Unwatch(_onSample);
        Build();
    }

    static void SaveOverlay()
    {
        AppSettings.Current.Save();
        GameOverlay.Apply();
    }

    static readonly (string Name, string Process)[] StretchGames =
    [
        ("VALORANT", "VALORANT-Win64-Shipping"),
        ("Counter-Strike 2", "cs2"),
        ("Fortnite", "FortniteClient-Win64-Shipping"),
        ("Apex Legends", "r5apex"),
        ("Rainbow Six Siege", "RainbowSix"),
        ("Call of Duty", "cod"),
    ];

    void BuildStretched()
    {
        var st = AppSettings.Current.Stretched;
        var native = Stretched.Native();
        var modes = Stretched.Modes().Where(m => m.Height <= native.Height && !(m.Width == native.Width && m.Height == native.Height)).ToList();
        Section("STRETCHED RESOLUTION");
        Add(Ui.Text("Play stretched in windowed fullscreen, so the FPS counter shows up. While the game runs, Windows switches to the resolution you pick, stretched to fill the screen, and goes back when the game closes. ELARA never touches the game, its files or its memory: it only changes the Windows resolution, like you would in Display settings. That is why it is safe with anti-cheats like Vanguard.", "Muted", new Thickness(2, 0, 0, 12)));

        void SaveStretch() { AppSettings.Current.Save(); Stretched.Apply(); }

        Add(Ui.Setting("Stretched resolution in games", Stretched.Active ? string.Format(Loc.T("On now for {0}."), Stretched.ActiveGame) : "Set the game to Windowed fullscreen (VALORANT: Video, General, Display mode).",
            Ui.Switch(st.Enabled, v => { st.Enabled = v; SaveStretch(); Rebuild(); }, modes.Count > 0)));

        var gameBox = new ComboBox { MinWidth = 260, ItemsSource = StretchGames.Select(g => g.Name).ToList() };
        gameBox.SelectedIndex = Math.Max(0, Array.FindIndex(StretchGames, g => st.Games.Contains(g.Process, StringComparer.OrdinalIgnoreCase)));
        gameBox.SelectionChanged += (_, _) => { st.Games = [StretchGames[gameBox.SelectedIndex].Process]; SaveStretch(); };
        Add(Ui.Setting("Game", "The resolution changes only while this game is open.", gameBox));

        var resBox = new ComboBox { MinWidth = 260, ItemsSource = modes.Select(m => m.ToString()).ToList() };
        resBox.SelectedIndex = modes.FindIndex(m => m.Width == st.Width && m.Height == st.Height);
        resBox.SelectionChanged += (_, _) =>
        {
            if (resBox.SelectedIndex < 0) return;
            st.Width = modes[resBox.SelectedIndex].Width; st.Height = modes[resBox.SelectedIndex].Height;
            SaveStretch();
        };
        Add(Ui.Setting("Resolution", string.Format(Loc.T("Your screen is {0}. Missing a resolution? Create it as a custom resolution in your graphics driver."), native.ToString()), resBox));

        Button test = null!;
        test = Ui.Ghost("Try for 6 seconds", async () =>
        {
            test.IsEnabled = false;
            var error = await Stretched.PreviewAsync(st.Width, st.Height);
            if (error is not null) Notifications.Post("Performance", "Could not switch the resolution", error);
            test.IsEnabled = true;
        });
        test.IsEnabled = !Stretched.Active;
        Add(Ui.Setting("Try it", "Switches now and comes back on its own. If the picture has black bars instead of filling the screen, set scaling to Full panel in AMD Software, or to Full-screen in NVIDIA Control Panel.", test, divider: false));
    }

    void BuildOverlay()
    {
        var o = AppSettings.Current.Overlay;

        // live preview over a dark "game" backdrop, in the chosen corner
        _preview = new OverlayView(o)
        {
            HorizontalAlignment = o.Corner is 1 or 3 ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            VerticalAlignment = o.Corner is 2 or 3 ? VerticalAlignment.Bottom : VerticalAlignment.Top,
            Margin = new Thickness(16),
        };
        var stage = new Border
        {
            Height = 220, CornerRadius = new CornerRadius(14), ClipToBounds = true,
            Background = new LinearGradientBrush(Color.FromRgb(0x1B, 0x22, 0x33), Color.FromRgb(0x0B, 0x0D, 0x12), 60),
            Child = new Grid { Children = { _preview } },
        };
        _liveGame = Ui.Text("", "Muted", new Thickness(2, 10, 0, 0));
        var head = Ui.Stack(Ui.Text("FPS COUNTER", "Label"), Ui.Text("On screen while you play", "PageTitle", new Thickness(0, 8, 0, 0)),
            Ui.Text("Choose where it sits, what it shows and when it appears. The preview below uses your real numbers.", "Muted", new Thickness(0, 6, 0, 16)), stage, _liveGame);
        Add(new Border { Style = Ui.Res<Style>("Surface"), Padding = new Thickness(28), Child = head, Margin = new Thickness(0, 0, 0, 10) });

        Section("OVERLAY");
        Add(Ui.Setting("Show the FPS counter", o.Hotkey ? "Ctrl + Alt + F hides and shows it at any time, also inside games." : "A small panel above your games. It never takes clicks or focus.",
            Ui.Switch(o.Enabled, v => { o.Enabled = v; SaveOverlay(); })));
        Add(Ui.Setting("When", "Games and fullscreen shows it over any game, and over any app in fullscreen, like VALORANT, a video or a browser. If a game in exclusive fullscreen hides it, switch that game to borderless or windowed fullscreen.",
            Ui.Segments(["Games and fullscreen", "Always"], o.OnlyInGames ? 0 : 1, i => { o.OnlyInGames = i == 0; SaveOverlay(); })));
        Add(Ui.Setting("Position", "Corner of the screen the game is on.",
            Ui.Segments(["Top left", "Top right", "Bottom left", "Bottom right"], o.Corner, i => { o.Corner = i; SaveOverlay(); Rebuild(); })));
        Add(Ui.Setting("Layout", "",
            Ui.Segments(["Row", "Column"], o.Vertical ? 1 : 0, i => { o.Vertical = i == 1; SaveOverlay(); Rebuild(); })));
        Add(Ui.Setting("Size", "",
            Ui.Segments(["Small", "Medium", "Large"], o.Size, i => { o.Size = i; SaveOverlay(); Rebuild(); })));

        var opacity = new Slider { Minimum = 0.3, Maximum = 1, Value = o.Opacity, Width = 220, Style = Ui.Res<Style>("ThinSlider"), SmallChange = 0.05, LargeChange = 0.1 };
        opacity.PreviewMouseUp += (_, _) => { o.Opacity = Math.Round(opacity.Value, 2); SaveOverlay(); Rebuild(); };
        opacity.LostKeyboardFocus += (_, _) => { o.Opacity = Math.Round(opacity.Value, 2); SaveOverlay(); };
        Add(Ui.Setting("Background opacity", "", opacity));
        Add(Ui.Setting("Colors by value", "FPS green from 60, yellow from 30, red below. GPU temperature yellow from 75 °C, red from 85 °C.",
            Ui.Switch(o.ColorFps, v => { o.ColorFps = v; SaveOverlay(); Rebuild(); })));
        Add(Ui.Setting("Shortcut Ctrl + Alt + F", "Shows or hides the counter without leaving the game.",
            Ui.Switch(o.Hotkey, v => { o.Hotkey = v; SaveOverlay(); Rebuild(); }), divider: false));

        Section("WHAT IT SHOWS");
        var chips = new WrapPanel();
        foreach (var (key, label) in OverlayMetric.All)
        {
            var chip = new System.Windows.Controls.Primitives.ToggleButton
            {
                IsChecked = o.Metrics.Contains(key), Content = label, Margin = new Thickness(0, 0, 8, 8),
                Cursor = System.Windows.Input.Cursors.Hand, Template = BatteryPage.ChipTemplate(),
            };
            chip.Click += (_, _) =>
            {
                o.Metrics.Remove(key);
                if (chip.IsChecked == true) o.Metrics.Add(key);
                o.Metrics = OverlayMetric.All.Select(m => m.Key).Where(o.Metrics.Contains).ToList();
                SaveOverlay();
                Rebuild();
            };
            chips.Children.Add(chip);
        }
        Add(chips);
        Add(Ui.Text("CPU temperature is not shown: Windows only exposes it through a low-level driver, and ELARA does not install drivers.", "Muted", new Thickness(0, 6, 0, 0)));

        if (FrameMonitor.State == FrameState.NeedsAccess)
        {
            Section("PERMISSION");
            Add(Ui.Setting("Allow FPS measurement",
                "Windows only shares frame events with administrators and the \"Performance Log Users\" group, the same access the Xbox Game Bar asks for. ELARA adds your account once; sign out and back in afterwards.",
                Ui.Primary("Allow", async () =>
                {
                    if (MainWindow.Current is not { } w) return;
                    if (!await w.ConfirmAsync("Allow FPS measurement?", "Windows will ask for administrator permission to add your account to Performance Log Users. Then sign out and back in.", "Allow")) return;
                    var ok = FrameMonitor.RequestAccess();
                    Notifications.Post("FPS & Games", ok ? "Access granted" : "Access not granted", ok ? "Sign out and back in to start measuring FPS." : "Administrator permission was not given.");
                }), Support.Partial, divider: false));
        }

        Add(Ui.Text("Works in borderless and windowed games. Games in exclusive fullscreen draw over every window; switch them to borderless to see the counter. ELARA only reads Windows' frame events and never touches the game, so anti-cheat systems are not involved.",
            "Muted", new Thickness(0, 14, 0, 0)));
    }

    protected override void Build()
    {
        BuildOverlay();
        var profile = Ui.Stack(Ui.Text("GAMING PROFILE", "Label"), Ui.Text("Everything below in its fastest position", "PageTitle", new Thickness(0, 8, 0, 0)),
            Ui.Text("Game Mode on, background recording off, mouse acceleration off, optimizations for windowed games on, and the fastest power plan on this PC.", "Muted", new Thickness(0, 6, 0, 16)));
        var row = Ui.Row(
            Ui.Primary("Apply gaming profile", async () =>
            {
                if (MainWindow.Current is { } w && await w.ConfirmAsync("Apply the gaming profile?", "ELARA saves the current settings first. You can go back with Restore on this page.", "Apply"))
                {
                    Performance.ApplyGamingProfile();
                    Notifications.Post("FPS & Games", "Gaming profile applied", "Restart your game to feel the difference.");
                    Rebuild();
                }
            }),
            Ui.Ghost("Restore previous settings", async () =>
            {
                var snap = RestoreEngine.List().FirstOrDefault(x => x.Reason.Contains("gaming profile")) ?? RestoreEngine.List().LastOrDefault(x => x.Reason.Contains("session"));
                if (snap is null) { Notifications.Post("FPS & Games", "Nothing to restore", "No saved state yet."); return; }
                if (MainWindow.Current is { } w && await w.ConfirmAsync("Restore previous settings?", $"Settings go back to how they were on {snap.CreatedLabel}.", "Restore"))
                {
                    RestoreEngine.Restore(snap);
                    Rebuild();
                }
            }).Also(b => b.Margin = new Thickness(10, 0, 0, 0)));
        profile.Children.Add(row);
        Add(new Border { Style = Ui.Res<Style>("Surface"), Padding = new Thickness(28), Child = profile, Margin = new Thickness(0, 0, 0, 10) });

        BuildStretched();

        Section("GAME");
        Add(Ui.Setting("Game Mode", "Windows gives the game priority and holds back updates and background work while you play.",
            Ui.Switch(Performance.GameMode, v => Performance.GameMode = v)));
        Add(Ui.Setting("Background recording", "Game Bar keeps recording the last minutes of play. Turning it off can raise FPS on weaker PCs.",
            Ui.Switch(Performance.BackgroundRecording, v => Performance.BackgroundRecording = v)));
        Add(Ui.Setting("Optimizations for windowed games", "Lower latency for DirectX 10 and 11 games in windowed and borderless mode.",
            Ui.Switch(Performance.WindowedOptimizations, v => Performance.WindowedOptimizations = v), SystemInfo.IsWindows11 ? Support.Available : Support.Unsupported));

        Section("MOUSE");
        Add(Ui.Setting("Mouse acceleration", "\"Enhance pointer precision\". Off moves the pointer exactly as far as your hand, which keeps aim consistent.",
            Ui.Switch(Performance.MouseAcceleration, v => Performance.MouseAcceleration = v)));

        Section("POWER");
        var plans = PowerPlans.List();
        var box = new ComboBox { MinWidth = 260, ItemsSource = plans.Select(p => p.Name).ToList(), SelectedIndex = plans.FindIndex(p => p.Active) };
        box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0 && !plans[box.SelectedIndex].Active) { PowerPlans.SetActive(plans[box.SelectedIndex].Id); Rebuild(); } };
        Add(Ui.Setting("Power plan", "High and Ultimate Performance keep the processor at full speed. They use more power: not for laptops on battery.", box));
        if (!plans.Any(p => p.Rank == 3))
            Add(Ui.Setting("Ultimate Performance", "A hidden Microsoft plan for desktops. ELARA adds it to the list.",
                Ui.Ghost("Add", () =>
                {
                    var id = PowerPlans.AddUltimate();
                    Notifications.Post("FPS & Games", id is null ? "Could not add the plan" : "Ultimate Performance added", id is null ? "Windows did not allow it on this PC." : "Choose it in Power plan.");
                    Rebuild();
                })));

        Section("GRAPHICS");
        var hags = Performance.GpuScheduling;
        Add(Ui.Setting("Hardware-accelerated GPU scheduling", hags switch { true => "On. Changed in Windows graphics settings; needs a restart.", false => "Off. Can lower latency on recent GPUs; changed in Windows graphics settings.", _ => "Not reported by this GPU driver." },
            Ui.Ghost("Graphics settings", () => Process.Start(new ProcessStartInfo("ms-settings:display-advancedgraphics") { UseShellExecute = true })), Support.External));


        Section("MORE FPS WITH WINUTIL");
        Add(Ui.Setting("Gaming tweaks", "Selects WinUtil's tweaks that help games: visual effects for performance, background apps off, services to manual and more.",
            Ui.Ghost("Open in Optimization", () =>
            {
                AppSettings.Current.WinUtilSelection = [.. WinUtil.Presets["Gaming"]];
                AppSettings.Current.Save();
                MainWindow.Current?.Navigate("optimization");
            }), divider: false));
    }
}

static class PerfExt
{
    public static T Also<T>(this T x, Action<T> a) { a(x); return x; }
}
