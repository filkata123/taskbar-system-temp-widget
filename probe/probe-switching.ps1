<#
  Probe for the ticket "Can a program switch Presets safely while PredatorSense runs?"

  How it switches (no firmware or NVIDIA calls from this script):
    1. Write HKLM\SOFTWARE\OEM\PredatorSense\FanControl\CurrentFanMode (0 Auto, 1 Gaming, 2 Custom)
    2. Make PredatorSense's own PSAdminAgent re-apply that Preset:
         -Method Resume  (A1, default): post WM_POWERBROADCAST / PBT_APMRESUMEAUTOMATIC to its hidden PSADMINAGENT window
         -Method Restart (A2): stop PSAdminAgent, then start the 'PredatorSense' logon task so a fresh agent applies it at startup

  The script is interactive. Keep PredatorSense open on Fan Control and answer each prompt.
  At the end it always restores the Preset that was active at the start.

  Run from an elevated PowerShell:
    powershell -ExecutionPolicy Bypass -File .\probe-switching.ps1               # tries A1
    powershell -ExecutionPolicy Bypass -File .\probe-switching.ps1 -Method Restart   # tries A2
#>
param(
    [ValidateSet('Resume', 'Restart')][string]$Method = 'Resume',
    [string]$LogPath = (Join-Path $PSScriptRoot "probe-switching.$((Get-Date).ToString('HHmmss')).log.txt")
)
$ErrorActionPreference = 'Stop'

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { Write-Error 'Run this from an elevated (Administrator) PowerShell.'; exit 1 }

Add-Type -Namespace Probe -Name Win -MemberDefinition @'
public delegate bool EnumProc(System.IntPtr h, System.IntPtr l);
[DllImport("user32.dll")] public static extern bool EnumThreadWindows(uint tid, EnumProc cb, System.IntPtr l);
[DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(System.IntPtr h, System.Text.StringBuilder s, int n);
[DllImport("user32.dll", SetLastError=true)] public static extern bool PostMessage(System.IntPtr h, uint msg, System.IntPtr w, System.IntPtr l);
'@

$key = 'HKLM:\SOFTWARE\OEM\PredatorSense\FanControl'
$names = @{ 0 = 'Auto'; 1 = 'Gaming'; 2 = 'Custom' }
$expect = @{
    0 = 'Auto: fans drop to quiet levels (about 1000 RPM front/back)'
    1 = 'Gaming: fans ramp to max (about 3500 RPM front/back, about 1770 CPU, about 2400 GPU)'
    2 = 'Custom: your saved percentages (CPU 100%, Front 60%, Back 60%, GPU 100%)'
}

function Log([string]$m) { $line = "$((Get-Date).ToString('HH:mm:ss'))  $m"; Write-Host $line; Add-Content -Path $LogPath -Value $line }
function Get-Mode { [int](Get-ItemProperty $key).CurrentFanMode }

function Find-AgentWindow {
    $p = Get-Process PSAdminAgent -ErrorAction SilentlyContinue
    if (-not $p) { return [IntPtr]::Zero }
    $script:hit = [IntPtr]::Zero
    foreach ($t in $p.Threads) {
        $cb = [Probe.Win+EnumProc]{ param($h, $l)
            $c = New-Object Text.StringBuilder 256; [Probe.Win]::GetClassName($h, $c, 256) | Out-Null
            if ($c.ToString() -eq 'PSADMINAGENT') { $script:hit = $h; return $false }; $true }
        [Probe.Win]::EnumThreadWindows([uint32]$t.Id, $cb, [IntPtr]::Zero) | Out-Null
        if ($script:hit -ne [IntPtr]::Zero) { break }
    }
    $script:hit
}

function Invoke-Reapply {
    if ($Method -eq 'Resume') {
        $h = Find-AgentWindow
        if ($h -eq [IntPtr]::Zero) { throw 'PSAdminAgent window (class PSADMINAGENT) not found.' }
        $ok = [Probe.Win]::PostMessage($h, 0x0218, [IntPtr]0x12, [IntPtr]::Zero)  # WM_POWERBROADCAST, PBT_APMRESUMEAUTOMATIC
        if (-not $ok) { throw "PostMessage failed, Win32 error $([Runtime.InteropServices.Marshal]::GetLastWin32Error())" }
        Log "Posted fake resume to PSAdminAgent window $h"
    } else {
        Stop-Process -Name PSAdminAgent -Force
        Log 'Stopped PSAdminAgent; starting the PredatorSense logon task'
        Start-ScheduledTask -TaskName 'PredatorSense'
        for ($i = 0; $i -lt 20 -and -not (Get-Process PSAdminAgent -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 500 }
        if (Get-Process PSAdminAgent -ErrorAction SilentlyContinue) { Log 'PSAdminAgent is running again' }
        else { Log 'WARNING: PSAdminAgent did not come back within 10 s. Signing out and back in restarts it.' }
    }
}

function Switch-To([int]$mode) {
    Set-ItemProperty -Path $key -Name CurrentFanMode -Value $mode -Type DWord
    Log "Registry CurrentFanMode := $mode ($($names[$mode]))"
    Invoke-Reapply
}

function Ask([string]$q) { $a = Read-Host "$q [y/n]"; Log "Q: $q -> $a"; $a -match '^(y|yes)$' }

$original = Get-Mode
Log "Method: $Method. Original Preset: $($names[$original]) ($original)"
Write-Host ''
Write-Host 'Open PredatorSense > Fan Control and watch the RPMs. Do NOT click any Preset unless asked.'
[void](Read-Host 'Press Enter to start')

$results = @{}
try {
    # 1. Visit each other Preset, then the original one, so all three get applied.
    $order = @(0, 1, 2 | Where-Object { $_ -ne $original }) + $original
    foreach ($m in $order) {
        Switch-To $m
        Write-Host "Expect within about 10 s -> $($expect[$m])"
        $results[$names[$m]] = Ask "Did the fan RPMs change to $($names[$m]) levels?"
    }

    # 2. Override: PredatorSense takes back control, and the Widget must see it.
    Write-Host ''
    $target = @(0, 1, 2 | Where-Object { $_ -ne (Get-Mode) })[0]
    Write-Host "Override test: in PredatorSense, click '$($names[$target])' now. (If it already looks selected, click another Preset first, then '$($names[$target])'.)"
    $seen = $false
    for ($i = 0; $i -lt 120; $i++) {
        if ((Get-Mode) -eq $target) { $seen = $true; break }
        Start-Sleep -Milliseconds 500
    }
    Log ("Override detected in registry: {0} (now {1})" -f $seen, $names[(Get-Mode)])
    $results['OverrideSeen'] = $seen
    $results['OverrideApplied'] = Ask "Did PredatorSense's click actually change the fans to $($names[$target])?"
}
finally {
    Write-Host ''
    Log "Restoring original Preset $($names[$original])"
    try { Switch-To $original; $results['Restored'] = Ask "Are the fans back to $($names[$original])?" }
    catch { Log "Restore failed: $_. Click '$($names[$original])' in PredatorSense (or another Preset first, then '$($names[$original])')." }
    Write-Host ''
    $results.GetEnumerator() | Sort-Object Name | ForEach-Object { Log ("RESULT {0} = {1}" -f $_.Name, $_.Value) }
    Log "Log: $LogPath"
}
