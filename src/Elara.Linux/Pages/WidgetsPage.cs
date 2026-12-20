using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Elara.Core;
using Elara.UI;

namespace Elara.Pages;

/// <summary>CPU and memory from /proc.</summary>
public static class SystemStats
{
    static (ulong Idle, ulong Total)? _last;

    public static double Cpu()
    {
        try
        {
            var p = File.ReadLines("/proc/stat").First().Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(ulong.Parse).ToArray();
            ulong idle = p[3] + p[4], total = 0;
            foreach (var v in p) total += v;
            var r = _last is { } l && total > l.Total ? 1 - (double)(idle - l.Idle) / (total - l.Total) : 0;
            _last = (idle, total);
            return Math.Clamp(r, 0, 1);
        }
        catch { return 0; }
    }

    public static (double UsedGb, double TotalGb) Memory()
    {
        try
        {
            var d = File.ReadLines("/proc/meminfo").Select(l => l.Split(':')).ToDictionary(a => a[0], a => double.Parse(a[1].Trim().Split(' ')[0]));
            var total = d["MemTotal"] / 1048576; var avail = d["MemAvailable"] / 1048576;
            return (total - avail, total);
        }
        catch { return (0, 0); }
    }
}

/// <summary>Small windows that live on the desktop. Positions are saved; they reopen with ELARA.</summary>
public sealed class WidgetHost : Window
{
    static readonly List<WidgetHost> Open = [];
    readonly WidgetState _state;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly StackPanel _body = new();

    public static readonly (string Kind, string Name, string Text, string Glyph)[] Kinds =
    [
        ("clock", "Clock", "Time and date in large, quiet type.", Ic.Clock),
        ("system", "System", "Processor and memory use, updated every second.", Ic.Cpu),
        ("battery", "Battery", "Laptop battery and wireless peripherals.", Ic.Battery),
    ];

    WidgetHost(WidgetState s)
    {
        _state = s;
        SystemDecorations = SystemDecorations.None;
        ShowInTaskbar = false;
        CanResize = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        Position = new PixelPoint(s.X, s.Y);
        Title = "ELARA widget";
        Content = new Border { Background = Ui.Hex("#E6101012"), CornerRadius = new CornerRadius(22), Padding = new Thickness(24, 20), Child = _body, MinWidth = 240 };
        PointerPressed += (_, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e); };
        PositionChanged += (_, _) => { _state.X = Position.X; _state.Y = Position.Y; };
        Closed += (_, _) => { _timer.Stop(); Open.Remove(this); Settings.Current.Save(); };
        _timer.Tick += (_, _) => Render();
        Render();
        _timer.Start();
    }

    void Render()
    {
        _body.Children.Clear();
        switch (_state.Kind)
        {
            case "clock":
                _body.Children.Add(new TextBlock { Text = DateTime.Now.ToString("HH:mm"), FontSize = 54, FontWeight = FontWeight.Light, Foreground = Ui.Brush("TextBrush") });
                _body.Children.Add(Ui.Raw(DateTime.Now.ToString("dddd, d MMMM", System.Globalization.CultureInfo.CurrentCulture), "muted"));
                break;
            case "system":
                var cpu = SystemStats.Cpu(); var (used, total) = SystemStats.Memory();
                _body.Children.Add(Ui.Text("SYSTEM", "label"));
                _body.Children.Add(Meter(L.T("Processor"), cpu, $"{cpu * 100:0}%"));
                _body.Children.Add(Meter(L.T("Memory"), total > 0 ? used / total : 0, $"{used:0.0} / {total:0} GB"));
                break;
            default:
                _body.Children.Add(Ui.Text("BATTERY", "label"));
                if (DeviceScan.Laptop() is { } b) _body.Children.Add(Meter(L.T("This computer"), b.Percent / 100.0, $"{b.Percent}%"));
                foreach (var d in DeviceScan.Last.Where(d => d.Battery is not null)) _body.Children.Add(Meter(d.Title, d.Battery!.Value / 100.0, $"{d.Battery}%"));
                if (_body.Children.Count == 1) _body.Children.Add(Ui.Text("No batteries found.", "muted", new Thickness(0, 8, 0, 0)));
                break;
        }
    }

    static Control Meter(string name, double v, string value)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 12, 0, 6) };
        g.Children.Add(Ui.Raw(name, "body"));
        g.Children.Add(Ui.Raw(value, "small").Also(t => Grid.SetColumn(t, 1)));
        return Ui.Stack(g, new ProgressBar { Minimum = 0, Maximum = 1, Value = v, Width = 220, HorizontalAlignment = HorizontalAlignment.Left });
    }

    public static bool IsOpen(string kind) => Open.Any(w => w._state.Kind == kind);

    public static void Toggle(string kind)
    {
        var s = Settings.Current;
        if (Open.FirstOrDefault(w => w._state.Kind == kind) is { } open)
        {
            s.Widgets.Remove(open._state);
            open.Close();
        }
        else
        {
            var st = new WidgetState { Kind = kind, X = 80 + s.Widgets.Count * 300, Y = 90 };
            s.Widgets.Add(st);
            Show(st);
        }
        s.Save();
    }

    static void Show(WidgetState st)
    {
        var w = new WidgetHost(st);
        Open.Add(w);
        w.Show();
    }

    public static void RestoreAll()
    {
        if (Program.CaptureDir is not null) return;
        foreach (var st in Settings.Current.Widgets.ToList()) Show(st);
    }
}

public sealed class WidgetsPage : PageBase
{
    public WidgetsPage() : base("DESKSPACE", "Widgets", "Small, quiet windows for your desktop. Drag them anywhere; they come back where you left them.") => Start();

    protected override void Build()
    {
        if (DesktopEnv.Session == "wayland")
            Add(Ui.Notice(Ic.Info, L.T("On Wayland, ELARA runs through XWayland so widgets can keep their position. Some desktops may still place them on their own."), "InfoBrush"));
        var rows = WidgetHost.Kinds.Select(k => (Control)Ui.Setting(k.Name, k.Text, Ui.Switch(WidgetHost.IsOpen(k.Kind), _ => WidgetHost.Toggle(k.Kind)), k.Glyph));
        Add(Ui.Group(rows));
        Add(Ui.Text("Widgets close when ELARA closes and reopen with it. To keep them all day, turn on Start with the system in Settings → General.", "muted", new Thickness(4, 16, 0, 0)));
    }
}
