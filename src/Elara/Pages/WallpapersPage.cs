using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Elara.Core;
using Elara.Deskspace;
using Elara.UI;
using Microsoft.Win32;

namespace Elara.Pages;

/// <summary>
/// Wallpaper Studio. The ELARA Collection holds real photographs with their author, license and source;
/// My library holds Windows' own wallpapers and the user's imports.
/// </summary>
public sealed class WallpapersPage : PageBase
{
    static readonly Dictionary<string, double> Ratios = [];

    /// <summary>One picture in the grid, wherever it comes from.</summary>
    sealed record Tile(string Title, string Meta, double Ratio, Func<double, Border> Picture, Action Open, bool Favorite);

    static int _tab = int.TryParse(Environment.GetEnvironmentVariable("ELARA_WALLPAPER_TAB"), out var t) ? t : 0;
    static string _category = "All";
    string _query = "";
    int _limit = 36;
    StackPanel? _results;

    public WallpapersPage() : base("DESKSPACE", "Wallpaper Studio", "Real photographs, credited to the people who took them, and your own images. Click any picture for a closer look.") => Build();

    protected override void Build()
    {
        var bar = new Grid { Margin = new Thickness(0, 0, 0, 22) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition());
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.Children.Add(Ui.Segments(["Collection", "My library", "Favorites", "History", "Animated"], _tab, i => { _tab = i; _limit = 36; Rebuild(); }));

        var search = new TextBox { Style = Ui.Res<Style>("Field"), Text = _query, Width = 260, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 12, 0), ToolTip = "Search by name, place or photographer" };
        search.TextChanged += (_, _) => { _query = search.Text; _limit = 36; RenderResults(); };
        Grid.SetColumn(search, 1);
        bar.Children.Add(search);

        var import = _tab == 4 ? Ui.Ghost("Add video or GIF…", AddAnimated) : Ui.Ghost("Import images…", Import);
        if (_tab == 4) search.Visibility = Visibility.Collapsed;
        Grid.SetColumn(import, 2);
        bar.Children.Add(import);
        Add(bar);

        _results = new StackPanel();
        Add(_results);
        RenderResults();
    }

    void RenderResults()
    {
        if (_results is null) return;
        _results.Children.Clear();
        if (_tab == 4) { RenderAnimated(); return; }
        var q = _query.Trim();

        List<Tile> tiles;
        if (_tab == 0)
        {
            var cats = new List<string> { "All" };
            cats.AddRange(WallpaperCatalog.Categories);
            var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 18) };
            var group = Guid.NewGuid().ToString("N");
            foreach (var c in cats)
            {
                var r = new RadioButton { Content = c, Style = Ui.Res<Style>("Chip"), GroupName = group, IsChecked = c == _category, Margin = new Thickness(0, 0, 6, 8) };
                r.Click += (_, _) => { _category = c; _limit = 36; RenderResults(); };
                chips.Children.Add(r);
            }
            _results.Children.Add(chips);

            var items = WallpaperCatalog.Items.Where(i => _category == "All" || i.Category == _category);
            if (q.Length > 0) items = items.Where(i => i.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || i.Author.Contains(q, StringComparison.OrdinalIgnoreCase) || i.Category.Contains(q, StringComparison.OrdinalIgnoreCase));
            tiles = items.Select(FromCatalog).ToList();
            if (WallpaperCatalog.Items.Count == 0)
            {
                _results.Children.Add(Blocks.Empty("\uEB9F", "The collection is unavailable", "Its list could not be read. Your own images are still in My library."));
                return;
            }
        }
        else
        {
            var all = WallpaperLibrary.All();
            var byPath = all.ToDictionary(w => w.Path, StringComparer.OrdinalIgnoreCase);
            tiles = _tab switch
            {
                2 => AppSettings.Current.FavoriteWallpapers.Select(key => key.StartsWith("collection:")
                        ? WallpaperCatalog.ById(key["collection:".Length..]) is { } c ? FromCatalog(c) : null
                        : byPath.GetValueOrDefault(key) is { } w ? FromFile(w) : null).OfType<Tile>().ToList(),
                3 => AppSettings.Current.WallpaperHistory.Where(File.Exists)
                        .Select(p => FromFile(byPath.GetValueOrDefault(p) ?? new WallpaperItem(p, CollectionTitle(p) ?? Path.GetFileNameWithoutExtension(p), "Collection", "Local"))).ToList(),
                _ => all.Select(FromFile).ToList(),
            };
            if (q.Length > 0) tiles = tiles.Where(t => t.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || t.Meta.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        if (tiles.Count == 0)
        {
            _results.Children.Add(q.Length > 0 ? Blocks.Empty("\uE721", "Nothing matches", "Try another word.") : _tab switch
            {
                2 => Blocks.Empty("\uE734", "No favorites yet", "Open any picture and mark it with the heart. Favorites from the collection and your own images live here together."),
                3 => Blocks.Empty("\uE81C", "No history yet", "Wallpapers you set through ELARA show up here."),
                _ => Blocks.Empty("\uEB9F", "Your library is empty", "Import your own images, or pick one from the collection.", Ui.Primary("Import images…", Import)),
            });
            return;
        }

        var countLine = _tab == 0
            ? $"{tiles.Count} photographs · Wikimedia Commons, free licenses"
            : $"{tiles.Count} image{(tiles.Count == 1 ? "" : "s")}";
        _results.Children.Add(Ui.Text(countLine, "Muted", new Thickness(2, 0, 0, 16)));
        _results.Children.Add(Masonry(tiles.Take(_limit).ToList()));
        if (tiles.Count > _limit)
        {
            var more = Ui.Ghost($"Show more ({tiles.Count - _limit})", () => { _limit += 36; RenderResults(); });
            more.HorizontalAlignment = HorizontalAlignment.Center;
            more.Margin = new Thickness(0, 12, 0, 0);
            _results.Children.Add(more);
        }
    }

    // ---- animated wallpapers --------------------------------------------------------------

    static AnimatedSettings Anim => AppSettings.Current.Animated;

    static void SaveAnim()
    {
        AppSettings.Current.Save();
        AnimatedWallpaper.Apply();
    }

    async void AddAnimated()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Add animated wallpapers", Multiselect = true,
            Filter = "Videos and GIFs|" + string.Join(";", AnimatedWallpaper.Extensions.Select(e => "*" + e)),
        };
        if (dlg.ShowDialog() != true) return;
        foreach (var picked in dlg.FileNames)
        {
            var f = picked;
            if (LiveGallery.NeedsConversion(f))
            {
                Notifications.Post("Wallpapers", "Preparing video", Path.GetFileName(f));
                try { f = await LiveGallery.ImportAsync(f); }
                catch (Exception ex) { Log.Warn($"convert {f}: {ex.Message}"); Notifications.Post("Wallpapers", "Could not use this video", ex.Message); continue; }
            }
            if (!Anim.Library.Contains(f, StringComparer.OrdinalIgnoreCase)) Anim.Library.Add(f);
        }
        if (Anim.Path.Length == 0 && Anim.Library.Count > 0) Anim.Path = Anim.Library[0];
        AppSettings.Current.Save();
        _tab = 4;
        Rebuild();
    }

    static FrameworkElement Rounded(FrameworkElement child, double height, double radius = 22)
    {
        var host = new Border { Height = height, Child = child, Background = Brushes.Black };
        host.SizeChanged += (_, e) => host.Clip = new RectangleGeometry(new Rect(e.NewSize), radius, radius);
        return host;
    }

    void RenderAnimated()
    {
        var a = Anim;
        var files = a.Library.Where(File.Exists).ToList();

        // what is on the desktop now
        var current = a.Path.Length > 0 && File.Exists(a.Path) ? a.Path : null;
        UIElement preview;
        if (current is null)
            preview = Rounded(new Grid { Background = Ui.Brush("Surface2Brush"), Children = { Ui.Text("Add a video or a GIF to begin.", "Muted").Also(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; }) } }, 110);
        else if (current.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
        {
            var gif = new GifPlayer(current, Stretch.UniformToFill);
            gif.Play();
            preview = Rounded(gif.View, 240);
        }
        else
        {
            var me = new MediaElement { Source = new Uri(current), LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, IsMuted = true, Stretch = Stretch.UniformToFill };
            me.Loaded += (_, _) => me.Play();
            me.MediaEnded += (_, _) => { me.Position = TimeSpan.Zero; me.Play(); };
            preview = Rounded(me, 240);
        }

        var head = Ui.Stack(Ui.Text("ANIMATED WALLPAPER", "Label"),
            Ui.Text(current is null ? "Video and GIF wallpapers" : Path.GetFileNameWithoutExtension(current), "PageTitle", new Thickness(0, 8, 0, 0)),
            Ui.Text("Plays behind your desktop icons. It pauses on its own while a game or any app is fullscreen, so it never costs you FPS.", "Muted", new Thickness(0, 6, 0, 16)),
            preview);
        var status = AnimatedWallpaper.Status;
        if (a.Enabled && status.Length > 0) head.Children.Add(Ui.Text(status, "Muted", new Thickness(2, 10, 0, 0)));
        _results.Children.Add(new Border { Style = Ui.Res<Style>("Surface"), Padding = new Thickness(28), Child = head, Margin = new Thickness(0, 0, 0, 10) });
        RenderGallery();

        var group = new StackPanel();
        group.Children.Add(Ui.Setting("Animated wallpaper on", "Turn off to go back to your still wallpaper.",
            Ui.Switch(a.Enabled, v => { a.Enabled = v; SaveAnim(); RenderResults(); }, current is not null)));
        group.Children.Add(Ui.Setting("Pause in fullscreen", "Games, videos and presentations get the whole PC.",
            Ui.Switch(a.PauseFullscreen, v => { a.PauseFullscreen = v; SaveAnim(); })));
        group.Children.Add(Ui.Setting("Pause on battery", "Saves battery on laptops.",
            Ui.Switch(a.PauseOnBattery, v => { a.PauseOnBattery = v; SaveAnim(); })));
        group.Children.Add(Ui.Setting("Sound", "Videos play muted unless you turn this on.",
            Ui.Switch(!a.Muted, v => { a.Muted = !v; SaveAnim(); })));
        group.Children.Add(Ui.Setting("Fit", "Fill crops the edges; Fit shows the whole video.",
            Ui.Segments(["Fill", "Fit"], a.Fit, i => { a.Fit = i; SaveAnim(); }), divider: false));
        _results.Children.Add(Ui.Text("SETTINGS", "Label", new Thickness(4, 8, 0, 10)));
        _results.Children.Add(new Border { Style = Ui.Res<Style>("Group"), Child = group });

        // one choice per monitor
        var monitors = AnimatedWallpaper.Monitors();
        if (monitors.Count > 1)
        {
            _results.Children.Add(Ui.Text("MONITORS", "Label", new Thickness(4, 28, 0, 10)));
            var mg = new StackPanel();
            for (int i = 0; i < monitors.Count; i++)
            {
                var m = monitors[i];
                var options = new List<(string Label, string? Value)> { (Loc.T("Same as the others"), null), (Loc.T("Still wallpaper"), "") };
                options.AddRange(files.Select(f => (Path.GetFileNameWithoutExtension(f), (string?)f)));
                a.PerMonitor.TryGetValue(m.Device, out var chosen);
                var box = new ComboBox { MinWidth = 240, ItemsSource = options.Select(o => o.Label).ToList(), SelectedIndex = Math.Max(0, options.FindIndex(o => o.Value == chosen)) };
                box.SelectionChanged += (_, _) =>
                {
                    var v = options[box.SelectedIndex].Value;
                    if (v is null) a.PerMonitor.Remove(m.Device); else a.PerMonitor[m.Device] = v;
                    SaveAnim();
                };
                mg.Children.Add(Ui.Setting(string.Format(Loc.T("Monitor {0}"), m.Number) + (m.Primary ? " · " + Loc.T("main") : ""), $"{m.Bounds.Width} × {m.Bounds.Height}", box, divider: i < monitors.Count - 1));
            }
            _results.Children.Add(new Border { Style = Ui.Res<Style>("Group"), Child = mg });
        }

        // people who own Wallpaper Engine can bring its video wallpapers along
        var we = LiveGallery.WallpaperEngineVideos().Where(v => !a.Library.Contains(v.File, StringComparer.OrdinalIgnoreCase)).ToList();
        if (we.Count > 0)
        {
            var import = Ui.Primary(string.Format(Loc.T("Import {0} from Wallpaper Engine"), we.Count), () =>
            {
                a.Library.AddRange(we.Select(v => v.File));
                if (a.Path.Length == 0) a.Path = a.Library[0];
                AppSettings.Current.Save();
                RenderResults();
            });
            _results.Children.Add(new Border { Style = Ui.Res<Style>("Group"), Margin = new Thickness(0, 28, 0, 0),
                Child = Ui.Setting("Wallpaper Engine", "Video wallpapers you subscribed to on Steam. Scene and web wallpapers only run inside Wallpaper Engine.", import, divider: false) });
        }

        _results.Children.Add(Ui.Text("YOUR ANIMATED WALLPAPERS", "Label", new Thickness(4, 28, 0, 12)));
        if (files.Count == 0)
        {
            _results.Children.Add(Blocks.Empty("\uE714", "No animated wallpapers yet", "Add MP4, WebM, MKV, MOV, WMV or GIF files. They stay where they are; ELARA only remembers where.", Ui.Primary("Add video or GIF…", AddAnimated)));
            return;
        }
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        foreach (var f in files)
        {
            bool active = f.Equals(a.Path, StringComparison.OrdinalIgnoreCase);
            var thumb = new Image { Source = ShellThumbnail.Get(f), Stretch = Stretch.UniformToFill };
            var pic = Rounded(new Grid { Children = { thumb } }, 170, 18);
            if (active) ((Border)pic).BorderBrush = Ui.Brush("TextBrush");
            var name = Ui.Text(Path.GetFileNameWithoutExtension(f), "Body", new Thickness(4, 10, 4, 0));
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            var meta = Ui.Text(active ? Loc.T("On your desktop") : Path.GetExtension(f).TrimStart('.').ToUpperInvariant(), "Muted", new Thickness(4, 2, 4, 0));
            var use = Ui.Primary(active ? "In use" : "Use", () => { a.Path = f; a.Enabled = true; SaveAnim(); RenderResults(); });
            use.IsEnabled = !active || !a.Enabled;
            var remove = Ui.Ghost("Remove", () =>
            {
                a.Library.Remove(f);
                if (a.Path == f) { a.Path = a.Library.FirstOrDefault(File.Exists) ?? ""; if (a.Path.Length == 0) a.Enabled = false; }
                foreach (var k in a.PerMonitor.Where(kv => kv.Value == f).Select(kv => kv.Key).ToList()) a.PerMonitor.Remove(k);
                SaveAnim();
                RenderResults();
            });
            remove.Margin = new Thickness(8, 0, 0, 0);
            var actions = Ui.Row(use, remove);
            actions.Margin = new Thickness(0, 10, 0, 0);
            grid.Children.Add(new StackPanel { Margin = new Thickness(0, 0, 18, 24), Children = { pic, name, meta, actions } });
        }
        _results.Children.Add(grid);
        _results.Children.Add(Ui.Text("MP4 and MKV play everywhere. WebM needs the free VP9 Video Extensions from the Microsoft Store, which most Windows 11 PCs already have.", "Muted", new Thickness(4, 4, 0, 0)));
    }

    static int _topic;
    static readonly HashSet<string> Downloading = [];

    void RenderGallery()
    {
        var a = Anim;
        _results.Children.Add(Ui.Text("FREE GALLERY", "Label", new Thickness(4, 22, 0, 6)));
        _results.Children.Add(Ui.Text("Real timelapses and footage from Wikimedia Commons, free to use and credited to who made them. One click downloads and applies.", "Muted", new Thickness(4, 0, 0, 14)));
        _results.Children.Add(Ui.Segments(LiveGallery.Topics.Select(t => t.Name).ToArray(), _topic, i => { _topic = i; RenderResults(); }));
        var host = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
        host.Children.Add(Ui.Text("Loading…", "Muted", new Thickness(4, 0, 0, 0)));
        _results.Children.Add(host);
        var topic = _topic;
        _ = LoadGallery(host, topic);
    }

    async Task LoadGallery(StackPanel host, int topic)
    {
        var a = Anim;
        List<LiveVideo> videos;
        try { videos = await LiveGallery.SearchAsync(LiveGallery.Topics[topic].Query); }
        catch (Exception ex)
        {
            Log.Warn($"live gallery: {ex.Message}");
            host.Children.Clear();
            host.Children.Add(Ui.Text("The gallery needs an internet connection.", "Muted", new Thickness(4, 0, 0, 0)));
            return;
        }
        if (topic != _topic) return;
        host.Children.Clear();
        if (videos.Count == 0) { host.Children.Add(Ui.Text("Nothing here right now.", "Muted", new Thickness(4, 0, 0, 0))); return; }
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        foreach (var v in videos.Take(18))
        {
            var local = LiveGallery.LocalPath(v);
            bool have = File.Exists(local);
            var pic = Blocks.RemotePicture(() => RemoteImages.GetAsync(v.PosterUrl, "live"), 640, 170, 18);
            var name = Ui.Text(v.Title, "Body", new Thickness(4, 10, 4, 0));
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            var credit = Ui.Text($"{(v.Author.Length > 0 ? v.Author : "Wikimedia Commons")} · {v.License} · {v.Height}p · {TimeSpan.FromSeconds(v.Seconds):m\\:ss}", "Muted", new Thickness(4, 2, 4, 0));
            credit.TextTrimming = TextTrimming.CharacterEllipsis;
            Button use = null!;
            use = Ui.Primary(Downloading.Contains(v.VideoUrl) ? "Downloading…" : have ? "Use" : "Download and use", async () =>
            {
                if (!Downloading.Add(v.VideoUrl)) return;
                use.IsEnabled = false;
                var label = new Progress<double>(p => use.Content = string.Format(Loc.T("Downloading {0}%"), (int)(p * 100)));
                try
                {
                    var file = await LiveGallery.DownloadAsync(v, label);
                    if (!a.Library.Contains(file, StringComparer.OrdinalIgnoreCase)) a.Library.Insert(0, file);
                    a.Path = file;
                    a.Enabled = true;
                    SaveAnim();
                    Notifications.Post("Wallpapers", "Animated wallpaper applied", v.Title);
                }
                catch (Exception ex)
                {
                    Log.Warn($"live download {v.PageUrl}: {ex.Message}");
                    Notifications.Post("Wallpapers", "Download failed", "Check your connection.");
                }
                finally { Downloading.Remove(v.VideoUrl); }
                RenderResults();
            });
            use.IsEnabled = !Downloading.Contains(v.VideoUrl);
            var source = Ui.Ghost("Source", () => Process.Start(new ProcessStartInfo(v.PageUrl) { UseShellExecute = true }));
            source.Margin = new Thickness(8, 0, 0, 0);
            var actions = Ui.Row(use, source);
            actions.Margin = new Thickness(0, 10, 0, 0);
            grid.Children.Add(new StackPanel { Margin = new Thickness(0, 0, 18, 24), Children = { pic, name, credit, actions } });
        }
        host.Children.Add(grid);
    }

    static string? CollectionTitle(string path) =>
        Path.GetDirectoryName(path)?.Equals(WallpaperCatalog.Folder, StringComparison.OrdinalIgnoreCase) == true
            ? WallpaperCatalog.ById(Path.GetFileNameWithoutExtension(path))?.Title : null;

    Tile FromCatalog(CatalogWallpaper c) => new(c.Title, c.Author, c.Ratio,
        h => Blocks.RemotePicture(() => c.LocalFile is { } f ? Task.FromResult<string?>(f) : WallpaperCatalog.ThumbAsync(c), 720, h, 18),
        () => OpenCatalog(c), WallpaperLibrary.IsFavorite(c.FavoriteKey));

    Tile FromFile(WallpaperItem w) => new(w.Title, w.Collection, Ratio(w.Path),
        h => Blocks.Picture(w.Path, 720, h, 18), () => OpenFile(w), WallpaperLibrary.IsFavorite(w.Path));

    Grid Masonry(List<Tile> items)
    {
        const int cols = 3;
        const double colWidth = 360;
        var grid = new Grid();
        var stacks = new StackPanel[cols];
        var heights = new double[cols];
        for (int i = 0; i < cols; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            stacks[i] = new StackPanel { Margin = new Thickness(i == 0 ? 0 : 10, 0, i == cols - 1 ? 0 : 10, 0) };
            Grid.SetColumn(stacks[i], i);
            grid.Children.Add(stacks[i]);
        }

        int n = 0;
        foreach (var item in items)
        {
            var h = Math.Clamp(colWidth / item.Ratio, 170, 480);
            int c = Array.IndexOf(heights, heights.Min());
            heights[c] += h + 20;

            var pic = item.Picture(h);
            var caption = new Grid { Margin = new Thickness(4, 10, 4, 0) };
            caption.ColumnDefinitions.Add(new ColumnDefinition());
            caption.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var title = Ui.Text(item.Title, "Body");
            title.TextWrapping = TextWrapping.NoWrap;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            var meta = Ui.Text(item.Meta, "Muted");
            meta.TextWrapping = TextWrapping.NoWrap;
            meta.TextTrimming = TextTrimming.CharacterEllipsis;
            caption.Children.Add(Ui.Stack(title, meta.Spaced(new Thickness(0, 2, 0, 0))));
            if (item.Favorite)
            {
                var heart = Ui.Icon("\uEB52", 12, "SoftBrush");
                heart.VerticalAlignment = VerticalAlignment.Top;
                heart.Margin = new Thickness(8, 3, 0, 0);
                Grid.SetColumn(heart, 1);
                caption.Children.Add(heart);
            }
            var tile = Ui.Stack(pic, caption);
            tile.Margin = new Thickness(0, 0, 0, 20);
            Blocks.OnClick(tile, item.Open);
            Motion.Lift(tile, 4);
            Motion.Enter(tile, Math.Min(n++, 12) * 30);
            stacks[c].Children.Add(tile);
        }
        return grid;
    }

    static double Ratio(string path)
    {
        if (Ratios.TryGetValue(path, out var r)) return r;
        try
        {
            using var fs = File.OpenRead(path);
            var frame = BitmapFrame.Create(fs, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            r = frame.PixelHeight > 0 ? (double)frame.PixelWidth / frame.PixelHeight : 16 / 9.0;
        }
        catch { r = 16 / 9.0; }
        return Ratios[path] = r;
    }

    // ---- previews ---------------------------------------------------------------------------

    static Border PreviewFrame(double ratio, Border picture)
    {
        picture.Width = 1000;
        picture.Height = 1000 / Math.Clamp(ratio, 1.25, 2.2);
        picture.CornerRadius = new CornerRadius(24);
        return picture;
    }

    Button FavoriteButton(string key)
    {
        string Label() => WallpaperLibrary.IsFavorite(key) ? "\u2665  Favorite" : "\u2661  Favorite";
        var b = Ui.Ghost(Label(), () => { });
        b.Click += (_, _) => { WallpaperLibrary.ToggleFavorite(key); b.Content = Label(); };
        return b;
    }

    static Grid InfoBar(UIElement left, Panel actions)
    {
        var info = new Grid { Margin = new Thickness(6, 22, 6, 0) };
        info.ColumnDefinitions.Add(new ColumnDefinition());
        info.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        info.Children.Add(left);
        actions.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(actions, 1);
        info.Children.Add(actions);
        return info;
    }

    void OpenCatalog(CatalogWallpaper c)
    {
        var w = MainWindow.Current;
        if (w is null) return;
        var picture = PreviewFrame(c.Ratio, Blocks.RemotePicture(async () => c.LocalFile ?? await WallpaperCatalog.PreviewAsync(c) ?? await WallpaperCatalog.ThumbAsync(c), 1800, 400, 24));

        var credit = new TextBlock { FontSize = 12.5, Foreground = Ui.Brush("MutedBrush"), Margin = new Thickness(0, 5, 0, 0), TextWrapping = TextWrapping.Wrap };
        credit.Inlines.Add(new System.Windows.Documents.Run($"Photo: {c.Author} · "));
        credit.Inlines.Add(Link(c.License, c.LicenseUrl));
        credit.Inlines.Add(new System.Windows.Documents.Run(" · "));
        credit.Inlines.Add(Link("Source on Wikimedia Commons", c.Source));
        var left = Ui.Stack(Ui.Text(c.Title, "H1"), credit);

        var status = Ui.Text("", "Muted");
        status.VerticalAlignment = VerticalAlignment.Center;
        status.Margin = new Thickness(0, 0, 14, 0);
        Button? set = null;
        set = Ui.Primary(c.LocalFile is null ? "Download and set" : "Set as wallpaper", async () =>
        {
            set!.IsEnabled = false;
            try
            {
                var file = await WallpaperCatalog.DownloadAsync(c, new Progress<double>(p => status.Text = $"Downloading {p:P0}"));
                WallpaperLibrary.Set(file);
                w.CloseOverlay();
                RenderResults();
            }
            catch (Exception ex)
            {
                status.Text = ex.Message;
                set.Content = "Try again";
                set.IsEnabled = true;
            }
        });
        var actions = Ui.Row(status, FavoriteButton(c.FavoriteKey), set.Spaced(new Thickness(10, 0, 0, 0)));
        w.ShowOverlay(Ui.Stack(picture, InfoBar(left, actions)));
    }

    static System.Windows.Documents.Hyperlink Link(string text, string url)
    {
        var h = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(text)) { Foreground = Ui.Brush("SoftBrush"), TextDecorations = null, Cursor = System.Windows.Input.Cursors.Hand };
        h.Click += (_, _) =>
        {
            if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        };
        return h;
    }

    void OpenFile(WallpaperItem item)
    {
        var w = MainWindow.Current;
        if (w is null) return;
        var picture = PreviewFrame(Ratio(item.Path), Blocks.Picture(item.Path, 1800, 400, 24));

        var actions = Ui.Row(FavoriteButton(item.Path));
        if (item.Source == "Imported")
        {
            var del = Ui.Ghost("Remove from library", async () =>
            {
                w.CloseOverlay();
                if (await w.ConfirmAsync("Remove this image?", "It is deleted from ELARA's library folder. The original file you imported is not touched.", "Remove"))
                { WallpaperLibrary.Remove(item); RenderResults(); }
            });
            actions.Children.Add(del.Spaced(new Thickness(10, 0, 0, 0)));
        }
        var set = Ui.Primary("Set as wallpaper", () => { WallpaperLibrary.Set(item.Path); w.CloseOverlay(); RenderResults(); });
        actions.Children.Add(set.Spaced(new Thickness(10, 0, 0, 0)));

        var credit = File.Exists(Path.ChangeExtension(item.Path, ".txt")) && CollectionTitle(item.Path) is not null
            ? File.ReadLines(Path.ChangeExtension(item.Path, ".txt")).Skip(1).FirstOrDefault() ?? ""
            : $"{item.Collection} · {item.Source} · {Path.GetFileName(item.Path)}";
        var left = Ui.Stack(Ui.Text(item.Title, "H1"), Ui.Text(credit, "Muted", new Thickness(0, 5, 0, 0)));
        w.ShowOverlay(Ui.Stack(picture, InfoBar(left, actions)));
    }

    void Import()
    {
        var dlg = new OpenFileDialog { Title = "Import wallpapers", Multiselect = true, Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp;*.webp" };
        if (dlg.ShowDialog() != true) return;
        var n = WallpaperLibrary.Import(dlg.FileNames);
        Notifications.Post("Wallpapers", "Library updated", $"{n} image{(n == 1 ? "" : "s")} imported");
        _tab = 1;
        Rebuild();
    }
}
