# Releasing Steerium

Clandex Labs · internal build & release procedure

Two artifacts ship independently:

| Artifact | Goes to | Built by |
| --- | --- | --- |
| `Steerium-Phone.apk` / `.aab` | Google Play, Samsung Galaxy Store | Gradle |
| `Steerium-Setup.exe` | clandex website | `installer/Build-Release.ps1` |

---

## 1. The Android signing key — read this first

**The signing key is the one secret that cannot be rotated after publication.**

- **Lose it** → you can never ship an update to the existing listing again.
  Users would have to uninstall and reinstall a differently-signed app, losing
  their settings. There is no appeal for this on the Samsung store; on Play you
  can recover only if enrolled in Play App Signing.
- **Leak it** → someone else can build an app that phones accept as a genuine
  Steerium update.

### Create it once

```bash
keytool -genkeypair -v \
  -keystore clandex-release.jks \
  -alias steerium \
  -keyalg RSA -keysize 4096 \
  -validity 10000 \
  -dname "CN=Clandex Labs, O=Clandex Labs, C=__"
```

Answer the password prompts with a long, unique passphrase.

### Then, immediately

1. Store `clandex-release.jks` **outside** the project folder.
2. Back it up in **two** separate places (e.g. an encrypted password manager
   entry plus offline encrypted storage). Not only on this PC.
3. Record the keystore password, key alias and key password in a password
   manager — losing the passwords is as bad as losing the file.
4. **Never** commit it, e-mail it, or put it in the project directory.

### Point the build at it

Create `android/keystore.properties` — this file must **never** be committed or
distributed:

```properties
storeFile=C:/secure/location/clandex-release.jks
storePassword=...
keyAlias=steerium
keyPassword=...
```

`app/build.gradle.kts` reads it if present. Without it, debug builds and unit
tests still work normally; only `assembleRelease`/`bundleRelease` are affected
(they produce an unsigned artifact, which the stores will reject).

### Play App Signing

Enrol when first creating the Play listing. Google then holds the *app signing
key* and you hold an *upload key*. This means a lost upload key is recoverable —
strongly recommended. Samsung has no equivalent, so the keystore above is still
your only copy for that store.

---

## 2. Version numbering

In `android/app/build.gradle.kts`:

- `versionCode` — **integer, must strictly increase on every store upload, ever.**
  Reusing one is rejected. Never decrease it.
- `versionName` — the human string, e.g. `1.0.1`. Keep it in step with the
  Windows installer's `MyAppVersion` in `installer/Steerium.iss` so a support
  request naming "version 1.0.1" is unambiguous across both halves.

Bump all three together:
`build.gradle.kts` (× 2) and `Steerium.iss` (`MyAppVersion`), plus
`pc/*/{Steerium,SteeriumUI}.csproj` (`Version`, `AssemblyVersion`, `FileVersion`).

---

## 3. Building the Android release

```bash
cd android
./gradlew clean testDebugUnitTest bundleRelease
```

- `bundleRelease` → `app/build/outputs/bundle/release/app-release.aab` (**Play**)
- `assembleRelease` → `app/build/outputs/apk/release/app-release.apk` (**Samsung**)

Verify the signature before uploading:

```bash
apksigner verify --print-certs app-release.apk
```

### R8 / minification is currently OFF

`isMinifyEnabled = false`. This is deliberate: a mis-shrunk build fails at
*runtime*, on the control path holding a car's steering in a game, and the app is
small enough that shrinking buys little.

If you enable it, you must do a **full on-device pass of every screen** —
dashboard, settings, game profiles, layout editor — on a release build, not a
debug one.

---

## 4. Building the Windows installer

```powershell
powershell -ExecutionPolicy Bypass -File installer\Build-Release.ps1
```

Produces `dist\Steerium-Setup.exe`.

### Code signing (not yet done — see caveat)

The installer is **unsigned**. Windows SmartScreen will therefore warn users
with *"Windows protected your PC"*, and they must click *More info → Run
anyway*. For a product being sold or distributed publicly from a website, this
is a genuine conversion and trust problem, and it makes the app harder to
distinguish from malware.

Fixing it requires buying a code-signing certificate:

- **OV (organisation validation)** — cheaper, but reputation builds over time,
  so early downloads still get warnings.
- **EV (extended validation)** — usually clears SmartScreen immediately, costs
  more, and requires a hardware token.

Either way the certificate must be issued to a **registered legal entity** —
which is why this is blocked until the Clandex Labs registration completes.

Once you have one, add to `[Setup]` in `Steerium.iss`:

```ini
SignTool=signtool sign /f "$p" /fd sha256 /tr http://timestamp.digicert.com /td sha256 $f
```

and sign `SteeriumUI.exe` and `Steerium.exe` as well as the installer.

---

## 5. Release checklist

- [ ] Version bumped everywhere (section 2)
- [ ] `dotnet test` — all PC tests pass
- [ ] `./gradlew testDebugUnitTest` — all Android tests pass
- [ ] Windows installer built and installed on a **clean** machine, drivers
      installing correctly from a state with none present
- [ ] Android release build installed on a **physical phone**, full session
      completed against the new Windows build
- [ ] `legal/PRIVACY-POLICY.md` published and its URL live
- [ ] `docs/STORE-COMPLIANCE.md` checklist completed
- [ ] EULA version/date updated if its terms changed
- [ ] Release notes written
