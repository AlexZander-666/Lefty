[CmdletBinding()]
param([Parameter(Mandatory)][string]$Exe,[switch]$Foreground)
$ErrorActionPreference='Stop'
$exePath=(Resolve-Path -LiteralPath $Exe).Path
$reports=New-Item -ItemType Directory -Force (Join-Path $PSScriptRoot '../artifacts/native')
$prefix=Join-Path $reports.FullName "perf-$(Get-Date -Format yyyyMMdd-HHmmss-fff)"
$mode=if ($Foreground) {'--measure-session'} else {'--idle-test'}
$options=@{FilePath=$exePath;ArgumentList=$mode;RedirectStandardOutput="$prefix.txt";PassThru=$true;WindowStyle='Hidden'}
$process=Start-Process @options
function Get-LeftyCounter {
    $process.Refresh()
    if ($process.HasExited) { throw "Early exit $($process.ExitCode)" }
    $modules=$process.Modules.ModuleName
    [ordered]@{
        cpuMs=$process.TotalProcessorTime.TotalMilliseconds
        workingSet=$process.WorkingSet64
        privateBytes=$process.PrivateMemorySize64
        peakWorkingSet=$process.PeakWorkingSet64
        handles=$process.HandleCount
        threads=$process.Threads.Count
        translationLoaded=$modules -contains 'LeftyTranslation.dll'
        onnxLoaded=$modules -contains 'onnxruntime.dll'
    }
}
Start-Sleep -Seconds 4
$timer=[Diagnostics.Stopwatch]::StartNew()
$before=Get-LeftyCounter
Start-Sleep -Seconds 60
$after=Get-LeftyCounter
$timer.Stop()
$elapsed=$timer.Elapsed.TotalMilliseconds
if (!$process.WaitForExit(15000)) { throw 'Measurement did not shut down' }
$childCount=@(Get-CimInstance Win32_Process -Filter "ParentProcessId = $($process.Id)").Count
$report=[ordered]@{
    mode=$mode
    binary=(Get-FileHash -LiteralPath $exePath).Hash
    processor=(Get-CimInstance Win32_Processor | Select-Object -First 1).Name
    os=[Environment]::OSVersion.VersionString
    logicalCores=[Environment]::ProcessorCount
    before=$before;after=$after
    elapsedMs=$elapsed;cpuOneCorePercent=100*($after.cpuMs-$before.cpuMs)/$elapsed
    survivingChildren=$childCount
    exit=$process.ExitCode
    checkpoints=Get-Content -LiteralPath "$prefix.txt" -Raw
}
$report|ConvertTo-Json|Set-Content -LiteralPath "$prefix.json" -Encoding utf8
$report|ConvertTo-Json
if ($process.ExitCode) {throw 'Session check failed'}
