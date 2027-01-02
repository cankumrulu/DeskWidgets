# Görsel rehberi

`docs` altındaki tüm görseller, gerçek WPF bileşenlerinin örnek veriyle çizilmesiyle üretilir (0.5.1 tasarımı). Arayüz değiştiğinde yeniden üret:

```powershell
dotnet run -c Release --project tests/DeskWidgets.Tests -- --demo tr C:\Temp\demo-tr
dotnet run -c Release --project tests/DeskWidgets.Tests -- --demo en C:\Temp\demo-en
```

Üretici (`tests/DeskWidgets.Tests/DemoRender.cs`) kare ve PNG dosyaları yazar; GIF, MP4 ve boyutlandırma FFmpeg ile yapılır.

| Dosya | Kaynak | Boyut |
|---|---|---|
| `desktop-demo-{tr,en}.gif` | `f000.png`–`f143.png`, 12 fps | 1120×630, 12 sn |
| `preview-{tr,en}.gif` (komut kutusu) | `c000.png`–`c119.png`, 10 fps | 960×548, 12 sn |
| `screenshots/desktop-{tr,en}.png` | `f000.png` | 1440×810 |
| `screenshots/calendar.png`, `command-palette.png` | Türkçe çıktıdaki aynı adlı dosyalar | — |
| `cover.png` | İngilizce çıktıdaki `cover.png` | 1774×887 |
| `social-preview.jpg`, `social-preview.png` | `cover.png` | 1774×887 (JPEG), 1280×640 |

- Sahne bir **örnek çalışma alanıdır**, ekran kaydı değildir. İmleç, odak moduna geçiş ve Dock'un gizlenmesi canlandırılmıştır; saat, hava, CPU/RAM/GPU ve müzik değerleri örnektir.
- Kullanıcı ayarları okunmaz, Dock penceresi açılmadığı için çalışan uygulamalar taranmaz. Standart Windows uygulamalarının yalnızca simgeleri okunur. Takvim görseli üretildiği günün tarihini gösterir.
- GitHub'ın **Settings → General → Social preview** ayarına `social-preview.jpg` ayrıca yüklenir; dosyayı depoya eklemek paylaşım önizlemesini değiştirmez.

All images under `docs` are rendered from the real WPF components with sample data; they are a staged workspace, not a screen recording.

İleride canlı Windows masaüstü kaydı ve paylaşım kartı için aşağıdaki adlar kullanılabilir. Mevcut olmayan dosyalar README'ye eklenmez:

| Dosya | Boyut | Nerede görünür |
|---|---|---|
| `docs/preview.gif` | 960×540, en çok 8 MB | README'nin üstü |
| `docs/social-preview.jpg` | 1774×887, 1 MB altında | Hazır paylaşım kartı; GitHub ayarına ayrıca yüklenmeli |

## Çekimden önce

- Kişisel her şeyi kapat: mesajlaşma uygulamaları, e-posta, tarayıcı sekmeleri, bildirimler (Windows "Rahatsız etmeyin").
- Takvim bağlantını, isteğe bağlı kota yazılarını (Widget paneli → Genel → Üst çubukta göster) ve pano geçmişindeki eski kayıtları gizle ya da temizle.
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
