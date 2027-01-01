# WinWeather

[![License](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](LICENSE)
![AI Assisted](https://img.shields.io/badge/Development-AI_Assisted-purple)

**Release 1.2.2**

Desktop widget for Windows that shows a 7-day graphical weather forecast (today + 6) in a transparent window with rounded corners, desk-widget style. Italian localization.

## Main features

- **Tray bar icon**: at startup the app minimizes to a sun-shaped icon in the system tray.
  - **Left** click on the icon: shows/hides the forecast window.
  - **Right** click on the icon: opens the context menu.
- **Weather window**: 7 columns (day name, date, weather icon, max/min temperature), with place name and current date in the header.
- **Reliable refresh**: changing the location or requesting a refresh while a download is active queues the latest request and discards stale responses.
- **Robust JSON parsing**: missing or invalid values remain aligned with their day column instead of shifting temperatures or dates.
- **Multi-monitor and DPI support**: per-monitor DPI awareness, DPI-change handling, and taskbar enumeration for the default window position.
- **Window position**:
  - Default: above the sun icon in the tray bar, always fully visible even at low resolutions or with the icon close to the right edge of the screen.
  - If the window is moved by dragging, the new position is stored in the registry (`HKCU\Software\WinWeather`, X/Y values) and restored even after restarting the app or Windows.
- **Context menu** (right-click on the tray icon **or on the widget itself**):
  - *Window transparency*: slider (0–100%) that acts in real time on the window transparency.
  - *Automatic refresh*: slider that sets the forecast update interval, **from 5 to 60 minutes in steps of 5** (default 30). The value is saved in the registry (`RefreshMinutes`) and the refresh also runs while the window is hidden in the tray.
  - *Auto-start*: enables/disables launch at Windows startup (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run` key, `WinWeather` value).
  - *Choose location…*: search and select a specific place via the Open-Meteo geocoding API; the choice is saved in the registry, with an option to go back to the automatic (IP) location.
  - *Always on top*: keeps the window above all other windows (preference saved in the registry).
  - *Refresh now*: downloads the forecast immediately (useful after choosing a place or after a network failure).
  - *Info*: shows the release number (1.2.2).
  - *Exit*: closes the application and removes the icon from the tray bar.
- **Tray icon tooltip**: shows the current conditions of today (place, weather, max/min temperature).
- **Network failures**: after an error the last forecast stays on screen with a warning line, and the retry comes after 5 minutes instead of waiting for the scheduled refresh.
- **Log file**: unexpected errors and network problems are written to `%LOCALAPPDATA%\WinWeather\log.txt` (kept under 256 KB), so a silent failure can be diagnosed.
- **Visual effects**: layered window (`WS_EX_LAYERED`) with a near-black color key for the transparent rounded corners and uniform alpha for the "glass" effect. The outline of the rounded rectangle is painted with the same colour as the window, so the widget has no coloured frame around it.
- **Icon**: the same sun icon is used in the tray bar and in the compiled executable.

## Weather data

- Forecast: [Open-Meteo](https://open-meteo.com) — free API, no key required.
- Location: automatic IP geolocation (ipapi.co) with fallback to Rome (41.8919, 12.5113), or a manually selected place via the Open-Meteo geocoding API. The city name is used only when both IP coordinates are valid.
- Both APIs are reached over HTTPS with **TLS 1.2** (TLS 1.3 is used as well when the installed .NET Framework supports it); each request has an 8-second timeout and one retry for transient failures.
- HTTP responses are limited to 1 MB, and non-transient HTTP errors are not retried.

## Requirements

- Windows 10/11 with **.NET Framework 4.5 or later** (.NET Framework 4.6+ is recommended).
- TLS 1.2 enabled in the operating system (default on Windows 10/11).

## Building

From the workspace root, with the .NET Framework 4 compiler:

```
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /win32icon:WinWeather\WinWeather.ico /out:WinWeather\WinWeather.exe /reference:System.dll,System.Drawing.dll,System.Windows.Forms.dll,System.Web.Extensions.dll WinWeather\Program.cs
```

The source targets the language level of that compiler (C# 5): no NuGet packages, no `System.Text.Json`, and no project file are used. JSON parsing uses the framework `JavaScriptSerializer` from `System.Web.Extensions.dll`.

## Installation / distribution

- Executable: `C:\Program Files\WinWeather\WinWeather.exe`
- Sources and resources (`Program.cs`, `WinWeather.ico`, `README.md`)
- `dist\` contains Windows/source ZIP archives and one non-cumulative changelog per release.
- To stop a running instance from a script: `WinWeather.exe --esci`

## Project files

| File | Description |
|------|-------------|
| `Program.cs` | Complete application source (single file) |
| `WinWeather.exe` | Compiled executable with embedded sun icon |
| `WinWeather.ico` | Sun icon used for the executable and the tray bar |
| `README.md` | This document |
| `Old\` | Zip archives of the previous releases (1.0.0, 1.1.0, 1.1.1, 1.1.2, 1.2.0, 1.2.1) |
| `dist\` | Release archives and per-version changelogs |

## Changelog

Only the changes against the previous release are listed here; the full history lives in the per-release changelog files in `dist\`.

### 1.2.2 (vs 1.2.1)

**Fixes and improvements**

- **Tray icon at high display scaling**: the sun icon was clipped inside its 32×32 bitmap when Windows scaling was above 100%; its rays now always stay inside the icon.
- **Drag safety**: the widget can no longer be dragged completely off-screen and lost; it is kept inside the desktop area, and the position is written to the registry only when the window actually moved.
- **Refresh reliability**: the refresh schedule now uses a monotonic clock, so changing the system clock (manual change or time sync) can no longer trigger a burst of downloads or stall the schedule; if a background download cannot start, the app recovers instead of silently never refreshing again.
- **Corrupted saved location**: a stored location with invalid coordinates is now ignored (the app falls back to the automatic IP location) instead of failing every refresh forever.
- **DPI while hidden in the tray**: a widget that was hidden while the display scaling changed now re-scales its fonts and size when shown again; the location dialog also scales its text with the display setting.
- **Location search**: pressing Enter in the search box now runs a single search instead of two identical requests.
- **Long error messages**: a single word wider than the widget is truncated with an ellipsis instead of running off the edge.
- **Tray tooltip**: truncation no longer splits multi-byte characters in place names.
- **HTTP**: a `Retry-After` header in date format is now honored (still capped at 5 seconds).
- **Cleanup**: menu fonts and GDI resources are released correctly, and a duplicated registry read for "always on top" was removed.

## AI-Assisted Development

WinWeather was developed with the assistance of Artificial Intelligence (AI).

AI tools were used to support software design, source code generation, debugging, and documentation.

## License

WinWeather is released under the Apache License, Version 2.0.

See the [LICENSE](LICENSE) file for the full license text.
