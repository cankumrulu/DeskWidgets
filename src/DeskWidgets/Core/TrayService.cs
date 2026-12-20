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

        menu.Items.Add("Komut kutusu  (Ctrl+Alt+K)", null, (_, _) => showCommands());
        var tools = new Forms.ToolStripMenuItem("Ekran araçları");
        tools.DropDownItems.Add("Ekran görüntüsü  (Ctrl+Alt+X)", null, (_, _) => _ = ScreenTools.CaptureAsync());
        tools.DropDownItems.Add("Yazı oku  (Ctrl+Alt+O)", null, (_, _) => _ = ScreenTools.ReadTextAsync());
        tools.DropDownItems.Add("Renk seç", null, (_, _) => _ = ScreenTools.PickColorAsync());
        tools.DropDownItems.Add("Ekran parçasını iğnele", null, (_, _) => _ = ScreenTools.PinAsync());
        menu.Items.Add(tools);
        menu.Items.Add("İndirici…", null, (_, _) => DownloadWindow.Open(manager));
        menu.Items.Add("Duvar kâğıdı…", null, (_, _) => WallpaperWindow.Open(manager));
        menu.Items.Add("Widget paneli…", null, (_, _) => PanelWindow.Open(manager));

        menu.Items.Add("Gizle / göster  (Ctrl+Alt+W)", null, (_, _) => manager.SetHidden(!manager.Hidden));

        var profiles = new Forms.ToolStripMenuItem("Düzenler");
        menu.Items.Add(profiles);

        var add = new Forms.ToolStripMenuItem("Widget ekle");
        foreach (var descriptor in WidgetRegistry.All)
        {
            var type = descriptor.Type;
            add.DropDownItems.Add(descriptor.DisplayName, null, (_, _) => manager.Add(type));
        }
        menu.Items.Add(add);
        menu.Items.Add(new Forms.ToolStripSeparator());

        var lockItem = new Forms.ToolStripMenuItem("Konumları kilitle")
        {
            CheckOnClick = true,
            Checked = manager.Settings.Locked,
        };
        lockItem.CheckedChanged += (_, _) => manager.SetLocked(lockItem.Checked);
        menu.Items.Add(lockItem);

        var topBar = new Forms.ToolStripMenuItem("Üst çubuk");
        topBar.Click += (_, _) => manager.SetTopBar(!manager.Settings.TopBar);
        menu.Items.Add(topBar);

        var dock = new Forms.ToolStripMenuItem("Dock");
        dock.Click += (_, _) => manager.SetDock(!manager.Settings.Dock);
        menu.Items.Add(dock);

        var taskbar = new Forms.ToolStripMenuItem("Görev çubuğunu gizle");
        taskbar.Click += (_, _) => manager.SetHideTaskbar(!manager.Settings.HideTaskbar);
        menu.Items.Add(taskbar);

        var grab = new Forms.ToolStripMenuItem("Tarayıcıda \"İndir\" düğmesi") { CheckOnClick = true, Checked = manager.Settings.DownloadButton };
        grab.Click += (_, _) =>
        {
            manager.Settings.DownloadButton = grab.Checked;
            manager.Save();
        };
        var preview = new Forms.ToolStripMenuItem("Space ile önizleme") { CheckOnClick = true, Checked = manager.Settings.SpacePreview };
        preview.CheckedChanged += (_, _) =>
        {
            manager.Settings.SpacePreview = preview.Checked;
            manager.Save();
        };
        menu.Items.Add(preview);
        menu.Items.Add(grab);

        var screenTime = new Forms.ToolStripMenuItem("Ekran süresini kaydet") { CheckOnClick = true, Checked = manager.Settings.ScreenTimeEnabled };
        screenTime.CheckedChanged += (_, _) =>
        {
            manager.Settings.ScreenTimeEnabled = screenTime.Checked;
            manager.Save();
        };
        menu.Items.Add(screenTime);

        var calendarAlerts = new Forms.ToolStripMenuItem("Takvim bildirimleri") { CheckOnClick = true, Checked = manager.Settings.CalendarAlerts };
        calendarAlerts.CheckedChanged += (_, _) =>
        {
            manager.Settings.CalendarAlerts = calendarAlerts.Checked;
            manager.Save();
        };
        menu.Items.Add(calendarAlerts);

        menu.Items.Add("Başlat paneli  (Ctrl+Alt+B)", null, (_, _) => StartPanel.Toggle());
        menu.Items.Add("Üst panel", null, (_, _) => IslandWindow.Toggle());
        menu.Items.Add("Hoş geldin turu", null, (_, _) => WelcomeWindow.Open());
        menu.Items.Add("Raf", null, (_, _) => ShelfWindow.Toggle(manager));
        menu.Items.Add("Ekran süresi", null, (_, _) => { ProcessView.OpenOnScreenTime = true; IslandWindow.Toggle("processes"); });
        menu.Items.Add("Ekran görüntüleri", null, (_, _) => ScreenPanel.Toggle(manager));

        var startup = new Forms.ToolStripMenuItem("Windows ile başlat")
        {
            CheckOnClick = true,
            Checked = StartupHelper.IsEnabled,
        };
        startup.CheckedChanged += (_, _) => StartupHelper.SetEnabled(startup.Checked);
        menu.Items.Add(startup);

        menu.Items.Add("Ayarlar klasörünü aç", null, (_, _) =>
        {
            Directory.CreateDirectory(SettingsStore.Folder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{SettingsStore.Folder}\"") { UseShellExecute = true });
        });

        // Panelden yapılan değişiklikler menüye de yansısın.
        menu.Opening += (_, _) =>
        {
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
        menu.Items.Add("Çıkış", null, (_, _) => exit());

        _icon = new Forms.NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "DeskWidgets",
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
