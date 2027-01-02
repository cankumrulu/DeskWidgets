using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeskWidgets.Core;
using DeskWidgets.Tools;
using DeskWidgets.Widgets.Clock;
using GuideLine.WPF.View;
using Drawing = System.Drawing;

internal static class OnboardingTests
{
    public static void RunState(Action<string, bool, string> verify)
    {
        var first = new AppSettings();
        verify("Tur: yeni kurulumda otomatik başlar", OnboardingState.ShouldAutoStart(first), "");
        var existing = new AppSettings { FirstRunDone = true, Accent = "#3982E1" };
        verify("Tur: mevcut kullanıcıya kendiliğinden açılmaz", !OnboardingState.ShouldAutoStart(existing), "");
        first.FirstRunDone = true;
        first.TourPending = true;
        verify("Tur: yarım kalan ilk açılış tekrar denenir", OnboardingState.ShouldAutoStart(first), "");
        int saves = 0;
        OnboardingState.Acknowledge(first, () => saves++);
        OnboardingState.Acknowledge(first, () => saves++);
        verify("Tur: atlama ve tamamlama otomatik açılışı kapatır", first.TourDone && !first.TourPending &&
            !OnboardingState.ShouldAutoStart(first) && saves == 1, "");
        var state = new OnboardingState();
        bool navigation = !state.Move(-1);
        for (int i = 1; i < OnboardingStep.All.Count; i++) navigation &= state.Move(1) && state.Index == i;
        navigation &= state.IsLast && state.Progress == 1 && !state.Move(1) && state.Move(-1);
        verify("Tur: tüm adımlarda ileri, geri ve sınırlar", navigation, "");
        verify("Tur: her aşamanın bir adımı var", OnboardingStep.All.Select(s => s.Stage).SequenceEqual(Enum.GetValues<OnboardingStage>()), "");
        verify("Tur: yeniden açıldığında ilk adım görünür", new OnboardingState().IsFirst &&
            existing.Accent == "#3982E1", "");
        foreach (double dpi in new[] { 1, 1.25, 1.5, 2 })
        {
            var monitor = new Drawing.Rectangle(-2560, -320, 2560, 1400);
            var size = new Drawing.Size((int)(420 * dpi), (int)(390 * dpi));
            var target = new Drawing.Rectangle(-2200, -300, (int)(400 * dpi), (int)(80 * dpi));
            var card = OnboardingTargetResolver.CardPosition(monitor, size, target, (int)(12 * dpi));
            verify($"Tur: negatif monitör koordinatında yerleşim ({dpi:P0})",
                monitor.Contains(card) && !card.IntersectsWith(target), "");
        }
    }

    public static void RunWindows(string? snapshots)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try { WalkTour(snapshots); }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    private static void WalkTour(string? snapshots)
    {
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (string name in new[] { "Styles", "Panel", "Menu" })
            application.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/DeskWidgets;component/Themes/{name}.xaml")
            });
        var settings = new AppSettings { FirstRunDone = true, TourDone = true, ClipboardHistory = false, IslandTab = "control" };
        ThemeService.Apply(settings);
        var manager = new WidgetManager(settings);
        using var assistant = new AssistantService(manager);
        using var clipboard = new ClipboardHistoryService(() => false);
        var commands = new CommandEngine(manager, assistant);
        IslandWindow.Configure(manager, assistant, clipboard);
        OnboardingService.Configure(manager, commands);
        var widget = new WidgetWindow(new ClockWidget(), manager, "Test saati");
        widget.Show();
        Pump();

        // Start on an existing installation without saving or changing its settings.
        OnboardingService.Start();
        Pump();
        var tooltip = application.Windows.OfType<OnboardingTooltip>().Single();
        SaveSnapshot(tooltip, snapshots, "welcome");
        Click(Find(tooltip, "Şimdilik atla"));
        Pump(350);
        Check(!application.Windows.OfType<OnboardingTooltip>().Any(), "Atlanan tur kapanmalı.");

        string darkCard = settings.CardColor;
        settings.CardColor = "#FAFFFFFF";
        ThemeService.Apply(settings);
        OnboardingService.Start();
        Pump();
        tooltip = application.Windows.OfType<OnboardingTooltip>().Single();
        Check(ThemeService.Light && ((SolidColorBrush)tooltip.Foreground).Color.R < 60,
            "Açık temada tur metni koyu olmalı.");
        SaveSnapshot(tooltip, snapshots, "welcome-light");
        settings.CardColor = darkCard;
        ThemeService.Apply(settings);
        Click(Find(tooltip, "Turu başlat"));
        Pump();
        Click(Find(tooltip, "Geri"));
        Pump();
        Click(Find(tooltip, "Turu başlat"));
        for (int step = 1; step < OnboardingStep.All.Count; step++)
        {
            Pump();
            var stage = OnboardingStep.All[step].Stage;
            if (stage == OnboardingStage.Widgets)
            {
                Check(application.Windows.OfType<TourSpotlight>().Any() && OnboardingTargetResolver.Bounds(widget.Widget) is not null,
                    "Masaüstü spotlight gerçek widget penceresini vurgulamalı.");
            }
            if (stage == OnboardingStage.Island)
            {
                var island = application.Windows.OfType<IslandWindow>().Single();
                var guide = island.OnboardingHost.Children.OfType<GuideLine_View>().Single();
                Check(guide.IsVisible && guide.DataContext is not null, "GuideLine, gerçek üst paneli vurgulamalı.");
                var hole = Visuals(guide).OfType<System.Windows.Shapes.Path>().Single(path => path.Name == "OverlayPath");
                var tab = island.FindOnboardingTab("music")!;
                var center = tab.TranslatePoint(new Point(tab.ActualWidth / 2, tab.ActualHeight / 2), hole);
                Check(hole.Data is not null && !hole.Data.FillContains(center), "Karartma gerçek sekme için açık alan bırakmalı.");
                Click(Find(tooltip, "Takvim"));
                Pump();
                Check(OnboardingService.TryShortcut(OnboardingStage.Island), "Üst panel kısayolu tura yönelmeli.");
                SaveSnapshot(island, snapshots, "island");
                SaveSnapshot(tooltip, snapshots, "island-guide");
            }
            if (stage == OnboardingStage.Command)
            {
                Check(application.Windows.OfType<CommandWindow>().Any() && Calculator.Evaluate("250*18%") == 45,
                    "Komut kutusunda örnek hesap hazır olmalı.");
                Check(OnboardingService.TryShortcut(OnboardingStage.Command), "Komut kısayolu denemeye yönelmeli.");
            }
            if (stage == OnboardingStage.Clipboard) Check(Walk(application.Windows.OfType<IslandWindow>().Single()).OfType<ClipboardView>().Any(),
                "Pano örneği gerçek görünümü kullanmalı.");
            if (stage == OnboardingStage.Shelf)
            {
                var island = application.Windows.OfType<IslandWindow>().Single();
                Click(Find(island, "Örneği rafa ekle"));
                Check(Walk(island).OfType<TextBlock>().Any(text => text.Text.Contains("rafa eklendi")), "Raf örneği çalışmalı.");
            }
            if (stage == OnboardingStage.Appearance)
            {
                var panel = application.Windows.OfType<PanelWindow>().Single();
                Check(panel.OnboardingHost.Children.OfType<GuideLine_View>().Single().IsVisible, "Görünüm paneli GuideLine ile vurgulanmalı.");
                Click(Walk(panel).OfType<Button>().First(b => b.Content is StackPanel row &&
                    row.Children.OfType<TextBlock>().Any(t => t.Text == "Mavi")));
                Pump();
                Check(settings.Accent == "#1DB954" && panel.Resources["Accent"] is not null, "Tema denemesi ayarlara yazılmamalı.");
            }
            if (stage is OnboardingStage.Phone or OnboardingStage.Focus) SaveSnapshot(tooltip, snapshots, stage.ToString().ToLowerInvariant());
            Click(Find(tooltip, stage == OnboardingStage.Complete ? "DeskWidgets’i kullanmaya başla" : "İleri"));
        }
        Pump(350);
        Check(widget.IsVisible, "Kapatma mevcut widget'ı etkilememeli.");
        widget.Close();
        var remaining = application.Windows.Cast<Window>().Select(w => $"{w.GetType().Name} ({w.Title}, {w.IsVisible})").ToArray();
        Check(remaining.Length == 0, "Kapatma tüm eğitim pencerelerini bırakmalı: " + string.Join(", ", remaining));
        Check(settings.IslandTab == "control" && settings.Shelf.Count == 0, "Tur kullanıcı verisini değiştirmemeli.");
        OnboardingService.Shutdown();
        Console.WriteLine($"GEÇTİ  Windows WPF turu: {OnboardingStep.All.Count} adım, GuideLine, örnekler, kapatma ve yeniden başlatma.");
    }

    private static void SaveSnapshot(Window window, string? output, string name)
    {
        if (output is null) return;
        Pump(320);
        Directory.CreateDirectory(output);
        var dpi = VisualTreeHelper.GetDpi(window);
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth * dpi.DpiScaleX),
            (int)Math.Ceiling(window.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(System.IO.Path.Combine(output, name + ".png"));
        encoder.Save(stream);
    }

    private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var item in Visuals(VisualTreeHelper.GetChild(root, i))) yield return item;
    }

    private static void Pump(int duration = 55)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(duration) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static Button Find(DependencyObject root, string text) =>
        Walk(root).OfType<Button>().First(b => Equals(b.Content, text));

    private static IEnumerable<DependencyObject> Walk(DependencyObject element)
    {
        yield return element;
        foreach (var child in LogicalTreeHelper.GetChildren(element).OfType<DependencyObject>())
            foreach (var node in Walk(child)) yield return node;
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
