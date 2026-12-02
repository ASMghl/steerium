# Tuning

How to make the wheel feel right. The defaults are deliberately a straight line, so most of this is about
removing things a *game* adds on top.

- [1:1 steering](#11-steering)
- [Steering response](#steering-response)
- [If the car feels unresponsive](#if-the-car-feels-unresponsive)
- [Drift correction](#drift-correction)
- [Speed-sensitive steering](#speed-sensitive-steering)
- [vJoy: a wheel instead of a pad](#vjoy-a-wheel-instead-of-a-pad)
- [Where vibration comes from](#where-vibration-comes-from)

You can tune live from the window's **Settings** page, from the phone's range slider, or in the console build
with `[` `]` (range), `D` (deadzone), `-` `=` (smoothing), `I` (invert) and `S` to save. Every key is in the
[configuration reference](CONFIGURATION.md).

---

## 1:1 steering

For the phone and the in-game wheel to turn through **the same angle**, set the steering range to match the game's
own wheel-rotation setting. Both are quoted lock to lock, so the numbers line up directly: 900 here and 900 in the
game means 30° of phone is 30° of wheel. Internally the mapping is `output = angle / (range / 2)`, since half the
lock-to-lock figure is full lock in one direction.

**900° is the default** because it is the standard sim-racing figure (2.5 turns) that most racing wheels ship
configured to. **1080°** (3 turns) is the other common one, particularly on GT-style wheels; the slider goes that high
to cover it. Lower is twitchier and less like a real wheel; higher is calmer and more accurate.

**Rotation beyond half a turn works.** A quaternion describes an orientation, not a history: 190° and −170° are the
same orientation. Read naively that would cap steering at ±180° and flip the sign past it, making a U-turn impossible.
The receiver instead accumulates frame-to-frame changes (at 240 Hz a real turn moves a few degrees per frame, so any
jump past half a turn is the wrap, not motion). Full lock doubles as an end stop: winding past it does nothing and
turning back responds immediately, like a real wheel hitting its stop.

There is no way to read the game's rotation number out of the game, so dial it in by eye: watch the game's on-screen
wheel and the dashboard's wheel and adjust until they track together.

## Steering response

The defaults are a **straight line**: `deadzoneDegrees` is 0 and `steeringCurve` is 1.0, so the mapping collapses to

```
output = angle / rangeDegrees        (clamped to -1..1)
```

Equal changes in angle give equal changes in steering, anywhere in the range, with no dead band and no
discontinuity. This is pinned by tests that sweep the whole range.

The one thing to know: with no dead band, sensor noise around centre is no longer filtered here. `smoothing` is the
only thing damping it. If the car wanders while you hold the phone still, **lower `smoothing`** (0.2 is calmer than
0.35) rather than putting a dead band back; a dead band buys stillness at the cost of that uniformity.

## If the car feels unresponsive

`rangeDegrees` is how far you turn the phone to reach full lock, so **smaller is more sensitive**. Set too high you
get two symptoms that look like separate faults but share one cause: the car feels unresponsive *and* the centre feels
dead, because small turns produce stick values so low the game's own deadzone swallows them.

If you want it sharper and are happy to drop the real-wheel match, lower the range. If it is still vague near centre but
full lock feels right, drop `steeringCurve` to around 0.7: that lifts the small-turn end without making the extremes
twitchier.

**If the car turns *less* than the phone does, the cause is almost certainly the game, not Steerium.** The default
backend presents an **Xbox pad**, and essentially every racing game applies its own curve and speed-sensitive assist to a
gamepad stick, so 20% stick is not 20% of steering lock. See [speed-sensitive steering](#speed-sensitive-steering) and
[vJoy](#vjoy-a-wheel-instead-of-a-pad).

---

## Drift correction

**What it is for.** The default `gravityRoll` axis reads steering against gravity, so it is structurally immune to the
sensor's slow yaw drift and to picking the phone up. What can still drift is *you*: your grip easing slightly over a long
session. Drift correction (`autoRecenter`, on by default) quietly eases "centre" toward where the wheel is actually
resting, so you rarely need to recentre by hand. The dashboard shows the running correction.

**Why it must be gentle.** A rate-of-turn test can't tell "hands off, sensor drifting" from "hands on, holding a steady
line through a long corner": both sit still. So correction is built to be incapable of eating a real held input:

- It only acts inside a narrow band around centre (`autoRecenterAngleThresholdDegrees`, 10° by default; about 2% of
  stick on a 900° wheel) and only while you turn slower than `driftStillnessDegreesPerSecond`.
- **While driving**, the wheel must have *already* sat still for `driftDwellMs` (4 s) before correction may begin at all,
  so a corner that happens to settle near centre isn't touched in the first place.
- Once it does act, it does so with a very long time constant (`driftCorrectionSlowMs`, 75 s), so even a hold that outlasts
  the dwell erodes by only a few percent while genuine drift, which builds over minutes, is fully cancelled.
- When **both pedals are idle** (parked or coasting) there's no cornering line to protect, so it settles quickly
  (`driftCorrectionFastMs`, 1.2 s) and skips the dwell.
- The total is capped (`driftMaxDegrees`).

**If it ever feels like the car fights you mid-corner**, switch `autoRecenter` off in Settings: you lose the quiet
self-correction but nothing else, and the recentre hotkey and the phone's RECENTRE button always work.

---

## Speed-sensitive steering

**The symptom.** The car feels slow for the first 30-45° then suddenly darts, and at 100 km/h it goes stiff, needing most
of a rotation for a small correction.

**The cause is not Steerium.** Our mapping is exactly linear. Both symptoms are assists a game applies *after* it receives
our stick value: a soft centre with a fast ramp beyond (the "slow then suddenly fast" feel), and speed-sensitive steering
(the faster you go, the less lock a given deflection buys).

### Fix 1: turn off the game's own curve

In **Forza**, these matter more than anything in this app:

| Setting | Set it to | Why |
| --- | --- | --- |
| Difficulty → **Steering** | **Simulation** | Removes the assist layer that fights your input and does most of the speed scaling. |
| Controls → Advanced → **Steering Linearity** | middle / linear | Kills the soft-centre-then-dart curve. |
| Controls → Advanced → **Steering Deadzone Inside** | 0 | We already centre precisely; a second deadzone adds slop. |
| Controls → Advanced → **Steering Deadzone Outside** | 100 | Lets full phone lock reach full lock. |

Do these first. If near-centre vagueness persists, *then* reach for `steeringCurve`. Other games have equivalents
(steering linearity, gamepad steering assist, speed sensitivity); look for them in the controller options.

### Fix 2: cancel the speed scaling (needs game telemetry)

If a game broadcasts the car's speed, the receiver can multiply its output by a gain that rises with speed, cancelling
the game's reduction so a given phone angle gives the same steering at 10 km/h and 300 km/h. Forza does this over UDP:
**Settings → HUD and Gameplay → Data Out: ON**, IP `127.0.0.1`, port `5300`, then set `telemetryEnabled` to `true`.

It is **off by default**, because Data Out is unavailable or non-functional on a fair number of installs, and when it is,
everything downstream sits idle. `tools/telemetry-tap.ps1` listens on the port directly and tells you in one run whether
packets arrive at all.

Speed is read from the velocity vector in the shared "Sled" block rather than a format's own speed field, so it works
across Forza Motorsport 7, Horizon 4 and Horizon 5. The gain is gradual in both senses: across speed it is the linear
inverse of the game's reduction for the first three quarters of its range and then rounds off into `maxSpeedGain` with no
kink to cross mid-corner; across time it eases toward its target over `speedGainSmoothingMs` so it never steps (which
matters most when telemetry stops). Tune with `speedCompensation`: raise it if the car is still stiff at speed, lower it if
it darts; `0` disables it.

**One honest limit.** Compensation spends spare stick travel, and there is only so much. A small correction holds all the
way to 300 km/h, but a half-lock turn has only 2× headroom, so it holds to about 100 km/h and then necessarily falls away.
That ceiling is the game's.

---

## vJoy: a wheel instead of a pad

`output` in `config.json` chooses which virtual device the receiver drives:

| `output` | Device | Trade-off |
| --- | --- | --- |
| `vigem` *(default)* | Virtual Xbox 360 pad (XInput) | Every game accepts it. Gets the gamepad assists, so benefits from Fix 1/2. 8-bit pedals. Gives rumble. |
| `vjoy` | Virtual DirectInput device | A game *may* classify it as a wheel and skip those assists. 16-bit pedals (128× finer). No motors, so vibration comes from telemetry. |

### Why it can work, and the registry step that makes it

A game doesn't classify a device as a wheel by name. It checks whether DirectInput reports the device as
**force-feedback capable**, which DirectInput decides by reading per-device registry keys that a bare vJoy install doesn't
write. vJoy ships `AddvJoyFFB.reg` for exactly this: it registers the force-feedback driver class and the effects a wheel
exposes (constant force, ramp, periodic effects, and the condition effects **spring, damper, inertia and friction**). Those
last four are what flip the device from "gamepad" to "wheel" in a game's eyes. It writes under `HKEY_CURRENT_USER`, so it
needs **no administrator rights**, and `RemvJoyFFB.reg` undoes it.

### Installing it

Tick **Also install vJoy** on the installer's *Select Additional Tasks* page: it installs vJoy silently, applies the
registration, and points `config.json` at the `vjoy` backend. Already installed without it? Re-run `Steerium-Setup.exe` and
tick it this time; it updates in place. Then open **Configure vJoy** and enable device 1 with X, Y and Z axes. By hand:
install [vJoy](https://github.com/njz3/vJoy/releases), run `AddvJoyFFB.reg`, enable a device and set `"output": "vjoy"`.

**Restart afterwards.** DirectInput caches device capabilities, so the registration often doesn't take effect until a
reboot. The receiver tests for it at startup and tells you if it's missing.

### Binding it in the game

**Every control starts unassigned, and nothing works until you bind it.** That is the step that makes people think the
wheel backend is broken. In Forza, *Settings → Controls* gains a **Wheel** tab; select a control, then move the phone to
bind it. In ETS2 or Assetto Corsa, choose "steering wheel" as the input type if offered, otherwise pick the vJoy device and
bind the axes by hand.

Buttons arrive in this order, since you bind them by number:

```
1 A     2 B     3 X     4 Y
5 gear up       6 gear down     7 horn
8 Start 9 Back  10 LS   11 RS
12 D-pad up     13 down 14 left 15 right
```

**The honest risk.** Games decide what counts as a wheel from a known-device list, and generic virtual DirectInput devices
are hit-and-miss with Forza specifically. Assetto Corsa, BeamNG, rFactor and Dirt Rally treat vJoy as a wheel properly. The
decisive check takes a minute: with vJoy configured, open Forza → Settings → Controls. If a **Wheel** tab appears *and*
offers wheel options (rotation angle, force-feedback scale) you are in business; if not, stay on `vigem` plus Fix 1/2.

**Known incompatibility:** *The Crew Motorfest* is reported to collapse to about 2 fps with the vJoy driver merely
*installed*. If you play it, stay on `vigem` and don't install vJoy. vJoy can be removed at any time from Control Panel →
Programs.

---

## Where vibration comes from

Two sources, and the receiver prefers the better one.

**Telemetry** (when `telemetryEnabled` is on and the game's Data Out works): vibration is built from engine revs, per-wheel
slip and road surface, each shaped separately. It is the only source on the `vjoy` backend (no motors), and richer than the
game's rumble even on `vigem`, because instead of two opaque bytes we know *why* the car is shaking.

| Source | Feels like | Goes to |
| --- | --- | --- |
| Revs above `engineHapticsThreshold` | engine load building toward the limiter | large motor |
| Combined tyre slip | wheelspin, lockup, the front letting go | small motor |
| Surface rumble and rumble strips | kerbs, gravel, verges | large motor |

**Pad motors** (the fallback when telemetry isn't arriving, `vigem` only): whatever the game sent the controller,
forwarded verbatim to the phone's vibrator.

Set `hapticsFromTelemetry: false` to always use pad motors, `hapticsScale: 0` to silence vibration entirely, or
`sendRumbleToPhone: false` to stop forwarding anything. Each source has its own strength key, so you can keep kerb feedback
and drop the engine buzz.
