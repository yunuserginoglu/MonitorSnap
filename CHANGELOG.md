# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [2.1.1] - 2026-12-24

### Fixed
- Fixed low-contrast dark text inside the language selector pill (`LangComboBoxStyle`) by explicitly setting `#F1F5F9` foreground text and `#CBD5E1` chevron stroke.

## [2.1.0] - 2026-12-24

### Added
- Full **10-language localization** via embedded JSON resources (`Locales/*.json`): English (`en`), Türkçe (`tr`), Español (`es`), Deutsch (`de`), Français (`fr`), Português (`pt`), Русский (`ru`), 简体中文 (`zh`), 日本語 (`ja`), and 한국어 (`ko`).
- `language: "auto"` automatic Windows UI language detection (falls back to English on unsupported system locales).
- Compact title-bar language picker (`🌐`) and Settings tab dropdown with instant live switching for the UI, system tray menu, tooltips, and error messages.
- `--lang <code>` CLI override for launching in a specific language without altering `config.json`.
- Automated unit tests verifying 100% key parity and `{0}`..`{4}` placeholder matching across all 10 locales.

## [2.0.0] - 2026-12-23

### Added
- Modern dark-mode WPF desktop UI (`MainWindow.xaml`) with native Windows 11 rounded corners and 3-tab navigation (`Kısayollar`, `Uygulamalar`, `Ayarlar`).
- Proportional 2D live monitor stage canvas supporting horizontal, portrait, stacked, and 3+ monitor setups with `DisplaySettingsChanged` live refresh and a **Test Et** button.
- Interactive mechanical-keycap hotkey recorder with `Win` key (`LWin`/`RWin`), `NumPad`, and active keyboard layout (`MapVirtualKeyW`) labels.
- Swap top windows across monitors (`Alt + Shift + Q` default).
- 60% arrow-less half-snapping (`Sol Yarı`, `Sağ Yarı`, `Maksimize/Küçült`) with a one-click `Alt+A / D / F Öner` preset.
- Smart per-app hotkeys with `Çağır / Gönder` summon-toggle mode and real UWP process resolution inside `ApplicationFrameHost`.
- Mouse Follow toggle and independent Jump Cursor to next monitor hotkey.
- Game Guard (Direct3D fullscreen detection) and user-configurable process exclusion list.
- System tray **Kısayolları Duraklat** toggle and **Yönetici Olarak Yeniden Başlat** action.
- Multi-resolution branded icon (`Assets/MonitorSnap.ico`), `MonitorSnap.sln`, and GitHub Actions CI & release workflows.

### Changed
- Lazy `MainWindow` lifecycle: `--minimized` startup and closing to tray fully unload WPF/DirectX surfaces, reducing idle RAM from `~138 MB` to `~13.9 MB`.
- `config.json` now falls back to `%LOCALAPPDATA%\MonitorSnap\config.json` when the install directory is read-only and saves atomically (`.tmp → Move`) without `\u002B` escaping.
- Replaced mutex-only single-instance signaling with UIPI-safe `ChangeWindowMessageFilterEx` + `PostMessageW`.

### Fixed
- 1-frame same-DPI/same-size maximized moves now shift `WINDOWPLACEMENT.rcNormalPosition` so restoring later opens on the new monitor.
- Mismatched resolutions and mixed-DPI transitions avoid `WM_GETMINMAXINFO` clamping, scale DWM invisible borders by DPI ratio, and no longer crush legitimately `WM_DPICHANGED`-rescaled windows.
- `Tab` / `Shift+Tab` keyboard focus navigation no longer triggers shortcut recording or overwrites bindings.
- Pressing `Alt + Q` while MonitorSnap's own visible `MainWindow` is focused now moves it reliably while keeping the hidden `MonitorSnapHotkeySink` excluded.
- Prevented double-firing on tray icon double-click and disposed tray menu bold font cleanly.
