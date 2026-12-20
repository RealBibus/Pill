# Pill

[![GitHub](https://img.shields.io/badge/GitHub-RealBibus%2FPill-181717?logo=github)](https://github.com/RealBibus/Pill)
[![Supported](https://img.shields.io/badge/Supported-active%20development-brightgreen)](https://github.com/RealBibus/Pill)
[![.NET 10 / Avalonia](https://img.shields.io/badge/.NET%2010%20%2F%20Avalonia-512BD4?logo=dotnet&logoColor=white)](https://avaloniaui.net)

Pill is a topmost media capsule for Windows and Linux. The UI is rendered with
[Avalonia](https://avaloniaui.net), so the same build runs on both systems.

- Windows 10 1809+ and .NET 10.
- Linux with X11 (also through XWayland) and .NET 10.

## Screenshots

| Compact | Expanded |
| --- | --- |
| ![Compact capsule](docs/screenshots/pill-compact.png) | ![Expanded capsule](docs/screenshots/pill-expanded.png) |

| Tray menu | Installer |
| --- | --- |
| ![Tray menu](docs/screenshots/tray-menu.png) | ![Installer](docs/screenshots/installer.png) |

## Features

- Fixed-size topmost capsule, centered at the top: 380×66 collapsed, 480×330 expanded. The compact capsule always shows the clock and weather — icon and temperature in °C/°F — alongside the current cover, title and artist. The expanded capsule has a larger dedicated WEATHER card beside the player, plus clock, listening timer, battery/network status and the dropshelf. The background is slightly translucent, with a black gradient, 16% accent layer and 320 ms transitions. The collapsed capsule passes clicks through to the app behind it; the expanded capsule keeps its buttons and dropshell.
- System media player through SMTC on Windows and through MPRIS on Linux: cover art, title, artist, album, source, track progress, previous/play/pause/next. Buttons fall back to hardware media keys.
- Live system output waveform and 7-band FFT equalizer from 30 Hz to 16 kHz. Capture runs only while the capsule is expanded and a track is playing; visual updates are capped at 20 fps and no per-frame work runs while collapsed, hidden or in a game. Windows records the WASAPI loopback stream, Linux records the PulseAudio monitor of the default sink (PipeWire included).
- Ambient color from the current cover art: hues are weighted by area and chroma, blended on the color wheel, then normalized into a clean accent. Dark and black covers fall back to the default accent — stray tints on a mostly black cover would otherwise win the histogram and produce a random color. No active-window sampling. The color is applied as soon as the cover changes and transitions in 320 ms. Fallback accent: `#5B8CFF`.
- Status row: clock, listening timer, real battery levels (from `DEVPKEY_Device_BatteryLevel` on Windows, from `/sys/class/power_supply` on Linux), phone-like devices excluded, unsupported devices shown as `—`, network strength from the default route. Listening time is saved to `settings.json` and survives app restarts and updates.
- Dropshelf: drag files onto the capsule, drag them back out as a real `FileDrop`, clear the shelf from the tray menu.
- Hides automatically and suspends all audio, rendering and polling in borderless fullscreen games, but stays visible in fullscreen windows that have close, minimize and maximize controls. On Linux the foreground window is inspected through X11.
- Tray menu with `AMBIENT`, `WEATHER`, `SYSTEM` and `UPDATES`, identical on both systems. A dark translucent panel keeps it readable over any window. It closes on an outside click, `Esc`, or a second click on the tray icon.
- Separate hand-written installer. No Inno Setup.
- Signed OTA updates from GitHub Releases with deferred installation and automatic restart. Available only in installed builds.

## Controls

- Hover the capsule to expand it; move away to collapse it. While collapsed, mouse clicks go to the app underneath. In the expanded state, click the capsule to collapse it and use its buttons.
- Click the palette button or use `AMBIENT` in the tray menu to toggle ambient color.
- Use the media buttons for the active media session.
- Drop files on the capsule, then drag the shelf chips into other apps.
- Click the tray icon to open the menu.

## Install

### Windows

```powershell
Pill.Installer.exe
Pill.exe --install
```

For a single-file distribution, use `Pill.Installer-1.0.1-win-x64.exe`. It is a
self-contained executable with the app payload embedded, so no adjacent DLLs or
ZIP are needed to install. The installer itself does not require .NET; Pill
still requires .NET 10 at runtime.

Silent mode:

```powershell
Pill.Installer.exe --install
Pill.Installer.exe --uninstall
```

The installer copies the app to `%LOCALAPPDATA%\Pill\app`, creates a Start menu shortcut, a Run entry and an uninstall registry entry. Uninstall keeps `settings.json`.

### Linux

Unpack the release and run the bundled installer:

```bash
tar -xzf Pill-1.0.1-beta-linux-x64.tar.gz
cd Pill-1.0.1-beta-linux-x64
./install.sh
```

`install.sh` copies the app to `~/.local/share/Pill/app`, links `~/.local/bin/Pill`, writes the menu and autostart desktop entries and keeps `settings.json` on uninstall. `./install.sh --uninstall` removes it again. `Pill --install` and `Pill --uninstall` do the same from inside the app.

### Linux requirements

- X11 session. Avalonia does not run on a native Wayland session; use XWayland there.
- `libX11`, `libICE`, `libSM`, `fontconfig` and `libGL`.
- A StatusNotifier/AppIndicator host for the tray icon. GNOME needs the `libayatana-appindicator` extension, KDE and most desktops provide it out of the box.
- PulseAudio or PipeWire with `parec` (part of `pulseaudio-utils`) for the waveform and the equalizer. The rest of the app works without them.

## Settings

Settings are stored in `%LOCALAPPDATA%\Pill\settings.json` on Windows and in
`~/.local/share/Pill/settings.json` on Linux:

```json
{
  "AmbientColorEnabled": false,
  "AutoStart": true,
  "AutoUpdate": true,
  "UpdateChannel": "beta",
  "AutoExpand": true,
  "AutoHideMs": 180,
  "EqualizerGain": 1.0,
  "WaveformGain": 1.0,
  "ListeningSeconds": 0,
  "WeatherCity": "",
  "WeatherCountry": "",
  "WeatherUnit": "C",
  "UseDeviceLocation": false,
  "HideInGames": true
}
```

`AmbientColorEnabled`, `AutoStart`, `AutoUpdate`, `UpdateChannel`, weather settings and `HideInGames` are also available in the tray menu.

## Weather configuration

Set the city, country code, °C/°F unit and device-location permission in `WEATHER` in the tray menu, or directly in `settings.json`. `Detect my location` requests the Windows location API and saves the result; on Linux the location is resolved by IP. With no city set, Pill resolves the location by IP and caches it next to `settings.json`. Weather refreshes every 15 minutes.

`weather.local.json` in the app directory, or `%LOCALAPPDATA%\Pill\weather.json`, is only for a private endpoint, an optional API key or a fixed coordinate override. The file is gitignored and is not included in releases.

```json
{
  "Endpoint": "https://api.open-meteo.com/v1/forecast",
  "ApiKey": "",
  "Latitude": null,
  "Longitude": null
}
```

Open-Meteo does not require an API key.

## Updates

Releases publish these assets separately: `manifest.json`, `manifest.sig` and every file listed in the manifest. Asset names must match the `asset` fields.

The updater verifies the RSA/SHA256 manifest signature and the SHA256 hash of each file, downloads changed files into `app-<version>`, then switches `current.json`. It checks on startup and every 2 hours, and can be triggered manually from `UPDATES`.

Channels: `beta` and `stable`. The manifest also controls rollout percentage and release notes. Updates can be installed immediately with restart or deferred until exit. Windows and Linux use the same format, with `entry` set to `Pill.exe` and `Pill` respectively.

## Build

The cross-platform app lives in `Pill.Avalonia`:

```powershell
dotnet build .\Pill.Avalonia\Pill.Avalonia.csproj
.\Pill.Avalonia\bin\Debug\net10.0-windows10.0.17763.0\Pill.exe
```

On Linux:

```bash
dotnet build ./Pill.Avalonia/Pill.Avalonia.csproj
./Pill.Avalonia/bin/Debug/net10.0/Pill
```

`Pill` is the original WPF implementation of the same product. It is kept for
reference and for the hand-written Windows installer, but new work goes into
`Pill.Avalonia`.

Release payload and signed manifest:

```powershell
.\publish.ps1 -Version 1.0.1 -Channel beta -RolloutPercent 100 -Runtime win-x64 -PfxPath .\updates\pill-update.pfx -PfxPassword "<password>"
.\publish.ps1 -Version 1.0.1 -Channel beta -RolloutPercent 100 -Runtime linux-x64 -PfxPath .\updates\pill-update.pfx -PfxPassword "<password>"

# One self-contained Windows installer with embedded app payload:
.\publish.ps1 -Version 1.0.1 -Channel beta -RolloutPercent 100 -Runtime win-x64 -SingleFile -PfxPath .\updates\pill-update.pfx -PfxPassword "<password>"
```

The same release can be produced on a Linux host without PowerShell:

```bash
./publish-linux.sh --version 1.0.1 --channel beta --rollout 100
```

The PFX file is private. Do not publish it. Release notes are read from [RELEASE_NOTES.md](RELEASE_NOTES.md).

---

## License

Licensed under the [RealBibus Source-Available License 1.0](LICENSE). Non-commercial use requires attribution to RealBibus. Commercial use requires prior written agreement and a revenue share of 2–5%.

---

Supported - active development, monthly updates
