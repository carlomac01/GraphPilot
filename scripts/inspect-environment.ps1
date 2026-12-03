# Copyright (c) 2026 Carlo Cunanan.
# SPDX-License-Identifier: Apache-2.0

[CmdletBinding()]
param()

$ErrorActionPreference = 'Continue'

Write-Host '=== Local development environment (read-only) ===' -ForegroundColor Cyan
Write-Host "Computer: $env:COMPUTERNAME"
Write-Host "User profile path: $env:USERPROFILE"
Write-Host "PowerShell: $($PSVersionTable.PSVersion)"

foreach ($tool in @(
    @{ Name = 'dotnet'; Args = @('--info') },
    @{ Name = 'git'; Args = @('--version') },
    @{ Name = 'pwsh'; Args = @('--version') }
)) {
    Write-Host "`n--- $($tool.Name) ---" -ForegroundColor Yellow
    $command = Get-Command $tool.Name -ErrorAction SilentlyContinue
    if ($command) {
        & $command.Source @($tool.Args)
    } else {
        Write-Host 'Not found on PATH.'
    }
}

Write-Host "`n--- Installed .NET SDKs ---" -ForegroundColor Yellow
if (Get-Command dotnet -ErrorAction SilentlyContinue) {
    dotnet --list-sdks
    Write-Host "`n--- Installed .NET runtimes ---" -ForegroundColor Yellow
    dotnet --list-runtimes
}

Write-Host "`n--- Visual Studio locator ---" -ForegroundColor Yellow
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (Test-Path -LiteralPath $vswhere) {
    # vswhere supports text, json and xml output (not table).
    & $vswhere -all -products '*' -format text | Select-String -Pattern '^(displayName|installationVersion|installationPath|isPrerelease):'
} else {
    Write-Host 'vswhere.exe not found at the standard location. Visual Studio may still be installed; inspect using the Visual Studio Installer.'
}

Write-Host "`nEnvironment inspection complete. No software was installed and no machine settings were changed." -ForegroundColor Green
