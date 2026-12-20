using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Elara.Core;
using Elara.UI;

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
    public FpsPage() : base("PERFORMANCE", "FPS & Games",
        "Windows settings that affect frame rate and input delay. ELARA saves the current state first, so Restore puts everything back.") => Build();

    protected override void Build()
    {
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
        Add(Ui.Setting("FPS counter in games", "Xbox Game Bar shows FPS, CPU and GPU in any game: press Windows + G and pin the Performance widget.",
            Ui.Ghost("Game Bar settings", () => Process.Start(new ProcessStartInfo("ms-settings:gaming-gamebar") { UseShellExecute = true })), Support.External));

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
