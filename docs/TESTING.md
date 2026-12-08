# Build, Test and Run Guide

## Environment (verified 2026-12-02)
- Windows 11 Pro 10.0.26200, **Arm64** (the only environment tested so far).
- .NET SDK 10.0.404 (pinned in `global.json`, `rollForward: latestFeature`); runtime 10.0.15.
- Windows App SDK 2.6.5 comes from NuGet. Nothing needs installing on the machine, and Visual Studio isn't required.
- Target frameworks: `net10.0` (Core, Presentation, tests), `net10.0-windows10.0.19041.0` (WinUI app).
- Tests run on xUnit v3 + Microsoft.Testing.Platform (opted in via `global.json`).

## Commands (run from the repository root in PowerShell)
| Purpose | Exact command | Last verified |
|---|---|---|
| Restore | `dotnet restore GraphPilot.slnx` | 2026-12-02 ✔ |
| Debug build | `dotnet build GraphPilot.slnx` | 2026-12-02 ✔ 0 warnings |
| Unit tests | `dotnet test --solution GraphPilot.slnx` | 2026-12-08 ✔ 227/227 |
| Release build | `dotnet build GraphPilot.slnx -c Release` | 2026-12-02 ✔ |
| Full verification | `./scripts/verify.ps1` | 2026-12-02 ✔ |
| Vulnerability scan | `dotnet list GraphPilot.slnx package --vulnerable --include-transitive` | 2026-12-02 ✔ none |
| Run (dev) | `dotnet run --project src/GraphPilot.App` | 2026-12-02 ✔ |
| Run built app | `src/GraphPilot.App/bin/Debug/net10.0-windows10.0.19041.0/win-arm64/GraphPilot.exe` | 2026-12-02 ✔ |
| Portable release | `./scripts/publish.ps1` (`-AllowDirtyTree` for local test builds only) → `artifacts/release/*.zip` + `SHA256SUMS.txt` | 2026-12-02 ✔ Arm64 (x64 built, not run) |
| SBOM | Written by `./scripts/publish.ps1` → `artifacts/release/GraphPilot-<version>.sbom.cdx.json` (CycloneDX 1.7, 19 components) | 2026-12-08 ✔ |
| Installers | `./scripts/publish.ps1` → `artifacts/release/GraphPilot-<version>-<arch>-Setup.exe` and `.msi` (built by `installer/MsiBuilder`; Setup program in `installer/Setup`) | 2026-12-08 ✔ x64 on Arm64 under emulation: see Installer tests below |
| Accessibility check | `./scripts/Test-Accessibility.ps1 -Label <name>` (Release build; turn on high contrast or change scaling first) → `artifacts/accessibility/<name>/report.md` + screenshots | 2026-12-08 ✔ 0 issues at 125%, 150%, 200% and in high contrast |
| Install for current user | `./scripts/install-local.ps1` → `%LOCALAPPDATA%\Programs\GraphPilot` + Start menu shortcut (no admin, no registry); `-Uninstall [-RemoveData]` to remove | 2026-12-02 ✔ Arm64, launched from Start menu shortcut |
| Regenerate icon | `dotnet run --project tools/AssetGenerator -- src/GraphPilot.App/Assets` | 2026-12-02 ✔ |

Notes:
- With Microsoft.Testing.Platform, `dotnet test` takes `--solution` / `--project` rather than a positional path.
- Set `GRAPHPILOT_DATA_DIR` to run the app with an isolated data folder (settings, sign-in cache, logs), for example in UI tests.

## Test strategy
- **Unit tests (227):**
  - Core: name templates and platform name rules; rename mapping; action planning; manual guidance; the Graph HTTP client (paging, retry/Retry-After, token-host enforcement, error mapping); gateway endpoints and scopes; the bulk executor (partial failure, timeouts, cancellation, auth stop); diagnostics; PowerShell quoting; CSV injection; facets; connection settings; tenant name display; log sanitiser; device category create/rename/delete (Graph requests, no blind retry of creates, validation, device counts, PowerShell quoting, demo behaviour); action status checks (sync/rename/category verdicts, clock allowance, waiting hints, action-status failures, Graph read with fallback, demo offline devices, auto-check limits, filter, export columns); task history (added on run, newest first, progress segments, failed requests, active count, clear finished, tenant guard, reopen).
  - Presentation: settings store (round trip, hostile or corrupt or oversized files, data-folder override); Action view model (default route and concurrency from Settings, script generation, confirmation gate, run, data-change signal, mapping and category modes); Settings view model (theme, concurrency, route, forget tenant with and without confirmation); Devices view model (load, search, select, open action); connection validation; document links.
- **UI verification:** the real WinUI app was driven through UI Automation (AutomationIds and accessible names) against the demo tenant, both from the Debug build and from the unzipped portable Arm64 build outside the repository, with screenshots reviewed. Covered: Connection (empty, demo checks), Devices (filter, details pane, select all), Rename (preview, PowerShell, admin center, run, results), back to Devices (reload), Settings (dark and light theme switch), About, the in-app Third-party notices document, and Activity. On 2026-12-03 the Tasks page was driven too: a 250-device sync left mid-run (progress and badge on Tasks), check status from the card, a second task, reopening the sync with its results, and 640 px layout. Check status was driven on 250 demo devices: Sync (228 checked in, 22 offline devices waiting with last check-in and pending action status), automatic checking, the not-confirmed filter, 640 px layout, and Rename (all renamed). On 2026-12-02 the Debug build was also checked at window widths 1360, 1100, 1000, 900, 800, 760, 700 and 640 (and 1360×600): Devices (command overflow, filters flyout, overlay details, sideways table), Rename and Set category (stacked, scrolling layout; New category dialog with duplicate-name error), Categories (create, rename with dynamic-group warning, delete confirmation, other ways), Connection, Settings, About and Activity.
- **Live tenant (2026-12-02):** sign-in and all six connection checks passed against a personal test tenant, and the category list loaded. Live bulk actions and live category changes have not been verified yet.
- **Accessibility (2026-12-08):** `scripts/Test-Accessibility.ps1` visited every page (Connection, Devices, the Rename preview, Categories, Tasks, Activity, Settings, About) in the Release build on the demo tenant. It ran at 125% (this display's default), 150% and 200% scaling, and in Windows high contrast with the app set to Light, Dark and Windows theme.
  - **Accessible names:** every interactive control on screen has one. The first run found ten buttons and expanders without one, and these are now fixed.
  - **Keyboard:** Tab moves through each page's controls in order and cycles back to the start, with no traps. Focus never leaves the app, and the focus outline is visible in each screenshot.
  - **Narrow windows:** at 640 px (760 px at 200%) nothing is cut off. Filters become a flyout and the table scrolls sideways.
  - **High contrast:** the app uses the system contrast colours throughout. Accent buttons with icons had a black text backplate, which is now fixed; their text measures about 7.9:1 against the button.
  - Screenshots of each run were reviewed.
- **Installer tests (2026-12-08):** the x64 Setup.exe and .msi were tested on this Windows 11 Arm64 PC, where they run under x64 emulation. A same-content 1.0.1 package, built with `installer/MsiBuilder`, served for the upgrade tests.
  - **.msi with `msiexec /qn`:** installing 1.0.0 put all 478 files in `%LOCALAPPDATA%\Programs\GraphPilot`, with a Start menu shortcut and a Settings > Apps entry (version, publisher, install location, project link). Running 1.0.0 again changed nothing. Upgrading to 1.0.1 kept all 478 files and left one entry. Installing 1.0.0 over 1.0.1 was refused (exit 1603, "A newer version of GraphPilot is already installed"). Uninstalling removed the folder, shortcut and entry. The settings, sign-in cache and logs in `%LOCALAPPDATA%\GraphPilot` were untouched throughout.
  - **Setup.exe, interactive:** the dialogs were driven through UI Automation. The confirmation shows the install folder and licence; after OK, Windows Installer's progress bar appears, then "Start GraphPilot now?". Yes started the installed app, which opened its window. With GraphPilot running, Setup asks to close it first, and Cancel exits with 1602.
  - **Setup.exe, `/silent`:** installs with no windows and exits 0.
  - **Unit tests:** stable IDs, version validation and the Setup.exe payload (round trip, damaged or missing payload).
  - **Not tested:** an all-users install (`ALLUSERS=1`, which needs administrator rights), the Arm64 installers, and any installer on x64 hardware.
- **Not yet tested:** live bulk actions and category changes; the x64 build on x64 hardware; a spoken Narrator walkthrough (names, roles and live regions were checked through UI Automation, which is what Narrator reads); very large tenants.

## Test data and safety
- All tests use synthetic data (`northbridge.example`, a reserved domain) and temporary folders. No real tenant data or credentials are used.
- The demo tenant makes no network calls.

## Known test limitations
- Live Graph behaviour is simulated, not observed.
- UI checks are PowerShell scripts that drive the real app through UI Automation (`scripts/Test-Accessibility.ps1`, `scripts/Capture-Screenshots.ps1`). They need an interactive desktop, so they don't run in CI, and there is no committed UI-test project yet (CombPilot has one; adding the same is on the roadmap).
- The accessibility script doesn't change Windows settings itself. Turn on high contrast (left Alt + left Shift + Print Screen) or change display scaling first, then run it.
