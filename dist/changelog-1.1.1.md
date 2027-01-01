[![License](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](../LICENSE)
![AI Assisted](https://img.shields.io/badge/Development-AI_Assisted-purple)

# WinWeather 1.1.1

**Release date:** 18 December 2026  
**Previous release:** [1.1.0](changelog-1.1.0.md)

WinWeather is a Windows desktop widget that shows a seven-day graphical weather forecast in a transparent, rounded window. It uses Open-Meteo for forecasts and Open-Meteo geocoding for place searches.

## New

- **Automatic refresh slider** in the context menu: choose an interval from **5 to 60 minutes in steps of 5** (default 30). The value is saved in the registry and refresh continues while the widget is hidden in the tray.
- **Refresh now** menu item to download the forecast immediately.
- The context menu also opens with a **right-click on the widget**, without reaching for the tray icon.
- **Tray icon tooltip** with today's place, conditions and max/min temperature.
- **Problem log** at `%LOCALAPPDATA%\WinWeather\log.txt` for network errors and unexpected exceptions; the file is truncated when it grows past 256 KB.
- **`--esci` command-line switch** to ask the running instance to close, useful for scripts and deployment.
- **Manual DPI scaling** so the widget remains readable on high-resolution displays.

## Fixed

- **TLS connections:** TLS 1.2 is set explicitly, with TLS 1.3 added when supported; each request has an 8-second timeout and one retry.
- **Thread-safe UI updates:** the worker publishes an immutable weather snapshot and the UI thread polls it, avoiding cross-thread control access.
- **Refresh scheduling:** one UI timer owns the schedule; the next fetch time is stored and updated atomically.
- **Error recovery:** a successful download clears the warning, and a failed fetch retries after five minutes.
- **Forecast arrays:** the series are trimmed to the shortest one so a truncated response cannot cause an index error during painting.
- **Transparency:** the layered-window attributes are also applied when the handle is created, including when the saved value is restored before the handle exists.
- **Icon handle leak:** the GDI icon handle is released after cloning the icon.
- **Saved position off-screen:** the position is validated against connected monitors and recalculated when necessary.
- **Tray anchor:** the default position uses the actual taskbar rectangle rather than assuming a fixed bottom taskbar.
- **Auto-start:** the Run key is compared with `Application.ExecutablePath`, so the checkbox remains correct after moving the executable.
- **Dates and temperatures:** API dates use `TryParseExact` with `InvariantCulture`; temperatures use `MidpointRounding.AwayFromZero`.
- **Place search:** a sequence counter discards stale responses so an older search cannot overwrite a newer one.
- **Painting and cleanup:** fonts and brushes are cached, the widget is double-buffered, text uses `GenericTypographic` with ClearType grid fit, and tray/menu resources are disposed on closing.

## Downloads

- [Windows archive](WinWeather_1.1.1_Windows.zip)
- [Source archive](WinWeather_1.1.1_Source.zip)

No .NET runtime is bundled: Windows 10/11 with .NET Framework 4.x and TLS 1.2 enabled is required.

## License

WinWeather is released under the **Apache License, Version 2.0**. See the [LICENSE](../LICENSE) file for the full license text.

## AI-Assisted Development

WinWeather was developed with the assistance of Artificial Intelligence (AI). AI tools were used to support software design, source code generation, debugging, and documentation.
