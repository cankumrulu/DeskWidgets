<div align="center">

**English** · [Türkçe](README.tr.md)

# DeskWidgets

[![DeskWidgets — Your desktop, your way. Dock, top bar, clock, weather, notes and tasks together in a sample workspace](docs/cover.png)](https://github.com/cankumrulu/DeskWidgets/releases/latest)

### Make your Windows desktop work for you.

Launch apps. Find copied text. Move files. See what matters.<br>
**Widgets, a Dock, a top bar and everyday tools — use only the parts you need.**

[![Windows 10 and 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4)](#download-and-get-started)
[![Latest release](https://img.shields.io/github/v/release/cankumrulu/DeskWidgets)](https://github.com/cankumrulu/DeskWidgets/releases/latest)
[![GitHub release downloads](https://img.shields.io/github/downloads/cankumrulu/DeskWidgets/total?label=downloads&color=1DB954)](https://github.com/cankumrulu/DeskWidgets/releases)
[![MIT license](https://img.shields.io/badge/License-MIT-1DB954)](LICENSE)
[![Built with WPF](https://img.shields.io/badge/Built%20with-WPF%20%2F%20.NET%208-512BD4)](#for-developers)

[![Download for Windows](https://img.shields.io/badge/Download%20for%20Windows-x64%20ZIP-1DB954?style=for-the-badge)](https://github.com/cankumrulu/DeskWidgets/releases/latest)

[Direct ZIP · v0.3.0](https://github.com/cankumrulu/DeskWidgets/releases/download/v0.3.0/DeskWidgets-0.3.0-win-x64.zip) · [Release notes](https://github.com/cankumrulu/DeskWidgets/releases/latest) · [SHA-256](https://github.com/cankumrulu/DeskWidgets/releases/download/v0.3.0/SHA256SUMS.txt) · [Report a bug](https://github.com/cankumrulu/DeskWidgets/issues/new/choose)

Free and open source · Windows 10/11 · .NET included in the download<br>
**App interface: Turkish. Documentation: English and Turkish.**

</div>

The current source also supports **Turkish / English** in **Widget panel → General → Interface language**. Apply and restart to use the selected language throughout the app. The published 0.3.0 ZIP above remains Turkish; this improvement is [not released yet](CHANGELOG.md#unreleased--henüz-yayımlanmadı).

Also in the current source: **application workspaces** that save window displays, positions and sizes. Open **Widget panel → Layouts → Manage workspaces**. [How workspaces work and their limits](docs/WORKSPACES.md). Not yet included in the published ZIP.

> **New in 0.3.0:** command favorites and launch groups, Shelf progress and cancellation, settings backups, a more flexible Dock and clipboard privacy controls. **All included in the Windows download.** [Read the release notes →](https://github.com/cankumrulu/DeskWidgets/releases/tag/v0.3.0)

## Take a look

**Dock, top bar and four widgets — together in 12 seconds.** Watch Dock magnification, a task being checked off and a note widget finding a new home. A staged workspace made with real WPF components and sample data; app labels are Turkish.

![DeskWidgets sample desktop with top bar, magnifying Dock, clock, weather, notes and to-do widgets](docs/desktop-demo-en.gif)

[Watch the silent desktop MP4 / pause and seek](https://github.com/cankumrulu/DeskWidgets/releases/download/v0.3.0/DeskWidgets-desktop-demo-en.mp4) · [Türkçe demo](README.tr.md#arayüze-göz-at)

<details>
<summary><b>See the command box demo: favorites, calculation and workspace commands</b></summary>

See favorites, live calculation and a saved workspace command in **12 seconds**. Captured from the real WPF command box with sample data; no apps or files are opened. The app UI is Turkish.

![DeskWidgets demo: favorites, typing 250*18% to calculate 45, then finding an app-and-folder launch group](docs/preview-en.gif)

[Watch the silent MP4 / pause and seek](https://github.com/cankumrulu/DeskWidgets/releases/download/v0.3.0/DeskWidgets-demo-en.mp4) · [Türkçe demo](README.tr.md#arayüze-göz-at) · Static screenshots below.

</details>

<details>
<summary><b>Prefer still images? See the desktop, calendar and command box</b></summary>

![Static view of the sample desktop, with the Dock, top bar and four widgets](docs/screenshots/desktop-en.png)

<table>
<tr>
<td width="50%" valign="top"><b>Keep your day in view</b><br><br><img src="docs/screenshots/calendar.png" alt="DeskWidgets calendar panel with month view, reminders and calendar connection controls" width="420"></td>
<td width="50%" valign="top"><b>Reach tools from the keyboard</b><br><br><img src="docs/screenshots/command-palette.png" alt="DeskWidgets command box showing a sample favorite, launch group, calculator and quick commands" width="420"><br><sub>Favorites and launch groups are included in 0.3.0.</sub></td>
</tr>
</table>

</details>

## Why try DeskWidgets?

Your clock, music, notes, copied items and quick tools do not need to live behind a collection of separate windows. DeskWidgets puts them on your desktop and within a keyboard shortcut.

- **Make your desktop useful.** Keep time, weather, media controls, notes, tasks and system information in view.
- **Reach everyday tools faster.** Launch an app, calculate a number, capture part of the screen or grab text with OCR.
- **Keep files moving.** Drop files onto a temporary Shelf, then copy, move, preview or convert them.
- **Make it your own.** Choose colours, fonts, opacity and layouts. Keep the Dock, use just widgets, or turn individual parts off.
- **See what is happening.** Check running apps and screen time from one workspace.

**A good fit if you** customise your desktop, switch between apps all day, work with copied text and files, or prefer keyboard shortcuts to hunting through menus.

## What can you do with it?

| When you want to… | Use… |
|---|---|
| Open an app, calculate `250*18%`, or set a reminder | **Command box** · `Ctrl+Alt+K` |
| Find an earlier copy without copying it again | **Clipboard history** · `Ctrl+Alt+V` |
| Collect files before moving them somewhere else | **Shelf** · `Ctrl+Alt+R` |
| Switch between music, calendar, clipboard and system tools | **Top panel** · `Ctrl+Alt+P` |
| Capture a region or copy text from the screen | **Screenshot** · `Ctrl+Alt+X` / **OCR** · `Ctrl+Alt+O` |
| Look inside a file before opening it | Select it in Explorer or on the desktop, then press **Space** |
| Keep your workspace visible and organised | **Desktop widgets, Dock and top bar** |

Shortcuts can be changed or disabled in **Widget paneli → Kısayollar**. Some capabilities need compatible Windows language support, hardware or connected services; see the [feature guide](docs/FEATURES.md).

## Download and get started

1. **Get the Windows x64 ZIP** from [Releases](https://github.com/cankumrulu/DeskWidgets/releases/latest), or use the [direct v0.3.0 download](https://github.com/cankumrulu/DeskWidgets/releases/download/v0.3.0/DeskWidgets-0.3.0-win-x64.zip). Choose the `DeskWidgets-…-win-x64.zip` asset, not GitHub's **Source code** archive.
2. **Extract the entire ZIP** to a folder. Do not run the installer from inside the archive.
3. **Open `Kur.cmd`** to install. No separate .NET installation or administrator rights are required for normal installation.

The app is installed under `%LocalAppData%\Programs\DeskWidgets`. Use the built-in tour, then open the widget panel and keep only what you want. Before updating, let transfers finish and exit DeskWidgets normally; then extract a newer release and run `Kur.cmd` again. `Kaldir.cmd` uninstalls the app and keeps saved settings.

<details>
<summary><b>Windows shows a warning, or installation does not work?</b></summary>

The executable is not code-signed yet, so Windows SmartScreen may show a warning. Check that you downloaded the ZIP from this repository's official Releases page before deciding whether to run it. If you choose to continue, Windows may offer **More info → Run anyway**. Do not disable Windows security protections.

If `Kur.cmd` cannot find `DeskWidgets.exe`, extract all files first. If a keyboard shortcut is taken by another app, change it in **Widget paneli → Kısayollar**. Still stuck? [Open an installation report](https://github.com/cankumrulu/DeskWidgets/issues/new/choose) with your Windows version and the release you downloaded.

</details>

## Your everyday toolbox

<details open>
<summary><b>Explore the toolbox</b></summary>

- **Widgets:** clock/date, weather, music controls and lyrics, CPU/RAM, notes, to-do, timer/Pomodoro, quick launch, clipboard, currency and desktop file sorting.
- **Dock and Start panel:** pinned apps, window previews, search, app groups and optional taskbar/Windows-key integration.
- **Screen and file tools:** screenshot, OCR, colour picker, pinned screen snippets, Space preview, image conversion and PDF tools.
- **Daily overview:** calendar connections, reminders, screen-time goals, running apps and startup management.
- **Personalisation:** dark/light appearance, custom accent and card colours, fonts, size, opacity and saved layouts.
- **Optional extras:** wallpapers, supported video/audio downloads and a browser extension. Only download content you are entitled to save.

[Full feature and privacy guide →](docs/FEATURES.md)

</details>

### What’s new in 0.3.0

These improvements are included in the **0.3.0 Windows download**:

| Improvement | What it lets you do |
|---|---|
| Monitor-aware placement | Choose separate Dock/top-bar screens; handle disconnected monitors and DPI-aware placement |
| Shelf progress and cancellation | Follow transfers, see remaining time, cancel and inspect errors |
| Settings backups | Export selected settings, keep automatic local backups and restore a previous setup |
| Dock behaviour controls | Adjust magnification, delays and bottom gap; distinguish background apps |
| Personal command library | Use favorites, recent items, aliases and app/folder launch groups |
| Adaptive top bar and quota cards | Reach overflow items; see optional quota connection state and reset times |
| Clipboard privacy controls | Choose retention and exclusions; opt into Windows-account-encrypted persistent pins |

[Release notes](https://github.com/cankumrulu/DeskWidgets/releases/tag/v0.3.0) · [Build the current source](CONTRIBUTING.md#build-and-test) · [Planned next steps](ROADMAP.md)

## You stay in control

- **Individual parts can be switched off.** Widget removal stops that widget; the tray menu controls the Dock and top bar. Clipboard recording, screen-time tracking and Space preview can be disabled separately.
- **Your workspace data stays local.** Settings and local records live on your PC. Clipboard history is memory-only by default; optional encrypted pins are available in **0.3.0**.
- **Online features have a purpose.** Weather, lyrics, currency, calendar feeds, quota checks, web searches and optional download tools contact their respective services. [See destinations and details](docs/FEATURES.md#privacy-and-network-access).
- **Your existing tools can stay.** Enable a few DeskWidgets features first and decide what fits your workflow.

## Quick answers

**Is the application available in English?** Not yet. Both guides are bilingual, but the application UI and installer labels are currently Turkish. Key names such as `Kur.cmd` are kept unchanged in the English instructions.

**Which Windows versions are supported?** The project targets Windows 10 1809+ and Windows 11. The downloadable package is **x64**. Physical Windows 10 and mixed-DPI multi-monitor verification remain open for the new improvements.

**Does it replace the Windows taskbar?** Only if you enable that option. You can use the Dock and widgets alongside your existing desktop setup.

**How much memory does it use?** It depends on enabled components and content. We do not promise one RAM/CPU figure for every setup. Disable components you do not use; [measurement instructions](docs/ASSET_GUIDE.md) are available for contributors.

## Help DeskWidgets grow

If it makes your desktop more useful, **[give the repository a star](https://github.com/cankumrulu/DeskWidgets)** so more people can discover it. Share the release link with someone who would use it, [report a reproducible bug](https://github.com/cankumrulu/DeskWidgets/issues/new/choose), or [suggest a workflow](https://github.com/cankumrulu/DeskWidgets/issues/new/choose) you would like to improve.

## For developers

Native **C# / WPF / .NET 8**. The current source passed **407 automated checks**, plus targeted WPF flows; this does not imply every hardware/Windows combination has been tested. See [build and contribution instructions](CONTRIBUTING.md), [release/source changes](CHANGELOG.md) and the [roadmap](ROADMAP.md).

**License:** [MIT](LICENSE). Bundled libraries retain their own licenses, including [GuideLine.WPF](src/ThirdParty/GuideLine/LICENSE).
