using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Elara.Core;

public sealed record LanguageInfo(string Code, string Name, string English, bool Rtl, int Coverage)
{
    public string CoverageLabel => Coverage >= 95 ? "Complete" : "Menus and common actions";
}

/// <summary>
/// Interface translation. The English text is the key, so the UI code stays plain English.
/// Every TextBlock is translated the moment it appears on screen, which covers pages, dialogs,
/// menus and template content without each page having to know about languages.
/// Templates with numbers use {0}, {1}…: "{0} images" matches "20 images".
/// </summary>
public static class Loc
{
    const string Pack = "pack://application:,,,/Languages/";
    static Dictionary<string, string> _map = new(StringComparer.Ordinal);
    static Dictionary<string, string> _folded = new(StringComparer.OrdinalIgnoreCase);
    static List<(Regex Pattern, string Target)> _templates = [];
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextBlock, string> Done = new();
    static readonly HashSet<Visual> Pending = [];

    public static List<LanguageInfo> Languages { get; private set; } = [];
    public static LanguageInfo Current { get; private set; } = new("en", "English", "English", false, 100);
    public static bool IsAuto => string.IsNullOrEmpty(AppSettings.Current.Language);
    public static event Action? Changed;

    /// <summary>Folder where people can drop their own language files (same format as the built-in ones).</summary>
    public static string CustomFolder => Path.Combine(AppPaths.Root, "languages");

    public static void Init()
    {
        Languages = LoadIndex();
        var wanted = IsAuto ? Detect() : AppSettings.Current.Language;
        Load(wanted);
    }

    /// <summary>The Windows display language, matched to the closest available translation.</summary>
    public static string Detect()
    {
        var ui = CultureInfo.CurrentUICulture;
        foreach (var c in new[] { ui.Name, ui.TwoLetterISOLanguageName, ui.Parent.Name })
        {
            var hit = Languages.FirstOrDefault(l => l.Code.Equals(c, StringComparison.OrdinalIgnoreCase));
            if (hit is not null) return hit.Code;
        }
        var two = Languages.FirstOrDefault(l => l.Code.Split('-')[0].Equals(ui.TwoLetterISOLanguageName, StringComparison.OrdinalIgnoreCase));
        return two?.Code ?? "en";
    }

    /// <summary>Choose a language; null or empty follows Windows.</summary>
    public static void Set(string? code)
    {
        AppSettings.Current.Language = code ?? "";
        AppSettings.Current.Save();
        Load(string.IsNullOrEmpty(code) ? Detect() : code);
        Changed?.Invoke();
    }

    static void Load(string code)
    {
        Current = Languages.FirstOrDefault(l => l.Code == code) ?? Languages.FirstOrDefault(l => l.Code == "en") ?? Current;
        _map = new(StringComparer.Ordinal);
        if (Current.Code != "en")
        {
            foreach (var (k, v) in ReadBuiltIn(Current.Code)) _map[k] = v;
            foreach (var (k, v) in ReadCustom(Current.Code)) _map[k] = v;
        }
        _folded = new(StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in _map.OrderBy(kv => kv.Key.Any(char.IsLower) ? 0 : 1)) _folded.TryAdd(k, v);
        _templates = _map.Where(kv => kv.Key.Contains("{0}"))
            .OrderByDescending(kv => kv.Key.Length)
            .Select(kv => (new Regex("^" + Regex.Replace(Regex.Escape(kv.Key), @"\\\{(\d)}", "(?<p$1>.+?)") + "$", RegexOptions.Singleline | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase), kv.Value))
            .ToList();

        try
        {
            var culture = CultureInfo.GetCultureInfo(Current.Code);
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            Thread.CurrentThread.CurrentUICulture = culture;
            if (!IsAuto)
            {
                CultureInfo.DefaultThreadCurrentCulture = culture;
                Thread.CurrentThread.CurrentCulture = culture;
            }
        }
        catch (CultureNotFoundException) { }
        Log.Info($"language: {Current.Code} ({(IsAuto ? "from Windows" : "chosen")}), {_map.Count} strings");
    }

    public static string T(string text)
    {
        if (_map.Count == 0 || string.IsNullOrWhiteSpace(text)) return text;
        if (_map.TryGetValue(text, out var hit)) return hit;

        // labels written in capitals reuse the normal translation
        if (_folded.TryGetValue(text, out var folded))
            return text.Any(char.IsLetter) && text.Where(char.IsLetter).All(char.IsUpper) ? folded.ToUpper(CultureInfo.CurrentUICulture) : folded;

        // keep surrounding spaces and trailing arrows out of the lookup
        var trimmed = text.Trim().TrimEnd('\u2197', '\u2192').Trim();
        if (trimmed.Length != text.Length && trimmed.Length > 0 && _folded.ContainsKey(trimmed))
            return text.Replace(trimmed, T(trimmed));

        foreach (var (pattern, target) in _templates)
        {
            var m = pattern.Match(text);
            if (!m.Success) continue;
            var result = target;
            for (int i = 0; i < 6; i++)
            {
                var g = m.Groups["p" + i];
                if (g.Success) result = result.Replace("{" + i + "}", T(g.Value));
            }
            return text.Any(char.IsLetter) && text.Where(char.IsLetter).All(char.IsUpper) ? result.ToUpper(CultureInfo.CurrentUICulture) : result;
        }
        return text;
    }

    /// <summary>
    /// Keeps a window translated: after each layout pass the visual tree is scanned once and
    /// any text that is new or changed since the last scan is translated before it is drawn.
    /// </summary>
    public static void Watch(Visual root)
    {
        if (root is not FrameworkElement fe) return;
        // LayoutUpdated runs inside WPF's layout pass, before the frame is drawn. Translating right here
        // (not in a later dispatcher job) means English text never reaches the screen: a changed Text makes
        // the layout manager measure again in the same pass, and only then is the frame rendered.
        fe.LayoutUpdated += (_, _) => WalkNow(root);
        Schedule(root);
        if (Environment.GetEnvironmentVariable("ELARA_I18N_PROBE") == "1") Probe(root);
    }

    /// <summary>Test aid: counts text drawn while still untranslated, once per rendered frame.</summary>
    static void Probe(Visual root)
    {
        int frames = 0, flashes = 0;
        System.Windows.Media.CompositionTarget.Rendering += (_, _) =>
        {
            frames++;
            int n = 0;
            void Scan(DependencyObject d)
            {
                if (d is TextBlock tb && tb.IsVisible && tb.Text.Length >= 2 && tb.Inlines.Count <= 1 && T(tb.Text) != tb.Text) { n++; if (flashes < 40) Log.Info($"i18n probe: untranslated on screen: \"{tb.Text}\""); }
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) Scan(VisualTreeHelper.GetChild(d, i));
            }
            Scan(root);
            flashes += n;
            if (frames % 300 == 0 || n > 0) Log.Info($"i18n probe: frame {frames}, untranslated now {n}, total {flashes}");
        };
    }

    static bool _walking;

    static void WalkNow(Visual root)
    {
        if (_walking || _map.Count == 0) return;
        _walking = true;
        try { Walk(root); }
        finally { _walking = false; }
    }

    static void Schedule(Visual root)
    {
        if (_map.Count == 0 || !Pending.Add(root)) return;
        root.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            Pending.Remove(root);
            Walk(root);
        });
    }

    public static void Walk(DependencyObject node)
    {
        if (_map.Count == 0) return;
        if (node is TextBlock tb) Translate(tb);
        int n = VisualTreeHelper.GetChildrenCount(node);
        for (int i = 0; i < n; i++) Walk(VisualTreeHelper.GetChild(node, i));
    }

    static void Translate(TextBlock tb)
    {
        var text = tb.Text;
        if (Done.TryGetValue(tb, out var last) && last == text) return;
        string result = text;
        if (text.Length >= 2 && text.Length <= 400 && tb.Inlines.Count <= 1)
        {
            var t = T(text);
            // documentation screenshots never show the real account name
            if (App.CaptureDir is not null) t = t.Replace(@"\Users\" + Environment.UserName, @"\Users\you", StringComparison.OrdinalIgnoreCase);
            if (t != text) { tb.Text = t; result = tb.Text; }
        }
        // in right-to-left languages, text that stays in a left-to-right script keeps its own order
        if (Current.Rtl && !result.Any(IsRtlChar) && result.Any(char.IsLetterOrDigit))
        {
            if (tb.FlowDirection != FlowDirection.LeftToRight)
            {
                if (tb.TextAlignment == TextAlignment.Left) tb.TextAlignment = TextAlignment.Right;
                tb.FlowDirection = FlowDirection.LeftToRight;
            }
        }
        Done.AddOrUpdate(tb, result);
    }

    static bool IsRtlChar(char c) => c is >= '\u0590' and <= '\u08FF' or >= '\uFB1D' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFF';

    // ---- files -----------------------------------------------------------------

    sealed record IndexEntry(string code, string name, string english, bool rtl, int coverage);

    static List<LanguageInfo> LoadIndex()
    {
        var list = new List<LanguageInfo>();
        try
        {
            using var s = Application.GetResourceStream(new Uri(Pack + "index.json")).Stream;
            foreach (var e in JsonSerializer.Deserialize<List<IndexEntry>>(s) ?? [])
                list.Add(new LanguageInfo(e.code, e.name, e.english, e.rtl, e.coverage));
        }
        catch (Exception ex) { Log.Warn($"language index: {ex.Message}"); }

        // custom files add languages that are not built in
        try
        {
            if (Directory.Exists(CustomFolder))
                foreach (var f in Directory.GetFiles(CustomFolder, "*.json"))
                {
                    var code = Path.GetFileNameWithoutExtension(f);
                    if (list.Any(l => l.Code.Equals(code, StringComparison.OrdinalIgnoreCase))) continue;
                    string name = code;
                    try { name = CultureInfo.GetCultureInfo(code).NativeName; } catch (CultureNotFoundException) { }
                    list.Add(new LanguageInfo(code, name, name, false, 50));
                }
        }
        catch (Exception ex) { Log.Warn($"custom languages: {ex.Message}"); }

        if (!list.Any(l => l.Code == "en")) list.Insert(0, new LanguageInfo("en", "English", "English", false, 100));
        return list.OrderBy(l => l.English, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static Dictionary<string, string> ReadBuiltIn(string code)
    {
        try
        {
            var info = Application.GetResourceStream(new Uri(Pack + code + ".json"));
            if (info is null) return [];
            using var s = info.Stream;
            return JsonSerializer.Deserialize<Dictionary<string, string>>(s) ?? [];
        }
        catch (Exception ex) { Log.Warn($"language {code}: {ex.Message}"); return []; }
    }

    static Dictionary<string, string> ReadCustom(string code)
    {
        var file = Path.Combine(CustomFolder, code + ".json");
        if (!File.Exists(file)) return [];
        try
        {
            if (new FileInfo(file).Length > 2_000_000) return [];
            return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file)) ?? [];
        }
        catch (Exception ex) { Log.Warn($"custom language {code}: {ex.Message}"); return []; }
    }
}
