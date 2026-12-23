# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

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
