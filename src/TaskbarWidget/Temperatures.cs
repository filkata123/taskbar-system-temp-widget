namespace TaskbarWidget;

/// <summary>How a Readout is coloured (spec 2.3): blue from 65 °C, red from 80 °C.</summary>
internal enum TemperatureLevel { Normal, Warm, Hot }

internal static class Temperatures
{
    public const int WarmFrom = 65, HotFrom = 80;

    public static TemperatureLevel LevelOf(int? celsius) => celsius switch
    {
        >= HotFrom => TemperatureLevel.Hot,
        >= WarmFrom => TemperatureLevel.Warm,
        _ => TemperatureLevel.Normal,
    };

    /// <summary>
    /// Decodes <c>AcerGamingFunction.GetGamingSysInfo</c> output: status = low byte (0 = OK),
    /// °C = the next 16 bits. Higher bits carry unknown data and are ignored. Null on a non-zero status.
    /// </summary>
    public static int? DecodeFirmware(ulong output) =>
        (output & 0xFF) == 0 ? (int)((output >> 8) & 0xFFFF) : null;
}

/// <summary>One refresh's Readouts and Active Preset; null = the read failed.</summary>
internal readonly record struct Readings(int? CpuCelsius, int? GpuCelsius, int? SystemCelsius, Preset? ActivePreset, bool SwitchingAvailable);
