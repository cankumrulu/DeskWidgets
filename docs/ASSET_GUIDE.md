# Görsel rehberi

README'lerdeki gerçek arayüz görüntüleri `docs/screenshots/calendar.png` ve `docs/screenshots/command-palette.png` dosyalarıdır. WPF deneme akışından, örnek verilerle alınmıştır; kişisel veri içermez. Favori/grup görüntüsü 0.3.0 sürümündendir; görüntüler yeniden çizilmemiştir.

## Kapak ve sosyal paylaşım / Cover and social preview

- [README kapağı](cover.png): 1774×887 PNG. [Sosyal paylaşım görseli](social-preview.jpg): aynı 2:1 tasarımın 1 MB altındaki JPEG kopyası; kesme veya arayüz değişikliği yapılmadan yalnızca dosya biçimi dönüştürüldü.
- Kapak, örnek masaüstü sahnesi referans alınarak görsel üretim aracıyla hazırlandı. Bir tanıtım kompozisyonudur; gerçek ekran kaydı yerine kullanılmaz. Ayrı masaüstü/komut kutusu demolarının gerçek WPF kareleri korunur. Saat, hava, CPU ve RAM değerleri örnektir.
- Tasarım özeti: koyu kömür/orman yeşili zemin, yeşil vurgu, solda “DeskWidgets / Your desktop. Your way.”, sağda Dock, üst çubuk ve dört widget birlikte. İngilizce başlık, paylaşımda uluslararası kullanım içindir; iki README'nin alternatif metinleri kendi dilindedir.
- İndirme rozeti `img.shields.io/github/downloads/cankumrulu/DeskWidgets/total` üzerinden canlı gelir. GitHub sürüm dosyalarının toplam indirme sayısıdır; tekil kullanıcı sayısı değildir. Servis önbelleği nedeniyle güncellemeler gecikebilir.
- GitHub'ın **Settings → General → Social preview** ayarına ayrıca `social-preview.jpg` yüklenir; dosyayı depoya eklemek tek başına paylaşım önizlemesini değiştirmez.

## Masaüstü demosu / Desktop overview

- [English GIF](desktop-demo-en.gif) · [Türkçe GIF](desktop-demo-tr.gif): 1120×630, 12 saniye, 12 fps, her biri yaklaşık 1,2 MB.
- [English MP4](https://github.com/cankumrulu/DeskWidgets/releases/download/v0.3.0/DeskWidgets-desktop-demo-en.mp4) · [Türkçe MP4](https://github.com/cankumrulu/DeskWidgets/releases/download/v0.3.0/DeskWidgets-desktop-demo-tr.mp4): 1440×810, H.264, 24 fps, 12 saniye, ses kanalı yok.
- [English still](screenshots/desktop-en.png) · [Türkçe durağan görüntü](screenshots/desktop-tr.png): hareket istemeyenler için aynı sahnenin ilk karesi.
- Sahne, gerçek `TopBarWindow` ve `DockWindow` içerikleriyle saat, hava durumu, not ve yapılacaklar WPF widget’larını aynı düzende gösterir. Dock büyümesi kendi `Zoom` uygulamasını kullanır. Görev kutucuğu gerçek kontrol olayıyla işaretlenir ve kalan görev sayısının 3’ten 2’ye indiği doğrulanır.
- Bu bir **örnek masaüstü sahnesidir**, kullanıcının Windows masaüstünün ekran kaydı değildir. İmleç ve notun yerleşim hareketi canlandırılmıştır; arka plan ve açıklama yazıları tanıtım içindir. CPU/RAM, saat/tarih ve hava durumu değerleri örnektir; performans ölçümü veya canlı servis çıktısı değildir.
- Kullanıcı ayarları yüklenmez/kaydedilmez; çalışan uygulamalar taranmaz; gerçek AppBar kaydı, pencere açma veya sistem tuşu işlemi yapılmaz. Standart Windows uygulamalarının yalnızca simgeleri okunur. Hava servisi, CLI sorgusu, pano veya ses kullanılmaz.

The desktop overview is a staged sample workspace rendered from genuine WPF components, with explanatory captions. The native Dock magnification and to-do checkbox are exercised; pointer and note-placement paths are choreographed. CPU/RAM/date/weather are illustrative values. The user's live desktop, settings, clipboard and files are not used.

## Komut kutusu demosu / Command-box demo

- [English GIF](preview-en.gif) · [Türkçe GIF](preview-tr.gif): 960×548, 12 saniye, 10 fps, her biri 0,5 MB'ın altında.
- [English MP4](https://github.com/cankumrulu/DeskWidgets/releases/download/v0.3.0/DeskWidgets-demo-en.mp4) · [Türkçe MP4](https://github.com/cankumrulu/DeskWidgets/releases/download/v0.3.0/DeskWidgets-demo-tr.mp4): 1120×640, H.264, 12 saniye, ses kanalı yok. Duraklatma/sarma için video bağlantısını kullan.
- Görüntülerin kaynağı gerçek `CommandWindow` WPF bileşeninin 12 durumu: favori listesi → `250*18%` hesabı → `çalışma alanı` araması. Tanıtım yazıları sonradan video çerçevesine eklendi; uygulama etiketleri Türkçe kaldı. Bu, tam masaüstü ekran kaydı değildir.
- Deneme oturumu geçici bellek ayarları, örnek uygulama kimlikleri ve hayali `C:\Demo\Proje` hedefini kullandı. Kaydetme/başlatma işlemleri engellendi; komutlar çalıştırılmadı, pano değiştirilmedi, kişisel dosyalar taranmadı. Mevcut kullanıcı ayarları kullanılmadı.
- GIF otomatik döngülüdür; hareket istemeyenler README'deki durağan ekran görüntülerini veya duraklatılabilir MP4'ü kullanabilir.

The demo combines genuine WPF render frames and explanatory captions. It shows real calculation/search states, rather than a fabricated UI or a full desktop recording. Sample data only; no command execution, user-data changes or audio.

İleride canlı Windows masaüstü kaydı ve paylaşım kartı için aşağıdaki adlar kullanılabilir. Mevcut olmayan dosyalar README'ye eklenmez:

| Dosya | Boyut | Nerede görünür |
|---|---|---|
| `docs/preview.gif` | 960×540, en çok 8 MB | README'nin üstü |
| `docs/social-preview.jpg` | 1774×887, 1 MB altında | Hazır paylaşım kartı; GitHub ayarına ayrıca yüklenmeli |

## Çekimden önce

- Kişisel her şeyi kapat: mesajlaşma uygulamaları, e-posta, tarayıcı sekmeleri, bildirimler (Windows "Rahatsız etmeyin").
- Takvim bağlantını, Claude/Codex limit yazılarını (Widget paneli → Genel → Üst çubukta göster) ve pano geçmişindeki eski kayıtları gizle ya da temizle.
- Sade, koyu bir duvar kâğıdı seç. Vurgu rengini `#1DB954` yap.
- Masaüstünde 3 widget bırak: Saat, Hava Durumu, Şu An Çalan. Örnek veriler kullan; ses veya müzik ekleme.
- Deneme için bir klasöre adı zararsız 3 dosya koy (bir resim, bir metin, bir PDF).

## 10 saniyelik demo senaryosu

| Saniye | Ne yap | Ne gösteriyor |
|---|---|---|
| 0,0 – 1,5 | Hiçbir şeye dokunma: masaüstü, üst çubuk, 3 widget | İlk bakışta ürün |
| 1,5 – 3,0 | Fareyi alt kenara götür, Dock'taki ikonların üstünden geçir | Dock büyütme |
| 3,0 – 5,0 | `Ctrl+Alt+K`, `250*18%` yaz, sonucu göster, `Esc` | Komut kutusu |
| 5,0 – 7,0 | `Ctrl+Alt+P`, Müzik → Pano → Raf sekmelerine tıkla, `Esc` | Üst panel |
| 7,0 – 8,5 | Deneme klasöründe resmi seç, `Space`, `Space` | Dosya önizleme |
| 8,5 – 10,0 | Tepsi menüsünden Dock'u kapat | "İstemediğini kapat" |

**ScreenToGif:** Kaydedici → 1920×1080 alan, 15 fps. Düzenleyicide 960×540'a küçült, tekrar eden kareleri sil, sonsuz döngü, `docs/preview.gif` olarak kaydet. 8 MB'ı aşarsa 12 fps yap.

**ShareX:** Görev ayarları → Ekran kaydedici → GIF 15 fps; sonra aynı küçültmeyi uygula.

## Social preview (1280×640)

```
┌──────────────────────────────────────────────────────────────┐
│  (kenarlardan 80 px boşluk)                                  │
│                                                              │
│  [ikon] DeskWidgets              ┌────────────────────────┐  │
│                                  │                        │  │
│  Your desktop,                   │  Üst çubuk + widget'lar│  │
│  your way.                       │  + Dock ekran görüntüsü│  │
│                                  │  (560×360, köşe 16 px) │  │
│  Widgets · Top bar · Dock        └────────────────────────┘  │
│  Turn off what you don't need                                │
│                                                              │
│  Free & open source · Windows 10/11                          │
└──────────────────────────────────────────────────────────────┘
```

| Öğe | Değer |
|---|---|
| Arka plan | `#121217` → `#1C1C22` çapraz geçiş; sağ üstte %15 saydam `#1DB954` yumuşak ışık |
| Başlık "DeskWidgets" | Segoe UI Bold, 64 px, beyaz; ikon `src/DeskWidgets/Assets/DeskWidgets.ico` |
| Vurgu cümlesi "Your desktop, your way." | Segoe UI Semibold, 48 px, `#1DB954` |
| Alt satırlar | Segoe UI Regular, 26 px, `#C8C8D0` |
| En alt satır | 20 px, `#8A8A94` |

Yazılar İngilizce: paylaşım kartını en geniş kitle görür. Figma, Canva ya da Paint.NET yeterli.

**Yükleme:** hazır `docs/social-preview.jpg` dosyasını GitHub'da *Settings → General → Social preview → Upload an image* ile yükle. Depodaki dosya tek başına paylaşım kartını değiştirmez. [GitHub'ın görsel boyutu rehberi](https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/customizing-your-repository/customizing-your-repositorys-social-media-preview).

## RAM / CPU ölçümü

Yayın exe'sini kullan (Debug derlemesini değil). Açtıktan 5 dakika sonra, hiçbir panel açık değilken Görev Yöneticisi → Ayrıntılar → **Bellek (etkin özel çalışma kümesi)** ve CPU değerini oku. Görev çubuğunu gizlediysen ikinci bir küçük `DeskWidgets.exe` (bekçi) görünür; onu da topla. İki senaryo ölçmek faydalı: her şey açık, ve yalnızca birkaç widget açık. Sonucu iki README'deki `~X MB` satırına yaz.
