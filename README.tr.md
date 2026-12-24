<div align="center">

[English](README.md) | **Türkçe**

<img src="docs/social-preview.png" alt="DeskWidgets" width="720">

# DeskWidgets

**Windows masaüstün için widget'lar, üst çubuk, Dock ve günlük araçlar. Hangisini istiyorsan onu aç.**

[![Son sürüm](https://img.shields.io/github/v/release/cankumrulu/DeskWidgets?label=s%C3%BCr%C3%BCm)](https://github.com/cankumrulu/DeskWidgets/releases/latest)
[![İndirme](https://img.shields.io/github/downloads/cankumrulu/DeskWidgets/total?label=indirme)](https://github.com/cankumrulu/DeskWidgets/releases)
![Platform](https://img.shields.io/badge/Windows-10%201809%2B%20%7C%2011-0078D4)
![.NET 8](https://img.shields.io/badge/.NET-8-512BD4)
[![Lisans: MIT](https://img.shields.io/github/license/cankumrulu/DeskWidgets?label=lisans)](LICENSE)

[![Windows için indir](https://img.shields.io/badge/%E2%AC%87%20Windows%20i%C3%A7in%20indir-1DB954?style=for-the-badge)](https://github.com/cankumrulu/DeskWidgets/releases/latest)

<!-- docs/preview.gif dosyasını ekleyince aşağıdaki resmin yorum işaretlerini kaldır. Bkz. docs/ASSET_GUIDE.md -->
<!-- <img src="docs/preview.gif" alt="DeskWidgets tanıtım" width="800"> -->

</div>

## Kurulum

1. [Son sürümden](https://github.com/cankumrulu/DeskWidgets/releases/latest) `DeskWidgets-<sürüm>-win-x64.zip` dosyasını indir.
2. Bir klasöre çıkar.
3. `Kur.cmd` dosyasına çift tıkla.

Yönetici izni istemez; .NET dahil her şey exe'nin içindedir. Exe henüz imzalı olmadığı için Windows SmartScreen uyarabilir: **Ek bilgi → Yine de çalıştır**. Kaldırmak için `Kaldir.cmd` (ayarların korunur).

## Sadece istediğin parçalar çalışsın

DeskWidgets tek bir blok değil. Parçaları tepsi menüsünden ya da **Widget paneli**'nden kapatabilirsin:

| Parça | Nasıl kapatılır | Kapatınca |
|---|---|---|
| Üst çubuk | Tepsi menüsü → *Üst çubuk* | Penceresi ve zamanlayıcıları kapanır |
| Dock | Tepsi menüsü → *Dock* | Penceresi ve zamanlayıcıları kapanır |
| Tek tek widget'lar | Widget'a sağ tık → kaldır | Widget durur; yeniden eklersen içeriği geri gelir |
| Pano geçmişi | Widget paneli → *Genel* | Yeni kopyalar kaydedilmez |
| Space ile önizleme | Tepsi menüsü | Space tuşu eskisi gibi çalışır |
| Ekran süresi | Tepsi menüsü → *Ekran süresini kaydet* | Kayıt durur |

**Boşta kaynak kullanımı:** `~220–270 MB özel bellek, %1'in altında CPU`
<!--
ÖLÇ ve X'i doldur: yayın exe'si (publish\DeskWidgets.exe ya da kurulu sürüm; Debug derlemesi değil),
açıldıktan 5 dakika sonra, hiçbir panel açık değilken. Görev Yöneticisi → Ayrıntılar →
"Bellek (etkin özel çalışma kümesi)"; CPU'yu 1 dakika boyunca izle.
Hangi parçaların açık olduğunu satırın yanına yaz (ör. "üst çubuk + Dock + 3 widget").
-->

## Özellikler

### 🧩 Masaüstü widget'ları
Saat ve Tarih · Hava Durumu · Şu An Çalan (sarma, ses, şarkı sözleri) · CPU / RAM · Yapılacaklar · Not · Zamanlayıcı (Pomodoro) · Hızlı Başlat · Pano Geçmişi · Döviz · Temizlik Robotu

- Sürükle, kenarlara yapışsın; konumları kilitle; yerleşimi ve renkleri "düzen" olarak kaydet. `Win+D` basınca widget'lar ekranda kalır.
- **Temizlik robotu** masaüstündeki dosyaları `_Toplananlar` klasörü altında türlerine ayırır. Onay ister, silmez, üstüne yazmaz; son toplama geri alınabilir.

### 🖥️ Üst çubuk ve Dock
- Açık uygulama ve pencere menüsü, müzik kontrolleri, hava, CPU/RAM, ses, pil, saat ve takvim.
- Dock: canlı pencere önizlemesi, sürükleyip sıralama, Geri Dönüşüm Kutusu, istenirse Windows görev çubuğunu gizleme.
- Widget paneli → Genel üzerinden Dock ve üst çubuğun ekranını ayrı seçebilirsin. Birleşik üst panel, açıldığı uygulamanın ekranında belirir. Seçili ekran çıkarılırsa Dock ve üst çubuk ana ekrana geçer; ekran yeniden bağlanınca tercih geri uygulanır.
- **Claude Code ve Codex limitleri** (ilgili CLI ile oturum açtıysan). Göstergeye tıklayarak beş saatlik ve haftalık kotanın yenilenme tarihini, saatini ve kalan süresini görebilirsin. Claude oturumu sona erdiğinde Claude Code'un model isteği göndermeyen `doctor` komutuyla arka planda yenilenir; yeniden giriş gereken durumlar kartta belirtilir.

### ⚡ Hızlı araçlar
- **Başlat paneli:** arama (uygulama, dosya, Windows ayarları, çalıştır), gruplanabilen sabitlenenler (karoyu ortasına sürükle: grup; kenarına: sıralama), son eklenenler, uygulama başına son açılan dosyalar, hesap ve güç seçenekleri, sık kullanılanlar, son dosyalar, tüm uygulamalar, hızlı araçlar, saat, mini takvim, müzik denetimi, işlemci/bellek durumu, buzlu cam (boyut, ikonlar, konum, zemin, köşeler ve her bölüm özelleştirilir), günün ajandası ve güç düğmeleri. İstersen `Windows` tuşu da bunu açar (varsayılan kapalı).
- **Komut kutusu:** uygulama ve dosya ara, hesap yap (`250*18%`), `hatırlat 18:30 spor`, `not …`, `yap …`, `bul …`, `ara …`, seçili dosyayı dönüştürme (`çevir png` / `jpg` / `pdf` / `küçült 1280` / `gif` / `böl` / `birleştir`)
- **Pano geçmişi:** metin, bağlantı ve resim; sabitleme ve türe göre süzme.
- **Raf:** dosyaları geçici olarak bırak, topluca taşı/kopyala, resimleri PNG/JPG'ye çevir (kalite ayarlı), küçült ya da PDF yap, videodan GIF çıkar, PDF birleştir ya da sayfalara böl.
- Raf aktarımları arka planda çalışır; ilerleme, tahmini kalan süre ve iptal düğmesi gösterilir. Rafı kapatıp açınca aktarım sürer. İptalde tamamlananlar hedefte kalır, yarım dosya temizlenir. Var olan dosyalar korunur, hatalar **Ayrıntılar** düğmesinde listelenir.
  Sembolik bağlantı veya junction içeren seçimler kopyalama sırasında hata olarak bildirilir.
- **Duvar kâğıdı:** masaüstü simgelerinin arkasında durağan resim ya da hareketli (MP4, WebM, MOV, MKV, AVI, WMV, GIF, WebP, HTML) duvar kâğıdı; Wallpaper Engine'in video ve web projeleri de açılır ("scene" türü açılmaz); bir pencere ekranı kaplayınca durur Oynatılamayan video (ör. H.265) tek tıkla H.264 kopyaya dönüştürülür.
- **İndirici:** bağlantıyı yapıştır, video kalitesi ya da MP3/M4A seç (yt-dlp, FFmpeg ve Deno ilk kullanımda iner; DRM korumalı yayınlar desteklenmez)
- **İndirme düğmesi:** tarayıcıda video açıkken eklentisiz, yüzen "İndir" düğmesi (YouTube, Instagram, TikTok, X, Vimeo…)
- **Tarayıcı eklentisi:** isteğe bağlı; gömülü oynatıcılar dahil videonun üstünde indirme düğmesi (İndirici penceresinden kurulur)
- **Ekran araçları:** bölge görüntüsü, ekrandan yazı okuma (OCR), renk seçici, görüntü iğneleme.
- **Space ile önizleme:** Explorer'da dosyayı açmadan içine bak.
- **Üst panel:** Müzik, Takvim, Pano, Raf, Ekran görüntüleri, Programlar ve Denetim merkezi tek yerde.

### 📊 Gün düzeni ve sistem
- **Takvim:** hatırlatıcılar ve bir ya da birden çok salt okunur ICS bağlantısı (Google/Outlook), tek tıkla resmi tatiller, *Katıl* düğmesi, 10 dakika önce bildirim.
- **Ekran süresi:** bugün ve son 7 gün, istersen program başına günlük hedef; veri yalnızca bilgisayarında.
- **Programlar:** arka planda çalışanlar (süreç ağacı, bellek, işlemci, disk, ağ bağlantısı), kapatılabilen açılış programları, geri alınabilen tek tıkla optimizasyon ve kendi kuralların, onaylı kapatma.
- **Bellek uyarısı:** arka plandaki bir program belirlediğin sınırı aşınca haber verir; kendiliğinden hiçbir şeyi kapatmaz.
- **Sistem monitörü:** CPU, RAM, GPU ve ağ; işlemci ve ekran kartı sıcaklığı (ekran kartı için NVIDIA; işlemci sıcaklığını her bilgisayar vermez).
- Mola, su ve düşük pil uyarıları.

### 🎨 Kişiselleştirme
Koyu ya da açık tema, vurgu ve kart rengi (özel renk dahil), üst çubuk/Dock zemini, köşe yuvarlaklığı, yazı tipi, boyut, saydamlık.

## Klavye kısayolları

Aşağıdakiler varsayılanlar; `Ctrl+Alt` kısayollarını **Widget paneli → Kısayollar** sekmesinden kendine göre değiştirebilir ya da kapatabilirsin.

| Kısayol | İşlev |
|---|---|
| `Ctrl+Alt+B` | Başlat paneli (istenirse `Windows` tuşu) |
| `Ctrl+Alt+P` | Üst panel |
| `Ctrl+Alt+K` | Komut kutusu |
| `Ctrl+Alt+V` | Pano geçmişi |
| `Ctrl+Alt+R` | Raf |
| `Ctrl+Alt+X` | Bölge ekran görüntüsü |
| `Ctrl+Alt+O` | Ekrandaki yazıyı oku |
| `Ctrl+Alt+U` | Öndeki pencereyi üstte sabitle |
| `Ctrl+Alt+W` | Widget'ları gizle / göster |
| `Space` | Explorer ya da masaüstünde dosya önizleme (`Esc` / `Space` kapatır, oklar gezer, `Enter` açar) |
| `Tab` · `Ctrl+P` · `Ctrl+D` | Pano geçmişinde: tür değiştir · sabitle · sil |

Başka bir uygulama aynı kısayolu kullanıyorsa o kısayol çalışmaz; durum günlük dosyasına yazılır.

## Gizlilik ve ağ bağlantıları

Ayarlar ve günlük `%AppData%\DeskWidgets\` altında tutulur. İnternete yalnızca şu işler için çıkılır:

| Ne için | Nereye |
|---|---|
| Hava durumu | [Open-Meteo](https://open-meteo.com) (şehir adı / koordinat) |
| Şarkı sözleri (açarsan) | [LRCLIB](https://lrclib.net) (şarkı ve sanatçı adı) |
| Döviz | [Frankfurter](https://frankfurter.dev) |
| Takvim (bağlarsan) | Verdiğin ICS adresi; resmi tatilleri gösterirsen `calendar.google.com` |
| Claude limitleri | `api.anthropic.com`; Claude Code'un giriş belirteci yalnızca okunur, kaydedilmez |
| Codex limitleri | Bilgisayarındaki Codex CLI üzerinden |
| Komut kutusunda `ara …` | Tarayıcında Google araması |

## Geliştiriciler için

<details>
<summary><b>Derleme, test, paketleme ve yeni widget ekleme</b></summary>

### Derleme

Gereksinim: Windows 10 1809+ ya da 11, [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

```powershell
git clone https://github.com/cankumrulu/DeskWidgets.git
cd DeskWidgets
dotnet run --project src/DeskWidgets
```

Testler:

```powershell
dotnet run --project tests/DeskWidgets.Tests
```

### Dağıtım paketi

```powershell
.\publish.ps1
```

`publish\DeskWidgets.exe` (tek dosya, .NET gerektirmez) ve `publish\DeskWidgets-<sürüm>-win-x64.zip` oluşur. Kurulum betikleri `dist\` klasöründedir; uygulama `%LocalAppData%\Programs\DeskWidgets` altına kurulur.

### Proje yapısı

```
src/DeskWidgets/
├── App.xaml(.cs)   Başlangıç, tek örnek, kısayollar
├── Core/           Widget altyapısı, ayarlar, tepsi, üst çubuk, paneller
├── Dock/           Dock ve açık pencereler
├── Tools/          Pano, raf, ekran araçları, ekran süresi, takvim verisi…
├── Themes/         Ortak stiller
└── Widgets/        Her widget kendi klasöründe
```

### Yeni widget eklemek

1. `Widgets/Ornek/OrnekWidget.xaml` oluştur; kök eleman `core:WidgetBase`, içinde `<Border Style="{StaticResource WidgetCard}">`.
2. Code-behind'da `WidgetBase`'den türet: zamanlayıcıları `OnStart()` / `OnStop()` içinde yönet, ayarlar için `GetSetting` / `SetSetting`, sağ tık menüsü için `GetMenuItems()`.
3. `Core/WidgetRegistry.cs` dosyasına ekle:

```csharp
new WidgetDescriptor("ornek", "Örnek Widget", () => new OrnekWidget()),
```

</details>

## Lisans

[MIT](LICENSE)

### Ayar yedekleri
Widget paneli → **Genel → Yedekleme ve geri yükleme** üzerinden Dock/Başlat, widget yerleşimi ve düzenler, görünüm/üst çubuk ve kısayolları ayrı ayrı dışa veya içe aktarabilirsin. Geri yükleme seçilen bölümleri uygulamak için DeskWidgets'i yeniden başlatır; diğer ayarlar, tur durumu ve yeni yerleşimde bulunmayan widget içerikleri korunur.

Otomatik yedekleme varsayılan açıktır: ayarlar kaydedilirken günde bir yedek oluşturur, son 10 günlük dosyayı `%AppData%\DeskWidgets\backups` altında tutar. Geri yüklemeden önce değişecek bölümlerin geri dönüş yedeği ayrıca oluşturulur; bunlar otomatik silinmez. Yedekler okunabilir JSON'dur. Gizli takvim adresleri ve kişisel içerikler (notlar, görevler, widget içerikleri, raf yolları, hatırlatıcılar) dışa ve içe aktarımda ayrı, varsayılan kapalı seçeneklerdir. Dock dosya/uygulama yollarını içerir. Pano, kullanım geçmişi, CLI giriş bilgileri ve gerçek kullanıcı dosyaları yedeğe dahil edilmez. İçe aktarımın 8 MB sınırı vardır; bozuk dosyalar, desteklenmeyen sürümler ve çakışan kısayollar mevcut ayarları değiştirmeden reddedilir.

### Dock davranışı
Dock simgesine sağ tık → **Dock ayarları…** veya Widget paneli → **Genel → Dock davranışı** üzerinden ikon büyümesini, görünme/gizlenme gecikmelerini ve alt kenar boşluğunu değiştirebilirsin. Ayarlar anında uygulanır ve yedeklere dahil edilir. Büyütmeyi kapatmak sıçrama ve kayma animasyonlarını kapatmaz. Gecikmeler otomatik gizleme açıkken geçerlidir; menü, sürükleme, önizleme ve tur sırasında Dock görünür kalır.

**Sabitlenmemiş arka plan uygulamalarını göster** seçeneği kapatıldığında penceresi olmayan simgeler gizlenir; süreçler kapatılmaz. Sabitlenmiş uygulamalar ve çalışma göstergeleri korunur. Davranışı sıfırlama düğmesi yalnızca bu beş tercihi geri alır. Eski ayar dosyalarında önceki davranış korunur; eski yedekler yeni tercihleri sıfırlamaz. Windows 10 için ek sistem API'si veya bağımlılık gerekmez.

### Komut kutusu: favoriler ve kişisel komutlar
Komut kutusunu açınca favoriler ve son kullanılanlar görünür. Uygulama/dosya/klasör sonuçlarını ve uygun yerleşik komutları yıldız düğmesi veya **Ctrl+D** ile favorile; Enter ya da tıklamayla aç. Örnek satırlar önce metni arama alanına taşır.

**Komutlarım** ekranında bir ad belirleyip uygulama listesinden, program dosyasından veya klasörden hedef ekle. Tek hedef takma ad, birden çok hedef birlikte açma komutudur; örneğin `çalışma` adıyla editörünü ve proje klasörünü açabilirsin. Kaydetme veya arama hedefleri başlatmaz. Uygulamalar yalnızca komutu çalıştırınca sırayla açılır; açılamayan hedefler bildirilir ve diğerleri denenir. Hedeflere kabuk komut satırı/argüman eklenmez; kayıtlar düzenlenebilir veya silinebilir.

12 favori, son 12 kullanım ve her birinde en fazla 12 hedef bulunan 50 kişisel komut saklanır. Son kullanılanları **Komutlarım** ekranından durdurabilir veya temizleyebilirsin. Arama, not, hatırlatıcı, hesaplama ve pano metinleri geçmişe yazılmaz. Geçmiş yalnızca bu bilgisayarda tutulur ve yedeklere girmez; favoriler ve kişisel komutlar yalnızca **kişisel içerikler** seçilerek dışa/içe aktarılır. Windows 10 için mevcut WPF/kabuk altyapısı kullanılır; ek bağımlılık yoktur.

### Üst çubuk: dar alan ve kota bağlantıları
Alan daralınca üst çubuk önce başlık, müzik, saat ve kota metinlerini kısaltır; yine sığmayan öğeler **⋯ → Diğer öğeler** menüsüne geçer. Menüdeki düğmeler aynı işlemleri yapar; ekran genişleyince öğeler geri gelir. Ayarlardan gizlediğin öğeler bu menüye eklenmez ve görünürlük tercihlerin değişmez. Kısaltılan haftalık yüzdeler kota ayrıntı kartında görünmeye devam eder.

Claude/Codex göstergeleri belirsiz yıldız yerine **giriş yap**, **yenileniyor**, **bekle**, **bağlantı yok** veya **eski veri** açıklaması gösterir. Ayrıntı kartında bağlı/güncel durum, son başarılı veri zamanı, yenilenme saatleri ve varsa yeniden deneme saati bulunur. **Şimdi yenile** yalnızca seçilen sağlayıcıyı sorgular; diğer sağlayıcı meşgul gösterilmez. Sunucu bekleme süresi korunur ve aynı sorgu üst üste başlatılmaz. Claude model isteği göndermeden, Codex CLI arka planda çalışarak güncellenir. Windows 10 için ek bağımlılık veya Windows 11'e özgü API kullanılmaz.

### Pano geçmişi: kalıcı sabitler, sınırlar ve gizlilik
Widget paneli → **Genel → Pano gizliliği ve saklama sınırları** veya pano geçmişindeki **Gizlilik ve sınırlar** düğmesini aç. Varsayılan geçmiş sabitler dahil yalnızca bellekte tutulur. **Sabitleri uygulama kapandıktan sonra da koru** seçilip **Uygula** denirse yalnızca sabitlenen metin, bağlantı ve resimler `%AppData%\DeskWidgets\clipboard-pins.bin` dosyasına Windows DPAPI ile, mevcut Windows hesabına bağlı şifreli olarak yazılır. Sabitlenmemiş içerik diske yazılmaz. Bu seçeneği kapatmak dosyayı siler, o oturumdaki sabitleri bellekte bırakır. İçerikler ve kalıcılık tercihleri ayar yedeklerine dahil edilmez. Okunamayan dosya korunur; yeni sabit onun üzerine yazılmaz.

Metin/bağlantı, resim ve sabit sayısı sınırları seçilebilir. Varsayılanlar 30 sabitsiz metin/bağlantı, 5 sabitsiz resim ve 20 sabittir. En fazla 5 resim sabitlenebilir; kalıcı resim başına 2 MB ve toplam kalıcı içerik 12 MB sınırı vardır. Sabitsiz kayıtlar oturum boyunca veya 15 dakika / 1 saat / 1 gün / 7 gün saklanabilir; süre kontrolü yaklaşık dakikada birdir, sabitler süre sınırından etkilenmez. Normal geçmiş temizleme sabitleri korur; **Tüm geçmişi ve kalıcı sabitleri temizle** onayı hepsini kaldırır. Windows'un mevcut panosu değiştirilmez.

Kayıt duraklatılabilir; metin, bağlantı ve resim ayrı kapatılabilir. İşlem adlarıyla uygulamalar hariç tutulabilir ve kaynağı bilinmeyenlerin alınmaması seçilebilir. Kaynak tespiti pano sahibine dayanır, her uygulamada belirlenemeyebilir. Ayarlar uygulandığında kapatılan türlerin ve dışlanan kaynakların mevcut kayıtları da kaldırılır; buna sabitler dahildir. Parola yöneticilerinin geçmişten hariç tutma işaretlerine daima uyulur; gizli içerik tahmin edilmeye çalışılmaz. Masaüstü widget'ı ile panel aynı ortak geçmişi ve gizlilik kurallarını kullanır. Ek NuGet bağımlılığı veya Windows 11'e özgü API yoktur; Windows 10'daki pano dinleyicisi ve DPAPI kullanılır.
