# Dependency Inventory

Last reviewed: 2026-12-02 (WinUI 3 build). Versions are pinned centrally in `Directory.Packages.props`. Licences were read from each package's `.nuspec` / bundled licence file in the local NuGet cache unless stated otherwise. This is an engineering record, not legal advice.

## Shipped with the application
| Package/component | Version | Direct/transitive | Publisher / source | Licence | Obligations | Notes |
|---|---|---|---|---|---|---|
| Microsoft.WindowsAppSDK.WinUI (+ .Foundation, .InteractiveExperiences, .Base) | 2.6.5 | Direct (App) | Microsoft | **Microsoft Software License Terms – Windows App SDK (proprietary)** | Distributor must meet section 3(b): end-user terms at least as protective, indemnity. Ship `license.txt` + NOTICE files (done via csproj) | **Accepted by the owner, 2026-12-03** |
| Microsoft.Web.WebView2 (loader/projection, via WinUI) | 1.0.3719.77 | Transitive | Microsoft | BSD-style (bundled LICENSE.txt) | Reproduce notice (shipped in `licenses/WebView2`) | Not used directly |
| Microsoft.Windows.SDK.NET projection | 10.0.19041.55 | Framework (TFM) | Microsoft | Windows SDK licence terms | Redistributable per SDK terms | From `net10.0-windows10.0.19041.0` |
| WinRT.Runtime (C#/WinRT) | 2.2.0 | Framework (TFM) | Microsoft | MIT | Keep notice | |
| Markdig | 1.6.0 | Direct (App) | Alexandre Mutel, github.com/xoofx/markdig | BSD-2-Clause (nuspec expression) | Reproduce copyright + licence (in THIRD-PARTY-NOTICES.md) | Package has no licence file; notice text taken from the owner's CombPilot records. **Verify against upstream LICENSE before release** |
| CommunityToolkit.Mvvm | 8.4.2 | Direct | .NET Foundation | MIT | Keep notice | |
| Microsoft.Identity.Client (MSAL.NET) | 4.93.0 | Direct (Core) | Microsoft | MIT | Keep notice | |
| Microsoft.Identity.Client.Extensions.Msal | 4.93.0 | Direct (Core) | Microsoft | MIT | Keep notice | |
| Microsoft.IdentityModel.Abstractions | 8.14.0 | Transitive | Microsoft | MIT | Keep notice | |
| System.Security.Cryptography.ProtectedData | 4.5.0 | Transitive | .NET Foundation | MIT (bundled LICENSE.TXT verified) | Keep notice | Old (2018), no known vulnerabilities |
| Microsoft.Extensions.DependencyInjection, Logging (+ Abstractions, Options, Primitives) | 10.0.15 | Direct / transitive | Microsoft | MIT | Keep notice | |
| .NET runtime | 10.0.15 | Self-contained | .NET Foundation | MIT + third-party notices | Ship `LICENSE.txt` and `THIRD-PARTY-NOTICES.txt` (done via csproj target) | |
| .NET runtime (trimmed, inside `GraphPilot-<version>-<arch>-Setup.exe`) | 10.0.15 | Self-contained | .NET Foundation | MIT + third-party notices | Same notices; the setup program installs them in `licenses\dotnet` | The setup program itself is project code (`installer/Setup`) |

The `.msi` contains only the files listed above. It is written by project code (`installer/MsiBuilder`) using Windows Installer (`msi.dll`) and `makecab.exe`, which are part of Windows and are not redistributed. No third-party installer toolkit is used.

Vulnerability scan (`dotnet list package --vulnerable --include-transitive`, 2026-12-02): none reported.

## Build-time only (not shipped)
| Package | Version | Licence | Notes |
|---|---|---|---|
| Microsoft.Windows.SDK.BuildTools (+ .MSIX) | 10.0.28000.3231 / 1.7.251221100 | Windows SDK licence (https://aka.ms/WinSDKLicenseURL) | XAML/PRI build tooling |
| CycloneDX (.NET tool, `dotnet-tools.json`) | 6.3.2 | Apache-2.0 | SBOM generation |
| tools/AssetGenerator (project) | n/a | Project code | Uses WPF only to render the icon; not shipped |
| installer/MsiBuilder (project) | n/a | Project code | Builds the `.msi` and appends it to the setup program; not shipped |

## Development and test only (not shipped)
| Package | Version | Licence (nuspec) | Notes |
|---|---|---|---|
| xunit.v3 (+ assert, core, runner packages) | 4.0.3 | Apache-2.0 | Test framework |
| xunit.runner.visualstudio | 4.0.1 | Apache-2.0 | Test adapter |
| xunit.analyzers | 2.3.0 | Apache-2.0 | Analyzer |
| Microsoft.NET.Test.Sdk, Microsoft.TestPlatform.*, Microsoft.CodeCoverage | 18.12.0 | MIT | Test host |
| Microsoft.Testing.Platform (+ MSBuild, Telemetry, TrxReport) | 2.5.2 | MIT | Includes runner telemetry; scripts set `TESTINGPLATFORM_TELEMETRY_OPTOUT=1` |
| Microsoft.ApplicationInsights | 2.23.0 | MIT | Pulled in by test-runner telemetry; dev only |
| coverlet.collector | 6.0.4 | MIT | Coverage collector |
| Microsoft.Win32.Registry 5.0.0, System.Security.AccessControl 6.0.1, Microsoft.Bcl.AsyncInterfaces 6.0.0 | various | MIT | Transitive test-host dependencies |

## Compatibility
- Open-source components (MIT, BSD-2-Clause, BSD-style) are compatible with the proposed Apache-2.0 project licence (or MIT).
- The **Windows App SDK** is not open source. Redistributing it is permitted, but adds the distributor obligations above. GraphPilot's own source can still be open source; binary releases carry the Microsoft terms for those files. CombPilot, by the same author, is in the same position.

## Inventory commands
```powershell
dotnet list GraphPilot.slnx package --include-transitive
dotnet list GraphPilot.slnx package --vulnerable --include-transitive
dotnet list GraphPilot.slnx package --deprecated
```

## SBOM
- `./scripts/publish.ps1` writes `artifacts/release/GraphPilot-<version>.sbom.cdx.json` (CycloneDX 1.7 JSON) next to the portable zips and lists it in `SHA256SUMS.txt`. CI builds it on every run.
- The generator is the CycloneDX .NET tool, pinned in the local tool manifest `dotnet-tools.json` (no global install).
- It lists the app's NuGet packages, including the build-time ones above. The self-contained .NET runtime is not a NuGet package, so it is not in the SBOM; it is listed in this file and in `THIRD-PARTY-NOTICES.md`.
