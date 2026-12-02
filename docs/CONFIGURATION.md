# Configuration reference

Steerium's receiver reads `config.json`. Most people never need to open it: the window's Settings and
Game Profiles pages edit it for you. This page documents every key and every command-line flag.

## Where the files live

| File | Location | What it holds |
| --- | --- | --- |
| `config.json` | `%LocalAppData%\Steerium\` | Steering, pedals, buttons, drift correction, output device. The receiver's contract. |
| `ui.json` | `%LocalAppData%\Steerium\` | Window preferences only: theme, close behaviour, auto-start, splash, reduce motion, auto-apply profiles, connection mode. |
| `profiles.json` | `%LocalAppData%\Steerium\` | Your own game profiles. |
| `logs\` | `%LocalAppData%\Steerium\` | One plain-text diagnostic log per day, pruned after 14 days. |

`config.json` is created with defaults on first run, and the installer writes one pointing at the bundled
`adb`. An older config next to the executable is copied across once. Any key you leave out takes its default,
so a hand-edited file only needs the values you change. A minimal starting point is
[`pc/Steerium/config.example.json`](../pc/Steerium/config.example.json).

> The window's own Settings page and the receiver both write `config.json`. Changes to the **steering and
> button** values take effect when the receiver (re)starts; applying a game profile restarts it for you.

## Keys

### Connection

| Key | Default | Meaning |
| --- | --- | --- |
| `port` | `5005` | Local port the PC connects to (the PC end of the `adb forward`). |
| `phonePort` | `5005` | Port the phone app listens on (the device end of the forward). |
| `autoAdbForward` | `true` | Run `adb forward` on startup. |
| `adbPath` | `""` | Explicit path to `adb.exe`. Empty means: the bundled copy, then `PATH`, then the usual SDK locations. |
| `signalTimeoutMs` | `400` | Centre the stick if no sample arrives within this long. |
| `acceptRemoteRecenter` | `true` | Let the phone's RECENTRE button recalibrate straight-ahead. |
| `recenterHotkey` | `Ctrl+Alt+R` | System-wide recentre hotkey. Letters, digits and F1-F24, with `Ctrl`/`Alt`/`Shift`/`Win`. |
| `useRemoteRange` | `true` | Let the phone's steering-range slider override `rangeDegrees` while connected. |

### Steering

| Key | Default | Meaning |
| --- | --- | --- |
| `steeringAxis` | `gravityRoll` | How the angle is read: `gravityRoll`, `twistX`, `twistY`, `twistZ`, `roll`, `pitch` or `yaw`. See [Architecture](ARCHITECTURE.md#how-the-steering-angle-is-computed). Compare them live with `--probe`. |
| `invert` | `true` | Flip the steering direction. |
| `rangeDegrees` | `900` | Total rotation **lock to lock**, as a real wheel is quoted: 900 is 2.5 turns, 450 each way. Smaller is more sensitive. |
| `deadzoneDegrees` | `0` | Dead band around centre. Zero means every degree counts. |
| `steeringCurve` | `1.0` | Response shape. 1.0 is linear; below 1 sharpens small turns, above 1 calms the centre. |
| `smoothing` | `0.35` | Exponential-average factor. 1.0 is raw, lower is steadier and laggier. |

### Drift correction

Continuously nudges "centre" toward where the wheel is actually resting while you hold it nearly still and
near straight. See [Tuning](TUNING.md#drift-correction).

| Key | Default | Meaning |
| --- | --- | --- |
| `autoRecenter` | `true` | Master switch for drift correction. |
| `autoRecenterAngleThresholdDegrees` | `10.0` | Correction only acts inside this band around centre. |
| `autoRecenterPedalThreshold` | `0.05` | How close to released (0-1) both pedals must be to count as idle. |
| `driftStillnessDegreesPerSecond` | `8.0` | Correction only acts while turning slower than this. |
| `driftCorrectionFastMs` | `1200` | Correction time constant when both pedals are idle (parked or coasting). |
| `driftCorrectionSlowMs` | `75000` | Correction time constant while driving. Deliberately very slow. |
| `driftDwellMs` | `4000` | While driving, how long the wheel must already have sat still before correction may start at all. Skipped when both pedals are idle. |
| `driftMaxDegrees` | `45.0` | Ceiling on the accumulated correction. |

### Pedals and buttons

| Key | Default | Meaning |
| --- | --- | --- |
| `pedalDeadzone` | `0.02` | Ignore pedal travel below this fraction, then re-normalise. |
| `throttleCurve` | `1.0` | Response exponent. 1.0 is linear; above 1 gives finer control low down. |
| `brakeCurve` | `1.0` | The same, for the brake. |
| `pedalSmoothing` | `0.6` | Exponential-average factor for both pedals. Higher is more responsive. |
| `buttonMinHoldMs` | `60` | Minimum time any button stays held, so a quick tap is never missed. |
| `gearUpButton` | `RightShoulder` | Xbox button the up paddle sends. |
| `gearDownButton` | `LeftShoulder` | Xbox button the down paddle sends. |
| `hornButton` | `LeftThumb` | Xbox button the horn sends. Match the game's own horn binding. |
| `handbrakeButton` | `A` | Xbox button the handbrake sends. |
| `cruiseBrakeCutoff` | `0.5` | Brake fraction (0-1) that releases the throttle lock outright. A lighter brake only backs it off for that instant. |
| `cruiseMinEngageThrottle` | `0.05` | Least throttle the lock will engage at; below this the pedal counts as released. |

**Button names** (for every `*Button` key): `A`, `B`, `X`, `Y`, `LeftShoulder` / `LB`, `RightShoulder` / `RB`,
`LeftThumb`, `RightThumb`, `Up`, `Down`, `Left`, `Right`, `Start`, `Back`.

### Output device

| Key | Default | Meaning |
| --- | --- | --- |
| `output` | `vigem` | `vigem` for a virtual Xbox 360 pad, `vjoy` for a DirectInput device a game may treat as a wheel. See [Tuning](TUNING.md#vjoy-a-wheel-instead-of-a-pad). |
| `vJoyDevice` | `1` | vJoy device number, 1-16, as shown in *Configure vJoy*. |
| `vJoySteeringAxis` | `X` | vJoy axis for steering: `X`, `Y`, `Z`, `RX`, `RY`, `RZ`, `SL0`, `SL1`. |
| `vJoyThrottleAxis` | `Y` | vJoy axis for throttle. |
| `vJoyBrakeAxis` | `Z` | vJoy axis for brake. |

### Game telemetry and vibration

Off by default. Telemetry needs the game's *Data Out* feed (Forza's is on UDP); some installs have it broken,
and `tools/telemetry-tap.ps1` tells you in one run whether yours works.

| Key | Default | Meaning |
| --- | --- | --- |
| `telemetryEnabled` | `false` | Listen to the game's Data Out telemetry (needed for speed compensation and telemetry haptics). |
| `telemetryPort` | `5300` | Port to point Data Out at. |
| `speedCompensation` | `1.0` | How hard to cancel the game's speed-sensitive steering. 0 disables it. Needs telemetry. |
| `maxSpeedGain` | `4.0` | Ceiling the speed gain eases into, so one bad frame cannot spike the steering. |
| `speedGainSmoothingMs` | `400` | How gradually the gain follows a change. Larger is smoother. |
| `sendRumbleToPhone` | `true` | Forward the game's force feedback to the phone's vibrator. |
| `hapticsFromTelemetry` | `true` | Build vibration from telemetry instead of the pad's rumble motors (only has an effect when telemetry is arriving). |
| `engineHaptics` | `0.40` | Strength of the engine-load buzz. 0 disables. |
| `engineHapticsThreshold` | `0.75` | Fraction of the rev range where engine vibration starts building. |
| `slipHaptics` | `0.85` | Strength of wheelspin, lockup and slide vibration. |
| `surfaceHaptics` | `0.70` | Strength of kerb, gravel and rumble-strip vibration. |
| `hapticsScale` | `1.0` | Overall multiplier on telemetry haptics. 0 silences them. |

## Command-line flags

`Steerium.exe` (the console build) and the window share the same engine and the same flags; the window passes
`--config` itself.

| Flag | Meaning |
| --- | --- |
| `--config <path>` | Config file to use (default: `config.json` next to the executable, created if missing). |
| `--host <address>` | Connect straight to this address instead of running `adb forward`. For Wi-Fi, or a synthetic phone. |
| `--port <number>` | Override the port from the config. |
| `--no-adb` | Skip the `adb forward` step. |
| `--no-pad` | Skip the virtual controller and just print the steering value. |
| `--probe` | Print every candidate steering angle at once so you can pick `steeringAxis`. |
| `--raw` | Dump the samples coming off the phone as they arrive. |
| `-h`, `--help` | Show the built-in help. |

Console keys while it runs: `R` recentre · `A` cycle axis · `I` invert · `[` `]` range · `D` deadzone ·
`-` `=` smoothing · `S` save to config · `Q` / `Esc` quit.
