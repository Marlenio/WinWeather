[![License](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](../LICENSE)
![AI Assisted](https://img.shields.io/badge/Development-AI_Assisted-purple)

# WinWeather 1.1.0

WinWeather is a Windows desktop widget that shows a seven-day graphical weather forecast in a transparent, rounded window. It uses Open-Meteo for forecasts and Open-Meteo geocoding for place searches.

## New

- **Choose location…**: search and select a place through the Open-Meteo geocoding API; the choice is saved, with an option to return to automatic IP location.
- **Always on top**: a checkable menu item keeps the widget above other windows; the preference is saved and restored.

## Fixed

- The geocoding parser now reads numeric `latitude` and `longitude` values; previously only quoted strings were matched.
- The Info dialog and User-Agent were updated to release **1.1.0**.

## Downloads

- [Windows archive](WinWeather_1.1.0_Windows.zip)
- [Source archive](WinWeather_1.1.0_Source.zip)

No .NET runtime is bundled: Windows 10/11 with .NET Framework 4.x and TLS 1.2 enabled is required.

## License

WinWeather is released under the **Apache License, Version 2.0**. See the [LICENSE](../LICENSE) file for the full license text.

## AI-Assisted Development

WinWeather was developed with the assistance of Artificial Intelligence (AI). AI tools were used to support software design, source code generation, debugging, and documentation.
