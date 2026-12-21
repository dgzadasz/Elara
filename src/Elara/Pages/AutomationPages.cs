using System.Windows;
using System.Windows.Controls;
using Elara.Core;
using Elara.Deskspace;
using Elara.DeviceHub;
using Elara.UI;

namespace Elara.Pages;

static class Pick
{
    public static T Left<T>(this T el) where T : FrameworkElement { el.HorizontalAlignment = HorizontalAlignment.Left; return el; }

    /// <summary>A rounded drop-down of (value, label) pairs; returns the control and reports the chosen value.</summary>
    public static ComboBox Combo(IEnumerable<(string Value, string Label)> items, string? selected, Action<string?> changed, double width = 260)
    {
        var list = items.ToList();
        var box = new ComboBox { Width = width };
        foreach (var (_, label) in list) box.Items.Add(label);
        box.SelectedIndex = Math.Max(0, list.FindIndex(i => i.Value == selected));
        box.SelectionChanged += (_, _) => changed(box.SelectedIndex >= 0 ? list[box.SelectedIndex].Value : null);
        return box;
    }

    public static IEnumerable<(string, string)> PowerPlans(bool keep)
    {
        if (keep) yield return ("", Loc.T("Don't change"));
        foreach (var p in Elara.Core.PowerPlans.List()) yield return (p.Id, p.Name);
    }

    public static IEnumerable<(string, string)> Tri() => [("", Loc.T("Don't change")), ("1", Loc.T("On")), ("0", Loc.T("Off"))];
    public static bool? ToBool(string? v) => v switch { "1" => true, "0" => false, _ => null };
    public static string FromBool(bool? b) => b switch { true => "1", false => "0", _ => "" };

    public static Border Panel(string title, UIElement body, Action save, Action? delete)
    {
        var buttons = Ui.Row(Ui.Primary("Save", save));
        if (delete is not null) buttons.Children.Add(Ui.Ghost("Delete", delete).Spaced(new Thickness(10, 0, 0, 0)));
        buttons.Children.Add(Ui.Ghost("Cancel", () => MainWindow.Current?.CloseOverlay()).Spaced(new Thickness(10, 0, 0, 0)));
        var p = new Border
        {
            Style = Ui.Res<Style>("Surface"), Width = 680, Padding = new Thickness(30),
            Child = Ui.Stack(Ui.Text(title, "H1"), new Border { Height = 14 },
                new ScrollViewer { MaxHeight = 560, Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, buttons.Spaced(new Thickness(0, 22, 0, 0))),
        };
        Loc.Watch(p);
        return p;
    }
}

/// <summary>ELARA profiles: one click for desktop, power plan, overlay, rotation and quiet mode together.</summary>
public sealed class ProfilesPage : PageBase
{
    public ProfilesPage() : base("AUTOMATION", "Profiles", "A profile switches several things at once: desktop setup, power plan, FPS overlay, wallpaper rotation and pop-ups. Leave a part empty and it stays as it is.") => Build();

    protected override void Build()
    {
        Add(Ui.Primary("New profile", () => Edit(new ElaraProfile { Name = string.Format(Loc.T("Profile {0}"), Profiles.All.Count + 1) })).Left());
        Section("YOUR PROFILES");
        if (Profiles.All.Count == 0)
        {
            Add(Ui.Text("No profiles yet. Try one for games (high performance plan, overlay on, quiet) and one for work.", "Muted"));
            return;
        }
        var all = Profiles.All;
        for (int i = 0; i < all.Count; i++)
        {
            var p = all[i];
            bool active = AppSettings.Current.ActiveProfile == p.Id;
            var row = Ui.Row(
                Ui.Primary(active ? "Apply again" : "Apply", () => ApplyProfile(p)),
                Ui.Ghost("Edit", () => Edit(p)).Spaced(new Thickness(8, 0, 0, 0)));
            Add(Ui.Setting(active ? $"{p.Name}  ·  {Loc.T("Active")}" : p.Name, Describe(p), row, divider: i < all.Count - 1));
        }
        if (AppSettings.Current.Quiet)
            Add(Ui.Setting("Quiet mode is on", "Notifications are still listed in ELARA, without pop-ups.",
                Ui.Ghost("Turn off", () => { AppSettings.Current.Quiet = false; AppSettings.Current.Save(); Rebuild(); }), divider: false).Spaced(new Thickness(0, 18, 0, 0)));
    }

    static string Describe(ElaraProfile p)
    {
        var parts = new List<string>();
        if (Setups.All.FirstOrDefault(s => s.Id == p.SetupId) is { } s) parts.Add(s.Name);
        if (p.PowerPlan is not null) parts.Add(Elara.Core.PowerPlans.List().FirstOrDefault(x => x.Id == p.PowerPlan)?.Name ?? Loc.T("Power plan"));
        if (p.Overlay is bool o) parts.Add(Loc.T(o ? "Overlay on" : "Overlay off"));
        if (p.WallpaperRotation is bool r) parts.Add(Loc.T(r ? "Rotation on" : "Rotation off"));
        if (p.Quiet is bool q) parts.Add(Loc.T(q ? "Quiet" : "Pop-ups on"));
        return parts.Count == 0 ? Loc.T("Changes nothing yet.") : string.Join(" · ", parts);
    }

    void ApplyProfile(ElaraProfile p)
    {
        var problems = Profiles.Apply(p);
        if (problems.Count > 0) Notifications.Post("Profiles", "Profile applied with warnings", string.Join(" ", problems));
        Rebuild();
    }

    void Edit(ElaraProfile p)
    {
        var draft = new ElaraProfile { Id = p.Id, Name = p.Name, SetupId = p.SetupId, PowerPlan = p.PowerPlan, Overlay = p.Overlay, WallpaperRotation = p.WallpaperRotation, Quiet = p.Quiet };
        var name = new TextBox { Text = draft.Name, Style = Ui.Res<Style>("Field"), Width = 260, MaxLength = 40 };
        var body = new StackPanel();
        body.Children.Add(Ui.Setting("Name", "", name));
        body.Children.Add(Ui.Setting("Desktop setup", Setups.All.Count == 0 ? Loc.T("Save one in the Setup Studio first.") : "",
            Pick.Combo(Setups.All.Select(s => (s.Id, s.Name)).Prepend(("", Loc.T("Don't change"))), draft.SetupId ?? "", v => draft.SetupId = string.IsNullOrEmpty(v) ? null : v)));
        body.Children.Add(Ui.Setting("Power plan", "", Pick.Combo(Pick.PowerPlans(true), draft.PowerPlan ?? "", v => draft.PowerPlan = string.IsNullOrEmpty(v) ? null : v)));
        body.Children.Add(Ui.Setting("FPS overlay", "", Pick.Combo(Pick.Tri(), Pick.FromBool(draft.Overlay), v => draft.Overlay = Pick.ToBool(v), 180)));
        body.Children.Add(Ui.Setting("Wallpaper rotation", "", Pick.Combo(Pick.Tri(), Pick.FromBool(draft.WallpaperRotation), v => draft.WallpaperRotation = Pick.ToBool(v), 180)));
        body.Children.Add(Ui.Setting("Quiet mode", "No pop-ups while this profile is active.", Pick.Combo(Pick.Tri(), Pick.FromBool(draft.Quiet), v => draft.Quiet = Pick.ToBool(v), 180), divider: false));
        bool exists = Profiles.All.Contains(p);
        MainWindow.Current?.ShowOverlay(Pick.Panel(exists ? "Edit profile" : "New profile", body, () =>
        {
            p.Name = name.Text.Trim().Length > 0 ? name.Text.Trim() : p.Name;
            p.SetupId = draft.SetupId; p.PowerPlan = draft.PowerPlan; p.Overlay = draft.Overlay; p.WallpaperRotation = draft.WallpaperRotation; p.Quiet = draft.Quiet;
            Profiles.Save(p);
            MainWindow.Current?.CloseOverlay();
        }, exists ? () => { Profiles.Delete(p); MainWindow.Current?.CloseOverlay(); } : null), Rebuild);
    }
}

/// <summary>When this happens, do that. Built only from ELARA's own actions; nothing here can run a command.</summary>
public sealed class AutomationsPage : PageBase
{
    public AutomationsPage() : base("AUTOMATION", "Automations", "When something happens, ELARA does one thing for you. Automations only use ELARA's own actions and never run programs or commands.") => Build();

    protected override void OnShown() => Automations.Ran += Refresh;
    protected override void OnHidden() => Automations.Ran -= Refresh;
    void Refresh() => Dispatcher.BeginInvoke(Rebuild);

    static readonly (AutomationTrigger T, string Label)[] Triggers =
    [
        (AutomationTrigger.AppStarts, "An app opens"), (AutomationTrigger.AppCloses, "An app closes"),
        (AutomationTrigger.DeviceConnects, "A device connects"), (AutomationTrigger.DeviceDisconnects, "A device disconnects"),
        (AutomationTrigger.TimeOfDay, "At a time of day"), (AutomationTrigger.OnBattery, "Unplugged (on battery)"),
        (AutomationTrigger.PluggedIn, "Plugged in"), (AutomationTrigger.ElaraStarts, "ELARA starts"),
    ];

    static readonly (AutomationAction A, string Label)[] Actions =
    [
        (AutomationAction.ApplyProfile, "Apply a profile"), (AutomationAction.ApplySetup, "Apply a desktop setup"),
        (AutomationAction.NextWallpaper, "Next wallpaper"), (AutomationAction.PowerPlan, "Switch power plan"), (AutomationAction.Notify, "Show a notification"),
    ];

    protected override void Build()
    {
        Add(Ui.Primary("New automation", OpenNew).Left());
        Section("YOUR AUTOMATIONS");
        var all = Automations.All;
        if (all.Count == 0) Add(Ui.Text("No automations yet. Example: when VALORANT opens, apply your gaming profile.", "Muted"));
        for (int i = 0; i < all.Count; i++)
        {
            var a = all[i];
            var row = Ui.Row(
                Ui.Ghost("Run now", () => Automations.Run(a)),
                Ui.Ghost("Edit", () => Edit(a)).Spaced(new Thickness(8, 0, 16, 0)),
                Ui.Switch(a.Enabled, v => { a.Enabled = v; AppSettings.Current.Save(); }));
            Add(Ui.Setting(a.Name, Describe(a), row, divider: i < all.Count - 1));
        }

        var history = Automations.History.Take(15).ToList();
        if (history.Count > 0)
        {
            Section("HISTORY");
            for (int i = 0; i < history.Count; i++)
            {
                var h = history[i];
                Add(Ui.Setting(h.Name, h.Detail, Ui.Row(Ui.Dot(h.Ok ? "GoodBrush" : "WarnBrush", 8), Ui.Text(h.Time.ToString("g"), "Muted", new Thickness(10, 0, 0, 0))), divider: i < history.Count - 1));
            }
        }
    }

    public void OpenNew() => Edit(new Automation { Name = string.Format(Loc.T("Automation {0}"), Automations.All.Count + 1) });

    static string Describe(Automation a)
    {
        var when = Loc.T(Triggers.First(t => t.T == a.Trigger).Label);
        var what = a.Trigger switch
        {
            AutomationTrigger.AppStarts or AutomationTrigger.AppCloses or AutomationTrigger.TimeOfDay => $"{when}: {a.TriggerValue}",
            AutomationTrigger.DeviceConnects or AutomationTrigger.DeviceDisconnects => $"{when}: {a.TriggerValue.Split('|')[0]}",
            _ => when,
        };
        var then = Loc.T(Actions.First(x => x.A == a.Action).Label);
        var target = a.Action switch
        {
            AutomationAction.ApplyProfile => Profiles.Find(a.Target)?.Name,
            AutomationAction.ApplySetup => Setups.All.FirstOrDefault(s => s.Id == a.Target)?.Name,
            AutomationAction.Notify => a.Target,
            _ => null,
        };
        var cond = a.From is not null && a.Until is not null ? $" · {a.From}–{a.Until}" : "";
        return $"{what} → {then}{(target is null ? "" : ": " + target)}{cond}";
    }

    void Edit(Automation a)
    {
        var d = new Automation { Name = a.Name, Trigger = a.Trigger, TriggerValue = a.TriggerValue, From = a.From, Until = a.Until, Days = [.. a.Days], Action = a.Action, Target = a.Target };
        var name = new TextBox { Text = d.Name, Style = Ui.Res<Style>("Field"), Width = 260, MaxLength = 50 };
        var body = new StackPanel();
        var whenValue = new ContentControl();
        var whatValue = new ContentControl();

        void RenderWhen()
        {
            switch (d.Trigger)
            {
                case AutomationTrigger.AppStarts or AutomationTrigger.AppCloses:
                    var apps = System.Diagnostics.Process.GetProcesses().Select(p => { var n = p.ProcessName; p.Dispose(); return n; })
                        .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n).ToList();
                    if (d.TriggerValue.Length > 0 && !apps.Contains(d.TriggerValue)) apps.Insert(0, d.TriggerValue);
                    var field = new TextBox { Text = d.TriggerValue, Style = Ui.Res<Style>("Field"), Width = 200 };
                    field.TextChanged += (_, _) => d.TriggerValue = field.Text.Trim();
                    var running = Pick.Combo(apps.Select(n => (n, n)).Prepend(("", Loc.T("Running apps…"))), "", v => { if (!string.IsNullOrEmpty(v)) field.Text = v; }, 200);
                    var box = Ui.Row(field, running.Spaced(new Thickness(10, 0, 0, 0)));
                    whenValue.Content = Ui.Setting("App", "Process name, as in Task Manager's Details tab. Pick a running one or type it.", box);
                    break;
                case AutomationTrigger.DeviceConnects or AutomationTrigger.DeviceDisconnects:
                    var known = DeviceService.Devices.Where(x => x.Category is not DeviceCategory.Other).Select(x => (x.Key, x.Name))
                        .Concat(AppSettings.Current.ConnectionHistory.Select(e => (e.Key, e.Name))).DistinctBy(x => x.Item1).ToList();
                    if (d.TriggerValue.Length == 0 && known.Count > 0) d.TriggerValue = known[0].Item1;
                    whenValue.Content = Ui.Setting("Device", "", Pick.Combo(known, d.TriggerValue, v => d.TriggerValue = v ?? ""));
                    break;
                case AutomationTrigger.TimeOfDay:
                    if (!TimeSpan.TryParse(d.TriggerValue, out _)) d.TriggerValue = "08:00";
                    var t = new TextBox { Text = d.TriggerValue, Style = Ui.Res<Style>("Field"), Width = 120, MaxLength = 5 };
                    t.TextChanged += (_, _) => { if (TimeSpan.TryParse(t.Text, out var ts)) d.TriggerValue = $"{ts.Hours:00}:{ts.Minutes:00}"; };
                    whenValue.Content = Ui.Setting("Time", "24-hour, like 22:30.", t);
                    break;
                default:
                    d.TriggerValue = "";
                    whenValue.Content = null;
                    break;
            }
        }

        void RenderWhat()
        {
            switch (d.Action)
            {
                case AutomationAction.ApplyProfile:
                    if (Profiles.Find(d.Target) is null) d.Target = Profiles.All.FirstOrDefault()?.Id ?? "";
                    whatValue.Content = Ui.Setting("Profile", Profiles.All.Count == 0 ? Loc.T("Create a profile first.") : "", Pick.Combo(Profiles.All.Select(p => (p.Id, p.Name)), d.Target, v => d.Target = v ?? ""));
                    break;
                case AutomationAction.ApplySetup:
                    if (Setups.All.All(s => s.Id != d.Target)) d.Target = Setups.All.FirstOrDefault()?.Id ?? "";
                    whatValue.Content = Ui.Setting("Setup", Setups.All.Count == 0 ? Loc.T("Save one in the Setup Studio first.") : "", Pick.Combo(Setups.All.Select(s => (s.Id, s.Name)), d.Target, v => d.Target = v ?? ""));
                    break;
                case AutomationAction.PowerPlan:
                    var plans = Pick.PowerPlans(false).ToList();
                    if (plans.All(p => p.Item1 != d.Target)) d.Target = plans.FirstOrDefault().Item1 ?? "";
                    whatValue.Content = Ui.Setting("Power plan", "", Pick.Combo(plans, d.Target, v => d.Target = v ?? ""));
                    break;
                case AutomationAction.Notify:
                    var msg = new TextBox { Text = d.Target, Style = Ui.Res<Style>("Field"), Width = 300, MaxLength = 120 };
                    msg.TextChanged += (_, _) => d.Target = msg.Text;
                    whatValue.Content = Ui.Setting("Message", "", msg);
                    break;
                default:
                    d.Target = "";
                    whatValue.Content = null;
                    break;
            }
        }

        body.Children.Add(Ui.Setting("Name", "", name));
        body.Children.Add(Ui.Text("WHEN", "Label", new Thickness(0, 18, 0, 8)));
        body.Children.Add(Ui.Setting("Trigger", "", Pick.Combo(Triggers.Select(t => (t.T.ToString(), Loc.T(t.Label))), d.Trigger.ToString(),
            v => { d.Trigger = Enum.Parse<AutomationTrigger>(v!); RenderWhen(); })));
        body.Children.Add(whenValue);
        body.Children.Add(Ui.Text("ONLY IF", "Label", new Thickness(0, 18, 0, 8)));
        var from = new TextBox { Text = d.From ?? "", Style = Ui.Res<Style>("Field"), Width = 90, MaxLength = 5 };
        var until = new TextBox { Text = d.Until ?? "", Style = Ui.Res<Style>("Field"), Width = 90, MaxLength = 5 };
        body.Children.Add(Ui.Setting("Between", "Optional, 24-hour. Leave empty for any time.", Ui.Row(from, Ui.Text("–", "Muted", new Thickness(10, 0, 10, 0)), until)));
        var days = new WrapPanel();
        string[] names = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
        for (int i = 0; i < 7; i++)
        {
            int day = i;
            var cb = new CheckBox { Content = Loc.T(names[i]), IsChecked = d.Days.Contains(i), Margin = new Thickness(0, 0, 14, 0), Foreground = Ui.Brush("TextBrush") };
            cb.Checked += (_, _) => { if (!d.Days.Contains(day)) d.Days.Add(day); };
            cb.Unchecked += (_, _) => d.Days.Remove(day);
            days.Children.Add(cb);
        }
        body.Children.Add(Ui.Setting("Days", "None checked means every day.", days));
        body.Children.Add(Ui.Text("DO", "Label", new Thickness(0, 18, 0, 8)));
        body.Children.Add(Ui.Setting("Action", "", Pick.Combo(Actions.Select(x => (x.A.ToString(), Loc.T(x.Label))), d.Action.ToString(),
            v => { d.Action = Enum.Parse<AutomationAction>(v!); RenderWhat(); })));
        body.Children.Add(whatValue);
        RenderWhen();
        RenderWhat();

        bool exists = Automations.All.Contains(a);
        MainWindow.Current?.ShowOverlay(Pick.Panel(exists ? "Edit automation" : "New automation", body, () =>
        {
            d.From = TimeSpan.TryParse(from.Text, out var f) ? $"{f.Hours:00}:{f.Minutes:00}" : null;
            d.Until = TimeSpan.TryParse(until.Text, out var u) ? $"{u.Hours:00}:{u.Minutes:00}" : null;
            if (d.Trigger is AutomationTrigger.AppStarts or AutomationTrigger.AppCloses or AutomationTrigger.DeviceConnects or AutomationTrigger.DeviceDisconnects && d.TriggerValue.Length == 0
                || d.Action is AutomationAction.ApplyProfile or AutomationAction.ApplySetup or AutomationAction.PowerPlan && d.Target.Length == 0)
            {
                Notifications.Post("Automations", "Missing information", Loc.T("Choose what starts the automation and what it should do."));
                return;
            }
            a.Name = name.Text.Trim().Length > 0 ? name.Text.Trim() : a.Name;
            a.Trigger = d.Trigger; a.TriggerValue = d.TriggerValue; a.From = d.From; a.Until = d.Until; a.Days = d.Days; a.Action = d.Action; a.Target = d.Target;
            if (!exists) Automations.All.Add(a);
            AppSettings.Current.Save();
            MainWindow.Current?.CloseOverlay();
        }, exists ? () => { Automations.All.Remove(a); AppSettings.Current.Save(); MainWindow.Current?.CloseOverlay(); } : null), Rebuild);
    }
}
