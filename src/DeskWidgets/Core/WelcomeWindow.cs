using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DeskWidgets.Docking;

namespace DeskWidgets.Core;

/// <summary>
/// Tanıtım turu: ilk açılışta bir kez, sonra tepsi menüsünden istenince açılır.
/// Her özellik için ayrı bir sayfa; Geri / İleri ile ya da ok tuşlarıyla gezilir.
/// </summary>
public sealed class WelcomeWindow : Window
{
    private sealed record Page(string Glyph, string Title, string Lead, string[] Points, string? Keys = null);

    private static readonly Page[] Pages =
    {
        new("", "DeskWidgets'a hoş geldin",
            "Masaüstünü sadece süsleyen değil, gerçekten işe yarayan bir araç setine çeviren küçük bir uygulama. Bu tur birkaç dakikada her parçayı anlatıyor; istediğin an Esc ile çıkabilirsin.",
            new[]
            {
                "Masaüstünde duran widget'lar: müzik, hava, sistem durumu, saat, notlar, robot ve daha fazlası.",
                "Ekranın üstünde macOS tarzı bir üst çubuk, altında kayan bir Dock.",
                "Klavyeden açılan araçlar: komut kutusu, pano geçmişi, raf, ekran görüntüsü, birleşik üst panel.",
                "Hepsi tepsi simgesinden (saatin yanındaki küçük simge) ve üst çubuktaki menüden yönetilir. Görev çubuğunu gizlediysen ayarlar ve bu tur \"Widget paneli\"nin Genel sekmesindedir.",
                "Hiçbir araç dosyalarını silmez. Raf ve temizlik robotu yalnızca taşır ya da kopyalar, var olan bir dosyanın üstüne asla yazmaz.",
            }),
        new("", "Birleşik üst panel",
            "Her şeyin tek yerden açıldığı ana panel. Ekranın üstünde belirir; üstündeki simgelerle sekmeler arasında gezersin.",
            new[]
            {
                "Yedi sekme var: Müzik, Takvim, Pano, Raf, Ekran görüntüleri, Programlar ve Denetim merkezi. En son baktığın sekme hatırlanır; panel bir sonraki açılışta oradan başlar.",
                "Paneli açık bırakıp başka bir işe geçersen, pencerenin dışına tıkladığında kendiliğinden kapanır. Esc de kapatır.",
                "Sağ üstteki iğne düğmesi paneli açık tutar. Rafa dosya sürüklerken ya da bir şeyi panodan başka pencereye taşırken işe yarar.",
                "Üst çubuktaki panel simgesine tıklayarak ya da tepsi menüsündeki \"Üst panel\" ile de açabilirsin.",
            }, "Ctrl+Alt+P"),
        new("\uE896", "İndirici",
            "Video ve ses indir: bağlantıyı yapıştır, kaliteyi seç.",
            new[]
            {
                "Üst çubuktaki aşağı ok düğmesiyle, Başlat panelindeki \"İndirici\" aracıyla ya da komut kutusuna bağlantı yapıştırarak açılır.",
                "4K ve 60 fps'ye kadar video, MP3 ya da M4A ses, isteğe bağlı Türkçe ve İngilizce altyazı.",
                "Tarayıcıda video açıkken köşede \"İndir\" düğmesi çıkar. Gömülü oynatıcılar için isteğe bağlı tarayıcı eklentisi vardır.",
                "Yalnızca indirme hakkın olan içerikleri indir. DRM korumalı yayınlar indirilemez; hiçbir dosyanın üzerine yazılmaz.",
            }),
        new("\uE91B", "Duvar kâğıdı",
            "Durağan ya da hareketli duvar kâğıdı: resim, video, GIF ve web sayfası.",
            new[]
            {
                "Üst çubuktaki menüden, widget panelinin Görünüm sekmesinden ya da komut kutusuna \"duvar\" yazarak açılır.",
                "Dosya ekle ya da pencereye sürükle, küçük resme tıkla. Videolar sessiz ve döngüde oynar; sesi istersen açabilirsin.",
                "Wallpaper Engine'in video ve web duvar kâğıtları tek düğmeyle eklenir; \"scene\" türü açılamaz.",
                "Bir pencere ekranı kapladığında oynatma durur, böylece işlemci ve pil boşa gitmez.",
                "\"Eski duvar kâğıdıma dön\" ile önceki görünümüne dönersin.",
            }),
        new("\uE80F", "Başlat paneli",
            "Windows menüsü yerine kendi panelin: uygulamalar, arama, ajanda ve güç düğmeleri bir arada.",
            new[]
            {
                "Ctrl+Alt+B ile açılır. Yazmaya başlayınca uygulama ve dosya arar, hesap yapar; Enter seçileni açar.",
                "Uygulamaya ya da dosyaya sağ tıklayıp sabitle, \"+ Ekle\" ile klasör seç; karoları sürükleyerek sırala, sağ tıkla grup yap. Sağda saat, takvim, müzik ve sistem durumu; palet düğmesiyle görünümü ve bölümleri ayarla. Altta sık kullandıkların ve son dosyaların durur.",
                "Panel → Genel'den açarsan Windows tuşu da bu paneli açar. Windows'un kendi menüsü Ctrl+Esc ile yine gelir.",
            }, "Ctrl+Alt+B"),
        new("", "Komut kutusu",
            "Ekranın ortasında açılan tek satırlık bir kutu. Yazmaya başla, sonuçlar altında listelenir; Enter ile çalıştır.",
            new[]
            {
                "Uygulama adını yaz, Enter'a bas: program açılır. Kurulu uygulamalar arka planda indekslenir, bu yüzden hızlıdır.",
                "Bir işlem yaz, sonucu anında gör. Örneğin 12*(3+4) ya da 250/8.",
                "Hatırlatıcı kur: \"yarın 09:00 toplantı\", \"18:30 spor\", \"pazartesi 10:00 diş\" ya da \"24.12 20:00 yemek\" gibi doğal cümleler anlaşılır.",
                "Araçlara da buradan ulaşırsın: Raf, Üst panel, Ekran görüntüleri paneli ve ayarlar gibi komutlar listede çıkar.",
            }, "Ctrl+Alt+K"),
        new("", "Pano geçmişi",
            "Kopyaladığın her şey kısa süre hatırlanır. Eski bir metni ya da resmi tekrar bulmak için artık geri dönüp kopyalaman gerekmez.",
            new[]
            {
                "Ctrl+Alt+V ile küçük bir pencere açılır: en yeni kopyalamalar üstte, yanlarında ne kadar önce kopyalandığı yazar.",
                "Üstte arama kutusu var; yazdıkça liste süzülür. Hemen altında Tümü, Metin, Bağlantılar ve Resimler filtreleri durur; Tab tuşu bunlar arasında dolaştırır.",
                "Enter ya da tıklama seçileni panoya koyar ve az önce yazı yazdığın pencereye otomatik yapıştırır.",
                "Ctrl+P bir kaydı sabitler: sabitlenenler eskiyip listeden düşmez. Ctrl+D kaydı geçmişten siler (kopyaladığın asıl dosyaya dokunmaz).",
                "Resimler de saklanır, ama bellek şişmesin diye en fazla beş resim ve otuz kayıt tutulur. Bağlantılar ayrı bir simgeyle ve vurgu renginde gösterilir.",
            }, "Ctrl+Alt+V"),
        new("", "Raf",
            "Bir dosyayı bir yerden başka bir yere götürürken araya koyduğun geçici bir bekleme alanı. Pencereleri yan yana dizmeden dosya taşımanı sağlar.",
            new[]
            {
                "Dosya ya da klasörleri rafa sürükleyip bırak. Raf yalnızca nerede olduklarını hatırlar; dosyalar bulundukları yerde durur.",
                "Kopyala… ve Taşı… düğmeleri bir klasör seçtirir ve rafın tamamını oraya gönderir. Aynı adlı bir dosya varsa üstüne yazılmaz, yeni dosyaya \"(2)\" gibi bir ek verilir.",
                "Hepsini sürükle: rafın tüm içeriğini tek hareketle bir e-postaya, tarayıcıdaki bir forma ya da bir klasöre bırakmanı sağlar.",
                "Temizle yalnızca rafı boşaltır; hiçbir dosya silinmez. Başka bir yerde silinen ya da taşınan dosyalar raftan kendiliğinden düşer.",
                "Ekran görüntüleri panelinden bir görüntüyü tek tıkla rafa da atabilirsin.",
            }, "Ctrl+Alt+R"),
        new("", "Ekran görüntüleri",
            "Hem yakalama hem de yakaladıklarının küçük bir arşivi. Görüntüler Resimler klasöründeki DeskWidgets klasörüne kaydedilir.",
            new[]
            {
                "Alan seç: ekran donar, sen fareyle bir bölge çizersin. Görüntü hem panoya kopyalanır hem de dosya olarak kaydedilir.",
                "Tüm ekran: imlecin hangi ekrandaysa onun tamamını alır.",
                "Yazıyı oku: seçtiğin bölgedeki yazıyı okuyup panoya metin olarak koyar. Bir resimdeki ya da videodaki yazıyı elle yazmak zorunda kalmazsın.",
                "Panelde son on iki görüntü küçük resim olarak durur. Tıkla: panoya kopyala. Çift tıkla: aç. Basılı tutup sürükle: başka bir yere bırak.",
                "Üstüne gelince çıkan düğmelerle klasörde gösterebilir, JPG olarak ayrıca kaydedebilir (aslı bozulmaz) ya da rafa ekleyebilirsin.",
            }, "Ctrl+Alt+X"),
        new("", "Denetim merkezi",
            "Sık ihtiyaç duyduğun sistem ayarları tek ızgarada. Düğmelere tıklayarak açıp kapatırsın.",
            new[]
            {
                "Mikrofon, koyu mod, uyanık tut (bilgisayarın uykuya geçmesini engeller), widget'ları gizle, ekran görüntüsü, yazı kopyalama, renk seçici ve pencere sabitleme düğmeleri.",
                "Uçak modu telsizleri (Wi-Fi, Bluetooth) kapatır. Bilgisayarında telsiz yoksa düğme hiç görünmez. Enerji tasarrufu düğmesi Windows'un ilgili ayar sayfasını açar, çünkü Windows bunu dışarıdan açıp kapatmaya izin vermez.",
                "Canlı altyazı Windows'un kendi özelliğini tetikler; sistemdeki sesleri anında altyazıya çevirir.",
                "Aşağıda ses ve parlaklık kaydırıcıları, en altta 5, 10, 25 ve 45 dakikalık hızlı zamanlayıcılar durur.",
                "Renk seç ekrandan bir noktanın rengini alır ve panoya kopyalar. Pencereyi sabitle son kullandığın pencereyi her şeyin üstünde tutar (Ctrl+Alt+U ile de yapılır).",
            }),
        new("", "Takvim ve hatırlatıcılar",
            "Üst çubuktaki saate ya da hatırlatıcı yazısına tıklayınca açılan takvim paneli.",
            new[]
            {
                "Üstte günün büyük numarası, haftanın günü, ay, hafta numarası ve saat. Ay başlığına tıklamak seni bugüne geri götürür; ok düğmeleri ayları gezer.",
                "Hatırlatıcısı olan günlerin altında küçük bir nokta görünür. Bir güne tıklarsan o günün listesi altta açılır.",
                "En alttaki kutuya \"18:30 spor\" ya da \"yarın 09:00 toplantı\" yazıp Enter'a basmak yeterli. Seçili bir gün varsa saat o güne kurulur.",
                "Zamanı gelen hatırlatıcı ekranda bir bildirim olarak belirir. Sıradaki hatırlatıcının kalan süresi üst çubukta da görünür.",
            }),
        new("", "Müzik",
            "Çalan şarkıyı (Spotify, tarayıcı, Windows medya oynatıcısı ve benzerleri) görür ve yönetirsin.",
            new[]
            {
                "Albüm kapağı, şarkı ve sanatçı adı, ilerleme çubuğu. Çubuk çalarken dalgalanır; durunca düzleşir. Çubuğa tıklayarak şarkıda ileri geri atlayabilirsin.",
                "−10 ve +10 düğmeleri on saniye geri ya da ileri sarar. Ses kaydırıcısı yalnızca o uygulamanın sesini ayarlar, bilgisayarın genel sesine dokunmaz.",
                "Sözleri göster: şarkının sözleri çalan satır vurgulanarak kayar. Sözler şarkıyla birlikte ilerler; aksıyorsa şarkıyı duraklatıp yeniden başlatmak çoğu zaman düzeltir.",
                "Aynı müzik kartı masaüstünde ayrı bir widget olarak da durabilir.",
            }),
        new("\uE71D", "Programlar ve optimizasyon",
            "Arka planda neyin çalıştığını gör, gereksizleri tek onayla kapat.",
            new[]
            {
                "Üst çubukta CPU/RAM yazısına tıkla. \"Arka planda\" sekmesi görev çubuğunda penceresi olmayan programları (tepsiye küçülenler dahil) bellek ve işlemciyle listeler.",
                "\"Kapat\" iki adımlıdır: ilk tık onay ister. Pencereli programlara kapatma isteği gider, kaydedilmemiş iş varsa program sorar. \"Gizle\" bir programı listeden saklar, kapatmaz.",
                "\"Optimize et\" sekmesi DeskWidgets'ın yerini tuttuğu programları (Flow Launcher, TranslucentTB, Ditto gibi) ve gereksiz yardımcıları işaretli getirir; ne kadar bellek boşalacağını gösterir. İstediğinin işaretini kaldır, sonra tek onayla kapat.",
                "Windows'un kendi süreçlerine ve açık pencerelere asla dokunulmaz.",
            }, "Programlar"),
        new("\uE787", "Takvimini bağla",
            "Google ya da Outlook takvimindeki etkinlikleri burada gör.",
            new[]
            {
                "Saate tıklayıp takvimi aç, en alttaki \"Takvim bağla\" düğmesine bas ve takviminin gizli ICS adresini yapıştır (Google: takvim ayarları > \"iCal biçimindeki gizli adres\").",
                "Etkinlikler ay görünümünde nokta, günün listesinde saat aralığıyla görünür. Üst çubukta \"10 dk · Toplantı\" yazar ve 10 dakika kala bildirim gelir.",
                "Meet, Zoom ya da Teams bağlantısı olan etkinlikte \"Katıl\" düğmesi çıkar. Adres gizlidir, yalnızca bu bilgisayarda saklanır; takvimine hiçbir şey yazılmaz.",
            }),
        new("\uE91B", "Resim dönüştürme",
            "Raftaki resimleri çevir, küçült, PDF yap.",
            new[]
            {
                "Resmi Raf'a bırak, karoya sağ tıkla ya da \"Resimleri dönüştür\" düğmesine bas: PNG'ye çevir, JPG'ye çevir, küçült ya da hepsini tek PDF yap.",
                "Sonuç her zaman yeni bir dosyadır: kaynağın yanına, \"ad (2).jpg\" gibi bir adla kaydedilir ve rafa eklenir. Hiçbir dosyanın üzerine yazılmaz, kaynak değişmez.",
            }),
        new("\uE823", "Ekran süresi",
            "Hangi programda ne kadar vakit geçirdiğini gör.",
            new[]
            {
                "Programlar panelinde \"Ekran süresi\" sekmesi bugünün ya da son 7 günün dökümünü, gün gün çubuk grafikle gösterir.",
                "Yalnızca ön plandaki programın adı ve süre sayılır; pencere başlığı ya da içerik kaydedilmez. Veri bu bilgisayarda kalır, 2 dakika giriş olmazsa \"boşta\" sayılır.",
                "Kaydı sekmeden ya da tepsi menüsünden durdurabilir, \"Verileri sil\" ile hepsini silebilirsin.",
            }),
        new("\uE9D9", "Claude ve Codex limitleri",
            "Kotanın ne kadar dolduğunu ve ne zaman yenilendiğini üst çubukta gör.",
            new[]
            {
                "Üst çubukta \"Claude %36 · hafta %22\" ve \"Codex %5 · hafta %4\": 5 saatlik oturum ve haftalık kullanım yüzdesi.",
                "Sıfırlanma saatini görmek için yazının üzerine gel. Veriler Claude Code ve Codex CLI oturumlarından otomatik gelir.",
                "Widget panelinin Genel sekmesinden bu öğeleri gizleyebilirsin.",
            }, "Claude"),
        new("\uE7B3", "Space ile dosya önizleme",
            "Explorer'da ya da masaüstünde bir dosyayı seç, Space'e bas: dosya açılmadan içine bakarsın. Space ya da Esc kapatır.",
            new[]
            {
                "Resimler gerçek boyutuna sığacak biçimde, metin ve kod dosyaları (txt, md, json, cs, py, html ve daha fazlası) ilk 64 KB'ıyla gösterilir. Eski Türkçe kod sayfalı dosyalar da doğru okunur.",
                "PDF, video, Word, Excel gibi diğer dosyalarda Windows'un o dosya için ürettiği küçük resim (PDF'in ilk sayfası, videonun bir karesi) gösterilir. Boyut, tür ve tarih başlığın altında yazar.",
                "Klasör seçiliyse içindekiler listelenir. Sağ/sol ya da aşağı/yukarı ok tuşları aynı klasördeki sonraki ve önceki dosyaya geçer; köşede kaçıncı dosyada olduğun yazar.",
                "Enter dosyayı normal programıyla açar. Önizleme dosyaya hiçbir şey yapmaz; kapanınca Explorer'a geri dönersin.",
                "Dosya adını yeniden adlandırırken, arama kutusuna yazarken ya da hızlıca harfle arama yaparken Space normal çalışır; önizleme yalnızca dosya listesi odaktayken açılır. İstemezsen tepsi menüsünden \"Space ile önizleme\" işaretini kaldır.",
            }, "Space"),
        new("", "Üst çubuk ve Dock",
            "Ekranın üstündeki ve altındaki iki sürekli eleman. İkisi de ayarlardan tamamen kapatılabilir.",
            new[]
            {
                "Üst çubuk: solda uygulama menüsü ve aktif pencerenin başlığı; ortada çalan şarkı; sağda hatırlatıcı, hava, CPU ve RAM, ses, pil ve saat. Hangi öğelerin görüneceğini ayarlardan seçersin.",
                "Sesin üstündeyken fare tekerleğini çevirmek ses düzeyini ayarlar, tıklamak sessize alır.",
                "Dock: ekranın altında, fareyi alt kenara götürünce çıkan uygulama simgeleri. Simgeleri sürükleyerek sıralayabilir, bir uygulamayı sürükleyip bırakarak ekleyebilirsin.",
                "Tam ekran bir uygulama ya da oyun açıkken Dock ve widget'lar kendiliğinden çekilir (ayarlardan açıksa).",
                "Windows görev çubuğunu gizleyip yerine Dock'u kullanmak istersen bu ayarı açabilirsin. Uygulama beklenmedik biçimde kapansa bile küçük bir bekçi görev çubuğunu geri getirir.",
            }),
        new("", "Widget'lar ve temizlik robotu",
            "Masaüstünün altına sabitlenen küçük kartlar. Pencerelerin arkasında kalır, işin üstüne çıkmaz.",
            new[]
            {
                "Widget eklemek için tepsi simgesine sağ tıkla: \"Widget ekle\" listesinde hepsi var; \"Widget paneli…\" hepsini tek pencerede yönetir. Saydamlık, üstte tutma ve kapatma widget'a sağ tıklayınca çıkar. Konumları sürükleyerek değiştirirsin ve hatırlanır.",
                "Kilitle seçeneği widget'ları yerine sabitler, yanlışlıkla sürüklenmesinler. Profiller, farklı düzenleri (ör. iş ve oyun) adıyla kaydedip tek tıkla geri yüklemeni sağlar.",
                "Vurgu rengi, kart ve üst çubuk zemini (kendi rengini de seçebilirsin), köşe yuvarlaklığı ve yazı tipi ayarlardaki \"Görünüm\" sekmesinde; Ctrl+Alt+W tüm widget'ları tek tuşla gizler ya da geri getirir.",
                "Temizlik robotu: robot süpürge şeklinde bir widget. Üstüne basınca yuvasından çıkar, masaüstündeki dosyaların üzerinden geçerek onları toplar, sonra yuvasına geri park eder.",
                "Robot hiçbir şeyi silmez, hiçbir dosyanın üstüne yazmaz; yalnızca düzenler. İsmini sağ tıklayıp ya da isim levhasına çift tıklayıp değiştirebilirsin.",
                "Her şeyi bir kez denemek için: Ctrl+Alt+K ile komut kutusunu aç, \"raf\" yaz ve Enter'a bas.",
            }),
    };

    /// <summary>Sayfa başlığına göre ekranda gösterilecek yerler (hedef, balondaki yazı).</summary>
    private static readonly Dictionary<string, (string Target, string Label)[]> Spots = new()
    {
        ["DeskWidgets'a hoş geldin"] = new[] { ("bar", "Üst çubuk burada"), ("dock", "Dock: fareyi alt kenara götür"), ("tray", "Tepsi simgesi: her şey buradan yönetilir"), ("widget", "Widget'lar masaüstünde durur") },
        ["Birleşik üst panel"] = new[] { ("bar:panel", "Üst paneli bu düğme açar") },
        ["İndirici"] = new[] { ("bar:download", "İndirici bu düğmeyle açılır") },
        ["Komut kutusu"] = new[] { ("bar:command", "Komut kutusu bu büyüteçle de açılır") },
        ["Raf"] = new[] { ("bar:panel", "Raf, üst panelin sekmelerinden biri") },
        ["Ekran görüntüleri"] = new[] { ("bar:tools", "Ekran görüntüsü ve yazı kopyalama düğmeleri") },
        ["Denetim merkezi"] = new[] { ("bar:control", "Denetim merkezi buradan açılır") },
        ["Takvim ve hatırlatıcılar"] = new[] { ("bar:clock", "Saate tıkla: takvim açılır"), ("bar:reminder", "Sıradaki hatırlatıcı burada yazar") },
        ["Müzik"] = new[] { ("bar:media", "Çalan şarkı ve oynatma düğmeleri") },
        ["Programlar ve optimizasyon"] = new[] { ("bar:load", "CPU / RAM yazısına tıkla") },
        ["Takvimini bağla"] = new[] { ("bar:clock", "Saate tıkla, en altta \"Takvim bağla\"") },
        ["Ekran süresi"] = new[] { ("bar:screen", "Bugünkü ekran süren: tıkla, ayrıntı açılır") },
        ["Claude ve Codex limitleri"] = new[] { ("bar:claude", "Claude: oturum ve hafta yüzdesi"), ("bar:codex", "Codex: oturum ve hafta yüzdesi") },
        ["Üst çubuk ve Dock"] = new[] { ("bar:menu", "Uygulama menüsü"), ("bar:title", "Açık pencerenin başlığı"), ("bar:media", "Çalan şarkı"), ("bar:load", "İşlemci ve bellek"), ("bar:volume", "Ses: tekerlekle ayarla"), ("bar:clock", "Saat ve takvim"), ("dock", "Dock: uygulamaların") },
        ["Widget'lar ve temizlik robotu"] = new[] { ("widget", "Widget: sağ tıkla, ayarları çıkar"), ("tray", "Widget eklemek için tepsi simgesine sağ tıkla") },
    };

    private readonly WrapPanel _chips = new() { Margin = new Thickness(0, 10, 0, 0) };
    private readonly DispatcherTimer _cycle = new() { Interval = TimeSpan.FromSeconds(2.8) };
    private List<(Rect Area, string Target, string Label)> _found = new();
    private int _spot;
    private TourSpotlight? _spotlight;

    private static WelcomeWindow? _open;

    private readonly StackPanel _body = new();
    private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _back, _next;
    private readonly FontFamily _iconFont = (FontFamily)Application.Current.FindResource("IconFont");
    private int _index;

    public static void ShowOnce(WidgetManager manager)
    {
        if (manager.Settings.TourDone) return;
        manager.Settings.TourDone = true;
        manager.Save();
        Open();
    }

    public static void Open()
    {
        if (_open is not null)
        {
            _open.Activate();
            return;
        }
        _open = new WelcomeWindow();
        _open.Show();
        _open.Activate();
    }

    private WelcomeWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = true;
        Title = "DeskWidgets turu";
        Topmost = true;
        Width = 640;
        Height = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        _back = Nav("Geri", () => Go(_index - 1));
        _next = Nav("İleri", () => Go(_index + 1));
        _next.IsDefault = true;

        var footer = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new ColumnDefinition());
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(_back);
        buttons.Children.Add(_next);
        _dots.HorizontalAlignment = HorizontalAlignment.Center;
        var skip = new TextBlock { Text = "Turu kapat", Opacity = 0.6, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
        skip.MouseLeftButtonUp += (_, _) => Close();
        Grid.SetColumn(_dots, 1);
        Grid.SetColumn(buttons, 2);
        footer.Children.Add(skip);
        footer.Children.Add(_dots);
        footer.Children.Add(buttons);

        var scroll = new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var root = new DockPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        DockPanel.SetDock(_chips, Dock.Bottom);
        root.Children.Add(_chips);
        root.Children.Add(scroll);

        // Arkadaki pencere yazıların arasından görünmesin: tur kartı her zaman opak koyu.
        Content = new Border { Style = (Style)Application.Current.FindResource("WidgetCard"), Background = ThemeService.Tone("#FA17171C"), Margin = new Thickness(12), Child = root };

        MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource is not (Button or TextBlock)) DragMove();
        };
        PreviewKeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Escape: Close(); break;
                case Key.Right: Go(_index + 1); break;
                case Key.Left: Go(_index - 1); break;
                default: return;
            }
            e.Handled = true;
        };
        _cycle.Tick += (_, _) => ShowSpot(_spot + 1);
        // Başka pencereye geçince karartma kalkar (öğeyi denemek isteyebilirsin), dönünce geri gelir.
        Activated += (_, _) => { _spotlight?.FadeTo(1); if (_found.Count > 1) _cycle.Start(); };
        Deactivated += (_, _) => { _spotlight?.FadeTo(0); _cycle.Stop(); };
        Closed += (_, _) =>
        {
            _open = null;
            _cycle.Stop();
            _spotlight?.Close();
            PeekDock(false);
        };

        // Pencere yumuşakça belirip hafifçe büyür.
        var card = (FrameworkElement)Content;
        var scale = new ScaleTransform(0.94, 0.94);
        card.RenderTransform = scale;
        card.RenderTransformOrigin = new Point(0.5, 0.5);
        Loaded += (_, _) =>
        {
            var grow = new DoubleAnimation(1, TimeSpan.FromMilliseconds(320)) { EasingFunction = new BackEase { Amplitude = 0.4, EasingMode = EasingMode.EaseOut } };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
            Go(_index);
        };
        Go(0);
    }

    private void Go(int index)
    {
        if (index < 0) return;
        if (index >= Pages.Length)
        {
            Close();
            return;
        }
        int direction = index >= _index ? 1 : -1;
        _index = index;
        var page = Pages[index];
        _body.Children.Clear();

        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        var icon = new TextBlock { Text = page.Glyph, FontFamily = _iconFont, FontSize = 26, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        icon.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        head.Children.Add(icon);
        head.Children.Add(new TextBlock { Text = page.Title, FontSize = 22, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        if (page.Keys is not null)
        {
            head.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(6), Padding = new Thickness(9, 3, 9, 3), Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Background = ThemeService.Tone("#30FFFFFF"),
                Child = new TextBlock { Text = page.Keys, FontSize = 12, FontWeight = FontWeights.SemiBold },
            });
        }
        _body.Children.Add(head);
        _body.Children.Add(new TextBlock { Text = page.Lead, FontSize = 14, Opacity = 0.85, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14), LineHeight = 21 });

        foreach (var point in page.Points)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 9) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            var dot = new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 8, 0, 0) };
            dot.SetResourceReference(Border.BackgroundProperty, "Accent");
            var text = new TextBlock { Text = point, FontSize = 13.5, TextWrapping = TextWrapping.Wrap, LineHeight = 20, Opacity = 0.92 };
            Grid.SetColumn(text, 1);
            row.Children.Add(dot);
            row.Children.Add(text);
            _body.Children.Add(row);
        }

        _dots.Children.Clear();
        for (int i = 0; i < Pages.Length; i++)
        {
            var d = new Border { Width = i == index ? 16 : 6, Height = 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(2, 0, 2, 0), Opacity = i == index ? 1 : 0.3, Background = ThemeService.Ink };
            if (i == index) d.SetResourceReference(Border.BackgroundProperty, "Accent");
            _dots.Children.Add(d);
        }
        _back.Visibility = index == 0 ? Visibility.Hidden : Visibility.Visible;
        ((TextBlock)_next.Content).Text = index == Pages.Length - 1 ? "Başla" : "İleri";

        Animate(direction);
        if (IsLoaded) Highlight(page);
    }

    /// <summary>Sayfa yandan kayarak gelir; maddeler sırayla belirir, simge zıplar.</summary>
    private void Animate(int direction)
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        for (int i = 0; i < _body.Children.Count; i++)
        {
            var element = (FrameworkElement)_body.Children[i];
            var shift = new TranslateTransform(28 * direction, 0);
            element.RenderTransform = shift;
            var delay = TimeSpan.FromMilliseconds(i * 55);
            var opacity = element.Opacity;
            element.Opacity = 0;
            element.BeginAnimation(OpacityProperty, new DoubleAnimation(0, opacity, TimeSpan.FromMilliseconds(260)) { BeginTime = delay });
            shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(340)) { BeginTime = delay, EasingFunction = ease });
        }
        if (_body.Children.Count > 0 && _body.Children[0] is StackPanel { Children.Count: > 0 } head && head.Children[0] is FrameworkElement icon)
        {
            var pop = new ScaleTransform(0.3, 0.3);
            icon.RenderTransform = pop;
            icon.RenderTransformOrigin = new Point(0.5, 0.5);
            var grow = new DoubleAnimation(1, TimeSpan.FromMilliseconds(520)) { EasingFunction = new ElasticEase { Oscillations = 1, Springiness = 5 } };
            pop.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            pop.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        }
    }

    /// <summary>Sayfanın anlattığı yerleri ekranda bulur, düğmelerini dizer ve ilkinden başlayarak sırayla gösterir.</summary>
    private void Highlight(Page page, bool retry = true)
    {
        _cycle.Stop();
        _chips.Children.Clear();
        var wanted = Spots.GetValueOrDefault(page.Title) ?? Array.Empty<(string, string)>();
        PeekDock(wanted.Any(w => w.Target == "dock"));
        _found = wanted.Select(w => (Area: TourSpotlight.Locate(w.Target), w.Target, w.Label))
            .Where(w => w.Area is not null).Select(w => (w.Area!.Value, w.Target, w.Label)).ToList();
        // Tam ekran bir pencereden geçerken üst çubuk henüz görünmemiş olabilir; bir kez daha bak.
        if (retry && _found.Count < wanted.Length)
        {
            int index = _index;
            var again = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            again.Tick += (_, _) =>
            {
                again.Stop();
                if (_open == this && _index == index && wanted.Count(w => TourSpotlight.Locate(w.Target) is not null) > _found.Count) Highlight(page, retry: false);
            };
            again.Start();
        }
        if (_found.Count == 0)
        {
            _spotlight?.FadeTo(0);
            return;
        }

        if (_spotlight is null)
        {
            _spotlight = new TourSpotlight();
            _spotlight.Show();
            // Tur penceresi karartmanın üstünde kalmalı.
            Topmost = false;
            Topmost = true;
        }
        _spotlight.FadeTo(1);

        if (_found.Count > 1)
        {
            _chips.Children.Add(new TextBlock { Text = "Ekranda göster:", FontSize = 11.5, Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            for (int i = 0; i < _found.Count; i++)
            {
                int target = i;
                var chip = Nav((i + 1).ToString(), () => { _cycle.Stop(); ShowSpot(target); });
                chip.MinWidth = 30;
                chip.Margin = new Thickness(0, 0, 4, 0);
                chip.ToolTip = _found[i].Label;
                _chips.Children.Add(chip);
            }
            _cycle.Start();
        }
        ShowSpot(0);
    }

    private void ShowSpot(int index)
    {
        if (_found.Count == 0 || _spotlight is null) return;
        _spot = index % _found.Count;
        var (area, _, label) = _found[_spot];
        _spotlight.Point(area, label);
        var chips = _chips.Children.OfType<Button>().ToList();
        for (int i = 0; i < chips.Count; i++) chips[i].Tag = i == _spot ? "selected" : null;

        // Gösterilen yer pencerenin altında kalıyorsa pencere kenara çekilir.
        double screen = SystemParameters.PrimaryScreenWidth;
        double left = (screen - Width) / 2;
        if (new Rect(left, Top, Width, Height).IntersectsWith(area))
            left = area.X + area.Width / 2 > screen / 2 ? Math.Max(0, area.X - Width - 10) : Math.Min(screen - Width, area.Right + 10);
        BeginAnimation(LeftProperty, new DoubleAnimation(left, TimeSpan.FromMilliseconds(420)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } });
    }

    private static void PeekDock(bool show)
    {
        foreach (var dock in Application.Current.Windows.OfType<DockWindow>()) dock.Peek(show);
    }

    private static Button Nav(string text, Action click)
    {
        var button = new Button
        {
            Content = new TextBlock { Text = text },
            Style = (Style)Application.Current.FindResource("PanelButton"),
            MinWidth = 80, Margin = new Thickness(6, 0, 0, 0),
        };
        button.Click += (_, _) => click();
        return button;
    }
}
