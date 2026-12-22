<div align="center">

**English** | [Türkçe](README.tr.md)

<img src="docs/social-preview.png" alt="DeskWidgets" width="720">

# DeskWidgets

**Widgets, a top bar, a Dock and everyday tools for your Windows desktop. Turn on only what you want.**

[![Latest release](https://img.shields.io/github/v/release/cankumrulu/DeskWidgets)](https://github.com/cankumrulu/DeskWidgets/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/cankumrulu/DeskWidgets/total)](https://github.com/cankumrulu/DeskWidgets/releases)
![Platform](https://img.shields.io/badge/Windows-10%201809%2B%20%7C%2011-0078D4)
![.NET 8](https://img.shields.io/badge/.NET-8-512BD4)
[![License: MIT](https://img.shields.io/github/license/cankumrulu/DeskWidgets)](LICENSE)

[![Download for Windows](https://img.shields.io/badge/%E2%AC%87%20Download%20for%20Windows-1DB954?style=for-the-badge)](https://github.com/cankumrulu/DeskWidgets/releases/latest)

<!-- Add docs/preview.gif, then remove the comment marks around the image below. See docs/ASSET_GUIDE.md -->
<!-- <img src="docs/preview.gif" alt="DeskWidgets demo" width="800"> -->

</div>

> **Note:** the app's interface is currently **Turkish only**. Menu names below are given as they appear on screen.

## Install

1. Download `DeskWidgets-<version>-win-x64.zip` from the [latest release](https://github.com/cankumrulu/DeskWidgets/releases/latest).
2. Extract it to a folder.
3. Double-click `Kur.cmd` (install).

No administrator rights needed; everything, including .NET, is inside the exe. The exe is not code-signed yet, so Windows SmartScreen may warn you: **More info → Run anyway**. `Kaldir.cmd` uninstalls and keeps your settings.

## Run only the parts you need

DeskWidgets is not one monolithic block. Switch parts off from the tray menu or the widget panel (*Widget paneli*):

| Part | How to turn it off | What happens |
|---|---|---|
| Top bar | Tray menu → *Üst çubuk* | Its window and timers close |
| Dock | Tray menu → *Dock* | Its window and timers close |
| Individual widgets | Right-click the widget → remove | The widget stops; its content returns if you add it again |
| Clipboard history | Widget panel → *Genel* | New copies are not recorded |
| Space preview | Tray menu → *Space ile önizleme* | Space behaves as usual |
| Screen time | Tray menu → *Ekran süresini kaydet* | Tracking stops |

**Idle resource use:** `~220–270 MB private memory, under 1% CPU`
<!--
MEASURE and replace X: use the release exe (publish\DeskWidgets.exe or the installed one, not a Debug build),
5 minutes after start, with no panel open. Task Manager → Details → "Memory (active private working set)";
watch CPU for 1 minute. State which parts were on (e.g. "top bar + Dock + 3 widgets").
-->

## Features

### 🧩 Desktop widgets
Clock & date · Weather · Now playing (seek, volume, lyrics) · CPU / RAM · To-do · Sticky note · Timer (Pomodoro) · Quick launch · Clipboard history · Currency (to Turkish lira) · Cleaning robot

- Drag and snap to edges, lock positions, save layouts (widget positions and colours) and switch between them. Widgets stay visible on `Win+D`.
- The **cleaning robot** sorts desktop files by type into a `_Toplananlar` folder. It asks first, never deletes or overwrites, and the last run can be undone.

### 🖥️ Top bar and Dock
- Active app and window menu, media controls, weather, CPU/RAM, volume, battery, clock and calendar.
- Dock with live window previews, drag to reorder, Recycle Bin, and optional hiding of the Windows taskbar.
- **Claude Code and Codex usage limits** (if you are signed in to those CLIs).

### ⚡ Quick tools
- **Start panel:** search (apps, files, Windows settings, run commands), pinned apps, folders and files with groups (drag one tile onto another to group, onto its edge to reorder), recently added apps, per-app recent files (jump lists), account and power options, frequently used apps, recent files, all apps, quick tools, clock, mini calendar, media controls, CPU/RAM status, frosted glass (size, icons, position, background, corners and every section are customisable), today's agenda and power buttons. It can take over the `Windows` key (off by default).
- **Command box:** find apps and files, calculate (`250*18%`), set reminders (`hatırlat 18:30 spor`), add notes (`not …`) and tasks (`yap …`), find files (`bul …`), search the web (`ara …`), convert the selected files (`çevir png` / `jpg` / `pdf` / `küçült 1280` / `gif` / `böl` / `birleştir`). Command words are Turkish.
- **Clipboard history:** text, links and images; pin and filter by type.
- **Shelf:** park files, move or copy them together, convert images to PNG/JPG (with a quality setting), shrink them or make a PDF, turn a video into a GIF, merge or split PDFs.
- **Wallpapers:** static images plus animated ones (MP4, WebM, MOV, MKV, AVI, WMV, GIF, WebP, HTML) behind the desktop icons, including Wallpaper Engine video and web projects (not "scene" ones); playback pauses while a window covers the screen A video that will not play (e.g. H.265) can be converted to an H.264 copy in one click.
- **Downloader:** paste a link, pick video quality or MP3/M4A (yt-dlp, FFmpeg and Deno are fetched on first use; DRM-protected streams are not supported)
- **Download button:** a floating button while a video is open in your browser, no extension needed (YouTube, Instagram, TikTok, X, Vimeo…)
- **Browser extension:** optional; a download button on top of videos, including embedded players (installed from the Downloader window)
- **Screen tools:** region screenshot, text recognition (OCR), colour picker, pin a screen snippet.
- **Space to preview:** peek into a file in Explorer without opening it.
- **Top panel:** music, calendar, clipboard, shelf, screenshots, programs and control center in one place.

### 📊 Daily routine and system
- **Calendar:** reminders plus one or more read-only ICS feeds (Google/Outlook), Turkish public holidays with one click, a join button and a 10-minute heads-up.
- **Screen time:** today and the last 7 days, with optional daily limits per app; data stays on your computer.
- **Programs:** background processes (tree, memory, CPU, disk, network connections), startup apps you can switch off, one-click optimise with undo and your own rules, closing with confirmation.
- **Memory alerts:** a heads-up when a background app passes the limit you set; it closes nothing on its own.
- **System monitor:** CPU, RAM, GPU and network, with CPU and GPU temperatures (GPU needs NVIDIA; not every PC reports a CPU temperature).
- Break, water and low-battery reminders.

### 🎨 Personalisation
Dark or light theme, accent and card colour (custom colours too), top bar/Dock background, corner radius, font, size and opacity.

## Keyboard shortcuts

These are the defaults; you can change or turn off any `Ctrl+Alt` shortcut in **Widget panel → Kısayollar** (Shortcuts).

| Shortcut | Action |
|---|---|
| `Ctrl+Alt+B` | Start panel (optionally the `Windows` key) |
| `Ctrl+Alt+P` | Top panel |
| `Ctrl+Alt+K` | Command box |
| `Ctrl+Alt+V` | Clipboard history |
| `Ctrl+Alt+R` | Shelf |
| `Ctrl+Alt+X` | Region screenshot |
| `Ctrl+Alt+O` | Read text from the screen |
| `Ctrl+Alt+U` | Keep the foreground window on top |
| `Ctrl+Alt+W` | Hide / show widgets |
| `Space` | Preview a file in Explorer or on the desktop (`Esc` / `Space` closes, arrows browse, `Enter` opens) |
| `Tab` · `Ctrl+P` · `Ctrl+D` | In clipboard history: change type · pin · delete |

If another app already owns a shortcut, that shortcut will not work; this is written to the log file.

## Privacy and network access

Settings and logs live in `%AppData%\DeskWidgets\`. The app goes online only for:

| Purpose | Destination |
|---|---|
| Weather | [Open-Meteo](https://open-meteo.com) (city name / coordinates) |
| Lyrics (if you open them) | [LRCLIB](https://lrclib.net) (track and artist name) |
| Currency rates | [Frankfurter](https://frankfurter.dev) |
| Calendar (if you connect one) | The ICS address you provide; `calendar.google.com` if you show public holidays |
| Claude limits | `api.anthropic.com`; Claude Code's sign-in token is only read, never stored |
| Codex limits | Through the Codex CLI on your computer |
| `ara …` in the command box | A Google search in your browser |

## For developers

<details>
<summary><b>Build, test, package and add a widget</b></summary>

### Build

Requirements: Windows 10 1809+ or 11, [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

```powershell
git clone https://github.com/cankumrulu/DeskWidgets.git
cd DeskWidgets
dotnet run --project src/DeskWidgets
```

Tests:

```powershell
dotnet run --project tests/DeskWidgets.Tests
```

### Release package

```powershell
.\publish.ps1
```

Produces `publish\DeskWidgets.exe` (single file, no .NET required) and `publish\DeskWidgets-<version>-win-x64.zip`. Install scripts are in `dist\`; the app is installed to `%LocalAppData%\Programs\DeskWidgets`.

### Project layout

```
src/DeskWidgets/
├── App.xaml(.cs)   Startup, single instance, hotkeys
├── Core/           Widget framework, settings, tray, top bar, panels
├── Dock/           Dock and running windows
├── Tools/          Clipboard, shelf, screen tools, screen time, calendar data…
├── Themes/         Shared styles
└── Widgets/        One folder per widget
```

### Adding a widget

1. Create `Widgets/Sample/SampleWidget.xaml` with `core:WidgetBase` as the root and a `<Border Style="{StaticResource WidgetCard}">` inside.
2. Derive from `WidgetBase` in code-behind: manage timers in `OnStart()` / `OnStop()`, use `GetSetting` / `SetSetting` for settings and override `GetMenuItems()` for the context menu.
3. Register it in `Core/WidgetRegistry.cs`:

```csharp
new WidgetDescriptor("sample", "Sample Widget", () => new SampleWidget()),
```

</details>

## License

[MIT](LICENSE)
