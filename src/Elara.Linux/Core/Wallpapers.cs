using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Media.Imaging;

namespace Elara.Core;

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
    public string Preview => Regex.Replace(Thumb, @"/\d+px-", "/1600px-");
    public string FavoriteKey => "collection:" + Id;
    public string LocalPath => Path.Combine(Paths.Dir(Path.Combine(Paths.Wallpapers, "collection")), Id + ".jpg");
}

/// <summary>Downloads images into ~/.cache/elara, https only, checked to really be an image.</summary>
public static class RemoteImages
{
    static readonly HttpClient Http = MakeClient();

    static HttpClient MakeClient()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd($"Elara/{AppInfo.V} (+https://github.com/dgzadasz/Elara)");
        return h;
    }

    public static string PathFor(string url, string folder)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..24].ToLowerInvariant();
        return Path.Combine(Paths.Dir(Path.Combine(Paths.Cache, folder)), hash + ".img");
    }

    public static string? Cached(string url, string folder) => File.Exists(PathFor(url, folder)) ? PathFor(url, folder) : null;

    public static async Task<string?> GetAsync(string url, string folder, IProgress<double>? progress = null, string? target = null)
    {
        var path = target ?? PathFor(url, folder);
        if (File.Exists(path)) return path;
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            using var res = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
            if (!res.IsSuccessStatusCode || res.Content.Headers.ContentType?.MediaType?.StartsWith("image/") != true) return null;
            var total = res.Content.Headers.ContentLength ?? 0;
            if (total > 40_000_000) return null;
            var tmp = path + ".part";
            await using (var src = await res.Content.ReadAsStreamAsync())
            await using (var dst = File.Create(tmp))
            {
                var buf = new byte[81920];
                long done = 0;
                int n;
                while ((n = await src.ReadAsync(buf)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n));
                    done += n;
                    if (done > 40_000_000) throw new InvalidDataException("image too large");
                    if (total > 0) progress?.Report((double)done / total);
                }
            }
            if (!IsImage(tmp)) { File.Delete(tmp); return null; }
            File.Move(tmp, path, true);
            return path;
        }
        catch (Exception ex) { Log.Warn($"image {url}: {ex.Message}"); return null; }
    }

    public static bool IsImage(string file)
    {
        try { using var s = File.OpenRead(file); using var b = Bitmap.DecodeToWidth(s, 16); return b.PixelSize.Width > 0; }
        catch { return false; }
    }
}

public static class Wallpapers
{
    static List<CatalogWallpaper>? _catalog;
    public static List<CatalogWallpaper> Catalog => _catalog ??= Load();

    static List<CatalogWallpaper> Load()
    {
        try
        {
            var doc = JsonDocument.Parse(Res.Text("Wallpapers/catalog.json"));
            return doc.RootElement.GetProperty("items").Deserialize<List<CatalogWallpaper>>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
        }
        catch (Exception ex) { Log.Error("catalog", ex); return []; }
    }

    public static List<string> Categories => Catalog.Select(c => c.Category).Distinct().Order().ToList();

    public static Task<string?> ThumbAsync(CatalogWallpaper w) => RemoteImages.GetAsync(w.Thumb, "wallpaper-thumbs");

    public static async Task<string?> DownloadAsync(CatalogWallpaper w, IProgress<double>? p)
    {
        var path = await RemoteImages.GetAsync(w.Full, "", p, w.LocalPath);
        if (path is not null)
            File.WriteAllText(Path.ChangeExtension(path, ".txt"), $"{w.Title}\nPhoto: {w.Author}\nLicense: {w.License} {w.LicenseUrl}\nSource: {w.Source}\n");
        return path;
    }

    static readonly string[] ImageExt = [".jpg", ".jpeg", ".png", ".webp", ".bmp"];

    public static string LibraryDir => Paths.Dir(Path.Combine(Paths.Wallpapers, "library"));
    public static List<string> Library() => Directory.EnumerateFiles(LibraryDir).Where(f => ImageExt.Contains(Path.GetExtension(f).ToLowerInvariant())).OrderByDescending(File.GetCreationTime).ToList();

    public static string? Import(string file)
    {
        if (!RemoteImages.IsImage(file)) return null;
        var dest = Path.Combine(LibraryDir, Path.GetFileName(file));
        if (File.Exists(dest)) dest = Path.Combine(LibraryDir, $"{Path.GetFileNameWithoutExtension(file)}-{DateTime.Now:HHmmss}{Path.GetExtension(file)}");
        File.Copy(file, dest);
        return dest;
    }

    public static bool Apply(string file)
    {
        var ok = DesktopEnv.SetWallpaper(file);
        if (ok)
        {
            var s = Settings.Current;
            s.History.Remove(file);
            s.History.Insert(0, file);
            if (s.History.Count > 30) s.History.RemoveRange(30, s.History.Count - 30);
            s.Save();
        }
        return ok;
    }

    public static bool IsFavorite(string key) => Settings.Current.Favorites.Contains(key);

    public static void ToggleFavorite(string key)
    {
        var f = Settings.Current.Favorites;
        if (!f.Remove(key)) f.Add(key);
        Settings.Current.Save();
    }
}
