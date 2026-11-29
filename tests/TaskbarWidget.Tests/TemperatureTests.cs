using System.Drawing;

namespace TaskbarWidget.Tests;

public class TemperatureTests
{
    [Theory]
    // Raw outputs logged on this PC by probe/probe-readouts.ps1 (higher bits are unknown data).
    [InlineData(0x00001D0000003400UL, 52)]
    [InlineData(0x00001D0000002C00UL, 44)]
    [InlineData(0x0000000000003200UL, 50)]
    public void Firmware_output_decodes_to_celsius(ulong output, int celsius) =>
        Assert.Equal(celsius, Temperatures.DecodeFirmware(output));

    [Theory]
    [InlineData(0x0000000000003401UL)]
    [InlineData(0x00000000000034FFUL)]
    public void Non_zero_status_is_a_failed_read(ulong output) => Assert.Null(Temperatures.DecodeFirmware(output));

    [Theory]
    [InlineData(null, 0)]
    [InlineData(40, 0)]
    [InlineData(64, 0)]
    [InlineData(65, 1)]
    [InlineData(79, 1)]
    [InlineData(80, 2)]
    [InlineData(95, 2)]
    public void Levels_switch_at_65_and_80(int? celsius, int level) =>
        Assert.Equal((TemperatureLevel)level, Temperatures.LevelOf(celsius));

    [Fact]
    public void Warm_is_blue_hot_is_red_normal_is_the_text_colour()
    {
        Assert.Equal(StripRenderer.Warm, StripRenderer.ValueColour(70, Color.White));
        Assert.Equal(StripRenderer.Hot, StripRenderer.ValueColour(85, Color.White));
        Assert.Equal(Color.White, StripRenderer.ValueColour(50, Color.White));
        Assert.Equal(Color.White, StripRenderer.ValueColour(null, Color.White));
        Assert.True(StripRenderer.Warm.B > StripRenderer.Warm.R, "warm should be blue");
        Assert.True(StripRenderer.Hot.R > StripRenderer.Hot.B, "hot should be red");
    }
}
