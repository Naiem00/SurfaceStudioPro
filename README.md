# Surface Studio Pro — Windows Performance Suite

A native WPF (.NET 10, C#) performance and care utility tuned for a Surface Laptop 2
(i5-8350U, UHD 620, Windows 11 x64, Japanese JIS keyboard, aged battery).
English and Japanese UI, light and dark themes, no telemetry, no ads, no account.

## Status — read this first

This source tree was written in a Linux sandbox that had **no .NET SDK, no Inno Setup,
no Windows and no network access**. Therefore:

- **Nothing has been compiled.** Expect that the first build may show a few compile errors to fix.
- **No unit test has been run, and no Windows runtime test has been performed.**
- **`SurfaceStudioPro.exe`, `SurfaceStudioPro-Setup.exe` and the portable ZIP have not been built.**
  The included GitHub Actions workflow builds them on a Windows runner.
- **No resource measurements exist** (startup time, RAM, idle CPU). Nothing here claims a target was met.
  Measure it yourself with `--selfmeter` (below).
- The only checks run in the sandbox: localization key/placeholder consistency, XAML well-formedness,
  XAML resource-key references, C# bracket balance, and rendering of the icon.

## Getting the binaries

**Option A — GitHub Actions (no local tools needed)**
1. Push this folder to a GitHub repository.
2. Open *Actions → Build, test and package → Run workflow*.
3. Download the artifacts: `SurfaceStudioPro.exe`, `SurfaceStudioPro-Setup.exe`, portable ZIP, test results.
   The workflow also runs a silent install → self-test → silent uninstall round trip.

**Option B — build on Windows 11**
Requirements: .NET 10 SDK, Inno Setup 6.
```
dotnet restore
dotnet test tests/SurfaceStudioPro.Tests
dotnet publish src/SurfaceStudioPro.App -c Release -r win-x64 --self-contained true -o artifacts/publish
ISCC installer\SurfaceStudioPro.iss
```

## Unsigned installer warning

The installer and exe are **not code-signed**. Windows SmartScreen will show
"Windows protected your PC / unknown publisher". Choose *More info → Run anyway* only if you built the
file yourself or trust its source. Signing requires a code-signing certificate, which this project does not fake.

## Install / uninstall

- Run `SurfaceStudioPro-Setup.exe`. Per-user install by default (no admin needed); you may choose all users.
  Desktop and Start Menu shortcuts are offered.
- Or unzip the portable ZIP and run `SurfaceStudioPro.exe`.
- On uninstall you are asked whether to restore changes made by Smart Boost / profiles (`--restore-all`)
  and whether to delete app data in `%LOCALAPPDATA%\SurfaceStudioPro`.

## Features

- **Dashboard** — real CPU, clock, RAM, SSD, GPU, battery and uptime readings only (2 s refresh, paused when minimized).
- **Smart Boost** — preview of proposed changes, backup before applying, one-click Undo. No fake RAM cleaning;
  nothing is closed without your approval.
- **Profiles** — Turbo, Balanced, Cinema, Battery Saver. Duplicates the Balanced power plan, changes only
  whitelisted settings, and restoring puts your original plan back.
- **Startup Manager** — enable/disable via Windows' own StartupApproved mechanism; entries are never deleted;
  security/audio/IME/touch/Surface/Windows entries are protected. Per-app startup impact is not shown because Windows does not expose it reliably.
- **Storage Cleaner** — scan, review, confirm. Only approved cache/temp locations; never documents, pictures,
  passwords or browser profiles. Safety is enforced again at delete time.
- **Battery Intelligence** — health, cycle count, history/trend, runtime estimate. It never claims to repair a battery.
  The `powercfg /batteryreport` XML fallback parser is validated only against a synthetic sample, not real hardware.
- **Entertainment Hub** — Cinema mode, browser/media shortcuts, Windows display/sound tools.
- **Diagnostics** — system report with export.
- **Advisor** — offline, rule-based tips. It is not generative AI.

## Safety

The app never disables Defender, Firewall, Windows Update, Security Center, UAC, touchscreen / Wi-Fi /
Bluetooth / audio drivers, the Japanese keyboard or IME, or browser security, and uses no undocumented registry tweaks.
Every change is written to a local audit log in `%LOCALAPPDATA%\SurfaceStudioPro`.
Some powercfg setting aliases (e.g. PERFEPP, VIDEODIM) may not exist on every device; failures are tolerated and reported.
On Windows 11 the power-mode slider (overlay) is separate from power plans and is not changed by profiles.

## Command-line flags

| Flag | Purpose |
|---|---|
| `--selftest <file>` | Headless read-only smoke test; writes a report |
| `--selfmeter <sec> <file>` | Records startup ms, working set and idle CPU for that many seconds |
| `--restore-all` | Undo profile and boost sessions (used by the uninstaller) |

## Layout

```
src/SurfaceStudioPro.Core   logic and services
src/SurfaceStudioPro.App    WPF UI (MVVM, DataTemplate views, themes)
tests/SurfaceStudioPro.Tests  xunit tests
installer/                  Inno Setup script
scripts/                    icon and localization generators/checkers
.github/workflows/build.yml Windows CI
```

Localization source: `scripts/strings_source.py` → `python scripts/gen_strings.py` → `python scripts/check_strings.py`.

License: MIT.
