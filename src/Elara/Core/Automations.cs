using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Elara.Deskspace;
using Elara.DeviceHub;

namespace Elara.Core;

/// <summary>
/// An ELARA profile: one name for a whole way of using the PC. Every part is optional; what is left empty is not touched.
/// </summary>
public sealed class ElaraProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Name { get; set; } = "";
    /// <summary>Desktop setup from the Setup Studio.</summary>
    public string? SetupId { get; set; }
    /// <summary>Windows power plan GUID.</summary>
    public string? PowerPlan { get; set; }
    public bool? Overlay { get; set; }
    public bool? WallpaperRotation { get; set; }
    /// <summary>Quiet: ELARA keeps notifications in its list but shows no pop-ups.</summary>
    public bool? Quiet { get; set; }
}

public static class Profiles
{
    public static List<ElaraProfile> All => AppSettings.Current.Profiles;
    public static ElaraProfile? Find(string? id) => All.FirstOrDefault(p => p.Id == id);
    public static ElaraProfile? Active => Find(AppSettings.Current.ActiveProfile);

    public static void Save(ElaraProfile p)
    {
        if (!All.Contains(p)) All.Add(p);
        AppSettings.Current.Save();
    }

    public static void Delete(ElaraProfile p)
    {
        All.Remove(p);
        foreach (var a in Automations.All.Where(a => a.Action == AutomationAction.ApplyProfile && a.Target == p.Id)) a.Enabled = false;
        if (AppSettings.Current.ActiveProfile == p.Id) AppSettings.Current.ActiveProfile = null;
        AppSettings.Current.Save();
    }

    /// <summary>Applies every part that is set and returns what went wrong.</summary>
    public static List<string> Apply(ElaraProfile p, bool confirmSetup = true)
    {
        var problems = new List<string>();
        if (p.SetupId is not null)
        {
            var s = Setups.All.FirstOrDefault(x => x.Id == p.SetupId);
            if (s is null) problems.Add(Loc.T("Its desktop setup was deleted."));
            else problems.AddRange(Setups.Apply(s));
        }
        if (p.PowerPlan is not null && !PowerPlans.SetActive(p.PowerPlan)) problems.Add(Loc.T("The power plan could not be activated."));
        if (p.Overlay is bool o) { AppSettings.Current.Overlay.Enabled = o; Elara.Widgets.GameOverlay.Apply(); }
        if (p.WallpaperRotation is bool r) { AppSettings.Current.Rotation.Enabled = r; Deskspace.WallpaperRotation.Apply(); }
        if (p.Quiet is bool q) AppSettings.Current.Quiet = q;
        AppSettings.Current.ActiveProfile = p.Id;
        AppSettings.Current.Save();
        Log.Info($"profile applied: {p.Name}, {problems.Count} problem(s)");
        Notifications.Post("Profiles", "Profile applied", p.Name);
        return problems;
    }
}

public enum AutomationTrigger { AppStarts, AppCloses, DeviceConnects, DeviceDisconnects, TimeOfDay, OnBattery, PluggedIn, ElaraStarts }
public enum AutomationAction { ApplyProfile, ApplySetup, NextWallpaper, PowerPlan, Notify }

/// <summary>When something happens (and, optionally, only at some hours/days), do one thing ELARA already knows how to do. Never runs commands.</summary>
public sealed class Automation
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public AutomationTrigger Trigger { get; set; }
    /// <summary>Process name (without .exe), device key, or HH:mm, depending on the trigger.</summary>
    public string TriggerValue { get; set; } = "";
    /// <summary>Condition: only between these hours (HH:mm), when both are set. Wraps past midnight.</summary>
    public string? From { get; set; }
    public string? Until { get; set; }
    /// <summary>Condition: only on these days (0 Sunday … 6 Saturday). Empty means every day.</summary>
    public List<int> Days { get; set; } = [];
    public AutomationAction Action { get; set; }
    /// <summary>Profile id, setup id, power plan GUID or notification text.</summary>
    public string Target { get; set; } = "";
    public DateTime? LastRun { get; set; }
}

public sealed record AutomationRun(DateTime Time, string Name, bool Ok, string Detail);

public static class Automations
{
    public static List<Automation> All => AppSettings.Current.Automations;
    public static List<AutomationRun> History => AppSettings.Current.AutomationHistory;
    public static event Action? Ran;

    static readonly DispatcherTimer Timer = new() { Interval = TimeSpan.FromSeconds(5) };
    static HashSet<string> _running = [];
    static bool? _onBattery;
    static string _lastMinute = "";
    static bool _started;

    public static void Start()
    {
        if (_started || App.CaptureDir is not null) return;
        _started = true;
        _running = Processes();
        _onBattery = OnBattery();
        Timer.Tick += (_, _) => Tick();
        Timer.Start();
        Fire(AutomationTrigger.ElaraStarts, "");
    }

    static HashSet<string> Processes()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses()) { set.Add(p.ProcessName); p.Dispose(); }
        return set;
    }

    static void Tick()
    {
        // only look at processes when an automation needs them
        if (All.Any(a => a.Enabled && a.Trigger is AutomationTrigger.AppStarts or AutomationTrigger.AppCloses))
        {
            var now = Processes();
            foreach (var n in now.Except(_running)) Fire(AutomationTrigger.AppStarts, n);
            foreach (var n in _running.Except(now)) Fire(AutomationTrigger.AppCloses, n);
            _running = now;
        }
        var minute = DateTime.Now.ToString("HH:mm");
        if (minute != _lastMinute) { _lastMinute = minute; Fire(AutomationTrigger.TimeOfDay, minute); }
        var battery = OnBattery();
        if (battery is bool b && _onBattery is bool was && b != was) Fire(b ? AutomationTrigger.OnBattery : AutomationTrigger.PluggedIn, "");
        _onBattery = battery;
    }

    /// <summary>Called by the device scan.</summary>
    public static void DeviceChanged(DeviceInfo d, bool connected) =>
        Fire(connected ? AutomationTrigger.DeviceConnects : AutomationTrigger.DeviceDisconnects, d.Key);

    static void Fire(AutomationTrigger trigger, string value)
    {
        foreach (var a in All.Where(a => a.Enabled && a.Trigger == trigger).ToList())
        {
            bool match = trigger switch
            {
                AutomationTrigger.AppStarts or AutomationTrigger.AppCloses => string.Equals(Strip(a.TriggerValue), value, StringComparison.OrdinalIgnoreCase),
                AutomationTrigger.DeviceConnects or AutomationTrigger.DeviceDisconnects or AutomationTrigger.TimeOfDay => a.TriggerValue == value,
                _ => true,
            };
            if (match && ConditionsHold(a, DateTime.Now)) Run(a);
        }
    }

    static string Strip(string name) => name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;

    public static bool ConditionsHold(Automation a, DateTime now)
    {
        if (a.Days.Count > 0 && !a.Days.Contains((int)now.DayOfWeek)) return false;
        if (TimeSpan.TryParse(a.From, out var from) && TimeSpan.TryParse(a.Until, out var until))
        {
            var t = now.TimeOfDay;
            bool inside = from <= until ? t >= from && t < until : t >= from || t < until;
            if (!inside) return false;
        }
        return true;
    }

    /// <summary>Runs the action now. Used by triggers and by the "Run now" button.</summary>
    public static void Run(Automation a)
    {
        string detail;
        bool ok = true;
        try
        {
            switch (a.Action)
            {
                case AutomationAction.ApplyProfile:
                    var p = Profiles.Find(a.Target) ?? throw new InvalidOperationException(Loc.T("The profile no longer exists."));
                    var problems = Profiles.Apply(p);
                    detail = problems.Count == 0 ? p.Name : $"{p.Name}: {string.Join(" ", problems)}";
                    break;
                case AutomationAction.ApplySetup:
                    var s = Setups.All.FirstOrDefault(x => x.Id == a.Target) ?? throw new InvalidOperationException(Loc.T("The setup no longer exists."));
                    var sp = Setups.Apply(s);
                    detail = sp.Count == 0 ? s.Name : $"{s.Name}: {string.Join(" ", sp)}";
                    break;
                case AutomationAction.NextWallpaper:
                    ok = WallpaperRotation.Next();
                    detail = ok ? Loc.T("Wallpaper changed") : Loc.T("No images in the rotation source.");
                    break;
                case AutomationAction.PowerPlan:
                    ok = PowerPlans.SetActive(a.Target);
                    detail = PowerPlans.List().FirstOrDefault(x => x.Id == a.Target)?.Name ?? a.Target;
                    break;
                default:
                    Notifications.Post("Automations", a.Name, a.Target);
                    detail = a.Target;
                    break;
            }
        }
        catch (Exception ex) { ok = false; detail = ex.Message; }
        a.LastRun = DateTime.Now;
        History.Insert(0, new AutomationRun(DateTime.Now, a.Name, ok, detail));
        if (History.Count > 200) History.RemoveRange(200, History.Count - 200);
        AppSettings.Current.Save();
        Log.Info($"automation '{a.Name}': {(ok ? "ok" : "failed")} - {detail}");
        if (!ok) Notifications.Post("Automations", "Automation failed", $"{a.Name}: {detail}");
        Ran?.Invoke();
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PowerStatus { public byte AC, Flag, Percent, Saver; public int Life, Full; }
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out PowerStatus s);

    /// <summary>null on desktops without a battery.</summary>
    public static bool? OnBattery() => GetSystemPowerStatus(out var s) && s.Flag != 128 && s.AC != 255 ? s.AC == 0 : null;

    public static string SelfTest()
    {
        var sb = new System.Text.StringBuilder();
        var a = new Automation { Name = "t", From = "22:00", Until = "06:00", Days = [1, 2, 3, 4, 5] };
        sb.AppendLine($"night window, Mon 23:00 = {ConditionsHold(a, new DateTime(2026, 12, 21, 23, 0, 0))} (expect True)");
        sb.AppendLine($"night window, Mon 12:00 = {ConditionsHold(a, new DateTime(2026, 12, 21, 12, 0, 0))} (expect False)");
        sb.AppendLine($"night window, Sun 23:00 = {ConditionsHold(a, new DateTime(2026, 12, 20, 23, 0, 0))} (expect False)");
        sb.AppendLine($"processes visible: {Processes().Count}");
        sb.AppendLine($"on battery: {OnBattery()?.ToString() ?? "no battery"}");
        var note = new Automation { Name = "Self-test", Action = AutomationAction.Notify, Target = "hello" };
        All.Add(note);
        Run(note);
        sb.AppendLine($"notify action: {(History.FirstOrDefault()?.Ok == true ? "ok" : "failed")}");
        All.Remove(note);
        History.RemoveAt(0);
        AppSettings.Current.Save();
        return sb.ToString();
    }
}
