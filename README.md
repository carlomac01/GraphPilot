<div align="center"><a name="readme-top"></a>

<img src="src/GraphPilot.App/Assets/AppIcon.png" width="112" alt="GraphPilot icon">

<h1>GraphPilot</h1>

Find your Intune devices, then sync, rename or re-categorise hundreds of them at once.<br/>
Every change is previewed first and applied with one confirmation.

[Intune connection guide][docs-connection] · [Changelog][changelog] · [Report a bug][issues-new] · [Request a feature][issues-new]

<!-- SHIELD GROUP -->

[![][licence-shield]][licence-link]
[![][platform-shield]][support-link]
[![][dotnet-shield]][dotnet-link]
[![][winui-shield]][winui-link]
[![][ci-shield]][ci-link]
<br/>
[![][privacy-shield]][privacy-link]
[![][auth-shield]][security-link]
[![][status-shield]][support-link]

![][image-banner]

</div>

![][image-band]

<details>
<summary><kbd>Table of contents</kbd></summary>

#### TOC

- [<img src="docs/images/icons/getting-started.svg" height="20" align="top" alt=""> Getting started](#getting-started)
- [<img src="docs/images/icons/features.svg" height="20" align="top" alt=""> Features](#features)
  - [`1` Connect and check first](#1-connect-and-check-first)
  - [`2` Query your devices](#2-query-your-devices)
  - [`3` Bulk actions, previewed](#3-bulk-actions-previewed)
  - [`4` Three ways to do every action](#4-three-ways-to-do-every-action)
  - [`5` Manage device categories](#5-manage-device-categories)
  - [`6` At home on Windows 11](#6-at-home-on-windows-11)
  - [`7` Open about what is inside](#7-open-about-what-is-inside)
- [<img src="docs/images/icons/files.svg" height="20" align="top" alt=""> Permissions](#permissions)
- [<img src="docs/images/icons/installation.svg" height="20" align="top" alt=""> Installation](#installation)
- [<img src="docs/images/icons/building.svg" height="20" align="top" alt=""> Building from source](#building-from-source)
- [<img src="docs/images/icons/documents.svg" height="20" align="top" alt=""> Project documents](#project-documents)
- [<img src="docs/images/icons/support.svg" height="20" align="top" alt=""> Support and warranty](#support-and-warranty)
- [<img src="docs/images/icons/licence.svg" height="20" align="top" alt=""> Licence and trademarks](#licence-and-trademarks)

####

<br/>

</details>

<a name="getting-started"></a>

## <img src="docs/images/icons/getting-started.svg" height="34" align="top" alt=""> Getting started

GraphPilot is a Windows 11 app for Microsoft Intune admins. It signs in with your own account, reads your managed
devices through Microsoft Graph and carries out bulk actions without per-device prompts or scripts to edit.

1. Build and start GraphPilot (see [Building from source](#building-from-source)).
2. Select **Open demo tenant** to try everything with about 275 synthetic devices. Nothing signs in and nothing
   leaves your PC.
3. When you are ready for your own tenant, create an app registration (about 3 minutes, see the
   [Intune connection guide][docs-connection]), enter its IDs and select **Sign in and test**.

> [!TIP]
> Start with the demo tenant. Every action works end to end there, so you can learn the preview, the PowerShell
> script and the admin center steps before you touch a real device.

<div align="right">

[![][back-to-top]](#readme-top)

</div>

<a name="features"></a>

## <img src="docs/images/icons/features.svg" height="34" align="top" alt=""> Features

### `1` Connect and check first

![][image-feat-connect]

Sign in with your own account (multi-factor authentication works as usual). GraphPilot then runs a checklist: can it
reach the tenant, read devices and categories, and does your account have the permissions each action needs? If a
check fails, it tells you exactly what to fix.

<div align="right">

[![][back-to-top]](#readme-top)

</div>

### `2` Query your devices

![][image-feat-devices]

Filters are built from what is actually in your tenant: platform, device type, device category, model, ownership, compliance and
last check-in. Search by device name, serial number, user or model, then select the devices you want to change.
Export the list to CSV at any time.

<div align="right">

[![][back-to-top]](#readme-top)

</div>

### `3` Bulk actions, previewed

![][image-feat-actions]

**Sync**, **Rename** and **Set category** work on hundreds of devices at once. Rename with a template such as
`LT-25{serial:4+}`, or paste a list of serial numbers and names. Before anything changes you see every device, its
current and new value, and which ones are blocked and why. One confirmation applies the lot; throttling is handled
automatically and one failure does not stop the rest.

> [!IMPORTANT]
> Bulk changes affect real devices. Review every preview before you apply it.

<div align="right">

[![][back-to-top]](#readme-top)

</div>

### `4` Three ways to do every action

Every action can be carried out three ways, from the same preview:

1. **Run in app**: directly through Microsoft Graph, with per-device results and a status check afterwards.
2. **PowerShell**: a reviewable Microsoft Graph PowerShell script you can run yourself (`-WhatIf` supported).
3. **Admin center**: step-by-step instructions for the Intune admin center, with an honest note when the portal
   cannot do it in bulk.

<div align="right">

[![][back-to-top]](#readme-top)

</div>

### `5` Manage device categories

![][image-feat-categories]

Create, rename and delete Intune device categories, with device counts for each. GraphPilot warns you that Microsoft
Entra dynamic groups and assignment filters often depend on category names, so you can update them at the same time.

<div align="right">

[![][back-to-top]](#readme-top)

</div>

### `6` At home on Windows 11

![][image-feat-themes]

Fluent design with Mica, light and dark themes, keyboard access, screen-reader labels and a layout that adapts down
to narrow windows.

<div align="right">

[![][back-to-top]](#readme-top)

</div>

### `7` Open about what is inside

![][image-feat-open-source]

The licence, notice, third-party notices, dependency list and privacy statement are all readable inside the app.
GraphPilot has no telemetry and no servers of its own: it talks only to Microsoft Entra ID and Microsoft Graph, and
only after you sign in. See [PRIVACY.md][privacy-link].

<div align="right">

[![][back-to-top]](#readme-top)

</div>

<a name="permissions"></a>

## <img src="docs/images/icons/files.svg" height="34" align="top" alt=""> Permissions

GraphPilot uses **delegated** permissions only: it acts as you, with your own Intune role, and stores no secrets or
certificates. Write permissions are requested the first time you use an action that needs them.

| Used for | Microsoft Graph permission | Requested |
|---|---|---|
| Your name and the tenant name | `User.Read` | At sign-in |
| Reading devices and device categories | `DeviceManagementManagedDevices.Read.All` | At sign-in |
| Sync and rename | `DeviceManagementManagedDevices.PrivilegedOperations.All` | First use |
| Setting a device's category, and creating, renaming or deleting categories | `DeviceManagementManagedDevices.ReadWrite.All` | First use |

The [Intune connection guide][docs-connection] walks through the app registration and admin consent.

<div align="right">

[![][back-to-top]](#readme-top)

</div>

<a name="installation"></a>

## <img src="docs/images/icons/installation.svg" height="34" align="top" alt=""> Installation

Download an installer from the [latest release][releases-link] (64-bit Windows 10 or 11, x64):

- **`GraphPilot-<version>-x64-Setup.exe`**: double-click it, select **OK**, and GraphPilot is installed with a Start
  menu shortcut.
- **`GraphPilot-<version>-x64.msi`**: the same installation as a Windows Installer package, for example for scripts.

Both install for your Windows account only, into `%LOCALAPPDATA%\Programs\GraphPilot`, with no administrator rights.
Installing a newer version upgrades the old one and keeps your settings and sign-in. Uninstall from **Settings >
Apps**; your settings, sign-in cache and logs in `%LOCALAPPDATA%\GraphPilot` are left in place (delete that folder,
or use **All GraphPilot data** on the app's Settings page first, to remove them).

The installers are **not code-signed**, so Windows SmartScreen may warn that the app is unrecognised: select
**More info**, then **Run anyway**. Check the download against the SHA-256 checksum in the release notes first:

```powershell
Get-FileHash .\GraphPilot-1.0.0-x64-Setup.exe -Algorithm SHA256
```

For unattended installs:

```powershell
.\GraphPilot-1.0.0-x64-Setup.exe /silent                     # current user, no windows; exit code 0 = installed
msiexec /i GraphPilot-1.0.0-x64.msi /qn                         # current user
msiexec /i GraphPilot-1.0.0-x64.msi /qn ALLUSERS=1 MSIINSTALLPERUSER=""   # all users, Program Files (needs admin)
```

To build the installers yourself, run `./scripts/publish.ps1` (see [Building from source](#building-from-source)).

<div align="right">

[![][back-to-top]](#readme-top)

</div>

<a name="building-from-source"></a>

## <img src="docs/images/icons/building.svg" height="34" align="top" alt=""> Building from source

Requires Windows 11 and the .NET 10 SDK (see `global.json`).

```powershell
dotnet build GraphPilot.slnx
dotnet test --solution GraphPilot.slnx
./scripts/verify.ps1           # restore, build, test and Release build in one go
```

Then start `src/GraphPilot.App/bin/Debug/net10.0-windows10.0.19041.0/win-x64/GraphPilot.exe` (`win-arm64` on Arm
PCs). Set `GRAPHPILOT_DATA_DIR` to use a separate data folder.

`./scripts/publish.ps1` builds the release files into `artifacts/release` from a committed tree: per architecture, a
Setup.exe, an .msi and a portable zip, plus a CycloneDX SBOM and `SHA256SUMS.txt`. `./scripts/install-local.ps1`
installs a published build for your user without an installer (`-Uninstall` removes it).

The README pictures are generated too: `./scripts/Capture-Screenshots.ps1` drives the app over the demo tenant, and
`./scripts/Render-ReadmeArt.ps1` frames the screenshots. `./scripts/Test-Accessibility.ps1` drives it the same way to
check accessible names, keyboard focus and narrow windows on every page.

See [docs/TESTING.md][docs-testing] and [docs/ARCHITECTURE.md][docs-architecture].

<div align="right">

[![][back-to-top]](#readme-top)

</div>

<a name="project-documents"></a>

## <img src="docs/images/icons/documents.svg" height="34" align="top" alt=""> Project documents

| For | Documents |
|---|---|
| Using GraphPilot | [Intune connection guide][docs-connection] · [Privacy][privacy-link] · [Changelog][changelog] |
| Working on it | [Product brief][docs-product] · [Architecture][docs-architecture] · [Decisions][docs-decisions] · [Roadmap][docs-roadmap] · [Testing][docs-testing] · [Contributing][contributing] |
| Security and licences | [Security][security-link] · [Dependencies][dependencies] · [Third-party notices][third-party] |

<div align="right">

[![][back-to-top]](#readme-top)

</div>

<a name="support-and-warranty"></a>

## <img src="docs/images/icons/support.svg" height="34" align="top" alt=""> Support and warranty

GraphPilot is free, open-source software maintained by one person in their spare time. It is provided **"as is",
without warranty of any kind**, as set out in sections 7 and 8 of the [Apache License 2.0][licence-link]. This does
not limit any rights you have under consumer law that cannot be excluded.

- **Status:** 1.0.0, actively developed.
- **Tested on:** Windows 11 Arm64 (the x64 installers were tested there under x64 emulation, not on an x64 PC).
  Windows 10 may work but is not tested.
- **Verified so far:** sign-in and the connection checks against a live tenant; bulk actions and category management
  against the demo tenant only. Screen-reader names, keyboard use, high contrast, and 125%, 150% and 200% scaling
  were checked with `./scripts/Test-Accessibility.ps1`; a spoken Narrator walkthrough has not been done yet.
- **Help and bug reports:** open a [GitHub issue][issues-new]. Support is best effort, with no guaranteed response time.
- **Security issues:** report them privately, as described in [SECURITY.md][security-link].
- **Known limitations:** renaming uses a Microsoft Graph beta API that Microsoft may change; a device applies a
  new name at its next check-in (Windows after a restart), and an iOS/iPadOS enrollment profile's name template can
  revert it.

<div align="right">

[![][back-to-top]](#readme-top)

</div>

<a name="licence-and-trademarks"></a>

## <img src="docs/images/icons/licence.svg" height="34" align="top" alt=""> Licence and trademarks

Copyright © 2026 Carlo Cunanan. Licensed under the [Apache License 2.0][licence-link] (SPDX: `Apache-2.0`). See
[NOTICE][notice] and [THIRD-PARTY-NOTICES.md][third-party] for third-party components.

GraphPilot is an independent project and is not affiliated with, sponsored by or endorsed by Microsoft. Microsoft,
Intune, Microsoft Entra, Microsoft Graph, Windows and PowerShell are trademarks of the Microsoft group of companies.

<div align="right">

[![][back-to-top]](#readme-top)

</div>

<!-- LINK GROUP -->

[auth-shield]: https://img.shields.io/badge/sign--in-delegated_only-A9BCCB?labelColor=1E2C3A&style=flat-square
[back-to-top]: https://img.shields.io/badge/-back_to_top-1E2C3A?style=flat-square
[changelog]: CHANGELOG.md
[ci-link]: https://github.com/carlomac01/GraphPilot/actions/workflows/ci.yml
[ci-shield]: https://img.shields.io/github/actions/workflow/status/carlomac01/GraphPilot/ci.yml?branch=main&label=build&labelColor=1E2C3A&style=flat-square
[contributing]: CONTRIBUTING.md
[dependencies]: DEPENDENCIES.md
[docs-architecture]: docs/ARCHITECTURE.md
[docs-connection]: docs/INTUNE-CONNECTION-GUIDE.md
[docs-decisions]: docs/decisions/
[docs-product]: docs/PRODUCT.md
[docs-roadmap]: docs/ROADMAP.md
[docs-testing]: docs/TESTING.md
[dotnet-link]: https://dotnet.microsoft.com/
[dotnet-shield]: https://img.shields.io/badge/.NET-10-3F6485?labelColor=1E2C3A&style=flat-square
[image-band]: docs/images/band.png
[image-banner]: docs/images/banner.png
[image-feat-actions]: docs/images/feature-actions.png
[image-feat-categories]: docs/images/feature-categories.png
[image-feat-connect]: docs/images/feature-connect.png
[image-feat-devices]: docs/images/feature-devices.png
[image-feat-open-source]: docs/images/feature-open-source.png
[image-feat-themes]: docs/images/feature-themes.png
[issues-new]: https://github.com/carlomac01/GraphPilot/issues/new
[releases-link]: https://github.com/carlomac01/GraphPilot/releases/latest
[licence-link]: LICENSE
[licence-shield]: https://img.shields.io/badge/licence-Apache--2.0-3F6485?labelColor=1E2C3A&style=flat-square
[notice]: NOTICE
[platform-shield]: https://img.shields.io/badge/Windows_11-x64_|_ARM64-3F6485?labelColor=1E2C3A&style=flat-square
[privacy-link]: PRIVACY.md
[privacy-shield]: https://img.shields.io/badge/telemetry-none-A9BCCB?labelColor=1E2C3A&style=flat-square
[security-link]: SECURITY.md
[status-shield]: https://img.shields.io/badge/status-1.0.0-A9BCCB?labelColor=1E2C3A&style=flat-square
[support-link]: #support-and-warranty
[third-party]: THIRD-PARTY-NOTICES.md
[winui-link]: https://learn.microsoft.com/windows/apps/winui/winui3/
[winui-shield]: https://img.shields.io/badge/WinUI-3-3F6485?labelColor=1E2C3A&style=flat-square
