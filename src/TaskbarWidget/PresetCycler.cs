namespace TaskbarWidget;

/// <summary>
/// Click-to-cycle state (spec 3.1), kept free of Win32 so it can be unit-tested.
///
/// Each left-click advances the displayed Preset (Auto → Gaming → Custom → Auto). The switch is applied
/// once clicks have stopped for <see cref="Settle"/>. An Override (the Active Preset changing from
/// outside, i.e. in PredatorSense) during the wait cancels it. After applying, the target stays on
/// the strip until the registry confirms it, or until <see cref="ConfirmTimeout"/> passes.
/// </summary>
internal sealed class PresetCycler
{
    public static readonly TimeSpan Settle = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan ConfirmTimeout = TimeSpan.FromSeconds(6);

    abstract record State;
    sealed record Idle : State;
    sealed record Pending(Preset Target, Preset Baseline, DateTime ApplyAt) : State;
    sealed record Applying(Preset Target, Preset Baseline, DateTime GiveUpAt) : State;

    State _state = new Idle();

    public static Preset Next(Preset preset) => preset switch
    {
        Preset.Auto => Preset.Gaming,
        Preset.Gaming => Preset.Custom,
        _ => Preset.Auto,
    };

    public bool IsBusy => _state is not Idle;

    /// <summary>What the strip shows: the clicked-to Preset while one is pending or applying, else the Active Preset.</summary>
    public Preset? Displayed(Preset? active) => _state switch
    {
        Pending p => p.Target,
        Applying a => a.Target,
        _ => active,
    };

    /// <summary>A left-click. Ignored when switching is unavailable or the Active Preset is unknown.</summary>
    public void Click(DateTime now, Preset? active, bool switchingAvailable)
    {
        if (!switchingAvailable || active is not Preset current) return;
        (Preset from, Preset baseline) = _state switch
        {
            Pending p => (p.Target, p.Baseline),
            Applying a => (a.Target, current),
            _ => (current, current),
        };
        _state = new Pending(Next(from), baseline, now + Settle);
    }

    /// <summary>
    /// The latest Active Preset from the registry. Returns true if it cancelled a pending switch (an Override).
    /// </summary>
    public bool Observe(DateTime now, Preset? active)
    {
        switch (_state)
        {
            case Pending p when active != p.Baseline:
                _state = new Idle();
                return true;
            case Applying a when active == a.Target:
                _state = new Idle(); // confirmed
                break;
            case Applying a when active != a.Baseline || now >= a.GiveUpAt:
                _state = new Idle(); // overridden, or it never registered: show the registry again
                break;
        }
        return false;
    }

    /// <summary>If a pending switch is due, returns the Preset to apply now (and starts waiting for it).</summary>
    public Preset? Due(DateTime now)
    {
        if (_state is not Pending p || now < p.ApplyAt) return null;
        if (p.Target == p.Baseline) { _state = new Idle(); return null; } // cycled back to where it started
        _state = new Applying(p.Target, p.Baseline, now + ConfirmTimeout);
        return p.Target;
    }

    /// <summary>The switch failed outright: drop it so the strip shows the registry again.</summary>
    public void Failed() => _state = new Idle();
}
