using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Elara.Core;

namespace Elara.UI;

/// <summary>Lucide icon code points (ISC license, see Assets/lucide-LICENSE.txt).</summary>
public static class Ic
{
    public const string Home = "\ue0f5", Monitor = "\ue11d", Image = "\ue0f6", Palette = "\ue1dd", Dock = "\ue5d3", PanelTop = "\ue435",
        Grid = "\ue0ff", Mouse = "\ue28e", Battery = "\ue055", Sliders = "\ue245", Users = "\ue1a4", Settings = "\ue154", Puzzle = "\ue29c",
        Refresh = "\ue145", Keyboard = "\ue284", Headphones = "\ue0f1", Gamepad = "\ue0df", Mic = "\ue118", Usb = "\ue356", Camera = "\ue064",
        Bluetooth = "\ue05c", Speaker = "\ue166", Heart = "\ue0f2", Folder = "\ue247", Search = "\ue151", X = "\ue1b2", ChevronRight = "\ue06f",
        ChevronDown = "\ue06d", Check = "\ue06c", Download = "\ue0b2", Trash = "\ue18e", External = "\ue0b9", Alert = "\ue077", Info = "\ue0f9",
        Sun = "\ue178", Moon = "\ue11e", Power = "\ue140", Window = "\ue426", Clock = "\ue087", Cpu = "\ue0a9", Memory = "\ue445",
        Sparkles = "\ue412", Star = "\ue176", Layers = "\ue529", Minus = "\ue11c", Square = "\ue167", Layout = "\ue207", Rocket = "\ue286",
        ImagePlus = "\ue1f7", History = "\ue1f5", Plug = "\ue37f", Receiver = "\ue1fb", Package = "\ue129";
}

public static class Ui
{
    public static IBrush Brush(string key) => Application.Current!.Resources.TryGetResource(key, null, out var v) && v is IBrush b ? b : Brushes.White;
    public static IBrush Hex(string hex) => new SolidColorBrush(Color.Parse(hex));

    public static TextBlock Text(string text, string cls = "body", Thickness? margin = null, bool translate = true)
    {
        var t = new TextBlock { Text = translate ? L.T(text) : text, Margin = margin ?? default };
        foreach (var c in cls.Split(' ', StringSplitOptions.RemoveEmptyEntries)) t.Classes.Add(c);
        return t;
    }

    public static TextBlock Raw(string text, string cls = "body", Thickness? margin = null) => Text(text, cls, margin, false);

    public static TextBlock Icon(string glyph, double size = 16, string brush = "TextBrush")
    {
        var t = new TextBlock { Text = glyph, FontSize = size, Foreground = Brush(brush), VerticalAlignment = VerticalAlignment.Center };
        t.Classes.Add("icon");
        return t;
    }

    static Button Btn(string text, string cls, Action click, string? glyph = null)
    {
        object content = L.T(text);
        if (glyph is not null)
            content = Row(Icon(glyph, 14, cls is "primary" or "danger" ? "BgBrush" : "TextBrush"), new TextBlock { Text = L.T(text), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        var b = new Button { Content = content, VerticalAlignment = VerticalAlignment.Center };
        b.Classes.Add(cls);
        b.Click += (_, _) =>
        {
            try { click(); }
            catch (Exception ex) { Log.Error("action", ex); MainWindow.Current?.Toast(ex.Message); }
        };
        return b;
    }

    public static Button Primary(string text, Action click, string? glyph = null) => Btn(text, "primary", click, glyph);
    public static Button Ghost(string text, Action click, string? glyph = null) => Btn(text, "ghost", click, glyph);
    public static Button Danger(string text, Action click) => Btn(text, "danger", click);
    public static Button Link(string text, Action click) => Btn(text, "link", click);

    public static StackPanel Row(params Control[] items)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var i in items) s.Children.Add(i);
        return s;
    }

    public static StackPanel Stack(params Control[] items)
    {
        var s = new StackPanel();
        foreach (var i in items) s.Children.Add(i);
        return s;
    }

    public static WrapPanel Wrap(double gap, params Control[] items)
    {
        var w = new WrapPanel();
        foreach (var i in items) { i.Margin = new Thickness(0, 0, gap, gap); w.Children.Add(i); }
        return w;
    }

    public static Border Pill(string text, string fg, string bg)
    {
        var t = Text(text, "small");
        t.Foreground = Brush(fg);
        t.FontWeight = FontWeight.SemiBold;
        return new Border { Background = Hex(bg), CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 3), Child = t, VerticalAlignment = VerticalAlignment.Center };
    }

    public static ToggleSwitch Switch(bool on, Action<bool> changed, bool enabled = true)
    {
        var s = new ToggleSwitch { IsChecked = on, OnContent = "", OffContent = "", IsEnabled = enabled, VerticalAlignment = VerticalAlignment.Center, MinWidth = 0 };
        s.IsCheckedChanged += (_, _) =>
        {
            try { changed(s.IsChecked == true); }
            catch (Exception ex) { Log.Error("switch", ex); MainWindow.Current?.Toast(ex.Message); }
        };
        return s;
    }

    /// <summary>A setting line: title and description on the left, the control on the right.</summary>
    public static Grid Setting(string title, string? desc, Control? control, string? glyph = null)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(0, 16) };
        if (glyph is not null)
        {
            var tile = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(12), Background = Hex("#1A1A1E"), Margin = new Thickness(0, 0, 16, 0), Child = Icon(glyph, 17).Also(i => i.HorizontalAlignment = HorizontalAlignment.Center), VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(tile);
        }
        var left = Stack(Text(title, "body"));
        if (desc is not null) left.Children.Add(Text(desc, "muted", new Thickness(0, 3, 0, 0)));
        left.VerticalAlignment = VerticalAlignment.Center;
        left.Margin = new Thickness(0, 0, 24, 0);
        Grid.SetColumn(left, 1);
        g.Children.Add(left);
        if (control is not null) { Grid.SetColumn(control, 2); control.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(control); }
        return g;
    }

    /// <summary>Rows inside one rounded group, with faint inset dividers.</summary>
    public static Border Group(IEnumerable<Control> rows)
    {
        var s = new StackPanel();
        var list = rows.ToList();
        for (int i = 0; i < list.Count; i++)
        {
            s.Children.Add(list[i]);
            if (i < list.Count - 1) s.Children.Add(new Border { Height = 1, Background = Hex("#0FFFFFFF") });
        }
        var b = new Border { Child = s };
        b.Classes.Add("group");
        return b;
    }

    public static Border Group(params Control[] rows) => Group((IEnumerable<Control>)rows);

    public static Border Surface(Control child, Thickness? padding = null)
    {
        var b = new Border { Child = child };
        b.Classes.Add("surface");
        if (padding is { } p) b.Padding = p;
        return b;
    }

    public static TextBlock Section(string label) => Text(label, "label", new Thickness(4, 30, 0, 12));

    public static Border Notice(string glyph, string text, string brush = "WarnBrush")
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        row.Children.Add(Icon(glyph, 16, brush).Also(i => i.VerticalAlignment = VerticalAlignment.Top).Also(i => i.Margin = new Thickness(0, 2, 12, 0)));
        var t = Text(text, "muted");
        Grid.SetColumn(t, 1);
        row.Children.Add(t);
        return new Border { Background = Hex("#101012"), CornerRadius = new CornerRadius(18), Padding = new Thickness(18, 14), Child = row, Margin = new Thickness(0, 0, 0, 18) };
    }

    static readonly Dictionary<string, Bitmap> Bitmaps = [];

    public static Bitmap Res(string path)
    {
        if (Bitmaps.TryGetValue(path, out var b)) return b;
        using var s = Core.Res.Open(path);
        return Bitmaps[path] = new Bitmap(s);
    }

    public static Bitmap? File(string path, int width)
    {
        try { using var s = System.IO.File.OpenRead(path); return Bitmap.DecodeToWidth(s, width); }
        catch { return null; }
    }

    /// <summary>A picture that loads in the background: a breathing placeholder, then a fade-in.</summary>
    public static Border RemotePicture(Func<Task<string?>> fetch, int decodeWidth, double height, double radius = 18)
    {
        var img = new Image { Stretch = Stretch.UniformToFill, Opacity = 0, Transitions = [new DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(320) }] };
        var host = new Border { Height = height, CornerRadius = new CornerRadius(radius), ClipToBounds = true, Background = Hex("#141417"), Child = img };
        _ = Load();
        return host;

        async Task Load()
        {
            var path = await fetch();
            var bmp = path is null ? null : await Task.Run(() => File(path, decodeWidth));
            if (bmp is null) { host.Child = Icon(Ic.Image, 22, "FaintBrush").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center); return; }
            img.Source = bmp;
            img.Opacity = 1;
        }
    }

    public static T Also<T>(this T c, Action<T> a) { a(c); return c; }
}

/// <summary>Base of every page: a header and a scrolling column, rebuilt in place when state changes.</summary>
public abstract class PageBase : UserControl
{
    readonly StackPanel _body = new() { Margin = new Thickness(0, 0, 0, 60) };
    readonly string _label, _title, _subtitle;

    protected PageBase(string label, string title, string subtitle)
    {
        _label = label; _title = title; _subtitle = subtitle;
        var column = new StackPanel { MaxWidth = 1180, Margin = new Thickness(84, 22, 84, 0) };
        column.Children.Add(Ui.Text(label, "label", new Thickness(0, 0, 0, 8)));
        column.Children.Add(Ui.Text(title, "title"));
        column.Children.Add(Ui.Text(subtitle, "muted", new Thickness(0, 8, 0, 34)).Also(t => { t.FontSize = 15.5; t.MaxWidth = 760; t.HorizontalAlignment = HorizontalAlignment.Left; }));
        column.Children.Add(_body);
        Content = new ScrollViewer { Content = column, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    }

    protected void Add(Control c) => _body.Children.Add(c);

    protected abstract void Build();

    public void Rebuild()
    {
        _body.Children.Clear();
        try { Build(); }
        catch (Exception ex) { Log.Error($"page {_title}", ex); Add(Ui.Notice(Ic.Alert, ex.Message, "BadBrush")); }
    }

    protected void Start() => Rebuild();
}
