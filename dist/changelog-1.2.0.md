[![License](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](../LICENSE)
![AI Assisted](https://img.shields.io/badge/Development-AI_Assisted-purple)

# WinWeather 1.2.0

**Release date:** 1 January 2027  
**Previous release:** [1.1.2](changelog-1.1.2.md)

WinWeather is a Windows desktop widget that shows a seven-day graphical weather forecast in a transparent, rounded window. It uses Open-Meteo for forecasts and Open-Meteo geocoding for place searches.

## Fixed and improved

- **Refresh race condition:** changing the location or requesting a refresh during an active download queues the latest request and discards stale responses.
- **JSON parsing:** replaced regex parsing with `JavaScriptSerializer`; `null`, empty, missing, escaped, decimal and exponential values are handled without shifting day or temperature columns.
- **IP geolocation:** the city name is used only when both coordinates are valid; invalid data keeps the explicit Rome fallback and is logged.
- **HTTP robustness:** only transient failures are retried, `Retry-After` is honored with a bounded delay, and responses are capped at 1 MB.
- **DPI and multi-monitor support:** per-monitor DPI awareness, `WM_DPICHANGED` resource recreation, and enumeration of all taskbar windows for the default position.
- **Search synchronization:** the geocoding sequence counter is visible across threads, and the location dialog no longer applies a second automatic scale.
- **Reliability and cleanup:** auto-start creates the Run key when needed and refreshes the checkbox; Win32 failures are logged; GDI resources are disposed; long header and error text is truncated with an ellipsis.
- The Info dialog, User-Agent, build instructions and documentation now identify release **1.2.0**.

## Downloads

- [Windows archive](WinWeather_1.2.0_Windows.zip)
- [Source archive](WinWeather_1.2.0_Source.zip)

No .NET runtime is bundled: Windows 10/11 with .NET Framework 4.5 or later and TLS 1.2 enabled is required.

## License

WinWeather is released under the **Apache License, Version 2.0**. See the [LICENSE](../LICENSE) file for the full license text.

## AI-Assisted Development

WinWeather was developed with the assistance of Artificial Intelligence (AI). AI tools were used to support software design, source code generation, debugging, and documentation.
