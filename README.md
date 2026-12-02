<p align="center">
  <img src="assets/brand/steerium-banner.png" alt="Steerium - turn your phone into a racing wheel" width="100%">
</p>

<p align="center">
  <img alt="Windows 10/11" src="https://img.shields.io/badge/Windows-10%20%2F%2011-0F141B?style=flat-square&labelColor=0F141B&color=2ECC8F">
  <img alt="Android 8+" src="https://img.shields.io/badge/Android-8%2B-0F141B?style=flat-square&labelColor=0F141B&color=2ECC8F">
  <img alt=".NET 8" src="https://img.shields.io/badge/.NET-8-0F141B?style=flat-square&labelColor=0F141B&color=7C6BFF">
  <img alt="240 Hz sensor stream" src="https://img.shields.io/badge/sensor%20stream-240%20Hz-0F141B?style=flat-square&labelColor=0F141B&color=D9FF3F">
  <img alt="Source available" src="https://img.shields.io/badge/licence-source--available-0F141B?style=flat-square&labelColor=0F141B&color=8B97A7">
</p>

<h1 align="center">Steerium</h1>

<p align="center">
  <b>Your phone is the wheel.</b><br>
  Turn it to steer, slide a thumb for throttle and brake, tap for gears.<br>
  Steerium feeds the game a virtual Xbox controller, and sends the game's vibration back to your hands.
</p>

---

## What it does

| | |
| --- | --- |
| **Steer with the phone** | The phone's rotation sensors stream to your PC at up to **240 Hz**. Steering is read from *gravity*, so it cannot drift with the sensor's yaw wander or be thrown off by picking the phone up. |
| **A real control deck** | Analog throttle and brake strips, gear paddles, the full Xbox button set, D-pad, horn, handbrake and a **throttle lock** (cruise). Rearrange every control in the in-app layout editor. |
| **Works with almost any game** | A virtual **Xbox 360 controller** (ViGEmBus) is accepted everywhere. Optionally present a DirectInput **force-feedback wheel** (vJoy) for sims that treat it properly. |
| **Game profiles** | Built-in button layouts for Forza, Euro Truck Simulator 2, Assetto Corsa and GTA V. Make your own, duplicate one as a starting point, and let Steerium **switch automatically when it sees the game start**. |
| **USB first** | The default link is the USB cable, tunnelled over `adb`: low latency, nothing to configure. An opt-in Wi-Fi mode exists for when a cable is impractical. |
| **Force feedback to your hands** | The game's rumble comes back to the phone's vibrator. |
| **A polished Windows app** | Live dashboard with the wheel and pedals, a button tester, tray icon, dark and light themes, a global recentre hotkey, and plain-text diagnostics that never leave the PC. |
| **One-file installer** | A standard Inno Setup wizard that installs the app, the driver and `adb` offline. No .NET, no Android SDK, no hunting for downloads. |

---

## Quick start

> You need a Windows 10/11 PC, an Android 8+ phone with a gyroscope, and a **data-capable** USB cable.

**1. Install on the PC.** Run `Steerium-Setup.exe` from the [Releases](../../releases) page.
Windows will ask for administrator rights (it installs a driver) and, because the installer is not
code-signed yet, SmartScreen may say *Windows protected your PC*: choose **More info → Run anyway**.

**2. Install the phone app.** Copy `Steerium-Phone.apk` to the phone and open it (allow installs from
that source), or push it over USB with `tools\Install-Phone-App.ps1`.

**3. Allow USB debugging on the phone.**
*Settings → About phone →* tap **Build number** seven times, then *Developer options → USB debugging*.
Plug the phone in, set USB mode to **File transfer**, and accept *Allow USB debugging?*

**4. Drive.** Open **Steerium** on the PC and on the phone, then press **Start streaming** on the phone.
The PC app's status card turns green and says **Connected**. Hold the phone straight ahead and tap
**RECENTRE** (or press `Ctrl`+`Alt`+`R`).

**5. In the game,** pick the controller as normal. For a wheel that turns the same angle as your hands, set
the game's wheel rotation to **900°**, matching Steerium's default.

Something not connecting? See **[Troubleshooting](docs/TROUBLESHOOTING.md)**; it walks through the link one
stage at a time.

---

## How it works

```mermaid
flowchart LR
    subgraph Phone["Android phone"]
        S["Rotation sensor<br/>(gravity, 240 Hz)"] --> A["Steerium app<br/>pedals · buttons · layout"]
    end
    A -- "USB, adb forward<br/>(32-byte binary frames)" --> R
    subgraph PC["Windows PC"]
        R["Receiver<br/>unwrap · calibrate · smooth<br/>drift correction"] --> V["ViGEmBus<br/>virtual Xbox 360 pad"]
        R -.-> J["vJoy wheel<br/>(optional)"]
        V --> G(("Game"))
        J -.-> G
    end
    G -. "vibration" .-> R
    R -. "rumble over the same link" .-> A
```

The phone is the controller and does almost no maths; the PC receiver turns raw orientation into a
steering axis, applies your range, deadzone and smoothing, and drives the virtual device. The full pipeline,
the wire protocol and the angle maths are in **[Architecture](docs/ARCHITECTURE.md)**.

---

## Games

Steerium presents a standard controller, so **any game with controller support works**. These have
built-in profiles (a *starting point*, not a verified binding: confirm each game's own control screen):

| Game | Profile | Notes |
| --- | --- | --- |
| Forza Horizon 4 / 5 | `Forza Horizon` | Defaults match Forza's own pad layout. |
| Forza Motorsport | `Forza Motorsport` | |
| Euro Truck Simulator 2 | `Euro Truck Simulator 2` | Handbrake binding varies; check *Options → Controls*. |
| Assetto Corsa | `Assetto Corsa` | The base sim has no horn action. |
| Grand Theft Auto V | `Grand Theft Auto V` | Driving is automatic until you enable manual transmission. |

Tuning for a specific game, including the Forza settings that matter most and the optional vJoy wheel
mode, is in **[Tuning](docs/TUNING.md)**.

---

## Documentation

| Guide | What's in it |
| --- | --- |
| **[User guide](docs/USER-GUIDE.md)** | Installing, connecting, the on-screen controls, throttle lock, game profiles, the phone's settings. |
| **[Tuning](docs/TUNING.md)** | 1:1 steering, response, drift correction, speed-sensitive steering, vJoy. |
| **[Configuration](docs/CONFIGURATION.md)** | Every `config.json` key and command-line flag. |
| **[Troubleshooting](docs/TROUBLESHOOTING.md)** | Staged bring-up and fixes for the common problems. |
| **[Architecture](docs/ARCHITECTURE.md)** | The pipeline, wire protocol and steering maths. |
| **[Development](docs/DEVELOPMENT.md)** | Building from source, tests, tools, the brand and design system. |
| **[Releasing](docs/RELEASING.md)** · **[Store compliance](docs/STORE-COMPLIANCE.md)** | Signing and publishing. |

---

## Build from source

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). Everything else (the Android
toolchain, the Inno Setup compiler) is fetched on demand by the build scripts.

```powershell
dotnet test pc/Steerium.Tests/Steerium.Tests.csproj          # the PC test suite
powershell -ExecutionPolicy Bypass -File installer\Build-Release.ps1   # installer + APK into dist\
```

Details, including building the phone app on its own and regenerating the logo, are in
**[Development](docs/DEVELOPMENT.md)**.

---

## Repository layout

| Path | What it is |
| --- | --- |
| `pc/Steerium/` | The receiver engine: adb bootstrap, fusion, calibration, virtual pad. |
| `pc/SteeriumUI/` | The WPF window around it: dashboard, profiles, settings, tray. |
| `pc/Steerium.Tests/` | The xUnit suite: steering maths, protocol, config, receiver over a loopback socket. |
| `android/` | The Kotlin phone app. |
| `installer/` | The Inno Setup script, release bundler, driver installer and the brand generator. |
| `assets/` | The icon and the generated brand images. |
| `tools/` | A synthetic phone and diagnostic taps for testing without hardware. |
| `docs/` · `legal/` | The guides above; privacy policy and terms. |

---

## Security and privacy

- **Nothing leaves your PC.** There is no telemetry and no account. Diagnostics are plain text files in
  `%LocalAppData%\Steerium\logs\`, pruned after 14 days.
- **The phone's network port is closed to the network by default.** The control stream is unauthenticated, so
  the phone only listens on its own loopback address (which is all USB needs). **Settings → Allow Wi-Fi
  connections** is an explicit opt-in; while it is on, anyone on the same network can connect.
- **Drivers are signature-checked** before the installer runs them unattended, and the build scripts download over HTTPS.
- Found a vulnerability? Please read **[SECURITY.md](SECURITY.md)** first.

---

## Status and limits

- **Unsigned installer.** SmartScreen will warn on first run until a code-signing certificate is in place.
- **ViGEmBus is archived upstream.** It still works on current Windows 10/11 and is what most controller
  tools rely on, but it no longer receives updates.
- **A pad, not a wheel, by default.** Games apply their own steering assists to a gamepad stick;
  [Tuning](docs/TUNING.md) covers turning those off, or using the optional vJoy wheel mode.
- **No Bluetooth.** It was built and removed: Windows' RFCOMM stack would not cooperate on the hardware it
  was developed against, and a transport that cannot be relied on is not shipped.
- **Wi-Fi is opt-in and best-effort.** USB is the supported, low-latency path.
- **Telemetry is off by default.** Features that read a game's Data Out feed (speed compensation, telemetry
  haptics) need it enabled and a game whose Data Out works.

---

## Licence

Steerium is **source-available, all rights reserved** © Clandex Labs. You are welcome to read the code and build
it for your own use; see **[LICENSE](LICENSE)**. The installer is governed by the bundled
[End User Licence Agreement](installer/EULA.txt), and third-party components keep their own licences
(see [THIRD-PARTY-NOTICES](installer/THIRD-PARTY-NOTICES.txt)). Not affiliated with Microsoft, Turn 10,
Playground Games, SCS Software, Kunos Simulazioni, Rockstar Games, or the authors of ViGEmBus or vJoy.
