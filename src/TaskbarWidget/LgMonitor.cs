namespace TaskbarWidget;

/// <summary>
/// The Widget lives only on the LG UltraGear's taskbar, identified by the monitor's PnP ID,
/// never by display index (indexes shift when monitors wake in a different order).
/// Hard-wired for this PC; see docs/portability.md.
/// </summary>
internal static class LgMonitor
{
    public const string PnpId = "GSM5BB2";

    /// <summary>Matches a monitor device ID such as <c>MONITOR\GSM5BB2\{4d36e96e-...}\0004</c>.</summary>
    public static bool Matches(string? monitorDeviceId)
    {
        if (string.IsNullOrEmpty(monitorDeviceId)) return false;
        var parts = monitorDeviceId.Split('\\');
        return parts.Length > 1 && string.Equals(parts[1], PnpId, StringComparison.OrdinalIgnoreCase);
    }
}
