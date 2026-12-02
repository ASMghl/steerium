# Security policy

## Supported versions

Only the latest release receives security fixes.

## Reporting a vulnerability

**Please do not open a public issue for a security problem.** Use GitHub's private
reporting instead: open the repository's **Security** tab and choose **Report a
vulnerability**. If that is not available, open a minimal public issue that says only
that you have a security report and how you would like to be contacted, with no
details, and a maintainer will reach out.

Include what you found, how to reproduce it, and what an attacker could do with it.
You can expect an acknowledgement within a few days. Please give us reasonable time
to ship a fix before disclosing publicly.

## What Steerium does that is security-relevant

Knowing the trust boundaries makes a report more useful:

| Surface | Behaviour |
| --- | --- |
| **Phone network port (5005)** | The control stream is **unauthenticated**. By default the phone listens only on its own loopback address, which is all USB needs (`adb forward` connects to it). **Settings → Allow Wi-Fi connections** opens it to the local network, where anyone can connect, read the controls and send vibration back. It is off by default and documented as such. |
| **Windows installer** | Runs elevated. Installs ViGEmBus (and optionally vJoy) only after checking the installer's Authenticode signature, then runs it unattended. Driver installers are bundled so no download happens at install time. |
| **Local files** | Settings and logs live under `%LocalAppData%\Steerium\`. Nothing is sent anywhere; there is no telemetry. |
| **adb** | The PC app runs Google's `adb` to forward a port to the phone; it requires USB debugging to be enabled and authorised on the phone. |
| **Release signing key** | Never stored in the repository. See `docs/RELEASING.md`. |

## Out of scope

- Issues that require an attacker to already control the PC or the phone.
- Weaknesses in third-party components (ViGEmBus, vJoy, adb): please report those upstream.
- The unsigned installer triggering SmartScreen. This is a known limitation, not a vulnerability.