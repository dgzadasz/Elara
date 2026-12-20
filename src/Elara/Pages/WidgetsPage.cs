using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Elara.Core;
using Elara.Deskspace;
using Elara.UI;
using Elara.Widgets;

namespace Elara.Pages;

/// <summary>Widget Studio: pick, style and preview a widget on your own wallpaper, then put it on the desktop.</summary>
public sealed class WidgetsPage : PageBase
{
    WidgetConfig _draft = new() { Kind = WidgetKind.Clock, Style = WidgetStyle.Minimal };
    string? _editingId;
    Border? _stage;
    StackPanel? _options;

    public WidgetsPage() : base("DESKSPACE", "Widget Studio", "Widgets that belong to the desktop, not to a dashboard. Style one, preview it on your wallpaper, place it.") => Build();

    protected override void OnShown() => WidgetHost.Changed += Rebuild;
    protected override void OnHidden() => WidgetHost.Changed -= Rebuild;

    protected override void Build()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(290) });

        grid.Children.Add(Library());

        _stage = new Border
        {
            Height = 520, CornerRadius = new CornerRadius(26), ClipToBounds = true, Margin = new Thickness(28, 0, 28, 0),
            BorderBrush = Ui.Brush("LineBrush"), BorderThickness = new Thickness(1),
        };
        var wp = PreviewState.CurrentWallpaper();
        _stage.Background = wp is null ? Ui.Brush("SurfaceBrush") : new ImageBrush(wp) { Stretch = Stretch.UniformToFill };
        Grid.SetColumn(_stage, 1);
        grid.Children.Add(_stage);

        _options = new StackPanel();
        Grid.SetColumn(_options, 2);
        grid.Children.Add(_options);
        Add(grid);

        RefreshStage();
        BuildOptions();

        // what is on the desktop now
        Add(Blocks.Divider(40, 28));
        var removeAll = new Button { Content = "Remove all", Style = Ui.Res<Style>("LinkButton") };
        removeAll.Click += async (_, _) =>
        {
            if (AppSettings.Current.Widgets.Count > 0 && MainWindow.Current is { } w &&
                await w.ConfirmAsync("Remove every widget?", "They disappear from the desktop. You can add them again any time.", "Remove all"))
                WidgetHost.RemoveAll();
        };
        Add(Blocks.SectionHeader("On your desktop", "Drag widgets on the desktop to move them. Right-click one for options.", AppSettings.Current.Widgets.Count > 0 ? removeAll : null));

        var active = AppSettings.Current.Widgets;
        if (active.Count == 0) Add(Ui.Text("No widgets yet. Pick one on the left and press Add to desktop.", "Muted"));
        for (int i = 0; i < active.Count; i++)
        {
            var cfg = active[i];
            var spec = WidgetCatalog.Get(cfg.Kind);
            var edit = new Button { Content = "Edit", Style = Ui.Res<Style>("LinkButton"), Margin = new Thickness(0, 0, 20, 0) };
            edit.Click += (_, _) => { _draft = cfg.Clone(); _editingId = cfg.Id; Rebuild(); };
            var remove = new Button { Content = "Remove", Style = Ui.Res<Style>("LinkButton") };
            remove.Click += (_, _) => WidgetHost.Remove(cfg.Id);
            Add(Ui.Setting(spec.Name, $"{cfg.Style} · {cfg.Scale * 100:0}% · {cfg.Opacity * 100:0}% opacity", Ui.Row(edit, remove), divider: i < active.Count - 1));
        }
    }

    StackPanel Library()
    {
        var sp = new StackPanel();
        foreach (var group in WidgetCatalog.All.GroupBy(w => w.Group))
        {
            sp.Children.Add(Ui.Text(group.Key.ToUpperInvariant(), "Label", new Thickness(10, sp.Children.Count == 0 ? 0 : 18, 0, 6)));
            foreach (var spec in group)
            {
                bool sel = spec.Kind == _draft.Kind;
                var row = new Grid { Height = 34, Background = Brushes.Transparent };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var bg = new Border { CornerRadius = new CornerRadius(16), Background = Ui.Brush(sel ? "Surface2Brush" : "HoverBrush"), Opacity = sel ? 1 : 0 };
                Grid.SetColumnSpan(bg, 3);
                row.Children.Add(bg);
                row.Children.Add(Ui.Icon(spec.Glyph, 13, spec.Available ? (sel ? "TextBrush" : "MutedBrush") : "FaintBrush").Spaced(new Thickness(10, 0, 0, 0)));
                var name = Ui.Text(spec.Name, "Body");
                name.VerticalAlignment = VerticalAlignment.Center;
                name.Foreground = Ui.Brush(spec.Available ? (sel ? "TextBrush" : "SoftBrush") : "FaintBrush");
                Grid.SetColumn(name, 1);
                row.Children.Add(name);
                if (!spec.Available)
                {
                    var soon = Ui.Text(spec.Unavailable!.StartsWith("This PC") ? "n/a" : "soon", "Muted", new Thickness(0, 0, 10, 0));
                    soon.VerticalAlignment = VerticalAlignment.Center;
                    soon.Foreground = Ui.Brush("FaintBrush");
                    Grid.SetColumn(soon, 2);
                    row.Children.Add(soon);
                    row.ToolTip = spec.Unavailable;
                }
                else
                {
                    if (!sel)
                    {
                        row.MouseEnter += (_, _) => Motion.Animate(bg, OpacityProperty, 1, 120);
                        row.MouseLeave += (_, _) => Motion.Animate(bg, OpacityProperty, 0, 180);
                    }
                    var kind = spec.Kind;
                    Blocks.OnClick(row, () => { _draft = new WidgetConfig { Kind = kind, Style = _draft.Style, Scale = _draft.Scale, Opacity = _draft.Opacity }; _editingId = null; Rebuild(); });
                }
                sp.Children.Add(row);
            }
        }
        return sp;
    }

    void RefreshStage()
    {
        if (_stage is null) return;
        var view = new WidgetView(_draft.Clone(), live: false) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _stage.Child = view;
        Motion.Enter(view, 0, 10);
    }

    void BuildOptions()
    {
        if (_options is null) return;
        _options.Children.Clear();
        var spec = WidgetCatalog.Get(_draft.Kind);
        _options.Children.Add(Ui.Text(_editingId is null ? "NEW WIDGET" : "EDITING", "Label"));
        _options.Children.Add(Ui.Text(spec.Name, "H1", new Thickness(0, 8, 0, 0)));
        _options.Children.Add(Ui.Text(spec.Description, "Muted", new Thickness(0, 4, 0, 22)));

        _options.Children.Add(Ui.Text("STYLE", "Label", new Thickness(0, 0, 0, 10)));
        var styles = new WrapPanel();
        var group = Guid.NewGuid().ToString("N");
        foreach (var s in Enum.GetValues<WidgetStyle>())
        {
            var r = new RadioButton { Content = s.ToString(), Style = Ui.Res<Style>("Segment"), GroupName = group, IsChecked = _draft.Style == s, Margin = new Thickness(0, 0, 4, 6) };
            r.Click += (_, _) => { _draft.Style = s; RefreshStage(); };
            styles.Children.Add(r);
        }
        _options.Children.Add(styles);

        _options.Children.Add(Slider("SIZE", 0.6, 1.6, _draft.Scale, v => _draft.Scale = v, v => $"{v * 100:0}%"));
        _options.Children.Add(Slider("OPACITY", 0.3, 1.0, _draft.Opacity, v => _draft.Opacity = v, v => $"{v * 100:0}%"));

        if (_draft.Kind is WidgetKind.Clock or WidgetKind.WorldClock)
            _options.Children.Add(Toggle("Show seconds", _draft.ShowSeconds, v => _draft.ShowSeconds = v));
        if (_draft.Kind is WidgetKind.Clock or WidgetKind.WorldClock or WidgetKind.Cpu or WidgetKind.Ram or WidgetKind.Performance or WidgetKind.Weather or WidgetKind.Gpu or WidgetKind.Vram)
            _options.Children.Add(Toggle("Show details", _draft.ShowDetails, v => _draft.ShowDetails = v));
        if (_draft.Kind == WidgetKind.WorldClock)
        {
            _options.Children.Add(Ui.Text("CITY", "Label", new Thickness(0, 18, 0, 10)));
            var cities = new WrapPanel();
            var g2 = Guid.NewGuid().ToString("N");
            foreach (var z in WidgetCatalog.Zones)
            {
                var r = new RadioButton { Content = z.City, Style = Ui.Res<Style>("Segment"), GroupName = g2, IsChecked = _draft.Zone == z.Id, Margin = new Thickness(0, 0, 4, 6) };
                r.Click += (_, _) => { _draft.Zone = z.Id; RefreshStage(); };
                cities.Children.Add(r);
            }
            _options.Children.Add(cities);
        }

        if (_draft.Kind == WidgetKind.QuickLaunch) BuildAppPicker();
        if (_draft.Kind == WidgetKind.Weather) BuildCityPicker();

        var primary = Ui.Primary(_editingId is null ? "Add to desktop" : "Save changes", () =>
        {
            if (_editingId is null) WidgetHost.Add(_draft.Clone());
            else
            {
                var existing = AppSettings.Current.Widgets.FirstOrDefault(w => w.Id == _editingId);
                var updated = _draft.Clone();
                if (existing is not null) { updated.X = existing.X; updated.Y = existing.Y; updated.Note = existing.Note; }
                WidgetHost.Update(updated);
                _editingId = null;
                Notifications.Post("Widgets", "Widget updated", WidgetCatalog.Get(updated.Kind).Name);
            }
        });
        primary.HorizontalAlignment = HorizontalAlignment.Stretch;
        primary.Margin = new Thickness(0, 28, 0, 0);
        _options.Children.Add(primary);
        if (_editingId is not null)
        {
            var cancel = new Button { Content = "Cancel editing", Style = Ui.Res<Style>("LinkButton"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) };
            cancel.Click += (_, _) => { _editingId = null; Rebuild(); };
            _options.Children.Add(cancel);
        }
        _options.Children.Add(Ui.Text("Widgets stay on the desktop while ELARA is running.", "Muted", new Thickness(0, 16, 0, 0)));
    }

    string _appQuery = "";

    void BuildAppPicker()
    {
        _options.Children.Add(Ui.Text("APPS", "Label", new Thickness(0, 22, 0, 4)));
        _options.Children.Add(Ui.Text($"{_draft.Apps.Count} of 12 chosen. Click to add or remove.", "Muted", new Thickness(0, 0, 0, 10)));
        var search = new TextBox { Style = Ui.Res<Style>("Field"), Text = _appQuery, ToolTip = "Search apps" };
        var list = new StackPanel();
        var scroll = new ScrollViewer { MaxHeight = 280, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list, Margin = new Thickness(0, 8, 0, 0) };
        void Fill()
        {
            list.Children.Clear();
            var apps = StartMenuApps.All().Where(a => _appQuery.Length == 0 || a.Name.Contains(_appQuery, StringComparison.CurrentCultureIgnoreCase))
                .OrderByDescending(a => _draft.Apps.Contains(a.Path)).Take(60);
            foreach (var app in apps)
            {
                bool on = _draft.Apps.Contains(app.Path);
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(new Image { Source = StartMenuApps.Icon(app.Path), Width = 22, Height = 22, Margin = new Thickness(0, 0, 10, 0) });
                row.Children.Add(Ui.Text(app.Name, "Body"));
                if (on) row.Children.Add(Ui.Icon("\uE73E", 12, "GoodBrush").Also(i => i.Margin = new Thickness(10, 0, 0, 0)));
                var b = new Button { Content = row, Style = Ui.Res<Style>("GhostButton"), HorizontalContentAlignment = HorizontalAlignment.Left, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 0, 0, 4), Opacity = on ? 1 : 0.85 };
                b.Click += (_, _) =>
                {
                    if (!_draft.Apps.Remove(app.Path) && _draft.Apps.Count < 12) _draft.Apps.Add(app.Path);
                    RefreshStage();
                    Rebuild();
                };
                list.Children.Add(b);
            }
        }
        search.TextChanged += (_, _) => { _appQuery = search.Text; Fill(); };
        Fill();
        _options.Children.Add(search);
        _options.Children.Add(scroll);
    }

    void BuildCityPicker()
    {
        _options.Children.Add(Ui.Text("CITY", "Label", new Thickness(0, 22, 0, 4)));
        _options.Children.Add(Ui.Text(string.IsNullOrEmpty(_draft.City) ? "Type a city and press Search." : _draft.City, "Muted", new Thickness(0, 0, 0, 10)));
        var box = new TextBox { Style = Ui.Res<Style>("Field"), ToolTip = "City" };
        var results = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        async Task Search()
        {
            if (box.Text.Trim().Length < 2) return;
            results.Children.Clear();
            results.Children.Add(Ui.Text("Searching…", "Muted"));
            try
            {
                var places = await WeatherService.SearchAsync(box.Text);
                results.Children.Clear();
                if (places.Count == 0) results.Children.Add(Ui.Text("No city found.", "Muted"));
                foreach (var p in places)
                {
                    var r = new RadioButton { Content = p.Label, Style = Ui.Res<Style>("Chip"), Margin = new Thickness(0, 0, 6, 8) };
                    r.Click += (_, _) => { _draft.City = p.Name; _draft.Latitude = p.Latitude; _draft.Longitude = p.Longitude; RefreshStage(); Rebuild(); };
                    results.Children.Add(r);
                }
            }
            catch (Exception ex)
            {
                results.Children.Clear();
                results.Children.Add(Ui.Text("Search failed. Check your connection.", "Muted"));
                Log.Warn($"city search: {ex.Message}");
            }
        }
        box.KeyDown += async (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) await Search(); };
        var go = Ui.Ghost("Search", async () => await Search());
        go.Margin = new Thickness(0, 8, 0, 0);
        _options.Children.Add(box);
        _options.Children.Add(go);
        _options.Children.Add(results);
        _options.Children.Add(Toggle("Fahrenheit", _draft.Fahrenheit, v => _draft.Fahrenheit = v));
        _options.Children.Add(Ui.Text("Only the city you search for is sent to Open-Meteo, a free weather service. ELARA never uses your location.", "Muted", new Thickness(0, 12, 0, 0)));
    }

    FrameworkElement Slider(string label, double min, double max, double value, Action<double> set, Func<double, string> fmt)
    {
        var head = new Grid { Margin = new Thickness(0, 22, 0, 6) };
        head.Children.Add(Ui.Text(label, "Label"));
        var val = Ui.Text(fmt(value), "Muted");
        val.HorizontalAlignment = HorizontalAlignment.Right;
        head.Children.Add(val);
        var s = new Slider { Minimum = min, Maximum = max, Value = value, Style = Ui.Res<Style>("ThinSlider"), SmallChange = 0.05, LargeChange = 0.1 };
        s.ValueChanged += (_, e) => { set(Math.Round(e.NewValue, 2)); val.Text = fmt(e.NewValue); RefreshStage(); };
        return Ui.Stack(head, s);
    }

    FrameworkElement Toggle(string label, bool value, Action<bool> set)
    {
        var g = new Grid { Margin = new Thickness(0, 16, 0, 0) };
        g.Children.Add(Ui.Text(label, "Body").Spaced(new Thickness(0, 2, 0, 0)));
        var sw = Ui.Switch(value, v => { set(v); RefreshStage(); });
        sw.HorizontalAlignment = HorizontalAlignment.Right;
        g.Children.Add(sw);
        return g;
    }
}
