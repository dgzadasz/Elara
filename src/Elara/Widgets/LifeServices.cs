using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Elara.Core;
using Windows.Media.Control;

namespace Elara.Widgets;

// ---- Quick Launch ---------------------------------------------------------------------

public sealed record InstalledApp(string Name, string Path);

/// <summary>The apps in the Start menu, the same list Windows shows under All apps.</summary>
public static class StartMenuApps
{
    static List<InstalledApp>? _cache;

    public static List<InstalledApp> All()
    {
        if (_cache is not null) return _cache;
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
        };
        var skip = new[] { "uninstall", "desinstalar", "readme", "help", "ajuda", "website", "manual", "license", "release notes" };
        var list = new List<InstalledApp>();
        foreach (var root in roots.Where(Directory.Exists))
        {
            try
            {
                foreach (var f in Directory.EnumerateFiles(root, "*.lnk", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
                {
                    var name = System.IO.Path.GetFileNameWithoutExtension(f);
                    if (skip.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase))) continue;
                    list.Add(new(name, f));
                }
            }
            catch (Exception ex) { Log.Warn($"start menu: {ex.Message}"); }
        }
        return _cache = list.GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static void Refresh() => _cache = null;

    public static string NameOf(string path) => System.IO.Path.GetFileNameWithoutExtension(path);

    public static void Launch(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) { Notifications.Post("Widgets", "Could not open the app", ex.Message); }
    }

    // icons through the shell, the same ones Explorer shows

    static readonly Dictionary<string, ImageSource?> Icons = new(StringComparer.OrdinalIgnoreCase);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEINFO { public IntPtr hIcon; public int iIcon; public uint dwAttributes; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO info, uint size, uint flags);
    [DllImport("shell32.dll")] static extern int SHGetImageList(int list, ref Guid riid, out IntPtr ppv);
    [DllImport("comctl32.dll")] static extern IntPtr ImageList_GetIcon(IntPtr list, int i, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

    public static ImageSource? Icon(string path)
    {
        if (Icons.TryGetValue(path, out var cached)) return cached;
        ImageSource? img = null;
        try
        {
            var info = new SHFILEINFO();
            if (SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), 0x4000 /* SYSICONINDEX */) != IntPtr.Zero)
            {
                var iid = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950"); // IImageList
                IntPtr hIcon = IntPtr.Zero;
                if (SHGetImageList(0x2 /* SHIL_EXTRALARGE, 48 px */, ref iid, out var list) == 0) hIcon = ImageList_GetIcon(list, info.iIcon, 0x1);
                if (hIcon != IntPtr.Zero)
                {
                    img = Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    img.Freeze();
                    DestroyIcon(hIcon);
                }
            }
        }
        catch (Exception ex) { Log.Warn($"icon {path}: {ex.Message}"); }
        Icons[path] = img;
        return img;
    }
}

// ---- Weather (Open-Meteo: free, no account, no key) -----------------------------------

public sealed record Place(string Name, string Region, double Latitude, double Longitude)
{
    public string Label => string.IsNullOrEmpty(Region) ? Name : $"{Name}, {Region}";
}

public sealed record DayForecast(DateTime Date, double Max, double Min, int Code);
public sealed record Forecast(double Temperature, double Feels, int Humidity, double Wind, int Code, bool IsDay, List<DayForecast> Days, DateTime Fetched);

public static class WeatherService
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    static readonly Dictionary<string, Forecast> Cache = [];

    static WeatherService() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("Elara");

    public static async Task<List<Place>> SearchAsync(string text)
    {
        var lang = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        var url = $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(text.Trim())}&count=6&language={lang}&format=json";
        using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
        var list = new List<Place>();
        if (doc.RootElement.TryGetProperty("results", out var results))
            foreach (var r in results.EnumerateArray())
            {
                string S(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                var region = string.Join(", ", new[] { S("admin1"), S("country") }.Where(x => x.Length > 0));
                list.Add(new(S("name"), region, r.GetProperty("latitude").GetDouble(), r.GetProperty("longitude").GetDouble()));
            }
        return list;
    }

    public static async Task<Forecast?> GetAsync(double lat, double lon, bool fahrenheit)
    {
        var key = $"{lat:0.###},{lon:0.###},{fahrenheit}";
        if (Cache.TryGetValue(key, out var hit) && DateTime.Now - hit.Fetched < TimeSpan.FromMinutes(20)) return hit;
        var inv = CultureInfo.InvariantCulture;
        var url = string.Format(inv,
            "https://api.open-meteo.com/v1/forecast?latitude={0:0.####}&longitude={1:0.####}&current=temperature_2m,apparent_temperature,relative_humidity_2m,wind_speed_10m,weather_code,is_day&daily=temperature_2m_max,temperature_2m_min,weather_code&timezone=auto&forecast_days=4{2}",
            lat, lon, fahrenheit ? "&temperature_unit=fahrenheit&wind_speed_unit=mph" : "");
        try
        {
            using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
            var c = doc.RootElement.GetProperty("current");
            var d = doc.RootElement.GetProperty("daily");
            var days = new List<DayForecast>();
            var times = d.GetProperty("time").EnumerateArray().ToList();
            for (int i = 0; i < times.Count; i++)
                days.Add(new(DateTime.Parse(times[i].GetString()!, inv), d.GetProperty("temperature_2m_max")[i].GetDouble(),
                    d.GetProperty("temperature_2m_min")[i].GetDouble(), d.GetProperty("weather_code")[i].GetInt32()));
            var f = new Forecast(c.GetProperty("temperature_2m").GetDouble(), c.GetProperty("apparent_temperature").GetDouble(),
                c.GetProperty("relative_humidity_2m").GetInt32(), c.GetProperty("wind_speed_10m").GetDouble(),
                c.GetProperty("weather_code").GetInt32(), c.GetProperty("is_day").GetInt32() == 1, days, DateTime.Now);
            Cache[key] = f;
            return f;
        }
        catch (Exception ex) { Log.Warn($"weather: {ex.Message}"); return hit; }
    }

    /// <summary>WMO weather code to a short description and a Segoe Fluent icon.</summary>
    public static (string Text, string Glyph) Describe(int code, bool day = true) => code switch
    {
        0 => ("Clear", day ? "\uE706" : "\uE708"),
        1 or 2 => ("Partly cloudy", day ? "\uE9BB" : "\uE9BC"),
        3 => ("Cloudy", "\uE753"),
        45 or 48 => ("Fog", "\uE9CB"),
        51 or 53 or 55 or 56 or 57 => ("Drizzle", "\uE9C4"),
        61 or 63 or 66 => ("Rain", "\uE9C4"),
        65 or 67 or 80 or 81 or 82 => ("Heavy rain", "\uE9C6"),
        71 or 73 or 75 or 77 or 85 or 86 => ("Snow", "\uE9C8"),
        95 or 96 or 99 => ("Thunderstorm", "\uE9C6"),
        _ => ("Weather", "\uE9CA"),
    };
}

// ---- Music (Windows' media controls: Spotify, browsers, any player that shows in the volume flyout) ----

public sealed record NowPlaying(string Title, string Artist, string App, bool Playing, ImageSource? Cover, TimeSpan Position, TimeSpan Duration);

public static class MediaService
{
    static GlobalSystemMediaTransportControlsSessionManager? _manager;
    static GlobalSystemMediaTransportControlsSession? _session;
    static int _users;
    static string _coverKey = "";
    static ImageSource? _cover;
    public static NowPlaying? Current { get; private set; }
    public static event Action? Changed;

    public static async void Acquire()
    {
        if (++_users > 1) { Changed?.Invoke(); return; }
        try
        {
            _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _manager.CurrentSessionChanged += OnSessionChanged;
            Attach(_manager.GetCurrentSession());
        }
        catch (Exception ex) { Log.Warn($"media session: {ex.Message}"); }
    }

    public static void Release()
    {
        if (--_users > 0) return;
        _users = 0;
        if (_manager is not null) _manager.CurrentSessionChanged -= OnSessionChanged;
        Attach(null);
    }

    static void OnSessionChanged(GlobalSystemMediaTransportControlsSessionManager m, CurrentSessionChangedEventArgs e) => Attach(m.GetCurrentSession());

    static void Attach(GlobalSystemMediaTransportControlsSession? s)
    {
        if (_session is not null)
        {
            _session.MediaPropertiesChanged -= OnProps;
            _session.PlaybackInfoChanged -= OnPlayback;
            _session.TimelinePropertiesChanged -= OnTimeline;
        }
        _session = s;
        if (s is not null)
        {
            s.MediaPropertiesChanged += OnProps;
            s.PlaybackInfoChanged += OnPlayback;
            s.TimelinePropertiesChanged += OnTimeline;
        }
        _ = UpdateAsync();
    }

    static void OnProps(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) => _ = UpdateAsync();
    static void OnPlayback(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e) => _ = UpdateAsync();
    static void OnTimeline(GlobalSystemMediaTransportControlsSession s, TimelinePropertiesChangedEventArgs e) => _ = UpdateAsync();

    static async Task UpdateAsync()
    {
        var s = _session;
        NowPlaying? now = null;
        if (s is not null)
        {
            try
            {
                var props = await s.TryGetMediaPropertiesAsync();
                var info = s.GetPlaybackInfo();
                var tl = s.GetTimelineProperties();
                var key = $"{props.Title}|{props.Artist}|{props.AlbumTitle}";
                if (key != _coverKey)
                {
                    _coverKey = key;
                    _cover = await ReadCover(props.Thumbnail);
                }
                var position = tl.Position;
                bool playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                if (playing && tl.LastUpdatedTime.Year > 2000) position += DateTimeOffset.Now - tl.LastUpdatedTime;
                now = new NowPlaying(props.Title ?? "", props.Artist ?? "", AppName(s.SourceAppUserModelId), playing, _cover, position, tl.EndTime - tl.StartTime);
            }
            catch (Exception ex) { Log.Warn($"media update: {ex.Message}"); }
        }
        Application.Current?.Dispatcher.BeginInvoke(() => { Current = now; Changed?.Invoke(); });
    }

    static async Task<ImageSource?> ReadCover(Windows.Storage.Streams.IRandomAccessStreamReference? thumb)
    {
        if (thumb is null) return null;
        try
        {
            using var ras = await thumb.OpenReadAsync();
            using var stream = ras.AsStreamForRead();
            var ms = new MemoryStream();
            await stream.CopyToAsync(ms);
            ms.Position = 0;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 160;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    static string AppName(string id)
    {
        if (string.IsNullOrEmpty(id)) return "";
        var name = id.Split('!')[0];
        name = System.IO.Path.GetFileNameWithoutExtension(name.Contains('_') && !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name.Split('_')[0].Split('.').Last() : name);
        return name.Length == 0 ? id : char.ToUpper(name[0]) + name[1..];
    }

    public static async void PlayPause() { try { if (_session is not null) await _session.TryTogglePlayPauseAsync(); } catch { } }
    public static async void Next() { try { if (_session is not null) await _session.TrySkipNextAsync(); } catch { } }
    public static async void Previous() { try { if (_session is not null) await _session.TrySkipPreviousAsync(); } catch { } }

    /// <summary>Asks again for the timeline, so the progress bar keeps moving between player events.</summary>
    public static void Poll() => _ = UpdateAsync();
}

/// <summary>elara --widgets-test &lt;file&gt;: checks the Quick Launch, Weather and Music sources without opening a window.</summary>
public static class LifeServicesTest
{
    public static string Run()
    {
        var sb = new System.Text.StringBuilder();
        var apps = StartMenuApps.All();
        sb.AppendLine($"start menu apps: {apps.Count}; icons for first 5: {string.Join(", ", apps.Take(5).Select(a => $"{a.Name}={(StartMenuApps.Icon(a.Path) is null ? "none" : "ok")}"))}");
        try
        {
            var places = Task.Run(() => WeatherService.SearchAsync("Lisboa")).GetAwaiter().GetResult();
            sb.AppendLine($"city search: {string.Join(" | ", places.Take(3).Select(p => p.Label))}");
            if (places.FirstOrDefault() is { } p)
            {
                var f = Task.Run(() => WeatherService.GetAsync(p.Latitude, p.Longitude, false)).GetAwaiter().GetResult();
                sb.AppendLine(f is null ? "forecast: none" : $"forecast: {f.Temperature}° feels {f.Feels}° {f.Humidity}% {WeatherService.Describe(f.Code, f.IsDay).Text}; days {string.Join(", ", f.Days.Select(d => $"{d.Date:dd/MM} {d.Max}/{d.Min}"))}");
            }
        }
        catch (Exception ex) { sb.AppendLine($"weather failed: {ex.Message}"); }
        foreach (var (name, query) in Elara.Deskspace.LiveGallery.Topics)
        {
            try { sb.AppendLine($"gallery {name}: {Task.Run(() => Elara.Deskspace.LiveGallery.SearchAsync(query)).GetAwaiter().GetResult().Count} videos"); }
            catch (Exception ex) { sb.AppendLine($"gallery {name} failed: {ex.Message}"); }
        }
        if (Environment.GetEnvironmentVariable("ELARA_TEST_DOWNLOAD") == "1")
        {
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var v = Task.Run(() => Elara.Deskspace.LiveGallery.SearchAsync(Elara.Deskspace.LiveGallery.Topics[3].Query)).GetAwaiter().GetResult().OrderBy(x => x.Seconds).First();
                var file = Task.Run(() => Elara.Deskspace.LiveGallery.DownloadAsync(v)).GetAwaiter().GetResult();
                sb.AppendLine($"downloaded '{v.Title}' {v.Width}x{v.Height} {v.Seconds:0}s by {v.Author} ({v.License}) -> {new FileInfo(file).Length / 1024} KB in {sw.Elapsed.TotalSeconds:0}s: {file}");
            }
            catch (Exception ex) { sb.AppendLine($"download failed: {ex.Message}"); }
        }
        sb.AppendLine($"wallpaper engine videos: {Elara.Deskspace.LiveGallery.WallpaperEngineVideos().Count}");
        try
        {
            var m = Task.Run(async () => await GlobalSystemMediaTransportControlsSessionManager.RequestAsync()).GetAwaiter().GetResult();
            var s = m.GetCurrentSession();
            if (s is null) sb.AppendLine("media: no session");
            else
            {
                var props = Task.Run(async () => await s.TryGetMediaPropertiesAsync()).GetAwaiter().GetResult();
                sb.AppendLine($"media: app {s.SourceAppUserModelId}, status {s.GetPlaybackInfo().PlaybackStatus}, title length {props.Title?.Length ?? 0}, has cover {props.Thumbnail is not null}");
            }
        }
        catch (Exception ex) { sb.AppendLine($"media failed: {ex.Message}"); }
        return sb.ToString();
    }
}
