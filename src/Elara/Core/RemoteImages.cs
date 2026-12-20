using System.Collections.Concurrent;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;

namespace Elara.Core;

/// <summary>
/// Downloads pictures once and keeps them on disk. Every file is checked to be a real image before it is
/// kept, so a broken download or an error page never ends up shown as a picture. Offline, cached files still work.
/// </summary>
public static class RemoteImages
{
    const long MaxBytes = 40L * 1024 * 1024;
    static readonly HttpClient Http = Create();
    static readonly ConcurrentDictionary<string, Task<string?>> Pending = new();
    static readonly SemaphoreSlim Gate = new(4);

    static HttpClient Create()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Elara/" + UpdateManager.Current.ToString(3) + " (https://github.com/dgzadasz/Elara)");
        return c;
    }

    public static string CacheFolder(string name)
    {
        var p = Path.Combine(AppPaths.Root, "cache", name);
        Directory.CreateDirectory(p);
        return p;
    }

    public static string PathFor(string url, string folder)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..20].ToLowerInvariant();
        var ext = Path.GetExtension(new Uri(url).AbsolutePath).ToLowerInvariant();
        if (ext is not (".jpg" or ".jpeg" or ".png" or ".webp")) ext = ".jpg";
        return Path.Combine(CacheFolder(folder), hash + ext);
    }

    public static string? Cached(string url, string folder)
    {
        var p = PathFor(url, folder);
        return File.Exists(p) ? p : null;
    }

    /// <returns>The local file, or null when it could not be fetched (offline, removed, not an image).</returns>
    public static Task<string?> GetAsync(string url, string folder, IProgress<double>? progress = null)
    {
        if (Cached(url, folder) is { } hit) return Task.FromResult<string?>(hit);
        return Pending.GetOrAdd(url + "|" + folder, _ => FetchAsync(url, folder, progress).ContinueWith(t =>
        {
            Pending.TryRemove(url + "|" + folder, out var _);
            return t.IsCompletedSuccessfully ? t.Result : null;
        }));
    }

    static async Task<string?> FetchAsync(string url, string folder, IProgress<double>? progress)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return null;
        var target = PathFor(url, folder);
        var temp = target + ".part";
        await Gate.WaitAsync();
        try
        {
            using var resp = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
            if (!resp.IsSuccessStatusCode) { Log.Warn($"image {resp.StatusCode}: {url}"); return null; }
            var type = resp.Content.Headers.ContentType?.MediaType ?? "";
            if (!type.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) { Log.Warn($"not an image ({type}): {url}"); return null; }
            var total = resp.Content.Headers.ContentLength ?? 0;
            if (total > MaxBytes) return null;

            await using (var src = await resp.Content.ReadAsStreamAsync())
            await using (var dst = File.Create(temp))
            {
                var buf = new byte[81920];
                long read = 0;
                int n;
                while ((n = await src.ReadAsync(buf)) > 0)
                {
                    read += n;
                    if (read > MaxBytes) throw new IOException("Image is too large.");
                    await dst.WriteAsync(buf.AsMemory(0, n));
                    if (total > 0) progress?.Report((double)read / total);
                }
            }
            if (!IsImage(temp)) { File.Delete(temp); Log.Warn($"downloaded file is not a readable image: {url}"); return null; }
            File.Move(temp, target, true);
            return target;
        }
        catch (Exception ex)
        {
            Log.Warn($"image download failed: {url} :: {ex.Message}");
            try { File.Delete(temp); } catch { }
            return null;
        }
        finally { Gate.Release(); }
    }

    public static bool IsImage(string file)
    {
        try
        {
            using var fs = File.OpenRead(file);
            var frame = BitmapFrame.Create(fs, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            return frame.PixelWidth > 16 && frame.PixelHeight > 16;
        }
        catch { return false; }
    }
}
