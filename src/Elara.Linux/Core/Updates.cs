using System.Formats.Tar;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json.Nodes;

namespace Elara.Core;

public sealed record LinuxRelease(Version Version, string Tag, string Notes, string Url, string AssetName, string AssetUrl, long Size, string? Sha256);

/// <summary>
/// Same channel as the Windows edition: GitHub Releases of dgzadasz/Elara. The Linux asset is the
/// AppImage when ELARA runs as one, otherwise elara-linux-x64.tar.gz. Nothing is downloaded without
/// a published SHA-256, and nothing is installed until the user confirms.
/// </summary>
public static class Updates
{
    const string Api = "https://api.github.com/repos/dgzadasz/Elara/releases/latest";
    static readonly HttpClient Http = Make();
    public static LinuxRelease? Available { get; private set; }
    public static bool IsAppImage => Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 };

    static HttpClient Make()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd($"Elara/{AppInfo.V}");
        h.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return h;
    }

    public static async Task<LinuxRelease?> CheckAsync()
    {
        var json = JsonNode.Parse(await Http.GetStringAsync(Api))!;
        var tag = (string)json["tag_name"]!;
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var v)) return null;
        var assets = json["assets"]!.AsArray();
        var want = IsAppImage ? ".AppImage" : "linux-x64.tar.gz";
        var a = assets.FirstOrDefault(x => ((string)x!["name"]!).EndsWith(want, StringComparison.OrdinalIgnoreCase));
        Settings.Current.LastUpdateCheck = DateTime.Now;
        Settings.Current.Save();
        if (a is null) { Available = null; return null; }
        var digest = (string?)a["digest"];
        var r = new LinuxRelease(v, tag, (string?)json["body"] ?? "", (string)json["html_url"]!, (string)a["name"]!, (string)a["browser_download_url"]!, (long)a["size"]!,
            digest?.StartsWith("sha256:") == true ? digest[7..] : await SumFor(assets, (string)a["name"]!));
        Available = v > AppInfo.Version ? r : null;
        return r;
    }

    static async Task<string?> SumFor(JsonArray assets, string name)
    {
        var sums = assets.FirstOrDefault(x => ((string)x!["name"]!).StartsWith("SHA256SUMS", StringComparison.OrdinalIgnoreCase) && ((string)x["name"]!).Contains("linux", StringComparison.OrdinalIgnoreCase));
        if (sums is null) return null;
        var text = await Http.GetStringAsync((string)sums["browser_download_url"]!);
        return text.Split('\n').Select(l => l.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries)).FirstOrDefault(p => p.Length == 2 && p[1].Trim().TrimStart('*') == name)?[0];
    }

    /// <summary>Downloads and verifies the release; returns the path of the new ELARA program file.</summary>
    public static async Task<string> DownloadAsync(LinuxRelease r, IProgress<double> p)
    {
        if (r.Sha256 is null) throw new InvalidDataException("This release has no published SHA-256, so ELARA will not install it.");
        var dir = Paths.Dir(Path.Combine(Paths.Cache, "updates", r.Tag));
        var file = Path.Combine(dir, r.AssetName);
        using (var res = await Http.GetAsync(r.AssetUrl, HttpCompletionOption.ResponseHeadersRead))
        {
            res.EnsureSuccessStatusCode();
            await using var src = await res.Content.ReadAsStreamAsync();
            await using var dst = File.Create(file);
            var buf = new byte[1 << 16];
            long done = 0; int n;
            while ((n = await src.ReadAsync(buf)) > 0) { await dst.WriteAsync(buf.AsMemory(0, n)); done += n; p.Report((double)done / Math.Max(1, r.Size)); }
        }
        if (!Setup.Hash(file).Equals(r.Sha256, StringComparison.OrdinalIgnoreCase)) { File.Delete(file); throw new InvalidDataException("The download does not match the published SHA-256. Nothing was changed."); }

        if (file.EndsWith(".tar.gz"))
        {
            var outDir = Paths.Dir(Path.Combine(dir, "x"));
            await using (var gz = new GZipStream(File.OpenRead(file), CompressionMode.Decompress))
                await TarFile.ExtractToDirectoryAsync(gz, outDir, true);
            file = Directory.GetFiles(outDir, "elara", SearchOption.AllDirectories).FirstOrDefault() ?? throw new InvalidDataException("The package has no ELARA program inside.");
        }
        File.SetUnixFileMode(file, (UnixFileMode)0b111_101_101);
        return file;
    }

    /// <summary>Installs the verified file: in place when ELARA is installed, otherwise over the running AppImage.</summary>
    public static async Task ApplyAsync(string file, IProgress<(double, string)> p)
    {
        if (Setup.Installed() is not null) { await Setup.UpdateAsync(file, p); return; }
        if (IsAppImage)
        {
            var target = Paths.Exe;
            File.Copy(target, target + ".bak", true);
            try { File.Move(file, target, true); File.Delete(target + ".bak"); }
            catch { File.Move(target + ".bak", target, true); throw; }
            return;
        }
        throw new InvalidOperationException("Install ELARA first (Settings → General) so it can update itself.");
    }

    public static void Relaunch()
    {
        var exe = Setup.Installed() is not null ? Setup.InstalledExe : Paths.Exe;
        Sh.Start(exe);
    }
}
