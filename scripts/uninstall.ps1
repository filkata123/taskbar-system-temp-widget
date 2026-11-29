<#
  Removes the Widget completely: stops it, deletes the logon task, the program folder
  (C:\Program Files\taskbar-system-temp-widget\) and the log folder
  (C:\ProgramData\taskbar-system-temp-widget\). Asks for admin rights.

  Run from the repo:
    powershell -ExecutionPolicy Bypass -File .\scripts\uninstall.ps1
#>
$ErrorActionPreference = 'Stop'

$TaskName   = 'taskbar-system-temp-widget'
$InstallDir = Join-Path $env:ProgramFiles 'taskbar-system-temp-widget'
$LogDir     = Join-Path $env:ProgramData 'taskbar-system-temp-widget'

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    $p = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"")
    if ($p.ExitCode -ne 0) { throw "Uninstall failed (exit code $($p.ExitCode))." }
    Write-Host 'Uninstalled.'
    return
}

try {
    if (Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue) {
        Stop-ScheduledTask -TaskName $TaskName
        Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false
        Write-Host "Removed logon task '$TaskName'."
    }
    Get-Process TaskbarWidget -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 500
    foreach ($dir in $InstallDir, $LogDir) {
        if (Test-Path -LiteralPath $dir) { Remove-Item -LiteralPath $dir -Recurse -Force; Write-Host "Removed $dir." }
    }
}
catch {
    Write-Host "Uninstall failed: $_" -ForegroundColor Red
    Read-Host 'Press Enter to close'
    exit 1
}
