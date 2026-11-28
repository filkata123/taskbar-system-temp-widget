# Switch Presets through PredatorSense, not with direct fan commands

The Widget switches a Preset by writing `HKLM\SOFTWARE\OEM\PredatorSense\FanControl\CurrentFanMode` (0 Auto, 1 Gaming, 2 Custom) and then posting a fake resume (`WM_POWERBROADCAST`, `PBT_APMRESUMEAUTOMATIC`) to PredatorSense's PSAdminAgent window (class `PSADMINAGENT`, found by enumerating the agent's thread windows). PSAdminAgent then applies all four fans itself. When the PredatorSense window is open, the Widget posts `0x8009` (`UICMD_MOBILE_SET_FAN`, wParam = mode) to it instead: PredatorSense's UI then switches exactly as if clicked, writing the registry, applying the fans and updating its display (proven 2026-11-28, `probe/probe-ui-switch.ps1`).

The Widget never sends `SetGamingSysConfig` fan writes or NvAPI fan calls of its own, even though the exact sequence PredatorSense uses is known. We chose this because:

- **PredatorSense stays the fallback authority.** It does every fan write, so the fans are always in a state PredatorSense itself produced, and an Override in PredatorSense always wins.
- **No undocumented NVIDIA call.** The GPU fan is set by `NvAPI_GPU_ClientFanCoolersSetControl`, which is undocumented; PredatorSense already calls it, so the Widget doesn't have to.
- **One source of truth.** The registry value that switches the Preset is the same one the Widget reads the Active Preset from, and the same one PredatorSense writes on an Override.

## Considered options

- **Ask PSSvc over its named pipe.** Rejected: the pipe refuses non-Acer callers (`IsAllowClient`).
- **Restart PSAdminAgent** through the `PredatorSense` logon task so it re-applies at startup. Works in principle but is heavier and wasn't needed.
- **Direct writes** (`SetGamingSysConfig` plus NvAPI). Last resort only, if a PredatorSense update breaks the fake resume.

## Consequences

- Depends on PredatorSense internals (window class, message handling, registry layout). A PredatorSense update may break switching; the Widget must then fall back to showing temperatures only rather than switch to direct writes on its own.
- The Widget needs two switch paths: `0x8009` when the PredatorSense window is open, registry plus fake resume when it isn't.

Proven on this PC on 2026-11-28 (`probe/probe-switching.ps1`, log `probe/probe-switching.190057.log.txt`).
