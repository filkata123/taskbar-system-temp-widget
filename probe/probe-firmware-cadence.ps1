<#
  Probe for the ticket "Do the Widget's firmware reads disturb PredatorSense or the PC?"

  For each refresh interval (default 5 s, then 2 s, then 1 s) it reads, like the Widget would:
    CPU temp     AcerGamingFunction.GetGamingSysInfo(0x0101)
    System temp  AcerGamingFunction.GetGamingSysInfo(0x0301)
  and times every call. Between stages it asks you what you saw.

  SAFETY: same rules as probe-readouts.ps1. Only GetGamingSysInfo, only the two inputs above,
  one call at a time, never a Set* method. It stops at the first non-zero status or error.

  Before running: open PredatorSense on Home, start World of Warcraft, and turn on WoW's
  frame-rate display (Ctrl+R) so you can watch for stutter.

  Run from an elevated PowerShell:
    powershell -ExecutionPolicy Bypass -File .\probe-firmware-cadence.ps1
    powershell -ExecutionPolicy Bypass -File .\probe-firmware-cadence.ps1 -StageSeconds 60 -Intervals 5,2,1
#>
param(
    [double[]]$Intervals = @(5, 2, 1),
    [int]$StageSeconds = 120,
    [string]$LogPath = (Join-Path $PSScriptRoot "probe-firmware-cadence.$((Get-Date).ToString('HHmmss')).log.csv")
)
$ErrorActionPreference = 'Stop'

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { Write-Error 'Run this from an elevated (Administrator) PowerShell.'; exit 1 }
if ($Intervals | Where-Object { $_ -lt 0.5 }) { Write-Error 'Intervals below 0.5 s are not allowed.'; exit 1 }

$instances = @(Get-CimInstance -Namespace root\wmi -ClassName AcerGamingFunction)
if ($instances.Count -ne 1) { Write-Error "Expected 1 AcerGamingFunction instance, found $($instances.Count). Stopping."; exit 1 }
$acer = $instances[0]

$rows = New-Object System.Collections.Generic.List[object]
$answers = New-Object System.Collections.Generic.List[string]
$sw = New-Object System.Diagnostics.Stopwatch

function Read-Timed([uint32]$code, [string]$stage) {
    $sw.Restart()
    $r = Invoke-CimMethod -InputObject $acer -MethodName GetGamingSysInfo -Arguments @{ input = $code }
    $sw.Stop()
    $out = [uint64]$r.output
    $row = [pscustomobject]@{
        Stage   = $stage
        Time    = (Get-Date).ToString('HH:mm:ss.fff')
        Input   = ('0x{0:X4}' -f $code)
        Ms      = [math]::Round($sw.Elapsed.TotalMilliseconds, 2)
        Status  = [int]($out -band 0xFF)
        Celsius = [int](($out -shr 8) -band 0xFFFF)
    }
    $rows.Add($row)
    if ($row.Status -ne 0) { throw ('GetGamingSysInfo({0}) returned status {1} (raw 0x{2:X16}). Stopping.' -f $row.Input, $row.Status, $out) }
    $row
}

function Ask([string]$q) { $a = Read-Host "$q [y/n]"; $answers.Add("$q -> $a"); $a }

function Summary([string]$stage) {
    $s = @($rows | Where-Object Stage -eq $stage)
    if (-not $s) { return }
    $ms = @($s.Ms | Sort-Object)
    $p = { param($q) $ms[[math]::Min($ms.Count - 1, [int][math]::Floor($q * $ms.Count))] }
    'SUMMARY {0,-6} calls {1,4}  failures {2}  median {3,7} ms  p95 {4,7} ms  max {5,7} ms' -f `
        $stage, $s.Count, @($s | Where-Object Status -ne 0).Count, (& $p 0.5), (& $p 0.95), $ms[-1]
}

Write-Host 'Have PredatorSense open on Home and WoW running with Ctrl+R frame rate visible.'
[void](Read-Host 'Press Enter to start')

$summaries = @()
try {
    # Baseline: watch WoW's frame rate for 30 s with no probe reads at all.
    Write-Host ''
    Write-Host 'Baseline: 30 s with NO reads. Note your usual frame rate and any stutter.'
    Start-Sleep -Seconds 30

    foreach ($iv in $Intervals) {
        $stage = "${iv}s"
        Write-Host ''
        Write-Host "Stage ${stage}: reading CPU + System every $iv s for $StageSeconds s. Watch WoW and PredatorSense."
        $end = (Get-Date).AddSeconds($StageSeconds)
        while ((Get-Date) -lt $end) {
            $tick = Get-Date
            $c = Read-Timed 0x0101 $stage
            $y = Read-Timed 0x0301 $stage
            '{0}  CPU {1,3}C ({2,6} ms)  SYS {3,3}C ({4,6} ms)' -f $c.Time, $c.Celsius, $c.Ms, $y.Celsius, $y.Ms | Write-Host
            $rows | Export-Csv -NoTypeInformation -Path $LogPath
            $wait = $iv - ((Get-Date) - $tick).TotalSeconds
            if ($wait -gt 0) { Start-Sleep -Milliseconds ([int]($wait * 1000)) }
        }
        $summaries += Summary $stage
        Write-Host $summaries[-1]
        [void](Ask "[$stage] Did WoW stutter or drop frames more than in the baseline?")
        [void](Ask "[$stage] Did PredatorSense's Readouts freeze, glitch or show errors?")
    }
}
finally {
    $rows | Export-Csv -NoTypeInformation -Path $LogPath
    $summaryPath = [IO.Path]::ChangeExtension($LogPath, '.summary.txt')
    ($summaries + '' + $answers) | Set-Content -Path $summaryPath -Encoding UTF8
    Write-Host ''
    $summaries | Write-Host
    Write-Host "Log: $LogPath"
    Write-Host "Summary: $summaryPath"
}
