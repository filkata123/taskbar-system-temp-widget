using Microsoft.Win32;

namespace TaskbarWidget;

/// <summary>
/// The Active Preset, read from PredatorSense's registry value <c>CurrentFanMode</c> (spec 4.1).
/// PredatorSense writes it on every switch, including an Override, so reading it each refresh is how
/// the Widget notices one. Readable without admin.
/// </summary>
internal sealed class PresetSource
{
    public const string KeyPath = @"SOFTWARE\OEM\PredatorSense\FanControl";
    public const string ValueName = "CurrentFanMode";

    /// <summary>The Active Preset, or null if the value is missing or not 0, 1 or 2.</summary>
    public Preset? Read()
    {
        using var key = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(KeyPath);
        return Parse(key?.GetValue(ValueName));
    }

    public static Preset? Parse(object? value) =>
        value is int mode && Enum.IsDefined(typeof(Preset), mode) ? (Preset)mode : null;
}
