using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Elara.Core;
using Elara.Deskspace;

namespace Elara.UI;

/// <summary>Central motion rules. Everything animated goes through here so "Reduce motion" is honored everywhere.</summary>
public static class Motion
{
    public static bool Enabled => !AppSettings.Current.ReduceMotion && SystemParameters.ClientAreaAnimation && App.CaptureDir is null;

    public static readonly IEasingFunction Out = new CubicEase { EasingMode = EasingMode.EaseOut };
    public static readonly IEasingFunction InOut = new CubicEase { EasingMode = EasingMode.EaseInOut };

    public static void Animate(DependencyObject target, DependencyProperty prop, double to, int ms, int delay = 0, double? from = null)
    {
        if (target is not IAnimatable a) return;
        if (!Enabled) { a.BeginAnimation(prop, null); target.SetValue(prop, to); return; }
        var anim = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = Out, BeginTime = TimeSpan.FromMilliseconds(delay) };
        if (from is double f) anim.From = f;
        a.BeginAnimation(prop, anim);
    }

    /// <summary>Fade + rise for content appearing.</summary>
    public static void Enter(UIElement el, int delay = 0, double rise = 14)
    {
        if (!Enabled) { el.Opacity = 1; return; }
        var t = el.RenderTransform as TranslateTransform ?? new TranslateTransform();
        el.RenderTransform = t;
        el.Opacity = 0;
        Animate(el, UIElement.OpacityProperty, 1, 360, delay, 0);
        Animate(t, TranslateTransform.YProperty, 0, 460, delay, rise);
    }

    /// <summary>Hover lift for tiles.</summary>
    public static void Lift(FrameworkElement el, double px = 4)
    {
        var t = new TranslateTransform();
        el.RenderTransform = t;
        el.MouseEnter += (_, _) => Animate(t, TranslateTransform.YProperty, -px, 180);
        el.MouseLeave += (_, _) => Animate(t, TranslateTransform.YProperty, 0, 220);
    }

    public static void Stagger(Panel panel, int step = 40, int start = 0)
    {
        int i = 0;
        foreach (UIElement c in panel.Children) Enter(c, start + Math.Min(i++, 10) * step);
    }
}

/// <summary>Circular battery gauge. Animates between values, shows state in the middle.</summary>
public sealed class BatteryRing : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(BatteryRing), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Thickness { get; set; } = 5;
    public Brush Track { get; set; } = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
    public Brush Fill { get; set; } = Brushes.White;
    public bool Indeterminate { get; set; }

    public void AnimateTo(double v) => Motion.Animate(this, ValueProperty, Math.Clamp(v, 0, 1), 900, 80, 0);

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0) return;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        var r = size / 2 - Thickness / 2;
        dc.DrawEllipse(null, new Pen(Track, Thickness), c, r, r);

        if (Indeterminate)
        {
            var dash = new Pen(Fill, Thickness) { DashStyle = new DashStyle([0.2, 3], 0), DashCap = PenLineCap.Round };
            dc.DrawEllipse(null, dash, c, r, r);
            return;
        }
        var v = Math.Clamp(Value, 0, 0.9999);
        if (v <= 0.001) return;
        var angle = v * 360;
        var start = new Point(c.X, c.Y - r);
        var rad = (angle - 90) * Math.PI / 180;
        var end = new Point(c.X + r * Math.Cos(rad), c.Y + r * Math.Sin(rad));
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(start, false, false);
            ctx.ArcTo(end, new Size(r, r), 0, angle > 180, SweepDirection.Clockwise, true, false);
        }
        dc.DrawGeometry(null, new Pen(Fill, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
    }
}

/// <summary>Everything a desktop preview needs. Built from the live system or from a mode to try.</summary>
public sealed record PreviewState(ImageSource? Wallpaper, bool Dark, bool Transparency, bool Centered, bool Icons, int Search, bool TaskView, IReadOnlyList<Elara.Widgets.WidgetConfig> Widgets)
{
    public static PreviewState Live()
    {
        return new(CurrentWallpaper(), WinTweaks.SystemDark, WinTweaks.Transparency,
            !SystemInfo.IsWindows11 ? false : WinTweaks.TaskbarCentered, WinTweaks.DesktopIconsVisible() ?? true,
            WinTweaks.SearchMode, WinTweaks.TaskViewButton, AppSettings.Current.Widgets);
    }

    /// <summary>
    /// The user's wallpaper. When ELARA renders documentation screenshots (--capture) a generated
    /// wallpaper is used instead, so personal images never end up in published pictures.
    /// </summary>
    public static ImageSource? CurrentWallpaper(int width = 1280) => App.CaptureDir is not null
        ? WallpaperArt.Render(Modes.Find("glassmorphism")!, 1280, 720)
        : ImageCache.Load(WinTweaks.GetWallpaper(), width);

    public static PreviewState ForMode(WindowsMode m)
    {
        var live = Live();
        return live with
        {
            Wallpaper = WallpaperArt.Render(m, 1280, 720),
            Dark = m.Dark,
            Transparency = m.Transparency,
            Centered = SystemInfo.IsWindows11 && (m.CenterTaskbar ?? live.Centered),
            Icons = m.DesktopIcons,
        };
    }
}

/// <summary>A faithful, scaled-down desktop: wallpaper, icons, widgets and a taskbar that follows the real settings.</summary>
public sealed class DesktopPreview : Border
{
    readonly Grid _root = new();
    readonly bool _showWidgets;

    public DesktopPreview(PreviewState s, double height = 420, bool showWidgets = true)
    {
        _showWidgets = showWidgets;
        // always a true 16:9 desktop: the given height is the largest it may get
        MaxWidth = height * 16 / 9;
        Height = height;
        SizeChanged += (_, e) => { if (e.WidthChanged && ActualWidth > 0) Height = Math.Round(ActualWidth * 9 / 16); };
        CornerRadius = (CornerRadius)Application.Current.FindResource("RadiusHero");
        ClipToBounds = true;
        Background = new SolidColorBrush(Color.FromRgb(20, 20, 22));
        BorderBrush = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255));
        BorderThickness = new Thickness(1);
        if (!AppSettings.Current.ReduceEffects)
            Effect = new DropShadowEffect { BlurRadius = 60, ShadowDepth = 18, Direction = 270, Opacity = 0.55, Color = Colors.Black };
        Child = _root;
        Show(s);
    }

    public void Show(PreviewState s)
    {
        var old = _root.Children.Count > 0 ? (UIElement)_root.Children[^1] : null;
        var layer = Compose(s);
        _root.Children.Add(layer);
        if (old is not null && Motion.Enabled)
        {
            layer.Opacity = 0;
            Motion.Animate(layer, OpacityProperty, 1, 420);
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(460) };
            timer.Tick += (_, _) => { timer.Stop(); _root.Children.Remove(old); };
            timer.Start();
        }
        else if (old is not null) _root.Children.Remove(old);
    }

    Grid Compose(PreviewState s)
    {
        var g = new Grid();
        // the preview keeps a 16:9 virtual canvas scaled into the available box
        var canvas = new Grid { Width = 1280, Height = 720 };
        canvas.Children.Add(new Border
        {
            Background = s.Wallpaper is null
                ? new SolidColorBrush(Color.FromRgb(24, 24, 27))
                : new ImageBrush(s.Wallpaper) { Stretch = Stretch.UniformToFill },
        });

        if (s.Icons)
        {
            var icons = new StackPanel { Margin = new Thickness(18, 18, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            foreach (var (glyph, name) in new[] { ("\uE7F8", "This PC"), ("\uE74D", "Recycle Bin"), ("\uE8B7", "Projects"), ("\uE8A5", "Notes") })
            {
                icons.Children.Add(new StackPanel
                {
                    Width = 74, Margin = new Thickness(0, 0, 0, 14),
                    Children =
                    {
                        new TextBlock { Text = glyph, FontFamily = Ui.Res<FontFamily>("IconFont"), FontSize = 30, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, Effect = TextShadow() },
                        new TextBlock { Text = name, FontSize = 11, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0), Effect = TextShadow() },
                    },
                });
            }
            canvas.Children.Add(icons);
        }

        if (_showWidgets && s.Widgets.Count > 0)
        {
            var area = SystemParameters.WorkArea;
            var layer = new Canvas();
            foreach (var w in s.Widgets.Where(w => Elara.Widgets.WidgetCatalog.Get(w.Kind).Available))
            {
                var view = new Elara.Widgets.WidgetView(w.Clone(), live: false);
                double x = double.IsNaN(w.X) ? area.Right - 360 : w.X;
                double y = double.IsNaN(w.Y) ? area.Top + 60 : w.Y;
                Canvas.SetLeft(view, (x + 20) / area.Width * 1280);
                Canvas.SetTop(view, (y + 20) / area.Height * 672);
                layer.Children.Add(view);
            }
            canvas.Children.Add(layer);
        }

        canvas.Children.Add(Taskbar(s));
        g.Children.Add(new Viewbox { Stretch = Stretch.Uniform, Child = canvas });
        return g;
    }

    static Effect TextShadow() => new DropShadowEffect { BlurRadius = 8, ShadowDepth = 1, Opacity = 0.7, Color = Colors.Black };

    static Border Taskbar(PreviewState s)
    {
        byte alpha = s.Transparency ? (byte)170 : (byte)250;
        var bg = s.Dark ? Color.FromArgb(alpha, 28, 28, 30) : Color.FromArgb(alpha, 243, 243, 243);
        var fg = s.Dark ? Brushes.White : new SolidColorBrush(Color.FromRgb(26, 26, 26));

        var apps = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        apps.Children.Add(Glyph("\uE782", fg, 17));                          // start
        if (s.Search == 2)
        {
            apps.Children.Add(new Border
            {
                Width = 170, Height = 30, CornerRadius = new CornerRadius(15), Margin = new Thickness(6, 0, 6, 0),
                Background = new SolidColorBrush(s.Dark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(30, 0, 0, 0)),
                Child = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Opacity = 0.8,
                    Children =
                    {
                        new TextBlock { Text = "\uE721", FontFamily = Ui.Res<FontFamily>("IconFont"), FontSize = 12, Foreground = fg, VerticalAlignment = VerticalAlignment.Center },
                        new TextBlock { Text = "Search", FontSize = 12, Foreground = fg, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center },
                    },
                },
            });
        }
        else if (s.Search == 1) apps.Children.Add(Glyph("\uE721", fg, 15));
        if (s.TaskView) apps.Children.Add(Glyph("\uE7C4", fg, 15));
        foreach (var gl in new[] { "\uEC50", "\uE774", "\uE715", "\uE8BD" }) apps.Children.Add(Glyph(gl, fg, 16));

        var tray = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        tray.Children.Add(Glyph("\uE701", fg, 13));
        tray.Children.Add(Glyph("\uE767", fg, 13));
        tray.Children.Add(new StackPanel
        {
            Margin = new Thickness(10, 0, 0, 0),
            Children =
            {
                new TextBlock { Text = DateTime.Now.ToString("HH:mm"), FontSize = 11.5, Foreground = fg, HorizontalAlignment = HorizontalAlignment.Right },
                new TextBlock { Text = DateTime.Now.ToString("dd/MM/yyyy"), FontSize = 11.5, Foreground = fg, HorizontalAlignment = HorizontalAlignment.Right },
            },
        });

        apps.HorizontalAlignment = s.Centered ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        apps.Margin = s.Centered ? new Thickness(0) : new Thickness(10, 0, 0, 0);
        var grid = new Grid();
        grid.Children.Add(apps);
        grid.Children.Add(tray);
        return new Border { Height = 48, VerticalAlignment = VerticalAlignment.Bottom, Background = new SolidColorBrush(bg), Child = grid };
    }

    static Border Glyph(string glyph, Brush fg, double size) => new()
    {
        Width = 40, Height = 40, CornerRadius = new CornerRadius(6),
        Child = new TextBlock { Text = glyph, FontFamily = Ui.Res<FontFamily>("IconFont"), FontSize = size, Foreground = fg, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
    };
}

/// <summary>Decoded thumbnails, kept small and shared. Decoding happens off the UI thread when asked.</summary>
public static class ImageCache
{
    static readonly Dictionary<string, WeakReference<BitmapSource>> Cache = [];

    public static BitmapSource? Load(string? path, int width)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        var key = $"{path}|{width}";
        lock (Cache)
        {
            if (Cache.TryGetValue(key, out var weak) && weak.TryGetTarget(out var hit)) return hit;
        }
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bmp.DecodePixelWidth = width;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            bmp.Freeze();
            lock (Cache) Cache[key] = new WeakReference<BitmapSource>(bmp);
            return bmp;
        }
        catch (Exception ex)
        {
            Log.Warn($"image load failed {path}: {ex.Message}");
            return null;
        }
    }

    public static Task<BitmapSource?> LoadAsync(string path, int width) => Task.Run(() => Load(path, width));
}

public static class Blocks
{
    /// <summary>Quiet, centered empty state: no fake content.</summary>
    public static StackPanel Empty(string glyph, string title, string text, Button? action = null)
    {
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 56, 0, 56), MaxWidth = 440 };
        var ring = new Border
        {
            Width = 64, Height = 64, CornerRadius = new CornerRadius(32), HorizontalAlignment = HorizontalAlignment.Center,
            BorderBrush = Ui.Brush("Line2Brush"), BorderThickness = new Thickness(1),
            Child = Ui.Icon(glyph, 22, "SoftBrush").Spaced(new Thickness(0)),
        };
        ((TextBlock)ring.Child).HorizontalAlignment = HorizontalAlignment.Center;
        sp.Children.Add(ring);
        var t = Ui.Text(title, "H1", new Thickness(0, 20, 0, 0));
        t.TextAlignment = TextAlignment.Center;
        sp.Children.Add(t);
        var d = Ui.Text(text, "Muted", new Thickness(0, 8, 0, 0));
        d.TextAlignment = TextAlignment.Center;
        sp.Children.Add(d);
        if (action is not null)
        {
            action.HorizontalAlignment = HorizontalAlignment.Center;
            action.Margin = new Thickness(0, 20, 0, 0);
            sp.Children.Add(action);
        }
        return sp;
    }

    public static Border Divider(double top = 28, double bottom = 28) => new()
    {
        Height = 1, Background = Ui.Brush("LineBrush"), Margin = new Thickness(0, top, 0, bottom),
    };

    /// <summary>Label + big value, separated by hairlines rather than boxed.</summary>
    public static Grid StatStrip(params (string label, string value, string sub)[] items)
    {
        var g = new Grid();
        for (int i = 0; i < items.Length; i++)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var sp = new StackPanel { Margin = new Thickness(i == 0 ? 0 : 28, 4, 12, 4) };
            sp.Children.Add(Ui.Text(items[i].label, "Label"));
            sp.Children.Add(Ui.Text(items[i].value, "Value", new Thickness(0, 10, 0, 0)));
            var sub = Ui.Text(items[i].sub, "Muted", new Thickness(0, 3, 0, 0));
            sub.TextWrapping = TextWrapping.NoWrap;
            sub.TextTrimming = TextTrimming.CharacterEllipsis;
            sp.Children.Add(sub);
            Grid.SetColumn(sp, i);
            g.Children.Add(sp);
            if (i > 0)
            {
                var line = new Border { Width = 1, Background = Ui.Brush("LineBrush"), HorizontalAlignment = HorizontalAlignment.Left };
                Grid.SetColumn(line, i);
                g.Children.Add(line);
            }
        }
        return g;
    }

    public static Grid SectionHeader(string title, string? sub = null, FrameworkElement? right = null)
    {
        var g = new Grid { Margin = new Thickness(0, 0, 0, 18) };
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var sp = Ui.Stack(Ui.Text(title, "H1"));
        if (sub is not null) sp.Children.Add(Ui.Text(sub, "Muted", new Thickness(0, 4, 0, 0)));
        g.Children.Add(sp);
        if (right is not null)
        {
            right.VerticalAlignment = VerticalAlignment.Bottom;
            Grid.SetColumn(right, 1);
            g.Children.Add(right);
        }
        return g;
    }

    /// <summary>Picture with rounded corners that fades in once decoded.</summary>
    public static Border Picture(string path, int decodeWidth, double height, double radius = 14)
    {
        var b = new Border
        {
            Height = height, CornerRadius = new CornerRadius(radius), ClipToBounds = true,
            Background = new SolidColorBrush(Color.FromRgb(22, 22, 25)),
        };
        var img = new Border { Opacity = 0 };
        b.Child = img;
        _ = Fill();
        return b;

        async Task Fill()
        {
            var bmp = await ImageCache.LoadAsync(path, decodeWidth);
            if (bmp is null) return;
            img.Background = new ImageBrush(bmp) { Stretch = Stretch.UniformToFill };
            Motion.Animate(img, UIElement.OpacityProperty, 1, 320, 0, 0);
        }
    }

    /// <summary>
    /// Picture that is fetched first (download or cache). A soft breathing surface shows while it loads;
    /// if it cannot be fetched a quiet icon is shown instead of anything invented.
    /// </summary>
    public static Border RemotePicture(Func<Task<string?>> fetch, int decodeWidth, double height, double radius = 16, string failGlyph = "\uEB9F")
    {
        var b = new Border
        {
            Height = height, CornerRadius = new CornerRadius(radius), ClipToBounds = true,
            Background = new SolidColorBrush(Color.FromRgb(20, 20, 23)),
        };
        var shimmer = new Border { Background = new SolidColorBrush(Color.FromRgb(28, 28, 32)), Opacity = 0.0 };
        if (Motion.Enabled)
            shimmer.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(900))
            { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever, EasingFunction = Motion.InOut });
        var img = new Border { Opacity = 0 };
        var holder = new Grid();
        holder.Children.Add(shimmer);
        holder.Children.Add(img);
        b.Child = holder;
        _ = Fill();
        return b;

        async Task Fill()
        {
            string? path = null;
            try { path = await fetch(); } catch { }
            var bmp = path is null ? null : await ImageCache.LoadAsync(path, decodeWidth);
            shimmer.BeginAnimation(UIElement.OpacityProperty, null);
            shimmer.Opacity = 0;
            if (bmp is null)
            {
                var icon = Ui.Icon(failGlyph, 20, "FaintBrush");
                icon.HorizontalAlignment = HorizontalAlignment.Center;
                holder.Children.Add(icon);
                return;
            }
            img.Background = new ImageBrush(bmp) { Stretch = Stretch.UniformToFill };
            Motion.Animate(img, UIElement.OpacityProperty, 1, 360, 0, 0);
        }
    }

    public static void OnClick(FrameworkElement el, Action a)
    {
        el.Cursor = Cursors.Hand;
        el.MouseLeftButtonUp += (_, e) =>
        {
            try { a(); }
            catch (Exception ex) { Log.Error("click failed", ex); Notifications.Post("ELARA", "Something went wrong", ex.Message); }
            e.Handled = true;
        };
    }
}
