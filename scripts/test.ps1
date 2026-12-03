# Copyright (c) 2026 Carlo Cunanan.
# SPDX-License-Identifier: Apache-2.0

[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    [string]$SolutionPath,
    [switch]$NoBuild
)

. (Join-Path $PSScriptRoot '_common.ps1')
$root = Get-RepositoryRoot
$solution = Get-RepositorySolution -SolutionPath $SolutionPath
Set-Location -LiteralPath $root
$argsList = @('test', '--solution', $solution, '--configuration', $Configuration)
if ($NoBuild) { $argsList += '--no-build' }
Invoke-DotNet -Arguments $argsList -Purpose "Run $Configuration tests"
