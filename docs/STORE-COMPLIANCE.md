# Store compliance — Google Play & Samsung Galaxy Store

Steerium for Android · Clandex Labs · app ID `com.clandex.steerium`

This is the practical checklist for getting the app **accepted** rather than
rejected, plus the exact wording to paste into each console. Work top to bottom.

> **Not legal advice.** This reflects Play and Galaxy Store policy as understood
> at the time of writing. Both change their policies regularly — re-check the
> current developer policy pages before each submission.

---

## 1. The single biggest rejection risk: `FOREGROUND_SERVICE_SPECIAL_USE`

Google reviews every use of `specialUse` by hand and **rejects it whenever a
more specific foreground-service type would fit**. You must justify it in Play
Console under *App content → Foreground service permissions*.

**Why `specialUse` is genuinely correct here** (keep this reasoning — it is the
answer to the likely follow-up question):

- `connectedDevice` looks closest, but Android requires the app to hold one of
  `BLUETOOTH_CONNECT`, `CHANGE_NETWORK_STATE`, `CHANGE_WIFI_STATE`,
  `CHANGE_WIFI_MULTICAST_STATE`, `NFC`, `TRANSMIT_IR`, or UWB permissions to use
  it. Steerium holds **none** of them: the USB tunnel is established by `adb` on
  the PC side, so the app itself never touches a USB or Bluetooth API. (The opt-in Wi-Fi mode is a plain TCP listener; it needs only `INTERNET`.)
- `dataSync`, `mediaPlayback`, `location`, `camera`, `microphone`, `health`,
  `phoneCall`, `remoteMessaging`, `shortService` and `systemExempted` are all
  plainly inapplicable.

**Paste this into the Play Console justification box:**

> Steerium turns the phone into a physical game controller for a PC connected by
> USB cable. While the user is playing, the app must continuously read the
> phone's orientation sensors and stream them to the PC with low latency — if
> the service stops, the user's steering wheel stops working mid-game.
>
> This requires a foreground service for the entire duration of play, with a
> persistent notification the user can see and stop at any time. No other
> foregroundServiceType applies: `connectedDevice` requires Bluetooth, NFC, IR,
> UWB or network-state permissions, none of which this app requests or needs,
> because the USB connection is established by the desktop tooling rather than
> by the app. The service performs no data sync, media playback, location,
> camera, microphone or messaging function.
>
> A demonstration video of the full flow is linked below.

**Also required:** Google asks for a **short screen-recording** showing the
feature that needs the service. Record: launching the app → pressing *Start
streaming* → the notification appearing → the phone steering a game on the PC →
pressing *Stop*. Upload it, or host it unlisted and link it.

---

## 2. Data Safety form (Play) — exact answers

*App content → Data safety.* Steerium collects nothing, which makes this short,
but you must still fill it in. Answering "no collection" while shipping the
`INTERNET` permission does sometimes trigger a follow-up — the reasoning in the
last row is your answer.

| Question | Answer |
| --- | --- |
| Does your app collect or share any of the required user data types? | **No** |
| Is all of the user data collected by your app encrypted in transit? | *(N/A — no data collected)* |
| Do you provide a way for users to request that their data be deleted? | *(N/A — no data collected)* |
| Data types: Location, Personal info, Financial, Health, Messages, Photos, Audio, Files, Calendar, Contacts, App activity, Web browsing, App info & performance, Device or other IDs | **None selected** |
| Privacy policy URL | The public URL where you publish `legal/PRIVACY-POLICY.md` |

**If asked why the app requests `INTERNET` while collecting no data:**

> Android requires the INTERNET permission to open any network socket, including
> a purely local one. Steerium opens a loopback socket so a USB-tethered PC can
> connect to it via `adb forward`. The app never contacts any remote host and has
> no server-side component.

---

## 3. Play Console listing requirements

- [ ] **Privacy policy URL** — publicly reachable, no login, matches the app.
- [ ] **Content rating questionnaire** — completed. Steerium has no violence,
      no user-generated content, no purchases, no ads. Expect *Everyone / PEGI 3*.
- [ ] **Target audience** — select **18+ / not designed for children** unless
      you specifically want the added obligations of Play's Families policy.
      This app is not appropriate to market to children.
- [ ] **Ads declaration** — *contains no ads*.
- [ ] **Government apps / financial / health declarations** — all *no*.
- [ ] **Target API level** — currently `targetSdk = 35`. Play enforces a rising
      minimum each August; re-check before every submission.
- [ ] **App signing** — enrol in **Play App Signing** (see `RELEASING.md`).
- [ ] **App bundle** — Play requires **AAB**, not APK. Build with
      `./gradlew bundleRelease`.
- [ ] **Store listing assets** — icon 512×512, feature graphic 1024×500, and at
      least 2 phone screenshots (use landscape — the app is landscape-locked).

### Store listing description — do not overclaim

Keep marketing copy factual. Claims like *"works with every game"* or *"zero
latency"* are the kind of thing that draws both refund complaints and
false-advertising exposure. Say what it does:

> Steerium turns your Android phone into a motion steering wheel for racing
> games on your Windows PC. Connect by USB cable, install the free Steerium
> desktop app, and tilt your phone to steer. Includes throttle and brake,
> paddle shifters, force-feedback vibration, and per-game button profiles.
>
> Requires a Windows PC and a USB cable. Not affiliated with any game publisher.

**Do not** use another company's trade marks in the app title, and do not use
game names in a way implying endorsement. Naming a game to say *"tested with"*
is generally acceptable nominative use; putting a game's logo in your feature
graphic is not.

---

## 4. Samsung Galaxy Store

Broadly the same requirements, plus:

- [ ] Register as a Samsung seller at **seller.samsungapps.com**.
- [ ] Samsung accepts **APK** as well as AAB.
- [ ] You may sign the APK with **your own** keystore (unlike Play App Signing).
      Use the same keystore across both stores so the app can be updated
      consistently — see `RELEASING.md`.
- [ ] Provide the same privacy policy URL.
- [ ] Samsung runs its own manual content review and may ask for a demo video
      for the same foreground-service reason as Play. Re-use the one above.
- [ ] Declare the app **does not** use the Samsung IAP SDK.

---

## 5. Things that would break policy — avoid

- **Do not** add analytics, crash reporting or ads later without updating the
  Data Safety form and Privacy Policy *in the same release*. A mismatch between
  declared and actual behaviour is one of the fastest routes to suspension.
- **Do not** bundle or side-load the Windows `.exe` inside the Android app. Link
  to your website instead. Play prohibits distributing executable code that is
  not reviewed with the app.
- **Do not** claim compatibility with, or use the branding of, any game or
  console manufacturer.
- **Do not** describe the app as a way to gain advantage in online play. See the
  anti-cheat section of the EULA — this framing invites both policy trouble and
  user account bans.

---

## 6. Pre-submission checklist

- [ ] `versionCode` incremented past the last uploaded build
- [ ] Release build signed (`keystore.properties` present)
- [ ] `./gradlew testDebugUnitTest` passes
- [ ] Installed the **release** build on a physical phone and completed one full
      session: connect, steer, shift, stop
- [ ] Privacy policy live at its public URL
- [ ] Foreground-service justification and demo video ready
- [ ] Data Safety form completed
- [ ] Screenshots taken from the release build, not a debug build
