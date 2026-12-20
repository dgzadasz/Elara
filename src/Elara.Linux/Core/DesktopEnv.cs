namespace Elara.Core;

public enum Shell { Gnome, Kde, Xfce, Cinnamon, Mate, Other }

/// <summary>
/// The Linux side of "Deskspace": reads and writes desktop settings through gsettings, KDE's
/// kwriteconfig and xfconf-query. Each write records the previous value in the restore journal first.
/// Keys look like "gsettings|schema|key", "kde|file|group|key" or "xfconf|channel|property".
/// </summary>
public static class DesktopEnv
{
    public static Shell Kind { get; } = Detect();
    public static string Session => Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") ?? "unknown";

    static Shell Detect()
    {
        var d = (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? Environment.GetEnvironmentVariable("DESKTOP_SESSION") ?? "").ToUpperInvariant();
        if (d.Contains("KDE") || d.Contains("PLASMA")) return Shell.Kde;
        if (d.Contains("XFCE")) return Shell.Xfce;
        if (d.Contains("CINNAMON") || d.Contains("X-CINNAMON")) return Shell.Cinnamon;
        if (d.Contains("MATE")) return Shell.Mate;
        if (d.Contains("GNOME") || d.Contains("UNITY") || d.Contains("UBUNTU") || d.Contains("POP") || d.Contains("BUDGIE")) return Shell.Gnome;
        return Shell.Other;
    }

    public static string Name => Kind switch
    {
        Shell.Gnome => "GNOME", Shell.Kde => "KDE Plasma", Shell.Xfce => "Xfce", Shell.Cinnamon => "Cinnamon", Shell.Mate => "MATE",
        _ => OperatingSystem.IsLinux() ? "Unknown desktop" : "Not Linux (preview)",
    };

    public static string Distro
    {
        get
        {
            try
            {
                var line = File.ReadLines("/etc/os-release").FirstOrDefault(l => l.StartsWith("PRETTY_NAME="));
                if (line is not null) return line[12..].Trim('"');
            }
            catch { }
            return OperatingSystem.IsLinux() ? "Linux" : Environment.OSVersion.VersionString;
        }
    }

    // ---------- raw access ----------

    public static string? RawGet(string key)
    {
        var p = key.Split('|');
        return p[0] switch
        {
            "gsettings" => Sh.Run("gsettings", "get", p[1], p[2]) is (0, var o) ? o : null,
            "kde" => Sh.Run(KReadConfig, "--file", p[1], "--group", p[2], "--key", p[3]) is (0, var o) ? o : null,
            "xfconf" => Sh.Run("xfconf-query", "-c", p[1], "-p", p[2]) is (0, var o) ? o : null,
            _ => null,
        };
    }

    public static bool RawSet(string key, string value)
    {
        var p = key.Split('|');
        return p[0] switch
        {
            "gsettings" => Sh.Run("gsettings", "set", p[1], p[2], value).Code == 0,
            "kde" => Sh.Run(KWriteConfig, "--file", p[1], "--group", p[2], "--key", p[3], value).Code == 0,
            "xfconf" => Sh.Run("xfconf-query", "-c", p[1], "-p", p[2], "-s", value).Code == 0,
            "kdecs" => Sh.Run("plasma-apply-colorscheme", value).Code == 0,
            _ => false,
        };
    }

    public static bool Set(string key, string value)
    {
        var old = RawGet(key);
        if (old is null) return false;
        if (old == value) return true;
        Journal.Remember(key, old);
        return RawSet(key, value);
    }

    static string KWriteConfig => Sh.Has("kwriteconfig6") ? "kwriteconfig6" : "kwriteconfig5";
    static string KReadConfig => Sh.Has("kreadconfig6") ? "kreadconfig6" : "kreadconfig5";

    static readonly Dictionary<string, bool> SchemaKeys = [];

    /// <summary>True when gsettings knows this schema and key on this system.</summary>
    public static bool Supports(string schema, string key)
    {
        var id = schema + "|" + key;
        lock (SchemaKeys)
        {
            if (SchemaKeys.TryGetValue(id, out var v)) return v;
            var (code, o) = Sh.Run("gsettings", "list-keys", schema);
            return SchemaKeys[id] = code == 0 && o.Split('\n').Any(l => l.Trim() == key);
        }
    }

    // ---------- typed helpers ----------

    public static bool? GetBool(string schema, string key) => Supports(schema, key) ? RawGet($"gsettings|{schema}|{key}") == "true" : null;
    public static bool SetBool(string schema, string key, bool v) => Set($"gsettings|{schema}|{key}", v ? "true" : "false");
    public static string? GetString(string schema, string key) => Supports(schema, key) ? RawGet($"gsettings|{schema}|{key}")?.Trim('\'') : null;
    public static bool SetString(string schema, string key, string v) => Set($"gsettings|{schema}|{key}", $"'{v.Replace("'", "\\'")}'");
    public static double? GetDouble(string schema, string key)
        => Supports(schema, key) && double.TryParse(RawGet($"gsettings|{schema}|{key}")?.Split(' ').Last(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;
    public static bool SetDouble(string schema, string key, double v) => Set($"gsettings|{schema}|{key}", v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));

    public const string Interface = "org.gnome.desktop.interface";
    public const string Dock = "org.gnome.shell.extensions.dash-to-dock";

    // ---------- appearance ----------

    public static bool? DarkMode
    {
        get => Kind switch
        {
            Shell.Gnome => GetString(Interface, "color-scheme") is { } s ? s == "prefer-dark" : null,
            Shell.Kde => RawGet("kde|kdeglobals|General|ColorScheme") is { } c ? c.Contains("Dark", StringComparison.OrdinalIgnoreCase) : null,
            Shell.Xfce => RawGet("xfconf|xsettings|/Net/ThemeName") is { } t ? t.Contains("dark", StringComparison.OrdinalIgnoreCase) : null,
            Shell.Cinnamon => GetString("org.cinnamon.desktop.interface", "gtk-theme") is { } t ? t.Contains("dark", StringComparison.OrdinalIgnoreCase) : null,
            _ => null,
        };
    }

    public static bool SetDark(bool dark)
    {
        switch (Kind)
        {
            case Shell.Gnome:
                var ok = SetString(Interface, "color-scheme", dark ? "prefer-dark" : "default");
                // older apps still follow the GTK theme name
                if (GetString(Interface, "gtk-theme") is { } t && t.StartsWith("Adwaita")) SetString(Interface, "gtk-theme", dark ? "Adwaita-dark" : "Adwaita");
                return ok;
            case Shell.Kde:
                if (RawGet("kde|kdeglobals|General|ColorScheme") is { } prev) Journal.Remember("kdecs|scheme", prev);
                return Sh.Run("plasma-apply-colorscheme", dark ? "BreezeDark" : "BreezeLight").Code == 0;
            case Shell.Xfce:
                return Set("xfconf|xsettings|/Net/ThemeName", dark ? "Adwaita-dark" : "Adwaita");
            case Shell.Cinnamon:
                return SetString("org.cinnamon.desktop.interface", "gtk-theme", dark ? "Mint-Y-Dark" : "Mint-Y");
            default: return false;
        }
    }

    public static readonly string[] Accents = ["blue", "teal", "green", "yellow", "orange", "red", "pink", "purple", "slate"];
    public static readonly string[] AccentHex = ["#3584E4", "#2190A4", "#3A944A", "#C88800", "#ED5B00", "#E62D42", "#D56199", "#9141AC", "#6F8396"];
    public static bool AccentSupported => Kind == Shell.Gnome && Supports(Interface, "accent-color");

    // ---------- wallpaper ----------

    public static string? Wallpaper
    {
        get
        {
            string? uri = Kind switch
            {
                Shell.Gnome => GetString("org.gnome.desktop.background", DarkMode == true ? "picture-uri-dark" : "picture-uri"),
                Shell.Cinnamon => GetString("org.cinnamon.desktop.background", "picture-uri"),
                Shell.Mate => GetString("org.mate.background", "picture-filename"),
                _ => null,
            };
            if (uri is null) return null;
            return uri.StartsWith("file://") ? Uri.UnescapeDataString(uri[7..]) : uri;
        }
    }

    public static bool SetWallpaper(string file)
    {
        var uri = new Uri(file).AbsoluteUri;
        switch (Kind)
        {
            case Shell.Gnome:
                var a = SetString("org.gnome.desktop.background", "picture-uri", uri);
                if (Supports("org.gnome.desktop.background", "picture-uri-dark")) SetString("org.gnome.desktop.background", "picture-uri-dark", uri);
                SetString("org.gnome.desktop.background", "picture-options", "zoom");
                return a;
            case Shell.Cinnamon: return SetString("org.cinnamon.desktop.background", "picture-uri", uri);
            case Shell.Mate: return SetString("org.mate.background", "picture-filename", file);
            case Shell.Kde: return Sh.Run("plasma-apply-wallpaperimage", file).Code == 0;
            case Shell.Xfce:
                var props = Sh.Run("xfconf-query", "-c", "xfce4-desktop", "-l").Out.Split('\n').Where(p => p.EndsWith("/last-image")).ToList();
                foreach (var p in props) Set($"xfconf|xfce4-desktop|{p.Trim()}", file);
                return props.Count > 0;
            default:
                return Sh.Has("feh") && Sh.Run("feh", "--bg-fill", file).Code == 0;
        }
    }

    public static bool CanSetWallpaper => Kind != Shell.Other || Sh.Has("feh");

    // ---------- themes installed on this system ----------

    static IEnumerable<string> ThemeRoots(string sub) =>
        [Path.Combine("/usr/share", sub), Path.Combine(Paths.DataHome, sub), Path.Combine(Paths.Home, "." + sub)];

    public static List<string> GtkThemes() => ThemeRoots("themes").Where(Directory.Exists)
        .SelectMany(Directory.GetDirectories).Where(d => Directory.Exists(Path.Combine(d, "gtk-3.0")) || Directory.Exists(Path.Combine(d, "gtk-4.0")))
        .Select(Path.GetFileName).OfType<string>().Distinct().Order().ToList();

    public static List<string> IconThemes() => ThemeRoots("icons").Where(Directory.Exists)
        .SelectMany(Directory.GetDirectories).Where(d => File.Exists(Path.Combine(d, "index.theme")) && Directory.EnumerateDirectories(d).Any(x => !x.EndsWith("cursors")))
        .Select(Path.GetFileName).OfType<string>().Where(n => n != "default" && n != "hicolor").Distinct().Order().ToList();

    public static List<string> CursorThemes() => ThemeRoots("icons").Where(Directory.Exists)
        .SelectMany(Directory.GetDirectories).Where(d => Directory.Exists(Path.Combine(d, "cursors")))
        .Select(Path.GetFileName).OfType<string>().Where(n => n != "default").Distinct().Order().ToList();
}
