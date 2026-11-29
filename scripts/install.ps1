<#
  Installs (or updates) the Widget, per ADR 0002:
    1. Publishes a self-contained single-file exe (as you, not elevated).
    2. Asks for admin rights, then:
       - stops a running Widget,
       - copies the exe to C:\Program Files\taskbar-system-temp-widget\ (only admins can change it),
       - creates or updates the logon task "taskbar-system-temp-widget": at your logon, highest privileges,
         so the Widget starts as admin without a UAC prompt,
       - starts it.

  The task must never point at the repo or any folder your normal account can write to:
  anything that could replace the exe would get admin rights at your next logon.

  Run from the repo:
    powershell -ExecutionPolicy Bypass -File .\scripts\install.ps1
#>
param(
    [string]$PublishedExe,   # internal: set by the elevated second phase
    [string]$ForUser         # internal: the account whose logon starts the Widget
)
$ErrorActionPreference = 'Stop'

$TaskName   = 'taskbar-system-temp-widget'
$InstallDir = Join-Path $env:ProgramFiles 'taskbar-system-temp-widget'
$Exe        = Join-Path $InstallDir 'TaskbarWidget.exe'
$repo       = Split-Path $PSScriptRoot -Parent

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $PublishedExe) {
    # Phase 1, as the normal user: publish into the repo, so build output isn't owned by admin.
    $out = Join-Path $repo 'publish'
    Write-Host 'Publishing...'
    & dotnet publish (Join-Path $repo 'src\TaskbarWidget') -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o $out -nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }
    $PublishedExe = Join-Path $out 'TaskbarWidget.exe'
    $ForUser = [Security.Principal.WindowsIdentity]::GetCurrent().Name

    if (-not $isAdmin) {
        Write-Host 'Asking for admin rights to install...'
        $p = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList @(
            '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"",
            '-PublishedExe', "`"$PublishedExe`"", '-ForUser', "`"$ForUser`"")
        if ($p.ExitCode -ne 0) { throw "Install failed (exit code $($p.ExitCode)); see the elevated window's output." }
        Write-Host "Installed to $InstallDir and started."
        return
    }
}

# Phase 2, elevated.
if (-not $isAdmin) { throw 'The install phase must run as administrator.' }
try {
    if (Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue) { Stop-ScheduledTask -TaskName $TaskName }
    Get-Process TaskbarWidget -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 500

    New-Item -ItemType Directory -Force $InstallDir | Out-Null
    Copy-Item -LiteralPath $PublishedExe -Destination $Exe -Force

    $action    = New-ScheduledTaskAction -Execute $Exe -WorkingDirectory $InstallDir
    $trigger   = New-ScheduledTaskTrigger -AtLogOn -User $ForUser
    $principal = New-ScheduledTaskPrincipal -UserId $ForUser -LogonType Interactive -RunLevel Highest
    # No time limit (the default stops tasks after 3 days), keep running on battery, never a second copy.
    $settings  = New-ScheduledTaskSettingsSet -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries `
                    -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew -StartWhenAvailable
    Register-ScheduledTask -TaskName $TaskName -TaskPath '\' -Action $action -Trigger $trigger -Principal $principal `
        -Settings $settings -Description 'Taskbar temperature Widget. Runs the copy in Program Files only (ADR 0002).' -Force | Out-Null

    Start-ScheduledTask -TaskName $TaskName
    Write-Host "Installed $Exe, registered logon task '$TaskName' for $ForUser, and started it."
}
catch {
    Write-Host "Install failed: $_" -ForegroundColor Red
    Read-Host 'Press Enter to close'
    exit 1
}

