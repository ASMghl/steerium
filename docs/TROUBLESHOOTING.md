# Troubleshooting

Find your symptom, or work through [the staged bring-up](#staged-bring-up), which isolates the link one stage at a time
so each failure points at one cause.

**Start here:** the sidebar's status card in the PC app says what it thinks is wrong, in plain language, and **Activity**
shows everything the receiver reported. A log for each day is in `%LocalAppData%\Steerium\logs\` (Settings → Open logs
folder); paste the relevant stretch into an issue.

## Quick fixes

| Symptom | Likely cause and fix |
| --- | --- |
| Status stays **Waiting** | The phone app isn't streaming (press **Start streaming**), USB debugging isn't authorised, or the cable is charge-only. See [Connecting](USER-GUIDE.md#connecting). Run `adb devices`: the phone should say `device`, not `unauthorized` or nothing. |
| `adb devices` shows `unauthorized` | Unlock the phone and accept *Allow USB debugging?*. Tick *Always allow*. If the prompt never appears, toggle USB debugging off and on, or *Revoke USB debugging authorisations* in Developer options. |
| `adb devices` shows nothing | A charge-only cable, USB mode set to *Charging only*, or a USB port/hub issue. Try another cable and port, and set the phone to *File transfer*. |
| Status shows **Problem** | Read the line under it; it carries the receiver's own error (a missing driver, for instance). The same text is in Activity. |
| **No signal** | Connected but nothing is arriving, so the controls are centred on purpose. The phone app may have been backgrounded or battery-optimised. Keep it in the foreground, and exempt it from battery optimisation if the stream dies after a minute. |
| No controller appears in the game | **ViGEmBus** isn't installed. Re-run `Steerium-Setup.exe`. Then run `Selftest.bat` in the install folder; if it passes, the driver and pad are fine and the problem is the game's bindings. |
| Steering is reversed | Flip **Invert steering** in Settings. |
| Wheel starts off-centre or wanders | Hold the phone as you'll drive and tap **RECENTRE** (`Ctrl`+`Alt`+`R`). Drift correction handles slow settling; see [Tuning](TUNING.md#drift-correction). |
| Car turns less than the phone does | Almost always the game's own gamepad assists. See [Tuning](TUNING.md#speed-sensitive-steering). |
| A game button doesn't do the right thing | Open **Game Profiles**, check the mapping against the game's controls screen, and use the **Tester** to confirm the phone's button reaches the PC. |
| A game profile didn't apply automatically | Auto-switch only recognises specific game executables and only acts when a game *newly appears*. A renamed or repacked game won't match. Pick the profile and press **Run profile**. |
| vJoy installed but the game shows no wheel | Restart Windows (DirectInput caches capabilities), then check the force-feedback registration. See [Tuning](TUNING.md#vjoy-a-wheel-instead-of-a-pad). |
| Settings don't seem to apply | Steering and button values apply when the receiver (re)starts. Press **Stop** then **Start**, or apply a game profile (which restarts it for you). |
| SmartScreen blocks the installer | The installer isn't code-signed yet. **More info → Run anyway**. |
| Wi-Fi mode can't connect | On the phone, **Allow Wi-Fi connections** must be on and streaming restarted; both devices on the same network; no router client isolation; the address typed exactly as the phone shows it. |

## Staged bring-up

Do these in order. Each isolates a different failure. They use the console build, `Steerium.exe`, in the install folder (or
`dotnet run --project pc/Steerium --` from source).

### 0. The PC side on its own

Double-click **`Selftest.bat`** in the install folder. It starts a synthetic phone, runs the receiver against it, watches
XInput and prints a pass/fail for each part:

```
PASS  ViGEmBus driver installed      found
PASS  Receiver stays running         connected to the synthetic phone
PASS  Virtual controller appears     slot 0, 606 samples
PASS  Steering axis moves            left stick X -31140 .. 20949
PASS  Throttle is analog             right trigger 0 .. 255 of 255
PASS  Brake is analog                left trigger 0 .. 255 of 255
PASS  Gear shift reaches the game    saw RB on 26 of 606 samples
PASS  Game vibration reaches phone   sent 2 updates, e.g. {"r":[234,117]}
```

If it passes, the driver, pad, steering maths and both pedals are good, and any later problem is the phone or the game's
bindings. (This is a better check than `joy.cpl`, which shows a DirectInput view and merges the two triggers into one axis.)

### 1. Sensor readings look sane

Launch the phone app and press **Start streaming**, then watch its log:

```powershell
adb logcat -s Steerium
```

Expect a sensor rate around 50-90 Hz (what the phone's hardware delivers, regardless of the 240 Hz *requested*), quaternion
components in −1..1, and no NaNs. Rotate the phone and confirm the numbers move smoothly and settle when you stop.

### 2. The phone's port is reachable

Over USB, with the phone's Wi-Fi off so you know which path you're testing:

```powershell
adb devices
adb forward tcp:5005 tcp:5005
powershell -File tools/tcp-tap.ps1 -Count 20
```

Expect 20 lines of data. (From here on the PC app runs `adb forward` for you.) For **Wi-Fi**, enable *Allow Wi-Fi
connections* on the phone, then `tcp-tap.ps1 -TargetHost <phone-address> -Count 20`; if nothing arrives, check both devices
are on one subnet and that the router has client isolation off.

### 3. The steering pipeline

The default `steeringAxis` (`gravityRoll`) works for a normal landscape driving grip with no setup. If you mount the phone
somewhere unusual (screen close to flat, not hand-held), probe the alternatives:

```powershell
Steerium.exe --no-pad --probe
```

Hold the phone the way you'll drive and turn it like a wheel. Seven candidate angles print live; the right one moves about
1:1 with the turn and stays near zero for other motions. Put its name in `config.json` as `steeringAxis` (or press `A` to
cycle and `S` to save). Then check the mapped output:

```powershell
Steerium.exe --no-pad
```

Hold straight ahead, press `R` to recentre, and turn. `out` should reach +1.000 at about 450° one way for the default 900°
range (about 75° with a 150° range), sit at 0.000 centred, and move without steps or jitter.

### 4. The virtual controller

```powershell
Steerium.exe
joy.cpl
```

In the Windows controller panel pick *Xbox 360 Controller for Windows → Properties*; the X axis should track the phone. Verify
this before launching a game. For a per-axis, per-button view of what a game receives, `tools\xinput-monitor.ps1` prints the
raw XInput state.

### 5. The game

Launch the game with Steerium already running; it should treat the virtual pad as a normal Xbox controller. Recentre with
`Ctrl`+`Alt`+`R`, which works while the game has focus.

## Tools

| Tool | Use |
| --- | --- |
| `tools/selftest.ps1` (`Selftest.bat`) | The whole PC side against a synthetic phone. |
| `tools/fake-phone.ps1` | Serves the phone's protocol with a sweeping wheel, so the receiver, pad and game bindings can be tested with no hardware. |
| `tools/xinput-monitor.ps1` | Shows exactly what XInput reports; the view the game gets. |
| `tools/tcp-tap.ps1` | Dumps the raw phone stream over TCP. |
| `tools/telemetry-tap.ps1` | Listens on a game's Data Out port with Steerium out of the way, to tell upstream (game) problems from downstream (config) ones. |
| `tools/Install-Phone-App.ps1` | Pushes the APK to a USB-connected phone. |
