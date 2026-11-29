namespace TaskbarWidget.Tests;

public class PresetCyclerTests
{
    static readonly DateTime T0 = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
    static DateTime At(double seconds) => T0.AddSeconds(seconds);

    [Fact]
    public void Cycles_in_PredatorSense_order()
    {
        Assert.Equal(Preset.Gaming, PresetCycler.Next(Preset.Auto));
        Assert.Equal(Preset.Custom, PresetCycler.Next(Preset.Gaming));
        Assert.Equal(Preset.Auto, PresetCycler.Next(Preset.Custom));
    }

    [Fact]
    public void A_click_shows_the_next_Preset_immediately_and_applies_it_after_one_second()
    {
        var c = new PresetCycler();
        c.Click(At(0), Preset.Auto, switchingAvailable: true);
        Assert.Equal(Preset.Gaming, c.Displayed(Preset.Auto));
        Assert.Null(c.Due(At(0.9)));
        Assert.Equal(Preset.Gaming, c.Due(At(1.0)));
        Assert.Equal(Preset.Gaming, c.Displayed(Preset.Auto)); // still shown while it applies
    }

    [Fact]
    public void Quick_clicks_apply_only_the_final_Preset()
    {
        var c = new PresetCycler();
        c.Click(At(0), Preset.Gaming, true);   // -> Custom
        c.Click(At(0.5), Preset.Gaming, true); // -> Auto
        Assert.Equal(Preset.Auto, c.Displayed(Preset.Gaming));
        Assert.Null(c.Due(At(1.2)));           // the second click restarted the 1 s wait
        Assert.Equal(Preset.Auto, c.Due(At(1.5)));
        Assert.Null(c.Due(At(3)));             // applied once only
    }

    [Fact]
    public void Cycling_back_to_the_starting_Preset_applies_nothing()
    {
        var c = new PresetCycler();
        c.Click(At(0), Preset.Auto, true);
        c.Click(At(0.2), Preset.Auto, true);
        c.Click(At(0.4), Preset.Auto, true); // Gaming, Custom, back to Auto
        Assert.Null(c.Due(At(2)));
        Assert.False(c.IsBusy);
        Assert.Equal(Preset.Auto, c.Displayed(Preset.Auto));
    }

    [Fact]
    public void An_Override_during_the_wait_cancels_the_switch()
    {
        var c = new PresetCycler();
        c.Click(At(0), Preset.Auto, true);              // pending Gaming
        Assert.True(c.Observe(At(0.5), Preset.Custom)); // PredatorSense switched to Custom
        Assert.Null(c.Due(At(2)));
        Assert.Equal(Preset.Custom, c.Displayed(Preset.Custom));
    }

    [Fact]
    public void An_unchanged_registry_during_the_wait_does_not_cancel()
    {
        var c = new PresetCycler();
        c.Click(At(0), Preset.Auto, true);
        Assert.False(c.Observe(At(0.5), Preset.Auto));
        Assert.Equal(Preset.Gaming, c.Due(At(1)));
    }

    [Fact]
    public void After_applying_the_registry_confirms_it()
    {
        var c = new PresetCycler();
        c.Click(At(0), Preset.Auto, true);
        c.Due(At(1));
        c.Observe(At(2), Preset.Auto);   // not yet recorded: keep showing the target
        Assert.Equal(Preset.Gaming, c.Displayed(Preset.Auto));
        c.Observe(At(3), Preset.Gaming); // recorded
        Assert.False(c.IsBusy);
        Assert.Equal(Preset.Gaming, c.Displayed(Preset.Gaming));
    }

    [Fact]
    public void A_switch_that_never_registers_falls_back_to_the_registry()
    {
        var c = new PresetCycler();
        c.Click(At(0), Preset.Auto, true);
        c.Due(At(1));
        c.Observe(At(1 + PresetCycler.ConfirmTimeout.TotalSeconds), Preset.Auto);
        Assert.False(c.IsBusy);
        Assert.Equal(Preset.Auto, c.Displayed(Preset.Auto));
    }

    [Fact]
    public void A_failed_switch_shows_the_registry_again()
    {
        var c = new PresetCycler();
        c.Click(At(0), Preset.Auto, true);
        c.Due(At(1));
        c.Failed();
        Assert.Equal(Preset.Auto, c.Displayed(Preset.Auto));
    }

    [Fact]
    public void Clicks_do_nothing_while_switching_is_unavailable_or_the_Preset_is_unknown()
    {
        var c = new PresetCycler();
        c.Click(At(0), Preset.Auto, switchingAvailable: false);
        c.Click(At(0), null, switchingAvailable: true);
        Assert.False(c.IsBusy);
        Assert.Equal(Preset.Auto, c.Displayed(Preset.Auto));
    }
}

public class SwitchPathTests
{
    [Theory]
    [InlineData(true, true, true, SwitchPath.Window)]
    [InlineData(true, false, false, SwitchPath.Window)] // the window path needs no admin
    [InlineData(false, true, true, SwitchPath.Agent)]
    [InlineData(false, true, false, SwitchPath.Unavailable)] // writing CurrentFanMode needs admin
    [InlineData(false, false, true, SwitchPath.Unavailable)]
    internal void Prefers_the_PredatorSense_window_then_PSAdminAgent(bool window, bool agent, bool elevated, SwitchPath expected) =>
        Assert.Equal(expected, PresetSwitcher.ChoosePath(window, agent, elevated));
}

public class PredatorSenseVersionTests
{
    const string Real = @"C:\Program Files\WindowsApps\AcerIncorporated.PredatorSenseDTV30_3.0.3062.0_x64__48frkmn4z8aw4\Win32\PredatorSense.exe";

    [Fact] public void Reads_the_package_version() => Assert.Equal("3.0.3062.0", PredatorSense.UiVersionFromPath(Real));
    [Fact] public void Verified_version_is_the_probed_one() => Assert.Equal("3.0.3062.0", PredatorSense.VerifiedVersion);

    [Theory]
    [InlineData(@"C:\Program Files\WindowsApps\AcerIncorporated.PredatorSenseDTV30_3.0.3070.0_x64__48frkmn4z8aw4\Win32\PredatorSense.exe", "3.0.3070.0")]
    [InlineData(@"C:\Temp\PredatorSense.exe", null)]
    [InlineData(@"C:\Program Files\WindowsApps\Someone.PredatorSenseDTV30_3.0.3062.0_x64__xxxx\Win32\PredatorSense.exe", null)]
    [InlineData(null, null)]
    public void Only_PredatorSense_desktop_paths_have_a_version(string? path, string? version) =>
        Assert.Equal(version, PredatorSense.UiVersionFromPath(path));
}
