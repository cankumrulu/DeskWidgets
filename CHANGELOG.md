# Changelog / Değişiklikler

[English](README.md) · [Türkçe](README.tr.md)

## [0.5.1](https://github.com/cankumrulu/DeskWidgets/releases/tag/v0.5.1) — 2027-01-02

- Redesigned installer with options for start with Windows, desktop shortcut and video tools; installs WebView2 if missing. / Yenilenen kurulum ekranı: Windows ile başlat, masaüstü kısayolu ve video araçları seçenekleri; eksikse WebView2 kurulur.

## [0.5.0](https://github.com/cankumrulu/DeskWidgets/releases/tag/v0.5.0) — 2027-01-02

| English | Türkçe |
|---|---|
| Phone transfer over QR in both directions: files, folders (as ZIP), text and links; optional Explorer “Send to” entry | QR ile iki yönlü telefon aktarımı: dosya, klasör (ZIP), metin ve bağlantı; isteğe bağlı Gezgin “Gönder” girişi |
| Focus mode, cinematic desktop and keyboard window placement | Odak modu, sinematik masaüstü ve kısayolla pencere yerleştirme |
| Battery levels for wireless mice, headsets and other peripherals (most readers are experimental) | Kablosuz fare, kulaklık ve diğer çevre birimlerinin pil düzeyi (okuyucuların çoğu deneysel) |
| Glass themes, optional accent from the wallpaper, redesigned widgets, new Calendar widget and widget sizes | Cam temalar, duvar kâğıdından isteğe bağlı renk, yenilenen widget'lar, yeni Takvim widget'ı ve widget boyutları |
| Top-bar activity island with single-line live lyrics; customisable control centre with a volume mixer and audio output choice | Üst çubukta etkinlik adası ve tek satır canlı söz; ses karıştırıcısı ve çıkış seçimi olan, düzenlenebilir denetim merkezi |
| More conversions: Office ↔ PDF, audio, MP4 and ZIP | Daha fazla dönüştürme: Office ↔ PDF, ses, MP4 ve ZIP |
| Single EXE setup that fetches what it needs, with an updater | Gerekenleri kendisi indiren tek EXE kurulum ve güncelleyici |
| Lower idle processor use; the chosen static wallpaper is restored at startup if it was reverted | Boşta daha az işlemci kullanımı; seçili durağan duvar kâğıdı eskiye dönmüşse açılışta geri konur |
| Welcome tour covers the new features | Karşılama turu yeni özellikleri anlatıyor |

## [0.4.0](https://github.com/cankumrulu/DeskWidgets/releases/tag/v0.4.0) — 2026-12-31

- Keep awake now also suppresses the screen saver temporarily; a helper restores its prior state even after an app crash. Native failures no longer leave the toggle falsely enabled. / Uyanık tut artık ekran koruyucuyu da geçici olarak engeller; uygulama çökse bile yardımcı süreç önceki durumu geri yükler. Windows hatasında düğme yanlışlıkla açık görünmez.
- Downloader link inspection/copying, explicit stream selection, frame/document-scoped expiring cache, duplicate-job protection and clearer failed-link editing. / İndiricide bağlantı kontrolü/kopyalama, akış seçimi, çerçeve/belge bazlı süreli önbellek, yinelenen iş koruması ve anlaşılır bağlantı düzenleme.
- Fix full video URL handoff from the browser extension, including YouTube Shorts and SPA navigation; reject homepage-only requests and show the supplied URL in Downloader. / Eklentiden tam video bağlantısı aktarımı, Shorts ve sayfa içi geçişler düzeltildi; ana sayfa adresleri engellenir ve gönderilen bağlantı İndirici'de görünür. [Details / Ayrıntılar](docs/DOWNLOADER-LINKS.md)
- Named application workspaces remember window displays, relative positions/sizes and maximised state. Restore existing windows, optionally launch closed apps, update layouts and cancel restoration. Access through Layouts, tray/top-bar menus and searchable/favouritable commands. / Uygulama çalışma alanları pencere ekranlarını, göreli konum/boyutları ve büyütülmüş durumu hatırlar. Düzenler, tepsi/üst çubuk menüsü ve komut kutusundan açılır; ilerleme, iptal ve eksik ekran için ana ekrana dönüş desteklenir. [Details / Ayrıntılar](docs/WORKSPACES.md)
- Turkish/English interface selection in Widget panel → General; apply with a normal restart. Existing installations remain Turkish. Notes, files and stored command identifiers are preserved. / Widget paneli → Genel bölümünde Türkçe/İngilizce arayüz seçimi; normal yeniden başlatmayla uygulanır. Mevcut kurulumlar Türkçe kalır; notlar, dosyalar ve kayıtlı komut kimlikleri korunur.
- Language-aware dates, quota labels and countdowns; English command prefixes and reminder days alongside existing Turkish syntax. / Dile uygun tarih, kota ve kalan süre metinleri; mevcut Türkçe sözdizimine ek İngilizce komut başlangıçları ve hatırlatıcı günleri.
- Language preference participates in appearance backups; older backups retain the current preference. Windows 10 target and dependencies are unchanged. / Dil tercihi görünüm yedeklerine dahil; eski yedekler mevcut tercihi korur. Windows 10 hedefi ve bağımlılıklar korunur.

- Local wallpaper imports, GPU playback for compatible videos, compact file indexing and private RAM reporting with WebView2 hosts. / Yerel duvar kâğıdı aktarımı, uyumlu videolarda GPU oynatma, daha az yer kullanan dosya dizini ve WebView2 uygulamalarını gösteren özel RAM ölçümü.

## [0.3.0](https://github.com/cankumrulu/DeskWidgets/releases/tag/v0.3.0) — 2026-12-24

**Available now / Yayımlandı:** Windows x64 package, English/Turkish release notes and SHA-256 checksums. / Windows x64 paketi, İngilizce/Türkçe sürüm notları ve SHA-256 özeti.

| English | Türkçe |
|---|---|
| Separate Dock/top-bar monitor selection and DPI-aware placement | Dock/üst çubuk için ayrı ekran seçimi ve DPI uyumlu yerleşim |
| Shelf transfer progress, estimated time, cancellation and error details | Raf aktarım ilerlemesi, kalan süre, iptal ve hata ayrıntıları |
| Selective settings export/import, automatic local backups and rollback backups | Seçmeli ayar dışa/içe aktarımı, otomatik yerel ve geri dönüş yedekleri |
| Dock magnification, show/hide delay, bottom gap and background-app controls | Dock büyümesi, görünme/gizlenme gecikmesi, alt boşluk ve arka plan uygulama ayarları |
| Command favorites, recent items, aliases and app/folder launch groups | Komut favorileri, son kullanılanlar, takma adlar ve uygulama/klasör açılış grupları |
| Top-bar overflow menu and clearer quota freshness, connection and reset information | Üst çubuk taşma menüsü ve daha anlaşılır kota bağlantı, güncellik ve yenilenme bilgileri |
| One shared clipboard source for panel/widget; optional DPAPI-encrypted pins, retention limits and app/type exclusions | Panel/widget için ortak pano; isteğe bağlı DPAPI şifreli sabitler, saklama sınırları ve tür/uygulama istisnaları |
| Updated English/Turkish product guides, screenshots and issue forms | Yenilenen İngilizce/Türkçe ürün rehberleri, ekran görüntüleri ve bildirim formları |

**Validation / Doğrulama:** 407 automated checks and targeted WPF flows passed before the presentation/version update. Physical Windows 10 and mixed-DPI/multiple-monitor validation remain open. / Tanıtım ve sürüm güncellemesi öncesinde 407 otomatik kontrol ve ilgili WPF akışları geçti. Fiziksel Windows 10 ve karma DPI/çoklu monitör doğrulaması açık.

## [0.2.3](https://github.com/cankumrulu/DeskWidgets/releases/tag/v0.2.3) — 2026-12-22

- Windows 10 Store-app icons use the unplated artwork where available. / Windows 10 mağaza uygulaması simgelerinde varsa zeminsiz çizim kullanılır.
- Hide the unsupported Live Captions control on Windows 10; keep it on Windows 11. / Windows 10'da desteklenmeyen Canlı altyazı kontrolü gizlenir; Windows 11'de kalır.

[Earlier releases / Önceki sürümler](https://github.com/cankumrulu/DeskWidgets/releases)
