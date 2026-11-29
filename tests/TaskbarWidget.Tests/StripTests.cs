namespace TaskbarWidget.Tests;

public class LgMonitorTests
{
    [Theory]
    [InlineData(@"MONITOR\GSM5BB2\{4d36e96e-e325-11ce-bfc1-08002be10318}\0004", true)]
    [InlineData(@"MONITOR\gsm5bb2\{4d36e96e-e325-11ce-bfc1-08002be10318}\0004", true)]
    [InlineData(@"MONITOR\SAM04FB\{4d36e96e-e325-11ce-bfc1-08002be10318}\0002", false)]
    [InlineData(@"MONITOR\GSM5BB2X\{4d36e96e-e325-11ce-bfc1-08002be10318}\0004", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Matches_only_the_LG_UltraGear(string? deviceId, bool expected) =>
        Assert.Equal(expected, LgMonitor.Matches(deviceId));
}

public class StripViewTests
{
    [Fact] public void Unknown_temperature_shows_dashes_without_degree_sign() => Assert.Equal("--", StripView.FormatTemperature(null));
    [Fact] public void Temperature_shows_whole_degrees() => Assert.Equal("53°", StripView.FormatTemperature(53));
    [Fact] public void Unknown_preset_shows_dashes() => Assert.Equal("--", StripView.FormatPreset(null));
    [Fact] public void Preset_shows_its_name() => Assert.Equal("Gaming", StripView.FormatPreset(Preset.Gaming));
}

public class StripRendererTests
{
    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    public void Width_never_depends_on_the_values_or_preset(float scale)
    {
        var views = new[]
        {
            StripView.Unknown,
            new StripView(53, 63, 39, Preset.Auto, false),
            new StripView(8, 9, 7, Preset.Gaming, false),
            new StripView(99, 88, 77, Preset.Custom, true),
        };
        var widths = views.Select(v => { using var b = StripRenderer.Render(v, scale, (int)(48 * scale), false); return b.Width; });
        Assert.Single(widths.Distinct());
    }

    [Fact]
    public void Height_matches_the_taskbar()
    {
        using var bitmap = StripRenderer.Render(StripView.Unknown, 1f, 48, false);
        Assert.Equal(48, bitmap.Height);
    }
}

public class PresetSourceTests
{
    [Theory]
    [InlineData(0, "Auto")]
    [InlineData(1, "Gaming")]
    [InlineData(2, "Custom")]
    public void CurrentFanMode_maps_to_the_Preset(int mode, string name) =>
        Assert.Equal(name, PresetSource.Parse(mode)?.ToString());

    [Theory]
    [InlineData(3)]
    [InlineData(-1)]
    [InlineData("1")]
    [InlineData(null)]
    public void Anything_else_is_unknown(object? value) => Assert.Null(PresetSource.Parse(value));
}
