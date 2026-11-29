namespace TaskbarWidget;

/// <summary>
/// The worker thread (spec 4.1, 4.5): every 2 seconds it reads the Readouts and hands them to the
/// controller. All sensor access happens here, never on the strip's thread, and firmware calls are
/// therefore one at a time. Failures become null ("--") and are logged only when a sensor's state changes.
/// </summary>
internal sealed class Refresher : IDisposable
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    readonly Action<Readings> _publish;
    readonly PresetSwitcher _switcher;
    string _switchingState = "";
    readonly ManualResetEventSlim _stop = new();
    readonly Thread _thread;
    readonly Dictionary<string, string> _sensorState = new();

    public Refresher(Action<Readings> publish, PresetSwitcher switcher)
    {
        _publish = publish;
        _switcher = switcher;
        _thread = new Thread(Loop) { IsBackground = true, Name = "Refresher" };
        _thread.SetApartmentState(ApartmentState.MTA);
    }

    public void Start() => _thread.Start();

    void Loop()
    {
        using var firmware = new FirmwareSensors();
        using var gpu = new GpuSensor();
        var presets = new PresetSource();
        do
        {
            try
            {
                var active = TryPreset(presets);
                _publish(new Readings(
                    CpuCelsius: Try("CPU", firmware.ReadCpu),
                    GpuCelsius: Try("GPU", gpu.Read),
                    SystemCelsius: Try("System", firmware.ReadSystem),
                    ActivePreset: active,
                    SwitchingAvailable: active is not null && SwitchingAvailable()));
            }
            catch (Exception e) { Log.Info($"Refresh failed: {e}"); }
        }
        while (!_stop.Wait(Interval));
    }

    bool SwitchingAvailable()
    {
        SwitchPath path; string detail;
        try { (path, detail) = _switcher.Check(); }
        catch (Exception e) { (path, detail) = (SwitchPath.Unavailable, e.Message); }
        string state = path == SwitchPath.Unavailable ? $"unavailable: {detail}" : $"available {detail}";
        if (state != _switchingState) { _switchingState = state; Log.Info($"Switching {state}"); }
        return path != SwitchPath.Unavailable;
    }

    Preset? TryPreset(PresetSource source)
    {
        Preset? preset = null;
        Try("Active Preset", () => (preset = source.Read()) is null ? null : 0);
        return preset;
    }

    int? Try(string sensor, Func<int?> read)
    {
        string state;
        int? value = null;
        try
        {
            value = read();
            state = value is null ? "no usable value (non-zero firmware status, or CurrentFanMode missing or out of range)" : "ok";
        }
        catch (Exception e) { state = e.Message; }

        if (!_sensorState.TryGetValue(sensor, out var previous) || previous != state)
        {
            _sensorState[sensor] = state;
            Log.Info($"{sensor} sensor: {state}");
        }
        return value;
    }

    public void Dispose()
    {
        _stop.Set();
        _thread.Join(TimeSpan.FromSeconds(5));
        _stop.Dispose();
    }
}
