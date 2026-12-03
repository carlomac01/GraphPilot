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
| Unit tests | `dotnet test --solution GraphPilot.slnx` | 2026-12-02 ✔ 156/156 |
| Release build | `dotnet build GraphPilot.slnx -c Release` | 2026-12-02 ✔ |
| Full verification | `./scripts/verify.ps1` | 2026-12-02 ✔ |
| Vulnerability scan | `dotnet list GraphPilot.slnx package --vulnerable --include-transitive` | 2026-12-02 ✔ none |
| Run (dev) | `dotnet run --project src/GraphPilot.App` | 2026-12-02 ✔ |
| Run built app | `src/GraphPilot.App/bin/Debug/net10.0-windows10.0.19041.0/win-arm64/GraphPilot.exe` | 2026-12-02 ✔ |
| Portable release | `./scripts/publish.ps1` (`-AllowDirtyTree` for local test builds only) → `artifacts/release/*.zip` + `SHA256SUMS.txt` | 2026-12-02 ✔ Arm64 (x64 built, not run) |
| Install for current user | `./scripts/install-local.ps1` → `%LOCALAPPDATA%\Programs\GraphPilot` + Start menu shortcut (no admin, no registry); `-Uninstall [-RemoveData]` to remove | 2026-12-02 ✔ Arm64, launched from Start menu shortcut |
| Regenerate icon | `dotnet run --project tools/AssetGenerator -- src/GraphPilot.App/Assets` | 2026-12-02 ✔ |

Notes:
- With Microsoft.Testing.Platform, `dotnet test` takes `--solution` / `--project` rather than a positional path.
- Set `GRAPHPILOT_DATA_DIR` to run the app with an isolated data folder (settings, sign-in cache, logs), for example in UI tests.

## Test strategy
- **Unit tests (156):**
  - Core: name templates and platform name rules; rename mapping; action planning; manual guidance; the Graph HTTP client (paging, retry/Retry-After, token-host enforcement, error mapping); gateway endpoints and scopes; the bulk executor (partial failure, timeouts, cancellation, auth stop); diagnostics; PowerShell quoting; CSV injection; facets; connection settings; tenant name display; log sanitiser; device category create/rename/delete (Graph requests, no blind retry of creates, validation, device counts, PowerShell quoting, demo behaviour); action status checks (sync/rename/category verdicts, clock allowance, waiting hints, action-status failures, Graph read with fallback, demo offline devices, auto-check limits, filter, export columns); task history (added on run, newest first, progress segments, failed requests, active count, clear finished, tenant guard, reopen).
  - Presentation: settings store (round trip, hostile or corrupt or oversized files, data-folder override); Action view model (default route and concurrency from Settings, script generation, confirmation gate, run, data-change signal, mapping and category modes); Settings view model (theme, concurrency, route, forget tenant with and without confirmation); Devices view model (load, search, select, open action); connection validation; document links.
- **UI verification:** the real WinUI app was driven through UI Automation (AutomationIds and accessible names) against the demo tenant, both from the Debug build and from the unzipped portable Arm64 build outside the repository, with screenshots reviewed. Covered: Connection (empty, demo checks), Devices (filter, details pane, select all), Rename (preview, PowerShell, admin center, run, results), back to Devices (reload), Settings (dark and light theme switch), About, the in-app Third-party notices document, and Activity. On 2026-12-03 the Tasks page was driven too: a 250-device sync left mid-run (progress and badge on Tasks), check status from the card, a second task, reopening the sync with its results, and 640 px layout. Check status was driven on 250 demo devices: Sync (228 checked in, 22 offline devices waiting with last check-in and pending action status), automatic checking, the not-confirmed filter, 640 px layout, and Rename (all renamed). On 2026-12-02 the Debug build was also checked at window widths 1360, 1100, 1000, 900, 800, 760, 700 and 640 (and 1360×600): Devices (command overflow, filters flyout, overlay details, sideways table), Rename and Set category (stacked, scrolling layout; New category dialog with duplicate-name error), Categories (create, rename with dynamic-group warning, delete confirmation, other ways), Connection, Settings, About and Activity.
- **Live tenant (2026-12-02):** sign-in and all six connection checks passed against a personal test tenant, and the category list loaded. Live bulk actions and live category changes have not been verified yet.
- **Not yet tested:** live bulk actions and category changes; the x64 build on x64 hardware; high contrast; Narrator walkthrough; 200% scaling; very large tenants.

## Test data and safety
- All tests use synthetic data (`northbridge.example`, a reserved domain) and temporary folders. No real tenant data or credentials are used.
- The demo tenant makes no network calls.

## Known test limitations
- Live Graph behaviour is simulated, not observed.
- The UI Automation harness used for verification is scratch tooling, not yet a committed UI-test project (CombPilot has one; adding the same is on the roadmap).
