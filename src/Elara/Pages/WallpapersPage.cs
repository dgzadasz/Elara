using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Elara.Core;
using Elara.Deskspace;
using Elara.UI;
using Microsoft.Win32;

namespace Elara.Pages;

/// <summary>Wallpaper Studio. Real files only: Windows' own wallpapers and the user's imports.</summary>
public sealed class WallpapersPage : PageBase
{
    static readonly Dictionary<string, double> Ratios = [];
    static readonly string[] Categories = ["Nature", "Architecture", "Minimal", "Abstract", "Dark", "Landscapes", "Automotive", "Space", "Anime", "Photography", "Monochrome"];

    int _tab;
    string _query = "";
    int _limit = 36;
    string _category = Categories[0];
    StackPanel? _results;

    public WallpapersPage() : base("DESKSPACE", "Wallpaper Studio", "Your library, in natural proportions. Click any image for a closer look.") => Build();

    protected override void Build()
    {
        var bar = new Grid { Margin = new Thickness(0, 0, 0, 26) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition());
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.Children.Add(Ui.Segments(["Library", "Favorites", "History", "Collections"], _tab, i => { _tab = i; _limit = 36; Rebuild(); }));

        var search = new TextBox { Style = Ui.Res<Style>("Field"), Text = _query, Width = 260, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 12, 0), ToolTip = "Search by name or collection" };
        search.TextChanged += (_, _) => { _query = search.Text; RenderResults(); };
        Grid.SetColumn(search, 1);
        if (_tab != 3) bar.Children.Add(search);

        var import = Ui.Primary("Import images…", Import);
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

        if (_tab == 3)
        {
            var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var group = Guid.NewGuid().ToString("N");
            foreach (var c in Categories)
            {
                var r = new RadioButton { Content = c, Style = Ui.Res<Style>("Segment"), GroupName = group, IsChecked = c == _category, Margin = new Thickness(0, 0, 4, 6) };
                r.Click += (_, _) => { _category = c; RenderResults(); };
                chips.Children.Add(r);
            }
            _results.Children.Add(chips);
            _results.Children.Add(Blocks.Empty("\uE774", $"{_category} collection is not connected yet",
                "Online collections need a licensed image source with proper credit to each photographer. Until one is connected, ELARA shows nothing rather than filler images. Your own images and Windows wallpapers are in Library."));
            return;
        }

        var all = WallpaperLibrary.All();
        var byPath = all.ToDictionary(w => w.Path, StringComparer.OrdinalIgnoreCase);
        List<WallpaperItem> items = _tab switch
        {
            1 => AppSettings.Current.FavoriteWallpapers.Select(p => byPath.GetValueOrDefault(p)).OfType<WallpaperItem>().ToList(),
            2 => AppSettings.Current.WallpaperHistory.Where(File.Exists).Select(p => byPath.GetValueOrDefault(p) ?? new WallpaperItem(p, Path.GetFileNameWithoutExtension(p), "Elsewhere", "Local")).ToList(),
            _ => all,
        };
        if (_query.Trim().Length > 0)
            items = items.Where(w => w.Title.Contains(_query.Trim(), StringComparison.OrdinalIgnoreCase) || w.Collection.Contains(_query.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();

        if (items.Count == 0)
        {
            _results.Children.Add(_tab switch
            {
                1 => Blocks.Empty("\uE734", "No favorites yet", "Open any wallpaper and mark it with the heart."),
                2 => Blocks.Empty("\uE81C", "No history yet", "Wallpapers you set through ELARA show up here."),
                _ => Blocks.Empty("\uEB9F", _query.Length > 0 ? "Nothing matches" : "Your library is empty",
                    _query.Length > 0 ? "Try another word." : "Import your own images to start.", _query.Length > 0 ? null : Ui.Primary("Import images…", Import)),
            });
            return;
        }

        _results.Children.Add(Ui.Text($"{items.Count} image{(items.Count == 1 ? "" : "s")}", "Muted", new Thickness(0, 0, 0, 16)));
        _results.Children.Add(Masonry(items.Take(_limit).ToList()));
        if (items.Count > _limit)
        {
            var more = Ui.Ghost($"Show more ({items.Count - _limit})", () => { _limit += 36; RenderResults(); });
            more.HorizontalAlignment = HorizontalAlignment.Center;
            more.Margin = new Thickness(0, 12, 0, 0);
            _results.Children.Add(more);
        }
    }

    Grid Masonry(List<WallpaperItem> items)
    {
        const int cols = 3;
        const double colWidth = 360;
        var grid = new Grid();
        var stacks = new StackPanel[cols];
        var heights = new double[cols];
        for (int i = 0; i < cols; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            stacks[i] = new StackPanel { Margin = new Thickness(i == 0 ? 0 : 9, 0, i == cols - 1 ? 0 : 9, 0) };
            Grid.SetColumn(stacks[i], i);
            grid.Children.Add(stacks[i]);
        }

        int n = 0;
        foreach (var item in items)
        {
            var ratio = Ratio(item.Path);
            var h = Math.Clamp(colWidth / ratio, 160, 520);
            int c = Array.IndexOf(heights, heights.Min());
            heights[c] += h + 18;

            var pic = Blocks.Picture(item.Path, 720, h, 16);
            var caption = new Grid { Margin = new Thickness(2, 8, 2, 0) };
            caption.Children.Add(Ui.Text(item.Title, "Body"));
            var meta = Ui.Text(WallpaperLibrary.IsFavorite(item.Path) ? "\u2665  " + item.Collection : item.Collection, "Muted");
            meta.HorizontalAlignment = HorizontalAlignment.Right;
            caption.Children.Add(meta);
            var tile = Ui.Stack(pic, caption);
            tile.Margin = new Thickness(0, 0, 0, 18);
            Blocks.OnClick(tile, () => Open(item));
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

    void Open(WallpaperItem item)
    {
        var w = MainWindow.Current;
        if (w is null) return;
        var img = ImageCache.Load(item.Path, 1800);
        var picture = new Border
        {
            Width = 1000, Height = 1000 / Math.Max(Ratio(item.Path), 1.2), CornerRadius = new CornerRadius(22), ClipToBounds = true,
            Background = img is null ? Ui.Brush("SurfaceBrush") : new ImageBrush(img) { Stretch = Stretch.UniformToFill },
        };

        bool fav = WallpaperLibrary.IsFavorite(item.Path);
        var favBtn = Ui.Ghost(fav ? "\u2665  Favorite" : "\u2661  Favorite", () => { });
        favBtn.Click += (_, _) =>
        {
            WallpaperLibrary.ToggleFavorite(item.Path);
            favBtn.Content = WallpaperLibrary.IsFavorite(item.Path) ? "\u2665  Favorite" : "\u2661  Favorite";
        };
        var set = Ui.Primary("Set as wallpaper", () => { WallpaperLibrary.Set(item.Path); w.CloseOverlay(); RenderResults(); });
        var actions = Ui.Row(favBtn);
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
        actions.Children.Add(set.Spaced(new Thickness(10, 0, 0, 0)));

        var info = new Grid { Margin = new Thickness(4, 22, 4, 0) };
        info.Children.Add(Ui.Stack(Ui.Text(item.Title, "H1"), Ui.Text($"{item.Collection} · {item.Source} · {Path.GetFileName(item.Path)}", "Muted", new Thickness(0, 4, 0, 0))));
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        actions.VerticalAlignment = VerticalAlignment.Center;
        info.Children.Add(actions);

        w.ShowOverlay(Ui.Stack(picture, info));
    }

    void Import()
    {
        var dlg = new OpenFileDialog { Title = "Import wallpapers", Multiselect = true, Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp;*.webp" };
        if (dlg.ShowDialog() != true) return;
        var n = WallpaperLibrary.Import(dlg.FileNames);
        Notifications.Post("Wallpapers", "Library updated", $"{n} image{(n == 1 ? "" : "s")} imported");
        _tab = 0;
        Rebuild();
    }
}
