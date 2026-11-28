<#
  Read-only probe for the ticket "Can a program read Readouts matching PredatorSense on this PC?"

  It reads, every few seconds:
    CPU temp     AcerGamingFunction.GetGamingSysInfo(0x0101)   (firmware, needs admin)
    System temp  AcerGamingFunction.GetGamingSysInfo(0x0301)   (firmware, needs admin)
    GPU temp     nvidia-smi (NVML)
    Preset       HKLM\SOFTWARE\OEM\PredatorSense\FanControl\CurrentFanMode

  SAFETY: it only calls GetGamingSysInfo, and only with the two inputs above,
  one call at a time. It never calls a Set* method. It stops at the first
  non-zero status or error.

  Run from an elevated PowerShell:
    powershell -ExecutionPolicy Bypass -File .\probe-readouts.ps1 -Samples 30 -IntervalSeconds 2
#>
param(
    [int]$Samples = 30,
    [int]$IntervalSeconds = 2,
    [string]$LogPath = (Join-Path $PSScriptRoot 'probe-readouts.log.csv')
)

$ErrorActionPreference = 'Stop'

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { Write-Error 'Run this from an elevated (Administrator) PowerShell.'; exit 1 }

$presetNames = @{ 0 = 'Auto'; 1 = 'Gaming'; 2 = 'Custom' }

$instances = @(Get-CimInstance -Namespace root\wmi -ClassName AcerGamingFunction)
if ($instances.Count -ne 1) { Write-Error "Expected 1 AcerGamingFunction instance, found $($instances.Count). Stopping."; exit 1 }
$acer = $instances[0]
Write-Host "AcerGamingFunction instance: $($acer.InstanceName)"

function Read-AcerSensor([uint32]$code) {
    $r = Invoke-CimMethod -InputObject $acer -MethodName GetGamingSysInfo -Arguments @{ input = $code }
    $out = [uint64]$r.output
    $status = $out -band 0xFF
    if ($status -ne 0) { throw ('GetGamingSysInfo(0x{0:X4}) returned status {1} (raw 0x{2:X16}). Stopping.' -f $code, $status, $out) }
    [pscustomobject]@{ Celsius = [int](($out -shr 8) -band 0xFFFF); Raw = ('0x{0:X16}' -f $out) }
}

function Read-GpuTemp {
    $t = (& nvidia-smi --query-gpu=temperature.gpu --format=csv,noheader,nounits).Trim()
    [double]::Parse($t, [Globalization.CultureInfo]::InvariantCulture)
}

function Read-Preset {
    $mode = (Get-ItemProperty 'HKLM:\SOFTWARE\OEM\PredatorSense\FanControl').CurrentFanMode
    if ($presetNames.ContainsKey([int]$mode)) { $presetNames[[int]$mode] } else { "unknown($mode)" }
}

Write-Host ''
Write-Host 'Keep PredatorSense Home visible and compare each row with it. Ctrl+C stops.'
Write-Host ''
$rows = @()
for ($i = 1; $i -le $Samples; $i++) {
    $cpu = Read-AcerSensor 0x0101
    $sys = Read-AcerSensor 0x0301
    $gpu = Read-GpuTemp
    $row = [pscustomobject]@{
        Time = (Get-Date).ToString('HH:mm:ss')
        CPU = $cpu.Celsius
        GPU = $gpu
        System = $sys.Celsius
        Preset = Read-Preset
        CpuRaw = $cpu.Raw
        SysRaw = $sys.Raw
    }
    $rows += $row
    '{0}  CPU {1,3}C  GPU {2,5}C  SYS {3,3}C  Preset {4,-7} (raw cpu {5} sys {6})' -f $row.Time, $row.CPU, $row.GPU, $row.System, $row.Preset, $row.CpuRaw, $row.SysRaw | Write-Host
    $rows | Export-Csv -NoTypeInformation -Path $LogPath
    if ($i -lt $Samples) { Start-Sleep -Seconds $IntervalSeconds }
}
Write-Host ''
Write-Host "Done. Log: $LogPath"
