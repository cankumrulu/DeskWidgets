using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeskWidgets.Core;
using DeskWidgets.Tools;
using DeskWidgets.Widgets.Clock;
using DeskWidgets.Widgets.Note;
using DeskWidgets.Widgets.Todo;
using L = DeskWidgets.Core.Localization;

internal static class LocalizationUiTests
{
    internal static void Run(string language, string? output)
    {
        ExceptionDispatchInfo? error = null;
        var thread = new Thread(() => { try { CheckWindows(language, output); } catch (Exception ex) { error = ExceptionDispatchInfo.Capture(ex); } });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join(); error?.Throw();
    }
    private static void CheckWindows(string language, string? output)
    {
        L.Use(language);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var name in new[] { "Styles", "Panel", "Menu" }) app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/DeskWidgets;component/Themes/{name}.xaml") });
        string folder = Path.Combine(Path.GetTempPath(), "dw-language-ui-" + Guid.NewGuid().ToString("N"));
        var settings = new AppSettings { Language = language, FirstRunDone = true, TourDone = true, Dock = false, TopBar = false, AutoSettingsBackup = false };
        ThemeService.Apply(settings);
        var manager = new WidgetManager(settings, value => SettingsStore.SaveTo(value, folder));
        int restarts = 0; manager.Restart = () => restarts++;
        var panel = new PanelWindow(manager);
        var widgets = new StackPanel(); widgets.Children.Add(new NoteWidget()); widgets.Children.Add(new TodoWidget()); widgets.Children.Add(new ClockWidget());
        var preview = new Window { Content = widgets, Width = 400, SizeToContent = SizeToContent.Height };
        var tour = new OnboardingTooltip(() => { }, () => { }, () => { }, () => { });
        void Check(bool ok, string message) { if (!ok) throw new Exception(message); Console.WriteLine("PASS: " + message); }
        // Sekme düğmeleri simge ve yazı taşır; adları otomasyon adındadır.
        bool Named(Button button, string label) => Equals(button.Content, label) || System.Windows.Automation.AutomationProperties.GetName(button) == label;
        void Click(string label) => Descendants(panel).OfType<Button>().Single(button => Named(button, label)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            panel.Show(); preview.Show(); Pump();
            Check(Descendants(panel).OfType<Button>().Any(b => Named(b, L.T("Genel"))), language + ": settings navigation translated");
            Click(L.T("Genel")); Pump();
            Check(Descendants(panel).OfType<TextBlock>().Any(t => t.Text == L.T("Ayar yedekleri")), language + ": General content translated");
            Check(Descendants(preview).OfType<TextBlock>().Any(t => t.Text == L.T("Not")), language + ": embedded XAML widget text translated");
            var input = Descendants(preview).OfType<TextBox>().First(); input.Text = "Özel not · Keep my content";
            Check(input.Text == "Özel not · Keep my content", language + ": editable user text preserved");
            tour.Render(new OnboardingState(), null); tour.Show(); Pump();
            Check(Descendants(tour).OfType<TextBlock>().Any(t => t.Text == L.T("DeskWidgets’a hoş geldin")), language + ": welcome tour translated");
            var samples = new List<ClipItem> { new() { Kind = ClipKind.Text, Text = "Kullanıcı metni · User text", Key = "sample" } };
            var extras = new StackPanel();
            var clipboard = new ClipboardView(samples, _ => { }, () => { }); extras.Children.Add(clipboard);
            extras.Children.Add(new ShelfView(settings, () => { }, showClose: false));
            var quota = new UsageDetailsView("Codex", () => { }); extras.Children.Add(quota);
            preview.Content = extras; Pump();
            Check(Descendants(clipboard).OfType<TextBlock>().Any(t => t.Text == samples[0].Text), language + ": clipboard content is not translated");
            Check(Descendants(quota).OfType<TextBlock>().Any(t => t.Text == L.T("5 saatlik kullanım")), language + ": quota window labels translated");
            if (output is not null)
            {
                Directory.CreateDirectory(output); Save(panel, Path.Combine(output, "general-" + language + ".png"));
                Click(L.T("Görünüm")); Pump(); Save(panel, Path.Combine(output, "appearance-" + language + ".png"));
                Check(Descendants(panel).OfType<TextBlock>().Any(t => t.Text == L.T("Vurgu rengi")), language + ": appearance controls translated");
                ThemeService.Apply(new AppSettings { CardColor = "#FFF7F7F7" }); Click(L.T("Görünüm")); Pump(); Save(panel, Path.Combine(output, "appearance-light-" + language + ".png"));
                ThemeService.Apply(settings);
                Click(L.T("Widget'lar")); Pump(); Save(panel, Path.Combine(output, "widgets-" + language + ".png"));
                Click(L.T("Düzenler")); Pump(); Save(panel, Path.Combine(output, "profiles-" + language + ".png"));
                Click(L.T("Kısayollar")); Pump(); Save(panel, Path.Combine(output, "shortcuts-" + language + ".png"));
                Click(L.T("Genel")); Pump();
                // Dock girdisi yalnızca PanelWindow.Open ile açılan ana pencere için vardır.
                Check(PanelWindow.DockApp is null, language + ": no Dock entry for other windows");
                int changes = 0; Action count = () => changes++;
                PanelWindow.PresenceChanged += count;
                PanelWindow.Open(manager); Pump();
                var entry = PanelWindow.DockApp;
                Check(entry is { Key: PanelWindow.DockKey, Windows.Count: 1 } && entry.Windows[0] != IntPtr.Zero, language + ": open settings has one Dock entry");
                PanelWindow.Open(manager); Pump();
                Check(changes == 1, language + ": reopening keeps a single entry");
                PanelWindow.CloseOpen(); Pump();
                Check(PanelWindow.DockApp is null && changes == 2, language + ": closing settings removes the Dock entry");
                PanelWindow.PresenceChanged -= count;
            }
            string next = language == "en" ? "tr" : "en";
            Click(next == "en" ? "English" : "Türkçe");
            Check(settings.Language == language && !File.Exists(Path.Combine(folder, "settings.json")), language + ": language preview does not save before Apply");
            Click(L.T("Dili uygula ve yeniden başlat"));
            Check(restarts == 1 && SettingsStore.LoadFrom(folder).Language == next && L.Language == language, language + ": Apply saves choice before requesting normal restart");
        }
        finally { tour.Close(); panel.Close(); preview.Close(); app.Shutdown(); if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var descendant in Descendants(child)) yield return descendant; }
    }
    private static void Pump() { var frame = new DispatcherFrame(); Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false)); Dispatcher.PushFrame(frame); }
    private static void Save(Window window, string path)
    {
        window.UpdateLayout(); var image = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32); image.Render(window);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image)); using var stream = File.Create(path); encoder.Save(stream);
    }
}
