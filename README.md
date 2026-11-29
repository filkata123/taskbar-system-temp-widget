# taskbar-system-temp-widget

A small strip on a Windows 11 taskbar that shows live **CPU, GPU and System temperatures** and the active **PredatorSense fan Preset**, for an Acer Predator Orion 3000 (PO3-640). Click it to switch Presets. It replaces keeping PredatorSense open on a second screen while gaming.

```
CPU 53°   GPU 63°
SYS 39°   Gaming
```

> **Built for one PC.** The firmware inputs, the PredatorSense version, the monitor the strip lives on and more are hard-wired to the machine it was made for. It will not work on other hardware as-is. [`docs/portability.md`](docs/portability.md) lists everything that would need to change.

## What it does

- **Where:** on the secondary taskbar of one specific monitor (found by its PnP ID, see `src/TaskbarWidget/LgMonitor.cs`), just left of the clock. When that monitor is off, the strip goes away and comes back by itself.
- **Temperatures,** refreshed every 2 s:
  - CPU and System from Acer's firmware (`root\wmi AcerGamingFunction.GetGamingSysInfo`, read-only)
  - GPU from NVIDIA's NVML
  - Values turn **blue from 65 °C** and **red from 80 °C**. A failed read shows `--`.
- **Preset:** the active PredatorSense fan mode (Auto, Gaming or Custom), read from the registry.
- **Left-click** cycles Auto → Gaming → Custom. The switch applies after 1 s without further clicks. The Widget never talks to the fans itself: it asks PredatorSense to switch (see [ADR 0001](docs/adr/0001-switch-presets-through-predatorsense.md)). If switching isn't possible, the Preset is dimmed.
- **Right-click** → *Quit Widget*.
- Survives Explorer restarts, sleep and wake, and the monitor being switched off and on.

## Requirements

- Windows 11, with a horizontal taskbar at the bottom and taskbars shown on all displays
- Acer Predator Orion 3000 PO3-640 with PredatorSense desktop 3.0.3062.0 (switching is locked to this version)
- An NVIDIA GPU
- [.NET 10 SDK](https://dotnet.microsoft.com/download) to build
- Admin rights. The firmware reads need them; the installer sets the Widget up to start elevated at logon without a UAC prompt.

## Install

From the repo:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\install.ps1
```

This publishes a self-contained exe, then asks for admin rights to:

- copy it to `C:\Program Files\taskbar-system-temp-widget\`
- register a logon task, `taskbar-system-temp-widget`, that starts it with highest privileges
- start it

Rerun the same command to update. The task only ever runs the Program Files copy, so nothing a normal account can write to gets admin rights ([ADR 0002](docs/adr/0002-install-to-program-files-start-from-logon-task.md)).

To remove everything (task, program folder and log):

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\uninstall.ps1
```

## Build and test

```powershell
dotnet build TaskbarWidget.slnx
dotnet test TaskbarWidget.slnx
```

For a development run, start `src\TaskbarWidget\bin\Debug\net10.0-windows\TaskbarWidget.exe`; add `--run-seconds N` to make it exit by itself. Without admin rights, CPU and System show `--`, and switching only works while the PredatorSense window is open. Only one copy runs at a time.

State changes are logged to `C:\ProgramData\taskbar-system-temp-widget\widget.log` (rolls over at 1 MB, keeping one old file).

## Repo layout

| Path | What's there |
| --- | --- |
| `src/TaskbarWidget/` | The Widget: C# / .NET 10, plain Win32, no UI framework |
| `tests/TaskbarWidget.Tests/` | xUnit tests for layout, temperature decoding and the switching logic |
| `scripts/` | Install and uninstall |
| `docs/spec.md` | The full spec |
| `docs/adr/` | Architecture decisions |
| `probe/` | The PowerShell scripts that proved each approach before it was built, with their logs |
| `GLOSSARY.md` | The project's vocabulary (Readout, Preset, Override, …) |

## Safety

- The firmware is only ever called with the two read inputs verified on this PC, one call at a time. No `Set*` method is ever called: guessed inputs have hung other Orion models.
- The Widget never writes fan settings. Presets change only through PredatorSense's own window, or its admin agent re-applying the saved Preset.
- No kernel driver is loaded.

## Disclaimer

Not affiliated with or endorsed by Acer. PredatorSense, Predator and Orion are Acer's trademarks. Use at your own risk.

## Licence

[MIT](LICENSE).
