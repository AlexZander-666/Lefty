# Framework-dependent Windows x64 package. Uses the same tests and rollback as the full package.
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot\package.ps1" -Lite
