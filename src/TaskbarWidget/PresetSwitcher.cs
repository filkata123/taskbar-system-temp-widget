using Microsoft.Win32;
using static TaskbarWidget.Native;

namespace TaskbarWidget;

internal enum SwitchPath { Unavailable, Window, Agent }

/// <summary>
/// Applies a Preset through PredatorSense (spec 4.2, ADR 0001). The Widget never sends fan commands:
/// either PredatorSense's own window switches as if clicked (0x8009), or the Widget writes
/// CurrentFanMode and prompts PSAdminAgent to re-apply it with a fake resume.
/// </summary>
internal sealed class PresetSwitcher(bool elevated)
{
    const uint UICMD_MOBILE_SET_FAN = 0x8009;
    const uint WM_POWERBROADCAST = 0x0218;
    const int PBT_APMRESUMEAUTOMATIC = 0x12;
    static readonly TimeSpan WindowWait = TimeSpan.FromSeconds(3);

    readonly object _gate = new();

    /// <summary>Which way a switch would go, given what was found. Pure, for tests.</summary>
    public static SwitchPath ChoosePath(bool windowVerified, bool agentVerified, bool elevated) =>
        windowVerified ? SwitchPath.Window
        : agentVerified && elevated ? SwitchPath.Agent // writing CurrentFanMode needs admin
        : SwitchPath.Unavailable;

    /// <summary>Whether switching is possible right now, and if not, why.</summary>
    public (SwitchPath Path, string Detail) Check()
    {
        var window = PredatorSense.FindUiWindow();
        var agent = PredatorSense.FindAgentWindow();
        var path = ChoosePath(window.Window != IntPtr.Zero, agent.Window != IntPtr.Zero, elevated);
        string detail = path switch
        {
            SwitchPath.Window => "through the PredatorSense window",
            SwitchPath.Agent => "through PSAdminAgent",
            _ => $"{window.Problem}; {(elevated ? agent.Problem : "not running as admin")}",
        };
        return (path, detail);
    }

    /// <summary>Applies the Preset. Runs on a worker thread; returns false if it couldn't be sent at all.</summary>
    public bool Switch(Preset target, PresetSource presets)
    {
        lock (_gate)
        {
            var window = PredatorSense.FindUiWindow();
            if (window.Window != IntPtr.Zero)
            {
                PostMessageW(window.Window, UICMD_MOBILE_SET_FAN, (IntPtr)(int)target, IntPtr.Zero);
                if (WaitFor(target, presets, WindowWait)) { Log.Info($"Switched to {target} through the PredatorSense window"); return true; }
                Log.Info($"PredatorSense window didn't record {target} within {WindowWait.TotalSeconds:0} s; falling back to PSAdminAgent");
            }

            if (!elevated) { Log.Info($"Can't switch to {target}: not running as admin"); return false; }
            var agent = PredatorSense.FindAgentWindow();
            if (agent.Window == IntPtr.Zero) { Log.Info($"Can't switch to {target}: {agent.Problem}"); return false; }

            using (var key = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)
                       .OpenSubKey(PresetSource.KeyPath, writable: true))
            {
                if (key is null) { Log.Info($"Can't switch to {target}: registry key missing"); return false; }
                key.SetValue(PresetSource.ValueName, (int)target, RegistryValueKind.DWord);
            }
            PostMessageW(agent.Window, WM_POWERBROADCAST, (IntPtr)PBT_APMRESUMEAUTOMATIC, IntPtr.Zero);
            Log.Info($"Switched to {target} through PSAdminAgent");
            return true;
        }
    }

    static bool WaitFor(Preset target, PresetSource presets, TimeSpan timeout)
    {
        var until = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < until)
        {
            if (presets.Read() == target) return true;
            Thread.Sleep(200);
        }
        return false;
    }
}
