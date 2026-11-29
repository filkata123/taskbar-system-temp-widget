# Spec: Taskbar temperature Widget

Status: final, 2026-11-29. Assembled from the wayfinder map and its closed tickets (kept in a private planning repo). Vocabulary follows `GLOSSARY.md`. Decisions are recorded in their tickets and in `docs/adr/`; this document gathers them so the Widget can be built without re-reading the map.

## 1. Goal

A small, always-visible Widget on the LG monitor's taskbar showing three live Readouts (CPU, GPU, System) and the Active Preset, so PredatorSense no longer has to stay open on the second screen during games. Left-clicking it cycles the Preset through PredatorSense.

For one PC only: Acer Predator Orion 3000 PO3-640 (BIOS R01-B0), i5-12400F, RTX 3070, Windows 11 Home build 26300, PredatorSense desktop `AcerIncorporated.PredatorSenseDTV30` 3.0.3062. Everything hard-wired to this PC is listed in `docs/portability.md`.

**Out of scope:** in-game overlays, the Windows Widgets board, fan curves or editing Custom, any direct fan control, fan RPMs, other hardware, settings UI, a phone app.

## 2. What the user sees

### 2.1 Where

- Only on the taskbar of the **LG UltraGear** (today `\\.\DISPLAY3`, monitor PnP ID `GSM5BB2`), found by **monitor identity, never by index**. Hard-wired; no setting. Never on the Samsung TV or the primary taskbar.
- Right-aligned next to the clock: the strip's right edge sits **8 px (scaled) left of a 110 px (scaled) clock reserve** measured from the taskbar's right edge.
- Vertically centred in the taskbar.
- When the LG is off, unplugged or has no taskbar, the strip is gone; it reappears by itself when the taskbar returns.

### 2.2 Layout

Two lines, two columns:

```
CPU 53°   GPU 63°
SYS 39°   Gaming
```

- **Labels** (`CPU`, `GPU`, `SYS`): Segoe UI 11 px (scaled), regular, text colour at alpha 165 ("dim").
- **Values:** Segoe UI 12 px (scaled), bold. Whole degrees followed by `°`. GPU is rounded to the nearest degree.
- **Active Preset:** the word `Auto`, `Gaming` or `Custom`, Segoe UI 11 px regular, full text colour, under the GPU column. No dot or other marker.
- **Alignment:** within each column the labels share one width, so the CPU and SYS values start at the same x.
- **Fixed width:** each column is sized for its widest possible content (`88°`, the longest Preset name), never the current values, so the strip never moves or resizes.
- Line gap and column gap as in the prototype (`prototype/taskbar-strip-look`, variant D, on the branch of that name): column gap 13.5 px (scaled).

### 2.3 Colours

- **Text colour:** white on a dark taskbar (this PC); near-black (20, 20, 20) if the system uses the light theme.
- **Temperature warning,** applied to all three values: **blue (90, 165, 255) from 65 °C, red (255, 107, 107) from 80 °C**, otherwise the text colour. Blue and red because the user is colourblind; no amber, no green.
- Colour is used only for temperatures.

### 2.4 States

| Situation | What the strip shows |
|---|---|
| A temperature read fails | `--` in the normal text colour, no `°`, same position. Back to the number on the next good read. |
| Switching unavailable (see 4.4) | The Preset word is drawn **dim** (like the labels), still showing the Active Preset from the registry. No explanation anywhere. |
| An Override (Preset changed in PredatorSense) | The new Preset at the next refresh. No flash or notification. |
| A click is pending (see 3.1) | The Preset the user has clicked to, immediately. |

## 3. Interaction

### 3.1 Left-click: cycle the Preset

- Each left-click advances the **displayed** Preset: Auto → Gaming → Custom → Auto (PredatorSense's order).
- The Widget **applies** the displayed Preset once **1 second** has passed with no further left-click. Two quick clicks from Gaming apply only Auto.
- **An Override wins:** if `CurrentFanMode` changes from outside during that 1 s, the pending switch is cancelled and the strip shows the Override.
- If the switch doesn't register, the strip returns to the registry's Active Preset at the next refresh.
- While switching is unavailable, left-click does nothing.
- Clicking the Preset that is already active does nothing.

### 3.2 Right-click: quit

A one-item menu, **"Quit Widget"**. It exits immediately, without confirmation, until the next logon (or until the logon task is run by hand). Available in every state.

### 3.3 No keyboard shortcut

None for now. Revisit if clicking the LG while WoW is in exclusive fullscreen proves annoying (the click minimises the game; borderless doesn't).

## 4. Behaviour

### 4.1 Refresh

Every **2 seconds**, on a worker thread:

| Readout | Source | Notes |
|---|---|---|
| CPU | `root\wmi` `AcerGamingFunction.GetGamingSysInfo(0x0101)` | Needs admin. Status = `out & 0xFF` (0 = OK); °C = `(out >> 8) & 0xFFFF`. Ignore the higher bits. |
| System | `GetGamingSysInfo(0x0301)` | Same decode. |
| GPU | NVML, GPU temperature of the RTX 3070 | Rounded for display. Matched PredatorSense within rounding in testing. |
| Active Preset | `HKLM\SOFTWARE\OEM\PredatorSense\FanControl\CurrentFanMode` | 0 Auto, 1 Gaming, 2 Custom. Readable without admin. Any other value is shown as `--` and makes switching unavailable. |

**Firmware safety:** only `GetGamingSysInfo`, only inputs `0x0101` and `0x0301`, one call at a time, never any `Set*` method. A non-zero status counts as a failed read. Measured cost about 15 ms per call; tested safe alongside PredatorSense and WoW down to a 1 s interval.

### 4.2 Switching a Preset (ADR 0001)

The Widget never sends fan commands itself; PredatorSense applies every Preset.

1. **If the PredatorSense window is open** (verified, see 4.3): `PostMessage(hwnd, 0x8009, mode, 0)`. PredatorSense switches exactly as if clicked: it writes `CurrentFanMode`, applies all four fans and updates its display. If `CurrentFanMode` hasn't changed to the target within **3 s**, fall back to step 2.
2. **Otherwise:** write `CurrentFanMode` (DWORD) and post `WM_POWERBROADCAST` (0x0218) with `PBT_APMRESUMEAUTOMATIC` (0x12) to PSAdminAgent's hidden window. PSAdminAgent re-applies the Preset, GPU fan included, within about 10 s.

### 4.3 Finding and verifying PredatorSense

- **PredatorSense window:** a top-level window titled exactly `"PredatorSense "` (trailing space) whose class starts with `HwndWrapper[PredatorSense.exe;` and whose process image is `...\WindowsApps\AcerIncorporated.PredatorSenseDTV30_<version>_x64__48frkmn4z8aw4\Win32\PredatorSense.exe`. Any other window with that title is ignored.
- **PSAdminAgent window:** class `PSADMINAGENT`, owned by the `PSAdminAgent` process. `FindWindow` doesn't find it; enumerate the process's thread windows (`EnumThreadWindows`). Verify the process image is PredatorSense's (`C:\Program Files\Acer\PredatorSense Service\PSAdminAgent.exe`).
- **Version lock:** switching is allowed only on the verified PredatorSense version, **3.0.3062** (taken from the package folder name of the PredatorSense window's process and the file version of `PSAdminAgent.exe`). On any other version, switching is unavailable until the user re-runs `probe/probe-switching.ps1` and `probe/probe-ui-switch.ps1` and the verified version constant is bumped. Readouts keep working.

### 4.4 When switching is unavailable

Switching is unavailable when neither path can be used: PSAdminAgent's window isn't found or fails verification **and** no verified PredatorSense window is open; or the installed PredatorSense isn't the verified version (4.3); or `CurrentFanMode` is missing or out of range. Readouts keep working regardless.

### 4.5 Robustness

- **Strip technique:** a layered (`WS_EX_LAYERED | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`) window turned into `WS_CHILD | WS_CLIPSIBLINGS` and `SetParent`ed to the LG's `Shell_SecondaryTrayWnd`; painted with `UpdateLayeredWindow` (per-pixel alpha). Retry `SetParent` and verify the parent with `GetAncestor` (it fails transiently with error 87).
- **Controller:** a hidden **top-level** window (not message-only) owns the timers and receives `TaskbarCreated`. Each tick it checks that the parent taskbar still exists, is still the LG's, and is still the strip's parent; otherwise it rebuilds.
- **Never block the taskbar:** the strip is a child of Explorer's window, so its thread only paints and handles input. Sensor reads, registry access and switching run on a worker thread. No exception may escape a window procedure.
- **DPI:** the process is PerMonitorV2-aware (manifest). Re-read the taskbar's DPI on every layout.
- **Sleep and resume:** the strip continues or rebuilds; PredatorSense re-applies the Preset on resume by itself.
- **Explorer restart:** rebuild on `TaskbarCreated` or when the parent disappears.
- **Vertical taskbar:** not used on this PC; if the LG's taskbar is taller than wide, hide the strip.
- **Single instance:** a named mutex; a second copy exits silently.
- **Logging:** a small rolling log in `C:\ProgramData\taskbar-system-temp-widget\` recording start, stop, rebuilds, failed reads (rate-limited), switch attempts and their outcome, and verification failures.

## 5. Program and install (ADR 0002)

- **C# on .NET 10**, raw Win32 via P/Invoke for the strip (no WinForms/WPF windows; System.Drawing for painting is fine), `System.Management` for WMI, NVML via P/Invoke.
- Published as a **self-contained single-file exe** (not Native AOT).
- **One process running as administrator.** The manifest is `asInvoker`: elevation comes from the logon task. Started by hand without admin, it still runs, with the firmware Readouts shown as `--` and registry-path switching unavailable.
- **Installed to `C:\Program Files\taskbar-system-temp-widget\`** by an install script that asks for elevation. The script also creates or updates the logon task. An **uninstall script** (also elevated) removes the logon task, the program folder and `C:\ProgramData	askbar-system-temp-widget\`.
- **Started by a Task Scheduler task** at the user's logon, run with highest privileges, so there's no UAC prompt. It waits for nothing.
- The task must never point at the repo or any user-writable folder.

## 6. Acceptance checks (on this PC)

1. After logon, the strip appears on the LG's taskbar next to the clock, with no UAC prompt, and nowhere else.
2. CPU, GPU and System match PredatorSense's Home page within 1 °C, idle and with WoW running.
3. A value at or above 65 °C turns blue, at or above 80 °C red.
4. Left-click cycles Auto → Gaming → Custom with PredatorSense closed and with it open; fans follow within about 10 s, and an open PredatorSense window shows the new Preset.
5. Two quick clicks apply only the final Preset.
6. Clicking a Preset in PredatorSense shows on the strip within 2 s.
7. With PredatorSense's processes not running, the Preset word is dim and left-click does nothing.
8. Restarting Explorer, sleeping and waking, and turning the LG off and on all bring the strip back by itself.
9. With WoW fullscreen on the primary monitor, the strip stays visible and WoW shows no extra stutter.
10. Right-click → "Quit Widget" exits; the next logon starts it again.

## 7. Proposed implementation tickets

Thin end-to-end slices, in order:

1. **Strip on the LG's taskbar:** elevated single-instance app, controller window, strip with static text in the final layout, rebuild on Explorer restart and LG loss, DPI, logging.
2. **Live Readouts:** worker-thread refresh every 2 s, firmware and NVML reads, `--` on failure, warning colours.
3. **Active Preset:** registry read each refresh, Override display.
4. **Preset switching:** left-click cycling with the 1 s debounce and Override cancel, the two switching paths with the 3 s fallback, verification, dimmed unavailable state.
5. **Quit:** right-click menu.
6. **Install:** publish, install and uninstall scripts, logon task.
7. **Acceptance run:** the user works through section 6 on this PC.

Pure logic (sensor decode, temperature colour, cycling and debounce state, the switching-path decision) are covered by automated unit tests; the Win32, firmware and PredatorSense parts are checked by the user's acceptance run (section 6).

## 8. Decided while assembling this spec

- **PredatorSense version lock:** switching works only on the verified version 3.0.3062 (4.3).
- **Uninstall script** alongside the install script (5).
- **Testing:** unit tests for pure logic, manual acceptance run for the rest (7).
