# MonitorSnap

**English** | [Türkçe](README.tr.md)

[![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D6?logo=windows&logoColor=white)](https://www.microsoft.com/windows)
[![License: MIT](https://img.shields.io/badge/License-MIT-34D399.svg)](LICENSE)

A lightweight, native Windows utility designed for **60% keyboard** users who want instant multi-monitor window snapping without reaching for `Win + Shift + Fn + A/D`.

![MonitorSnap v2.1 UI](docs/screenshot.png)

## Why MonitorSnap?

- **Built for 60% keyboards:** Move windows across monitors with `Alt + Q`, swap top windows with `Alt + Shift + Q`, and snap windows to left/right halves or toggle maximize (`Alt + A / D / F`) without arrow keys.
- **1-frame instant fast path (same DPI & resolution):** Avoids sluggish `SW_RESTORE → SetWindowPos → SW_MAXIMIZE` animations by temporarily setting `DWMWA_TRANSITIONS_FORCEDISABLED` (restoring the previous state afterward) and issuing a single `SetWindowPos(..., SWP_NOSIZE)` while shifting `WINDOWPLACEMENT.rcNormalPosition` to the target monitor.
- **Solid mixed-DPI handling (100% ↔ 125% / 150%):** Runs under `PerMonitorV2` DPI awareness, scales invisible DWM frame borders by target/source DPI ratio, prevents `WM_GETMINMAXINFO` clamping on mismatched resolutions or portrait monitors, and avoids crushing windows after `WM_DPICHANGED`.
- **Ultra-low idle footprint (~13.9 MB RAM):** When started minimized (`--minimized`) or closed to the system tray, the WPF settings window is completely unloaded (`Close()` + working-set trim) so only the native `RegisterHotKey` message sink remains resident.
- **No global keyboard hooks:** Uses Windows' built-in `RegisterHotKey` API with `MOD_NOREPEAT` for zero polling CPU usage and antivirus friendliness.

## Features (`v2.1`)

- **10 Global Languages + Live Switcher:** Built-in embedded translations (`Locales/*.json`) for **English**, **Türkçe**, **Español**, **Deutsch**, **Français**, **Português**, **Русский**, **简体中文**, **日本語**, and **한국어** — with `auto` Windows language detection and instant live switching from the title bar or Settings tab (including tray menu and notifications).

- **Monitor Stage Preview:** Proportional 2D canvas reflecting horizontal, portrait, stacked, and 3+ monitor setups, with live `DisplaySettingsChanged` updates and a one-click **Test Et** snap button.
- **Mechanical Keycap Recorder:** Captures `Alt`, `Ctrl`, `Shift`, `Win` (via explicit `LWin`/`RWin` detection), `NumPad`, and OEM keys; displays real active keyboard layout labels (`MapVirtualKeyW`, e.g., Turkish-Q). Recording starts only on click or `Enter`/`Space` while focused so `Tab`/`Shift+Tab` never overwrites shortcuts.
- **Smart App Hotkeys (`Çağır / Gönder`):** Resolves real UWP package processes inside `ApplicationFrameHost`, restores minimized apps, summons them to the monitor containing your cursor, or pushes them to the next monitor if already there.
- **Mouse Follow & Cursor Jump:** Optionally moves the cursor proportionally with snapped windows, or jumps the cursor directly to the next monitor and focuses its topmost window.
- **Game Guard:** Automatically ignores hotkeys while a Direct3D fullscreen app or excluded process is active.
- **UIPI-Safe Single Instance & Admin Relaunch:** Avoids `UnauthorizedAccessException` when launching a standard instance while an elevated instance is running by signaling via `ChangeWindowMessageFilterEx` + `PostMessageW`.

## Default & Optional Shortcuts

| Action | Default | Notes |
| --- | --- | --- |
| Move active window to next monitor | `Alt + Q` | Instant `SWP_NOSIZE` fast path on same-DPI/size displays |
| Swap top windows across monitors | `Alt + Shift + Q` | Swaps topmost movable window on current & next monitor |
| Move to previous monitor | Unassigned | Useful on 3+ monitor setups |
| Jump cursor to next monitor | Unassigned | Moves cursor and focuses topmost window |
| Snap left / right / toggle maximize | Unassigned | One-click **`Alt+A / D / F Öner`** preset inside UI |
| Per-app summon/toggle hotkeys | Unassigned | Managed from the **Uygulamalar** tab |

> All settings are editable directly inside the app — no manual JSON editing required.

## Configuration (`config.json`)

In portable mode, MonitorSnap reads and atomically writes (`.tmp → Move`) `config.json` next to `MonitorSnap.exe`. If the install directory is read-only (such as `C:\Program Files`), it automatically falls back to `%LOCALAPPDATA%\MonitorSnap\config.json`.

```json
{
  "hotkey": "Alt+Q",
  "language": "auto",
  "previousMonitorHotkey": "",
  "swapMonitorsHotkey": "Alt+Shift+Q",
  "snapLeftHotkey": "",
  "snapRightHotkey": "",
  "toggleMaximizeHotkey": "",
  "jumpCursorHotkey": "",
  "followMouse": false,
  "ignoreFullscreenApps": true,
  "excludedProcesses": [],
  "minimizeToTrayOnClose": true,
  "appHotkeys": []
}
```

## Build, Test & Publish

**Prerequisites:** [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (or newer; `<RollForward>Major</RollForward>` is enabled) on Windows 10/11.

```powershell
dotnet build MonitorSnap.sln -c Release
dotnet test MonitorSnap.sln -c Release
```

**Single-file executable (framework-dependent, ~300 KB):**

```powershell
dotnet publish MonitorSnap.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o publish\framework-dependent
```

**Single-file executable (self-contained, no .NET runtime required):**

```powershell
dotnet publish MonitorSnap.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -o publish\self-contained
```

## Known Limitation (UIPI)

Windows User Interface Privilege Isolation (UIPI) prevents standard-privilege processes from moving elevated (Administrator) windows. Use **Yönetici Olarak Yeniden Başlat** from the system tray menu or Settings tab when you need to move elevated windows.

## Contributing & License

Contributions are welcome — see [CONTRIBUTING.md](CONTRIBUTING.md) and [CHANGELOG.md](CHANGELOG.md). Licensed under the [MIT License](LICENSE).
