using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Elara.Core;

namespace Elara.Deskspace;

public enum ArtStyle { Plain, Orbs, Grid, Lines }

public sealed record WindowsMode(
    string Id,
    string Name,
    string Tagline,
    string[] Palette,
    ArtStyle Art,
    bool Dark,
    bool Transparency,
    bool? CenterTaskbar,
    bool DesktopIcons)
{
    public IEnumerable<string> Changes
    {
        get
        {
            yield return Dark ? "Dark mode" : "Light mode";
            yield return Transparency ? "Transparency on" : "Transparency off";
            yield return "Generated wallpaper";
            if (CenterTaskbar is bool c && SystemInfo.IsWindows11) yield return c ? "Centered taskbar" : "Left taskbar";
            if (!DesktopIcons) yield return "Clean desktop";
        }
    }
}

public static class Modes
{
    public static readonly WindowsMode[] All =
    [
        new("clean-white",   "Clean White",   "Bright, airy and calm.",              ["#F7F7F5", "#E7E6E1", "#FFFFFF"], ArtStyle.Orbs,  false, true,  true,  true),
        new("dark-minimal",  "Dark Minimal",  "Deep blacks. Nothing extra.",         ["#09090A", "#16161A", "#2A2A30"], ArtStyle.Plain, true,  true,  true,  true),
        new("purple-future", "Purple Future", "Translucent violet with depth.",      ["#0E0518", "#2E0F5C", "#8B5CF6"], ArtStyle.Orbs,  true,  true,  true,  true),
        new("cyberpunk",     "Cyberpunk",     "Neon magenta and cyan at night.",     ["#05010D", "#FF2E88", "#00E5FF"], ArtStyle.Grid,  true,  true,  true,  true),
        new("soft-beige",    "Soft Beige",    "Warm neutrals, soft light.",          ["#F2ECE3", "#DCCDB8", "#FFF8EE"], ArtStyle.Orbs,  false, true,  true,  true),
        new("productivity",  "Productivity",  "Focus layout, zero clutter.",         ["#151B24", "#243041", "#3B4D66"], ArtStyle.Plain, true,  false, false, false),
        new("gaming",        "Gaming",        "High contrast, red on black.",        ["#080808", "#3A0710", "#FF2D3D"], ArtStyle.Lines, true,  true,  true,  true),
        new("glassmorphism", "Glassmorphism", "Frosted glass over color blooms.",    ["#121A3A", "#7C3AED", "#EC4899"], ArtStyle.Orbs,  true,  true,  true,  true),
        new("monochrome",    "Monochrome",    "Pure grayscale, editorial.",          ["#0F0F0F", "#3C3C3C", "#D6D6D6"], ArtStyle.Lines, true,  false, true,  true),
        new("ultra-clean",   "Ultra Clean",   "Nothing on screen but you.",          ["#FAFAFA", "#EFEFEF", "#FFFFFF"], ArtStyle.Plain, false, false, true,  false),
    ];

    public static WindowsMode? Find(string id) => All.FirstOrDefault(m => m.Id == id);

    public static WindowsMode? Active => Find(AppSettings.Current.ActiveMode);

    public static void Apply(WindowsMode mode)
    {
        var snap = RestoreEngine.Capture($"Before mode: {mode.Name}");
        var wallpaper = WallpaperArt.Save(mode);

        WinTweaks.AppsDark = mode.Dark;
        WinTweaks.SystemDark = mode.Dark;
        WinTweaks.Transparency = mode.Transparency;
        if (SystemInfo.IsWindows11 && mode.CenterTaskbar is bool center)
            WinTweaks.TaskbarCentered = center;
        WinTweaks.SetWallpaper(wallpaper, WallpaperFit.Fill);
        WinTweaks.SetDesktopIcons(mode.DesktopIcons);
        WinTweaks.Broadcast();

        var s = AppSettings.Current;
        // keep the oldest snapshot when switching modes, so undo returns to the real original
        if (string.IsNullOrEmpty(s.ActiveMode)) s.ActiveModeSnapshot = snap.Id;
        s.ActiveMode = mode.Id;
        s.Save();
        Notifications.Post("Themes", "Mode applied", $"{mode.Name} is now active");
    }

    public static bool Undo()
    {
        var s = AppSettings.Current;
        var snap = RestoreEngine.Find(s.ActiveModeSnapshot);
        if (snap is null) return false;
        RestoreEngine.Restore(snap);
        s.ActiveMode = "";
        s.ActiveModeSnapshot = "";
        s.Save();
        return true;
    }
}

public static class WallpaperArt
{
    public static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static string Save(WindowsMode mode)
    {
        var (w, h) = ScreenSize();
        var bmp = Render(mode, w, h);
        var path = Path.Combine(AppPaths.Wallpapers, $"{mode.Id}-{w}x{h}.png");
        using var fs = File.Create(path);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        enc.Save(fs);
        return path;
    }

    static (int, int) ScreenSize()
    {
        // physical pixels of the primary screen
        var src = PresentationSource.FromVisual(Application.Current.MainWindow);
        double sx = src?.CompositionTarget?.TransformToDevice.M11 ?? 1;
        double sy = src?.CompositionTarget?.TransformToDevice.M22 ?? 1;
        int w = (int)Math.Round(SystemParameters.PrimaryScreenWidth * sx);
        int h = (int)Math.Round(SystemParameters.PrimaryScreenHeight * sy);
        return (Math.Max(w, 1280), Math.Max(h, 720));
    }

    public static BitmapSource Render(WindowsMode mode, int w, int h)
    {
        var c = mode.Palette.Select(Hex).ToArray();
        var dv = new DrawingVisual();
        var rect = new Rect(0, 0, w, h);
        double u = Math.Min(w, h);

        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(c[0], c[1], new Point(0, 0), new Point(1, 1)), null, rect);

            switch (mode.Art)
            {
                case ArtStyle.Orbs:
                    Orb(dc, c[2], w * 0.78, h * 0.28, u * 0.62, mode.Dark ? 0.55 : 0.9);
                    Orb(dc, c[1], w * 0.18, h * 0.82, u * 0.70, 0.75);
                    Orb(dc, c[2], w * 0.42, h * 0.95, u * 0.35, mode.Dark ? 0.25 : 0.6);
                    break;

                case ArtStyle.Grid:
                {
                    double horizon = h * 0.6;
                    dc.DrawRectangle(new SolidColorBrush(c[0]), null, rect);
                    Orb(dc, c[1], w * 0.5, horizon, u * 0.75, 0.55);
                    dc.PushOpacity(0.92);
                    dc.DrawEllipse(new LinearGradientBrush(c[2], c[1], 90), null, new Point(w * 0.5, horizon - u * 0.12), u * 0.16, u * 0.16);
                    dc.Pop();
                    dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(235, c[0].R, c[0].G, c[0].B)), null, new Rect(0, horizon, w, h - horizon));
                    var pen = new Pen(new SolidColorBrush(Color.FromArgb(120, c[2].R, c[2].G, c[2].B)), Math.Max(1, u / 900));
                    for (int i = -30; i <= 30; i++)
                        dc.DrawLine(pen, new Point(w / 2 + i * w * 0.01, horizon), new Point(w / 2 + i * w * 0.14, h));
                    for (int i = 0; i < 14; i++)
                    {
                        double y = horizon + Math.Pow(i / 14.0, 2.1) * (h - horizon);
                        dc.DrawLine(pen, new Point(0, y), new Point(w, y));
                    }
                    break;
                }

                case ArtStyle.Lines:
                {
                    var pen = new Pen(new SolidColorBrush(Color.FromArgb(38, c[2].R, c[2].G, c[2].B)), Math.Max(1, u / 1100));
                    for (double x = -h; x < w; x += u * 0.035)
                        dc.DrawLine(pen, new Point(x, h), new Point(x + h, 0));
                    Orb(dc, c[2], w * 0.82, h * 0.2, u * 0.5, 0.35);
                    Orb(dc, c[1], w * 0.12, h * 0.9, u * 0.6, 0.8);
                    break;
                }

                default:
                    Orb(dc, c[2], w * 0.5, h * 0.35, u * 0.9, mode.Dark ? 0.22 : 0.7);
                    break;
            }

            // soft vignette keeps icons readable
            var vignette = new RadialGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb((byte)(mode.Dark ? 110 : 30), 0, 0, 0))
            {
                RadiusX = 0.75, RadiusY = 0.75,
            };
            dc.DrawRectangle(vignette, null, rect);
        }

        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    static void Orb(DrawingContext dc, Color color, double x, double y, double r, double alpha)
    {
        var inner = Color.FromArgb((byte)(255 * alpha), color.R, color.G, color.B);
        var brush = new RadialGradientBrush(inner, Color.FromArgb(0, color.R, color.G, color.B));
        dc.DrawEllipse(brush, null, new Point(x, y), r, r);
    }
}
