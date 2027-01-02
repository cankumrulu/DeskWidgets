namespace DeskWidgets.Core;

internal enum OnboardingStage
{
    Welcome, Bar, Dock, Start, Widgets, Island, Calendar, Programs, Command, Clipboard, Shelf, Files, Phone,
    Download, Wallpaper, Screen, Focus, Appearance, Tray, Complete
}

internal sealed record OnboardingTarget(string Key, string LabelText)
{
    public string Label => L.T(LabelText);
}

internal sealed record OnboardingStep(OnboardingStage Stage, string Icon, string TitleText, string DescriptionText,
    string? Shortcut = null, OnboardingTarget[]? Targets = null)
{
    public string Title => L.T(TitleText);
    public string Description => L.T(DescriptionText);
    internal static readonly IReadOnlyList<OnboardingStep> All = Array.AsReadOnly(new OnboardingStep[]
    {
        new(OnboardingStage.Welcome, "\uE80F", "DeskWidgets’a hoş geldin",
            "Üst çubuğu, Dock’u ve masaüstü araçlarını birkaç kısa denemeyle keşfet."),
        new(OnboardingStage.Bar, "\uE700", "Masaüstüne bir bakış",
            "Saat, hava, sistem kaynakları, müzik ve kotaların üst çubukta. Alan daralınca diğer öğeler ⋯ menüsüne geçer. Claude/Codex'e tıkla: bağlantı durumu, yenilenme zamanı ve son başarılı güncelleme burada. Kablosuz fare ve kulaklık pili Denetim Merkezi’nde.",
            Targets: new[] { new OnboardingTarget("bar:clock", "Saat ve takvim"), new("bar:weather", "Hava durumu"),
                new("bar:load", "CPU ve RAM"), new("bar:screen", "Ekran süresi"), new("bar:media", "Müzik kontrolleri"),
                new("bar:claude", "Claude Code kotası"), new("bar:codex", "Codex kotası") }),
        new(OnboardingStage.Dock, "\uE737", "Uygulamalar elinin altında",
            "Tıkla ve aç. Sağ tıkla ve sabitle. Sürükleyerek sırala. Açık uygulamada bekle ve önizlemeyi gör. Sağ tık → Dock ayarları: büyüme, gecikmeler, alt boşluk ve arka plan simgeleri. Ekranı Genel ayarlardan seçebilirsin.",
            Targets: new[] { new OnboardingTarget("dock", "Dock · önizleme için bir simgenin üzerinde bekle") }),
        new(OnboardingStage.Start, "\uE8A9", "Başlat paneli",
            "Uygulama, dosya ve Windows ayarı ara; sık kullandıklarını sabitle, karoyu karonun ortasına sürükleyip grup yap. Ajanda, müzik ve güç düğmeleri de burada. İstersen Windows tuşu da açar.",
            Shortcuts.Start, new[] { new OnboardingTarget("bar:menu", "Başlat paneli bu menüde de var") }),
        new(OnboardingStage.Widgets, "\uE9D9", "Masaüstü widget’ları",
            "Saat, hava, takvim, not, yapılacaklar, zamanlayıcı, döviz, müzik ve temizlik robotu. Robot masaüstünü türlerine göre toplar, hiçbir şeyi silmez. Sağ tıkla kişiselleştir; yerleşimi ve renkleri “düzen” olarak kaydet. Win+D basınca da ekranda kalırlar."),
        new(OnboardingStage.Island, "\uE71D", "Birleşik üst panel",
            "Sekmelere tıklayarak müzikten denetim merkezine geç. Aşağıdaki listeyle de sekmeleri deneyebilirsin.", Shortcuts.Panel),
        new(OnboardingStage.Calendar, "\uE787", "Takvim ve hatırlatıcılar",
            "Saate tıkla: hatırlatıcı ekle, “Takvim bağla” ile Google/Outlook takvimlerini gör, resmi tatilleri aç. Toplantıdan 10 dakika önce haber verir. Mola, su ve düşük pil uyarıları da var.",
            Targets: new[] { new OnboardingTarget("bar:clock", "Saate tıkla: takvim açılır"), new("bar:reminder", "Sıradaki hatırlatıcı") }),
        new(OnboardingStage.Programs, "\uE950", "Programlar ve ekran süresi",
            "Arka planda ne çalıştığını gör, tek tıkla optimize et ve gerekirse geri al, açılış programlarını kapat. Ekran süresi sekmesinde program başına günlük hedef koyabilirsin.",
            Targets: new[] { new OnboardingTarget("bar:load", "CPU / RAM: programlar"), new("bar:screen", "Ekran süresi") }),
        new(OnboardingStage.Command, "\uE721", "Komut kutusu",
            "Uygulama ara, hesap yap, not ekle, hatırlatıcı kur. Yıldızla favorile; Komutlarım’dan takma ad ve birlikte açma komutu oluştur. Boş kutuda son kullanılanlar görünür. Denemede yalnızca sonuçları önizlersin.", Shortcuts.Command),
        new(OnboardingStage.Clipboard, "\uE77F", "Pano geçmişi",
            "Ara, filtrele veya Ctrl+P ile sabitle. Gizlilik ve sınırlar bölümünde kalıcı sabitleri, saklama süresini ve hariç uygulamaları seç. Varsayılan geçmiş bellekte kalır. Bu alıştırma yalnızca örnek veri kullanır.", Shortcuts.Clipboard),
        new(OnboardingStage.Shelf, "\uE8B7", "Dosya rafı",
            "Örnek kartı rafa sürükle. Gerçek rafta kopyalama ve taşımayı ilerlemeden izleyebilir, iptal edebilirsin. Rafı kapatıp açınca aktarım devam eder.", Shortcuts.Shelf),
        new(OnboardingStage.Files, "\uE8A5", "Dosya araçları",
            "Explorer’da dosyayı seçip Space’e bas: açmadan içine bak. Raf’ta ya da komut kutusunda resim, video ve sesi dönüştür, Word/Excel/PowerPoint’i PDF yap (Office ya da LibreOffice gerekir), PDF birleştir veya böl, ZIP’le. Hiçbir dosyanın üzerine yazılmaz."),
        new(OnboardingStage.Phone, "\uE8EA", "Telefonla aktarım",
            "Aynı Wi-Fi’de QR okut: dosya, klasör ya da metin telefona gider; “Telefondan al” ile tersi de olur, gelenler İndirilenler\\Telefondan klasörüne kaydedilir. Bağlantı şifrelenmez, ortak ağda dikkat et.",
            Targets: new[] { new OnboardingTarget("bar:menu", "Menüde “Telefona gönder” ve “Telefondan al”") }),
        new(OnboardingStage.Download, "\uE896", "İndirici",
            "Bağlantıyı yapıştır, 4K’ya kadar video ya da MP3/M4A seç. Tarayıcıda video açıkken “İndir” düğmesi belirir. Yalnızca indirme hakkın olan içerikler için.",
            Targets: new[] { new OnboardingTarget("bar:download", "İndirici bu düğmeyle açılır") }),
        new(OnboardingStage.Wallpaper, "\uE91B", "Duvar kâğıdı",
            "Resim, video, GIF veya web sayfasını duvar kâğıdı yap; Wallpaper Engine’in video ve web projeleri de açılır. Bir pencere ekranı kaplayınca durur.",
            Targets: new[] { new OnboardingTarget("bar:menu", "Menüde “Duvar kâğıdı…”") }),
        new(OnboardingStage.Screen, "\uE722", "Ekran araçları",
            "Alan yakala, görüntüden yazı oku veya son pencereyi üstte tut. Renk seçici, Denetim Merkezi ve komut kutusunda.",
            Targets: new[] { new OnboardingTarget("bar:tools", "Ekran araçları"), new("bar:control", "Denetim Merkezi · Renk seç") }),
        new(OnboardingStage.Focus, "\uE7B3", "Odak, sinema ve pencere düzeni",
            "Odak modu 25 dakikalık sayaç başlatır ve ekranı sadeleştirir. Sinematik masaüstü her şeyi gizler; boş alana çift tıklamak da açar. Öndeki pencereyi kısayolla yarıya, köşeye ya da öbür ekrana taşı."),
        new(OnboardingStage.Appearance, "\uE790", "Görünümü kişiselleştir",
            "Koyu ya da açık tema, vurgu, kart zemini, yazı tipi, boyut, saydamlık ve köşeler Görünüm sekmesinde. Kartta bir vurgu rengi dene."),
        new(OnboardingStage.Tray, "\uE713", "Her şey sistem tepsisinde",
            "DeskWidgets simgesine sağ tıkla. Bileşenleri yönetebilir, ayarları açabilir veya bu turu yeniden başlatabilirsin. Görev çubuğun gizliyse üst çubuktaki menü ve Widget paneli aynı işi görür.",
            Targets: new[] { new OnboardingTarget("tray", "Windows bildirim alanı · DeskWidgets gizli simgelerde olabilir") }),
        new(OnboardingStage.Complete, "\uE73E", "Hazırsın",
            "Kısayolları Widget paneli → Kısayollar sekmesinden değiştirebilirsin. Genel → Yedekleme ve geri yükleme bölümünde ayarlarını saklayabilirsin. Tur, Genel ayarlarda ve sistem tepsisinde her zaman açılır."),
    });
}
