# User guide

Everything you need to install Steerium, connect a phone and drive. If something doesn't work, jump to
[Troubleshooting](TROUBLESHOOTING.md).

- [Installing on the PC](#installing-on-the-pc)
- [Installing the phone app](#installing-the-phone-app)
- [Connecting](#connecting)
- [The PC app](#the-pc-app)
- [The on-screen controls](#the-on-screen-controls)
- [Throttle lock](#throttle-lock-cruise)
- [Game profiles](#game-profiles)
- [The phone's settings](#the-phones-settings)
- [Uninstalling](#uninstalling)

---

## Installing on the PC

Run **`Steerium-Setup.exe`**. It is a standard Inno Setup wizard, and everything it needs travels inside it,
so it works with no internet connection and nothing preinstalled: no .NET, no Android SDK, no driver hunt.

Two things you will see, both expected:

- **A UAC prompt** the instant you launch it. Installing a driver needs administrator rights and there is no
  legitimate way around that; after you approve it, the rest is unattended.
- **SmartScreen: "Windows protected your PC".** The installer isn't code-signed yet, so Windows warns on any
  fresh unsigned download. Choose **More info → Run anyway**.

The wizard:

| Step | What happens |
| --- | --- |
| **Select Additional Tasks** | Optionally install **vJoy** (off by default; most people should leave it off. See [Tuning](TUNING.md#vjoy-a-wheel-instead-of-a-pad)) and a desktop shortcut. |
| **Installing** | Copies the app, `adb` and the driver installers to `Program Files\Steerium`, then installs the **ViGEmBus** driver silently (it checks the installer's digital signature first, and falls back to the driver's own window only if the silent install didn't register). |
| **Finish** | Start Menu entry, optional desktop shortcut, and an entry in Apps & features. |

Anything the driver step couldn't complete is listed at the end of `%TEMP%\Steerium-Install.log`, not lost.

**Silent install** (for scripting): `Steerium-Setup.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART`, and add
`/TASKS=withvjoy` to include vJoy. These are standard Inno Setup switches.

After installing, run **`Selftest.bat`** from the install folder to check the driver, the virtual pad, both
pedals and the gear buttons end to end with a *synthetic* phone, before involving any hardware or game.

## Installing the phone app

`Steerium-Phone.apk` is an ordinary sideloadable APK. The Windows installer doesn't touch it. Use whichever is
least effort:

- **Copy it across** (USB file transfer, email, cloud drive), tap it on the phone and allow installs from that
  source. No `adb`, no developer options.
- **Push it over USB** if the phone is already plugged in with USB debugging on:

```powershell
powershell -ExecutionPolicy Bypass -File tools\Install-Phone-App.ps1
```

That script finds the APK and `adb` itself, checks the phone is connected and authorised, and uses
`adb install -r`, so it is also the upgrade path.

> The APK is debug-signed. A store release is signed with your own key; see [Releasing](RELEASING.md).

## Connecting

**USB debugging must be on**, because Steerium tunnels over `adb`. It can't be enabled from the PC; the switch is
in Android's settings:

1. *Settings → About phone →* tap **Build number** seven times to unlock Developer options.
2. *Developer options →* enable **USB debugging**.
3. Plug in with a **data-capable** cable and set the USB mode to **File transfer** (not *Charging only*).
4. The first connection shows *Allow USB debugging?*: accept it, and tick *Always allow from this computer*.

Then:

1. Open **Steerium** on the PC and on the phone.
2. On the phone press **Start streaming**.
3. The PC app's status card goes from **Waiting** to **Connected** and shows the virtual controller.
4. Hold the phone as you'll hold it to drive, and tap **RECENTRE** on the phone (or press `Ctrl`+`Alt`+`R`).

The PC app can **start receiving on launch**, so on a normal day steps 1 and 3 are just opening both apps.

### Wi-Fi (optional)

USB is the supported, low-latency path. If a cable is genuinely impractical there is an opt-in Wi-Fi mode:

1. On the phone: *Settings (gear) →* **Allow Wi-Fi connections**, then restart streaming. The phone then shows
   its address while it waits.
2. On the PC: *Settings → Connection →* **Wi-Fi**, and enter that address.

Both devices must be on the same network (some routers isolate wireless clients from each other), and **while
that switch is on, anyone on the network can connect to the phone**. The stream isn't authenticated. Turn it
off when you're done.

## The PC app

| Page | What it's for |
| --- | --- |
| **Dashboard** | The live wheel and pedals, the current sample rate, the throttle lock, drift correction and the buttons being held. **Recentre now** does what the phone's button and the hotkey do. |
| **Game Profiles** | Pick or build a button layout per game, test your buttons live, and let Steerium switch automatically when a game starts. |
| **Settings** | Steering range, deadzone and smoothing; invert; auto-recentre; connection mode; theme (dark, light or match Windows); what the close button does; start-on-launch; splash; reduced motion. |
| **Activity** | Everything the receiver has reported this session. |

The window lives in the **system tray** when closed (configurable), so steering keeps working while a game has
focus. The sidebar's status card is always visible and tells you what is wrong in plain language when something
is.

## The on-screen controls

```
┌───────┬──────────────────────────────────────┬──────────┐
│       │  [ GEAR ▼ ]            [ GEAR ▲ ]    │          │
│       │                                      │          │
│ BRAKE │      ▲         [ HORN ]     (Y)       │ THROTTLE │
│       │   ◀  +  ▶     [CRUISE]  (X)     (B)  │          │
│       │      ▼       [HANDBRAKE]    (A)       │          │
│       │                                      │          │
│       │  [LS]   [BACK]   [START]   [RS]      │          │
└───────┴──────────────────────────────────────┴──────────┘
```

Hold the phone in both hands like a small wheel. The app is pinned to landscape on purpose: turning the phone
like a wheel rotates it about the screen's normal, which is exactly what the orientation sensor watches, so
letting the sensor decide would flip the screen mid-corner.

- **Pedals** are analog strips on a fixed scale: the bottom is 0%, the top is 100%, and your thumb's height sets
  the value directly. Lift off and the pedal springs back to zero. Both track independently, so you can trail-brake
  while feeding in throttle.
- **Buttons** are momentary and give a haptic tick; any combination can be held at once.
- **RECENTRE** lives in the status bar, not the deck, because it is a setup action rather than something to reach for
  mid-corner. Hold the phone straight ahead and tap it.
- **Check the gear buttons against the game's own bindings.** The defaults are LB/RB (the common paddle convention);
  change them in a [game profile](#game-profiles) if the game expects something else.

### Rearranging the deck

Phone **Settings → Edit layout** lets you drag any control to move it and drag its bottom-right dot to resize it.
**Reset** puts everything back. While the editor is open **the deck sends nothing to the PC**, which is the only safe
way to drag a throttle pedal around without flooring the car; streaming keeps running so the connection stays up.

Layouts are stored as fractions of the screen, and only the controls you actually moved are saved, so anything you
leave alone still picks up improvements to the default layout.

## Throttle lock (cruise)

Tap **CRUISE** and whatever throttle the pedal is holding right now is kept applied, so your thumb can come off the
strip on a long straight. Tap again to let go.

It is a *throttle* lock, not a speed hold: there is no speed feedback, so on flat road it holds speed closely, but a
climb bleeds speed and a descent gains it, like a motorcycle throttle lock. It deliberately needs no game telemetry,
so it works everywhere.

- It won't engage if the pedal is at (or near) rest (`cruiseMinEngageThrottle`).
- Pressing the brake past `cruiseBrakeCutoff` (50% by default) releases it. A lighter touch only backs it off for
  that instant.
- The button is blue when off and red once the PC confirms it is actually holding; the colour always reflects what the
  PC says, not what you tapped.

## Game profiles

A profile is a remembered button layout for a game: gear up, gear down, horn and handbrake.

- **Built-in profiles** (Forza Horizon, Forza Motorsport, Euro Truck Simulator 2, Assetto Corsa, GTA V) are read-only
  starting points. They are the usual gamepad convention for each game, **not** read from the games, so confirm against
  the game's own control screen.
- **Duplicate** a built-in to make an editable copy. Custom profiles save as you change them.
- **Run profile** writes the layout into the live config. Because the virtual controller is created from those values
  when the receiver starts, Steerium **restarts the receiver** for you if it is running, so the change really is live.
- **Switch automatically** (on by default): when Steerium sees a known game process start, it applies that game's
  built-in profile and says so on the page and in Activity. It only acts when a game *newly appears* or changes, so it
  never fights a mapping you set by hand while the same game stays open, and it leaves the mapping in place after the
  game closes. Recognised executables: Forza Horizon 3/4/5, Forza Motorsport, Euro Truck Simulator 2 and American Truck
  Simulator, Assetto Corsa and Competizione, and GTA V. A renamed or repacked executable simply won't match, which is
  the safe failure; run the profile by hand.
- The **Tester** highlights whatever the phone is holding right now, so you can check a mapping without alt-tabbing.

## The phone's settings

The gear icon in the status bar opens a panel that edits live; the stream keeps running.

| Setting | What it does |
| --- | --- |
| **Steering range** | Total rotation lock to lock, 30-1080°. Sent to the PC with every sample, so it is the sensitivity control. 900° (2.5 turns) and 1080° (3 turns) are the two common real-wheel figures. |
| **Button haptics** | A short tick when you press a control. |
| **Allow Wi-Fi connections** | Off by default. See [Wi-Fi](#wi-fi-optional). |
| **Stop when the PC closes** | Release the phone a few seconds after the PC app disconnects, so it isn't left streaming into nothing. |
| **Edit layout** | The [layout editor](#rearranging-the-deck). |
| **Theme** | Dark, light or match the phone. |

Settings persist across restarts; the range slider overrides `rangeDegrees` in `config.json` while the phone is
connected (turn that off with `useRemoteRange: false`).

## Uninstalling

From **Apps & features**. The uninstaller stops the receiver first and removes everything the installer put in
place. **ViGEmBus and vJoy are left installed** because other controller tools commonly depend on them; remove them
separately from Apps & features if you're sure. Your settings and logs in `%LocalAppData%\Steerium\` are yours and
are left alone; delete the folder to clear them.
