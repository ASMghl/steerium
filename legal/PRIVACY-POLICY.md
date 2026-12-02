# Privacy Policy

**Steerium** — for Android and for Windows
Published by **Clandex Labs**

**Version 1.0.0 — effective 20 August 2026**

> **[[ PLACEHOLDER — COMPLETE BEFORE PUBLIC RELEASE ]]**
> - Data controller legal entity: **Clandex Labs** *(registration pending)*
> - Registered address: `____________________`
> - Privacy contact e-mail: `____________________`
> - Supervisory authority (UK/EU only): `____________________`
>
> Google Play and the Samsung Galaxy Store both require this policy to be
> reachable at a **public URL** that you enter in the store listing. Publish
> this page at, for example, `https://clandex.example/privacy` and use that
> exact URL in both consoles.
> **[[ END PLACEHOLDER ]]**

---

## The short version

**Steerium does not collect your personal data. We do not have a server. Nothing
you do in this app is sent to us, and nothing is sold or shared with anyone.**

Steerium turns your phone into a steering wheel for games running on **your own
PC**. Motion data goes from your phone, down a **USB cable you plugged in
yourself**, to your own computer. It does not pass through us, and it does not
leave your desk.

Everything below is the detailed version of that.

---

## 1. Who we are

Clandex Labs publishes Steerium. For the purposes of UK GDPR / EU GDPR, Clandex
Labs would be the *data controller* — but as set out below, we do not in fact
collect or process any personal data from users of this software.

## 2. What we collect

**We collect nothing.**

- No account, sign-up, e-mail address, or name.
- No advertising identifier, device identifier, or IMEI.
- No analytics, crash reporting, telemetry, or usage statistics.
- No location data.
- No contacts, photos, files, microphone, or camera access.
- No cookies or tracking technologies of any kind.

Steerium contains **no third-party SDKs** — no analytics, no advertising, no
crash-reporting service.

## 3. What the app handles on your device

These stay on your own hardware. We never receive them.

| Data | Where it lives | Why |
| --- | --- | --- |
| **Motion sensor readings** (gyroscope / accelerometer orientation) | Processed in memory; sent over the USB cable to your PC | This *is* the steering input. Not recorded or stored. |
| **App settings** (steering range, theme, layout, button mapping) | Your phone's private app storage; your PC's `%LocalAppData%\Steerium\` | So your preferences persist between sessions. |
| **Diagnostic logs** (Windows only) | `%LocalAppData%\Steerium\logs\` on your PC, deleted automatically after 14 days | So you can diagnose a problem, or send us a log *if you choose to*. |
| **Game telemetry** (Windows only, optional, off by default) | Read from a local UDP port on your own PC | Lets steering compensate for in-game speed. Never leaves the PC. |

**Uninstalling the app removes its settings. Diagnostic logs can be deleted at
any time from the "Open logs folder" button in Settings.**

## 4. Android permissions, and why each is needed

| Permission | Why Steerium needs it |
| --- | --- |
| `INTERNET` | Android requires this to open **any** network socket — including a purely local one. Steerium uses it only to accept a connection from your own cable-tethered PC. **It never connects to any remote server.** |
| `FOREGROUND_SERVICE` and `FOREGROUND_SERVICE_SPECIAL_USE` | Steering must keep working while the screen is on and you are in a game. Android requires a visible, ongoing notification for this, which you will see whenever streaming is active. |
| `POST_NOTIFICATIONS` | To display that required "streaming" notification. |
| `WAKE_LOCK` | To stop the phone sleeping mid-race while it is acting as your controller. |
| `VIBRATE` | To play force-feedback from the game through the phone's vibration motor. |

Steerium requests **no** location, storage, contacts, camera or microphone
permission, and does not use Bluetooth.

## 5. Sending us a diagnostic log

If you ask us for help, we may ask you to send a diagnostic log. **This is always
your choice and never automatic.** The app never uploads anything by itself.

Those logs contain technical information only — timestamps, connection status,
sample rates, steering angles, error messages, and file paths on your own
machine (which may include your Windows user name). Please read a log before
sending it, and redact anything you would rather not share.

If you do send one, we use it solely to diagnose your problem and delete it once
that is resolved.

## 6. Children

Steerium is not directed at children under 13 (or the equivalent minimum age in
your country). We do not knowingly collect any data from anyone, including
children. As the app collects no data at all, there is nothing to delete — but
if you have any concern, please contact us.

## 7. Your rights

Because we hold no personal data about you, there is nothing for us to disclose,
correct, export or erase. You retain full control of everything on your own
devices, and can remove all of it by uninstalling the software and deleting the
folders named in section 3.

If you are in the UK or EU, you nonetheless retain your rights under UK/EU GDPR,
including the right to complain to a supervisory authority.

## 8. Data transfers and retention

We carry out no international data transfers, because we receive no data. We
retain no user data. Diagnostic logs on your own PC delete themselves after 14
days.

## 9. Security

Because no data reaches us, there is no server of ours to breach. On your own
devices, data is protected by your operating system's own app sandboxing and
account security.

Note that the link between your phone and PC is a **local USB connection** and
is not itself encrypted. This is a deliberate design choice for latency, and it
is not exposed to the internet — but it does mean that other software running on
your own PC with sufficient privileges could observe it.

An optional **Wi-Fi mode** exists, off by default. If you switch on *Allow Wi-Fi
connections* in the phone app, the phone accepts a connection from other devices on
your local network, and that stream is not authenticated, so only enable it on a
network you trust and switch it off afterwards. It still never reaches us or any
server on the internet.

## 10. Third-party components

The Windows application installs third-party drivers (ViGEmBus, and optionally
vJoy) to present a virtual controller to Windows. These are covered by their own
licences and privacy practices; see `THIRD-PARTY-NOTICES.txt`. They are device
drivers and do not collect personal data.

Note that the **store you downloaded the app from** — Google Play or the Samsung
Galaxy Store — will collect its own data about that download, under its own
privacy policy, which we neither control nor receive.

## 11. Changes to this policy

If this policy changes materially, we will update the version and date at the
top, publish the new version at the same URL, and — where the change is
significant — note it in the app's release notes. Continued use after a change
means you accept the updated policy.

## 12. Contact

Questions about this policy, or about privacy in Steerium, go to the address in
the placeholder block at the top of this document.

---

*Copyright © 2026 Clandex Labs.*
