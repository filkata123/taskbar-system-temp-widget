using System.Runtime.InteropServices;

namespace TaskbarWidget;

/// <summary>
/// GPU temperature from NVIDIA's NVML (nvml.dll, installed with the driver), first GPU only.
/// Matched PredatorSense's GPU Readout within rounding when tested (spec 4.1). No admin needed.
/// </summary>
internal sealed class GpuSensor : IDisposable
{
    const int NVML_SUCCESS = 0, NVML_TEMPERATURE_GPU = 0;

    [DllImport("nvml.dll")] static extern int nvmlInit_v2();
    [DllImport("nvml.dll")] static extern int nvmlShutdown();
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr device, int sensor, out uint celsius);

    IntPtr _device;
    bool _initialised;

    public int? Read()
    {
        try
        {
            if (!_initialised)
            {
                Check(nvmlInit_v2(), "nvmlInit_v2");
                _initialised = true;
                Check(nvmlDeviceGetHandleByIndex_v2(0, out _device), "nvmlDeviceGetHandleByIndex_v2");
            }
            Check(nvmlDeviceGetTemperature(_device, NVML_TEMPERATURE_GPU, out uint celsius), "nvmlDeviceGetTemperature");
            return (int)celsius;
        }
        catch (Exception e)
        {
            Reset();
            throw e as SensorException ?? new SensorException($"NVML failed: {e.Message}", e); // e.g. nvml.dll missing
        }
    }

    static void Check(int result, string call)
    {
        if (result != NVML_SUCCESS) throw new SensorException($"{call} returned NVML error {result}");
    }

    void Reset()
    {
        if (_initialised) { try { nvmlShutdown(); } catch { } }
        _initialised = false;
        _device = IntPtr.Zero;
    }

    public void Dispose() => Reset();
}
