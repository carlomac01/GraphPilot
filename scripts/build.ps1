# Copyright (c) 2026 Carlo Cunanan.
# SPDX-License-Identifier: Apache-2.0

[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    [string]$SolutionPath
)

. (Join-Path $PSScriptRoot '_common.ps1')
$root = Get-RepositoryRoot
$solution = Get-RepositorySolution -SolutionPath $SolutionPath
Set-Location -LiteralPath $root
Invoke-DotNet -Arguments @('build', $solution, '--configuration', $Configuration) -Purpose "Build $Configuration"
