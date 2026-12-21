using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Elara.Core;
using Elara.UI;
using Elara.Widgets;
using Microsoft.Win32;

namespace Elara.Pages;

/// <summary>
/// Live CPU, GPU, memory, storage and system numbers. Everything is read from Windows while the page is open
/// and stops when you leave it. Values Windows doesn't expose are shown as unavailable, never guessed.
/// </summary>
public sealed class SystemMonitorPage : PageBase
{
    static int _view; // 0 summary, 1 detailed
    readonly DispatcherTimer _timer = new();
    readonly List<double> _gpuHistory = [], _ramHistory = [];
    PerformanceCounter? _cpuPerf, _diskRead, _diskWrite;
    readonly double _baseMhz = ReadBaseMhz();
    readonly string _cpuName = ReadCpuName();
    Action? _refresh;
    readonly Action _onStats = () => { };

    public SystemMonitorPage() : base("PERFORMANCE", "System Monitor", "What your PC is doing right now, read live from Windows. It only measures while this page is open.")
    {
        _timer.Tick += (_, _) => Sample();
        Build();
    }

    protected override void OnShown()
    {
        SystemStats.Subscribe(_onStats);
        GpuMonitor.Acquire();
        try
        {
            _cpuPerf = new PerformanceCounter("Processor Information", "% Processor Performance", "_Total");
            _diskRead = new PerformanceCounter("PhysicalDisk", "Disk Read Bytes/sec", "_Total");
            _diskWrite = new PerformanceCounter("PhysicalDisk", "Disk Write Bytes/sec", "_Total");
            _cpuPerf.NextValue(); _diskRead.NextValue(); _diskWrite.NextValue();
        }
        catch (Exception ex) { Log.Warn($"monitor counters: {ex.Message}"); }
        _timer.Interval = TimeSpan.FromSeconds(Math.Clamp(AppSettings.Current.MonitorIntervalSeconds, 1, 10));
        _timer.Start();
        Sample();
    }

    protected override void OnHidden()
    {
        _timer.Stop();
        SystemStats.Unsubscribe(_onStats);
        GpuMonitor.Release();
        _cpuPerf?.Dispose(); _diskRead?.Dispose(); _diskWrite?.Dispose();
        _cpuPerf = _diskRead = _diskWrite = null;
    }

    double? _mhz, _read, _write;
    int _processes;

    void Sample()
    {
        try
        {
            if (_cpuPerf is not null && _baseMhz > 0) _mhz = _baseMhz * _cpuPerf.NextValue() / 100.0;
            _read = _diskRead?.NextValue();
            _write = _diskWrite?.NextValue();
        }
        catch { _mhz = null; _read = _write = null; }
        var procs = Process.GetProcesses();
        _processes = procs.Length;
        foreach (var p in procs) p.Dispose();
        Push(_gpuHistory, GpuMonitor.Usage ?? 0);
        Push(_ramHistory, SystemStats.RamUsed);
        _refresh?.Invoke();
    }

    static void Push(List<double> list, double v)
    {
        list.Add(v);
        if (list.Count > 60) list.RemoveAt(0);
    }

    protected override void Build()
    {
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
        var interval = Ui.Segments(["1 s", "2 s", "5 s", "10 s"], Array.IndexOf(new[] { 1, 2, 5, 10 }, AppSettings.Current.MonitorIntervalSeconds) is var ix and >= 0 ? ix : 1, i =>
        {
            AppSettings.Current.MonitorIntervalSeconds = new[] { 1, 2, 5, 10 }[i];
            AppSettings.Current.Save();
            _timer.Interval = TimeSpan.FromSeconds(AppSettings.Current.MonitorIntervalSeconds);
        });
        DockPanel.SetDock(interval, Dock.Right);
        bar.Children.Add(interval);
        bar.Children.Add(Ui.Segments(["Summary", "Detailed"], _view, i => { _view = i; Rebuild(); }));
        Add(bar);

        // hero row: the four numbers that matter, with history
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        var cpu = Tile("CPU", () => $"{SystemStats.Cpu:0}%", () => _mhz is { } m ? $"{m / 1000:0.00} GHz · {Environment.ProcessorCount} {Loc.T("threads")}" : $"{Environment.ProcessorCount} {Loc.T("threads")}", () => SystemStats.CpuHistory);
        var gpu = Tile("GPU", () => GpuMonitor.Usage is { } u ? $"{u:0}%" : "—", () => GpuMonitor.Temperature is { } t ? $"{t:0} °C" : Loc.T("Temperature not reported"), () => _gpuHistory);
        var ram = Tile("MEMORY", () => $"{SystemStats.RamUsed:0}%", () => $"{SystemStats.RamUsedGb:0.0} / {SystemStats.RamTotalGb:0.0} GB", () => _ramHistory);
        grid.Children.Add(cpu); grid.Children.Add(gpu); grid.Children.Add(ram);
        Add(grid);

        // details
        var rows = new List<(TextBlock Value, Func<string> Read)>();
        void Row(string title, Func<string> read)
        {
            var v = Ui.Text(read(), "Body");
            rows.Add((v, read));
            Add(Ui.Setting(title, "", v));
        }

        Section("PROCESSOR");
        Row("Model", () => _cpuName.Length > 0 ? _cpuName : Loc.T("Not reported"));
        Row("Usage", () => $"{SystemStats.Cpu:0}%");
        Row("Frequency", () => _mhz is { } m ? $"{m:0} MHz" : Loc.T("Not reported"));
        Row("Logical processors", () => Environment.ProcessorCount.ToString());
        Row("Temperature", () => Loc.T("Windows doesn't expose it without a kernel driver, which ELARA doesn't install."));

        Section("GRAPHICS");
        Row("Model", () => GpuMonitor.Name.Length > 0 ? GpuMonitor.Name : Loc.T("Not reported"));
        Row("Usage", () => GpuMonitor.Usage is { } u ? $"{u:0}%" : Loc.T("Not reported"));
        Row("Dedicated memory", () => GpuMonitor.VramUsedGb is { } v ? $"{v:0.00} / {(GpuMonitor.VramTotalGb is { } t ? $"{t:0.0}" : "?")} GB" : Loc.T("Not reported"));
        Row("Temperature", () => GpuMonitor.Temperature is { } t ? $"{t:0} °C" : Loc.T("Not reported by this driver"));

        Section("MEMORY");
        Row("In use", () => $"{SystemStats.RamUsedGb:0.0} GB ({SystemStats.RamUsed:0}%)");
        Row("Available", () => $"{SystemStats.RamTotalGb - SystemStats.RamUsedGb:0.0} GB");
        Row("Installed", () => $"{SystemStats.RamTotalGb:0.0} GB");

        Section("STORAGE");
        Row("Activity", () => _read is { } r && _write is { } w ? $"{Loc.T("Read")} {Rate(r)} · {Loc.T("Write")} {Rate(w)}" : Loc.T("Not reported"));
        foreach (var d in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType is DriveType.Fixed or DriveType.Removable))
        {
            double used = 1 - (double)d.TotalFreeSpace / d.TotalSize;
            var bar2 = new Grid { Width = 220, Height = 6, VerticalAlignment = VerticalAlignment.Center };
            bar2.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)) });
            bar2.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = Ui.Brush(used > 0.9 ? "WarnBrush" : "TextBrush"), Width = Math.Max(6, 220 * used), HorizontalAlignment = HorizontalAlignment.Left });
            var label = $"{d.Name.TrimEnd('\\')} {(d.VolumeLabel.Length > 0 ? d.VolumeLabel : "")}".Trim();
            Add(Ui.Setting(label, string.Format(Loc.T("{0} free of {1}"), Size(d.TotalFreeSpace), Size(d.TotalSize)), bar2));
        }

        if (_view == 1)
        {
            Section("SYSTEM");
            Row("Windows", () => $"{SystemInfo.ProductName} {SystemInfo.DisplayVersion} ({Loc.T("build")} {SystemInfo.Build})");
            Row("Up for", () => Uptime());
            Row("Processes", () => _processes.ToString());
            Row("Computer", () => Environment.MachineName);
        }

        _refresh = () =>
        {
            foreach (var (v, read) in rows) v.Text = read();
            cpu.Refresh(); gpu.Refresh(); ram.Refresh();
        };
    }

    static string Rate(double bytes) => bytes >= 1048576 ? $"{bytes / 1048576:0.0} MB/s" : $"{bytes / 1024:0} KB/s";
    static string Size(long bytes) => bytes >= 1L << 40 ? $"{bytes / (double)(1L << 40):0.0} TB" : $"{bytes / (double)(1L << 30):0} GB";

    static string Uptime()
    {
        var t = TimeSpan.FromMilliseconds(Environment.TickCount64);
        return t.TotalDays >= 1 ? string.Format(Loc.T("{0} d {1} h {2} min"), (int)t.TotalDays, t.Hours, t.Minutes) : string.Format(Loc.T("{0} h {1} min"), t.Hours, t.Minutes);
    }

    static double ReadBaseMhz()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        return k?.GetValue("~MHz") is int mhz ? mhz : 0;
    }

    static string ReadCpuName()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        return (k?.GetValue("ProcessorNameString") as string)?.Trim() ?? "";
    }

    MetricTile Tile(string label, Func<string> big, Func<string> small, Func<List<double>> history) => new(label, big, small, history) { Margin = new Thickness(0, 0, 14, 0) };

    sealed class MetricTile : Border
    {
        readonly Func<string> _big, _small;
        readonly Func<List<double>> _history;
        readonly TextBlock _value, _detail;
        readonly Polyline _line = new() { StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round };
        readonly Polygon _area = new();
        readonly Canvas _chart = new() { Height = 56, ClipToBounds = true, Margin = new Thickness(0, 16, 0, 0) };

        public MetricTile(string label, Func<string> big, Func<string> small, Func<List<double>> history)
        {
            _big = big; _small = small; _history = history;
            Style = Ui.Res<Style>("Surface");
            Padding = new Thickness(24, 22, 24, 18);
            _line.Stroke = Ui.Brush("TextBrush");
            _area.Fill = new LinearGradientBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF), Color.FromArgb(0, 0xFF, 0xFF, 0xFF), 90);
            _chart.Children.Add(_area);
            _chart.Children.Add(_line);
            _value = Ui.Text("", "PageTitle", new Thickness(0, 8, 0, 0));
            _detail = Ui.Text("", "Muted", new Thickness(0, 2, 0, 0));
            Child = new StackPanel { Children = { Ui.Text(label, "Label"), _value, _detail, _chart } };
            _chart.SizeChanged += (_, _) => Draw();
            Refresh();
        }

        public void Refresh()
        {
            _value.Text = _big();
            _detail.Text = _small();
            Draw();
        }

        void Draw()
        {
            var data = _history();
            double w = _chart.ActualWidth, h = _chart.ActualHeight;
            _line.Points.Clear();
            _area.Points.Clear();
            if (data.Count < 2 || w <= 0) return;
            double step = w / 59.0, x0 = w - step * (data.Count - 1);
            for (int i = 0; i < data.Count; i++)
                _line.Points.Add(new Point(x0 + i * step, h - Math.Clamp(data[i], 0, 100) / 100 * (h - 2) - 1));
            _area.Points.Add(new Point(x0, h));
            foreach (var p in _line.Points) _area.Points.Add(p);
            _area.Points.Add(new Point(w, h));
        }
    }
}
