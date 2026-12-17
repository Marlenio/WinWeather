# WinWeather

[![License](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](LICENSE)
![AI Assisted](https://img.shields.io/badge/Development-AI_Assisted-purple)

**Release 1.1.0**

Desktop widget for Windows that shows a 7-day graphical weather forecast (today + 6) in a transparent window with rounded corners, desk-widget style. Italian localization.

## Main features

- **Tray bar icon**: at startup the app minimizes to a sun-shaped icon in the system tray.
  - **Left** click on the icon: shows/hides the forecast window.
  - **Right** click on the icon: opens the context menu.
- **Weather window**: 7 columns (day name, date, weather icon, max/min temperature), with place name and current date in the header.
- **Window position**:
  - Default: above the sun icon in the tray bar, always fully visible even at low resolutions or with the icon close to the right edge of the screen.
  - If the window is moved by dragging, the new position is stored in the registry (`HKCU\Software\WinWeather`, X/Y values) and restored even after restarting the app or Windows.
- **Context menu** (right-click on the tray icon):
  - *Window transparency*: slider (0–100%) that acts in real time on the window transparency.
  - *Auto-start*: enables/disables launch at Windows startup (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run` key, `WinWeather` value).
  - *Choose location…*: search and select a specific place via the Open-Meteo geocoding API; the choice is saved in the registry, with an option to go back to the automatic (IP) location.
  - *Always on top*: keeps the window above all other windows (preference saved in the registry).
  - *Info*: shows the release number (1.1.0).
  - *Exit*: closes the application and removes the icon from the tray bar.
- **Visual effects**: layered window (`WS_EX_LAYERED`) with magenta color key for the transparent rounded corners and uniform alpha for the "glass" effect.
- **Icon**: the same sun icon is used in the tray bar and in the compiled executable.

## Weather data

- Forecast: [Open-Meteo](https://open-meteo.com) — free API, no key required.
- Location: automatic IP geolocation (ipapi.co) with fallback to Rome (41.8919, 12.5113), or a manually selected place via the Open-Meteo geocoding API.

## Requirements

- Windows 10/11 with .NET Framework 4.x (already present on modern Windows versions).

## Building

From the workspace root, with the .NET Framework 4 compiler:

```
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /win32icon:WinWeather\WinWeather.ico /out:WinWeather\WinWeather.exe /reference:System.dll,System.Drawing.dll,System.Windows.Forms.dll WinWeather\Program.cs
```

## Installation / distribution

- Executable: `C:\Program Files\WinWeather\WinWeather.exe`
- Sources and resources (`Program.cs`, `WinWeather.ico`, `README.md`)

## Project files

| File | Description |
|------|-------------|
| `Program.cs` | Complete application source (single file) |
| `WinWeather.exe` | Compiled executable with embedded sun icon |
| `WinWeather.ico` | Sun icon used for the executable and the tray bar |
| `README.md` | This document |

## Changelog

### 1.1.0 (vs 1.0.0)

- **Choose location…**: new context-menu item that opens a search dialog; places are looked up through the Open-Meteo geocoding API (free, no key). The selected place is saved in the registry and used for the forecast; a dedicated button restores the automatic (IP) location.
- **Always on top**: new checkable context-menu item that keeps the widget window above all other windows; the preference is saved in the registry and restored at startup.
- **Fix**: the geocoding result parser now reads numeric `latitude`/`longitude` values (previously only quoted strings were matched, so every search returned "Nessun risultato").
- Info dialog and User-Agent updated to release 1.1.0.

### 1.0.0

- First release: 7-day graphical forecast in a transparent rounded-corner window, tray icon with context menu (transparency slider, auto-start, info, exit), draggable window with saved position, IP-based location with Rome fallback.

## AI-Assisted Development

WinWeather was developed with the assistance of Artificial Intelligence (AI).

AI tools were used to support software design, source code generation, debugging, and documentation.

## License

WinWeather is released under the Apache License, Version 2.0.

See the [LICENSE](LICENSE) file for the full license text.