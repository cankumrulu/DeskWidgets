using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Management;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using System.Windows.Forms;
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
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\DeskWidgets";

        private static readonly string Target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "DeskWidgets");
        private static readonly string AppExe = Path.Combine(Target, "DeskWidgets.exe");
        private static readonly string SetupCopy = Path.Combine(Target, "DeskWidgets-Setup.exe");
        private static readonly string Stamp = Path.Combine(Target, "paket.sha256");

        private static string T(string tr, string en) => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr" ? tr : en;
        private static string Programs(string name) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), name + ".lnk");
        private static string UpdateShortcut => Programs(T("DeskWidgets Güncelle", "Update DeskWidgets"));

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            if (args.Contains("/kaldir")) { Uninstall(); return; }
            int at = Array.IndexOf(args, "/paket");
            Application.Run(new SetupWindow(at >= 0 && at + 1 < args.Length ? args[at + 1] : null));
        }

        private sealed class SetupWindow : Form
        {
            private readonly Label _status = new Label { Left = 20, Top = 20, Width = 380, Height = 40 };
            private readonly ProgressBar _bar = new ProgressBar { Left = 20, Top = 68, Width = 380, Height = 16 };
            private readonly Button _close = new Button { Left = 300, Top = 100, Width = 100, Height = 28, Visible = false };
            private bool _busy = true;

            internal SetupWindow(string localPackage)
            {
                Text = "DeskWidgets";
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                Font = new Font("Segoe UI", 9.5f);
                ClientSize = new Size(420, 144);
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false;
                StartPosition = FormStartPosition.CenterScreen;
                _close.Text = T("Kapat", "Close");
                _close.Click += (s, e) => Close();
                Controls.AddRange(new Control[] { _status, _bar, _close });
                // Dosyalar yazılırken pencere kapanmasın.
                FormClosing += (s, e) => e.Cancel = _busy;
                Shown += async (s, e) =>
                {
                    try
                    {
                        await Install(localPackage);
                        Done(T("DeskWidgets kuruldu ve açıldı.", "DeskWidgets is installed and running."));
                    }
                    catch (Exception ex)
                    {
                        Done(T("Kurulamadı: ", "Setup failed: ") + ex.Message);
                        Height += 60;
                        _status.Height = 100;
                        _bar.Top = 128;
                        _close.Top = 160;
                    }
                };
            }

            private void Done(string message)
            {
                _busy = false;
                _status.Text = message;
                _bar.Style = ProgressBarStyle.Blocks;
                _close.Visible = true;
            }

            private void Say(string message)
            {
                _status.Text = message;
                _bar.Style = ProgressBarStyle.Marquee;
            }

            private async Task Download(string url, string file)
            {
                using (var client = new WebClient())
                {
                    client.Headers.Add("User-Agent", "DeskWidgets-Setup");
                    client.DownloadProgressChanged += (s, e) =>
                    {
                        if (e.TotalBytesToReceive <= 0) return;
                        _bar.Style = ProgressBarStyle.Blocks;
                        _bar.Value = e.ProgressPercentage;
                    };
                    await client.DownloadFileTaskAsync(new Uri(url), file);
                }
            }

            private async Task Install(string localPackage)
            {
                var work = Path.Combine(Path.GetTempPath(), "DeskWidgets-Setup-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(work);
                try
                {
                    await EnsureRuntime(work);

                    string zip = localPackage, hash;
                    if (zip == null)
                    {
                        Say(T("Son sürüm kontrol ediliyor…", "Checking the latest version…"));
                        var sums = Path.Combine(work, "SHA256SUMS.txt");
                        await Download(Release + "SHA256SUMS.txt", sums);
                        hash = File.ReadAllLines(sums).Select(l => l.Split(new[] { ' ', '*' }, StringSplitOptions.RemoveEmptyEntries))
                            .Where(p => p.Length == 2 && p[1] == Package).Select(p => p[0].ToLowerInvariant()).FirstOrDefault()
                            ?? throw new InvalidDataException(T("Sürümde kurulum paketi yok.", "The release has no setup package."));
                        // Aynı sürüm kuruluysa yeniden indirme.
                        if (!File.Exists(AppExe) || !File.Exists(Stamp) || File.ReadAllText(Stamp) != hash)
                        {
                            zip = Path.Combine(work, Package);
                            Say(T("DeskWidgets indiriliyor…", "Downloading DeskWidgets…"));
                            await Download(Release + Package, zip);
                            if (Hash(zip) != hash)
                                throw new InvalidDataException(T("İndirilen paket doğrulanamadı.", "The downloaded package failed verification."));
                        }
                    }
                    else hash = Hash(zip);

                    Say(T("Kuruluyor…", "Installing…"));
                    if (zip != null) await Task.Run(() => Unpack(zip, hash, work));
                    Register();
                    Process.Start(new ProcessStartInfo(AppExe) { WorkingDirectory = Target, UseShellExecute = true });
                }
                finally
                {
                    try { Directory.Delete(work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            }

            private async Task EnsureRuntime(string work)
            {
                if (HasRuntime()) return;
                var setup = Path.Combine(work, "windowsdesktop-runtime.exe");
                Say(T(".NET 8 indiriliyor (Microsoft)…", "Downloading .NET 8 (Microsoft)…"));
                await Download(RuntimeUrl, setup);
                if (!SignedByMicrosoft(setup))
                    throw new InvalidDataException(T("İndirilen .NET kurucusunun imzası doğrulanamadı.", "The .NET installer signature could not be verified."));
                Say(T(".NET 8 kuruluyor. Windows izin isterse onayla.", "Installing .NET 8. Approve the Windows prompt if asked."));
                await Task.Run(() =>
                {
                    using (var process = Process.Start(new ProcessStartInfo(setup, "/install /quiet /norestart") { UseShellExecute = true, Verb = "runas" }))
                        process.WaitForExit();
                });
                if (!HasRuntime()) throw new InvalidOperationException(T(".NET 8 kurulamadı.", ".NET 8 could not be installed."));
            }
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

        private static void Register()
        {
            if (!string.Equals(Application.ExecutablePath, SetupCopy, StringComparison.OrdinalIgnoreCase))
                File.Copy(Application.ExecutablePath, SetupCopy, true);
            Shortcut(Programs("DeskWidgets"), AppExe);
            Shortcut(UpdateShortcut, SetupCopy);
            // "Windows ile başlat" açıksa kurulu kopyayı göstersin.
            using (var run = Registry.CurrentUser.OpenSubKey(RunKey, true))
                if (run?.GetValue("DeskWidgets") != null) run.SetValue("DeskWidgets", "\"" + AppExe + "\"");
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
                    "DeskWidgets", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            StopApp();
            foreach (var link in new[] { Programs("DeskWidgets"), UpdateShortcut }) File.Delete(link);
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
