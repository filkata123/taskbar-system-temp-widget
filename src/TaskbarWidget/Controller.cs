using System.Runtime.InteropServices;
using static TaskbarWidget.Native;

namespace TaskbarWidget;

/// <summary>
/// Owns the hidden top-level controller window (it must be top-level, not message-only, to receive
/// TaskbarCreated), the timers, and the strip. Each tick it finds the LG's taskbar and rebuilds the
/// strip if the taskbar went away, changed, or the strip lost its parent (spec 4.5).
/// </summary>
internal sealed class Controller
{
    const string WindowClass = "TaskbarSystemTempWidget";
    static readonly IntPtr LayoutTimer = 1, QuitTimer = 2, SwitchTimer = 3;
    const uint LayoutIntervalMs = 1000, SwitchTimerMs = 100;
    const uint WM_READINGS = WM_APP + 1, WM_SWITCH_FAILED = WM_APP + 2;

    readonly WndProc _wndProc; // kept alive for the native side
    IntPtr _hwnd;
    uint _taskbarCreated;
    Strip? _strip;
    StripView _view = StripView.Unknown;
    string _status = "";
    readonly object _readingsGate = new();
    Readings? _latest;

    // Switching (spec 3.1, 4.2): the registry's Active Preset, whether switching is possible, and the click state.
    readonly PresetCycler _cycler = new();
    readonly PresetSwitcher _switcher;
    readonly PresetSource _presets = new();
    Preset? _active;
    bool _switchingAvailable;

    public Controller(bool elevated)
    {
        _wndProc = WindowProcedure;
        _switcher = new PresetSwitcher(elevated);
    }

    public int Run(TimeSpan? runFor)
    {
        var wc = new WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = _wndProc,
            hInstance = GetModuleHandleW(null),
            lpszClassName = WindowClass,
        };
        if (RegisterClassExW(ref wc) == 0) { Log.Info($"RegisterClassEx failed, error {Marshal.GetLastWin32Error()}"); return 1; }

        _hwnd = CreateWindowExW(WS_EX_TOOLWINDOW, WindowClass, "TaskbarSystemTempWidget", WS_POPUP, 0, 0, 0, 0,
            IntPtr.Zero, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
        if (_hwnd == IntPtr.Zero) { Log.Info($"Controller window failed, error {Marshal.GetLastWin32Error()}"); return 1; }

        _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
        SetTimer(_hwnd, LayoutTimer, LayoutIntervalMs, IntPtr.Zero);
        if (runFor is TimeSpan t) SetTimer(_hwnd, QuitTimer, (uint)t.TotalMilliseconds, IntPtr.Zero);
        Tick();

        using var refresher = new Refresher(Publish, _switcher);
        refresher.Start();

        while (GetMessageW(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            TranslateMessage(ref msg);
            DispatchMessageW(ref msg);
        }
        _strip?.Dispose();
        return 0;
    }

    IntPtr WindowProcedure(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (hwnd == _hwnd)
            {
                if (msg == WM_TIMER && wParam == LayoutTimer) { Tick(); return IntPtr.Zero; }
                if (msg == WM_TIMER && wParam == QuitTimer) { PostQuitMessage(0); return IntPtr.Zero; }
                if (msg == WM_READINGS) { ApplyReadings(); return IntPtr.Zero; }
                if (msg == WM_TIMER && wParam == SwitchTimer) { SwitchTick(); return IntPtr.Zero; }
                if (msg == WM_SWITCH_FAILED) { _cycler.Failed(); Render(); return IntPtr.Zero; }
                if (msg == _taskbarCreated && _taskbarCreated != 0) { Log.Info("TaskbarCreated: rebuilding"); DropStrip(); Tick(); return IntPtr.Zero; }
                if (msg == WM_DISPLAYCHANGE) Tick();
            }
            else if (msg == WM_MOUSEACTIVATE)
            {
                return MA_NOACTIVATE; // clicking the strip must not take focus from the user's window
            }
            else if (msg == WM_LBUTTONUP)
            {
                OnLeftClick();
                return IntPtr.Zero;
            }
            else if (msg == WM_RBUTTONUP)
            {
                ShowMenu();
                return IntPtr.Zero;
            }
        }
        catch (Exception e)
        {
            // Nothing may escape a window procedure: the strip is a child of Explorer's taskbar.
            Log.Info($"Error in window procedure: {e}");
        }
        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    /// <summary>Called on the refresher thread: hand the readings to the UI thread.</summary>
    void Publish(Readings readings)
    {
        lock (_readingsGate) _latest = readings;
        PostMessageW(_hwnd, WM_READINGS, IntPtr.Zero, IntPtr.Zero);
    }

    void ApplyReadings()
    {
        Readings? r;
        lock (_readingsGate) { r = _latest; _latest = null; }
        if (r is not Readings readings) return;
        if (readings.ActivePreset != _active) Log.Info($"Active Preset: {StripView.FormatPreset(readings.ActivePreset)}");
        _active = readings.ActivePreset;
        _switchingAvailable = readings.SwitchingAvailable;
        if (_cycler.Observe(DateTime.UtcNow, _active)) Log.Info("Override during the click wait: pending switch cancelled");
        _view = _view with { CpuCelsius = readings.CpuCelsius, GpuCelsius = readings.GpuCelsius, SystemCelsius = readings.SystemCelsius };
        Render();
    }

    void OnLeftClick()
    {
        _cycler.Click(DateTime.UtcNow, _active, _switchingAvailable);
        if (_cycler.IsBusy) SetTimer(_hwnd, SwitchTimer, SwitchTimerMs, IntPtr.Zero);
        Render();
    }

    /// <summary>Right-click (spec 3.2): a one-item menu, "Quit Widget", available in every state.</summary>
    void ShowMenu()
    {
        const int QuitCommand = 1;
        IntPtr menu = CreatePopupMenu();
        try
        {
            AppendMenuW(menu, MF_STRING, (UIntPtr)QuitCommand, "Quit Widget");
            GetCursorPos(out var at);
            // The menu's owner must be in the foreground, or the menu won't close when clicking elsewhere
            // (TrackPopupMenu docs); the WM_NULL afterwards is the documented companion to that.
            SetForegroundWindow(_hwnd);
            int command = TrackPopupMenu(menu, TPM_RETURNCMD | TPM_NONOTIFY | TPM_RIGHTBUTTON | TPM_BOTTOMALIGN,
                at.x, at.y, 0, _hwnd, IntPtr.Zero);
            PostMessageW(_hwnd, WM_NULL, IntPtr.Zero, IntPtr.Zero);
            if (command == QuitCommand)
            {
                Log.Info("Quit Widget chosen from the menu");
                PostQuitMessage(0);
            }
        }
        finally { DestroyMenu(menu); }
    }

    void SwitchTick()
    {
        var now = DateTime.UtcNow;
        // Read the registry directly for a quick confirmation, and keep it as the Active Preset: once the
        // cycler confirms, the strip falls back to _active, which must not still hold the pre-switch value.
        var active = _presets.Read();
        if (active != _active) Log.Info($"Active Preset: {StripView.FormatPreset(active)}");
        _active = active;
        _cycler.Observe(now, active);
        if (_cycler.Due(now) is Preset target)
        {
            Log.Info($"Applying {target}");
            Task.Run(() =>
            {
                bool sent;
                try { sent = _switcher.Switch(target, _presets); }
                catch (Exception e) { Log.Info($"Switch to {target} failed: {e.Message}"); sent = false; }
                if (!sent) PostMessageW(_hwnd, WM_SWITCH_FAILED, IntPtr.Zero, IntPtr.Zero);
            });
        }
        if (!_cycler.IsBusy) KillTimer(_hwnd, SwitchTimer);
        Render();
    }

    void Render()
    {
        _view = _view with { ActivePreset = _cycler.Displayed(_active), PresetDimmed = !_switchingAvailable };
        _strip?.Update(_view);
    }

    void Tick()
    {
        // Keep the taskbar we're attached to while it still exists and is still on the LG; only search
        // otherwise. A search can miss it: while Start is open on the LG and the mouse is over the taskbar,
        // Windows moves the taskbar into a z-order band that EnumWindows doesn't list.
        IntPtr lgTaskbar = _strip is not null && IsWindow(_strip.Taskbar) && IsOnLg(_strip.Taskbar)
            ? _strip.Taskbar
            : FindLgTaskbar();
        if (lgTaskbar == IntPtr.Zero)
        {
            DropStrip();
            SetStatus($"waiting for the LG's taskbar; secondary taskbars seen: {DescribeSecondaryTaskbars()}");
            return;
        }
        if (_strip is null || _strip.Taskbar != lgTaskbar || !_strip.IsAttached)
        {
            DropStrip();
            _strip = Strip.TryCreate(lgTaskbar, WindowClass);
            if (_strip is null) { SetStatus("attaching to the LG's taskbar failed; retrying"); return; }
        }
        _strip.Update(_view);
        SetStatus($"strip on the LG's taskbar {lgTaskbar}");
    }

    void DropStrip()
    {
        _strip?.Dispose();
        _strip = null;
    }

    void SetStatus(string status)
    {
        if (status == _status) return;
        _status = status;
        Log.Info(status);
    }

    static IntPtr FindLgTaskbar()
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            if (ClassName(hwnd) == "Shell_SecondaryTrayWnd" && IsOnLg(hwnd)) { found = hwnd; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>Diagnostics for the log: every secondary taskbar, its monitor and that monitor's device IDs.</summary>
    static string DescribeSecondaryTaskbars()
    {
        var parts = new List<string>();
        EnumWindows((hwnd, _) =>
        {
            if (ClassName(hwnd) != "Shell_SecondaryTrayWnd") return true;
            IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONULL);
            var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            bool gotInfo = monitor != IntPtr.Zero && GetMonitorInfoW(monitor, ref info);
            var ids = new List<string>();
            for (uint i = 0; gotInfo && i < 8; i++)
            {
                var device = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
                if (!EnumDisplayDevicesW(info.szDevice, i, ref device, 0)) break;
                ids.Add($"{device.DeviceID} flags {device.StateFlags}");
            }
            parts.Add($"{hwnd} visible {IsWindowVisible(hwnd)} monitor {(monitor == IntPtr.Zero ? "none" : info.szDevice)} ids [{string.Join(", ", ids)}]");
            return true;
        }, IntPtr.Zero);
        return parts.Count == 0 ? "none" : string.Join("; ", parts);
    }

    static bool IsOnLg(IntPtr hwnd)
    {
        IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONULL);
        if (monitor == IntPtr.Zero) return false;
        var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
        if (!GetMonitorInfoW(monitor, ref info)) return false;
        for (uint i = 0; ; i++)
        {
            var device = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            if (!EnumDisplayDevicesW(info.szDevice, i, ref device, 0)) return false;
            if (LgMonitor.Matches(device.DeviceID)) return true;
        }
    }
}
