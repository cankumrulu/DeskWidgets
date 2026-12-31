using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeskWidgets.Core;
using L = DeskWidgets.Core.Localization;

internal static class WorkspaceUiTests
{
    private sealed class OwnedDesktop(Window first, Window second) : IWorkspaceDesktop
    {
        private readonly WorkspaceDesktop _native = new();
        public IReadOnlyList<WorkspaceDisplay> ReadDisplays() => _native.ReadDisplays();
        public IReadOnlyList<WorkspaceCandidate> ReadWindows() => new[] { first, second }.Select((window, slot) =>
            _native.ReadWindow(new WindowInteropHelper(window).Handle, Environment.ProcessPath!, "Test editor", slot)).OfType<WorkspaceCandidate>().ToArray();
        public void Launch(string target) => throw new Exception("The native UI test must never launch user apps.");
        public bool Place(WorkspaceCandidate window, WorkspaceDisplay display, System.Drawing.Rectangle bounds, bool maximized) => _native.Place(window, display, bounds, maximized);
    }
    internal static void Run(string language, string? output)
    {
        ExceptionDispatchInfo? error = null;
        var thread = new Thread(() => { try { Check(language, output); } catch (Exception ex) { error = ExceptionDispatchInfo.Capture(ex); } });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join(); error?.Throw();
    }
    private static void Check(string language, string? output)
    {
        L.Use(language);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var name in new[] { "Styles", "Panel", "Menu" }) app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/DeskWidgets;component/Themes/{name}.xaml") });
        string folder = Path.Combine(Path.GetTempPath(), "dw-workspace-ui-" + Guid.NewGuid().ToString("N"));
        var settings = new AppSettings { AutoSettingsBackup = false, FirstRunDone = true, TourDone = true };
        ThemeService.Apply(settings);
        var first = new Window { Title = "PRIVATE test document A", Left = 100, Top = 130, Width = 360, Height = 240 };
        var second = new Window { Title = "PRIVATE test document B", Left = 520, Top = 160, Width = 380, Height = 260 };
        var desktop = new OwnedDesktop(first, second);
        var service = new WorkspaceService(settings, () => SettingsStore.SaveTo(settings, folder), desktop);
        WorkspaceWindow? panel = null;
        void Verify(bool ok, string message) { if (!ok) throw new Exception(message); Console.WriteLine("PASS: " + language + ": " + message); }
        void Click(string name) => Descendants(panel!).OfType<Button>().Single(button => Equals(button.Content, L.T(name))).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            first.Show(); second.Show(); Pump(); second.WindowState = WindowState.Maximized; Pump();
            first.WindowState = WindowState.Minimized; Pump();
            Verify(desktop.ReadWindows().All(window => window.NormalBounds.Width > 0 && window.NormalBounds.Height > 0), "minimised/maximised normal bounds captured through Win32");
            first.WindowState = WindowState.Normal; Pump();
            panel = new WorkspaceWindow(service); panel.Show(); Pump();
            Verify(panel.Title == L.T("Çalışma alanları"), "workspace interface language");
            Click("Tümünü seç");
            Descendants(panel).OfType<TextBox>().Single().Text = "İş · Work";
            Click("Seçilen pencereleri kaydet"); Pump();
            Verify(settings.Workspaces.Count == 1 && settings.Workspaces[0].Windows.Count == 2, "selection and Save persist both owned test windows");
            Verify(!File.ReadAllText(Path.Combine(folder, "settings.json")).Contains("PRIVATE"), "window titles never reach settings JSON");
            var original = settings.Workspaces[0].Windows[0];
            second.WindowState = WindowState.Normal; first.Left += 230; first.Top += 100; first.Width = 500; Pump();
            Click("Geri yükle"); Pump(); Pump();
            var restored = desktop.ReadWindows();
            var work = desktop.ReadDisplays().Single(display => display.Name == original.Monitor).WorkArea;
            var wanted = WorkspaceService.Bounds(original, work);
            Verify(Math.Abs(restored[0].NormalBounds.X - wanted.X) <= 2 && Math.Abs(restored[0].NormalBounds.Y - wanted.Y) <= 2 && Math.Abs(restored[0].NormalBounds.Width - wanted.Width) <= 2,
                "actual owned window location and size restored through SetWindowPlacement");
            Verify(restored[1].Maximized, "maximised state restored");
            Verify(!service.Busy && Descendants(panel).OfType<Button>().Single(button => Equals(button.Content, L.T("Geri yüklemeyi iptal et"))).IsEnabled == false,
                "restore stops progress and enables normal controls");
            var manager = new WidgetManager(settings, value => SettingsStore.SaveTo(value, folder));
            using var assistant = new AssistantService(manager);
            var engine = new CommandEngine(manager, assistant, manager.Save);
            var commands = engine.Query("workspace İş", Array.Empty<InstalledApp>());
            var workspace = commands.Single(command => command.Reference?.Kind == "workspace");
            Verify(workspace.Title == "İş · Work" && engine.Query("alan İş", Array.Empty<InstalledApp>()).Any(command => command.Reference?.Kind == "workspace"), "Turkish/English command search finds the same workspace");
            engine.Library.ToggleFavorite(workspace.Reference!);
            Verify(engine.Query("", Array.Empty<InstalledApp>(), 40).Any(command => command.Reference?.Kind == "workspace"), "workspace appears in command home and favourites");
            if (output is not null)
            {
                Directory.CreateDirectory(output); Save(panel, Path.Combine(output, "workspaces-" + language + ".png"));
                ThemeService.Apply(new AppSettings { CardColor = "#FFF7F7F7" }); Pump(); Save(panel, Path.Combine(output, "workspaces-light-" + language + ".png"));
            }
            Verify(SettingsStore.LoadFrom(folder).Workspaces[0].Name == "İş · Work", "saved workspace survives a settings reload");
        }
        finally { panel?.Close(); first.Close(); second.Close(); app.Shutdown(); if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
    private static void Pump()
    {
        var frame = new DispatcherFrame(); var timer = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; }; timer.Start(); Dispatcher.PushFrame(frame);
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var descendant in Descendants(child)) yield return descendant; }
    }
    private static void Save(Window window, string path)
    {
        window.UpdateLayout(); var image = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32); image.Render(window);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image)); using var stream = File.Create(path); encoder.Save(stream);
    }
}
