using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Elara.Core;

namespace Elara.UI;

/// <summary>Small factory so pages read like layout, not like plumbing.</summary>
public static class Ui
{
    public static T Res<T>(string key) => (T)Application.Current.FindResource(key);
    public static Brush Brush(string key) => Res<Brush>(key);

    public static TextBlock Text(string text, string style = "Body", Thickness? margin = null) => new()
    {
        Text = text,
        Style = Res<Style>(style),
        Margin = margin ?? new Thickness(0),
    };

    public static TextBlock Icon(string glyph, double size = 16, string brush = "TextBrush") => new()
    {
        Text = glyph,
        FontFamily = Res<FontFamily>("IconFont"),
        FontSize = size,
        Foreground = Brush(brush),
        VerticalAlignment = VerticalAlignment.Center,
    };

    public static Border Card(UIElement child, Thickness? margin = null) => new()
    {
        Style = Res<Style>("Card"),
        Child = child,
        Margin = margin ?? new Thickness(0, 0, 0, 16),
    };

    public static StackPanel Stack(params UIElement[] children)
    {
        var s = new StackPanel();
        foreach (var c in children) s.Children.Add(c);
        return s;
    }

    public static StackPanel Row(params UIElement[] children)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var c in children) s.Children.Add(c);
        return s;
    }

    public static Button Primary(string text, Action onClick) => MakeButton("PrimaryButton", text, onClick);
    public static Button Ghost(string text, Action onClick) => MakeButton("GhostButton", text, onClick);

    static Button MakeButton(string style, string text, Action onClick)
    {
        var b = new Button { Content = text, Style = Res<Style>(style) };
        b.Click += (_, _) =>
        {
            try { onClick(); }
            catch (Exception ex)
            {
                Log.Error($"action '{text}' failed", ex);
                Notifications.Post("ELARA", "Something went wrong", ex.Message);
            }
        };
        return b;
    }

    public static CheckBox Switch(bool on, Action<bool> changed, bool enabled = true)
    {
        var c = new CheckBox { Style = Res<Style>("Switch"), IsChecked = on, IsEnabled = enabled, VerticalAlignment = VerticalAlignment.Center };
        c.Click += (_, _) =>
        {
            try { changed(c.IsChecked == true); }
            catch (Exception ex)
            {
                Log.Error("switch failed", ex);
                Notifications.Post("ELARA", "Could not apply", ex.Message);
            }
        };
        return c;
    }

    public static Border Segments(string[] labels, int selected, Action<int> changed, bool enabled = true)
    {
        var group = Guid.NewGuid().ToString("N");
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i;
            var r = new RadioButton { Content = labels[i], Style = Res<Style>("Segment"), GroupName = group, IsChecked = i == selected, IsEnabled = enabled };
            r.Click += (_, _) =>
            {
                try { changed(index); }
                catch (Exception ex)
                {
                    Log.Error("segment failed", ex);
                    Notifications.Post("ELARA", "Could not apply", ex.Message);
                }
            };
            panel.Children.Add(r);
        }
        return new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x10, 255, 255, 255)),
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(3),
            Child = panel,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    public static Border Badge(Support s)
    {
        var (fg, bg) = s switch
        {
            Support.Available => ("GoodBrush", "#1486E3AE"),
            Support.Partial => ("WarnBrush", "#14F2C46D"),
            Support.External => ("InfoBrush", "#149DB4FF"),
            Support.Unsupported => ("BadBrush", "#14F08585"),
            _ => ("MutedBrush", "#148E8E96"),
        };
        return Pill(Compatibility.Label(s), fg, bg);
    }

    public static Border Pill(string text, string fgKey = "MutedBrush", string bg = "#1A1A1E") => new()
    {
        Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(bg)),
        CornerRadius = new CornerRadius(20),
        Padding = new Thickness(9, 3, 9, 4),
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Left,
        Child = new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Brush(fgKey) },
    };

    /// <summary>Marks setting rows so pages can gather neighbours into one rounded group.</summary>
    public static readonly object SettingTag = new();

    /// <summary>A settings line: title + description on the left, control on the right.</summary>
    public static Grid Setting(string title, string description, FrameworkElement? control, Support support = Support.Available, bool divider = true)
    {
        var g = new Grid { Margin = new Thickness(0, 0, 0, 0), Tag = SettingTag };
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel { Margin = new Thickness(0, 15, 24, 15) };
        var head = Row(Text(title, "Body"));
        if (support != Support.Available)
        {
            var badge = Badge(support);
            badge.Margin = new Thickness(10, 0, 0, 0);
            head.Children.Add(badge);
        }
        left.Children.Add(head);
        if (!string.IsNullOrEmpty(description)) left.Children.Add(Text(description, "Muted", new Thickness(0, 3, 0, 0)));
        g.Children.Add(left);

        if (control is not null)
        {
            control.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(control, 1);
            g.Children.Add(control);
        }

        if (divider)
        {
            var line = new Border { Height = 1, Background = new SolidColorBrush(Color.FromArgb(0x0E, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Bottom };
            Grid.SetColumnSpan(line, 2);
            g.Children.Add(line);
        }
        return g;
    }

    public static Grid Columns(double gap, params (UIElement el, double star)[] cols)
    {
        var g = new Grid();
        for (int i = 0; i < cols.Length; i++)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(cols[i].star, GridUnitType.Star) });
            if (cols[i].el is FrameworkElement fe)
                fe.Margin = new Thickness(i == 0 ? 0 : gap / 2, fe.Margin.Top, i == cols.Length - 1 ? 0 : gap / 2, fe.Margin.Bottom);
            Grid.SetColumn(cols[i].el, i);
            g.Children.Add(cols[i].el);
        }
        return g;
    }

    public static Border Dot(string brush, double size = 8) => new()
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(size / 2),
        Background = Brush(brush),
        VerticalAlignment = VerticalAlignment.Center,
    };

    public static Border IconTile(string glyph, double size = 38) => new()
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(size * 0.34),
        Background = new SolidColorBrush(Color.FromArgb(0x12, 255, 255, 255)),
        Child = new TextBlock
        {
            Text = glyph,
            FontFamily = Res<FontFamily>("IconFont"),
            FontSize = size * 0.42,
            Foreground = Brush("TextBrush"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        },
    };
}

/// <summary>
/// Pages are composed on an open canvas: an eyebrow, a title, then content.
/// Content enters with a short stagger; Rebuild() swaps content without replaying the header.
/// </summary>
public abstract class PageBase : UserControl
{
    protected readonly StackPanel Body = new() { Margin = new Thickness(56, 10, 56, 64), MaxWidth = 1240 };
    readonly int _headerCount;
    bool _shownOnce;

    protected PageBase(string eyebrow, string title, string subtitle)
    {
        var scroll = new ScrollViewer
        {
            Content = Body,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            PanningMode = PanningMode.VerticalOnly,
        };
        Content = scroll;
        if (eyebrow.Length > 0) Body.Children.Add(Ui.Text(eyebrow, "Label", new Thickness(0, 0, 0, 12)));
        Body.Children.Add(Ui.Text(title, "PageTitle"));
        if (subtitle.Length > 0) Body.Children.Add(Ui.Text(subtitle, "PageSubtitle"));
        Body.Children.Add(new Border { Height = 36 });
        _headerCount = Body.Children.Count;
        Loaded += (_, _) =>
        {
            OnShown();
            if (_shownOnce) return;
            GroupSettings();
            _shownOnce = true;
            int i = 0;
            foreach (UIElement c in Body.Children) Motion.Enter(c, Math.Min(i++, 8) * 45);
        };
        Unloaded += (_, _) => OnHidden();
    }

    protected void Rebuild()
    {
        while (Body.Children.Count > _headerCount) Body.Children.RemoveAt(_headerCount);
        Build();
        GroupSettings();
    }

    /// <summary>Consecutive setting rows become one rounded group with inset hairlines, instead of loose lines on the canvas.</summary>
    void GroupSettings()
    {
        for (int i = _headerCount; i < Body.Children.Count; i++)
        {
            if (Body.Children[i] is not FrameworkElement { Tag: var t } || !ReferenceEquals(t, Ui.SettingTag)) continue;
            int end = i;
            while (end + 1 < Body.Children.Count && Body.Children[end + 1] is FrameworkElement { Tag: var t2 } && ReferenceEquals(t2, Ui.SettingTag)) end++;
            var rows = new List<UIElement>();
            for (int k = i; k <= end; k++) rows.Add(Body.Children[k]);
            Body.Children.RemoveRange(i, rows.Count);
            var stack = new StackPanel();
            for (int k = 0; k < rows.Count; k++)
            {
                if (rows[k] is Grid g && k == rows.Count - 1)
                    foreach (var line in g.Children.OfType<Border>().Where(b => b.Height == 1 && b.VerticalAlignment == VerticalAlignment.Bottom).ToList())
                        g.Children.Remove(line);
                stack.Children.Add(rows[k]);
            }
            Body.Children.Insert(i, new Border { Style = Ui.Res<Style>("Group"), Child = stack, Margin = new Thickness(0, 0, 0, 6) });
        }
    }

    protected void Section(string label) =>
        Body.Children.Add(Ui.Text(label, "Label", new Thickness(2, 30, 0, 12)));

    protected void Add(UIElement el) => Body.Children.Add(el);

    protected abstract void Build();
    protected virtual void OnShown() { }
    protected virtual void OnHidden() { }
}

public static class UiExtensions
{
    public static T Spaced<T>(this T el, Thickness margin) where T : FrameworkElement
    {
        el.Margin = margin;
        return el;
    }
}
