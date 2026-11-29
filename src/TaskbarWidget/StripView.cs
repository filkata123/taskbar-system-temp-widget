namespace TaskbarWidget;

/// <summary>PredatorSense's fan Presets, with the values stored in <c>CurrentFanMode</c>.</summary>
internal enum Preset { Auto = 0, Gaming = 1, Custom = 2 }

/// <summary>
/// Everything the strip draws. A null Readout or Preset means "unknown" and is shown as "--".
/// </summary>
internal sealed record StripView(int? CpuCelsius, int? GpuCelsius, int? SystemCelsius, Preset? ActivePreset, bool PresetDimmed)
{
    public static readonly StripView Unknown = new(null, null, null, null, false);

    public const string Missing = "--";

    public static string FormatTemperature(int? celsius) => celsius is int c ? $"{c}°" : Missing;

    public static string FormatPreset(Preset? preset) => preset?.ToString() ?? Missing;
}
