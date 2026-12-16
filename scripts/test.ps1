param([switch]$CaptureFixture, [switch]$Snapshots)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\dotnet.ps1"

Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$oldRoot = $env:DOTNET_ROOT_X64
try {
    $dotnet = Find-LuobiDotnet
    & "$PSScriptRoot/prepare-translation.ps1"
    $env:DOTNET_ROOT_X64 = Split-Path -Parent $dotnet
    foreach ($name in 'Screen', 'Thought', 'Delivery') {
        Invoke-LuobiDotnet $dotnet "$name tests" @(
            'run', '--project', "tests/$name/$name.Tests.csproj", '-c', 'Release'
        )
    }
    Invoke-LuobiDotnet $dotnet 'Lefty desktop build' @(
        'build', 'src/Luobi/Luobi.csproj', '--nologo', '-warnaserror', '-c', 'Release'
    )
    Write-Host '==> Lefty integration self-test'
    $options = @('--self-test')
    if ($CaptureFixture) { $options += '--capture-fixture' }
    if ($Snapshots) { $options += '--snapshots' }
    & '.\src\Luobi\bin\Release\net8.0-windows10.0.19041.0\Lefty.exe' @options | Write-Output
    if ($LASTEXITCODE -ne 0) { throw "Lefty integration self-test failed (exit $LASTEXITCODE)." }
    Write-Host 'All four Release checks passed.'
}
finally {
    $env:DOTNET_ROOT_X64 = $oldRoot
    Pop-Location
}
