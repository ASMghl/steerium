# Vendored driver installers

`Build-Release.ps1` bundles these into `Steerium-Setup.exe` so the installer works with no internet connection.

| File | What it is | Where it comes from |
| --- | --- | --- |
| `ViGEmBus_1.22.0_x64_x86_arm64.exe` | The virtual Xbox 360 controller driver | [nefarius/ViGEmBus releases](https://github.com/nefarius/ViGEmBus/releases) |
| `vJoySetup.exe` | The optional virtual DirectInput device | [vJoy](https://github.com/njz3/vJoy/releases) (see `Build-Release.ps1` for the exact source it expects) |
| `AddvJoyFFB.reg`, `RemvJoyFFB.reg` | Registers / removes vJoy's force-feedback classes | Shipped with vJoy; small enough to keep in git |

The `.exe` files are **not committed** (see `.gitignore`): they are third-party binaries, large, and each has its own licence.
If they are missing, `Build-Release.ps1` downloads them and checks their signatures. Their licences are in
`installer/THIRD-PARTY-NOTICES.txt`.
