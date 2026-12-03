# Copyright (c) 2026 Carlo Cunanan.
# SPDX-License-Identifier: Apache-2.0

<#
.SYNOPSIS
    Installs (or removes) a local GraphPilot build for the current Windows user only.

.DESCRIPTION
    Copies a published build to %LOCALAPPDATA%\Programs\GraphPilot and adds a Start menu
    shortcut for the current user. No administrator rights, no registry changes and nothing
    machine-wide. Run ./scripts/publish.ps1 first so the build exists.

    -Uninstall removes the program folder and the shortcut. Your settings, sign-in cache and
    logs in %LOCALAPPDATA%\GraphPilot are kept unless you also pass -RemoveData.

.EXAMPLE
    ./scripts/install-local.ps1
.EXAMPLE
    ./scripts/install-local.ps1 -Uninstall -RemoveData
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [ValidateSet('win-x64', 'win-arm64')]
    [string]$Runtime,
    [string]$Source,
    [switch]$Uninstall,
    [switch]$RemoveData
)

$ErrorActionPreference = 'Stop'
$repoRoot   = Split-Path -Parent $PSScriptRoot
$installDir = Join-Path $env:LOCALAPPDATA 'Programs\GraphPilot'
$marker     = Join-Path $installDir '.graphpilot-install'
$shortcut   = Join-Path ([Environment]::GetFolderPath('Programs')) 'GraphPilot.lnk'
$dataDir    = Join-Path $env:LOCALAPPDATA 'GraphPilot'

function Assert-NotRunning {
    $running = Get-Process -Name 'GraphPilot' -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -and $_.Path.StartsWith($installDir, [StringComparison]::OrdinalIgnoreCase) }
    if ($running) { throw 'GraphPilot is running from the install folder. Close it and try again.' }
}

function Remove-Install {
    [CmdletBinding(SupportsShouldProcess)]
    param()
    if (Test-Path $installDir) {
        # Only delete a folder this script created, never an unrelated one with the same name.
        if (-not (Test-Path $marker)) { throw "$installDir was not created by this script; not removing it." }
        if ($PSCmdlet.ShouldProcess($installDir, 'Remove program folder')) { Remove-Item $installDir -Recurse -Force }
    }
}

Assert-NotRunning

if ($Uninstall) {
    Remove-Install
    if ((Test-Path $shortcut) -and $PSCmdlet.ShouldProcess($shortcut, 'Remove Start menu shortcut')) { Remove-Item $shortcut -Force }
    if ($RemoveData -and (Test-Path $dataDir) -and $PSCmdlet.ShouldProcess($dataDir, 'Remove settings, sign-in cache and logs')) {
        Remove-Item $dataDir -Recurse -Force
    }
    Write-Host 'GraphPilot removed.' -ForegroundColor Green
    if (-not $RemoveData -and (Test-Path $dataDir)) { Write-Host "Your data is still in $dataDir (use -RemoveData to delete it)." }
    return
}

if (-not $Runtime) {
    # Use the machine's native architecture. An emulated (x64) PowerShell on an Arm64 PC reports X64 through
    # RuntimeInformation and PROCESSOR_ARCHITECTURE, so read the system value, which isn't redirected.
    $native = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Environment' -ErrorAction SilentlyContinue).PROCESSOR_ARCHITECTURE
    if (-not $native) { $native = [string][System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture }
    $Runtime = if ($native -match 'ARM64') { 'win-arm64' } else { 'win-x64' }
}
Write-Host "Installing the $Runtime build."
if (-not $Source) { $Source = Join-Path $repoRoot "artifacts\publish\$Runtime" }
if (-not (Test-Path (Join-Path $Source 'GraphPilot.exe'))) {
    throw "No published build at $Source. Run ./scripts/publish.ps1 first."
}

Remove-Install
if ($PSCmdlet.ShouldProcess($installDir, "Install from $Source")) {
    New-Item -ItemType Directory -Path $installDir -Force | Out-Null
    Copy-Item -Path (Join-Path $Source '*') -Destination $installDir -Recurse -Force
    Set-Content -Path $marker -Value "Installed by scripts/install-local.ps1 from $Runtime build" -Encoding UTF8
}

$exe = Join-Path $installDir 'GraphPilot.exe'
if ($PSCmdlet.ShouldProcess($shortcut, 'Create Start menu shortcut')) {
    $shell = New-Object -ComObject WScript.Shell
    $link = $shell.CreateShortcut($shortcut)
    $link.TargetPath = $exe
    $link.WorkingDirectory = $installDir
    $link.IconLocation = "$exe,0"
    $link.Description = 'GraphPilot: Intune device actions via Microsoft Graph'
    $link.Save()
    [System.Runtime.InteropServices.Marshal]::ReleaseComObject($shell) | Out-Null
}

Write-Host "GraphPilot installed to $installDir" -ForegroundColor Green
Write-Host "Start menu shortcut: $shortcut"
