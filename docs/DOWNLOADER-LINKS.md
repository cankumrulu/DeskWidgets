# Browser download links / Tarayıcı video bağlantıları

The current source fixes extension requests that incorrectly sent a site homepage instead of the selected video. / Güncel kaynak, seçilen video yerine sitenin ana sayfasını gönderen eklenti hatasını düzeltir.

- The content script reads `location.href` and the selected player again at click time. Shorts/reel/article links are resolved within the selected video's card. Multiple ambiguous links produce an explanation rather than a guessed download. / Tıklama anında güncel adres ve oynatıcı okunur; belirsiz bağlantı seçilmez.
- The service worker reads the latest tab URL as a compatibility fallback for older content scripts. Full query parameters are retained, including video IDs that are not the first query parameter. Generic direct streams retain their signed query and referer. SPA navigation clears old captured-stream entries. / Sayfa içi geçişlerde güncel sekme adresi kullanılır; sorgu parametreleri korunur.
- Only the visible area of a video counts when choosing the largest player. Offscreen and hidden players do not win over the selected Shorts video. / Görünür video alanına göre seçim yapılır.
- YouTube home/feed/playlist-only URLs are rejected by the worker, native messaging parser, floating button, input form and download runner. The input form shows the full URL supplied by the extension. / Ana sayfa/liste adresleri bütün giriş yollarında engellenir ve tam bağlantı indirici kutusunda gösterilir.
- Browser permissions, extension identity and version numbers are unchanged. The added `video-links.js` is packaged with the existing embedded extension resources. / Yeni izin veya sürüm değişikliği yoktur.

For an already loaded unpacked extension, updating its files requires **Reload** on `opera://extensions` / `chrome://extensions` / `edge://extensions`, followed by refreshing existing video pages. Restarting DeskWidgets alone does not replace a content script already injected into a browser tab. / Yüklü eklentinin dosyaları güncellendikten sonra Eklentiler sayfasında **Yeniden yükle**, ardından açık video sekmesinde yenileme gerekir.

## Link inspection and recovery / Bağlantı kontrolü ve kurtarma

- Open the arrow menu → **Bağlantıyı kontrol et** to inspect and copy the full URL without starting a download. / Ok menüsü → **Bağlantıyı kontrol et**, indirme başlatmadan tam URL'yi gösterir ve kopyalatır.
- Downloads first inspect the selected player. If the player changes while checking, the request stops. YouTube player IDs also work when the card has no anchor. / Ön kontrol sırasında video değişirse indirme gönderilmez; bağlantısız YouTube kartlarında oynatıcı kimliği kullanılır.
- Captured streams belong to their frame/document, expire after ten minutes and are bounded to sixty entries per tab. Navigation clears affected entries. Multiple streams produce a chooser; they are never silently guessed or borrowed from a different iframe. Signed queries are preserved. / Akışlar çerçeve/belge bazında tutulur; on dakikada eskir, sekme başına altmış kayıtla sınırlanır. Belirsiz akışlar seçime sunulur.
- New content scripts require protocol 2 for inspection; an old worker produces a reload instruction. Native messaging has a timeout and error explanation. Repeated clicks are blocked in flight; exact matching active jobs are not duplicated in the app. / Eski eklenti çalışanı için yeniden yükleme uyarısı, bağlantı hataları için açıklama ve yinelenen işler için koruma bulunur.
- Failed native jobs offer **Edit link / Bağlantıyı düzenle**, preserve the complete URL and explain how to replace an expired or incorrect link. / Başarısız işlerde tam URL düzenlemeye alınır ve yeniden deneme yönergesi gösterilir.
- Hidden tabs stop overlay polling; scroll/resize positioning is coalesced into animation frames. Reduced-motion preferences are respected. / Gizli sekmelerde tarama durur; hareket azaltma tercihi desteklenir.

Tests use the actual worker and content script with isolated browser/DOM stubs, plus real WPF windows. They do not establish that every live site works. Protected, login-dependent or expired streams can still be unavailable; no DRM, cookie extraction or authentication bypass is added. Physical Windows 10 and live Opera-site verification remain manual.

Validation uses synthetic URLs, mocked DOM cards and the actual service-worker script with a fake native messaging endpoint. Native tests verify complete URLs, protocol independence from UI language, and rejection before an external download process starts. WPF tests check the displayed URL and translated error in Turkish/English. No video, audio, browser cookies or copyrighted media are downloaded by these tests.

```powershell
node --test tests/BrowserExtension.Tests.cjs
dotnet run --project tests/DeskWidgets.Tests -c Release --no-build
dotnet run --project tests/DeskWidgets.Tests -c Release --no-build -- --download-link-ui tr
dotnet run --project tests/DeskWidgets.Tests -c Release --no-build -- --download-link-ui en
```
