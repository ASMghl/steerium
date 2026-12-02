namespace Steerium.Tests;

public class CruiseControlTests
{
    private static SteeringConfig Config(Action<SteeringConfig>? tweak = null)
    {
        var config = new SteeringConfig();
        tweak?.Invoke(config);
        return config;
    }

    // --------------------------------------------------------------- engaging ----

    [Fact]
    public void Toggle_locks_the_throttle_the_pedal_is_currently_holding()
    {
        var cruise = new CruiseControl();
        var result = cruise.Toggle(0.42, Config());

        Assert.Equal(CruiseToggleResult.Engaged, result);
        Assert.True(cruise.Engaged);
        Assert.Equal(0.42, cruise.LockedThrottle, 6);
    }

    [Fact]
    public void Toggle_again_disengages()
    {
        var cruise = new CruiseControl();
        cruise.Toggle(0.42, Config());

        var result = cruise.Toggle(0.90, Config());

        Assert.Equal(CruiseToggleResult.Disengaged, result);
        Assert.False(cruise.Engaged);
    }

    [Fact]
    public void Cannot_engage_on_a_released_pedal()
    {
        var config = Config(c => c.CruiseMinEngageThrottle = 0.05);
        var cruise = new CruiseControl();

        var result = cruise.Toggle(0.0, config);

        Assert.Equal(CruiseToggleResult.NoThrottle, result);
        Assert.False(cruise.Engaged);
    }

    [Fact]
    public void A_refused_engage_leaves_the_next_tap_still_meaning_engage()
    {
        // The reason NoThrottle refuses outright rather than arming at zero: if it
        // armed, the following tap would read as "disengage" and the driver would
        // need two presses to get moving again.
        var config = Config();
        var cruise = new CruiseControl();

        cruise.Toggle(0.0, config);
        var second = cruise.Toggle(0.5, config);

        Assert.Equal(CruiseToggleResult.Engaged, second);
        Assert.Equal(0.5, cruise.LockedThrottle, 6);
    }

    [Fact]
    public void Update_does_nothing_while_disengaged()
    {
        var cruise = new CruiseControl();
        Assert.Null(cruise.Update(0.0, Config()));
    }

    // ------------------------------------------------------------- holding it ----

    [Fact]
    public void Holds_the_locked_throttle_indefinitely()
    {
        var cruise = new CruiseControl();
        var config = Config();
        cruise.Toggle(0.42, config);

        // No time term at all any more, so this is genuinely constant - the point
        // of dropping the speed-hold controller.
        for (var i = 0; i < 5000; i++)
        {
            Assert.Equal(0.42, cruise.Update(0.0, config)!.Value, 6);
        }
    }

    [Fact]
    public void Needs_no_telemetry_of_any_kind()
    {
        // The whole reason this replaced the speed-hold version: nothing in the
        // engage or hold path takes a speed, so a game that never sends telemetry
        // works exactly the same as one that does.
        var cruise = new CruiseControl();
        var config = Config();

        Assert.Equal(CruiseToggleResult.Engaged, cruise.Toggle(0.6, config));
        Assert.Equal(0.6, cruise.Update(0.0, config)!.Value, 6);
    }

    // ---------------------------------------------------------- disengage paths ----

    [Fact]
    public void A_hard_brake_disengages()
    {
        var config = Config(c => c.CruiseBrakeCutoff = 0.5);
        var cruise = new CruiseControl();
        cruise.Toggle(0.42, config);

        var throttle = cruise.Update(0.5, config);

        Assert.Null(throttle);
        Assert.False(cruise.Engaged);
    }

    [Fact]
    public void A_light_brake_backs_off_without_disengaging()
    {
        var config = Config(c => c.CruiseBrakeCutoff = 0.5);
        var cruise = new CruiseControl();
        cruise.Toggle(0.42, config);

        Assert.Equal(0.0, cruise.Update(0.2, config));
        Assert.True(cruise.Engaged, "a light tap should not need re-engaging afterwards");

        // ...and the original lock is still what comes back once it is released.
        Assert.Equal(0.42, cruise.Update(0.0, config)!.Value, 6);
    }

    [Fact]
    public void Reset_clears_engagement()
    {
        var cruise = new CruiseControl();
        cruise.Toggle(0.42, Config());

        cruise.Reset();

        Assert.False(cruise.Engaged);
        Assert.Equal(0.0, cruise.LockedThrottle);
        Assert.Null(cruise.Update(0.0, Config()));
    }

    [Fact]
    public void Never_asks_for_more_than_full_throttle()
    {
        var cruise = new CruiseControl();
        var config = Config();
        cruise.Toggle(2.5, config);

        Assert.Equal(1.0, cruise.Update(0.0, config)!.Value, 6);
    }
}
