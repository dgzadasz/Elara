using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Elara.Core;

/// <summary>
/// Game-related Windows settings ELARA changes itself. All of them are per-user values listed in
/// RestoreEngine.Managed, so a snapshot is taken first and every change can be undone.
/// </summary>
public static class Performance
{
    public const string GameBar = @"Software\Microsoft\GameBar";
    public const string GameConfig = @"System\GameConfigStore";
    public const string GameDvr = @"Software\Microsoft\Windows\CurrentVersion\GameDVR";
    public const string Mouse = @"Control Panel\Mouse";
    public const string GpuPrefs = @"Software\Microsoft\DirectX\UserGpuPreferences";

    static object? Get(string path, string name)
    {
        using var k = Registry.CurrentUser.OpenSubKey(path);
        return k?.GetValue(name);
    }

    static void Set(string path, string name, object value, RegistryValueKind kind)
    {
        if (!RestoreEngine.Managed.Contains((path, name))) throw new InvalidOperationException($"{path}\\{name} is not a managed value");
        RestoreEngine.EnsureSessionSnapshot();
        using var k = Registry.CurrentUser.CreateSubKey(path, true);
        k.SetValue(name, value, kind);
        Log.Info($"set HKCU\\{path}\\{name} = {value}");
    }

    /// <summary>Windows gives the game priority and pauses background work. On by default on Windows 11.</summary>
    public static bool GameMode
    {
        get => Get(GameBar, "AutoGameModeEnabled") is not int v || v != 0;
        set => Set(GameBar, "AutoGameModeEnabled", value ? 1 : 0, RegistryValueKind.DWord);
    }

    /// <summary>Background recording of the last minutes of gameplay (Game DVR). Costs some FPS.</summary>
    public static bool BackgroundRecording
    {
        get => Get(GameConfig, "GameDVR_Enabled") is not int v || v != 0;
        set
        {
            Set(GameConfig, "GameDVR_Enabled", value ? 1 : 0, RegistryValueKind.DWord);
            Set(GameDvr, "AppCaptureEnabled", value ? 1 : 0, RegistryValueKind.DWord);
        }
    }

    /// <summary>"Enhance pointer precision". Off gives 1:1 aim, which most players prefer.</summary>
    public static bool MouseAcceleration
    {
        get => Get(Mouse, "MouseSpeed") as string != "0";
        set
        {
            Set(Mouse, "MouseSpeed", value ? "1" : "0", RegistryValueKind.String);
            Set(Mouse, "MouseThreshold1", value ? "6" : "0", RegistryValueKind.String);
            Set(Mouse, "MouseThreshold2", value ? "10" : "0", RegistryValueKind.String);
            ApplyMouse();
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SystemParametersInfo(uint action, uint param, int[] vparam, uint flags);

    /// <summary>Makes the mouse values in the registry take effect now, without signing out.</summary>
    public static void ApplyMouse()
    {
        int P(string n) => int.TryParse(Get(Mouse, n) as string, out var v) ? v : 0;
        SystemParametersInfo(0x0004 /* SPI_SETMOUSE */, 0, [P("MouseThreshold1"), P("MouseThreshold2"), P("MouseSpeed")], 0x02 /* SPIF_SENDCHANGE */);
    }

    static Dictionary<string, string> DxSettings()
    {
        var raw = Get(GpuPrefs, "DirectXUserGlobalSettings") as string ?? "";
        return raw.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2)).Where(p => p.Length == 2)
            .ToDictionary(p => p[0], p => p[1]);
    }

    /// <summary>"Optimizations for windowed games": lower latency for DX10/11 games in windowed and borderless mode.</summary>
    public static bool WindowedOptimizations
    {
        get => DxSettings().TryGetValue("SwapEffectUpgradeEnable", out var v) && v == "1";
        set
        {
            var d = DxSettings();
            d["SwapEffectUpgradeEnable"] = value ? "1" : "0";
            Set(GpuPrefs, "DirectXUserGlobalSettings", string.Concat(d.Select(kv => $"{kv.Key}={kv.Value};")), RegistryValueKind.String);
        }
    }

    /// <summary>Hardware-accelerated GPU scheduling. System-wide; read only here, changed in Windows Settings.</summary>
    public static bool? GpuScheduling
    {
        get
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers");
            return k?.GetValue("HwSchMode") is int v ? v == 2 : null;
        }
    }

    /// <summary>One click for games: everything above in its faster position, plus the fastest power plan.</summary>
    public static void ApplyGamingProfile()
    {
        RestoreEngine.Capture("Before the gaming profile");
        GameMode = true;
        BackgroundRecording = false;
        MouseAcceleration = false;
        WindowedOptimizations = true;
        var best = PowerPlans.List().OrderByDescending(p => p.Rank).FirstOrDefault();
        if (best is not null && best.Rank > 1) PowerPlans.SetActive(best.Id);
    }
}

public sealed record PowerPlan(string Id, string Name, bool Active)
{
    public int Rank => Id switch
    {
        PowerPlans.Ultimate => 3,
        PowerPlans.High => 2,
        PowerPlans.Balanced => 1,
        _ => Has("Ultimate", "Máximo", "Maximo", "Höchstleistung", "Ultime", "Ultimativ", "Massime") ? 3
           : Has("High", "Alto", "Hohe", "Élevées", "Elevate") ? 2 : 0,
    };

    bool Has(params string[] words) => words.Any(w => Name.Contains(w, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Windows power plans through powercfg, the same tool the Control Panel uses.</summary>
public static class PowerPlans
{
    public const string Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";
    public const string High = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    public const string Ultimate = "e9a42b02-d5df-448d-aa00-03f14749eb61";

    static (int Code, string Out) Run(string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("powercfg", args) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true })!;
            var o = p.StandardOutput.ReadToEnd();
            p.WaitForExit(10000);
            return (p.ExitCode, o);
        }
        catch (Exception ex) { Log.Warn($"powercfg {args}: {ex.Message}"); return (-1, ""); }
    }

    public static List<PowerPlan> List()
    {
        var list = new List<PowerPlan>();
        foreach (Match m in Regex.Matches(Run("/list").Out, @"([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})\s+\((.+?)\)\s*(\*)?", RegexOptions.IgnoreCase))
            list.Add(new(m.Groups[1].Value.ToLowerInvariant(), m.Groups[2].Value.Trim(), m.Groups[3].Success));
        return list;
    }

    public static string? ActiveId() => Regex.Match(Run("/getactivescheme").Out, "[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}", RegexOptions.IgnoreCase).Value is { Length: > 0 } v ? v.ToLowerInvariant() : null;

    public static bool SetActive(string id)
    {
        RestoreEngine.EnsureSessionSnapshot();
        var ok = Run($"/setactive {id}").Code == 0;
        Log.Info($"power plan {id}: {(ok ? "active" : "failed")}");
        return ok;
    }

    /// <summary>Adds Microsoft's hidden Ultimate Performance plan (a copy of it) and returns its id.</summary>
    public static string? AddUltimate()
    {
        var m = Regex.Match(Run($"-duplicatescheme {Ultimate}").Out, "[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}", RegexOptions.IgnoreCase);
        return m.Success ? m.Value.ToLowerInvariant() : null;
    }
}

public sealed record WinUtilTweak(string Key, string Title, string Description, bool Advanced);

/// <summary>
/// Runs Chris Titus Tech's WinUtil (https://christitus.com/win, open source, MIT) with the tweaks the
/// user picked in ELARA. WinUtil is downloaded fresh from christitus.com each time, runs with
/// administrator rights after Windows asks, and applies the selection without its own window.
/// </summary>
public static class WinUtil
{
    public const string Source = "https://github.com/ChrisTitusTech/winutil";
    const string TweaksUrl = "https://raw.githubusercontent.com/ChrisTitusTech/winutil/main/config/tweaks.json";

    public const string RestorePoint = "WPFTweaksRestorePoint";

    public static readonly WinUtilTweak[] Catalog =
    [
        new("WPFTweaksTelemetry", "Telemetry", "Stops most diagnostic data Windows sends to Microsoft.", false),
        new("WPFTweaksActivity", "Activity history", "Windows stops recording and uploading what you do. Clipboard history keeps working.", false),
        new("WPFTweaksConsumerFeatures", "Suggested apps", "No more apps installed or promoted on their own.", false),
        new("WPFTweaksLocation", "Location tracking", "Turns off location tracking.", false),
        new("WPFTweaksServices", "Services to manual", "Services you rarely use start only when needed, freeing memory.", false),
        new("WPFTweaksDeliveryOptimization", "Update sharing", "Your connection is no longer used to send updates to other PCs.", false),
        new("WPFTweaksWPBT", "Vendor boot programs (WPBT)", "Stops the PC maker from running programs at boot.", false),
        new("WPFTweaksDisableExplorerAutoDiscovery", "Faster folders", "File Explorer stops guessing folder types, which slows large folders.", false),
        new("WPFTweaksPreventDeviceMetadataFromNetwork", "No companion apps for devices", "Plugging in a device no longer installs extra software.", false),
        new("WPFTweaksEndTaskOnTaskbar", "End task from the taskbar", "Right-click a program on the taskbar to close it.", false),
        new("WPFTweaksDeleteTempFiles", "Delete temporary files", "Empties the TEMP folders.", false),
        new("WPFTweaksDiskCleanup", "Disk Cleanup", "Runs Disk Cleanup on C: and removes old Windows Update files. Takes a while.", false),
        new("WPFTweaksHiber", "Hibernation off", "Frees disk space the size of your memory. Not recommended on laptops.", false),
        new("WPFTweaksWidget", "Remove Widgets", "Removes the Widgets board from the taskbar.", false),
        new("WPFTweaksDisplay", "Visual effects for performance", "Turns off animations and shadows across Windows for more speed.", true),
        new("WPFTweaksDisableBGapps", "Background apps off", "Store apps no longer run in the background.", true),
        new("WPFTweaksTeredo", "Teredo off", "Removes an IPv6 tunnel that can add latency. A few games and Xbox features may need it.", true),
        new("WPFTweaksIPv46", "Prefer IPv4", "Can lower latency on home networks.", true),
        new("WPFTweaksDisableSearchIndexing", "Search indexing off", "Less disk activity; searching files gets slower.", true),
        new("WPFTweaksStorage", "Storage Sense off", "Windows stops deleting temporary files on its own.", true),
        new("WPFTweaksSvcHostSplitting", "Fewer svchost processes", "Groups services to use a little less memory.", true),
        new("WPFTweaksDisableStoreSearch", "No Store results in search", "Search stops suggesting Microsoft Store content.", true),
        new("WPFTweaksEdgeDebloat", "Quieter Microsoft Edge", "Turns off Edge telemetry, popups and extras.", true),
        new("WPFTweaksWindowsAI", "Remove Windows AI", "Removes and disables Copilot, Recall and other AI features.", true),
        new("WPFTweaksRemoveOneDrive", "Remove OneDrive", "Uninstalls OneDrive. Files already on this PC stay.", true),
        new("WPFTweaksRightClickMenu", "Classic right-click menu", "Brings back the full File Explorer context menu.", true),
        new("WPFTweaksReservedStorage", "Reserved storage off", "Frees 7 to 10 GB Windows keeps for updates. Only for small drives.", true),
    ];

    /// <summary>WinUtil's own presets (config/preset.json), without the restore point, which ELARA handles separately.</summary>
    public static readonly Dictionary<string, string[]> Presets = new()
    {
        ["Minimal"] = ["WPFTweaksConsumerFeatures", "WPFTweaksWPBT", "WPFTweaksServices", "WPFTweaksTelemetry"],
        ["Standard"] = ["WPFTweaksActivity", "WPFTweaksConsumerFeatures", "WPFTweaksDisableExplorerAutoDiscovery", "WPFTweaksWPBT", "WPFTweaksLocation", "WPFTweaksServices",
            "WPFTweaksTelemetry", "WPFTweaksDeliveryOptimization", "WPFTweaksDiskCleanup", "WPFTweaksDeleteTempFiles", "WPFTweaksEndTaskOnTaskbar"],
        ["Advanced"] = ["WPFTweaksActivity", "WPFTweaksConsumerFeatures", "WPFTweaksDisableExplorerAutoDiscovery", "WPFTweaksWPBT", "WPFTweaksLocation", "WPFTweaksServices",
            "WPFTweaksTelemetry", "WPFTweaksDeliveryOptimization", "WPFTweaksDeleteTempFiles", "WPFTweaksEndTaskOnTaskbar", "WPFTweaksDisableStoreSearch", "WPFTweaksWidget",
            "WPFTweaksRemoveOneDrive", "WPFTweaksWindowsAI", "WPFTweaksRightClickMenu"],
        // ELARA's own pick for games, from the same WinUtil tweaks
        ["Gaming"] = ["WPFTweaksServices", "WPFTweaksTelemetry", "WPFTweaksDeliveryOptimization", "WPFTweaksConsumerFeatures", "WPFTweaksDisplay", "WPFTweaksDisableBGapps",
            "WPFTweaksTeredo", "WPFTweaksDeleteTempFiles"],
    };

    /// <summary>Tweak names in WinUtil's current release, so a renamed one is skipped instead of failing the run.</summary>
    static async Task<HashSet<string>?> LiveKeysAsync()
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Elara");
            var text = await http.GetStringAsync(TweaksUrl);
            return Regex.Matches(text, "^\\s*\"(WPF\\w+)\"\\s*:\\s*\\{", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToHashSet();
        }
        catch (Exception ex) { Log.Warn($"winutil catalog: {ex.Message}"); return null; }
    }

    public sealed record Result(int Code, List<string> Applied, List<string> Skipped, bool Cancelled);

    public static async Task<Result> ApplyAsync(IEnumerable<string> keys, bool restorePoint)
    {
        var wanted = (restorePoint ? new[] { RestorePoint } : []).Concat(keys).Distinct().ToList();
        var live = await LiveKeysAsync();
        var applied = live is null ? wanted : wanted.Where(live.Contains).ToList();
        var skipped = wanted.Except(applied).ToList();
        if (applied.Count == 0) return new(0, applied, skipped, false);

        var config = Path.Combine(Path.GetTempPath(), $"elara-winutil-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        File.WriteAllText(config, JsonSerializer.Serialize(applied));
        var command = $"& ([ScriptBlock]::Create((irm https://christitus.com/win))) -Config '{config.Replace("'", "''")}'; $c = $LASTEXITCODE; Start-Sleep -Seconds 6; exit $c";
        Log.Info($"winutil: running {applied.Count} tweaks ({string.Join(", ", applied)}); skipped {string.Join(", ", skipped)}");
        try
        {
            using var p = Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -Command \"{command}\"")
            {
                UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Normal,
            })!;
            await p.WaitForExitAsync();
            Log.Info($"winutil finished with code {p.ExitCode}");
            var s = AppSettings.Current;
            s.WinUtilLastRun = DateTime.Now;
            s.WinUtilLastCode = p.ExitCode;
            s.Save();
            return new(p.ExitCode, applied, skipped, false);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return new(-1, [], wanted, true); // the user said no to the administrator prompt
        }
        finally { try { File.Delete(config); } catch { } }
    }

    /// <summary>Opens the full WinUtil window: installs, every tweak, undo, Windows Update settings.</summary>
    public static void OpenFull()
    {
        try
        {
            Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"irm https://christitus.com/win | iex\"") { UseShellExecute = true, Verb = "runas" });
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { }
    }
}
