# Architecture

How Steerium turns a phone's rotation into a game controller. If you only want to *use* it, you don't need this page.

- [The pipeline](#the-pipeline)
- [Components](#components)
- [Threading and the window](#threading-and-the-window)
- [How the steering angle is computed](#how-the-steering-angle-is-computed)
- [Wire protocol](#wire-protocol)
- [The phone app](#the-phone-app)

---

## The pipeline

```
Android phone
  TYPE_GAME_ROTATION_VECTOR (240 Hz requested; the device delivers what it can)
  + analog pedals, the full Xbox button set, gear paddles, RECENTRE, CRUISE
        │
        │   32-byte binary frames
        │   over  adb forward  (USB)  - or TCP (Wi-Fi, opt-in)
        ▼
PC receiver  (pc/Steerium)
  decode → angle (gravityRoll) → unwrap past ±180° → calibrate → drift-correct
        → clamp to full lock → deadzone → curve → exponential smoothing → axis
  pedals: deadzone → curve → smoothing → trigger
  buttons: held bitmask → minimum hold → pad buttons
        │
        ▼
ViGEmBus virtual Xbox 360 pad        (or: vJoy DirectInput wheel)
        │
        ▼
the game, which reads it as an ordinary controller

and back the other way, over the same link:
  game vibration → ViGEmBus → receiver → rumble line → the phone's vibrator
  throttle-lock state → phone, so its CRUISE button's colour is always what the PC confirmed
```

The phone does almost no maths; it streams raw orientation and the state of its controls. Everything that decides what
the steering *means* (range, deadzone, drift, curves) happens on the PC, where it can change without touching the phone.

## Components

### PC: `pc/Steerium` (the engine)

| File | Responsibility |
| --- | --- |
| `Program.cs`, `Options.cs` | The receiver loop and its command-line flags. Reconnects on its own; stopped by clearing a `RunState` flag. |
| `Adb.cs` | Finds `adb`, sets up `adb forward`, and finds a free local port for the tunnel. |
| `SensorLink.cs`, `FrameReader.cs`, `Frame.cs` | The connection and the binary/JSON frame decoding. A frame is sniffed, not a mode latched. |
| `SteeringPipeline.cs` | Angle → axis, and the pedals. The one place the response maths lives. |
| `AngleUnwrapper.cs` | Turns a ±180°-limited angle into a continuous multi-turn one, with a full-lock end stop. |
| `DriftCompensator.cs` | Slowly nudges "centre" toward where the wheel rests, built to be unable to eat a held corner. |
| `VirtualPad.cs`, `VJoyPad.cs`, `IPadOutput.cs` | The two output backends behind one interface. |
| `ShiftPulse.cs`, `PadButtons.cs` | Button handling: held mask, minimum hold, gear pulses. |
| `CruiseControl.cs` | The throttle lock. |
| `ForzaTelemetry.cs`, `ForzaFrame.cs`, `SpeedCompensation.cs`, `TelemetryHaptics.cs` | Optional, opt-in: speed-independent steering and telemetry-built vibration. |
| `GameDetector.cs` | Which known game's process is running, for automatic profile switching. Pure, so it is unit-tested. |
| `VisualSmoothing.cs` | Frame-rate-independent easing for what the *window draws*. Never feeds the game. |
| `GlobalHotkey.cs`, `DiagnosticLog.cs`, `EngineState.cs`, `Ui.cs` | The recentre hotkey, the daily logs, the published live state, and the log sink. |

### PC: `pc/SteeriumUI` (the window)

A WPF shell around the same engine, running it on a background thread (`EngineController`) rather than as a separate
process. `MainWindow` holds the pages; `ThemeManager` swaps the colour dictionary at runtime (`Themes/Dark.xaml`,
`Light.xaml`, the shared `Controls.xaml`); `Motion.cs` is the only place window animation lives; `UiSettings`,
`GameProfiles` and `GameProfileStore` are the window's own preferences, kept apart from `config.json` so the receiver's
contract stays clean.

### Phone: `android/` (Kotlin)

| File | Responsibility |
| --- | --- |
| `SteeringService.kt` | A foreground service that owns the sensor, the transports and the 240 Hz sample loop. |
| `LinkHub.kt` | Owns the transports and every connected PC; hands each sample to all of them. |
| `LocalServer.kt`, `TcpServer.kt` | The two ways in: an abstract unix socket for USB, and TCP (loopback unless Wi-Fi is enabled). |
| `PeerLink.kt`, `Frame.kt` | One connected PC: framing, the binary switch, rumble and cruise-state lines. |
| `ControlPadView.kt`, `ControlState.kt`, `LayoutStore.kt` | The custom-drawn control deck, its state, and the saved layout. |
| `MainActivity.kt`, `Palette.kt`, `Theming.kt`, `Settings.kt` | The UI, its design tokens, theming and persisted settings. |

## Threading and the window

The receiver publishes the live picture into an `EngineState` of plain, atomically-written fields. The window **polls** it
at ~60 Hz instead of subscribing to events: the loop runs at the phone's sample rate, a UI only ever wants "what is true
now", and pushing every frame through events would allocate and marshal a great deal to render values that are stale by the
time they land. Pedal bars are *eased* toward the latest value for display (`VisualSmoothing`), which makes them glide
without adding any latency to what the game receives.

## How the steering angle is computed

### `gravityRoll` (the default)

Rather than comparing against a captured reference orientation, `gravityRoll` reads the raw orientation every frame and asks
one question: relative to the device's own axes, which way is down right now? That direction is rotated into the device
frame, projected onto the plane perpendicular to the phone's own Z axis (out of the screen, the one you turn like a wheel),
and its angle in that plane is the steering reading:

```
down_in_device_frame = conjugate(q) rotates (0, 0, 1)
angle = atan2(down_in_device_frame.x, down_in_device_frame.y)
```

Calibration just records this value at the moment you recentre and subtracts it back out: a single number, not a reference
orientation to measure against later. That fixes two problems the earlier `twistZ` default had, both from one root cause:
measuring twist relative to a *specific captured quaternion* only holds up close to the orientation it was captured at.

- **Repositioning the phone in 3D could read as steering.** 3D rotations don't commute, so picking the phone up, tilting it
  or adjusting your grip could inject a real, sometimes large offset into `twistZ`. `gravityRoll` has no captured reference to
  be thrown off by: it reads the same value for the same physical grip no matter how you got there.
- **Slow sensor yaw drift used to reach the output.** `TYPE_GAME_ROTATION_VECTOR` excludes the magnetometer (so nearby metal
  can't jerk it) but has no absolute yaw reference, so its idea of straight-ahead wanders. `gravityRoll` is immune
  structurally: yaw is rotation about the world's vertical, which is unchanged by rotating about itself.

It goes singular when the phone's Z axis points almost straight up or down (held screen-flat, which isn't a driving grip);
`SteeringPipeline` detects that low-confidence region and freezes the reading instead of trusting the noise.

### The legacy axes

`twistX/Y/Z` and `roll/pitch/yaw` remain for fixed mounts or grips where `gravityRoll`'s assumptions don't fit. They work as
before: calibration stores the quaternion at recentre, every later sample becomes a *delta* rotation relative to it, and the
angle is extracted from the delta (`twistZ`: `angle = 2 * atan2(delta.z, delta.w)`). Euler angles degenerate near ±90° of
pitch, exactly where a phone held upright like a wheel sits, so they are taken from the delta rather than the absolute
orientation. `--probe` prints all seven live so you can compare them on your own grip.

### Unwrapping and mapping (all axes)

Every axis is only defined up to ±180°, because an orientation can't encode how many turns it took to get there. Each frame's
change is compared with the last, and a change larger than half a turn is treated as the seam being crossed, not motion.
Summing the corrected deltas recovers the true accumulated rotation, clamped to full lock like a physical end stop.

The mapping, in order: delta angle → unwrap to a continuous multi-turn angle → drift-correct → clamp to full lock → deadzone
(subtracted and re-normalised) → divide by full lock (`rangeDegrees / 2`) → clamp to −1..1 → curve → exponential moving
average → scale to the stick's −32768..32767.

## Wire protocol

A fixed **32-byte binary frame**, little-endian throughout (protocol version 6):

```
 off size field                     off size field
  0   2   sync 'S' 'T'               16   2   throttle, u16, value * 65535
  2   1   version (6)                18   2   brake
  3   1   flags (reserved)           20   4   held button mask
  4   4   timestamp, ms              24   2   recenter counter
  8   2   quaternion x, i16 * 32767  26   2   cruise-toggle counter
 10   2   quaternion y               28   2   steering range, degrees
 12   2   quaternion z               30   2   checksum of bytes 0..29
 14   2   quaternion w
```

Quantising the quaternion to `i16` gives ~0.0035° of angular resolution, about four times finer than one step of the 16-bit
axis it eventually drives, so nothing measurable is lost. The checksum exists for **resynchronisation** rather than integrity
(every transport already checksums): it makes finding a frame boundary in a desynchronised stream reliable.

**Backwards compatibility.** Protocol 5 was one JSON object per line. The two coexist: the phone starts on JSON and switches to
binary when the PC announces itself with `{"hello":6}`; a PC too old to send that never triggers the switch, and the PC sniffs
each frame rather than latching a mode, so a phone upgraded mid-stream needs no special handling. The APK and the Windows app
are separate downloads, so mismatched versions are a real case. Both sides now read and write into buffers they own and
allocate nothing per sample.

`btn` is a held bitmask: A=1, B=2, X=4, Y=8, D-pad up/down/left/right=16/32/64/128, Start=256, Back=512, LS=1024, RS=2048,
gear up=4096, gear down=8192, plus horn and handbrake bits. The layout is semantic rather than XInput's own masks, so the gear
paddles can be remapped from config without the phone knowing what they become. The PC holds every button for at least
`buttonMinHoldMs`, because a tap can otherwise be shorter than the game's polling interval and get missed.

`rc` and `cz` are **monotonic counters**, not flags, for the same reason: recentring and the CRUISE tap are discrete actions
that must survive a dropped packet. `rng` is the steering range from the phone's slider.

**PC → phone.** The link is bidirectional. Rumble goes back up the same socket as small JSON lines, only on change plus a slow
keep-alive so a constant force doesn't flood it:

```json
{"r":[234,117]}
```

(the large low-frequency and small high-frequency motors, 0-255; the phone mixes them into its single vibrator, leading with
the large one). The throttle lock's confirmed state comes back as its own line, `{"cc":1}` (1 while holding, 0 otherwise), so
that disabling rumble can never silently make the CRUISE button's colour lie.

## The phone app

Transports coexist rather than being mutually exclusive: the abstract-socket and TCP listeners are both up, and whichever the
PC reaches is the one used, which removes a whole class of "wrong mode selected" confusion. The TCP listener binds to
**loopback only** unless *Allow Wi-Fi connections* is on, because the stream carries no authentication; USB reaches it through
`adb forward`, which connects to the phone's own loopback.

The service runs in the foreground, holds a wake lock (and a Wi-Fi lock to avoid radio duty-cycling jitter) only while
streaming, and stops itself a few seconds after the PC disconnects unless told otherwise. The control deck is one custom
`View` that reads the `Palette` tokens directly on every frame, so swapping the theme is a palette swap plus an invalidate.
