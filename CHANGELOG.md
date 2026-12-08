# Changelog

Notable user-facing changes for each release are recorded here.

## 1.0.0 (2026-12-08)

First public release.

### Added (installers)
- **`GraphPilot-1.0.0-x64-Setup.exe`** and **`GraphPilot-1.0.0-x64.msi`**: install GraphPilot for the current user (`%LOCALAPPDATA%\Programs\GraphPilot`) with a Start menu shortcut and an entry in Settings > Apps, without administrator rights. Newer versions upgrade older ones and keep settings and sign-in; downgrades are refused. `/silent` on the Setup.exe and `msiexec /qn` install unattended; `ALLUSERS=1` installs the .msi for all users.
- The installers are built with project code and Windows' own Windows Installer and makecab (`installer/`); no third-party installer toolkit. They are not code-signed.

### Added
- WPF (.NET 10, Fluent theme) desktop app: Connection, Devices, Activity, About & privacy pages.
- Delegated Microsoft Entra sign-in with your own app registration; DPAPI-encrypted token cache; incremental consent for write permissions.
- Connection diagnostics checklist with plain-language remedies.
- Demo tenant with about 275 synthetic devices (no network).
- Device explorer: paged loading, search, filters built from tenant data, details pane, CSV export.
- Bulk Sync, Rename (naming templates or serial→name list) and Set category, each with preview, confirmation, per-device results and results export.
- Three routes per action: run in app (Microsoft Graph), PowerShell script (`-WhatIf` supported), Intune admin-center steps with limits.
- Scripts: `publish.ps1` (single-file x64/Arm64 executables, SHA-256 checksums, licence notices); `.slnx` support in build scripts.
- Docs: product brief, architecture, ADRs 0001–0004, testing guide, roadmap, privacy notice, dependency inventory, third-party notices, Intune connection guide.

### Added (since the WinUI switch)
- **Categories page**: create, rename and delete Intune device categories, with device counts per category, a dynamic-group warning before renames and deletes, and the matching PowerShell commands and admin-center path.
- **New category…** on the Set category page creates a category without leaving the action and selects it.
- **Check status** after any action: reads each device from Intune again (read permission only) and shows, per device, whether the change has reached it. Sync: checked in since the request or still waiting (with last check-in time and Intune's device action status); Rename: new name shown, pending or failed; Set category: category shown. Checking starts by itself after each run and repeats every minute for up to 30 minutes (with an explanation of why once a minute), a "not confirmed yet" filter, and status columns in the results export.
- **Tasks page**: every action you run is kept for the session with a coloured completion bar (confirmed on devices / waiting / failed / not yet confirmed), its state and Open, Check status and Remove buttons; a badge on Tasks shows how many are still active. Tasks keep running and checking while you use other pages, and Open brings back the full results. Nothing is saved to disk.

### Changed
- **UI rebuilt in WinUI 3** to match CombPilot, by the same author (ADR-0005): Mica window, custom title bar with connection status, NavigationView (Connection, Devices, Activity; About and Settings in the footer), Windows 11 Settings-style cards, InfoBars, and an in-app document viewer.
- New **Settings** page: saved tenant details (forget), requests at the same time, default action route, theme (Windows/light/dark), sign-in data deletion, logs and data folders.
- Bulk actions now open as an in-app page with Run in app / PowerShell / Admin center tabs, instead of a separate window.
- New original app icon (`tools/AssetGenerator`).
- Releases are now portable zips per architecture (WinUI can't be single-file).
- `scripts/install-local.ps1`: per-user install with a Start menu shortcut, and uninstall (no admin rights, no registry changes).
- Licensed under the Apache License 2.0, with a NOTICE file that ships with every build; `publish.ps1` refuses to build without LICENSE and NOTICE.
- The app icon now uses the same palette as CombPilot (navy tile, sand screen, muted blue).
- Demo tenant data uses an invented company, Northbridge Demo Co.
- GitHub Actions CI (Release build, tests, vulnerable-package audit, secret scan, unsigned portable builds) and Dependabot.
- `publish.ps1` (and CI) also writes a CycloneDX SBOM, `GraphPilot-<version>.sbom.cdx.json`, and lists it in `SHA256SUMS.txt`. The generator is pinned in a local tool manifest (`dotnet-tools.json`), and `nuget.config` limits package restore to nuget.org.
- `scripts/Test-Accessibility.ps1` checks every page of the running app for controls without an accessible name, where Tab takes keyboard focus, and controls cut off in a narrow window.

- **Sort the device list by any column**: select a column heading to sort by it (again to reverse), or pick from 15 fields in the sort menu, including device type, OS version, platform, compliance, ownership, user principal name and enrolment date. Names, serials and versions sort in natural order ("LT-2" before "LT-10"), and devices without a value always come last.
- **Device symbols**: each device shows a symbol for its kind (desktop, laptop, tablet, phone, Cloud PC, virtual machine, headset, meeting-room device, or computer when the model doesn't say), worked out from the model and OS names, and a tag with its operating system and version (for example Windows 11, iPadOS 18, Android 15, Linux). Operating systems are shown by name, not by brand logo. A new Platform column and a Device type filter and sort field; the details pane, filter headings and action pages show the symbols too; the CSV export gains a Device type column. The demo tenant adds iPhones, Android phones, Cloud PCs, Linux laptops, a Surface Hub, a HoloLens, a Quest headset, a Mac mini, a virtual machine and two more PCs.

### Fixed
- A settings file without a "requests at the same time" value fell back to 1 instead of the default of 4.
- View models moved to a UI-free `GraphPilot.Presentation` project and are now unit-tested (156 tests).
- Screen readers now announce ten buttons and expanders that had no accessible name, such as Go to devices, the app-registration guide, Other ways, Clear finished, Save as .ps1… and Open Intune admin center.
- In high contrast, accent buttons with an icon (Go to devices, Open, Check status, Apply changes) no longer show a black box behind their text.
- You can now leave an action page while changes are being applied; the task carries on and stays on the Tasks page. Closing GraphPilot still asks first if any task is applying changes.
- A check-in within the clock allowance but just before the request no longer says "right after the request".
- Buttons no longer disappear when the window is narrow or short: device actions move into a "More" (…) menu, filters become a flyout, the details pane floats over the list, tables scroll sideways, and action pages stack and scroll.
- Tenant name no longer repeats ("example.org (example.org)") when the tenant's display name is its domain.
- After browser sign-in, the browser tab now says "Signed in, you can close this tab". Some browsers show "connection reset" instead, because Microsoft's sign-in library closes its local listener immediately; the app now explains that this is harmless.

### Security
- Access tokens are only sent to `https://graph.microsoft.com` (paging links validated; redirects disabled).
- Graph object IDs are validated as GUIDs; generated PowerShell is injection-safe (including Unicode quote variants); CSV exports are protected against formula injection.
- Logs never contain tokens; e-mail-like values are redacted and line breaks flattened. Logs are kept 14 days.
- One device's failure or timeout no longer aborts a bulk run (found in internal security review).
