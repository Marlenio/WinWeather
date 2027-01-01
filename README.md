# WinWeather

[![License](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](LICENSE)
![AI Assisted](https://img.shields.io/badge/Development-AI_Assisted-purple)

**Release 1.2.0**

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
  - *Info*: shows the release number (1.2.0).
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
| `Old\` | Zip archives of the previous releases (1.0.0, 1.1.0, 1.1.1, 1.1.2) |
| `dist\` | Release archives and per-version changelogs |

## Changelog

### 1.2.0 (vs 1.1.2)

**Fixes and improvements**

- **Refresh race condition**: a location change or manual refresh during an active download now queues the latest request and invalidates the old response, so stale data cannot overwrite the new selection.
- **JSON parsing**: replaced regex parsing with `JavaScriptSerializer`; `null`, empty, missing, escaped, decimal and exponential values are handled without shifting day/temperature columns.
- **IP geolocation**: the city name is used only when both coordinates are valid; invalid data keeps the explicit Rome fallback and is logged.
- **HTTP robustness**: only transient failures are retried, `Retry-After` is honored with a bounded delay, and responses are capped at 1 MB.
- **DPI and multi-monitor support**: per-monitor DPI awareness, `WM_DPICHANGED` resource recreation, and enumeration of all taskbar windows for the default position.
- **Search synchronization**: the geocoding sequence counter is visible across threads, and the location dialog no longer applies a second automatic scale.
- **Reliability and cleanup**: auto-start creates the Run key when needed and refreshes the checkbox; Win32 failures are logged; GDI resources are disposed; long header/error text is truncated with an ellipsis.
- Info dialog, User-Agent, build instructions and documentation updated to release **1.2.0**.

### 1.1.2 (vs 1.1.1)

**Fixes**

- **The widget is no longer outlined in a different colour**: the rounded rectangle was stroked with a light blue pen, and on top of that the anti-aliased edge was blended with the magenta color key — those seam pixels are not exactly the key colour, so they stayed visible and the window looked outlined in pink/purple. The outline is now painted with exactly the window colour (`ColorBg` is the single source of truth for the fill and for the pen), and the color key changed from magenta to near-black `RGB(1,1,1)`: the anti-aliased seam now blends with the dark background instead of magenta, so the border has the same colour as the window.
- **New color key verified safe**: nothing drawn inside the widget (background, separators, ClearType text, weather icons) can ever produce `RGB(1,1,1)`, so no content pixel becomes transparent by accident; the transparent rounded corners and the transparency slider behave exactly as before.
- Info dialog, `User-Agent` and documentation updated to release 1.1.2.

### 1.1.1 (vs 1.1.0)

**New**

- **Automatic refresh slider** in the context menu: interval selectable from 5 to 60 minutes in steps of 5 (default 30); the slider snaps to the step, the value is stored in the registry (`RefreshMinutes`) and the label next to it shows the current interval.
- **Refresh now** item in the context menu: forces an immediate download.
- The context menu also opens with a **right-click on the widget** (no need to reach the tray icon); the hint line at the bottom of the widget explains it.
- **Tray icon tooltip** with today's conditions (place, weather, max/min).
- **Log file** `%LOCALAPPDATA%\WinWeather\log.txt` for network errors and unexpected exceptions (`Application.ThreadException` / `AppDomain.UnhandledException` handlers); the file is truncated when it grows past 256 KB.
- Command-line switch `--esci`: asks the already running instance to quit (useful for scripts and for the build/deploy workflow).
- Manual DPI scaling: all sizes are multiplied by the system scale factor, so the widget stays readable on high-resolution displays.

**Fixes**

- **TLS**: `SecurityProtocolType.SystemDefault` is not usable on this runtime (the handshake failed with "Valore specificato non valido nell'enumerazione 'SslProtocolType'"). Now TLS 1.2 is set explicitly, with TLS 1.3 added when the runtime supports it.
- **Thread-safe UI updates**: the download worker no longer touches the controls with `BeginInvoke`; the fetched data is published as an immutable snapshot and the window polls it from its own UI thread.
- **Refresh scheduling**: a single `System.Windows.Forms.Timer` on the UI thread owns the schedule; the next fetch time is stored as ticks and updated atomically, so changing the interval, hiding the window or an error can no longer schedule fetches from a thread-pool thread.
- **Error state**: the warning line disappears as soon as a download succeeds, and a failed fetch retries after 5 minutes instead of waiting for the whole interval.
- **Downloads** now use `HttpWebRequest` with an 8-second connect/read timeout and one retry: previously a hung connection (no timeout) could block the refresh forever.
- **Forecast arrays**: the seven series are trimmed to the shortest one, so a truncated JSON payload can no longer raise an `IndexOutOfRangeException` in the paint code.
- **Transparency**: `ApplyTransparency` is also applied in `OnHandleCreated`, so the rounded transparent corners are correct when the value is restored from the registry before the handle exists.
- **Icon handle leak**: `CreateSunIcon` releases the GDI icon handle (`DestroyIcon`) after cloning it into an `Icon`.
- **Saved position off-screen**: the stored X/Y is validated against all connected monitors (`Screen.AllScreens`); if it is no longer reachable the widget is repositioned above the tray icon and a note is written to the log.
- **Tray anchor**: the default position is computed from the actual taskbar rectangle (`SHAppBarMessage`/`ABM_GETTASKBARPOS`) instead of assuming a fixed bottom taskbar.
- **Auto-start**: the `Run` key is compared with `Application.ExecutablePath`, so the checkbox is correct when the exe is moved or when the stored path differs in casing.
- **Dates**: `DateTime.TryParseExact` with `InvariantCulture` for the API dates, and `Math.Round(..., MidpointRounding.AwayFromZero)` for the temperature formatting.
- **Geocoding dialog**: a sequence counter discards stale search responses, so a slow answer can no longer overwrite the results of a newer search.
- **Painting**: fonts/brushes are created once instead of on every repaint, the widget is double-buffered, text uses `StringFormat.GenericTypographic` with ClearType grid fit, and the hint text wraps to at most two lines.
- `OnFormClosing` disposes the tray icon and the context menu; unused fields removed.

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
