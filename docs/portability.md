# What would change to make the Widget available to others

The Widget is built for one PC (see the map's standing preferences: "Just this PC; no portability"). This is the running list of everything we've hard-wired to that PC, or to its owner, so that publishing it later starts from a checklist rather than an audit. Add to it whenever a decision assumes this PC.

Nothing here is planned work. It is out of scope for the current map.

## Hardware and firmware

- **Firmware read inputs.** CPU = `GetGamingSysInfo(0x0101)`, System = `0x0301`, and the `AcerGamingFunction` method layout, are proven only on the PO3-640 with BIOS R01-B0. Other Orion models, and every Predator/Nitro laptop, use different layouts. Guessing inputs is dangerous: blind probing hung or crashed a PO5-650. Each supported model needs its own verified inputs.
- **"System" temperature** is Acer's own sensor. Non-Acer PCs have no equivalent; the Readout would need a different source or be dropped.
- **GPU temperature** comes from NVML, so NVIDIA only. AMD would need ADL, and integrated graphics may have no usable sensor.
- **Admin rights** are needed for the firmware reads. This user accepts running elevated at logon; others may not.

## PredatorSense

- **Version-specific internals** of PredatorSense desktop (`AcerIncorporated.PredatorSenseDTV30` 3.0.3062):
  - the registry key `HKLM\SOFTWARE\OEM\PredatorSense\FanControl` and the `CurrentFanMode` values (0 Auto, 1 Gaming, 2 Custom);
  - PSAdminAgent's hidden window class `PSADMINAGENT` and its re-apply on fake resume;
  - the UI's `0x8009` message, window title `"PredatorSense "` and class prefix;
  - the package path used to verify the window's process.
  Each needs re-verifying per PredatorSense version (the Widget locks switching to 3.0.3062), and the laptop (Microsoft Store) variant is likely different throughout.
- **The set of Presets** (Auto, Gaming, Custom) is this model's. Other models offer different modes.
- **No PredatorSense at all:** the Widget then has no way to switch Presets (ADR 0001 rules out direct fan writes) and could only show Readouts.

## Display

- **Which taskbar.** The strip goes on the LG UltraGear's taskbar (`DISPLAY3`, monitor ID `GSM5BB2`), chosen by monitor identity. Others would need a setting, plus a fallback when that monitor is missing (single-monitor PCs only have the primary taskbar `Shell_TrayWnd`, which has a tray and a different layout).
- **Taskbar shape:** horizontal at the bottom, auto-hide off, 100% scaling, dark theme. Vertical taskbars, auto-hide, other scaling and a light theme all need handling or testing.
- **Clock clearance** of about 110 px was measured on this PC's secondary taskbars.
- **Colours:** temperature warnings are blue from 65 °C and red from 80 °C, chosen for a colourblind user. Others may want different colours or limits.
- **Units and language:** °C and English labels only. PredatorSense itself has a °C/°F setting (`AdvanceSettings\Degree`).
- **Windows build:** proven on Windows 11 Home build 26300 only.

## Publishing

- **The research notes** describe PredatorSense internals obtained by inspecting Acer's binaries. They were moved, with the planning issues, to a private repo when this one went public.
- **Distribution:** an installer, code signing (an unsigned elevated app at logon triggers warnings), a licence, and update handling.
- **Anti-cheat:** this user runs no kernel anti-cheat. The Widget loads no driver, but others' anti-cheat may still dislike an elevated process reading firmware; worth checking before recommending it to gamers.
