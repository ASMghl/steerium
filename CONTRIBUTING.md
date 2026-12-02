# Contributing to Steerium

Thanks for wanting to help. Steerium is [source-available](LICENSE): you can read it, build it, and send
changes back, under the contribution terms in section 3 of the licence (you keep your copyright, and
grant the project the right to ship your change).

## Before you start

- **Bugs and ideas:** open an issue first for anything bigger than a typo, so we can agree on the
  approach before you spend time on it.
- **Security problems:** do not open a public issue; follow [SECURITY.md](SECURITY.md).
- **Bluetooth:** it was built and deliberately removed (see the README's *Status and limits*). Please
  don't re-add it as a transport without a plan that works on a stack where RFCOMM client connects fail.

## Setting up

You need Windows 10/11 and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). The
Android toolchain and the Inno Setup compiler are fetched by the scripts in `installer/` the first
time they're needed. Full instructions: [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).

```powershell
dotnet test pc/Steerium.Tests/Steerium.Tests.csproj
```

No phone? `tools/fake-phone.ps1` serves the same protocol the phone does, so the whole PC side can be
exercised with no hardware.

## Making a change

1. **Branch** from `main` and keep the change focused: one fix or feature per pull request.
2. **Add a test** for behaviour you change in `pc/Steerium` (the steering maths, protocol, config and
   receiver all have suites). UI-only changes are verified by running the app in **both themes**.
3. **Run the tests** (above) and, for phone changes, `android\gradlew.bat testDebugUnitTest`.
4. **Explain the why** in comments. The codebase leans on comments that say *why* something is the
   way it is (a driver quirk, a protocol trap, a measured number), not what the next line does.

## Conventions worth knowing

- **Themes:** `Dark.xaml` and `Light.xaml` must define exactly the same keys (a test enforces it), and
  every colour in the UI is a `DynamicResource` so a theme switch repaints live.
- **Motion:** all window animation goes through `Motion.cs`, which respects Windows' animation setting
  and the app's *Reduce motion* switch. Never animate anything on the live steering/telemetry path.
- **The logo** is defined once in `installer/Brand.ps1`. Change it there and run
  `installer/Generate-Brand.ps1`; don't hand-edit the generated icon, SVG, banner or Android drawables.
- **Config docs:** every public property of `SteeringConfig` must appear in
  `docs/CONFIGURATION.md` (a test enforces that too).
- **Nothing phones home.** No telemetry, analytics or network calls that aren't the user's own link to
  their own phone.

## Pull request checklist

The PR template walks through it: tests pass, both themes checked for UI changes, docs updated when
behaviour changes, and no secrets, local paths or personal data in the diff.