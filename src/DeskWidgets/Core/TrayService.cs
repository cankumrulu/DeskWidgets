using System.Diagnostics;
using DeskWidgets.Tools;
using Forms = System.Windows.Forms;

namespace DeskWidgets.Core;

/// <summary>Görev çubuğundaki tepsi ikonu ve menüsü.</summary>
public sealed class TrayService : IDisposable
{
    private readonly Forms.NotifyIcon _icon;

    public TrayService(WidgetManager manager, Action exit, Action showCommands)
    {
        var menu = new Forms.ContextMenuStrip();

        var command = menu.Items.Add(L.T("Komut kutusu"), null, (_, _) => showCommands());
        var tools = new Forms.ToolStripMenuItem(L.T("Ekran araçları"));
        var capture = tools.DropDownItems.Add(L.T("Ekran görüntüsü"), null, (_, _) => _ = ScreenTools.CaptureAsync());
        var ocr = tools.DropDownItems.Add(L.T("Yazı oku"), null, (_, _) => _ = ScreenTools.ReadTextAsync());
        tools.DropDownItems.Add(L.T("Renk seç"), null, (_, _) => _ = ScreenTools.PickColorAsync());
        tools.DropDownItems.Add(L.T("Ekran parçasını iğnele"), null, (_, _) => _ = ScreenTools.PinAsync());
        menu.Items.Add(tools);
        menu.Items.Add(L.T("İndirici…"), null, (_, _) => DownloadWindow.Open(manager));
        menu.Items.Add(L.T("Duvar kâğıdı…"), null, (_, _) => WallpaperWindow.Open(manager));
        menu.Items.Add(L.T("Widget paneli…"), null, (_, _) => PanelWindow.Open(manager));
        menu.Items.Add(L.T("Çalışma alanları…"), null, (_, _) => WorkspaceWindow.Open(manager));

        var hide = menu.Items.Add(L.T("Gizle / göster"), null, (_, _) => manager.SetHidden(!manager.Hidden));

        var profiles = new Forms.ToolStripMenuItem(L.T("Düzenler"));
        menu.Items.Add(profiles);

        var add = new Forms.ToolStripMenuItem(L.T("Widget ekle"));
        foreach (var descriptor in WidgetRegistry.All)
        {
            var type = descriptor.Type;
            add.DropDownItems.Add(descriptor.DisplayName, null, (_, _) => manager.Add(type));
        }
        menu.Items.Add(add);
        menu.Items.Add(new Forms.ToolStripSeparator());

        var lockItem = new Forms.ToolStripMenuItem(L.T("Konumları kilitle"))
        {
            CheckOnClick = true,
            Checked = manager.Settings.Locked,
        };
        lockItem.CheckedChanged += (_, _) => manager.SetLocked(lockItem.Checked);
        menu.Items.Add(lockItem);

        var topBar = new Forms.ToolStripMenuItem(L.T("Üst çubuk"));
        topBar.Click += (_, _) => manager.SetTopBar(!manager.Settings.TopBar);
        menu.Items.Add(topBar);

        var dock = new Forms.ToolStripMenuItem(L.T("Dock"));
        dock.Click += (_, _) => manager.SetDock(!manager.Settings.Dock);
        menu.Items.Add(dock);

        var taskbar = new Forms.ToolStripMenuItem(L.T("Görev çubuğunu gizle"));
        taskbar.Click += (_, _) => manager.SetHideTaskbar(!manager.Settings.HideTaskbar);
        menu.Items.Add(taskbar);

        var grab = new Forms.ToolStripMenuItem(L.T("Tarayıcıda \"İndir\" düğmesi")) { CheckOnClick = true, Checked = manager.Settings.DownloadButton };
        grab.Click += (_, _) =>
        {
            manager.Settings.DownloadButton = grab.Checked;
            manager.Save();
        };
        var preview = new Forms.ToolStripMenuItem(L.T("Space ile önizleme")) { CheckOnClick = true, Checked = manager.Settings.SpacePreview };
        preview.CheckedChanged += (_, _) =>
        {
            manager.Settings.SpacePreview = preview.Checked;
            manager.Save();
        };
        menu.Items.Add(preview);
        menu.Items.Add(grab);

        var screenTime = new Forms.ToolStripMenuItem(L.T("Ekran süresini kaydet")) { CheckOnClick = true, Checked = manager.Settings.ScreenTimeEnabled };
        screenTime.CheckedChanged += (_, _) =>
        {
            manager.Settings.ScreenTimeEnabled = screenTime.Checked;
            manager.Save();
        };
        menu.Items.Add(screenTime);

        var calendarAlerts = new Forms.ToolStripMenuItem(L.T("Takvim bildirimleri")) { CheckOnClick = true, Checked = manager.Settings.CalendarAlerts };
        calendarAlerts.CheckedChanged += (_, _) =>
        {
            manager.Settings.CalendarAlerts = calendarAlerts.Checked;
            manager.Save();
        };
        menu.Items.Add(calendarAlerts);

        var start = menu.Items.Add(L.T("Başlat paneli"), null, (_, _) => StartPanel.Toggle());
        menu.Items.Add(L.T("Üst panel"), null, (_, _) => IslandWindow.Toggle());
        menu.Items.Add(L.T("Hoş geldin turu"), null, (_, _) => OnboardingService.Start());
        menu.Items.Add(L.T("Raf"), null, (_, _) => ShelfWindow.Toggle(manager));
        menu.Items.Add(L.T("Ekran süresi"), null, (_, _) => { ProcessView.OpenOnScreenTime = true; IslandWindow.Toggle("processes"); });
        menu.Items.Add(L.T("Ekran görüntüleri"), null, (_, _) => ScreenPanel.Toggle(manager));

        var startup = new Forms.ToolStripMenuItem(L.T("Windows ile başlat"))
        {
            CheckOnClick = true,
            Checked = StartupHelper.IsEnabled,
        };
        startup.CheckedChanged += (_, _) => StartupHelper.SetEnabled(startup.Checked);
        menu.Items.Add(startup);

        menu.Items.Add(L.T("Ayarlar klasörünü aç"), null, (_, _) =>
        {
            Directory.CreateDirectory(SettingsStore.Folder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{SettingsStore.Folder}\"") { UseShellExecute = true });
        });

        // Panelden yapılan değişiklikler menüye de yansısın.
        menu.Opening += (_, _) =>
        {
            command.Text = L.T("Komut kutusu") + Shortcuts.Suffix(Shortcuts.Command);
            capture.Text = L.T("Ekran görüntüsü") + Shortcuts.Suffix(Shortcuts.Capture);
            ocr.Text = L.T("Yazı oku") + Shortcuts.Suffix(Shortcuts.Ocr);
            hide.Text = L.T("Gizle / göster") + Shortcuts.Suffix(Shortcuts.Hide);
            start.Text = L.T("Başlat paneli") + Shortcuts.Suffix(Shortcuts.Start);
            lockItem.Checked = manager.Settings.Locked;
            topBar.Checked = manager.Settings.TopBar;
            dock.Checked = manager.Settings.Dock;
            taskbar.Checked = manager.Settings.HideTaskbar;
            // Aynı ayarlar widget panelinden de değiştirilebiliyor.
            preview.Checked = manager.Settings.SpacePreview;
            grab.Checked = manager.Settings.DownloadButton;
            screenTime.Checked = manager.Settings.ScreenTimeEnabled;
            calendarAlerts.Checked = manager.Settings.CalendarAlerts;
            startup.Checked = StartupHelper.IsEnabled;

            profiles.DropDownItems.Clear();
            foreach (var name in manager.Settings.Profiles.Keys)
                profiles.DropDownItems.Add(name, null, (_, _) => manager.ApplyProfile(name));
            profiles.Visible = manager.Settings.Profiles.Count > 0;
        };

        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(L.T("Çıkış"), null, (_, _) => exit());

        _icon = new Forms.NotifyIcon
        {
            Icon = LoadIcon(),
            Text = L.T("DeskWidgets"),
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.DoubleClick += (_, _) => PanelWindow.Open(manager);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }

    private static System.Drawing.Icon LoadIcon()
    {
        using var stream = typeof(TrayService).Assembly.GetManifestResourceStream("DeskWidgets.ico");
        return stream is null ? System.Drawing.SystemIcons.Application : new System.Drawing.Icon(stream, new System.Drawing.Size(32, 32));
    }
}
