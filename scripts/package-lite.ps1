# Framework-dependent Windows x64 package without offline translation.
param([switch]$SideBySide, [switch]$CaptureFixture, [string]$BundleFolder)

$ErrorActionPreference = 'Stop'
& "$PSScriptRoot\package.ps1" -Lite @PSBoundParameters
