# Copyright (c) 2026 Carlo Cunanan.
# SPDX-License-Identifier: Apache-2.0

[CmdletBinding()]
param(
    [string]$SolutionPath,
    [switch]$SkipTests,
    [switch]$CheckFormat
)

. (Join-Path $PSScriptRoot '_common.ps1')
$root = Get-RepositoryRoot
$solution = Get-RepositorySolution -SolutionPath $SolutionPath
Set-Location -LiteralPath $root

Write-Host "Local verification for: $solution" -ForegroundColor Green
Invoke-DotNet -Arguments @('restore', $solution) -Purpose 'Restore dependencies'
Invoke-DotNet -Arguments @('build', $solution, '--configuration', 'Debug', '--no-restore') -Purpose 'Debug build'

if (-not $SkipTests) {
    Invoke-DotNet -Arguments @('test', '--solution', $solution, '--configuration', 'Debug', '--no-build') -Purpose 'Debug tests'
} else {
    Write-Warning 'Tests were skipped by request.'
}

if ($CheckFormat) {
    Invoke-DotNet -Arguments @('format', $solution, '--verify-no-changes', '--no-restore') -Purpose 'Verify formatting'
}

Invoke-DotNet -Arguments @('build', $solution, '--configuration', 'Release', '--no-restore') -Purpose 'Release build'
Write-Host "`nLOCAL VERIFICATION COMPLETED SUCCESSFULLY." -ForegroundColor Green
Write-Host 'This script does not launch the UI, perform manual acceptance, publish artifacts or access GitHub.'
