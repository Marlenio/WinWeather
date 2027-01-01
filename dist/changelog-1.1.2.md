[![License](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](../LICENSE)
![AI Assisted](https://img.shields.io/badge/Development-AI_Assisted-purple)

# WinWeather 1.1.2

**Release date:** 28 December 2026  
**Previous release:** [1.1.1](changelog-1.1.1.md)

WinWeather is a Windows desktop widget that shows a seven-day graphical weather forecast in a transparent, rounded window. It uses Open-Meteo for forecasts and Open-Meteo geocoding for place searches.

## Fixed

- **The coloured outline around the widget is gone.** The rounded rectangle was previously stroked with a light-blue pen, and its anti-aliased edge was blended with the magenta color key. Those seam pixels were not exactly the key colour, so they remained visible as a pink/purple outline. The outline now uses exactly the window colour, and the color key is near-black `RGB(1,1,1)`, so the border has the same colour as the window.
- **Transparent rounded corners and transparency behaviour are preserved.** The new color key does not match any colour drawn inside the widget, so content pixels cannot become transparent accidentally.
- The Info dialog, User-Agent and documentation now identify release **1.1.2**.

## New

None. This is a visual-fix release; existing settings and preferences are kept.

## Downloads

- [Windows archive](WinWeather_1.1.2_Windows.zip)
- [Source archive](WinWeather_1.1.2_Source.zip)

No .NET runtime is bundled: Windows 10/11 with .NET Framework 4.x and TLS 1.2 enabled is required.

## License

WinWeather is released under the **Apache License, Version 2.0**. See the [LICENSE](../LICENSE) file for the full license text.

## AI-Assisted Development

WinWeather was developed with the assistance of Artificial Intelligence (AI). AI tools were used to support software design, source code generation, debugging, and documentation.
