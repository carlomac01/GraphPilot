# Copyright (c) 2026 Carlo Cunanan.
# SPDX-License-Identifier: Apache-2.0

[CmdletBinding()]
param(
    # Target architectures. Each produces a self-contained portable folder and zip (no .NET or Windows App SDK install needed).
    [ValidateSet('win-x64', 'win-arm64')]
    [string[]]$Runtime = @('win-x64', 'win-arm64'),
    [switch]$AllowDirtyTree
)

. (Join-Path $PSScriptRoot '_common.ps1')
$root = Get-RepositoryRoot
Set-Location -LiteralPath $root

# Release provenance: refuse to build release artifacts from uncommitted changes unless explicitly allowed.
$commit = 'uncommitted'
if (Get-Command git -ErrorAction SilentlyContinue) {
    # Windows PowerShell treats native stderr as an error under 'Stop'; git output is advisory here.
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $status = git status --porcelain 2>$null
    $head = git rev-parse --short HEAD 2>$null
    $headOk = $LASTEXITCODE -eq 0
    $ErrorActionPreference = $previous
    if ($headOk -and $head) { $commit = $head }
    if (-not $headOk -and -not $AllowDirtyTree) {
        throw 'No commit found. Release artifacts must be built from a committed source revision.'
    }
    if ($status -and -not $AllowDirtyTree) {
        throw 'The working tree has uncommitted changes. Commit first, or pass -AllowDirtyTree for a local test build (not for release).'
    }
}

[xml]$props = Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props')
$version = ($props.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1)
$outRoot = Join-Path $root 'artifacts\publish'
$releaseRoot = Join-Path $root 'artifacts\release'
New-Item -ItemType Directory -Force -Path $outRoot, $releaseRoot | Out-Null
$project = Join-Path $root 'src\GraphPilot.App\GraphPilot.App.csproj'
$checksums = @()
$msiBuilder = Join-Path $root 'installer\MsiBuilder\MsiBuilder.csproj'
$setupProject = Join-Path $root 'installer\Setup\Setup.csproj'
$appIcon = Join-Path $root 'src\GraphPilot.App\Assets\AppIcon.ico'

foreach ($notice in @('LICENSE', 'NOTICE')) {
    if (-not (Test-Path -LiteralPath (Join-Path $root $notice))) { throw "The repository has no $notice file: builds without it must not be distributed." }
}

foreach ($rid in $Runtime) {
    $out = Join-Path $outRoot $rid
    if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force }
    # ContinuousIntegrationBuild turns on PathMap (Directory.Build.props), so local builds don't embed this PC's folder
    # paths in the binaries, exactly as CI builds don't.
    Invoke-DotNet -Arguments @(
        'publish', $project, '--configuration', 'Release', '--runtime', $rid, '--self-contained', 'true',
        '-p:DebugType=none', '-p:ContinuousIntegrationBuild=true', '--output', $out, '--nologo'
    ) -Purpose "Publish $rid"

    foreach ($required in @('GraphPilot.exe', 'GraphPilot.pri', 'LICENSE', 'NOTICE', 'THIRD-PARTY-NOTICES.md', 'PRIVACY.md', 'licenses\WindowsAppSDK\LICENSE.txt', 'licenses\dotnet\LICENSE.txt')) {
        if (-not (Test-Path -LiteralPath (Join-Path $out $required))) { throw "Publish output for $rid is missing $required." }
    }

    $zip = Join-Path $releaseRoot "GraphPilot-$version-$rid-portable.zip"
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory($out, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    $checksums += "$hash  $(Split-Path -Leaf $zip)"

    # Installers: an .msi built with Windows' own msi.dll and makecab (installer/MsiBuilder), and a Setup.exe that
    # carries that .msi and installs it (installer/Setup). Both install per user without administrator rights.
    $arch = $rid -replace '^win-', ''
    $msi = Join-Path $releaseRoot "GraphPilot-$version-$arch.msi"
    Invoke-DotNet -Arguments @(
        'run', '--project', $msiBuilder, '--configuration', 'Release', '--',
        '--source', $out, '--output', $msi, '--version', $version, '--icon', $appIcon, '--platform', $arch
    ) -Purpose "Build the $arch .msi"

    $setupOut = Join-Path $outRoot "setup-$rid"
    if (Test-Path -LiteralPath $setupOut) { Remove-Item -LiteralPath $setupOut -Recurse -Force }
    Invoke-DotNet -Arguments @(
        'publish', $setupProject, '--configuration', 'Release', '--runtime', $rid, '--self-contained', 'true',
        '-p:PublishSingleFile=true', '-p:PublishTrimmed=true', '-p:EnableCompressionInSingleFile=true',
        '-p:DebugType=none', '-p:ContinuousIntegrationBuild=true', '--output', $setupOut, '--nologo'
    ) -Purpose "Publish the $arch setup program"
    $setup = Join-Path $releaseRoot "GraphPilot-$version-$arch-Setup.exe"
    Invoke-DotNet -Arguments @(
        'run', '--project', $msiBuilder, '--configuration', 'Release', '--',
        'bundle', '--setup', (Join-Path $setupOut 'GraphPilot-Setup.exe'), '--msi', $msi, '--output', $setup
    ) -Purpose "Build the $arch Setup.exe"

    foreach ($installer in @($setup, $msi)) {
        $checksums += "$((Get-FileHash -LiteralPath $installer -Algorithm SHA256).Hash.ToLowerInvariant())  $(Split-Path -Leaf $installer)"
    }
}

# CycloneDX SBOM of the app's NuGet packages, from the local tool manifest (dotnet-tools.json): no global install.
# It lists build-time packages too (marked as such in DEPENDENCIES.md); the self-contained .NET runtime is not a NuGet
# package, so it is not listed here.
Invoke-DotNet -Arguments @('tool', 'restore') -Purpose 'Restore local tools'
$sbomName = "GraphPilot-$version.sbom.cdx.json"
Invoke-DotNet -Arguments @(
    'dotnet-CycloneDX', $project, '--output', $releaseRoot, '--filename', $sbomName, '--output-format', 'Json',
    '--set-name', 'GraphPilot', '--set-version', $version, '--set-type', 'Application'
) -Purpose 'Generate SBOM'
$sbom = Join-Path $releaseRoot $sbomName
if (-not (Test-Path -LiteralPath $sbom)) { throw "The SBOM was not written to $sbom." }
$checksums += "$((Get-FileHash -LiteralPath $sbom -Algorithm SHA256).Hash.ToLowerInvariant())  $sbomName"

$sumFile = Join-Path $releaseRoot 'SHA256SUMS.txt'
Set-Content -LiteralPath $sumFile -Value $checksums -Encoding ascii
Write-Host "`nVersion $version, source commit: $commit" -ForegroundColor Cyan
Get-Content -LiteralPath $sumFile
Write-Host "`nArtifacts are UNSIGNED local builds in $releaseRoot. Install with the Setup.exe or .msi, or run GraphPilot.exe from an unzipped portable folder. This script does not upload or publish anything." -ForegroundColor Yellow
