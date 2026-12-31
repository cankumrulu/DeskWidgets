# Interface languages / Arayüz dilleri

Current working source supports Turkish (`tr`, default) and English (`en`). Choose **Widget panel → General → Interface language**, then **Apply language and restart**. The normal application exit waits for Shelf cancellation and saves widget state; ongoing transfers are stopped safely. Existing installations and user content are preserved. These changes are not included in the published 0.3.0 ZIP.

Güncel çalışma kaynaklarında Türkçe (`tr`, varsayılan) ve İngilizce (`en`) desteklenir. **Widget paneli → Genel → Arayüz dili** bölümünden seçip **Dili uygula ve yeniden başlat** düğmesine bas. Normal kapanış raf aktarımının güvenli iptalini bekler ve widget durumunu kaydeder. Mevcut ayarlar ve kişisel içerikler korunur. Bu geliştirme yayımlanmış 0.3.0 ZIP paketine dahil değildir.

`AppSettings.Language` persists the preference. Missing/unsupported values fall back to Turkish. Appearance backups include it; an older backup without this field keeps the current preference. Localization is applied before windows and services are created. Numeric parsing culture, stored type IDs, shortcut IDs and command references remain unchanged. English command prefixes and reminder days are additive aliases; existing Turkish syntax still works.

`Core/Localization.cs` provides `L.T("Turkish source")`, `L.T(source, context)` for ambiguous labels, and `L.F($"Template {value}")` for UI formatting. `Localization/en.json` is embedded in the main assembly, also in single-file builds. Turkish uses the source text without loading the English dictionary. `LocExtension` handles static XAML labels. Static widget/theme/tour definitions retain original strings and translate their display properties when read, so backup validation cannot freeze them in the wrong language.

Translate presentation text explicitly. Never pass editable content, clipboard contents, file paths, application names, saved user labels or persisted identifiers through the translator. Use `L.F` for templates so inserted values stay intact. Native Windows dialogs and external app/calendar/file names follow Windows or their source language. New strings fall back to their Turkish source until an English entry is added. No localization package, service, network call or background timer is added.

Validation commands:

```powershell
dotnet build DeskWidgets.sln -c Release
dotnet run --project tests/DeskWidgets.Tests -c Release --no-build
dotnet run --project tests/DeskWidgets.Tests -c Release --no-build -- --language-ui tr publish/localization-ui/tr
dotnet run --project tests/DeskWidgets.Tests -c Release --no-build -- --language-ui en publish/localization-ui/en
```

UI tests use isolated temporary settings, never the user's settings file. They verify navigation, appearance, XAML widget labels, onboarding, quotas, unchanged editable/clipboard text, and saving before the normal restart request. State tests check culture isolation, all catalog format placeholders, settings persistence and old-backup compatibility. The target remains Windows 10 (17763+) / Windows 11; physical Windows 10 and mixed-monitor/DPI checks remain separate manual verification.
