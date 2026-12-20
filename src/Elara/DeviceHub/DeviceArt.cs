using System.Windows.Media;
using System.Windows.Media.Imaging;
using Elara.Core;
using Elara.UI;

namespace Elara.DeviceHub;

/// <summary>
/// Picture shown for a device: the user's own transparent PNG when they chose one,
/// otherwise ELARA's illustration for the category.
/// </summary>
public static class DeviceArt
{
    public static ImageSource For(DeviceInfo d, int width)
    {
        if (AppSettings.Current.DeviceImages.TryGetValue(ImageKey(d), out var path) && ImageCache.Load(path, width) is { } custom)
            return custom;
        return new BitmapImage(new Uri(d.Illustration));
    }

    public static bool HasCustom(DeviceInfo d) => AppSettings.Current.DeviceImages.ContainsKey(ImageKey(d));

    /// <summary>Same model, same picture: keyed by VID/PID when known, otherwise by name.</summary>
    static string ImageKey(DeviceInfo d) => d.Vid.Length > 0 ? $"{d.Vid}:{d.Pid}" : d.Name.ToUpperInvariant();

    public static void SetCustom(DeviceInfo d, string file)
    {
        var target = Path.Combine(AppPaths.DeviceImages, $"{ImageKey(d).Replace(':', '_')}-{DateTime.Now:yyyyMMddHHmmss}{Path.GetExtension(file).ToLowerInvariant()}");
        File.Copy(file, target, true);
        AppSettings.Current.DeviceImages[ImageKey(d)] = target;
        AppSettings.Current.Save();
        Log.Info($"custom image for {d.Name}: {target}");
    }

    public static void Reset(DeviceInfo d)
    {
        if (AppSettings.Current.DeviceImages.Remove(ImageKey(d), out var old))
        {
            try { File.Delete(old); } catch { }
            AppSettings.Current.Save();
        }
    }
}
