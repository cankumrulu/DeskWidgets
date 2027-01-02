using System.Text.Json;

namespace DeskWidgets.Core;

/// <summary>Masaüstündeki tek bir widget örneğinin kayıtlı durumu.</summary>
public sealed class WidgetConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Type { get; set; } = "";
    public double Left { get; set; }
    public double Top { get; set; }
    public double Opacity { get; set; } = 1.0;
    public bool Topmost { get; set; }
    /// <summary>Bu widget'ın boyutu: 0,85 küçük · 1 orta · 1,2 büyük; genel ölçekle çarpılır.</summary>
    public double Size { get; set; } = 1.0;

    /// <summary>Widget'a özel ayarlar (şehir, saniye gösterimi vb.).</summary>
    public Dictionary<string, string> Settings { get; set; } = new();
}

/// <summary>Bir düzendeki tek widget'ın yeri. İçerik (not, liste) düzene dahil değildir.</summary>
public sealed record ProfileItem(string Id, string Type, double Left, double Top, double Opacity, bool Topmost);

public sealed record ProfileLook(string Accent, string CardColor, string BarColor, int CardRadius, string FontName);

public sealed record DockItem(string Name, string Id)
{
    /// <summary>Kullanıcının verdiği ad olduğu gibi gösterilir; diğerleri sadeleştirilir.</summary>
    public bool Renamed { get; init; }

    /// <summary>Başlat panelindeki grup karosunun içindekiler; tek öğede null.</summary>
    public List<DockItem>? Children { get; init; }

    /// <summary>Grup karosunda ikonlar yerine gösterilecek simge.</summary>
    public string? Glyph { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public string Label => Renamed ? Name : AppNames.Clean(Name);
}

public sealed record Reminder(DateTime When, string Text);

/// <summary>Başlat panelinin görünümü.</summary>
public sealed class StartLook
{
    /// <summary>0 küçük, 1 orta, 2 büyük.</summary>
    public int Size { get; set; } = 1;
    public int Icons { get; set; } = 1;
    public bool Left { get; set; }
    /// <summary>Boş = koyu, "card" = temanın kart rengi, "accent" = vurgu tonu.</summary>
    public string Background { get; set; } = "";
    /// <summary>0 opak, 1 hafif saydam, 2 saydam.</summary>
    public int Glass { get; set; }
    public bool Frequent { get; set; } = true;
    public bool Recent { get; set; } = true;
    public bool Agenda { get; set; } = true;
    public bool Greeting { get; set; } = true;
    public bool Clock { get; set; } = true;
    public bool Calendar { get; set; } = true;
    public bool Media { get; set; } = true;
    public bool System { get; set; } = true;
    public bool Tools { get; set; } = true;
    /// <summary>Sabitlenen karolarda sütun sayısı; 0 genişliğe göre.</summary>
    public int Columns { get; set; }
    /// <summary>"Tümü" bölümü: 0 kategori, 1 liste, 2 gizli.</summary>
    public int AllView { get; set; }
    /// <summary>Ajanda boşken yaklaşan etkinlik ya da pil özeti gösterilir.</summary>
    public bool AgendaSummary { get; set; } = true;
    /// <summary>0 keskin, 1 yumuşak, 2 yuvarlak.</summary>
    public int Corners { get; set; } = 1;
    /// <summary>Alt şeritte gösterilen klasörler.</summary>
    public List<string> Folders { get; set; } = new() { "documents", "downloads", "pictures" };
}

public sealed class AppSettings
{
    public string Language { get; set; } = "tr";
    public bool LowMemoryUi { get; set; }
    /// <summary>Günde bir kez, kişisel içerik ve gizli adresler olmadan yerel ayar yedeği.</summary>
    public bool AutoSettingsBackup { get; set; } = true;
    public bool CommandKeepRecents { get; set; } = true;
    public List<CommandReference> CommandFavorites { get; set; } = new();
    public List<CommandReference> CommandRecents { get; set; } = new();
    public List<PersonalCommand> PersonalCommands { get; set; } = new();
    public List<WorkspaceProfile> Workspaces { get; set; } = new();
    public bool FirstRunDone { get; set; }

    /// <summary>İlk çalıştırma turu tamamlandı veya kapatıldı.</summary>
    public bool TourDone { get; set; }
    public bool TourPending { get; set; }

    /// <summary>Varsayılandan farklı kısayollar; boş değer kapalı demek (bkz. <see cref="Core.Shortcuts"/>).</summary>
    public Dictionary<string, string> Hotkeys { get; set; } = new();
    public bool Locked { get; set; }
    /// <summary>Widget yerleşiminin son uygulandığı ana ekran ölçüsü ("1536x864"); değişince yeniden dizilir.</summary>
    public string LayoutScreen { get; set; } = "";
    public string Accent { get; set; } = "#1DB954";
    public string CardColor { get; set; } = "#D91C1C22";
    public double Scale { get; set; } = 1.0;
    /// <summary>Widget kartlarının köşe yuvarlaklığı.</summary>
    public int CardRadius { get; set; } = 16;
    /// <summary>Widget ve üst çubuk yazı tipi; boş = Segoe.</summary>
    public string FontName { get; set; } = "";
    /// <summary>Üst çubuk ve Dock zemini: boş = kartla aynı, "accent" = vurgu rengi, aksi halde renk kodu.</summary>
    public string BarColor { get; set; } = "";
    /// <summary>Yüzey görünümü: "glass", "minimal", "dynamic" ya da ThemeService.Presets anahtarı.</summary>
    public string ThemeStyle { get; set; } = "glass";
    /// <summary>Cam tonu: boş = kart rengine göre, "dark", "light" ya da "clear". Kayıtlı renkleri değiştirmez.</summary>
    public string ThemeTone { get; set; } = "";
    /// <summary>Vurgu ve zemin rengi duvar kâğıdından alınır; kayıtlı renkler korunur.</summary>
    public bool WallpaperPalette { get; set; }
    public bool CursorLight { get; set; } = true;
    /// <summary>Cam yüzeylerin opaklığı (%); 0 ise temanın kendi değeri.</summary>
    public int GlassOpacity { get; set; }
    /// <summary>Camdaki ışığın gücü (%).</summary>
    public int GlassShine { get; set; } = 100;
    public bool HideOnFullscreen { get; set; }
    public bool CinemaHidIcons { get; set; }
    public bool TopBar { get; set; } = true;
    public bool Dock { get; set; } = true;
    public bool DockAutoHide { get; set; } = true;

    public int DockIconSize { get; set; } = 46;
    public double DockMagnification { get; set; } = .45;
    public bool DockShowRecent { get; set; }
    public int DockShowDelayMs { get; set; }
    public int DockHideDelayMs { get; set; }
    public int DockBottomGap { get; set; } = 6;
    public bool DockShowBackgroundApps { get; set; } = true;
    /// <summary>Boş değer ana ekranı izler; bağlı olmayan ekran geçici olarak ana ekrana düşer.</summary>
    public string DockMonitor { get; set; } = "";
    public string TopBarMonitor { get; set; } = "";

    /// <summary>Dock açıkken Windows görev çubuğunu tamamen gizle.</summary>
    public bool HideTaskbar { get; set; }

    /// <summary>Gizlemeden önceki görev çubuğu durumu; geri getirmek için saklanır.</summary>
    public int? TaskbarStateBeforeHide { get; set; }

    /// <summary>Dock'a sabitlenenler; null ise ilk açılışta varsayılanlar eklenir.</summary>
    public List<DockItem>? DockItems { get; set; }
    public bool ClipboardHistory { get; set; } = true;
    public DeskWidgets.Tools.ClipboardPreferences ClipboardOptions { get; set; } = new();

    /// <summary>Windows tuşu Windows menüsü yerine Başlat panelini açsın.</summary>
    public bool StartWinKey { get; set; }

    /// <summary>Başlat panelinde sabitlenenler; null ise Dock'takiler gösterilir.</summary>
    public List<DockItem>? StartPins { get; set; }
    public StartLook StartLook { get; set; } = new();
    /// <summary>Başlat'ta "Bu listeden kaldır" denen sık kullanılan ve son dosyalar.</summary>
    /// <summary>İndiricinin kayıt klasörü (boşsa İndirilenler) ve son seçilen biçim.</summary>
    public string? DownloadFolder { get; set; }
    /// <summary>Tarayıcıda video açıkken yüzen "İndir" düğmesi.</summary>
    public bool DownloadButton { get; set; } = true;
    public int DownloadFormat { get; set; } = 1;
    public bool DownloadSubtitles { get; set; }

    /// <summary>Uygulanan duvar kâğıdı, DeskWidgets'tan önceki ve galerideki dosyalar.</summary>
    public string? Wallpaper { get; set; }
    public string? OriginalWallpaper { get; set; }
    public List<string> Wallpapers { get; set; } = new();
    public bool WallpaperMuted { get; set; } = true;
    public bool WallpaperFit { get; set; }
    public bool WallpaperPauseCovered { get; set; } = true;
    public bool WallpaperPauseBattery { get; set; }

    public List<string>? StartHidden { get; set; }

    /// <summary>Raftaki dosya yolları. Dosyaların kendisi değil, yalnızca yolları tutulur.</summary>
    public List<string> Shelf { get; set; } = new();
    /// <summary>Resim dönüştürmede JPG (ve PDF) kalitesi.</summary>
    public int ConvertQuality { get; set; } = 90;

    /// <summary>Birleşik üst panelde son açık kalan sekme.</summary>
    public string IslandTab { get; set; } = "music";

    /// <summary>Programlar panelinde "arka plan" listesinden gizlenen programlar (exe yolu).</summary>
    public List<string> HiddenProcesses { get; set; } = new();
    /// <summary>Optimize'da işareti kaldırılan (kapatılmak istenmeyen) programların dosya adları.</summary>
    public List<string> KeptProcesses { get; set; } = new();
    /// <summary>Kullanıcının Optimize önerilerine kendi eklediği programların dosya adları.</summary>
    public List<string> SuggestedProcesses { get; set; } = new();
    /// <summary>Son optimizasyonda kapatılan programlar ve açılış kayıtları ("Geri al" için).</summary>
    public List<string> LastOptimized { get; set; } = new();
    public List<string> LastOptimizedStartup { get; set; } = new();
    /// <summary>Son 7 günün optimizasyonları (haftalık özet).</summary>
    public List<DeskWidgets.Tools.OptimizeRecord> OptimizeHistory { get; set; } = new();
    /// <summary>Bir program bu kadar GB'tan çok bellek tutunca sorulur; 0 kapalı.</summary>
    public int MemoryAlertGb { get; set; } = 2;
    public List<string> MemoryAlertIgnored { get; set; } = new();
    /// <summary>Uygulama başına günlük hedef: dosya adı → dakika.</summary>
    public Dictionary<string, int> ScreenGoals { get; set; } = new();
    public List<string> ScreenGoalsWarned { get; set; } = new();

    /// <summary>Explorer ve masaüstünde Space ile dosya önizleme.</summary>
    public bool SpacePreview { get; set; } = true;
    public bool ScreenTimeEnabled { get; set; } = true;
    /// <summary>Takvimlerin gizli ICS adresleri. Gizli bilgidir: günlüğe yazılmaz, hiçbir yere gönderilmez.</summary>
    public List<string> CalendarUrls { get; set; } = new();
    /// <summary>Tek adresli eski ayar; açılışta <see cref="CalendarUrls"/> içine taşınır.</summary>
    public string CalendarUrl { get; set; } = "";
    public bool CalendarAlerts { get; set; } = true;

    /// <summary>Claude kullanım göstergesi için kendi belirlediğin limitler (token). 0 = belirsiz; yalnızca süre ve miktar gösterilir.</summary>
    public long UsageSessionLimit { get; set; }
    public long UsageWeekLimit { get; set; }

    /// <summary>Claude ayarlarından elle girilen gerçek yüzdeler (otomatik veri yoksa kullanılır); süre dolunca düşer.</summary>
    public double ManualSessionPercent { get; set; }
    public DateTime ManualSessionResets { get; set; }
    public double ManualWeekPercent { get; set; }
    public DateTime ManualWeekResets { get; set; }

    /// <summary>Üst çubukta gizlenen öğeler (ör. "weather"). Araç düğmeleri denetim merkezinde de olduğu için varsayılan gizli.</summary>
    public List<string> HiddenBarItems { get; set; } = new() { "tools" };
    public List<string> BarPinned { get; set; } = new();
    public List<string> BarCustomHidden { get; set; } = new();
    public string BarProfile { get; set; } = "";
    public bool IslandActivities { get; set; } = true;
    public List<string> HiddenActivities { get; set; } = new();
    public int BarUsageMode { get; set; }
    public List<string> BarOrder { get; set; } = new();
    public bool BreakReminder { get; set; }
    public bool WaterReminder { get; set; }
    public bool PeripheralAlerts { get; set; } = true;
    public string PeripheralPin { get; set; } = "";
    public bool EarbudScan { get; set; }
    public Dictionary<string,string> PeripheralNames { get; set; } = new();
    public List<string> HiddenPeripherals { get; set; } = new();
    public Dictionary<string,int> PeripheralLow { get; set; } = new();
    /// <summary>Denetim merkezi kutularının sırası ve gizlenenler (sabit kimliklerle).</summary>
    public List<string> ControlOrder { get; set; } = new();
    public List<string> HiddenControls { get; set; } = new();
    /// <summary>Aramada sık ve yeni açılan uygulamalar öne alınır (yalnızca yerel sayaç).</summary>
    public bool LearnAppSearch { get; set; } = true;
    /// <summary>Müzik yokken orta kapsülde gösterilmeyecek kartlar: date, weather, event.</summary>
    public List<string> HiddenIdleCards { get; set; } = new();
    public bool BatteryWarning { get; set; } = true;
    public List<Reminder> Reminders { get; set; } = new();

    /// <summary>Adlandırılmış düzenler (ör. "Çalışma", "Oyun").</summary>
    public Dictionary<string, List<ProfileItem>> Profiles { get; set; } = new();
    /// <summary>Düzenle birlikte kaydedilen görünüm (aynı adla).</summary>
    public Dictionary<string, ProfileLook> ProfileLooks { get; set; } = new();
    public List<WidgetConfig> Widgets { get; set; } = new();

    /// <summary>Kaldırılan widget'lar: yeniden eklenince içerik ve konum geri gelir.</summary>
    public List<WidgetConfig> Removed { get; set; } = new();
}

/// <summary>Ayarları %AppData%\DeskWidgets\settings.json dosyasında tutar.</summary>
public static class SettingsStore
{
    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskWidgets");

    internal static bool RestoreFailed { get; private set; }

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static AppSettings Load()
        => LoadFrom(Folder);

    internal static AppSettings LoadFrom(string folder)
    {
        RestoreFailed = false;
        string path = Path.Combine(folder, "settings.json");
        AppSettings settings;
        try
        {
            settings = File.Exists(path)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options) ?? new AppSettings()
                : new AppSettings();
        }
        catch (Exception ex)
        {
            // Bozuk dosyayı yedekleyip temiz başla; kullanıcının ayarları kaybolmasın.
            Logger.Error("Ayarlar okunamadı, yedeklenip sıfırlanıyor", ex);
            try { File.Copy(path, path + ".bak-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff"), overwrite: false); } catch { /* yoksay */ }
            settings = new AppSettings();
        }
        settings.Language = Localization.Normalize(settings.Language);
        try { return SettingsBackup.ApplyPending(settings, folder); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            RestoreFailed = true;
            Logger.Error("Ayar geri yüklemesi uygulanamadı: " + ex.GetType().Name, null);
            return settings; // Geçerli mevcut ayarlar hiçbir zaman sıfırlanmaz.
        }
    }

    public static void Save(AppSettings settings)
        => SaveTo(settings, Folder);

    internal static void SaveTo(AppSettings settings, string folder)
    {
        try
        {
            try { SettingsBackup.EnsureAutomatic(settings, folder); }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or JsonException)
            { Logger.Error("Otomatik ayar yedeği oluşturulamadı: " + ex.GetType().Name, null); }
            SettingsBackup.AtomicWrite(Path.Combine(folder, "settings.json"), JsonSerializer.Serialize(settings, Options));
        }
        catch (Exception ex)
        {
            Logger.Error("Ayarlar kaydedilemedi", ex);
        }
    }
}
