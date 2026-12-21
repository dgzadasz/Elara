using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Elara.Core;
using Elara.Deskspace;
using Elara.DeviceHub;

namespace Elara.UI;

/// <summary>One thing the global search can find: a page, a device, a theme or a setting.</summary>
public sealed record SearchHit(string Title, string Kind, string Glyph, string PageKey, object? Arg = null, Action? Run = null);

/// <summary>
/// Ctrl+K: finds pages, settings, devices and themes, all from live data, and opens them with Enter.
/// </summary>
public sealed class SearchPalette : Border
{
    /// <summary>Words people type for a page, besides its name. English; the translated page names are searched too.</summary>
    static readonly (string Key, string Words)[] Keywords =
    [
        ("wallpapers", "wallpaper background image photo video animated gif live"),
        ("widgets", "widget clock calendar weather music notes cpu ram gpu fps quick launch"),
        ("setups", "setup setups profile layout save export import rotation automatic"),
        ("themes", "theme mode dark light accent color"),
        ("taskbar", "taskbar alignment search task view transparency"),
        ("start", "start menu layout pins recommendations"),
        ("dock", "dock launcher"),
        ("desktop", "desktop icons studio preview"),
        ("mydevices", "devices mouse keyboard headset controller bluetooth usb"),
        ("history", "history connections connected disconnected log devices"),
        ("profiles", "profile profiles gaming work quiet focus power plan"),
        ("automations", "automation automations rules trigger when schedule auto"),
        ("marketplace", "marketplace package packages install share elarapkg store"),
        ("backup", "backup restore export save copy migrate"),
        ("diagnostics", "diagnostics problems check health report errors troubleshoot"),
        ("battery", "battery charge alerts"),
        ("devicesettings", "mouse speed pointer keyboard repeat sound"),
        ("optimization", "optimize winutil tweaks debloat christitus restore point"),
        ("fps", "fps counter overlay games game mode stretched resolution power plan"),
        ("monitor", "system monitor cpu gpu ram memory storage disk uptime processes temperature"),
        ("settings-general", "startup notifications data logs backups portable uninstall"),
        ("settings-appearance", "language motion animations effects"),
        ("settings-integrations", "integrations apps install vendor"),
        ("settings-updates", "updates version release"),
    ];

    readonly TextBox _box = new();
    readonly StackPanel _list = new();
    readonly IReadOnlyList<SearchHit> _pages;
    readonly Action<SearchHit> _open;
    List<SearchHit> _hits = [];
    int _index;

    public SearchPalette(IReadOnlyList<SearchHit> pages, Action<SearchHit> open)
    {
        _pages = pages;
        _open = open;
        Width = 640;
        Background = Ui.Brush("Surface2Brush");
        BorderBrush = new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(26);
        Padding = new Thickness(10);

        _box.Style = Ui.Res<Style>("Field");
        _box.FontSize = 16;
        _box.Margin = new Thickness(4, 4, 4, 8);
        _box.TextChanged += (_, _) => Refresh();
        _box.PreviewKeyDown += OnKey;

        var hint = Ui.Text("Enter opens  ·  ↑ ↓ move  ·  Esc closes", "Muted", new Thickness(14, 8, 0, 4));
        hint.FontSize = 11.5;
        Child = new StackPanel { Children = { _box, new ScrollViewer { MaxHeight = 420, Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, hint } };
        Loaded += (_, _) => { _box.Focus(); Keyboard.Focus(_box); };
        Refresh();
    }

    IEnumerable<SearchHit> Everything()
    {
        foreach (var p in _pages) yield return p;
        foreach (var d in DeviceService.Devices)
            yield return new SearchHit(d.Name, Loc.T(d.CategoryLabel), "\uE772", "device", d.Key);
        foreach (var m in Modes.All)
            yield return new SearchHit(Loc.T(m.Name), Loc.T("Theme"), "\uE790", "themes");
    }

    static int Score(SearchHit h, string q)
    {
        if (q.Length == 0) return h.Kind == Loc.T("Page") ? 1 : 0;
        var title = h.Title.ToLowerInvariant();
        if (title.StartsWith(q)) return 100;
        if (title.Contains(q)) return 60;
        var words = Keywords.FirstOrDefault(k => k.Key == h.PageKey && h.Kind == Loc.T("Page")).Words ?? "";
        if (words.Split(' ').Any(w => w.StartsWith(q))) return 40;
        if (h.Kind.ToLowerInvariant().Contains(q)) return 20;
        return 0;
    }

    void Refresh()
    {
        var q = _box.Text.Trim().ToLowerInvariant();
        _hits = Everything().Select(h => (h, s: Score(h, q))).Where(x => x.s > 0)
            .OrderByDescending(x => x.s).ThenBy(x => x.h.Title).Select(x => x.h).Take(12).ToList();
        _index = 0;
        Render();
    }

    void Render()
    {
        _list.Children.Clear();
        if (_hits.Count == 0)
        {
            _list.Children.Add(Ui.Text("Nothing found.", "Muted", new Thickness(14, 10, 0, 10)));
            return;
        }
        for (int i = 0; i < _hits.Count; i++)
        {
            var h = _hits[i];
            int at = i;
            var glyph = new TextBlock { Text = h.Glyph, FontFamily = Ui.Res<FontFamily>("IconFont"), FontSize = 15, Foreground = Ui.Brush("MutedBrush"), VerticalAlignment = VerticalAlignment.Center, Width = 30 };
            var title = Ui.Text(h.Title, "Body");
            title.VerticalAlignment = VerticalAlignment.Center;
            var kind = Ui.Text(h.Kind, "Muted");
            kind.VerticalAlignment = VerticalAlignment.Center;
            var row = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(kind, Dock.Right);
            row.Children.Add(kind);
            row.Children.Add(glyph);
            row.Children.Add(title);
            var b = new Border
            {
                Child = row, CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 10, 14, 10), Cursor = Cursors.Hand,
                Background = i == _index ? new SolidColorBrush(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF)) : Brushes.Transparent,
            };
            b.MouseEnter += (_, _) => { if (_index != at) { _index = at; Render(); } };
            b.MouseLeftButtonUp += (_, _) => _open(h);
            _list.Children.Add(b);
        }
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down && _hits.Count > 0) { _index = (_index + 1) % _hits.Count; Render(); e.Handled = true; }
        else if (e.Key == Key.Up && _hits.Count > 0) { _index = (_index - 1 + _hits.Count) % _hits.Count; Render(); e.Handled = true; }
        else if (e.Key == Key.Enter && _hits.Count > 0) { _open(_hits[_index]); e.Handled = true; }
    }
}
