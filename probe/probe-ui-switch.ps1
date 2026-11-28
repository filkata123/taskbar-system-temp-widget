<#
  Probe for the ticket "Does posting 0x8009 to an open PredatorSense window switch its Preset like a click?"

  It posts UICMD_MOBILE_SET_FAN (0x8009, wParam 0 Auto / 1 Gaming / 2 Custom) to the open PredatorSense
  window - the same message PredatorSense's phone companion sends - and watches the registry value
  HKLM\SOFTWARE\OEM\PredatorSense\FanControl\CurrentFanMode. It makes no firmware, NVIDIA or registry
  writes of its own. It visits all three Presets in three window states, then restores the original one.

  Run it from a NORMAL (not elevated) PowerShell, with PredatorSense open:
    powershell -ExecutionPolicy Bypass -File .\probe-ui-switch.ps1
#>
param(
    [string]$LogPath = (Join-Path $PSScriptRoot "probe-ui-switch.$((Get-Date).ToString('HHmmss')).log.txt")
)
$ErrorActionPreference = 'Stop'

Add-Type -Namespace Probe -Name Ui -MemberDefinition @'
public delegate bool EnumProc(System.IntPtr h, System.IntPtr l);
[DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, System.IntPtr l);
[DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(System.IntPtr h, System.Text.StringBuilder s, int n);
[DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int InternalGetWindowText(System.IntPtr h, System.Text.StringBuilder s, int n);
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(System.IntPtr h, out uint pid);
[DllImport("user32.dll", SetLastError=true)] public static extern bool PostMessage(System.IntPtr h, uint msg, System.IntPtr w, System.IntPtr l);
'@

$UICMD_MOBILE_SET_FAN = 0x8009
$key = 'HKLM:\SOFTWARE\OEM\PredatorSense\FanControl'
$names = @{ 0 = 'Auto'; 1 = 'Gaming'; 2 = 'Custom' }
$expect = @{
    0 = 'Auto: fans drop to quiet levels (about 1000 RPM front/back)'
    1 = 'Gaming: fans ramp to max (about 3500 RPM front/back, about 1770 CPU, about 2400 GPU)'
    2 = 'Custom: your saved percentages (CPU 100%, Front 60%, Back 60%, GPU 100%)'
}

function Log([string]$m) { $line = "$((Get-Date).ToString('HH:mm:ss'))  $m"; Write-Host $line; Add-Content -Path $LogPath -Value $line }
function Get-Mode { [int](Get-ItemProperty $key).CurrentFanMode }
function Ask([string]$q) { $a = Read-Host "$q [y/n]"; Log "Q: $q -> $a"; $a -match '^(y|yes)$' }

# Accept only the main PredatorSense window: exact title (trailing space), WPF class prefix,
# and an owning process inside the PredatorSense desktop package.
function Find-PsWindow {
    $script:found = @()
    $cb = [Probe.Ui+EnumProc]{ param($h, $l)
        $t = New-Object Text.StringBuilder 256; [void][Probe.Ui]::InternalGetWindowText($h, $t, 256)
        if ($t.ToString() -ceq 'PredatorSense ') {
            $c = New-Object Text.StringBuilder 256; [void][Probe.Ui]::GetClassName($h, $c, 256)
            [uint32]$procId = 0; [void][Probe.Ui]::GetWindowThreadProcessId($h, [ref]$procId)
            $script:found += [pscustomobject]@{ Hwnd = $h; Class = $c.ToString(); ProcessId = $procId }
        }
        $true }
    [void][Probe.Ui]::EnumWindows($cb, [IntPtr]::Zero)
    foreach ($w in $script:found) {
        $path = (Get-Process -Id $w.ProcessId -ErrorAction SilentlyContinue).Path
        if ($w.Class.StartsWith('HwndWrapper[PredatorSense.exe;') -and
            $path -like '*\WindowsApps\AcerIncorporated.PredatorSenseDTV30_*\Win32\PredatorSense.exe') {
            Log "PredatorSense window $($w.Hwnd) class $($w.Class) pid $($w.ProcessId) path $path"
            return $w.Hwnd
        }
        Log "Skipped a window titled 'PredatorSense ' (class $($w.Class), path $path)"
    }
    [IntPtr]::Zero
}

function Post-Preset([int]$mode) {
    $h = Find-PsWindow
    if ($h -eq [IntPtr]::Zero) { throw 'PredatorSense window not found. Open PredatorSense and run again.' }
    $before = Get-Mode
    $ok = [Probe.Ui]::PostMessage($h, $UICMD_MOBILE_SET_FAN, [IntPtr]$mode, [IntPtr]::Zero)
    if (-not $ok) { throw "PostMessage failed, Win32 error $([Runtime.InteropServices.Marshal]::GetLastWin32Error())" }
    Log "Posted 0x8009 wParam $mode ($($names[$mode])). Registry before: $($names[$before])"
    $seen = $false
    for ($i = 0; $i -lt 20; $i++) { if ((Get-Mode) -eq $mode) { $seen = $true; break }; Start-Sleep -Milliseconds 250 }
    Log ("Registry CurrentFanMode is now {0} (changed to target: {1})" -f $names[(Get-Mode)], $seen)
    $seen
}

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
$original = Get-Mode
Log "Elevated: $isAdmin. Original Preset: $($names[$original]) ($original)"
if ((Find-PsWindow) -eq [IntPtr]::Zero) { Log 'PredatorSense window not found. Open PredatorSense and run again.'; exit 1 }

$others = @(0, 1, 2 | Where-Object { $_ -ne $original })
$steps = @(
    @{ Mode = $others[0]; Setup = "Show PredatorSense's Fan Control page and leave the window in front."; State = 'FanControl' },
    @{ Mode = $others[1]; Setup = "Switch PredatorSense to its Home page and leave the window in front."; State = 'Home' },
    @{ Mode = $original;  Setup = "MINIMISE the PredatorSense window now (keep it running)."; State = 'Minimised' }
)

Write-Host ''
Write-Host 'Do NOT click any Preset in PredatorSense during this test.'
$results = [ordered]@{}
try {
    foreach ($s in $steps) {
        Write-Host ''
        [void](Read-Host "$($s.Setup) Then press Enter")
        $name = "$($s.State)->$($names[$s.Mode])"
        $results["$name Registry"] = Post-Preset $s.Mode
        Write-Host "Expect within about 10 s -> $($expect[$s.Mode])"
        $results["$name Fans"] = Ask "Did the fan RPMs change to $($names[$s.Mode]) levels?"
        if ($s.State -eq 'Minimised') { Write-Host 'Now restore the PredatorSense window.' }
        $results["$name Display"] = Ask "Does PredatorSense now show $($names[$s.Mode]) as selected (Home and Fan Control pages)?"
    }
}
finally {
    Write-Host ''
    if ((Get-Mode) -ne $original) {
        Log "Restoring original Preset $($names[$original])"
        try { [void](Post-Preset $original) } catch { Log "Restore failed: $_" }
    }
    if ((Get-Mode) -ne $original) { Log "Registry still not $($names[$original]). Click '$($names[$original])' in PredatorSense (or another Preset first, then '$($names[$original])')." }
    $results.GetEnumerator() | ForEach-Object { Log ("RESULT {0} = {1}" -f $_.Key, $_.Value) }
    Log "Log: $LogPath"
}
