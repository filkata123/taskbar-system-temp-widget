using System.Management;

namespace TaskbarWidget;

/// <summary>
/// CPU and System temperatures from Acer's firmware (spec 4.1), via root\wmi AcerGamingFunction.
///
/// SAFETY: only GetGamingSysInfo, only the two inputs below, one call at a time (callers use a single
/// worker thread), never any Set* method. Blind input guessing hung or crashed a sibling model.
/// Needs administrator rights; without them every read fails and shows "--".
/// </summary>
internal sealed class FirmwareSensors : IDisposable
{
    public const uint CpuInput = 0x0101, SystemInput = 0x0301;

    ManagementObject? _acer;

    public int? ReadCpu() => Read(CpuInput);
    public int? ReadSystem() => Read(SystemInput);

    int? Read(uint input)
    {
        try
        {
            _acer ??= FindInstance();
            if (_acer is null) return null;
            using var args = _acer.GetMethodParameters("GetGamingSysInfo");
            args["input"] = input;
            using var result = _acer.InvokeMethod("GetGamingSysInfo", args, null);
            return Temperatures.DecodeFirmware(Convert.ToUInt64(result["output"]));
        }
        catch (Exception e)
        {
            // Drop the cached instance so the next refresh starts clean (e.g. after resume).
            _acer?.Dispose();
            _acer = null;
            throw new SensorException($"GetGamingSysInfo(0x{input:X4}) failed: {e.Message}", e);
        }
    }

    static ManagementObject? FindInstance()
    {
        using var searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM AcerGamingFunction");
        var instances = searcher.Get().Cast<ManagementObject>().ToList();
        if (instances.Count == 1) return instances[0];
        foreach (var i in instances) i.Dispose();
        throw new SensorException($"Expected 1 AcerGamingFunction instance, found {instances.Count}");
    }

    public void Dispose() => _acer?.Dispose();
}

internal sealed class SensorException(string message, Exception? inner = null) : Exception(message, inner);
