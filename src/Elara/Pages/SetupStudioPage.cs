using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Elara.Core;
using Elara.Deskspace;
using Elara.UI;
using Elara.Widgets;
using Microsoft.Win32;

namespace Elara.Pages;

/// <summary>
/// Whole desktops saved under a name: wallpaper, Windows look and widgets. Save what you have now,
/// edit, duplicate, apply with a restore point, export and import as .elarasetup files.
/// </summary>
public sealed class SetupStudioPage : PageBase
{
    public SetupStudioPage() : base("DESKSPACE", "Setup Studio", "Save your whole desktop as a setup and switch between setups in one click. Every apply takes a restore point first.") => Build();

    protected override void Build()
    {
        Add(Ui.Row(
            Ui.Primary("Save current desktop", SaveCurrent),
            Ui.Ghost("Import setup", Import).Spaced(new Thickness(10, 0, 0, 0))));

        var list = Setups.All;
        Section("YOUR SETUPS");
        if (list.Count == 0)
        {
            Add(Ui.Text("No setups yet. Arrange your desktop the way you like it and save it here.", "Muted"));
        }
        else
        {
            var grid = new WrapPanel();
            foreach (var s in list) grid.Children.Add(Card(s));
            Add(grid);
        }

        Section("AUTOMATIC WALLPAPER");
        var r = WallpaperRotation.Settings;
        foreach (var row in new[] {
            Ui.Setting("Change the wallpaper automatically", "Uses still images. Files that no longer exist are skipped.",
                Ui.Switch(r.Enabled, v => { r.Enabled = v; AppSettings.Current.Save(); WallpaperRotation.Apply(); Rebuild(); })),
            Ui.Setting("Every", "", Ui.Segments(["15 min", "30 min", "1 h", "3 h", "1 day"], Array.IndexOf(Intervals, r.Minutes) is var i and >= 0 ? i : 1,
                x => { r.Minutes = Intervals[x]; AppSettings.Current.Save(); })),
            Ui.Setting("From", string.Format(Loc.T("{0} images available"), WallpaperRotation.Pool().Count),
                Ui.Segments(["Favorites", "My library", "Everything"], r.Source, x => { r.Source = x; AppSettings.Current.Save(); Rebuild(); })),
            Ui.Setting("Order", "", Ui.Segments(["Shuffle", "In order"], r.Shuffle ? 0 : 1, x => { r.Shuffle = x == 0; AppSettings.Current.Save(); })),
            Ui.Setting("Next wallpaper now", "", Ui.Ghost("Next", () =>
            {
                if (!WallpaperRotation.Next()) Notifications.Post("Wallpapers", "Nothing to show", Loc.T("The chosen source has no images yet."));
            }), divider: false) }) Add(row);
    }

    static readonly int[] Intervals = [15, 30, 60, 180, 1440];

    FrameworkElement Card(DesktopSetup s)
    {
        bool active = AppSettings.Current.ActiveSetup == s.Id;
        var state = new PreviewState(s.Wallpaper is null ? null : ImageCache.Load(s.Wallpaper, 640), s.Dark, s.Transparency,
            s.CenterTaskbar ?? false, s.DesktopIcons, 1, false, s.Widgets);
        var preview = new DesktopPreview(state, 170);
        var details = $"{(s.Dark ? Loc.T("Dark") : Loc.T("Light"))} · {string.Format(Loc.T("{0} widgets"), s.Widgets.Count)}{(s.Animated is null ? "" : " · " + Loc.T("Animated"))}";
        var title = Ui.Text(s.Name, "H2", new Thickness(0, 14, 0, 0));
        var actions = Ui.Row(
            Ui.Primary(active ? "Apply again" : "Apply", () => ApplySetup(s)),
            Ui.Ghost("Edit", () => Edit(s)).Spaced(new Thickness(8, 0, 0, 0)),
            Ui.Ghost("Duplicate", () => { Setups.Duplicate(s); Rebuild(); }).Spaced(new Thickness(8, 0, 0, 0)),
            Ui.Ghost("Export", () => Export(s)).Spaced(new Thickness(8, 0, 0, 0)));
        actions.Margin = new Thickness(0, 14, 0, 0);
        var stack = Ui.Stack(preview, title, Ui.Text(active ? Loc.T("Active") + " · " + details : details, "Muted", new Thickness(0, 4, 0, 0)), actions);
        return new Border { Style = Ui.Res<Style>("Surface"), Padding = new Thickness(20), Margin = new Thickness(0, 0, 16, 16), Width = 420, Child = stack };
    }

    async void SaveCurrent()
    {
        var s = Setups.CaptureCurrent(string.Format(Loc.T("Setup {0}"), Setups.All.Count + 1));
        Setups.Save(s);
        Rebuild();
        await Task.Yield();
        Edit(s);
    }

    async void ApplySetup(DesktopSetup s)
    {
        if (!await MainWindow.Current!.ConfirmAsync(string.Format(Loc.T("Apply {0}?"), s.Name),
                Loc.T("Your wallpaper, Windows colors, taskbar and widgets will change. A restore point is taken first."), Loc.T("Apply"))) return;
        var problems = Setups.Apply(s);
        if (problems.Count > 0) Notifications.Post("Deskspace", "Setup applied with warnings", string.Join(" ", problems));
        Rebuild();
    }

    void Edit(DesktopSetup s)
    {
        var name = new TextBox { Text = s.Name, Style = Ui.Res<Style>("Field"), Width = 260, MaxLength = 60 };
        var wpLabel = Ui.Text(s.Wallpaper is null ? Loc.T("None") : Path.GetFileName(s.Wallpaper), "Muted");
        var body = new StackPanel();
        body.Children.Add(Ui.Setting("Name", "", name));
        body.Children.Add(Ui.Setting("Wallpaper", "", Ui.Row(wpLabel, Ui.Ghost("Choose", () =>
        {
            var dlg = new OpenFileDialog { Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp;*.webp" };
            if (dlg.ShowDialog() == true) { Setups.SetWallpaper(s, dlg.FileName); wpLabel.Text = Path.GetFileName(dlg.FileName); }
        }).Spaced(new Thickness(12, 0, 0, 0)))));
        body.Children.Add(Ui.Setting("Dark mode", "", Ui.Switch(s.Dark, v => s.Dark = v)));
        body.Children.Add(Ui.Setting("Transparency", "", Ui.Switch(s.Transparency, v => s.Transparency = v)));
        body.Children.Add(Ui.Setting("Accent color on taskbar", "", Ui.Switch(s.AccentOnTaskbar, v => s.AccentOnTaskbar = v)));
        if (SystemInfo.IsWindows11)
            body.Children.Add(Ui.Setting("Taskbar", "", Ui.Segments(["Keep", "Centered", "Left"], s.CenterTaskbar switch { null => 0, true => 1, false => 2 },
                i => s.CenterTaskbar = i switch { 1 => true, 2 => false, _ => null })));
        body.Children.Add(Ui.Setting("Desktop icons", "", Ui.Switch(s.DesktopIcons, v => s.DesktopIcons = v)));
        body.Children.Add(Ui.Setting("Widgets", string.Format(Loc.T("{0} widgets saved with this setup"), s.Widgets.Count),
            Ui.Ghost("Use current widgets", () => { s.Widgets = AppSettings.Current.Widgets.Select(w => w.Clone()).ToList(); }), divider: false));

        var panel = new Border
        {
            Style = Ui.Res<Style>("Surface"), Width = 620, Padding = new Thickness(30),
            Child = Ui.Stack(Ui.Text("Edit setup", "H1"), new Border { Height = 16 }, body,
                Ui.Row(
                    Ui.Primary("Save", () => { s.Name = name.Text.Trim().Length > 0 ? name.Text.Trim() : s.Name; Setups.Save(s); MainWindow.Current?.CloseOverlay(); }),
                    Ui.Ghost("Delete", async () =>
                    {
                        MainWindow.Current?.CloseOverlay();
                        if (await MainWindow.Current!.ConfirmAsync(string.Format(Loc.T("Delete {0}?"), s.Name), Loc.T("Only the saved setup is removed. Your desktop stays as it is."), Loc.T("Delete")))
                        { Setups.Delete(s); Rebuild(); }
                    }).Spaced(new Thickness(10, 0, 0, 0))).Spaced(new Thickness(0, 22, 0, 0))),
        };
        Loc.Watch(panel);
        MainWindow.Current?.ShowOverlay(panel, Rebuild);
    }

    static void Export(DesktopSetup s)
    {
        var dlg = new SaveFileDialog { Filter = "ELARA setup|*.elarasetup", FileName = s.Name + ".elarasetup" };
        if (dlg.ShowDialog() != true) return;
        try { Setups.Export(s, dlg.FileName); Notifications.Post("Deskspace", "Setup exported", Path.GetFileName(dlg.FileName)); }
        catch (Exception ex) { Notifications.Post("Deskspace", "Export failed", ex.Message); }
    }

    void Import()
    {
        var dlg = new OpenFileDialog { Filter = "ELARA setup|*.elarasetup" };
        if (dlg.ShowDialog() != true) return;
        try { var s = Setups.Import(dlg.FileName); Notifications.Post("Deskspace", "Setup imported", s.Name); Rebuild(); }
        catch (Exception ex) { Notifications.Post("Deskspace", "Import failed", ex.Message); }
    }
}
