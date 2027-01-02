using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using DeskWidgets.Core;

namespace DeskWidgets.Widgets.SystemMonitor;

public partial class SystemWidget : WidgetBase
{
    private const int HistoryLength = 60;
    private const double GraphWidth = 286; // Kartın iç genişliği.
    private const double GraphHeight = 34;
    private const double CoreHeight = 36;
    private const double GiB = 1024.0 * 1024 * 1024;
    private static CultureInfo Tr => L.Culture;

    private readonly SystemStats _stats = new();
    private CpuTemperature? _cpuTemperature;
    private int _temperatureTicks;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Queue<double> _cpuHistory = new();
    private readonly Queue<double> _ramHistory = new();
    private int _ticks;
    private bool _readingProcesses;
    private bool _readingGpu;
    private int _gpuTicks;
    private bool _gpuCovered;

    public SystemWidget()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => Update();
        DetailsButton.Click += (_, _) =>
        {
            SetBool("showDetails", !ShowDetails);
            ApplyDetails();
        };
    }

    private bool ShowDetails => GetBool("showDetails", false);

    public override void OnStart()
    {
        _gpuCovered = GpuCovered();
        if (!_gpuCovered) ReadGpu();
        _cpuTemperature = new CpuTemperature();
        _temperatureTicks = 0;
        ApplyDetails();
        Update();
        _timer.Start();
    }

    public override void OnStop()
    {
        _timer.Stop();
        _ = ReleaseSensorsLater();
        _cpuTemperature?.Dispose();
        _cpuTemperature = null;
    }

    private void ApplyDetails()
    {
        DetailsPanel.Visibility = ShowDetails ? Visibility.Visible : Visibility.Collapsed;
        DetailsButton.Content = ShowDetails ? L.T("Ayrıntıları gizle ▴") : L.T("Ayrıntıları göster ▾");
        if (!ShowDetails) return;

        _ticks = 0;
        UpdateDetails();
    }

    private void Update()
    {
        // Kartın üstü tümüyle kapalıyken ölçmek ve çizmek boşuna; açılınca bir saniye içinde güncellenir.
        if (IsVisible && GpuCovered())
        {
            if (++_gpuTicks % 5 == 0) _ = Task.Run(GpuSensorHost.Shared.ReleaseIdle);
            _gpuCovered = true;
            return;
        }

        if (_stats.ReadCpu() is { } cpu)
        {
            CpuText.Text = $"%{Math.Round(cpu)}";
            CpuRing.Set(cpu);
            Plot(CpuGraph, _cpuHistory, cpu);
        }

        if (SystemStats.ReadMemory() is var (used, total))
        {
            double percent = 100.0 * used / total;
            RamText.Text = $"%{Math.Round(percent)}";
            RamRing.Set(percent);
            Plot(RamGraph, _ramHistory, percent);
            RamDetailText.Text = string.Format(Tr, "{0:0.0} / {1:0.0} GB", used / GiB, total / GiB);
        }

        if (_temperatureTicks++ % 2 == 0)
        {
            var celsius = _cpuTemperature?.Read();
            CpuTempText.Text = celsius is { } c ? L.F($"{Math.Round(c)} °C") : "";
            // Dizüstü işlemcileri yük altında 90 °C'yi olağan görür; uyarı daha yukarıda.
            if (celsius is >= 95) CpuTempText.Foreground = Brushes.OrangeRed;
            else CpuTempText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
        }

        // Sorgu ayrık ekran kartını uyanık tutabiliyor: seyrek oku, pildeyken yalnızca ayrıntılar açıkken.
        bool onBattery = System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus ==
                         System.Windows.Forms.PowerLineStatus.Offline;
        if (++_gpuTicks % 5 == 0 || _gpuCovered)
        {
            if (onBattery && !ShowDetails) _ = Task.Run(GpuSensorHost.Shared.ReleaseIdle);
            else ReadGpu();
        }
        _gpuCovered = false;

        var (down, up) = _stats.ReadNetwork();
        DownText.Text = L.F($"↓ {Rate(down)}");
        UpText.Text = L.F($"↑ {Rate(up)}");

        if (ShowDetails)
        {
            _ticks++;
            UpdateDetails();
        }
    }

    /// <summary>Ayrıntılar yalnızca açıkken okunur.</summary>
    private void UpdateDetails()
    {
        DrawCores(_stats.ReadCores());
        if (_ticks % 10 == 0) DrawDisks();
        if (_ticks % 2 == 0) ReadProcesses();

        var up = TimeSpan.FromMilliseconds(Environment.TickCount64);
        UptimeText.Text = L.F($"Açık kalma süresi: {(up.Days > 0 ? $"{up.Days} gün " : "")}{up.Hours} sa {up.Minutes} dk");
    }

    private IntPtr _cover;
    private bool GpuCovered() => !IsVisible || Window.GetWindow(this) is { } window && FullscreenDetector.CoversWidget(window, ref _cover);

    private static async Task ReleaseSensorsLater()
    {
        await Task.Delay(16000).ConfigureAwait(false);
        GpuSensorHost.Shared.ReleaseIdle();
    }

    private async void ReadGpu()
    {
        if (_readingGpu) return;
        _readingGpu = true;
        try
        {
            // Uykudaki kartı uyandırmak zaman alabiliyor; arayüzü bekletmesin.
            var gpu = await Task.Run(GpuSensorHost.Shared.Read);
            if (gpu is null) return;

            GpuSlot.Width = new GridLength(1, GridUnitType.Star);
            GpuDetailText.Visibility = Visibility.Visible;
            GpuText.Text = $"%{gpu.Usage}";
            GpuRing.Set(gpu.Usage);
            GpuTempText.Text = L.F($"{gpu.Temperature} °C");
            GpuTempText.ToolTip = L.T("Ekran kartı sıcaklığı");
            GpuTempText.Foreground = gpu.Temperature >= 80 ? Brushes.OrangeRed : (Brush)FindResource("TextPrimary");
            var power = gpu.Watts is { } watts ? string.Format(Tr, "  ·  {0:0} W", watts) : "";
            GpuDetailText.Text = string.Format(Tr, "{0:0.0} / {1:0.0} GB görüntü belleği",
                gpu.MemoryUsed / GiB, gpu.MemoryTotal / GiB) + power;
        }
        catch (Exception ex)
        {
            Logger.Error("Ekran kartı okunamadı", ex);
        }
        finally
        {
            _readingGpu = false;
        }
    }

    private static void Plot(Polyline graph, Queue<double> history, double value)
    {
        history.Enqueue(value);
        if (history.Count > HistoryLength) history.Dequeue();

        // En yeni değer sağ kenarda; geçmiş dolana kadar çizgi sağdan sola uzar.
        double step = GraphWidth / (HistoryLength - 1);
        double x = GraphWidth - (history.Count - 1) * step;
        var points = new PointCollection();
        foreach (var v in history)
        {
            points.Add(new Point(x, (GraphHeight - 2) * (1 - v / 100) + 1));
            x += step;
        }
        graph.Points = points;
    }

    private void DrawCores(IReadOnlyList<double> cores)
    {
        if (cores.Count == 0) return;

        if (CoreGrid.Children.Count != cores.Count)
        {
            CoreGrid.Children.Clear();
            for (int i = 0; i < cores.Count; i++)
            {
                var bar = new Border
                {
                    CornerRadius = new CornerRadius(1.5),
                    VerticalAlignment = VerticalAlignment.Bottom,
                };
                bar.SetResourceReference(Border.BackgroundProperty, "Accent"); // Tema değişince güncellensin.
                CoreGrid.Children.Add(new Border
                {
                    Background = (Brush)FindResource("SubtleFill"),
                    CornerRadius = new CornerRadius(1.5),
                    Margin = new Thickness(1, 0, 1, 0),
                    Child = bar,
                });
            }
        }

        for (int i = 0; i < cores.Count; i++)
        {
            var track = (Border)CoreGrid.Children[i];
            ((Border)track.Child).Height = Math.Max(2, CoreHeight * cores[i] / 100);
            track.ToolTip = L.F($"Çekirdek {i + 1}: %{Math.Round(cores[i])}");
        }
    }

    private void DrawDisks()
    {
        DiskPanel.Children.Clear();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady || drive.TotalSize == 0) continue;

                var free = drive.AvailableFreeSpace;
                DiskPanel.Children.Add(Row(drive.Name.TrimEnd('\\'),
                    string.Format(Tr, "{0:0} GB boş / {1:0} GB", free / GiB, drive.TotalSize / GiB)));
                DiskPanel.Children.Add(new ProgressBar
                {
                    Style = (Style)FindResource("SlimProgress"),
                    Value = 100.0 * (drive.TotalSize - free) / drive.TotalSize,
                    Margin = new Thickness(0, 2, 0, 0),
                });
            }
            catch (IOException)
            {
                // Sürücü bu arada erişilemez oldu.
            }
        }
    }

    private async void ReadProcesses()
    {
        if (_readingProcesses) return;
        _readingProcesses = true;
        try
        {
            // Süreç listesi birkaç yüz öğe olabilir; arayüzü bekletmesin.
            var top = await Task.Run(() => _stats.ReadTopProcesses(5));
            ProcessPanel.Children.Clear();
            foreach (var p in top)
                ProcessPanel.Children.Add(Row(p.Name,
                    string.Format(Tr, "%{0:0}   {1:#,0} MB", p.Cpu, p.Memory / (1024.0 * 1024))));
        }
        catch (Exception ex)
        {
            Logger.Error("Süreç listesi okunamadı", ex);
        }
        finally
        {
            _readingProcesses = false;
        }
    }

    private static DockPanel Row(string name, string value)
    {
        var row = new DockPanel { Margin = new Thickness(0, 3, 0, 0) };
        var right = new TextBlock { Text = value, FontSize = 12 };
        DockPanel.SetDock(right, Dock.Right);
        row.Children.Add(right);
        row.Children.Add(new TextBlock
        {
            Text = name,
            FontSize = 12,
            Margin = new Thickness(0, 0, 8, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        return row;
    }

    private static string Rate(double bytes) =>
        bytes >= 1024 * 1024
            ? string.Format(Tr, "{0:0.0} MB/sn", bytes / (1024 * 1024))
            : string.Format(Tr, "{0:0} KB/sn", bytes / 1024);
}
