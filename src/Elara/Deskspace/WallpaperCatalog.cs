using System.Text.Json;
using System.Windows;
using Elara.Core;

namespace Elara.Deskspace;

public sealed class CatalogWallpaper
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Category { get; set; } = "";
    public string Author { get; set; } = "";
    public string License { get; set; } = "";
    public string LicenseUrl { get; set; } = "";
    public string Source { get; set; } = "";
    public string Thumb { get; set; } = "";
    public string Full { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }

    public double Ratio => Height > 0 ? (double)Width / Height : 16 / 9.0;
    public string FavoriteKey => "collection:" + Id;
    public string Credit => $"{Author} · {License}";
    /// <summary>Larger preview from the same Commons thumbnail service.</summary>
    public string Preview => System.Text.RegularExpressions.Regex.Replace(Thumb, @"/\d+px-", "/1600px-");
    public string? LocalFile => File.Exists(LocalPath) ? LocalPath : null;
    public string LocalPath => Path.Combine(WallpaperCatalog.Folder, $"{Id}.jpg");
}

/// <summary>
/// ELARA Collection: real photographs from Wikimedia Commons (Featured and Quality images), each with its
/// author, license and source page. Pictures are downloaded when looked at or set, then kept locally.
/// </summary>
public static class WallpaperCatalog
{
    sealed class File_ { public string Source { get; set; } = ""; public string Generated { get; set; } = ""; public List<CatalogWallpaper> Items { get; set; } = []; }

    static List<CatalogWallpaper>? _items;

    public static string Folder
    {
        get
        {
            var p = Path.Combine(AppPaths.Wallpapers, "collection");
            Directory.CreateDirectory(p);
            return p;
        }
    }

    public static IReadOnlyList<CatalogWallpaper> Items => _items ??= Load();

    public static IEnumerable<string> Categories => Items.Select(i => i.Category).Distinct();

    static List<CatalogWallpaper> Load()
    {
        try
        {
            var res = Application.GetResourceStream(new Uri("pack://application:,,,/Wallpapers/catalog.json"));
            if (res is null) return [];
            using var s = res.Stream;
            var f = JsonSerializer.Deserialize<File_>(s, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            return f?.Items ?? [];
        }
        catch (Exception ex)
        {
            Log.Error("wallpaper catalog unreadable", ex);
            return [];
        }
    }

    public static CatalogWallpaper? ById(string id) => Items.FirstOrDefault(i => i.Id == id);

    public static Task<string?> ThumbAsync(CatalogWallpaper w) => RemoteImages.GetAsync(w.Thumb, "wallpaper-thumbs");
    public static Task<string?> PreviewAsync(CatalogWallpaper w) => RemoteImages.GetAsync(w.Preview, "wallpaper-previews");

    /// <summary>Downloads the full size picture into the wallpapers folder (once) and returns it.</summary>
    public static async Task<string> DownloadAsync(CatalogWallpaper w, IProgress<double>? progress = null)
    {
        if (w.LocalFile is { } done) return done;
        var cached = await RemoteImages.GetAsync(w.Full, "wallpaper-full", progress)
                     ?? throw new InvalidOperationException("The picture could not be downloaded. Check the connection and try again.");
        File.Copy(cached, w.LocalPath, true);
        try { File.Delete(cached); } catch { }
        File.WriteAllText(Path.ChangeExtension(w.LocalPath, ".txt"),
            $"{w.Title}\r\nPhoto: {w.Author}\r\nLicense: {w.License} {w.LicenseUrl}\r\nSource: {w.Source}\r\n");
        Log.Info($"collection wallpaper {w.Id} downloaded");
        return w.LocalPath;
    }
}
