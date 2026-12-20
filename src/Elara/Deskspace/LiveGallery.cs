using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using Elara.Core;

namespace Elara.Deskspace;

public sealed record LiveVideo(string Title, string Author, string License, string PageUrl, string PosterUrl, string VideoUrl, int Width, int Height, double Seconds)
{
    public string FileName => Regex.Replace(Title, @"[^\w\- ]+", "").Trim() is { Length: > 0 } n ? n[..Math.Min(n.Length, 70)] + ".mp4" : "video.mp4";
}

/// <summary>
/// Free video wallpapers from Wikimedia Commons: real timelapses and footage under free licenses, credited to
/// their authors. Videos come as 1080p VP9 WebM, which Windows 10 and 11 play with the VP9 Video Extensions.
/// </summary>
public static class LiveGallery
{
    public static readonly (string Name, string Query)[] Topics =
    [
        ("Sky", "clouds timelapse"),
        ("Aurora", "aurora borealis"),
        ("Night sky", "milky way"),
        ("Ocean", "sea waves"),
        ("Nature", "waterfall"),
        ("Forest", "forest"),
        ("Space", "ISS earth"),
        ("Cities", "city timelapse"),
    ];

    static readonly HttpClient Http = Create();
    static readonly Dictionary<string, List<LiveVideo>> Cache = [];

    static HttpClient Create()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Elara/" + UpdateManager.Current.ToString(3) + " (https://github.com/dgzadasz/Elara)");
        return c;
    }

    public static string Folder
    {
        get
        {
            var p = Path.Combine(AppPaths.Wallpapers, "animated");
            Directory.CreateDirectory(p);
            return p;
        }
    }

    public static async Task<List<LiveVideo>> SearchAsync(string query)
    {
        if (Cache.TryGetValue(query, out var hit)) return hit;
        var url = "https://commons.wikimedia.org/w/api.php?action=query&format=json&generator=search&gsrnamespace=6&gsrlimit=40" +
                  "&gsrsearch=" + Uri.EscapeDataString("filetype:video " + query) +
                  "&prop=videoinfo&viprop=url|size|derivatives|extmetadata&viurlwidth=640";
        // Commons' search answers "too busy" now and then; a short wait is enough
        JsonDocument doc = null!;
        for (int attempt = 0; ; attempt++)
        {
            doc = JsonDocument.Parse(await Http.GetStringAsync(url));
            if (!doc.RootElement.TryGetProperty("error", out var err)) break;
            var code = err.TryGetProperty("code", out var c) ? c.GetString() : "";
            doc.Dispose();
            if (attempt >= 3) throw new HttpRequestException($"Wikimedia Commons: {code}");
            await Task.Delay(1500 * (attempt + 1));
        }
        using var docScope = doc;
        var list = new List<LiveVideo>();
        if (doc.RootElement.TryGetProperty("query", out var q) && q.TryGetProperty("pages", out var pages))
        {
            foreach (var page in pages.EnumerateObject().Select(p => p.Value).OrderBy(p => p.TryGetProperty("index", out var i) ? i.GetInt32() : 0))
            {
                if (!page.TryGetProperty("videoinfo", out var vis) || vis.GetArrayLength() == 0) continue;
                var v = vis[0];
                int w = v.TryGetProperty("width", out var we) ? we.GetInt32() : 0, h = v.TryGetProperty("height", out var he) ? he.GetInt32() : 0;
                double secs = v.TryGetProperty("duration", out var du) ? du.GetDouble() : 0;
                // landscape, at least 720p, long enough to loop nicely and not huge
                if (w < 1280 || h < 700 || w < h * 1.3 || secs < 6 || secs > 600) continue;
                string? video = null;
                if (v.TryGetProperty("derivatives", out var ders))
                {
                    var keys = ders.EnumerateArray().Where(d => d.TryGetProperty("transcodekey", out _))
                        .GroupBy(d => d.GetProperty("transcodekey").GetString()!)
                        .ToDictionary(g => g.Key, g => g.First().GetProperty("src").GetString()!);
                    video = keys.GetValueOrDefault("1080p.vp9.webm") ?? keys.GetValueOrDefault("720p.vp9.webm");
                }
                if (video is null) continue;
                var poster = v.TryGetProperty("thumburl", out var tu) ? tu.GetString() ?? "" : "";
                var meta = v.TryGetProperty("extmetadata", out var em) ? em : default;
                string Meta(string key) => meta.ValueKind == JsonValueKind.Object && meta.TryGetProperty(key, out var m) && m.TryGetProperty("value", out var val)
                    ? Regex.Replace(val.GetString() ?? "", "<.*?>", "").Trim() : "";
                var title = Path.GetFileNameWithoutExtension(page.GetProperty("title").GetString()!.Replace("File:", ""));
                var author = Meta("Artist");
                if (author.Length > 60) author = author[..60] + "…";
                list.Add(new LiveVideo(title, author, Meta("LicenseShortName"), v.GetProperty("descriptionurl").GetString() ?? "", poster, video, w, h, secs));
            }
        }
        if (list.Count > 0) Cache[query] = list;
        Log.Info($"live gallery '{query}': {list.Count} usable videos");
        return list;
    }

    public static string LocalPath(LiveVideo v) => Path.Combine(Folder, v.FileName);

    /// <summary>Downloads the video into the ELARA wallpaper folder and returns where it is.</summary>
    public static async Task<string> DownloadAsync(LiveVideo v, IProgress<double>? progress = null)
    {
        var target = LocalPath(v);
        if (File.Exists(target)) return target;
        var temp = target + ".part";
        using (var resp = await Http.GetAsync(v.VideoUrl, HttpCompletionOption.ResponseHeadersRead))
        {
            resp.EnsureSuccessStatusCode();
            var total = resp.Content.Headers.ContentLength ?? 0;
            await using var src = await resp.Content.ReadAsStreamAsync();
            await using var dst = File.Create(temp);
            var buf = new byte[81920];
            long done = 0;
            int n;
            while ((n = await src.ReadAsync(buf)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n));
                done += n;
                if (total > 0) progress?.Report((double)done / total / 2);
            }
        }
        // a real WebM file starts with the EBML header
        var head = new byte[4];
        using (var fs = File.OpenRead(temp)) fs.ReadExactly(head);
        if (head[0] != 0x1A || head[1] != 0x45 || head[2] != 0xDF || head[3] != 0xA3) { File.Delete(temp); throw new InvalidDataException("not a video"); }
        // Windows' video player can't open WebM, so it is turned into an MP4 once, by Windows itself
        var webm = Path.ChangeExtension(target, ".src.webm");
        File.Move(temp, webm, true);
        try { await ConvertAsync(webm, target, progress is null ? null : new Progress<double>(p => progress.Report(0.5 + p / 2)), v.Width, v.Height); }
        finally { _ = DeleteLaterAsync(webm); }
        File.WriteAllText(target + ".txt", $"{v.Title}\n{v.Author}\n{v.License}\n{v.PageUrl}\n");
        Log.Info($"downloaded animated wallpaper {v.PageUrl}");
        return target;
    }

    /// <summary>Windows keeps the source open for a moment after converting; leftovers are swept on the next start too.</summary>
    static async Task DeleteLaterAsync(string file)
    {
        for (int i = 0; i < 10 && File.Exists(file); i++)
        {
            try { File.Delete(file); }
            catch (IOException) { GC.Collect(); await Task.Delay(1000); }
        }
    }

    public static void SweepLeftovers()
    {
        try
        {
            foreach (var f in Directory.EnumerateFiles(Folder).Where(f => f.EndsWith(".src.webm") || f.EndsWith(".part")))
                try { File.Delete(f); } catch { }
        }
        catch { }
    }

    /// <summary>Formats WPF's player can't open (WebM, MKV) are converted to H.264 MP4 with Windows' own encoder.</summary>
    public static bool NeedsConversion(string file) => Path.GetExtension(file).ToLowerInvariant() is ".webm" or ".mkv";

    public static async Task ConvertAsync(string source, string target, IProgress<double>? progress = null, int knownWidth = 0, int knownHeight = 0)
    {
        source = Path.GetFullPath(source);
        target = Path.GetFullPath(target);
        var src = await Windows.Storage.StorageFile.GetFileFromPathAsync(source);
        File.WriteAllBytes(target, []);
        var dst = await Windows.Storage.StorageFile.GetFileFromPathAsync(target);
        var props = await src.Properties.GetVideoPropertiesAsync();
        uint srcW = props.Width > 0 ? props.Width : (uint)knownWidth, srcH = props.Height > 0 ? props.Height : (uint)knownHeight;
        var profile = Windows.Media.MediaProperties.MediaEncodingProfile.CreateMp4(
            srcH >= 1000 ? Windows.Media.MediaProperties.VideoEncodingQuality.HD1080p : Windows.Media.MediaProperties.VideoEncodingQuality.HD720p);
        profile.Audio = null;
        if (srcW > 0 && srcH > 0)
        {
            // keep the original shape instead of forcing 16:9
            var h = Math.Min(srcH, 1080u);
            profile.Video!.Height = h & ~1u;
            profile.Video.Width = (uint)(srcW * (double)h / srcH) & ~1u;
        }
        // about 6 Mbit/s at 1080p: sharp for a wallpaper, around 45 MB a minute
        profile.Video!.Bitrate = (uint)Math.Clamp(profile.Video.Width * profile.Video.Height * 3.0, 1_000_000, 8_000_000);
        Log.Info($"converting {srcW}x{srcH} to {profile.Video.Width}x{profile.Video.Height} at {profile.Video.Bitrate / 1000} kbit/s");
        var transcoder = new Windows.Media.Transcoding.MediaTranscoder { HardwareAccelerationEnabled = true };
        var prepared = await transcoder.PrepareFileTranscodeAsync(src, dst, profile);
        if (!prepared.CanTranscode)
        {
            File.Delete(target);
            throw new InvalidDataException($"Windows can't convert this video ({prepared.FailureReason}). Install the free VP9 Video Extensions from the Microsoft Store.");
        }
        var op = prepared.TranscodeAsync();
        if (progress is not null) op.Progress = (_, p) => progress.Report(p / 100);
        try { await op; }
        catch { File.Delete(target); throw; }
        Log.Info($"converted {Path.GetFileName(source)} to MP4");
    }

    public static async Task<string> ImportAsync(string file, IProgress<double>? progress = null)
    {
        if (!NeedsConversion(file)) return file;
        var target = Path.Combine(Folder, Path.GetFileNameWithoutExtension(file) + ".mp4");
        if (!File.Exists(target)) await ConvertAsync(file, target, progress);
        return target;
    }

    // ---- Wallpaper Engine (only for people who already own it) -----------------------------

    /// <summary>Video wallpapers the user already subscribed to in Wallpaper Engine. Scene and web wallpapers only run inside Wallpaper Engine.</summary>
    public static List<(string Title, string File)> WallpaperEngineVideos()
    {
        var found = new List<(string, string)>();
        foreach (var lib in SteamLibraries())
        {
            var root = Path.Combine(lib, "steamapps", "workshop", "content", "431960");
            if (!Directory.Exists(root)) continue;
            foreach (var dir in Directory.EnumerateDirectories(root))
            {
                try
                {
                    var proj = Path.Combine(dir, "project.json");
                    if (!File.Exists(proj)) continue;
                    using var doc = JsonDocument.Parse(File.ReadAllText(proj), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
                    var r = doc.RootElement;
                    if (!r.TryGetProperty("type", out var t) || !string.Equals(t.GetString(), "video", StringComparison.OrdinalIgnoreCase)) continue;
                    var file = r.TryGetProperty("file", out var f) ? Path.Combine(dir, f.GetString() ?? "") : "";
                    if (!File.Exists(file) || !AnimatedWallpaper.IsAnimated(file)) continue;
                    found.Add((r.TryGetProperty("title", out var ti) ? ti.GetString() ?? Path.GetFileName(dir) : Path.GetFileName(dir), file));
                }
                catch { }
            }
        }
        return found;
    }

    static IEnumerable<string> SteamLibraries()
    {
        var steam = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        if (steam is null) yield break;
        steam = steam.Replace('/', '\\');
        yield return steam;
        var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdf)) yield break;
        foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s*\"([^\"]+)\""))
        {
            var p = m.Groups[1].Value.Replace(@"\\", @"\");
            if (!p.Equals(steam, StringComparison.OrdinalIgnoreCase)) yield return p;
        }
    }
}
