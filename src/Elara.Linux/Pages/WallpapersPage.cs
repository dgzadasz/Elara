using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Elara.Core;
using Elara.UI;

namespace Elara.Pages;

public sealed class WallpapersPage : PageBase
{
    static int _tab;
    static string _category = "All";
    static string _search = "";

    public WallpapersPage() : base("DESKSPACE", "Wallpapers", "Real photographs from Wikimedia Commons, credited to their authors, and your own images.") => Start();

    protected override void Build()
    {
        if (!DesktopEnv.CanSetWallpaper)
            Add(Ui.Notice(Ic.Info, L.F("ELARA can't set the wallpaper on {0}. You can still browse and download; the files go to {1}.", DesktopEnv.Name, Paths.Wallpapers), "InfoBrush"));

        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 0, 0, 18) };
        top.Children.Add(G.Segments(["Collection", "My library", "Favorites", "History"], _tab, i => { _tab = i; Rebuild(); }));
        var import = Ui.Ghost("Import…", async () => await Import(), Ic.ImagePlus);
        Grid.SetColumn(import, 1);
        top.Children.Add(import);
        Add(top);

        switch (_tab)
        {
            case 0: Collection(); break;
            case 1: Files(Wallpapers.Library(), "Your library is empty", "Import images and they appear here."); break;
            case 2: Favorites(); break;
            default: Files(Settings.Current.History.Where(File.Exists).ToList(), "No history yet", "Wallpapers you set from ELARA appear here."); break;
        }
    }

    void Collection()
    {
        var search = new TextBox { Watermark = L.T("Search by name, place or photographer"), Text = _search, Width = 380, CornerRadius = new CornerRadius(16), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 14) };
        search.KeyUp += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) { _search = search.Text ?? ""; Rebuild(); } };
        Add(search);
        var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 20) };
        foreach (var c in new[] { "All" }.Concat(Wallpapers.Categories))
        {
            var b = new ToggleButton { Content = L.T(c), IsChecked = c == _category, Margin = new Thickness(0, 0, 8, 8) };
            b.Classes.Add("chip");
            b.Click += (_, _) => { _category = c; Rebuild(); };
            chips.Children.Add(b);
        }
        Add(chips);
        var items = Wallpapers.Catalog.Where(w => _category == "All" || w.Category == _category)
            .Where(w => _search.Length == 0 || w.Title.Contains(_search, StringComparison.OrdinalIgnoreCase) || w.Author.Contains(_search, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (items.Count == 0) { Add(Empty("Nothing matches", "Try another word or category.")); return; }
        Add(TileGrid(items.Select(w => Tile(() => Wallpapers.ThumbAsync(w), w.Title, w.Author, () => OpenCatalog(w), Wallpapers.IsFavorite(w.FavoriteKey)))));
    }

    void Favorites()
    {
        var fav = Settings.Current.Favorites;
        var cat = Wallpapers.Catalog.Where(w => fav.Contains(w.FavoriteKey)).Select(w => Tile(() => Wallpapers.ThumbAsync(w), w.Title, w.Author, () => OpenCatalog(w), true));
        var files = fav.Where(f => !f.StartsWith("collection:") && File.Exists(f)).Select(f => Tile(() => Task.FromResult<string?>(f), Path.GetFileNameWithoutExtension(f), "", () => OpenFile(f), true));
        var all = cat.Concat(files).ToList();
        if (all.Count == 0) { Add(Empty("No favorites yet", "Open a wallpaper and tap the heart.")); return; }
        Add(TileGrid(all));
    }

    void Files(List<string> files, string emptyTitle, string emptyText)
    {
        if (files.Count == 0) { Add(Empty(emptyTitle, emptyText)); return; }
        Add(TileGrid(files.Select(f => Tile(() => Task.FromResult<string?>(f), Path.GetFileNameWithoutExtension(f), "", () => OpenFile(f), Wallpapers.IsFavorite(f)))));
    }

    static Control Empty(string title, string text) => Ui.Surface(Ui.Stack(Ui.Icon(Ic.Image, 26, "FaintBrush").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center),
        Ui.Text(title, "h3", new Thickness(0, 14, 0, 4)).Also(t => t.TextAlignment = TextAlignment.Center), Ui.Text(text, "muted").Also(t => t.TextAlignment = TextAlignment.Center)), new Thickness(40, 56));

    static Control TileGrid(IEnumerable<Control> tiles)
    {
        var g = new UniformGrid { Columns = 3 };
        foreach (var t in tiles) g.Children.Add(t);
        return g;
    }

    static Control Tile(Func<Task<string?>> fetch, string title, string author, Action open, bool fav)
    {
        var b = new Button { Padding = new Thickness(0), Margin = new Thickness(0, 0, 16, 18), HorizontalAlignment = HorizontalAlignment.Stretch };
        b.Classes.Add("flat");
        var pic = Ui.RemotePicture(fetch, 640, 190);
        var caption = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(4, 10, 4, 6) };
        caption.Children.Add(Ui.Stack(Ui.Raw(title, "body").Also(t => { t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; }),
            Ui.Raw(author, "small").Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis)));
        if (fav) caption.Children.Add(Ui.Icon(Ic.Heart, 14, "SoftBrush").Also(i => Avalonia.Controls.Grid.SetColumn(i, 1)));
        b.Content = Ui.Stack(pic, caption);
        b.Click += (_, _) => open();
        return b;
    }

    void OpenCatalog(CatalogWallpaper w)
    {
        if (MainWindow.Current is not { } win) return;
        Action close = () => { };
        var status = Ui.Text("", "small", new Thickness(0, 10, 0, 0));
        var bar = new ProgressBar { Minimum = 0, Maximum = 1, IsVisible = false, Margin = new Thickness(0, 12, 0, 0) };
        var credit = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Ui.Brush("MutedBrush"), FontSize = 13.5, Margin = new Thickness(0, 6, 0, 0) };
        credit.Inlines!.Add(new Run(L.F("Photo: {0} · ", w.Author)));
        credit.Inlines.Add(new Run(w.License) { TextDecorations = TextDecorations.Underline });
        credit.Inlines.Add(new Run(" · "));
        credit.Inlines.Add(new Run("Wikimedia Commons") { TextDecorations = TextDecorations.Underline });
        credit.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
        credit.PointerPressed += (_, _) => Sh.Open(w.Source);
        ToolTip.SetTip(credit, w.Source);

        Button? set = null;
        set = Ui.Primary(DesktopEnv.CanSetWallpaper ? "Download and set" : "Download", async () =>
        {
            set!.IsEnabled = false; bar.IsVisible = true; status.Text = L.T("Downloading…");
            var path = await Wallpapers.DownloadAsync(w, new Progress<double>(v => bar.Value = v));
            bar.IsVisible = false;
            if (path is null) { status.Text = L.T("The download failed. Check your connection and try again."); set.IsEnabled = true; set.Content = L.T("Try again"); return; }
            if (DesktopEnv.CanSetWallpaper && Wallpapers.Apply(path)) { win.Toast(L.T("Wallpaper set.")); close(); }
            else { status.Text = L.F("Saved to {0}", path); set.IsEnabled = true; }
        }, Ic.Download);
        var heart = Ui.Ghost(Wallpapers.IsFavorite(w.FavoriteKey) ? "Remove favorite" : "Favorite", () => { Wallpapers.ToggleFavorite(w.FavoriteKey); close(); Rebuild(); }, Ic.Heart);
        heart.Margin = new Thickness(10, 0, 0, 0);
        var x = Ui.Ghost("Close", () => close());
        x.Margin = new Thickness(10, 0, 0, 0);
        var content = Ui.Stack(
            Ui.RemotePicture(() => RemoteImages.GetAsync(w.Preview, "wallpaper-previews"), 1600, 460),
            Ui.Raw(w.Title, "h3", new Thickness(0, 18, 0, 0)), credit,
            Ui.Raw($"{w.Width} × {w.Height} · {L.T(w.Category)}", "small", new Thickness(0, 4, 0, 0)),
            Ui.Row(set, heart, x).Also(r => r.Margin = new Thickness(0, 18, 0, 0)), bar, status);
        close = win.Overlay(content);
    }

    void OpenFile(string f)
    {
        if (MainWindow.Current is not { } win) return;
        Action close = () => { };
        var set = Ui.Primary("Set as wallpaper", () => { if (Wallpapers.Apply(f)) { win.Toast(L.T("Wallpaper set.")); close(); } else win.Toast(L.T("The desktop refused the change.")); }, Ic.Image);
        set.IsEnabled = DesktopEnv.CanSetWallpaper;
        var heart = Ui.Ghost(Wallpapers.IsFavorite(f) ? "Remove favorite" : "Favorite", () => { Wallpapers.ToggleFavorite(f); close(); Rebuild(); }, Ic.Heart).Also(b => b.Margin = new Thickness(10, 0, 0, 0));
        var x = Ui.Ghost("Close", () => close()).Also(b => b.Margin = new Thickness(10, 0, 0, 0));
        close = win.Overlay(Ui.Stack(Ui.RemotePicture(() => Task.FromResult<string?>(f), 1600, 460), Ui.Raw(Path.GetFileName(f), "h3", new Thickness(0, 18, 0, 0)),
            Ui.Raw(f, "small", new Thickness(0, 4, 0, 0)), Ui.Row(set, heart, x).Also(r => r.Margin = new Thickness(0, 18, 0, 0))));
    }

    async Task Import()
    {
        if (MainWindow.Current?.StorageProvider is not { } sp) return;
        var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = true, Title = L.T("Import images"),
            FileTypeFilter = [new FilePickerFileType(L.T("Images")) { Patterns = ["*.jpg", "*.jpeg", "*.png", "*.webp", "*.bmp"] }],
        });
        int n = 0;
        foreach (var f in files)
            if (f.TryGetLocalPath() is { } p && Wallpapers.Import(p) is not null) n++;
        if (n > 0) { _tab = 1; Rebuild(); MainWindow.Current?.Toast(L.F("{0} images imported.", n)); }
    }
}
