# MonitorSnap

[English](README.md) | **Türkçe**

[![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D6?logo=windows&logoColor=white)](https://www.microsoft.com/windows)
[![License: MIT](https://img.shields.io/badge/License-MIT-34D399.svg)](LICENSE)

%60 klavyede ok tuşu olmadığı için `Win + Shift + Fn + A/D` kombinasyonuna basmak yerine tek elle kullanabileceğiniz **`Alt + Q`** (ve isteğe bağlı **`Alt + A / D / F`**) ile pencereleri monitörler arasında **anında** taşıyan hafif, yerel bir Windows aracıdır.

![MonitorSnap v2.1 Arayüz](docs/screenshot-tr.png)

## Neyi Çözer?

- **%60 klavye ergonomisi:** Ok tuşuna uzanmadan `Alt + Q` ile aktif pencereyi diğer monitöre gönderin, `Alt + Shift + Q` ile iki monitördeki en üst pencereleri takas edin, `Alt + A / D / F` ile sol/sağ yarıya yaslayın veya maksimize/küçült yapın.
- **1-kare anlık geçiş (aynı DPI & boyut):** `DWMWA_TRANSITIONS_FORCEDISABLED` (önceki durum korunarak) + tek `SetWindowPos(..., SWP_NOSIZE)` çağrısıyla Chrome/Electron gibi ağır büyütülmüş pencereleri bile tek karede taşır ve `rcNormalPosition` değerini yeni monitöre kaydırır.
- **Sağlam karışık DPI & farklı çözünürlük desteği:** `PerMonitorV2`, DPI oranına göre ölçeklenen DWM görünmez kenarlıkları, dikey/farklı çözünürlükte `WM_GETMINMAXINFO` korumalı `SW_RESTORE → taşı → SW_MAXIMIZE` yolu ve taşma-bazlı güvenlik hizalaması.
- **Düşük arka plan RAM (`~13.9 MB`):** `--minimized` ile başlarken veya pencere kapatılıp tepsiye alındığında WPF arayüzü bellekten tamamen boşaltılır (`Close()` + working-set trim).
- **Keyboard hook yok:** Windows'un yerel `RegisterHotKey` API'sini `MOD_NOREPEAT` bayrağıyla kullanır; boşta CPU tüketmez ve antivirüs dostudur.

## Öne Çıkan Özellikler (`v2.1`)

- **10 Global Dil + Anlık Dil Değiştirici:** **English**, **Türkçe**, **Español**, **Deutsch**, **Français**, **Português**, **Русский**, **简体中文**, **日本語** ve **한국어** gömülü çevirileri (`Locales/*.json`) — `auto` sistem dili algılama ve başlık çubuğundan/Ayarlar sekmesinden yeniden başlatmadan anlık geçiş (tepsi menüsü ve bildirimler dahil).

- **Canlı 2D Ekran Sahnesi:** Yatay, dikey, üst-üste ve 3+ monitörlü kurulumları oranlı çizer; `DisplaySettingsChanged` olayını canlı dinler ve **Test Et** butonuyla pencerenin kendisini diğer ekrana taşır.
- **Mekanik Tuş Kaydedici:** `Alt`, `Ctrl`, `Shift`, `Win` (`LWin`/`RWin`), `NumPad` ve aktif klavye düzenine göre gerçek tuş etiketleri (`MapVirtualKeyW`, ör. TR-Q). Kayıt yalnızca tıklama veya odaklanmış kutuda `Enter`/`Space` ile başlar.
- **Akıllı Uygulama Kısayolları (`Çağır / Gönder`):** `ApplicationFrameHost` içindeki gerçek UWP uygulamalarını çözer; simge durumundaki uygulamayı fare olan ekrana getirir, zaten oradaysa diğer ekrana iter.
- **Mouse Follow & İmleç Sıçrat:** Taşınan pencereyle birlikte imleci taşıma anahtarı ve sadece imleci diğer ekrana atıp oradaki pencereye odaklanma kısayolu.
- **Oyun / Tam Ekran Koruması (Game Guard):** Direct3D tam ekran oyunlarda ve hariç tutulan süreçlerde kısayolları otomatik yoksayar.
- **UIPI Güvenli Tek-Örnek & Yönetici Desteği:** Yönetici/standart geçişinde `UnauthorizedAccessException` olmadan pencere mesajıyla (`ChangeWindowMessageFilterEx` + `PostMessageW`) tek örneği öne getirir.

## Yapılandırma (`config.json`)

Taşınabilir modda `.exe` ile aynı klasördeki `config.json` kullanılır; dizin salt-okunursa (`Program Files` vb.) otomatik olarak `%LOCALAPPDATA%\MonitorSnap\config.json` konumuna geçer ve atomik (`.tmp → Move`) kaydeder.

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

## Derleme, Test ve Publish

```powershell
dotnet build MonitorSnap.sln -c Release
dotnet test MonitorSnap.sln -c Release
```

**Tek dosya `.exe` (framework-dependent, ~300 KB):**

```powershell
dotnet publish MonitorSnap.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o publish\framework-dependent
```

**Tek dosya `.exe` (self-contained — .NET kurulu olmayan makineler için):**

```powershell
dotnet publish MonitorSnap.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -o publish\self-contained
```

> `<RollForward>Major</RollForward>` sayesinde .NET 8 yerine .NET 9 veya .NET 10 Desktop Runtime kurulu makinelerde de çalışır.

## Bilinen Sınır (UIPI)

Windows güvenlik politikası (UIPI) gereği, yönetici yetkisiyle çalışan bir pencereyi taşımak için MonitorSnap'in de aynı yetki seviyesinde çalışması gerekir (tepsi menüsündeki **Yönetici Olarak Yeniden Başlat** seçeneğini kullanabilirsiniz).

## Katkı ve Lisans

Katkılar için [CONTRIBUTING.md](CONTRIBUTING.md) ve sürüm notları için [CHANGELOG.md](CHANGELOG.md) dosyalarına bakabilirsiniz. [MIT Lisansı](LICENSE) altında yayınlanmıştır.
