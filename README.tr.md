<div align="center">

[English](README.md) · **Türkçe**

# DeskWidgets

[![DeskWidgets — Masaüstün, senin düzenin. Dock, üst çubuk, saat, hava durumu, not ve görevler örnek bir çalışma alanında](docs/cover.png)](https://github.com/cankumrulu/DeskWidgets/releases/latest)

### Windows masaüstünü daha kullanışlı hale getir.

Uygulamalarını aç. Kopyaladığını bul. Dosyalarını taşı. Önemli bilgileri gör.<br>
**Widget'lar, Dock, üst çubuk ve günlük araçlar — yalnızca ihtiyacın olanları kullan.**

[![Windows 10 ve 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4)](https://github.com/cankumrulu/DeskWidgets/releases/latest)
[![Son sürüm](https://img.shields.io/github/v/release/cankumrulu/DeskWidgets)](https://github.com/cankumrulu/DeskWidgets/releases/latest)
[![GitHub sürüm dosyası indirmeleri](https://img.shields.io/github/downloads/cankumrulu/DeskWidgets/total?label=indirmeler&color=1DB954)](https://github.com/cankumrulu/DeskWidgets/releases)
[![MIT lisansı](https://img.shields.io/badge/Lisans-MIT-1DB954)](LICENSE)
[![WPF ile geliştirildi](https://img.shields.io/badge/WPF-.NET%208-512BD4)](#geliştiriciler-için)

[![Windows için indir](https://img.shields.io/badge/Windows%20i%C3%A7in%20indir-x64%20ZIP-1DB954?style=for-the-badge)](https://github.com/cankumrulu/DeskWidgets/releases/latest)

[Doğrudan ZIP · v0.3.0](https://github.com/cankumrulu/DeskWidgets/releases/download/v0.3.0/DeskWidgets-0.3.0-win-x64.zip) · [Sürüm notları](https://github.com/cankumrulu/DeskWidgets/releases/latest) · [SHA-256](https://github.com/cankumrulu/DeskWidgets/releases/download/v0.3.0/SHA256SUMS.txt) · [Hata bildir](https://github.com/cankumrulu/DeskWidgets/issues/new/choose)

Ücretsiz ve açık kaynak · Windows 10/11 · .NET indirme paketine dahil<br>
**Uygulama arayüzü Türkçe. Belgeler Türkçe ve İngilizce.**

</div>

Güncel kaynak kodda **Widget paneli → Genel → Arayüz dili** bölümünden **Türkçe / English** seçilebilir. “Dili uygula ve yeniden başlat” ile tüm arayüze uygulanır. Yukarıdaki yayımlanmış 0.3.0 ZIP paketi Türkçe kalır; bu geliştirme [henüz yayımlanmadı](CHANGELOG.md#unreleased--henüz-yayımlanmadı).

Güncel kaynakta ayrıca pencere ekranlarını, konumlarını ve boyutlarını saklayan **uygulama çalışma alanları** var: **Widget paneli → Düzenler → Çalışma alanlarını yönet**. [Kullanım ve sınırlar](docs/WORKSPACES.md). Yayımlanmış ZIP paketine henüz dahil değildir.

> **0.3.0 yenilikleri:** komut favorileri ve açılış grupları, Raf ilerleme/iptal desteği, ayar yedekleri, daha esnek Dock ve pano gizlilik ayarları. **Hepsi Windows indirme paketine dahil.** [Sürüm notlarını oku →](https://github.com/cankumrulu/DeskWidgets/releases/tag/v0.3.0)

## Arayüze göz at

**Dock, üst çubuk ve dört widget — 12 saniyede bir arada.** Dock büyümesini, bir görevin tamamlanmasını ve not widget’ının yer değiştirmesini gör. Gerçek WPF bileşenleri ve örnek verilerle hazırlanmış bir masaüstü düzenidir.

![DeskWidgets örnek masaüstü: üst çubuk, büyüyen Dock, saat, hava durumu, not ve yapılacaklar widget’ları](docs/desktop-demo-tr.gif)

[Sessiz masaüstü MP4’ünü izle / duraklat ve sar](https://github.com/cankumrulu/DeskWidgets/releases/download/v0.3.0/DeskWidgets-desktop-demo-tr.mp4) · [English demo](README.md#take-a-look)

<details>
<summary><b>Komut kutusu demosu: favoriler, hesaplama ve çalışma alanı komutları</b></summary>

Favorileri, canlı hesaplamayı ve kayıtlı çalışma alanı komutunu **12 saniyede** gör. Gerçek WPF komut kutusundan örnek verilerle alındı; hiçbir uygulama veya dosya açılmaz.

![DeskWidgets demosu: favoriler, 250*18% yazarak 45 hesaplama ve uygulama-klasör açılış grubunu bulma](docs/preview-tr.gif)

[Sessiz MP4'ü izle / duraklat ve sar](https://github.com/cankumrulu/DeskWidgets/releases/download/v0.3.0/DeskWidgets-demo-tr.mp4) · [English demo](README.md#take-a-look) · Durağan ekran görüntüleri aşağıda.

</details>

<details>
<summary><b>Durağan görüntüleri tercih ediyorsan: masaüstü, takvim ve komut kutusu</b></summary>

![Örnek masaüstünün durağan görünümü: Dock, üst çubuk ve dört widget bir arada](docs/screenshots/desktop-tr.png)

<table>
<tr>
<td width="50%" valign="top"><b>Gününü göz önünde tut</b><br><br><img src="docs/screenshots/calendar.png" alt="DeskWidgets takvim paneli: ay görünümü, hatırlatıcı ve takvim bağlantısı kontrolleri" width="420"></td>
<td width="50%" valign="top"><b>Araçlara klavyeden ulaş</b><br><br><img src="docs/screenshots/command-palette.png" alt="DeskWidgets komut kutusu: örnek favori, birlikte açma komutu, hesap makinesi ve hızlı komutlar" width="420"><br><sub>Favoriler ve birlikte açma komutları 0.3.0 paketine dahildir.</sub></td>
</tr>
</table>

</details>

## Neden DeskWidgets?

Saat, müzik, notlar, kopyaladığın içerikler ve hızlı araçlar için sürekli farklı pencereler açman gerekmesin. DeskWidgets bunları masaüstünde ve bir klavye kısayolu uzağında toplar.

- **Masaüstün işe yarasın.** Saat, hava, müzik kontrolleri, notlar, görevler ve sistem bilgileri gözünün önünde olsun.
- **Günlük işlere daha hızlı ulaş.** Uygulama aç, hesap yap, ekranın bir bölümünü yakala veya OCR ile yazıyı kopyala.
- **Dosya işlerini kolaylaştır.** Dosyaları geçici Raf'ta topla; kopyala, taşı, önizle veya dönüştür.
- **Kendi düzenini kur.** Renkleri, yazı tipini, saydamlığı ve yerleşimi seç. Sadece widget kullan, Dock'u aç veya istemediğin parçaları kapat.
- **Bilgisayarında ne olduğunu gör.** Çalışan programlara ve ekran sürene aynı çalışma alanından ulaş.

**Kimler için?** Masaüstünü kişiselleştirenler, gün boyunca uygulamalar arasında geçiş yapanlar, metin ve dosyalarla çalışanlar, işlerini klavye kısayollarıyla hızlandırmak isteyenler için.

## Neler yapabilirsin?

| Yapmak istediğin | Kullanacağın araç |
|---|---|
| Uygulama açmak, `250*18%` hesaplamak veya hatırlatıcı eklemek | **Komut kutusu** · `Ctrl+Alt+K` |
| Daha önce kopyaladığın bir şeyi yeniden bulmak | **Pano geçmişi** · `Ctrl+Alt+V` |
| Dosyaları taşımadan önce tek yerde toplamak | **Raf** · `Ctrl+Alt+R` |
| Müzik, takvim, pano ve sistem araçları arasında geçmek | **Üst panel** · `Ctrl+Alt+P` |
| Ekran görüntüsü almak veya ekrandaki yazıyı kopyalamak | **Ekran görüntüsü** · `Ctrl+Alt+X` / **OCR** · `Ctrl+Alt+O` |
| Dosyayı açmadan içine bakmak | Gezgin'de veya masaüstünde seç, **Space**'e bas |
| Düzenini görünür ve ulaşılabilir tutmak | **Widget'lar, Dock ve üst çubuk** |

Kısayollar **Widget paneli → Kısayollar** bölümünden değiştirilebilir veya kapatılabilir. Bazı özellikler uygun Windows dil desteği, donanım veya bağlı hizmet gerektirir; ayrıntılar [özellik rehberinde](docs/FEATURES.tr.md).

## İndir ve başla

1. [Releases](https://github.com/cankumrulu/DeskWidgets/releases/latest) sayfasından **Windows x64 ZIP** paketini indir veya [doğrudan v0.3.0 bağlantısını](https://github.com/cankumrulu/DeskWidgets/releases/download/v0.3.0/DeskWidgets-0.3.0-win-x64.zip) kullan. `DeskWidgets-…-win-x64.zip` dosyasını seç; **Source code** arşivi hazır uygulama değildir.
2. **ZIP'in tamamını bir klasöre çıkar.** Kurulumu arşivin içinden çalıştırma.
3. **`Kur.cmd` dosyasını aç.** Normal kurulum için yönetici izni veya ayrıca .NET kurulumu gerekmez.

Uygulama `%LocalAppData%\Programs\DeskWidgets` altına kurulur. İlk kullanım turunu takip et; ardından widget panelinden yalnızca istediğin parçaları açık bırak. Güncellemeden önce aktarımların bitmesini bekleyip uygulamadan normal şekilde çık; ardından yeni paketi çıkarıp `Kur.cmd` dosyasını yeniden çalıştır. `Kaldir.cmd` uygulamayı kaldırır, kayıtlı ayarlarını korur.

<details>
<summary><b>Windows uyarı gösteriyorsa veya kurulum çalışmıyorsa</b></summary>

Uygulama henüz dijital olarak imzalı değil; Windows SmartScreen uyarı gösterebilir. Çalıştırmaya karar vermeden önce paketi bu deponun resmi Releases sayfasından indirdiğini kontrol et. Devam etmeyi seçersen **Ek bilgi → Yine de çalıştır** seçeneği görünebilir. Windows güvenlik korumalarını kapatma.

`Kur.cmd`, `DeskWidgets.exe` dosyasını bulamıyorsa önce tüm dosyaları çıkar. Bir kısayol başka bir uygulamayla çakışıyorsa **Widget paneli → Kısayollar** üzerinden değiştir. Sorun sürerse Windows ve DeskWidgets sürümünü belirterek [kurulum sorunu bildir](https://github.com/cankumrulu/DeskWidgets/issues/new/choose).

</details>

## Günlük araçların, tek çalışma alanında

<details open>
<summary><b>Araçları keşfet</b></summary>

- **Widget'lar:** saat/tarih, hava, müzik ve şarkı sözleri, CPU/RAM, not, yapılacaklar, zamanlayıcı/Pomodoro, hızlı başlat, pano, döviz ve masaüstü dosya düzenleme.
- **Dock ve Başlat paneli:** sabitlenen uygulamalar, pencere önizlemeleri, arama, uygulama grupları ve isteğe bağlı görev çubuğu/Windows tuşu entegrasyonu.
- **Ekran ve dosya araçları:** ekran görüntüsü, OCR, renk seçici, ekran parçası iğneleme, Space önizleme, resim dönüştürme ve PDF araçları.
- **Günlük görünüm:** takvim bağlantıları, hatırlatıcılar, ekran süresi hedefleri, çalışan uygulamalar ve başlangıç yönetimi.
- **Kişiselleştirme:** koyu/açık görünüm, özel vurgu ve kart renkleri, yazı tipi, boyut, saydamlık ve kaydedilen düzenler.
- **İsteğe bağlı ek araçlar:** duvar kâğıtları, desteklenen video/ses indirmeleri ve tarayıcı eklentisi. Yalnızca indirme hakkın olan içerikleri kaydet.

[Tüm özellikler ve gizlilik ayrıntıları →](docs/FEATURES.tr.md)

</details>

### 0.3.0 ile neler geldi?

Bu yenilikler **0.3.0 Windows indirme paketine dahildir**:

| Yenilik | Ne işine yarar? |
|---|---|
| Ekrana göre yerleşim | Dock ve üst çubuğa ayrı ekran seç; ekran çıkarılmasına ve DPI ölçeğine göre yerleşimi koru |
| Raf ilerleme ve iptal desteği | Aktarımı, kalan süreyi ve hataları gör; gerektiğinde iptal et |
| Ayar yedekleri | Seçtiğin ayarları dışa aktar; otomatik yerel yedekleri ve önceki düzenini geri yükle |
| Dock davranış ayarları | Büyümeyi, gecikmeleri ve alt boşluğu ayarla; arka plan uygulamalarını ayırt et |
| Kişisel komutlar | Favoriler, son kullanılanlar, takma adlar ve uygulama/klasör açılış grupları oluştur |
| Uyarlanan üst çubuk ve kota kartları | Taşma menüsünden araçlara ulaş; isteğe bağlı kota bağlantısını ve yenilenme saatini gör |
| Pano gizlilik kontrolleri | Saklama sınırları ve hariç uygulamalar seç; kalıcı sabitleri istersen Windows hesabına bağlı şifreli sakla |

[Sürüm notları](https://github.com/cankumrulu/DeskWidgets/releases/tag/v0.3.0) · [Güncel kaynağı derle](CONTRIBUTING.md#build-and-test) · [Sonraki adımlar](ROADMAP.md)

## Kontrol sende

- **Parçaları ayrı kapatabilirsin.** Widget kaldırıldığında o widget durur; Dock ve üst çubuk tepsi menüsünden yönetilir. Pano kaydı, ekran süresi ve Space önizleme ayrı kapatılır.
- **Çalışma alanı verilerin bilgisayarında kalır.** Ayarlar ve yerel kayıtlar bilgisayarında saklanır. Pano varsayılan olarak bellektedir; isteğe bağlı şifreli kalıcı sabitler **0.3.0** ile kullanılabilir.
- **Çevrimiçi özelliklerin amacı belli.** Hava, şarkı sözü, döviz, takvim, kota sorgusu, web araması ve isteğe bağlı indirme araçları ilgili hizmetlerle bağlantı kurar. [Adresler ve ayrıntılar](docs/FEATURES.tr.md#gizlilik-ve-ağ-bağlantıları).
- **Mevcut düzenini koruyabilirsin.** Önce birkaç özelliği aç, işine yarayanları kullanmaya devam et.

## Kısa cevaplar

**Uygulama İngilizce mi?** Henüz değil. Belgeler iki dilde; uygulamanın arayüzü ve kurulum dosyalarının adları Türkçe.

**Hangi Windows sürümleri?** Proje Windows 10 1809+ ve Windows 11'i hedefler. Hazır paket **x64** mimarisindedir. Yeni geliştirmeler için fiziksel Windows 10 ve karma DPI/çoklu monitör kontrolleri henüz tamamlanmadı.

**Windows görev çubuğunu değiştirmek zorunda mıyım?** Hayır. Gizleme seçeneğini açmadığın sürece mevcut görev çubuğunla birlikte kullanabilirsin.

**Ne kadar RAM harcar?** Açtığın bileşenlere ve içeriğe bağlıdır; her bilgisayar için tek bir RAM/CPU değeri vaat etmiyoruz. Kullanmadığın bileşenleri kapatabilirsin. Katkıda bulunmak istersen [ölçüm rehberi](docs/ASSET_GUIDE.md) mevcut.

## DeskWidgets'in büyümesine katkı sağla

Masaüstünü daha kullanışlı hale getiriyorsa **[depoya yıldız ver](https://github.com/cankumrulu/DeskWidgets)**; daha fazla kişinin keşfetmesine yardımcı ol. İndirme bağlantısını işine yarayacak biriyle paylaş, [tekrarlanabilir bir hata bildir](https://github.com/cankumrulu/DeskWidgets/issues/new/choose) veya [iyileştirmek istediğin bir iş akışını öner](https://github.com/cankumrulu/DeskWidgets/issues/new/choose).

## Geliştiriciler için

**C# / WPF / .NET 8**. Güncel kaynakta **407 otomatik kontrol** ve ilgili WPF akışları geçti; bu, her donanım/Windows birleşiminin doğrulandığı anlamına gelmez. [Derleme ve katkı rehberi](CONTRIBUTING.md), [sürüm değişiklikleri](CHANGELOG.md) ve [yol haritası](ROADMAP.md) üzerinden devam edebilirsin.

**Lisans:** [MIT](LICENSE). Birlikte kullanılan kütüphanelerin, [GuideLine.WPF](src/ThirdParty/GuideLine/LICENSE) dahil, kendi lisansları geçerlidir.
