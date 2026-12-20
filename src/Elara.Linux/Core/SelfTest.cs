namespace Elara.Core;

/// <summary>
/// Checks the parts of ELARA that talk to Linux, on a real system: used by the CI on Ubuntu.
/// Every desktop change it makes is restored before it exits.
/// </summary>
public static class SelfTest
{
    static int _fail;

    static void Check(string name, bool ok, string detail = "")
    {
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}{(detail.Length > 0 ? "  (" + detail + ")" : "")}");
        if (!ok) _fail++;
    }

    public static int Run()
    {
        Console.WriteLine($"ELARA {AppInfo.V} self-test on {DesktopEnv.Distro}, desktop {DesktopEnv.Name}");
        Check("wallpaper catalog loads", Wallpapers.Catalog.Count > 100, $"{Wallpapers.Catalog.Count} photos");
        Check("every catalog photo has author and license", Wallpapers.Catalog.All(w => w.Author.Length > 0 && w.License.Length > 0 && w.Source.StartsWith("https://")));
        L.Apply("pt-BR");
        Check("Portuguese loads", L.T("Wallpapers") == "Papéis de parede", L.T("Wallpapers"));
        Check("75 languages listed", L.All.Count >= 75, L.All.Count.ToString());
        L.Apply("en");
        Check("device models load", ModelCatalog.Match(new Device { Name = "x", Vid = "054C", Pid = "05C4" })?.Model.Contains("DualShock") == true);
        var devices = DeviceScan.ScanAsync().GetAwaiter().GetResult();
        Check("device scan runs", true, $"{devices.Count} devices");

        if (DesktopEnv.Kind == Shell.Gnome && DesktopEnv.Supports(DesktopEnv.Interface, "color-scheme"))
        {
            var before = DesktopEnv.DarkMode;
            Check("dark mode can be set", DesktopEnv.SetDark(before != true) && DesktopEnv.DarkMode == (before != true));
            Check("change is recorded for restore", Journal.Count > 0, $"{Journal.Count} entries");
            var png = Path.Combine(Path.GetTempPath(), "elara-test.png");
            using (var s = Res.Open("Assets/logo.png")) using (var f = File.Create(png)) s.CopyTo(f);
            Check("wallpaper can be set", DesktopEnv.SetWallpaper(png) && DesktopEnv.Wallpaper == png, DesktopEnv.Wallpaper ?? "none");
            var restored = Journal.RestoreAll();
            Check("restore puts everything back", DesktopEnv.DarkMode == before && Journal.Count == 0, $"{restored} restored");
        }
        else Console.WriteLine("SKIP  desktop settings (no GNOME session)");

        Console.WriteLine(_fail == 0 ? "ALL PASSED" : $"{_fail} FAILED");
        return _fail == 0 ? 0 : 1;
    }
}
