# WinWeather

**Release 1.0** — by Strata & Qwen4

Widget desktop per Windows che mostra le previsioni meteo grafiche a 7 giorni (oggi + 6) in una finestra trasparente con angoli arrotondati, stile widget da scrivania. Localizzazione italiana.

## Funzionalità principali

- **Icona nella tray bar**: l'app all'avvio parte ridotta a icona nella barra di sistema, con un'icona a forma di sole.
  - Click **sinistro** sull'icona: mostra/nasconde la finestra delle previsioni.
  - Click **destro** sull'icona: apre il menu contestuale.
- **Finestra meteo**: 7 colonne (nome giorno, data, icona del tempo, temperatura max/min), con nome del luogo e data corrente nell'intestazione.
- **Posizione della finestra**:
  - Default: sopra l'icona del sole nella tray bar, rimanendo sempre completamente visibile anche a risoluzioni basse o con l'icona vicina al bordo destro dello schermo.
  - Se si sposta la finestra trascinandola, la nuova posizione viene memorizzata nel registro (`HKCU\Software\WinWeather`, valori X/Y) e ripristinata anche dopo il riavvio dell'app o di Windows.
- **Menu contestuale** (tasto destro sull'icona tray):
  - *Trasparenza finestra*: slider che agisce in tempo reale sull'trasparenza della finestra.
  - *Avvio automatico*: attiva/disattiva l'avvio all'avvio di Windows (chiave `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, valore `WinWeather`).
  - *Info*: mostra il numero di release (1.0).
  - *Esci*: chiude l'applicazione e rimuove l'icona dalla tray bar.
- **Effetti visivi**: finestra layered (`WS_EX_LAYERED`) con color key magenta per gli angoli arrotondati trasparenti e alpha uniforme per l'effetto "vetro".
- **Icona**: la stessa icona a sole è usata nella tray bar e nell'eseguibile compilato.

## Dati meteo

- Previsioni: [Open-Meteo](https://open-meteo.com) — API libera, senza chiave.
- Posizione: geolocalizzazione via IP (ipapi.co), con fallback su Roma (41.8919, 12.5113).

## Requisiti

- Windows 10/11 con .NET Framework 4.x (già presente nelle versioni moderne di Windows).

## Compilazione

Dal root del workspace, con il compilatore di .NET Framework 4:

```
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /win32icon:WinWeather\WinWeather.ico /out:WinWeather\WinWeather.exe /reference:System.dll,System.Drawing.dll,System.Windows.Forms.dll WinWeather\Program.cs
```

## Installazione / distribuzione

- Eseguibile: `C:\Program Files\WinWeather\WinWeather.exe`
- Sorgenti e risorse (`Program.cs`, `WinWeather.ico`, `README.md`): `D:\Nextcloud\Software_&_Driver\Windows\WinWeather (by Strata & Qwen4)`

## File del progetto

| File | Descrizione |
|------|-------------|
| `Program.cs` | Sorgente completo dell'applicazione (singolo file) |
| `WinWeather.exe` | Eseguibile compilato con icona a sole incorporata |
| `WinWeather.ico` | Icona a sole usata per l'eseguibile e la tray bar |
| `README.md` | Questo documento |