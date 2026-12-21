using System.Windows;
using System.Windows.Controls;
using Elara.Core;
using Elara.Deskspace;
using Elara.UI;
using Microsoft.Win32;

namespace Elara.Pages;

/// <summary>
/// The local Marketplace: install .elarapkg files people share, see exactly what each asks to change, and publish your own.
/// There is no online store behind it, so nothing here pretends to be one.
/// </summary>
public sealed class MarketplacePage : PageBase
{
    public MarketplacePage() : base("ECOSYSTEM", "Marketplace", "Share setups and profiles as .elarapkg files and install the ones people send you. Every package is checked file by file and shows what it will change before you install it.") => Build();

    protected override void Build()
    {
        Add(Ui.Row(Ui.Primary("Install package", Install), Ui.Ghost("Create package", Create).Spaced(new Thickness(10, 0, 0, 0))));
        Section("INSTALLED");
        var list = Packages.Installed;
        if (list.Count == 0) Add(Ui.Text("No packages installed. Packages only contain settings and pictures, never programs.", "Muted"));
        for (int i = 0; i < list.Count; i++)
        {
            var p = list[i];
            var m = p.Manifest;
            var go = Ui.Ghost("Open", () => MainWindow.Current?.Navigate(m.Type == "profile" ? "profiles" : "setups"));
            var remove = Ui.Ghost("Uninstall", async () =>
            {
                if (await MainWindow.Current!.ConfirmAsync(string.Format(Loc.T("Uninstall {0}?"), m.Name), Loc.T("The setup and profile it added are removed. Your current desktop is not changed."), Loc.T("Uninstall")))
                { Packages.Uninstall(p); Rebuild(); }
            });
            Add(Ui.Setting($"{m.Name} {m.Version}", $"{Loc.T(m.Type == "profile" ? "Profile" : "Setup")} · {string.Format(Loc.T("by {0}"), m.Author)} · {p.Installed:d}",
                Ui.Row(go, remove.Spaced(new Thickness(8, 0, 0, 0))), divider: i < list.Count - 1));
        }
        Section("WHAT A PACKAGE CAN DO");
        Add(Ui.Text("Packages are zip files with a manifest. ELARA accepts only setup and profile data plus images, checks every file's SHA-256, and refuses a package that does more than the permissions it declares.", "Muted"));
    }

    void Install()
    {
        var dlg = new OpenFileDialog { Filter = "ELARA package|*.elarapkg" };
        if (dlg.ShowDialog() != true) return;
        PackageManifest m;
        try { m = Packages.Inspect(dlg.FileName); }
        catch (Exception ex) { Notifications.Post("Marketplace", "Package refused", ex.Message); return; }

        var perms = new StackPanel();
        foreach (var p in m.Permissions)
            perms.Children.Add(Ui.Row(Ui.Icon("\uE73E", 12, "GoodBrush"), Ui.Text(Loc.T(Packages.PermissionText[p]), "Body", new Thickness(10, 0, 0, 0))).Spaced(new Thickness(0, 0, 0, 8)));
        if (m.Permissions.Count == 0) perms.Children.Add(Ui.Text("Changes nothing on its own.", "Muted"));
        var panel = new Border
        {
            Style = Ui.Res<Style>("Surface"), Width = 600, Padding = new Thickness(30),
            Child = Ui.Stack(
                Ui.Text(m.Name, "H1"),
                Ui.Text($"{Loc.T(m.Type == "profile" ? "Profile" : "Setup")} · {m.Version} · {string.Format(Loc.T("by {0}"), m.Author)}", "Muted", new Thickness(0, 6, 0, 0)),
                Ui.Text(m.Description, "Body", new Thickness(0, 14, 0, 0)),
                Ui.Text("WHEN YOU APPLY IT, IT CAN", "Label", new Thickness(0, 22, 0, 12)), perms,
                Ui.Text("Installing adds it to your setups and profiles. Nothing changes until you apply it.", "Muted", new Thickness(0, 10, 0, 0)),
                Ui.Row(
                    Ui.Primary("Install", () =>
                    {
                        try { Packages.Install(dlg.FileName); }
                        catch (Exception ex) { Notifications.Post("Marketplace", "Package refused", ex.Message); }
                        MainWindow.Current?.CloseOverlay();
                    }),
                    Ui.Ghost("Cancel", () => MainWindow.Current?.CloseOverlay()).Spaced(new Thickness(10, 0, 0, 0))).Spaced(new Thickness(0, 24, 0, 0))),
        };
        Loc.Watch(panel);
        MainWindow.Current?.ShowOverlay(panel, Rebuild);
    }

    void Create()
    {
        var items = Setups.All.Select(s => ("s:" + s.Id, $"{Loc.T("Setup")} · {s.Name}"))
            .Concat(Profiles.All.Select(p => ("p:" + p.Id, $"{Loc.T("Profile")} · {p.Name}"))).ToList();
        if (items.Count == 0) { Notifications.Post("Marketplace", "Nothing to package", Loc.T("Save a setup or create a profile first.")); return; }
        string chosen = items[0].Item1;
        var author = new TextBox { Text = Environment.UserName, Style = Ui.Res<Style>("Field"), Width = 260, MaxLength = 60 };
        var desc = new TextBox { Style = Ui.Res<Style>("Field"), Width = 340, MaxLength = 500 };
        var body = new StackPanel();
        body.Children.Add(Ui.Setting("Content", "", Pick.Combo(items, chosen, v => chosen = v ?? chosen, 340)));
        body.Children.Add(Ui.Setting("Author", "Shown to people who install it.", author));
        body.Children.Add(Ui.Setting("Description", "", desc, divider: false));
        MainWindow.Current?.ShowOverlay(Pick.Panel("Create package", body, () =>
        {
            var save = new SaveFileDialog { Filter = "ELARA package|*.elarapkg", FileName = items.First(i => i.Item1 == chosen).Item2.Split(" · ")[^1] + ".elarapkg" };
            if (save.ShowDialog() != true) return;
            try
            {
                var id = chosen[2..];
                if (chosen.StartsWith("s:")) Packages.ExportSetup(Setups.All.First(s => s.Id == id), save.FileName, author.Text.Trim(), desc.Text.Trim());
                else Packages.ExportProfile(Profiles.Find(id)!, save.FileName, author.Text.Trim(), desc.Text.Trim());
                Notifications.Post("Marketplace", "Package created", Path.GetFileName(save.FileName));
            }
            catch (Exception ex) { Notifications.Post("Marketplace", "Package failed", ex.Message); }
            MainWindow.Current?.CloseOverlay();
        }, null), null);
    }
}

/// <summary>Full backups with checksums, and restore of only the parts you pick.</summary>
public sealed class BackupPage : PageBase
{
    readonly HashSet<string> _parts = [.. Backup.Parts.Select(p => p.Id)];

    public BackupPage() : base("ECOSYSTEM", "Backup", "Save everything ELARA knows about your setup into one file, and bring back all of it or only the parts you choose.") => Build();

    protected override void Build()
    {
        Section("WHAT TO INCLUDE");
        for (int i = 0; i < Backup.Parts.Length; i++)
        {
            var p = Backup.Parts[i];
            Add(Ui.Setting(p.Name, p.Description, Ui.Switch(_parts.Contains(p.Id), v => { if (v) _parts.Add(p.Id); else _parts.Remove(p.Id); }), divider: i < Backup.Parts.Length - 1));
        }
        Add(Ui.Row(Ui.Primary("Create backup", CreateBackup), Ui.Ghost("Restore from backup", RestoreBackup).Spaced(new Thickness(10, 0, 0, 0))).Spaced(new Thickness(0, 22, 0, 0)));
        Add(Ui.Text("Restoring first saves your current settings in the backups folder, so a restore can be undone.", "Muted", new Thickness(0, 14, 0, 0)));
    }

    void CreateBackup()
    {
        var dlg = new SaveFileDialog { Filter = "ELARA backup|*.elarabackup", FileName = $"ELARA {DateTime.Now:yyyy-MM-dd}.elarabackup" };
        if (dlg.ShowDialog() != true) return;
        try { Backup.Create(dlg.FileName, _parts); Notifications.Post("Backup", "Backup created", Path.GetFileName(dlg.FileName)); }
        catch (Exception ex) { Notifications.Post("Backup", "Backup failed", ex.Message); }
    }

    void RestoreBackup()
    {
        var dlg = new OpenFileDialog { Filter = "ELARA backup|*.elarabackup" };
        if (dlg.ShowDialog() != true) return;
        BackupManifest m;
        try { m = Backup.Verify(dlg.FileName); }
        catch (Exception ex) { Notifications.Post("Backup", "Backup refused", ex.Message); return; }
        var pick = new HashSet<string>(m.Parts);
        var body = new StackPanel();
        body.Children.Add(Ui.Text(string.Format(Loc.T("Made {0:g} with ELARA {1}. All {2} files passed the integrity check."), m.Created, m.AppVersion, m.Files.Count), "Muted", new Thickness(0, 0, 0, 14)));
        var parts = Backup.Parts.Where(p => m.Parts.Contains(p.Id)).ToList();
        for (int i = 0; i < parts.Count; i++)
        {
            var p = parts[i];
            body.Children.Add(Ui.Setting(p.Name, p.Description, Ui.Switch(true, v => { if (v) pick.Add(p.Id); else pick.Remove(p.Id); }), divider: i < parts.Count - 1));
        }
        MainWindow.Current?.ShowOverlay(Pick.Panel("Restore backup", body, () =>
        {
            try
            {
                Backup.Restore(dlg.FileName, pick);
                Notifications.Post("Backup", "Backup restored", Loc.T("Restart ELARA to see every change."));
            }
            catch (Exception ex) { Notifications.Post("Backup", "Restore failed", ex.Message); }
            MainWindow.Current?.CloseOverlay();
        }, null), null);
    }
}

/// <summary>Runs real checks and shows what each one found.</summary>
public sealed class DiagnosticsPage : PageBase
{
    List<DiagnosticResult>? _results;

    public DiagnosticsPage() : base("ECOSYSTEM", "Diagnostics", "Checks ELARA and your PC and shows the evidence behind every result. Nothing is changed or sent anywhere.") => Build();

    protected override void OnShown() { if (_results is null) { _results = Elara.Core.Diagnostics.Run(); Rebuild(); } }

    protected override void Build()
    {
        Add(Ui.Row(Ui.Primary("Run again", () => { _results = Elara.Core.Diagnostics.Run(); Rebuild(); }),
            Ui.Ghost("Save report", SaveReport).Spaced(new Thickness(10, 0, 0, 0))));
        if (_results is null) return;
        int problems = _results.Count(r => r.Severity == Severity.Problem), warnings = _results.Count(r => r.Severity == Severity.Warning);
        Add(Ui.Text(problems + warnings == 0 ? Loc.T("Everything looks fine.") : string.Format(Loc.T("{0} problems and {1} warnings."), problems, warnings), "H2", new Thickness(0, 24, 0, 0)));
        foreach (var g in _results.OrderByDescending(r => r.Severity).GroupBy(r => r.Area))
        {
            Section(Loc.T(g.Key).ToUpper());
            var list = g.ToList();
            for (int i = 0; i < list.Count; i++)
            {
                var r = list[i];
                var brush = r.Severity switch { Severity.Ok => "GoodBrush", Severity.Info => "FaintBrush", Severity.Warning => "WarnBrush", _ => "BadBrush" };
                var label = Loc.T(r.Severity switch { Severity.Ok => "OK", Severity.Info => "Info", Severity.Warning => "Warning", _ => "Problem" });
                FrameworkElement right = Ui.Row(Ui.Dot(brush, 8), Ui.Text(label, "Muted", new Thickness(8, 0, 0, 0)));
                if (r.FixPage is { } page) right = Ui.Row(Ui.Ghost("Fix", () => MainWindow.Current?.Navigate(page)), right.Spaced(new Thickness(14, 0, 0, 0)));
                var desc = r.Fix is null ? r.Evidence : $"{r.Evidence}\n{r.Fix}";
                Add(Ui.Setting(r.Title, desc, right, divider: i < list.Count - 1));
            }
        }
    }

    void SaveReport()
    {
        _results ??= Elara.Core.Diagnostics.Run();
        var dlg = new SaveFileDialog { Filter = "Text|*.txt", FileName = $"ELARA diagnostics {DateTime.Now:yyyy-MM-dd}.txt" };
        if (dlg.ShowDialog() != true) return;
        File.WriteAllText(dlg.FileName, Elara.Core.Diagnostics.Report(_results));
        Notifications.Post("Diagnostics", "Report saved", Path.GetFileName(dlg.FileName));
    }
}
