using Steerium;

namespace Steerium.Tests;

public class ShiftPulseTests
{
    [Fact]
    public void First_observation_never_fires()
    {
        // Connecting to a phone that has already shifted 12 times must not
        // replay those shifts into the game.
        var pulse = new ShiftPulse();
        pulse.Observe(12, 1000, 80);

        Assert.False(pulse.Active);
        Assert.Equal(0, pulse.Fired);
    }

    [Fact]
    public void An_increment_fires_a_press()
    {
        var pulse = new ShiftPulse();
        pulse.Observe(0, 1000, 80);
        pulse.Observe(1, 1000, 80);

        Assert.True(pulse.Active);
        Assert.Equal(1, pulse.Fired);
    }

    [Fact]
    public void The_press_releases_after_the_pulse_window()
    {
        var pulse = new ShiftPulse();
        pulse.Observe(0, 1000, 80);
        pulse.Observe(1, 1000, 80);
        Assert.True(pulse.Active);

        pulse.Tick(1079);
        Assert.True(pulse.Active);

        pulse.Tick(1080);
        Assert.False(pulse.Active);
    }

    [Fact]
    public void Repeated_same_counter_does_not_re_fire()
    {
        var pulse = new ShiftPulse();
        pulse.Observe(0, 1000, 80);
        pulse.Observe(1, 1000, 80);

        for (var t = 1000; t < 1200; t += 16) pulse.Observe(1, t, 80);

        Assert.Equal(1, pulse.Fired);
        Assert.False(pulse.Active);
    }

    [Fact]
    public void A_counter_reset_still_fires()
    {
        // The phone app restarting takes its counter back to zero. Testing for
        // "greater than" instead of "different" would wedge the shifter here.
        var pulse = new ShiftPulse();
        pulse.Observe(7, 1000, 80);
        pulse.Observe(0, 1100, 80);

        Assert.True(pulse.Active);
        Assert.Equal(1, pulse.Fired);
    }

    [Fact]
    public void Several_shifts_in_a_row_each_fire()
    {
        var pulse = new ShiftPulse();
        pulse.Observe(0, 1000, 50);

        pulse.Observe(1, 1000, 50);
        pulse.Observe(2, 1100, 50);
        pulse.Observe(3, 1200, 50);

        Assert.Equal(3, pulse.Fired);
    }

    [Fact]
    public void Reset_clears_an_active_press()
    {
        var pulse = new ShiftPulse();
        pulse.Observe(0, 1000, 80);
        pulse.Observe(1, 1000, 80);
        Assert.True(pulse.Active);

        pulse.Reset();
        Assert.False(pulse.Active);

        // After a reset the next sample is adopted, not treated as a shift.
        pulse.Observe(5, 1200, 80);
        Assert.False(pulse.Active);
    }

    [Fact]
    public void A_zero_pulse_width_still_registers_for_at_least_one_tick()
    {
        var pulse = new ShiftPulse();
        pulse.Observe(0, 1000, 0);
        pulse.Observe(1, 1000, 0);

        Assert.True(pulse.Active);
    }
}
