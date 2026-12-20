using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Elara.Core;
using Elara.UI;

namespace Elara.DeviceHub;

public sealed class ModelPhoto
{
    public string File { get; set; } = "";
    public string Image { get; set; } = "";
    public string Author { get; set; } = "";
    public string License { get; set; } = "";
    public string LicenseUrl { get; set; } = "";
    public string Source { get; set; } = "";
}

public sealed class KnownModel
{
    public string Vendor { get; set; } = "";
    public string Model { get; set; } = "";
    public string Type { get; set; } = "";
    public List<string> Usb { get; set; } = [];
    public List<string> Names { get; set; } = [];
    public ModelPhoto? Photo { get; set; }

    public string FullName => $"{Vendor} {Model}";
}

/// <summary>
/// Known device models. The built-in list ships with ELARA; more can be added without a new build by
/// dropping a devices.json with the same format into ELARA's data folder.
/// A model matches only on its exact USB vendor/product id or the exact name the device reports.
/// </summary>
public static class ModelCatalog
{
    sealed class Doc { public List<KnownModel> Models { get; set; } = []; }
    static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };
    static List<KnownModel>? _models;

    public static string UserFile => Path.Combine(AppPaths.Root, "devices.json");

    public static IReadOnlyList<KnownModel> Models => _models ??= Load();

    static List<KnownModel> Load()
    {
        var list = new List<KnownModel>();
        try
        {
            if (System.IO.File.Exists(UserFile))
                list.AddRange(JsonSerializer.Deserialize<Doc>(System.IO.File.ReadAllText(UserFile), Options)?.Models ?? []);
        }
        catch (Exception ex) { Log.Warn($"devices.json ignored: {ex.Message}"); }
        try
        {
            var res = Application.GetResourceStream(new Uri("pack://application:,,,/DeviceHub/models.json"));
            if (res is not null)
                using (var s = res.Stream) list.AddRange(JsonSerializer.Deserialize<Doc>(s, Options)?.Models ?? []);
        }
        catch (Exception ex) { Log.Error("built-in device models unreadable", ex); }
        return list;
    }

    public static KnownModel? Match(DeviceInfo d)
    {
        if (d.Vid.Length == 4 && d.Pid.Length == 4)
        {
            var id = $"{d.Vid}:{d.Pid}";
            var hit = Models.FirstOrDefault(m => m.Usb.Any(u => u.Equals(id, StringComparison.OrdinalIgnoreCase)));
            if (hit is not null) return hit;
        }
        return Models.FirstOrDefault(m => m.Names.Any(n => n.Equals(d.Name.Trim(), StringComparison.OrdinalIgnoreCase)));
    }
}

public enum ArtKind { Custom, Illustration }

/// <summary>The picture of a device: the user's own image when they chose one, otherwise ELARA's illustration for its kind.</summary>
public static class DeviceArt
{
    const string PhotoFolder = "device-photos";

    public static bool HasCustom(DeviceInfo d) => AppSettings.Current.DeviceImages.TryGetValue(ImageKey(d), out var p) && System.IO.File.Exists(p);

    public static ArtKind Kind(DeviceInfo d) => HasCustom(d) ? ArtKind.Custom : ArtKind.Illustration;

    /// <summary>Same model, same picture: keyed by VID/PID when known, otherwise by name.</summary>
    static string ImageKey(DeviceInfo d) => d.Vid.Length > 0 ? $"{d.Vid}:{d.Pid}" : d.Name.ToUpperInvariant();

    public static async Task<string?> FileAsync(DeviceInfo d)
    {
        if (AppSettings.Current.DeviceImages.TryGetValue(ImageKey(d), out var custom) && System.IO.File.Exists(custom)) return custom;
        return await Task.FromResult<string?>(null);
    }

    public static string? CachedFile(DeviceInfo d)
    {
        if (AppSettings.Current.DeviceImages.TryGetValue(ImageKey(d), out var custom) && System.IO.File.Exists(custom)) return custom;
        return null;
    }

    public static void SetCustom(DeviceInfo d, string file)
    {
        if (!RemoteImages.IsImage(file)) throw new InvalidOperationException("That file is not an image ELARA can read.");
        var target = Path.Combine(AppPaths.DeviceImages, $"{ImageKey(d).Replace(':', '_')}-{DateTime.Now:yyyyMMddHHmmss}{Path.GetExtension(file).ToLowerInvariant()}");
        System.IO.File.Copy(file, target, true);
        Replace(d, target);
        Log.Info($"custom image for {d.Name}: {target}");
    }

    /// <summary>Downloads a picture the user linked (for example the maker's product image) and keeps it locally.</summary>
    public static async Task SetFromLinkAsync(DeviceInfo d, string url)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException("Use a full https:// link to an image.");
        var file = await RemoteImages.GetAsync(uri.ToString(), "device-links")
                   ?? throw new InvalidOperationException("That link did not give an image. Copy the image address itself (right-click the picture, Copy image address).");
        SetCustom(d, file);
    }

    static void Replace(DeviceInfo d, string target)
    {
        if (AppSettings.Current.DeviceImages.TryGetValue(ImageKey(d), out var old) && !old.Equals(target, StringComparison.OrdinalIgnoreCase))
            try { System.IO.File.Delete(old); } catch { }
        AppSettings.Current.DeviceImages[ImageKey(d)] = target;
        AppSettings.Current.Save();
    }

    public static void Reset(DeviceInfo d)
    {
        if (AppSettings.Current.DeviceImages.Remove(ImageKey(d), out var old))
        {
            try { System.IO.File.Delete(old); } catch { }
            AppSettings.Current.Save();
        }
    }

    /// <summary>
    /// The device's picture as an element. Photos sit in a rounded frame; transparent PNGs the user picked
    /// stand on a soft spotlight; without a picture a neutral icon plate is shown.
    /// </summary>
    public static FrameworkElement Visual(DeviceInfo d, double height, double radius = 22, bool compact = false)
    {
        var host = new Grid { Height = height };
        if (!compact)
            host.Children.Add(new Border { CornerRadius = new CornerRadius(radius), Background = new RadialGradientBrush(Color.FromArgb(30, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)) { RadiusX = 0.55, RadiusY = 0.6 } });
        var img = new Image
        {
            Source = new System.Windows.Media.Imaging.BitmapImage(new Uri(d.Illustration)), Stretch = Stretch.Uniform,
            Margin = new Thickness(compact ? 0 : height * 0.1),
            Effect = compact || AppSettings.Current.ReduceEffects ? null : new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 30, ShadowDepth = 12, Direction = 270, Opacity = 0.6, Color = Colors.Black },
        };
        host.Children.Add(img);
        if (Kind(d) == ArtKind.Custom) _ = Fill();
        return host;

        async Task Fill()
        {
            var file = await FileAsync(d);
            var bmp = file is null ? null : await ImageCache.LoadAsync(file, (int)(height * 2.4));
            if (bmp is not null) img.Source = bmp;
        }
    }

    static Border Neutral(DeviceInfo d, double height, double radius, bool compact)
    {
        var glyph = new TextBlock
        {
            Text = d.Glyph,
            FontFamily = Ui.Res<FontFamily>("IconFont"),
            FontSize = Math.Max(16, height * (compact ? 0.42 : 0.26)),
            Foreground = new SolidColorBrush(Color.FromArgb(compact ? (byte)220 : (byte)150, 244, 244, 245)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        return new Border
        {
            CornerRadius = new CornerRadius(radius),
            Background = new RadialGradientBrush(Color.FromRgb(30, 30, 34), Color.FromRgb(17, 17, 19)) { RadiusX = 0.75, RadiusY = 0.75, Center = new Point(0.5, 0.35), GradientOrigin = new Point(0.5, 0.3) },
            Child = glyph,
        };
    }
}
