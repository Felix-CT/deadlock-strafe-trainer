<#
.SYNOPSIS
    Builds the solution in Release and runs the unit tests. Used as the merge gate for feature branches.

.DESCRIPTION
    Exits with a non-zero code if the build (warnings are errors) or any test fails.
    Run from the repository root:  .\build.ps1
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
Set-Location -Path $PSScriptRoot

dotnet build DeadlockStrafeTrainer.slnx -c $Configuration
if ($LASTEXITCODE -ne 0) { Write-Error "Build failed."; exit $LASTEXITCODE }

dotnet test DeadlockStrafeTrainer.slnx -c $Configuration --no-build
if ($LASTEXITCODE -ne 0) { Write-Error "Tests failed."; exit $LASTEXITCODE }

Write-Host "Build and tests passed." -ForegroundColor Green
