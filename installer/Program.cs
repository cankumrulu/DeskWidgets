using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Management;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace DeskWidgets.Setup
{
    /// <summary>
    /// Kurar, günceller ve kaldırır. Yönetici izni yalnızca .NET çalışma zamanı eksikse (Microsoft'un kendi kurucusu) istenir.
    /// Ayarlar (%AppData%\DeskWidgets) her durumda korunur.
    /// Parametreler: /kaldir, /paket &lt;zip&gt; (indirmek yerine yerel paket).
    /// </summary>
    internal static class Program
    {
        private const string Release = "https://github.com/cankumrulu/DeskWidgets/releases/latest/download/";
        private const string Package = "DeskWidgets-win-x64.zip";
        private const string RuntimeUrl = "https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe";
        private const string WebViewUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\DeskWidgets";

        private static readonly string Target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "DeskWidgets");
        private static readonly string AppExe = Path.Combine(Target, "DeskWidgets.exe");
        private static readonly string SetupCopy = Path.Combine(Target, "DeskWidgets-Setup.exe");
        private static readonly string Stamp = Path.Combine(Target, "paket.sha256");

        private static string T(string tr, string en) => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr" ? tr : en;
        private static string Programs(string name) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), name + ".lnk");
        private static string UpdateShortcut => Programs(T("DeskWidgets Güncelle", "Update DeskWidgets"));

        private static string DesktopLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "DeskWidgets.lnk");

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Contains("/kaldir")) { Uninstall(); return; }
            int at = Array.IndexOf(args, "/paket");
            new Application().Run(new SetupWindow(at >= 0 && at + 1 < args.Length ? args[at + 1] : null).Window);
        }

        private sealed class Step
        {
            internal TextBlock Mark, Label;
        }

        private sealed class SetupWindow
        {
            internal readonly Window Window;
            private readonly string _localPackage;
            private readonly CheckBox _autoStart, _desktop, _tools;
            private readonly Button _action, _close;
            private readonly ProgressBar _bar;
            private readonly TextBlock _sub, _detail, _note;
            private readonly StackPanel _options, _progress, _steps;
            private readonly List<string> _warnings = new List<string>();
            private bool _busy, _installed;
            private Step _step;

            internal SetupWindow(string localPackage)
            {
                _localPackage = localPackage;
                using (var xaml = typeof(Program).Assembly.GetManifestResourceStream("SetupWindow.xaml"))
                    Window = (Window)XamlReader.Load(xaml);
                T1<Image>("Logo").Source = Logo();
                Window.Icon = Logo();
                _autoStart = T1<CheckBox>("StartWithWindows");
                _desktop = T1<CheckBox>("DesktopShortcut");
                _tools = T1<CheckBox>("VideoTools");
                _action = T1<Button>("Action");
                _close = T1<Button>("CloseButton");
                _bar = T1<ProgressBar>("Bar");
                _sub = T1<TextBlock>("Sub");
                _detail = T1<TextBlock>("Detail");
                _note = T1<TextBlock>("Note");
                _options = T1<StackPanel>("Options");
                _progress = T1<StackPanel>("Progress");
                _steps = T1<StackPanel>("Steps");

                bool update = File.Exists(AppExe);
                var version = typeof(Program).Assembly.GetName().Version.ToString(3);
                _sub.Text = update ? T("Kurulu sürümü güncelle ya da onar", "Update or repair your installation")
                    : T("Widget'lar, Dock ve üst çubuk · sürüm ", "Widgets, Dock and top bar · version ") + version;
                _autoStart.Content = Option(T("Windows ile başlat", "Start with Windows"), T("Bilgisayar açılınca hazır olsun", "Ready when you sign in"));
                _desktop.Content = Option(T("Masaüstü kısayolu", "Desktop shortcut"), T("Başlat menüsü kısayolu her durumda eklenir", "A Start menu shortcut is always added"));
                _tools.Content = Option(T("Video indirme ve dönüştürme araçları", "Video download and conversion tools"),
                    T("yt-dlp, FFmpeg ve Deno · kendi internetinden yaklaşık 250 MB iner, diskte 450 MB", "yt-dlp, FFmpeg and Deno · about 250 MB download, 450 MB on disk"));
                _autoStart.IsChecked = !update || Registered();
                _desktop.IsChecked = !update || File.Exists(DesktopLink);
                _tools.IsChecked = true;
                _note.Text = T("Eksikse .NET 8 ve WebView2 de Microsoft'tan kurulur. Ayarların korunur.",
                    "Missing .NET 8 and WebView2 are installed from Microsoft. Your settings are kept.");
                _action.Content = update ? T("Güncelle", "Update") : T("Kur", "Install");

                _action.Click += async (s, e) =>
                {
                    if (_installed) Window.Close();
                    else await Run();
                };
                _close.Click += (s, e) => Window.Close();
                Window.MouseLeftButtonDown += (s, e) => Window.DragMove();
                // Dosyalar yazılırken pencere kapanmasın.
                Window.Closing += (s, e) => e.Cancel = _busy;
            }

            private TElement T1<TElement>(string name) where TElement : class => (TElement)Window.FindName(name);

            private static ImageSource Logo()
            {
                using (var stream = typeof(Program).Assembly.GetManifestResourceStream("app.ico"))
                    return BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad)
                        .Frames.OrderByDescending(f => f.PixelWidth).First();
            }

            private static object Option(string title, string hint)
            {
                var panel = new StackPanel();
                panel.Children.Add(new TextBlock { Text = title });
                panel.Children.Add(new TextBlock { Text = hint, FontSize = 12, Opacity = .6, TextWrapping = TextWrapping.Wrap });
                return panel;
            }

            private async Task Run()
            {
                bool autoStart = _autoStart.IsChecked == true, desktop = _desktop.IsChecked == true, tools = _tools.IsChecked == true;
                _busy = true;
                _warnings.Clear();
                _steps.Children.Clear();
                _options.Visibility = Visibility.Collapsed;
                _progress.Visibility = Visibility.Visible;
                _action.Visibility = Visibility.Collapsed;
                _close.IsEnabled = false;
                _note.Text = "";
                var work = Path.Combine(Path.GetTempPath(), "DeskWidgets-Setup-" + Guid.NewGuid().ToString("N"));
                try
                {
                    Directory.CreateDirectory(work);
                    await EnsureRuntime(work);
                    await EnsureWebView(work);
                    await InstallApp(work);
                    Register(autoStart, desktop);
                    if (tools) await InstallTools();
                    Process.Start(new ProcessStartInfo(AppExe) { WorkingDirectory = Target, UseShellExecute = true });
                    _installed = true;
                    Mark("✓", "#2DD4A7");
                    Finish(T("Hazır! DeskWidgets açıldı.", "Done! DeskWidgets is running."), string.Join("\n", _warnings), T("Bitir", "Finish"));
                }
                catch (Exception ex)
                {
                    Mark("✕", "#FF7A7A");
                    Finish(T("Kurulamadı", "Setup failed"), ex.Message, T("Yeniden dene", "Try again"));
                }
                finally
                {
                    try { Directory.Delete(work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            }

            private void Finish(string headline, string detail, string button)
            {
                _busy = false;
                _close.IsEnabled = true;
                _bar.IsIndeterminate = false;
                if (_installed) _bar.Value = 100;
                _sub.Text = headline;
                _detail.Text = detail;
                _action.Content = button;
                _action.Visibility = Visibility.Visible;
                _action.Focus();
            }

            /// <summary>Önceki adımı tamamlandı sayıp yenisini başlatır.</summary>
            private void Begin(string text)
            {
                Mark("✓", "#2DD4A7");
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
                _step = new Step
                {
                    Mark = new TextBlock { Text = "●", Width = 22, Foreground = Brush("#3B9EF5") },
                    Label = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
                };
                row.Children.Add(_step.Mark);
                row.Children.Add(_step.Label);
                _steps.Children.Add(row);
                _sub.Text = T("Kuruluyor…", "Installing…");
                _detail.Text = "";
                _bar.IsIndeterminate = true;
            }

            private void Mark(string mark, string color)
            {
                if (_step == null || _step.Mark.Text != "●") return;
                _step.Mark.Text = mark;
                _step.Mark.Foreground = Brush(color);
            }

            private static Brush Brush(string color) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));

            private void Percent(int value, string detail)
            {
                _bar.IsIndeterminate = false;
                _bar.Value = value;
                _detail.Text = detail;
            }

            private async Task Download(string url, string file)
            {
                using (var client = new WebClient())
                {
                    client.Headers.Add("User-Agent", "DeskWidgets-Setup");
                    client.DownloadProgressChanged += (s, e) => Window.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (e.TotalBytesToReceive > 0)
                            Percent(e.ProgressPercentage, $"{e.BytesReceived / 1048576.0:0.0} / {e.TotalBytesToReceive / 1048576.0:0.0} MB");
                    }));
                    await client.DownloadFileTaskAsync(new Uri(url), file);
                }
            }

            /// <summary>Microsoft'un kurucusunu indirir, imzasını doğrular ve sessiz çalıştırır.</summary>
            private async Task RunMicrosoft(string url, string file, string arguments, bool elevate)
            {
                await Download(url, file);
                if (!SignedByMicrosoft(file))
                    throw new InvalidDataException(T("İndirilen Microsoft kurucusunun imzası doğrulanamadı.", "The Microsoft installer signature could not be verified."));
                _bar.IsIndeterminate = true;
                _detail.Text = elevate ? T("Windows izin isterse onayla.", "Approve the Windows prompt if asked.") : "";
                await Task.Run(() =>
                {
                    var start = new ProcessStartInfo(file, arguments) { UseShellExecute = true };
                    if (elevate) start.Verb = "runas";
                    using (var process = Process.Start(start)) process.WaitForExit();
                });
            }

            private async Task EnsureRuntime(string work)
            {
                Begin(T(".NET 8 çalışma zamanı", ".NET 8 runtime"));
                if (HasRuntime()) return;
                await RunMicrosoft(RuntimeUrl, Path.Combine(work, "windowsdesktop-runtime.exe"), "/install /quiet /norestart", true);
                if (!HasRuntime()) throw new InvalidOperationException(T(".NET 8 kurulamadı.", ".NET 8 could not be installed."));
            }

            private async Task EnsureWebView(string work)
            {
                Begin(T("WebView2 (web duvar kâğıtları için)", "WebView2 (for web wallpapers)"));
                if (HasWebView()) return;
                // Yalnızca bir özellik buna bağlı: kurulamazsa kurulum sürer.
                try { await RunMicrosoft(WebViewUrl, Path.Combine(work, "webview2.exe"), "/silent /install", false); }
                catch (Exception ex) when (ex is WebException || ex is InvalidDataException || ex is System.ComponentModel.Win32Exception) { }
                if (HasWebView()) return;
                Mark("!", "#F5C04B");
                _warnings.Add(T("WebView2 kurulamadı; web duvar kâğıtları çalışmayabilir.", "WebView2 could not be installed; web wallpapers may not work."));
            }

            private async Task InstallApp(string work)
            {
                Begin("DeskWidgets");
                string zip = _localPackage, hash;
                if (zip == null)
                {
                    var sums = Path.Combine(work, "SHA256SUMS.txt");
                    await Download(Release + "SHA256SUMS.txt", sums);
                    hash = File.ReadAllLines(sums).Select(l => l.Split(new[] { ' ', '*' }, StringSplitOptions.RemoveEmptyEntries))
                        .Where(p => p.Length == 2 && p[1] == Package).Select(p => p[0].ToLowerInvariant()).FirstOrDefault()
                        ?? throw new InvalidDataException(T("Sürümde kurulum paketi yok.", "The release has no setup package."));
                    // Aynı sürüm kuruluysa yeniden indirme.
                    if (!File.Exists(AppExe) || !File.Exists(Stamp) || File.ReadAllText(Stamp) != hash)
                    {
                        zip = Path.Combine(work, Package);
                        await Download(Release + Package, zip);
                        if (Hash(zip) != hash)
                            throw new InvalidDataException(T("İndirilen paket doğrulanamadı.", "The downloaded package failed verification."));
                    }
                }
                else hash = Hash(zip);
                _bar.IsIndeterminate = true;
                if (zip != null) await Task.Run(() => Unpack(zip, hash, work));
            }

            /// <summary>Araçları kurulu uygulama indirip doğrular; ilerlemeyi satır satır bildirir.</summary>
            private async Task InstallTools()
            {
                Begin(T("Video araçları", "Video tools"));
                int code = await Task.Run(() =>
                {
                    var start = new ProcessStartInfo(AppExe, "--install-tools")
                        { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
                    using (var process = Process.Start(start))
                    {
                        string line;
                        while ((line = process.StandardOutput.ReadLine()) != null)
                        {
                            var parts = line.Split('|');
                            if (parts.Length == 2 && int.TryParse(parts[1], out var percent))
                                Window.Dispatcher.BeginInvoke(new Action(() => Percent(percent, parts[0] + " · %" + percent)));
                        }
                        process.WaitForExit();
                        return process.ExitCode;
                    }
                });
                if (code == 0) return;
                Mark("!", "#F5C04B");
                _warnings.Add(T("Video araçları indirilemedi; İndirici'den sonra kurabilirsin.", "Video tools could not be downloaded; you can install them later from Downloader."));
            }
        }

        private static bool HasWebView()
        {
            const string client = @"Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
            return new[]
            {
                (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\" + client), (Registry.CurrentUser, @"Software\" + client),
            }.Any(place =>
            {
                using (var key = place.Item1.OpenSubKey(place.Item2))
                    return key?.GetValue("pv") is string version && version.Length > 0 && version != "0.0.0.0";
            });
        }

        private static bool Registered()
        {
            using (var run = Registry.CurrentUser.OpenSubKey(RunKey)) return run?.GetValue("DeskWidgets") != null;
        }

        private static bool HasRuntime()
        {
            var root = Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var shared = Path.Combine(root, "dotnet", "shared", "Microsoft.WindowsDesktop.App");
            return Directory.Exists(shared) && Directory.GetDirectories(shared, "8.*").Length > 0;
        }

        private static string Hash(string file)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(file))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>Paketi önce ayrı klasöre açar; bozuk paket kurulu sürüme dokunmaz.</summary>
        private static void Unpack(string zip, string hash, string work)
        {
            var staged = Path.Combine(work, "uygulama");
            ZipFile.ExtractToDirectory(zip, staged);
            if (!File.Exists(Path.Combine(staged, "DeskWidgets.exe")))
                throw new InvalidDataException(T("Paket eksik.", "The package is incomplete."));
            StopApp();
            Directory.CreateDirectory(Target);
            foreach (var file in Directory.GetFiles(staged, "*", SearchOption.AllDirectories))
            {
                var destination = Path.Combine(Target, file.Substring(staged.Length + 1));
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                File.Copy(file, destination, true);
            }
            File.WriteAllText(Stamp, hash);
        }

        /// <summary>Çalışan kopyayı kapatır. Görev çubuğu bekçisine dokunulmaz: asıl uygulama kapanınca çubuğu geri getirip kendi çıkar.</summary>
        private static void StopApp()
        {
            using (var search = new ManagementObjectSearcher("SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name='DeskWidgets.exe'"))
                foreach (var item in search.Get())
                {
                    if (((item["CommandLine"] as string) ?? "").Contains("watch")) continue;
                    try { Process.GetProcessById(Convert.ToInt32(item["ProcessId"])).Kill(); }
                    catch (ArgumentException) { }
                    catch (InvalidOperationException) { }
                }
            for (int i = 0; i < 20 && Process.GetProcessesByName("DeskWidgets").Length > 0; i++) System.Threading.Thread.Sleep(250);
        }

        private static void Shortcut(string link, string target, string arguments = "")
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            var shortcut = shell.CreateShortcut(link);
            shortcut.TargetPath = target;
            shortcut.Arguments = arguments;
            shortcut.WorkingDirectory = Target;
            shortcut.Save();
        }

        private static void Register(bool autoStart, bool desktop)
        {
            if (!string.Equals(Assembly.GetExecutingAssembly().Location, SetupCopy, StringComparison.OrdinalIgnoreCase))
                File.Copy(Assembly.GetExecutingAssembly().Location, SetupCopy, true);
            Shortcut(Programs("DeskWidgets"), AppExe);
            Shortcut(UpdateShortcut, SetupCopy);
            if (desktop) Shortcut(DesktopLink, AppExe);
            else File.Delete(DesktopLink);
            using (var run = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (autoStart) run.SetValue("DeskWidgets", "\"" + AppExe + "\"");
                else run.DeleteValue("DeskWidgets", false);
            }
            using (var entry = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                entry.SetValue("DisplayName", "DeskWidgets");
                entry.SetValue("DisplayIcon", AppExe);
                entry.SetValue("DisplayVersion", FileVersionInfo.GetVersionInfo(AppExe).ProductVersion ?? "");
                entry.SetValue("Publisher", "cankumrulu");
                entry.SetValue("InstallLocation", Target);
                entry.SetValue("UninstallString", "\"" + SetupCopy + "\" /kaldir");
                entry.SetValue("NoModify", 1);
                entry.SetValue("NoRepair", 1);
            }
        }

        private static void Uninstall()
        {
            if (MessageBox.Show(T("DeskWidgets kaldırılsın mı? Ayarların korunur.", "Remove DeskWidgets? Your settings are kept."),
                    "DeskWidgets", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            StopApp();
            foreach (var link in new[] { Programs("DeskWidgets"), UpdateShortcut, DesktopLink }) File.Delete(link);
            using (var run = Registry.CurrentUser.OpenSubKey(RunKey, true)) run?.DeleteValue("DeskWidgets", false);
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
            foreach (var file in new[] { AppExe, Stamp }) File.Delete(file);
            // Kurucu kendini silemez; çıktıktan sonra silinir. Klasör yalnızca boşsa kaldırılır.
            Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & del \"" + SetupCopy + "\" & del \"" +
                Path.Combine(Target, "*.LICENSE.txt") + "\" \"" + Path.Combine(Target, "LICENSE") + "\" & rmdir \"" + Target + "\"")
                { CreateNoWindow = true, UseShellExecute = false });
        }

        private static bool SignedByMicrosoft(string file)
        {
            var info = new TrustFile { Size = (uint)Marshal.SizeOf(typeof(TrustFile)), Path = file };
            var pointer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(TrustFile)));
            try
            {
                Marshal.StructureToPtr(info, pointer, false);
                // Arayüz yok, dosya imzası doğrulanır.
                var data = new TrustData { Size = (uint)Marshal.SizeOf(typeof(TrustData)), UiChoice = 2, UnionChoice = 1, File = pointer };
                var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
                if (WinVerifyTrust(IntPtr.Zero, ref action, ref data) != 0) return false;
                return X509Certificate.CreateFromSignedFile(file).Subject.Contains("O=Microsoft Corporation");
            }
            finally
            {
                Marshal.DestroyStructure(pointer, typeof(TrustFile));
                Marshal.FreeHGlobal(pointer);
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct TrustFile
        {
            public uint Size;
            [MarshalAs(UnmanagedType.LPWStr)] public string Path;
            public IntPtr Handle, KnownSubject;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TrustData
        {
            public uint Size;
            public IntPtr PolicyCallbackData, SipClientData;
            public uint UiChoice, RevocationChecks, UnionChoice;
            public IntPtr File;
            public uint StateAction;
            public IntPtr StateData, UrlReference;
            public uint ProviderFlags, UiContext;
            public IntPtr SignatureSettings;
        }

        [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
        private static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);
    }
}
