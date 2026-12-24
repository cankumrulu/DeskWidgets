using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeskWidgets.Core;

internal static class CommandLibraryUiTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    public static void Run(string? snapshot)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            string root = Path.Combine(Path.GetTempPath(), "dw-command-ui-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(root);
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                foreach (var resource in new[] { "Styles", "Panel", "Menu" }) app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/DeskWidgets;component/Themes/{resource}.xaml") });
                var settings = new AppSettings { FirstRunDone = true, TourDone = true };
                ThemeService.Apply(settings); var manager = new WidgetManager(settings); using var assistant = new AssistantService(manager);
                int saves = 0; var launched = new List<CommandLink>();
                var engine = new CommandEngine(manager, assistant, () => saves++, launched.Add, _ => { });
                void Check(bool ok, string text) { if (!ok) throw new Exception(text); Console.WriteLine("PASS: " + text); }
                void Click(DependencyObject parent, string text) => Descendants(parent).OfType<Button>().Single(button => Equals(button.Content, text)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var editor = new PersonalCommandsWindow(engine, new CommandLink("Proje klasörü", root)); editor.Show(); Pump();
                var name = Descendants(editor).OfType<TextBox>().Single(); name.Text = "proje";
                typeof(PersonalCommandsWindow).GetMethod("AddTarget", Private)!.Invoke(editor, new object[] { new CommandLink("TestApp", "Example.App!Main") });
                Click(editor, "Komutu kaydet");
                Check(settings.PersonalCommands.Count == 1 && settings.PersonalCommands[0].Targets.Count == 2 && launched.Count == 0, "WPF düzenleyicide grup kaydedilir; kaydetmek uygulamaları açmaz");
                var commandList = (ListBox)typeof(PersonalCommandsWindow).GetField("_commands", Private)!.GetValue(editor)!;
                commandList.SelectedIndex = 0; string id = settings.PersonalCommands[0].Id; name.Text = "çalışma alanı"; Click(editor, "Komutu kaydet");
                Check(settings.PersonalCommands[0].Id == id && settings.PersonalCommands[0].Name == "çalışma alanı", "WPF düzenleyicide isim değiştirme kimliği ve hedefleri korur");
                if (snapshot is not null) { Directory.CreateDirectory(snapshot); Save(editor, Path.Combine(snapshot, "commands-editor.png")); }
                editor.Close();
                var apps = new[] { new InstalledApp("TestApp", "Example.App!Main") };
                CommandWindow Palette(bool practice = false) { var window = new CommandWindow(engine, practice, apps); window.Show(); window.Activate(); Pump(); return window; }
                var palette = Palette(); palette.SetQuery("TestApp"); Pump();
                var favorite = Descendants(palette).OfType<Button>().Single(button => System.Windows.Automation.AutomationProperties.GetName(button) == "Favori · TestApp");
                favorite.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump();
                Check(settings.CommandFavorites.Count == 1 && launched.Count == 0 && palette.IsVisible, "Yıldız düğmesi favori ekler, sonucu çalıştırmaz ve kutuyu kapatmaz");
                palette.SetQuery(""); Pump();
                var rows = (IReadOnlyList<Command>)typeof(CommandWindow).GetField("_commands", Private)!.GetValue(palette)!;
                Check(rows[0].Reference?.Value == "Example.App!Main" && !rows[0].IsExample, "Boş komut kutusunda favori gerçek çalıştırılabilir sonuç olur");
                if (snapshot is not null) Save(palette, Path.Combine(snapshot, "command-palette.png"));
                typeof(CommandWindow).GetMethod("Run", Private)!.Invoke(palette, new object[] { 0 }); Pump();
                Check(launched.Count == 1 && settings.CommandRecents.Count == 1 && !palette.IsVisible, "Boş kutuda favori çalıştırılır ve geçmişe eklenir");
                palette = Palette(); palette.SetQuery("ÇALIŞMA ALANI"); Pump();
                typeof(CommandWindow).GetMethod("Run", Private)!.Invoke(palette, new object[] { 0 }); Pump();
                Check(launched.Count == 3 && launched[1].Target == root && launched[2].Target == "Example.App!Main", "Komut kutusundan grup uygulama ve klasör hedeflerini sırayla açar");
                int before = settings.CommandRecents.Count; var practice = Palette(true); practice.SetQuery("çalışma alanı"); int succeeded = 0; practice.PracticeSucceeded += () => succeeded++;
                typeof(CommandWindow).GetMethod("Run", Private)!.Invoke(practice, new object[] { 0 });
                Check(succeeded == 1 && launched.Count == 3 && settings.CommandRecents.Count == before, "Onboarding denemesi kişisel komutu açmaz veya geçmişe yazmaz");
                Check(Descendants(practice).OfType<Button>().Where(button => System.Windows.Automation.AutomationProperties.GetName(button).StartsWith("Favori ·")).All(button => !button.IsEnabled), "Onboarding sırasında favori değişiklikleri kapalıdır");
                practice.Close();
                var examples = new CommandWindow(new CommandEngine(new WidgetManager(new AppSettings()), assistant, () => { }), false, Array.Empty<InstalledApp>()); examples.Show(); Pump();
                typeof(CommandWindow).GetMethod("Run", Private)!.Invoke(examples, new object[] { 1 });
                Check(examples.IsVisible && Descendants(examples).OfType<TextBox>().Single().Text == "250*18%", "Boş kutudaki örnek sonucu çalıştırmak yerine arama alanına yazar");
                examples.Close();
                Check(saves >= 5, "Favori, komut ve geçmiş değişiklikleri kaydetme bildirimini verir");
                app.Shutdown(); Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join(); failure?.Throw();
    }
    private static void Pump() { var frame = new DispatcherFrame(); var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) }; timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; }; timer.Start(); Dispatcher.PushFrame(frame); }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent) { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
    private static void Save(Window window, string path) { window.UpdateLayout(); var image = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32); image.Render(window); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image)); using var file = File.Create(path); encoder.Save(file); }
}
