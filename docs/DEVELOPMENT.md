# Development

Building Steerium from source, running its tests, and the tools around it. For how it fits together read
[Architecture](ARCHITECTURE.md) first.

- [What you need](#what-you-need)
- [Layout](#layout)
- [Build and test](#build-and-test)
- [Running without hardware](#running-without-hardware)
- [The window and its themes](#the-window-and-its-themes)
- [Brand assets](#brand-assets)
- [The phone app](#the-phone-app)
- [The web playground (Rust to WebAssembly)](#the-web-playground-rust-to-webassembly)
- [Building a release](#building-a-release)
- [Conventions](#conventions)

## What you need

| For | You need |
| --- | --- |
| The PC app and its tests | Windows 10/11 and the **.NET 8 SDK**. |
| The installer | Everything `installer\Build-Release.ps1` needs: it fetches Inno Setup and the Android toolchain itself ([`Setup-InnoSetup.ps1`](../installer/Setup-InnoSetup.ps1), [`Setup-AndroidToolchain.ps1`](../installer/Setup-AndroidToolchain.ps1)). |
| The phone app | JDK 17 and the Android SDK (the build script above installs a private copy), or Android Studio. |
| The web playground | Rust with the `wasm32-unknown-unknown` target, and Node 20+ for the parity test. Optional. |

Tooling is Windows PowerShell 5.1 compatible: no `&&`, no PowerShell 7 syntax.

## Layout

```
pc/Steerium          the engine and console receiver (.NET 8)
pc/SteeriumUI        the WPF window around it
pc/Steerium.Tests    xUnit tests for both
android/             the phone app (Kotlin)
installer/           Inno Setup script, brand generator, release build
tools/               test and diagnostic scripts
web/playground/      Rust to WebAssembly tuning playground
docs/, legal/        documentation and policies
```

## Build and test

```powershell
dotnet test pc/Steerium.Tests/Steerium.Tests.csproj
dotnet build pc/SteeriumUI/SteeriumUI.csproj -c Release
dotnet run --project pc/Steerium -- --no-pad        # console receiver, no virtual controller
```

The tests need no hardware, no driver and no phone. They include a few that guard the repository itself:

- **`ConfigDocsTests`**: every key in `SteeringConfig` must appear in [CONFIGURATION.md](CONFIGURATION.md), the documented keys must exist, and
  `config.example.json` may only use real keys. Add a setting and the build tells you to document it.
- **`ThemeTests`**: `Dark.xaml` and `Light.xaml` must define exactly the same keys.
- **`PlaygroundParityTests`**: pins `web/playground/golden.json` to the receiver's steering and pedal maths (see below).

## Running without hardware

`tools/fake-phone.ps1` serves the phone's protocol with a sweeping wheel, so the receiver, the window and a game's bindings can be exercised
with nothing plugged in. Start it, then point the PC app at it in **Wi-Fi** mode with the address `127.0.0.1`.
`tools/selftest.ps1` (installed as `Selftest.bat`) runs the whole PC side against it and reports pass/fail per stage.
[Troubleshooting](TROUBLESHOOTING.md#tools) lists the other tools.

## The window and its themes

`pc/SteeriumUI/Themes/Dark.xaml` and `Light.xaml` are swapped at runtime in slot 0 of the application's resources, and every brush is a
`DynamicResource`, so a theme change repaints in place. `Controls.xaml` holds the shared control styles. Animation lives in one place,
`Motion.cs`, and is skipped when Windows' animation setting or the app's **Reduce motion** is on. Rules the design follows: ease-out curves,
under 300 ms, presses scale to 0.97, no gradient text, no heavy shadows. Add a colour to **both** theme files or `ThemeTests` fails.

## Brand assets

The logo is defined once, in [`installer/Brand.ps1`](../installer/Brand.ps1) (colours and geometry). Everything derived from it is generated:

```powershell
powershell -ExecutionPolicy Bypass -File installer\Generate-Brand.ps1
```

This writes the Windows `.ico`, the SVGs and PNGs in `assets/brand`, the installer wizard bitmaps (at 100, 150 and 200 % scale), the
GitHub social preview, and the Android launcher and notification drawables. Never edit those outputs by hand; change `Brand.ps1` and
regenerate.

## The phone app

```powershell
cd android
.\gradlew.bat testDebugUnitTest assembleDebug
```

The APK lands in `android/app/build/outputs/apk/debug/`. It is debug-signed; see [Releasing](RELEASING.md) for store signing. The phone's design
tokens are in `Palette.kt` and mirror the PC themes.

## The web playground (Rust to WebAssembly)

`web/playground` is a small Rust crate and a static page that draws the steering, pedal and smoothing curves live as you move the settings.
It is documentation you can touch, **not part of the app**: the receiver is C# and does not run this code.

```powershell
cd web\playground
cargo build --release --target wasm32-unknown-unknown
copy target\wasm32-unknown-unknown\release\steerium_core.wasm .
python -m http.server 8765        # then open http://localhost:8765
```

Opening `index.html` straight from disk will not work, because browsers refuse to `fetch` the module from a `file://` page.

**Why it cannot drift.** `src/lib.rs` is a line-for-line port of `SteeringPipeline.MapToAxis` and `MapPedal` plus the smoothing update.
`golden.json` holds a few thousand inputs with the **C#** outputs. Two checks use it:

| Check | Fails when |
| --- | --- |
| `PlaygroundParityTests` (in the .NET suite) | the C# maths changed and `golden.json` was not regenerated |
| `node web/playground/test/parity.mjs` | the Rust build disagrees with `golden.json` (tolerance 1e-12) |

If you change the maths on purpose, update the Rust, then regenerate the file and re-run both:

```powershell
$env:STEERIUM_WRITE_GOLDEN = '1'
dotnet test pc/Steerium.Tests --filter PlaygroundParity
Remove-Item Env:STEERIUM_WRITE_GOLDEN
node web/playground/test/parity.mjs
```

CI runs both checks. `.github/workflows/pages.yml` builds the module and publishes the page to GitHub Pages when `web/playground` changes
on `main`; enable Pages (source: *GitHub Actions*) in the repository settings once.

## Building a release

```powershell
powershell -ExecutionPolicy Bypass -File installer\Build-Release.ps1
```

Produces `dist\Steerium-Setup.exe` (the installer, with the ViGEmBus driver and `adb` inside) and `dist\Steerium-Phone.apk`. Useful switches:
`-SkipApk`, `-SkipInstaller` (stage the files without compiling), `-SkipVJoy`, `-SingleFile`. The third-party installers come from
`installer\vendor` when present, otherwise they are downloaded and signature-checked; see [`installer/vendor/README.md`](../installer/vendor/README.md).
Signing, versioning and store submission are in [Releasing](RELEASING.md) and [Store compliance](STORE-COMPLIANCE.md).

## Conventions

- Keep the engine's maths in `SteeringPipeline`; the window and the phone only display and send.
- Anything a user can set is a documented `config.json` key (the tests enforce it) and, where it should be live-editable, a control in Settings.
- No telemetry, no network access beyond the phone link and the game's local Data Out port. Bluetooth is deliberately not a transport.
- Never commit driver installers, signing keys, `config.json` from a real machine, or logs. `.gitignore` covers them; check before adding.
- Change the licence-sensitive files (`LICENSE`, `legal/`) only with a lawyer's input; they are templates, not advice.
