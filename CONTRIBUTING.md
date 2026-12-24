# Contributing / Katkıda bulunma

Thanks for helping improve DeskWidgets. Bug reports and feature requests are welcome in **English or Turkish**.

DeskWidgets'i geliştirmeye yardımcı olduğun için teşekkürler. Hata ve özellik bildirimlerini **Türkçe veya İngilizce** gönderebilirsin.

## Before you report / Bildirmeden önce

- Include the release version or source commit, Windows version, and steps to reproduce. / Sürüm veya kaynak commit'i, Windows sürümü ve tekrar adımlarını ekle.
- For display issues, include monitor count and scaling. / Görünüm sorunlarında ekran sayısını ve ölçeklendirmeyi belirt.
- Remove clipboard contents, private calendar URLs, tokens and personal information from logs/screenshots. / Günlük ve görüntülerden pano içeriklerini, gizli takvim adreslerini, belirteçleri ve kişisel bilgileri çıkar.
- [Report a bug or suggest a feature / Hata bildir veya özellik öner](https://github.com/cankumrulu/DeskWidgets/issues/new/choose).

## Build and test

Use Windows 10 1809+ or Windows 11 with the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). Run from the repository root:

Windows 10 1809+ veya Windows 11 ve .NET 8 SDK gerekir. Depo kökünden çalıştır:

```powershell
dotnet build DeskWidgets.sln
dotnet run --project tests/DeskWidgets.Tests
dotnet run --project src/DeskWidgets
```

The tests use temporary fixtures; some Windows checks create windows and use a temporary startup-registry entry. Do not paste real secrets into test fixtures. The application itself records clipboard updates when clipboard history is enabled.

Testler geçici veriler kullanır; bazı Windows kontrolleri pencere açar ve geçici başlangıç kayıt defteri girdisi kullanır. Testlere gerçek gizli içerik koyma. Uygulamanın kendisi, pano geçmişi açıksa pano güncellemelerini kaydeder.

## Package / Paketle

```powershell
.\publish.ps1
```

This creates a self-contained Windows x64 executable and ZIP in `publish/`. It **does not publish a GitHub Release**. / `publish/` altında .NET içeren Windows x64 exe ve ZIP oluşturur; **GitHub Release yayımlamaz**.

## Changes / Değişiklikler

- Keep Windows 10 compatibility and respect disabled components. / Windows 10 uyumluluğunu ve kapalı bileşen tercihlerini koru.
- Use example data for clipboard, calendar and UI tests. / Pano, takvim ve arayüz testlerinde örnek veri kullan.
- Add checks for changed behaviour and explain what was actually verified. / Değişen davranış için kontrol ekle; gerçekten doğruladıklarını belirt.
- Never report physical Windows/DPI checks as passed based only on geometry tests. / Geometri testlerini fiziksel Windows/DPI testi gibi raporlama.
- For UI demonstrations, follow the [asset guide](docs/ASSET_GUIDE.md). / Arayüz gösterimleri için görsel rehberini takip et.

[Detailed English guide](docs/FEATURES.md) · [Ayrıntılı Türkçe rehber](docs/FEATURES.tr.md) · [MIT license](LICENSE)
