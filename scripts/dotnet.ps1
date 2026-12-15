# Shared by test.ps1 and package.ps1. Prefer the user-local .NET 8 SDK.
function Find-LuobiDotnet {
    $candidates = @(
        Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'
        Get-Command dotnet.exe -CommandType Application -All -ErrorAction SilentlyContinue |
            Select-Object -ExpandProperty Source
    )
    $fallback = $null
    foreach ($exe in ($candidates | Select-Object -Unique)) {
        if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { continue }
        $sdks = & $exe --list-sdks
        if ($LASTEXITCODE -ne 0) { continue }
        if ($sdks -match '^8\.') { return $exe }
        if (!$fallback -and ($sdks -match '^(9|[1-9][0-9]+)\.')) { $fallback = $exe }
    }
    if ($fallback) { return $fallback }
    throw 'Install the .NET 8 SDK under %USERPROFILE%\.dotnet or add its dotnet.exe to PATH.'
}

function Invoke-LuobiDotnet([string]$Exe, [string]$Step, [string[]]$Arguments) {
    Write-Host "==> $Step"
    & $Exe @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Step failed (exit $LASTEXITCODE)." }
}
