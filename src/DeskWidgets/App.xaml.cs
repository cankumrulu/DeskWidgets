using System.Windows;
using DeskWidgets.Core;
using DeskWidgets.Docking;
using DeskWidgets.Tools;

namespace DeskWidgets;

public partial class App : Application
{
    private Mutex? _mutex;
    private bool _ownsMutex;
    private WidgetManager? _manager;
    private TrayService? _tray;
    private AssistantService? _assistant;
    private TopBarWindow? _topBar;
    private DockWindow? _dock;
    private ClipboardHistoryService? _clipboard;
    private SpacePreviewService? _spacePreview;
    private DownloadButton? _downloadButton;
    private WinKeyService? _winKey;
    private TaskbarHider? _taskbar;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Tek örnek: uygulama zaten açıksa ikinci kopya sessizce kapanır.
        _mutex = new Mutex(true, "DeskWidgets.SingleInstance", out _ownsMutex);
        if (!_ownsMutex)
        {
            Shutdown();
            return;
        }

        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            Logger.Error("Beklenmeyen hata", args.Exception);
            args.Handled = true;
        };

        _manager = new WidgetManager();
        Core.Localization.Use(_manager.Settings.Language);
        // Apply before creating WPF windows. No system-wide graphics changes.
        if (e.Args is ["--low-memory-ui"] or ["--resume-awake", "--low-memory-ui"])
            _manager.Settings.LowMemoryUi=true;
        if (_manager.Settings.LowMemoryUi)
            System.Windows.Media.RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
        _clipboard = new ClipboardHistoryService(_manager.Settings, _manager.Save);
        _manager.ClipboardHistory = _clipboard;
        Shortcuts.Use(_manager.Settings, _manager.Save);
        bool startTour = OnboardingState.ShouldAutoStart(_manager.Settings);
        if (startTour) _manager.Settings.TourPending = true;
        _manager.RestoreAll();
        _manager.WatchScreen();
        LiveTimers.Restore(_manager.Settings.Reminders, DateTime.Now);
        if (StartupHelper.OtherCopy() is { } other)
            Dispatcher.InvokeAsync(() => ToastWindow.Show(L.T("Açılışta başka bir kopya çalışacak"),
                L.F($"Windows açılışı şu konumdaki kopyayı başlatıyor: {Path.GetDirectoryName(other)}. Bunu kullanmak istiyorsan Genel sekmesinde \"Windows ile başlat\" seçeneğini kapatıp aç."), sticky: true));
        if (SettingsStore.RestoreFailed)
            Dispatcher.InvokeAsync(() => ToastWindow.Show(L.T("Ayarlar geri yüklenemedi"),
                L.T("Mevcut ayarların korundu. Genel → Yedekleme ve geri yükleme bölümünden dosyayı kontrol edebilirsin."), sticky: true));
        _manager.Exit = ExitApp;
        _manager.Restart = () => { _restart = true; ExitApp(); };
        _taskbar = new TaskbarHider(_manager.Settings, _manager.Save);
        // Ne şekilde kapanırsa kapansın görev çubuğu geri gelsin.
        AppDomain.CurrentDomain.ProcessExit += (_, _) => _taskbar.Restore();
        AppDomain.CurrentDomain.UnhandledException += (_, _) => _taskbar.Restore();
        SessionEnding += (_, _) => _taskbar.Restore();
        _assistant = new AssistantService(_manager);
        if (e.Args is ["--resume-awake"] or ["--resume-awake", "--low-memory-ui"]) _assistant.SetKeepAwake(true);
        var commands = new CommandEngine(_manager, _assistant);
        OnboardingService.Configure(_manager, commands);
        void ShowCommands()
        {
            if (!OnboardingService.TryShortcut(OnboardingStage.Command)) CommandWindow.Toggle(commands);
        }

        _tray = new TrayService(_manager, ExitApp, ShowCommands);
        Shortcuts.Bind(Shortcuts.Hide, () => _manager.SetHidden(!_manager.Hidden));
        Shortcuts.Bind(Shortcuts.Command, ShowCommands);
        Shortcuts.Bind(Shortcuts.Focus, FocusMode.Toggle);
        Shortcuts.Bind(Shortcuts.Cinema, () => _manager.SetCinema(!_manager.Cinema));
        Shortcuts.Bind(Shortcuts.Capture, () => _ = ScreenTools.CaptureAsync());
        Shortcuts.Bind(Shortcuts.Ocr, () => _ = ScreenTools.ReadTextAsync());
        Shortcuts.Bind(Shortcuts.Pin, WindowPinner.ToggleForeground);
        foreach (var (id, place) in new[] { (Shortcuts.Left, WindowPlace.LeftHalf), (Shortcuts.Right, WindowPlace.RightHalf),
            (Shortcuts.Center, WindowPlace.Center), (Shortcuts.TopLeft, WindowPlace.TopLeft), (Shortcuts.TopRight, WindowPlace.TopRight),
            (Shortcuts.BottomLeft, WindowPlace.BottomLeft), (Shortcuts.BottomRight, WindowPlace.BottomRight) })
            Shortcuts.Bind(id, () => WindowArranger.OnForeground(window => WindowArranger.Place(window, place)));
        Shortcuts.Bind(Shortcuts.Max, () => WindowArranger.OnForeground(WindowArranger.Maximize));
        Shortcuts.Bind(Shortcuts.NextScreen, () => WindowArranger.OnForeground(WindowArranger.NextMonitor));
        void SyncTopBar()
        {
            if (_manager.Settings.TopBar && _topBar is null)
            {
                _topBar = new TopBarWindow(_manager, _assistant, ShowCommands);
                _topBar.Placed += _manager.KeepBelow;
                _topBar.Show();
            }
            else if (!_manager.Settings.TopBar && _topBar is not null)
            {
                _topBar.Close();
                _topBar = null;
            }
        }
        _manager.Changed += SyncTopBar;
        SyncTopBar();
        void SyncDock()
        {
            if (_manager.Settings.Dock && _dock is null)
            {
                _dock = new DockWindow(_manager);
                _dock.Show();
            }
            else if (!_manager.Settings.Dock && _dock is not null)
            {
                _dock.Close();
                _dock = null;
            }
        }
        _manager.Changed += SyncDock;
        SyncDock();
        void SyncTaskbar() => _taskbar.Apply(_manager.Settings.Dock && _manager.Settings.HideTaskbar);
        _manager.Changed += SyncTaskbar;
        SyncTaskbar();

        Shortcuts.Bind(Shortcuts.Clipboard, () =>
        {
            if (!OnboardingService.TryShortcut(OnboardingStage.Clipboard)) ClipboardPicker.Toggle(_clipboard);
        });
        Shortcuts.Bind(Shortcuts.Shelf, () =>
        {
            if (!OnboardingService.TryShortcut(OnboardingStage.Shelf)) ShelfWindow.Toggle(_manager);
        });
        IslandWindow.Configure(_manager, _assistant, _clipboard);
        Shortcuts.Bind(Shortcuts.Panel, () =>
        {
            if (!OnboardingService.TryShortcut(OnboardingStage.Island)) IslandWindow.Toggle();
        });
        StartPanel.Configure(_manager, commands);
        Shortcuts.Bind(Shortcuts.Start, StartPanel.Toggle);
        Shortcuts.Bind(Shortcuts.Phone, PhoneShare.Choose);
        Shortcuts.Apply();
        _winKey = new WinKeyService(() => _manager.Settings.StartWinKey, StartPanel.Toggle);
        _manager.Changed += _winKey.Sync;
        _spacePreview = new SpacePreviewService(() => _manager.Settings.SpacePreview, PreviewWindow.Open);
        if (startTour) Dispatcher.InvokeAsync(OnboardingService.Start, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        UsageService.Configure(_manager);
        ScreenTime.Shared.Counted += exe =>
        {
            var settings = _manager.Settings;
            var now = DateTime.Now;
            if (ScreenGoals.Crossed(settings.ScreenGoals, settings.ScreenGoalsWarned, ScreenTime.Shared.Day(now), now, exe) is not { } seconds) return;
            _manager.Save();
            ToastWindow.Show(L.T("Günlük hedef aşıldı"), L.F($"Bugün {ProcessView.AppName(exe)} ile {ScreenTime.Format(seconds)} geçirdin (hedef {ScreenTime.Format(ScreenGoals.Minutes(settings.ScreenGoals, exe) * 60)})."), sticky: true);
        };
        ScreenTime.Shared.Start(() => _manager.Settings.ScreenTimeEnabled);
        CalendarFeed.Configure(_manager);
        BrowserBridge.Listen(OnBrowserRequest);
        PhoneShare.Listen();
        _downloadButton = new DownloadButton(_manager);
        Wallpaper.Resume(_manager);
        DesktopKeeper.Start();
        _manager.RestoreIcons(); // Önceki oturum sinemada kapandıysa.
        DesktopKeeper.OnEmptyDoubleClick(() => _manager.SetCinema(!_manager.Cinema));
        AppDomain.CurrentDomain.ProcessExit += (_, _) => _manager.RestoreIcons();
        SessionEnding += (_, _) => _manager.RestoreIcons();
        DeskWidgets.Tools.MemoryAlerts.Start(_manager);
        _ = FileIndex.Preload();
        _ = WarmUpAsync(); // Komut kutusu ve Başlat paneli ilk açılışta beklemesin.
    }

    /// <summary>Tarayıcı eklentisinden gelen indirme: pencere açılır ve indirme başlar.</summary>
    private Task<string> OnBrowserRequest(BrowserRequest request)
    {
        var manager = _manager!;
        if (!Downloader.ToolsReady)
        {
            DownloadWindow.Open(manager, request.Url);
            return Task.FromResult(BrowserBridge.Reply(false, "Önce DeskWidgets İndirici'de araçları kur."));
        }
        var folder = manager.Settings.DownloadFolder is { Length: > 0 } chosen ? chosen
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        DownloadWindow.Open(manager, request.Url);
        var job = new DownloadJob
        {
            Url = request.Url, Format = request.Format, Folder = folder, Title = request.Title ?? request.Url,
            Referer = request.Referer, UserAgent = request.UserAgent, Name = request.Title, Subtitles = request.Subtitles,
        };
        if (Downloader.FindActive(job) is not null)
        {
            job.Cancel.Dispose();
            return Task.FromResult(BrowserBridge.Reply(true, "Bu indirme zaten devam ediyor. İndirici penceresinden takip edebilirsin."));
        }
        _ = Downloader.StartAsync(job);
        return Task.FromResult(BrowserBridge.Reply(true, "İndirme başladı."));
    }

    /// <summary>Uygulama listesini ve ikonlarını arka planda önceden okur.</summary>
    private static async Task WarmUpAsync()
    {
        var apps = await AppIndex.GetAsync();
        ShellIcon.LoadInBackground(apps.Select(a => $"shell:AppsFolder\\{a.Id}").ToList(), (_, _) => { }, warmOnly: true);
    }

    private bool _restart;
    private bool _exiting;

    private async void ExitApp()
    {
        if (_exiting) return;
        _exiting = true;
        if (_manager is not null) await _manager.Workspaces.CancelAndWaitAsync();
        await ShelfTransferSession.CancelAllAsync();
        OnboardingService.Shutdown();
        _topBar?.Close(); // Ayrılan ekran alanı geri verilsin.
        _topBar = null;
        _manager?.Save();
        _manager?.CloseAll();
        _tray?.Dispose();
        _tray = null;
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        OnboardingService.Shutdown();
        _taskbar?.Restore();
        _tray?.Dispose();
        Shortcuts.Shutdown();
        _assistant?.Dispose();
        _clipboard?.Dispose();
        _spacePreview?.Dispose();
        _winKey?.Dispose();
        _downloadButton?.Dispose();
        Wallpaper.Stop();
        Downloader.CancelAll();
        VideoConverter.Cancel();
        ScreenTime.Shared.Stop();
        if (_ownsMutex) _mutex?.ReleaseMutex();
        _mutex?.Dispose();
        // Yeni kopya, tek örnek kilidi bırakıldıktan sonra açılır.
        if (_restart && Environment.ProcessPath is { } exe)
        {
            try { System.Diagnostics.Process.Start(exe); }
            catch (System.ComponentModel.Win32Exception ex) { Logger.Error("Yeniden başlatılamadı", ex); }
        }
        base.OnExit(e);
    }
}
