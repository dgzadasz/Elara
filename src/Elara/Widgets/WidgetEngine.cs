using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Elara.Core;
using Elara.DeviceHub;
using Elara.UI;

namespace Elara.Widgets;

public enum WidgetKind { Clock, Calendar, WorldClock, Countdown, Cpu, Ram, Performance, Network, Battery, Notes, Gpu, Vram, Fps, Weather, Music, QuickLaunch }

public enum WidgetStyle { Minimal, Glass, Floating, Monochrome, Transparent, Editorial, Compact, Modern }

public sealed class WidgetConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public WidgetKind Kind { get; set; }
    public WidgetStyle Style { get; set; } = WidgetStyle.Glass;
    public double Scale { get; set; } = 1.0;
    public double Opacity { get; set; } = 1.0;
    public double X { get; set; } = double.NaN;
    public double Y { get; set; } = double.NaN;
    public bool ShowSeconds { get; set; }
    public bool ShowDetails { get; set; } = true;
    public string Zone { get; set; } = "Tokyo Standard Time";
    public string Note { get; set; } = "";
    public List<string> Apps { get; set; } = [];
    public string City { get; set; } = "";
    public double Latitude { get; set; } = double.NaN;
    public double Longitude { get; set; } = double.NaN;
    public bool Fahrenheit { get; set; } = !System.Globalization.RegionInfo.CurrentRegion.IsMetric;

    public WidgetConfig Clone()
    {
        var c = (WidgetConfig)MemberwiseClone();
        c.Apps = [.. Apps];
        return c;
    }
}

public sealed record WidgetSpec(WidgetKind Kind, string Name, string Group, string Glyph, string Description, string? Unavailable = null)
{
    public bool Available => Unavailable is null;
}

public static class WidgetCatalog
{
    public static readonly WidgetSpec[] All =
    [
        new(WidgetKind.Clock, "Clock", "Time", "\uE823", "Large, quiet time with the date."),
        new(WidgetKind.Calendar, "Calendar", "Time", "\uE787", "This month at a glance, today marked."),
        new(WidgetKind.WorldClock, "World Clock", "Time", "\uE774", "A second city, with its offset."),
        new(WidgetKind.Countdown, "Countdown", "Time", "\uE916", "Days until the new year."),
        new(WidgetKind.Cpu, "CPU Monitor", "System", "\uE9D9", "Live processor load with history."),
        new(WidgetKind.Ram, "RAM Monitor", "System", "\uE964", "Memory in use and installed."),
        new(WidgetKind.Performance, "Performance", "System", "\uEC4A", "CPU and memory side by side."),
        new(WidgetKind.Network, "Network", "System", "\uE968", "Download and upload speed."),
        new(WidgetKind.Battery, "Battery", "System", "\uE83F", "This PC's battery.",
            BatteryMonitor.SystemBattery() is null ? "This PC has no battery." : null),
        new(WidgetKind.Notes, "Notes", "Productivity", "\uE70B", "A sticky note that saves itself."),
        new(WidgetKind.Gpu, "GPU Monitor", "System", "\uE7F8", "Graphics load and temperature."),
        new(WidgetKind.Vram, "VRAM Monitor", "System", "\uE7F8", "Video memory in use."),
        new(WidgetKind.Fps, "FPS", "System", "\uE7FC", "Frame rate of the game you are playing, or the last one."),
        new(WidgetKind.Weather, "Weather", "Life", "\uE9CA", "Now and the next days, for a city you choose."),
        new(WidgetKind.Music, "Music Player", "Life", "\uE8D6", "Whatever is playing: Spotify, your browser, any player."),
        new(WidgetKind.QuickLaunch, "Quick Launch", "Productivity", "\uE8FC", "Your favorite apps, one click away."),
    ];

    public static WidgetSpec Get(WidgetKind k) => All.First(s => s.Kind == k);

    public static readonly (string Id, string City)[] Zones =
    [
        ("Tokyo Standard Time", "Tokyo"),
        ("GMT Standard Time", "London"),
        ("Eastern Standard Time", "New York"),
        ("Pacific Standard Time", "Los Angeles"),
        ("E. South America Standard Time", "São Paulo"),
        ("UTC", "UTC"),
    ];
}

sealed record Look(Brush? Background, Brush? Border, double Radius, Thickness Padding, Brush Fore, Brush Muted, FontWeight Weight, double HeadScale, bool Shadow, bool TextShadow, FontFamily Font);

/// <summary>The rendered widget. Same element is used in the studio preview and on the desktop.</summary>
public sealed class WidgetView : Border
{
    readonly WidgetConfig _cfg;
    readonly Look _look;
    readonly Action _tick;
    readonly List<Action> _updaters = [];
    readonly bool _live;

    public WidgetView(WidgetConfig cfg, bool live = true)
    {
        _cfg = cfg;
        _live = live;
        _look = LookFor(cfg.Style);
        _tick = () => { foreach (var u in _updaters) u(); };

        Background = _look.Background;
        BorderBrush = _look.Border;
        BorderThickness = _look.Border is null ? new Thickness(0) : new Thickness(1);
        CornerRadius = new CornerRadius(_look.Radius);
        Padding = _look.Padding;
        Opacity = Math.Clamp(cfg.Opacity, 0.2, 1);
        LayoutTransform = new ScaleTransform(cfg.Scale, cfg.Scale);
        TextElement.SetFontFamily(this, _look.Font);
        TextElement.SetForeground(this, _look.Fore);
        if (_look.Shadow) Effect = new DropShadowEffect { BlurRadius = 34, ShadowDepth = 8, Direction = 270, Opacity = 0.45, Color = Colors.Black };
        else if (_look.TextShadow) Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 0, Opacity = 0.55, Color = Colors.Black };

        Child = Build();
        _tick();
        Loaded += (_, _) => SystemStats.Subscribe(_tick);
        Unloaded += (_, _) => SystemStats.Unsubscribe(_tick);
    }

    static Look LookFor(WidgetStyle s)
    {
        Brush B(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        var display = new FontFamily("Segoe UI Variable Display, Segoe UI");
        return s switch
        {
            WidgetStyle.Minimal => new(null, null, 0, new Thickness(4), B("#F4F4F5"), B("#C8F4F4F5"), FontWeights.Normal, 1.0, false, true, display),
            WidgetStyle.Glass => new(B("#99141417"), B("#22FFFFFF"), 22, new Thickness(22, 18, 22, 18), B("#F4F4F5"), B("#A0F4F4F5"), FontWeights.SemiBold, 1.0, true, false, display),
            WidgetStyle.Floating => new(B("#F0121214"), B("#14FFFFFF"), 28, new Thickness(24, 20, 24, 20), B("#F4F4F5"), B("#8E8E96"), FontWeights.SemiBold, 1.0, true, false, display),
            WidgetStyle.Monochrome => new(B("#F4F4F5"), null, 20, new Thickness(22, 18, 22, 18), B("#0A0A0B"), B("#6A6A72"), FontWeights.Bold, 1.0, true, false, display),
            WidgetStyle.Transparent => new(null, null, 0, new Thickness(4), B("#E6FFFFFF"), B("#99FFFFFF"), FontWeights.Light, 1.15, false, true, display),
            WidgetStyle.Editorial => new(null, null, 0, new Thickness(4), B("#F4F4F5"), B("#B3F4F4F5"), FontWeights.Light, 1.45, false, true, new FontFamily("Georgia")),
            WidgetStyle.Compact => new(B("#D9111113"), B("#18FFFFFF"), 14, new Thickness(14, 9, 14, 9), B("#F4F4F5"), B("#8E8E96"), FontWeights.SemiBold, 0.62, false, false, display),
            _ => new(new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#F21C1C20"), (Color)ColorConverter.ConvertFromString("#F20C0C0E"), 90),
                     B("#26FFFFFF"), 24, new Thickness(22, 18, 22, 18), B("#F4F4F5"), B("#8E8E96"), FontWeights.Medium, 1.0, true, false, display),
        };
    }

    // ---- building blocks ----

    /// <summary>A button with no chrome: a soft highlight on hover, nothing else.</summary>
    static ControlTemplate Flat()
    {
        var t = new ControlTemplate(typeof(Button));
        var b = new FrameworkElementFactory(typeof(Border), "b");
        b.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        b.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        b.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        b.AppendChild(cp);
        t.VisualTree = b;
        var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x22, 255, 255, 255)), "b"));
        t.Triggers.Add(hover);
        var press = new Trigger { Property = System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty, Value = true };
        press.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x38, 255, 255, 255)), "b"));
        t.Triggers.Add(press);
        return t;
    }

    /// <summary>Runs start while a live widget is on screen and stop when it goes away.</summary>
    void Watch(Action start, Action stop)
    {
        if (!_live) return;
        bool on = false;
        Loaded += (_, _) => { if (!on) { on = true; start(); } };
        Unloaded += (_, _) => { if (on) { on = false; stop(); } };
    }

    TextBlock Head(double size) => new()
    {
        FontSize = size * _look.HeadScale,
        FontWeight = _look.Weight,
        LineHeight = size * _look.HeadScale * 1.02,
        LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
    };

    TextBlock Sub(string text = "", double size = 12.5) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = _look.Muted,
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
        Margin = new Thickness(0, 4, 0, 0),
    };

    Border Bar(out Border fill, double width = 180)
    {
        fill = new Border { Height = 3, CornerRadius = new CornerRadius(2), Background = _look.Fore, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        var track = new Border { Height = 3, Width = width, CornerRadius = new CornerRadius(2), Background = _look.Muted, Opacity = 0.35, HorizontalAlignment = HorizontalAlignment.Left };
        var g = new Grid { Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        g.Children.Add(track);
        g.Children.Add(fill);
        return new Border { Child = g };
    }

    bool Compact => _cfg.Style == WidgetStyle.Compact;

    UIElement Build()
    {
        var sp = new StackPanel();
        switch (_cfg.Kind)
        {
            case WidgetKind.Clock:
            {
                var t = Head(64);
                var d = Sub(size: 13.5);
                sp.Children.Add(t);
                if (_cfg.ShowDetails && !Compact) sp.Children.Add(d);
                _updaters.Add(() =>
                {
                    t.Text = DateTime.Now.ToString(_cfg.ShowSeconds ? "HH:mm:ss" : "HH:mm");
                    d.Text = DateTime.Now.ToString("dddd, d MMMM", CultureInfo.CurrentCulture);
                });
                break;
            }
            case WidgetKind.WorldClock:
            {
                var zone = WidgetCatalog.Zones.FirstOrDefault(z => z.Id == _cfg.Zone);
                TimeZoneInfo tz;
                try { tz = TimeZoneInfo.FindSystemTimeZoneById(_cfg.Zone); } catch { tz = TimeZoneInfo.Utc; zone = ("UTC", "UTC"); }
                var city = Sub((zone.City ?? "UTC").ToUpperInvariant(), 11);
                city.Margin = new Thickness(0, 0, 0, 2);
                city.FontWeight = FontWeights.SemiBold;
                var t = Head(46);
                var off = Sub();
                sp.Children.Add(city);
                sp.Children.Add(t);
                if (_cfg.ShowDetails && !Compact) sp.Children.Add(off);
                _updaters.Add(() =>
                {
                    var now = TimeZoneInfo.ConvertTime(DateTime.Now, tz);
                    t.Text = now.ToString(_cfg.ShowSeconds ? "HH:mm:ss" : "HH:mm");
                    var diff = tz.GetUtcOffset(DateTime.UtcNow) - TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow);
                    off.Text = $"{now:ddd} · {(diff >= TimeSpan.Zero ? "+" : "−")}{Math.Abs(diff.TotalHours):0.#}h from here";
                });
                break;
            }
            case WidgetKind.Countdown:
            {
                var label = Sub($"UNTIL {DateTime.Now.Year + 1}", 11);
                label.FontWeight = FontWeights.SemiBold;
                label.Margin = new Thickness(0, 0, 0, 2);
                var t = Head(46);
                var d = Sub();
                sp.Children.Add(label);
                sp.Children.Add(t);
                if (!Compact) sp.Children.Add(d);
                _updaters.Add(() =>
                {
                    var left = new DateTime(DateTime.Now.Year + 1, 1, 1) - DateTime.Now;
                    t.Text = $"{left.Days} days";
                    d.Text = $"{left.Hours}h {left.Minutes}m {left.Seconds}s";
                });
                break;
            }
            case WidgetKind.Calendar:
                sp.Children.Add(BuildCalendar());
                break;
            case WidgetKind.Cpu:
            {
                var label = Sub("CPU", 11);
                label.FontWeight = FontWeights.SemiBold;
                label.Margin = new Thickness(0, 0, 0, 2);
                var t = Head(46);
                var line = new Polyline { Stroke = _look.Fore, StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round, Opacity = 0.85 };
                var canvas = new Canvas { Width = 190, Height = 40, Margin = new Thickness(0, 12, 0, 0), ClipToBounds = true };
                canvas.Children.Add(line);
                sp.Children.Add(label);
                sp.Children.Add(t);
                if (_cfg.ShowDetails && !Compact) sp.Children.Add(canvas);
                _updaters.Add(() =>
                {
                    t.Text = $"{SystemStats.Cpu:0}%";
                    var pts = new PointCollection();
                    var h = SystemStats.CpuHistory;
                    for (int i = 0; i < h.Count; i++)
                        pts.Add(new Point(190 - (h.Count - 1 - i) * (190 / 59.0), 40 - h[i] / 100 * 38));
                    line.Points = pts;
                });
                break;
            }
            case WidgetKind.Ram:
            {
                var label = Sub("MEMORY", 11);
                label.FontWeight = FontWeights.SemiBold;
                label.Margin = new Thickness(0, 0, 0, 2);
                var t = Head(46);
                var d = Sub();
                var bar = Bar(out var fill);
                sp.Children.Add(label);
                sp.Children.Add(t);
                if (_cfg.ShowDetails && !Compact) { sp.Children.Add(d); sp.Children.Add(bar); }
                _updaters.Add(() =>
                {
                    t.Text = $"{SystemStats.RamUsed:0}%";
                    d.Text = $"{SystemStats.RamUsedGb:0.0} of {SystemStats.RamTotalGb:0} GB";
                    fill.Width = 180 * SystemStats.RamUsed / 100;
                });
                break;
            }
            case WidgetKind.Performance:
            {
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
                var cpu = Head(36);
                var ram = Head(36);
                var a = new StackPanel { Children = { Sub("CPU", 11), cpu } };
                var b = new StackPanel { Children = { Sub("MEMORY", 11), ram } };
                Grid.SetColumn(b, 1);
                grid.Children.Add(a);
                grid.Children.Add(b);
                sp.Children.Add(grid);
                var bar1 = Bar(out var f1, 210);
                var bar2 = Bar(out var f2, 210);
                if (_cfg.ShowDetails && !Compact) { sp.Children.Add(bar1); sp.Children.Add(bar2); }
                _updaters.Add(() =>
                {
                    cpu.Text = $"{SystemStats.Cpu:0}%";
                    ram.Text = $"{SystemStats.RamUsed:0}%";
                    f1.Width = 210 * SystemStats.Cpu / 100;
                    f2.Width = 210 * SystemStats.RamUsed / 100;
                });
                break;
            }
            case WidgetKind.Network:
            {
                var down = Head(32);
                var up = Head(32);
                sp.Children.Add(Sub("DOWNLOAD", 11));
                sp.Children.Add(down);
                if (!Compact) { var s = Sub("UPLOAD", 11); s.Margin = new Thickness(0, 12, 0, 0); sp.Children.Add(s); sp.Children.Add(up); }
                _updaters.Add(() =>
                {
                    down.Text = SystemStats.Rate(SystemStats.DownBytesPerSec);
                    up.Text = SystemStats.Rate(SystemStats.UpBytesPerSec);
                });
                break;
            }
            case WidgetKind.Battery:
            {
                var t = Head(46);
                var d = Sub();
                var bar = Bar(out var fill);
                sp.Children.Add(Sub("THIS PC", 11));
                sp.Children.Add(t);
                if (!Compact) { sp.Children.Add(d); sp.Children.Add(bar); }
                _updaters.Add(() =>
                {
                    var b = BatteryMonitor.SystemBattery();
                    t.Text = b?.Label ?? "—";
                    d.Text = b is null ? "No battery" : b.Charging == true ? "Charging" : "On battery";
                    fill.Width = 180 * (b?.Percent ?? 0) / 100.0;
                });
                break;
            }
            case WidgetKind.Gpu:
            {
                var label = Sub("GPU", 11);
                label.FontWeight = FontWeights.SemiBold;
                var t = Head(46);
                var d = Sub();
                var bar = Bar(out var fill);
                sp.Children.Add(label);
                sp.Children.Add(t);
                if (_cfg.ShowDetails && !Compact) { sp.Children.Add(d); sp.Children.Add(bar); }
                Watch(() => { GpuMonitor.Acquire(); }, () => GpuMonitor.Release());
                _updaters.Add(() =>
                {
                    t.Text = GpuMonitor.Usage is { } u ? $"{u:0}%" : "—";
                    d.Text = GpuMonitor.Temperature is { } c ? $"{c:0} °C" : GpuMonitor.Name;
                    fill.Width = 180 * (GpuMonitor.Usage ?? 0) / 100;
                });
                break;
            }
            case WidgetKind.Vram:
            {
                var label = Sub("VRAM", 11);
                label.FontWeight = FontWeights.SemiBold;
                var t = Head(46);
                var d = Sub();
                var bar = Bar(out var fill);
                sp.Children.Add(label);
                sp.Children.Add(t);
                if (_cfg.ShowDetails && !Compact) { sp.Children.Add(d); sp.Children.Add(bar); }
                Watch(() => GpuMonitor.Acquire(), () => GpuMonitor.Release());
                _updaters.Add(() =>
                {
                    t.Text = GpuMonitor.VramUsedGb is { } v ? $"{v:0.0} GB" : "—";
                    d.Text = GpuMonitor.VramTotalGb is { } tot ? $"of {tot:0} GB" : "";
                    fill.Width = GpuMonitor.VramTotalGb is { } total && total > 0 ? 180 * Math.Min(1, (GpuMonitor.VramUsedGb ?? 0) / total) : 0;
                });
                break;
            }
            case WidgetKind.Fps:
            {
                var label = Sub("FPS", 11);
                label.FontWeight = FontWeights.SemiBold;
                var t = Head(46);
                var d = Sub();
                sp.Children.Add(label);
                sp.Children.Add(t);
                if (!Compact) sp.Children.Add(d);
                t.Text = "—";
                d.Text = _live ? "Open a game" : "Your game's frame rate";
                FrameStats? lastFrames = null;
                string? lastGame = null;
                Action<OverlaySnapshot> onSample = snap =>
                {
                    if (snap.Frames is { } f && snap.Game is not null) { lastFrames = f; lastGame = snap.Game; d.Text = $"{snap.Game} · {f.FrameMs:0.0} ms"; }
                    else if (lastFrames is not null) d.Text = $"{lastGame} · last game";
                    else d.Text = FrameMonitor.State == FrameState.NeedsAccess ? "Allow FPS in ELARA" : "Open a game";
                    t.Text = lastFrames is null ? "—" : $"{(snap.Frames ?? lastFrames).Fps:0}";
                };
                Watch(() => GameOverlay.Watch(onSample), () => GameOverlay.Unwatch(onSample));
                break;
            }
            case WidgetKind.QuickLaunch:
            {
                sp.Children.Add(Sub("QUICK LAUNCH", 11));
                var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = Compact ? 6 : 4, Margin = new Thickness(-4, 8, -4, 0) };
                var apps = _cfg.Apps.Count > 0 ? _cfg.Apps : StartMenuApps.All().Where(a => a.Name is "File Explorer" or "Explorador de Arquivos" or "Calculator" or "Calculadora" or "Notepad" or "Bloco de Notas" or "Settings" or "Configurações").Select(a => a.Path).Take(4).ToList();
                foreach (var path in apps.Take(12))
                {
                    var icon = new Image { Source = StartMenuApps.Icon(path), Width = 34, Height = 34 };
                    var name = new TextBlock { Text = StartMenuApps.NameOf(path), FontSize = 10.5, Foreground = _look.Muted, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 64, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0) };
                    var cell = new StackPanel { Children = { icon } };
                    if (!Compact) cell.Children.Add(name);
                    var b = new Button { Content = cell, ToolTip = StartMenuApps.NameOf(path), Template = Flat(), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(6), Margin = new Thickness(2), Cursor = Cursors.Hand, Width = 72 };
                    if (_live) b.Click += (_, _) => StartMenuApps.Launch(path);
                    grid.Children.Add(b);
                }
                if (apps.Count == 0) sp.Children.Add(Sub("Pick apps in Widget Studio."));
                sp.Children.Add(grid);
                break;
            }
            case WidgetKind.Weather:
            {
                var place = Sub(string.IsNullOrEmpty(_cfg.City) ? "WEATHER" : _cfg.City.ToUpperInvariant(), 11);
                place.FontWeight = FontWeights.SemiBold;
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
                var icon = new TextBlock { FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 38, Text = "\uE9CA", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
                var t = Head(46);
                t.Text = "—";
                row.Children.Add(icon);
                row.Children.Add(t);
                var d = Sub(double.IsNaN(_cfg.Latitude) ? "Choose a city in Widget Studio." : "Loading…");
                var days = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
                sp.Children.Add(place);
                sp.Children.Add(row);
                sp.Children.Add(d);
                if (_cfg.ShowDetails && !Compact) sp.Children.Add(days);
                async Task Load()
                {
                    if (double.IsNaN(_cfg.Latitude)) return;
                    var f = await WeatherService.GetAsync(_cfg.Latitude, _cfg.Longitude, _cfg.Fahrenheit);
                    if (f is null) { d.Text = "Weather unavailable right now."; return; }
                    var (text, glyph) = WeatherService.Describe(f.Code, f.IsDay);
                    icon.Text = glyph;
                    t.Text = $"{Math.Round(f.Temperature):0}°";
                    d.Text = $"{Loc.T(text)} · {Loc.T("feels like")} {Math.Round(f.Feels):0}° · {f.Humidity}%";
                    days.Children.Clear();
                    foreach (var day in f.Days.Skip(1).Take(3))
                    {
                        var col = new StackPanel { Margin = new Thickness(0, 0, 22, 0) };
                        col.Children.Add(Sub(day.Date.ToString("ddd", CultureInfo.CurrentUICulture), 11));
                        col.Children.Add(new TextBlock { FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 18, Text = WeatherService.Describe(day.Code).Glyph, Margin = new Thickness(0, 6, 0, 4) });
                        col.Children.Add(new TextBlock { Text = $"{Math.Round(day.Max):0}° {Math.Round(day.Min):0}°", FontSize = 12.5 });
                        days.Children.Add(col);
                    }
                }
                if (_live)
                {
                    var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(20) };
                    timer.Tick += async (_, _) => await Load();
                    Watch(() => { _ = Load(); timer.Start(); }, () => timer.Stop());
                }
                else if (!double.IsNaN(_cfg.Latitude)) _ = Load();
                break;
            }
            case WidgetKind.Music:
            {
                var cover = new Border { Width = 64, Height = 64, CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)), Margin = new Thickness(0, 0, 14, 0) };
                var coverIcon = new TextBlock { FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), Text = "\uE8D6", FontSize = 24, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = _look.Muted };
                cover.Child = coverIcon;
                var title = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 180, Text = "Nothing playing" };
                var artist = Sub("Play something in any app.");
                artist.TextTrimming = TextTrimming.CharacterEllipsis;
                artist.MaxWidth = 180;
                var app = Sub("", 10.5);
                var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, artist, app } };
                var top = new StackPanel { Orientation = Orientation.Horizontal, Children = { cover, info } };
                var bar = Bar(out var fill, 260);
                Button Ctl(string glyph, Action a, double size = 16)
                {
                    var b = new Button
                    {
                        Content = new TextBlock { FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), Text = glyph, FontSize = size, Foreground = _look.Fore },
                        Template = Flat(), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(10, 6, 10, 6), Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 6, 0),
                    };
                    if (_live) b.Click += (_, _) => a();
                    return b;
                }
                var play = Ctl("\uE768", MediaService.PlayPause, 20);
                var controls = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-8, 10, 0, 0), Children = { Ctl("\uE892", MediaService.Previous), play, Ctl("\uE893", MediaService.Next) } };
                sp.Children.Add(top);
                if (!Compact) sp.Children.Add(bar);
                sp.Children.Add(controls);
                void Show()
                {
                    var n = MediaService.Current;
                    title.Text = n is null || n.Title.Length == 0 ? Loc.T("Nothing playing") : n.Title;
                    artist.Text = n is null ? Loc.T("Play something in any app.") : n.Artist;
                    app.Text = n?.App ?? "";
                    ((TextBlock)play.Content).Text = n is { Playing: true } ? "\uE769" : "\uE768";
                    if (n?.Cover is { } img) { cover.Child = null; cover.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill }; }
                    else { cover.Background = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)); cover.Child = coverIcon; }
                    fill.Width = n is { Duration.TotalSeconds: > 0 } ? 260 * Math.Clamp(n.Position.TotalSeconds / n.Duration.TotalSeconds, 0, 1) : 0;
                }
                if (_live)
                {
                    var poll = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                    poll.Tick += (_, _) => { if (MediaService.Current is { Playing: true }) MediaService.Poll(); };
                    Watch(() => { MediaService.Changed += Show; MediaService.Acquire(); poll.Start(); },
                          () => { MediaService.Changed -= Show; MediaService.Release(); poll.Stop(); });
                }
                break;
            }
            case WidgetKind.Notes:
            {
                var box = new TextBox
                {
                    Text = _cfg.Note, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
                    Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = _look.Fore,
                    CaretBrush = _look.Fore, FontSize = 15, Width = 220, MinHeight = 120,
                    FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), IsReadOnly = !_live,
                };
                if (string.IsNullOrEmpty(_cfg.Note) && !_live) box.Text = "Write anything.\nIt saves as you type.";
                box.TextChanged += (_, _) =>
                {
                    if (!_live) return;
                    _cfg.Note = box.Text;
                    WidgetHost.Persist();
                };
                sp.Children.Add(Sub("NOTE", 11));
                sp.Children.Add(box);
                break;
            }
        }
        return sp;
    }

    UIElement BuildCalendar()
    {
        var today = DateTime.Today;
        var first = new DateTime(today.Year, today.Month, 1);
        var sp = new StackPanel();
        var title = Head(22);
        title.Text = first.ToString("MMMM yyyy", CultureInfo.CurrentCulture);
        title.Margin = new Thickness(0, 0, 0, 10);
        sp.Children.Add(title);

        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 7 };
        var firstDay = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        for (int i = 0; i < 7; i++)
        {
            var dow = (DayOfWeek)(((int)firstDay + i) % 7);
            grid.Children.Add(new TextBlock
            {
                Text = CultureInfo.CurrentCulture.DateTimeFormat.GetShortestDayName(dow)[..1].ToUpperInvariant(),
                FontSize = 11, Foreground = _look.Muted, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 6),
            });
        }
        int offset = ((int)first.DayOfWeek - (int)firstDay + 7) % 7;
        for (int i = 0; i < offset; i++) grid.Children.Add(new Border());
        for (int d = 1; d <= DateTime.DaysInMonth(today.Year, today.Month); d++)
        {
            bool isToday = d == today.Day;
            grid.Children.Add(new Border
            {
                Width = 26, Height = 26, CornerRadius = new CornerRadius(13),
                Background = isToday ? _look.Fore : Brushes.Transparent,
                Child = new TextBlock
                {
                    Text = d.ToString(), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Foreground = isToday ? (_cfg.Style == WidgetStyle.Monochrome ? Brushes.White : Brushes.Black) : _look.Fore,
                    FontWeight = isToday ? FontWeights.Bold : FontWeights.Normal,
                },
            });
        }
        sp.Children.Add(grid);
        return sp;
    }
}

/// <summary>A borderless, transparent window that lives at the bottom of the z-order, above the wallpaper.</summary>
public sealed class DesktopWidgetWindow : Window
{
    public WidgetConfig Config { get; private set; }

    public DesktopWidgetWindow(WidgetConfig cfg)
    {
        Config = cfg;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        Title = "ELARA widget";

        var area = SystemParameters.WorkArea;
        Left = double.IsNaN(cfg.X) ? area.Right - 360 : cfg.X;
        Top = double.IsNaN(cfg.Y) ? area.Top + 60 + WidgetHost.Count * 40 : cfg.Y;
        Content = new WidgetView(cfg) { Margin = new Thickness(20) };

        var menu = new ContextMenu();
        var customize = new MenuItem { Header = "Customize in ELARA" };
        customize.Click += (_, _) => { Application.Current.MainWindow?.Activate(); MainWindow.Current?.Navigate("widgets"); };
        var remove = new MenuItem { Header = "Remove widget" };
        remove.Click += (_, _) => WidgetHost.Remove(Config.Id);
        menu.Items.Add(customize);
        menu.Items.Add(remove);
        ContextMenu = menu;
        menu.Opened += (_, _) => Elara.Core.Loc.Walk(menu);
        Elara.Core.Loc.Watch(this);

        MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource is FrameworkElement fe && fe.TemplatedParent is TextBox || e.OriginalSource is TextBox) return;
            for (var d = e.OriginalSource as DependencyObject; d is not null; d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                if (d is System.Windows.Controls.Primitives.ButtonBase) return;
            try { DragMove(); } catch { }
            Config.X = Left;
            Config.Y = Top;
            WidgetHost.Persist();
            SendToBottom();
        };
        Activated += (_, _) => SendToBottom();
    }

    public void Apply(WidgetConfig cfg)
    {
        Config = cfg;
        Content = new WidgetView(cfg) { Margin = new Thickness(20) };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        // tool window: hidden from Alt+Tab
        SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) | 0x00000080);
        SendToBottom();
    }

    void SendToBottom()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero) SetWindowPos(hwnd, (IntPtr)1, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
    }

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}

public static class WidgetHost
{
    static readonly Dictionary<string, DesktopWidgetWindow> Windows = [];
    public static event Action? Changed;
    public static int Count => Windows.Count;
    public static IReadOnlyList<WidgetConfig> Active => AppSettings.Current.Widgets;

    public static void Start()
    {
        foreach (var cfg in AppSettings.Current.Widgets.ToList())
        {
            if (!WidgetCatalog.Get(cfg.Kind).Available) continue;
            Open(cfg);
        }
        Log.Info($"widget host started with {Windows.Count} widgets");
    }

    static void Open(WidgetConfig cfg)
    {
        var w = new DesktopWidgetWindow(cfg);
        Windows[cfg.Id] = w;
        w.Show();
    }

    public static void Add(WidgetConfig cfg)
    {
        AppSettings.Current.Widgets.Add(cfg);
        Persist();
        Open(cfg);
        Notifications.Post("Widgets", "Widget added", $"{WidgetCatalog.Get(cfg.Kind).Name} is on your desktop");
        Changed?.Invoke();
    }

    public static void Update(WidgetConfig cfg)
    {
        var list = AppSettings.Current.Widgets;
        var i = list.FindIndex(w => w.Id == cfg.Id);
        if (i < 0) return;
        list[i] = cfg;
        Persist();
        if (Windows.TryGetValue(cfg.Id, out var w)) w.Apply(cfg);
        Changed?.Invoke();
    }

    public static void Remove(string id)
    {
        AppSettings.Current.Widgets.RemoveAll(w => w.Id == id);
        Persist();
        if (Windows.Remove(id, out var w)) w.Close();
        Changed?.Invoke();
    }

    public static void RemoveAll()
    {
        foreach (var id in Windows.Keys.ToList()) Remove(id);
        Notifications.Post("Widgets", "Widgets reset", "All widgets were removed from the desktop");
    }

    public static void CloseAll()
    {
        foreach (var w in Windows.Values) w.Close();
        Windows.Clear();
    }

    public static void Persist() => AppSettings.Current.Save();
}
