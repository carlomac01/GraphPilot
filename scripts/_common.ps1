# Copyright (c) 2026 Carlo Cunanan.
# SPDX-License-Identifier: Apache-2.0

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Development-time privacy: opt out of .NET CLI and Microsoft.Testing.Platform telemetry for these scripts.
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:TESTINGPLATFORM_TELEMETRY_OPTOUT = '1'

function Get-RepositoryRoot {
    return (Split-Path -Parent $PSScriptRoot)
}

function Get-RepositorySolution {
    param([string]$SolutionPath)

    $root = Get-RepositoryRoot
    if ($SolutionPath) {
        $candidate = if ([System.IO.Path]::IsPathRooted($SolutionPath)) { $SolutionPath } else { Join-Path $root $SolutionPath }
        if (-not (Test-Path -LiteralPath $candidate -PathType Leaf)) {
            throw "Solution not found: $candidate"
        }
        return (Resolve-Path -LiteralPath $candidate).Path
    }

    $solutions = @(Get-ChildItem -LiteralPath $root -File | Where-Object { $_.Extension -in @('.sln', '.slnx') })
    if ($solutions.Count -eq 0) {
        throw "No .sln or .slnx file found in '$root'. Bootstrap the .NET solution first, then rerun this script."
    }
    if ($solutions.Count -gt 1) {
        $names = ($solutions | ForEach-Object { $_.Name }) -join ', '
        throw "Multiple solution files found ($names). Pass -SolutionPath with the solution to use."
    }
    return $solutions[0].FullName
}

function Invoke-DotNet {
    param(
        [Parameter(Mandatory = $true)][string[]]$Arguments,
        [Parameter(Mandatory = $true)][string]$Purpose
    )

    Write-Host "`n==> $Purpose" -ForegroundColor Cyan
    Write-Host ("dotnet " + ($Arguments -join ' ')) -ForegroundColor DarkGray
    & dotnet @Arguments
    $exitCode = $LASTEXITCODE
    if ($exitCode -ne 0) {
        throw "dotnet command failed with exit code $exitCode ($Purpose)."
    }
}
