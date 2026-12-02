using Steerium;

namespace Steerium.Tests;

public class TelemetryHapticsTests
{
    private static SteeringConfig Config() => new();

    private static ForzaFrame Frame(
        bool raceOn = true, double rpm = 0, double slip = 0,
        double surface = 0, bool strip = false, double speed = 20) =>
        new(raceOn, speed, rpm, slip, surface, strip);

    // ------------------------------------------------------------- quiet cases ----

    [Fact]
    public void Nothing_buzzes_outside_a_race()
    {
        var (large, small) = TelemetryHaptics.Motors(
            Frame(raceOn: false, rpm: 1.0, slip: 2.0, surface: 1.0), Config());

        Assert.Equal(0, large);
        Assert.Equal(0, small);
    }

    [Fact]
    public void Idling_on_a_smooth_road_is_silent()
    {
        var (large, small) = TelemetryHaptics.Motors(Frame(rpm: 0.2), Config());
        Assert.Equal(0, large);
        Assert.Equal(0, small);
    }

    [Fact]
    public void Normal_cornering_grip_does_not_buzz()
    {
        // Slip below the noise floor is just a tyre doing its job.
        var (_, small) = TelemetryHaptics.Motors(Frame(slip: 0.2), Config());
        Assert.Equal(0, small);
    }

    // ------------------------------------------------------------------ engine ----

    [Fact]
    public void Engine_vibration_starts_only_near_the_limiter()
    {
        Assert.Equal(0.0, TelemetryHaptics.Engine(0.5, 0.75));
        Assert.Equal(0.0, TelemetryHaptics.Engine(0.75, 0.75));
        Assert.True(TelemetryHaptics.Engine(0.85, 0.75) > 0.0);
    }

    [Fact]
    public void Engine_vibration_reaches_full_at_the_limiter()
    {
        Assert.Equal(1.0, TelemetryHaptics.Engine(1.0, 0.75), 9);
    }

    [Fact]
    public void Engine_vibration_builds_rather_than_switching_on()
    {
        // Squared response: the first half of the band should be well under half
        // strength, so it swells instead of snapping in.
        var halfway = TelemetryHaptics.Engine(0.875, 0.75);
        Assert.True(halfway < 0.4, $"expected a gentle build, got {halfway}");
    }

    [Fact]
    public void Engine_vibration_rises_monotonically()
    {
        var previous = -1.0;
        for (var revs = 0.0; revs <= 1.0; revs += 0.01)
        {
            var value = TelemetryHaptics.Engine(revs, 0.75);
            Assert.True(value >= previous - 1e-12, $"went backwards at {revs}");
            previous = value;
        }
    }

    [Fact]
    public void High_revs_drive_the_large_motor()
    {
        // The user's own description: vibration at high rpm.
        var (large, _) = TelemetryHaptics.Motors(Frame(rpm: 1.0), Config());
        Assert.True(large > 0, "expected engine load on the large motor");
    }

    // -------------------------------------------------------------------- slip ----

    [Fact]
    public void Slip_ignores_the_noise_floor_then_ramps()
    {
        Assert.Equal(0.0, TelemetryHaptics.Slip(0.3));
        Assert.True(TelemetryHaptics.Slip(0.8) > 0.0);
        Assert.Equal(1.0, TelemetryHaptics.Slip(1.6), 9);
    }

    [Fact]
    public void Slip_saturates_rather_than_overflowing()
    {
        Assert.Equal(1.0, TelemetryHaptics.Slip(50.0), 9);
    }

    [Fact]
    public void Slip_is_direction_agnostic()
    {
        // Lockup under braking shows as negative slip; it should feel the same.
        Assert.Equal(TelemetryHaptics.Slip(1.0), TelemetryHaptics.Slip(-1.0), 9);
    }

    [Fact]
    public void Wheelspin_drives_the_small_motor()
    {
        var (_, small) = TelemetryHaptics.Motors(Frame(slip: 1.6), Config());
        Assert.True(small > 200, $"expected a strong sharp buzz, got {small}");
    }

    [Fact]
    public void Nan_slip_is_ignored()
    {
        Assert.Equal(0.0, TelemetryHaptics.Slip(double.NaN));
    }

    // ----------------------------------------------------------------- surface ----

    [Fact]
    public void Kerbs_and_gravel_drive_the_large_motor()
    {
        var (large, _) = TelemetryHaptics.Motors(Frame(surface: 1.0), Config());
        Assert.True(large > 0, "expected surface rumble on the large motor");
    }

    [Fact]
    public void A_rumble_strip_registers_even_with_no_surface_value()
    {
        var (large, _) = TelemetryHaptics.Motors(Frame(strip: true), Config());
        Assert.True(large > 0);
    }

    // ---------------------------------------------------------------- combining ----

    [Fact]
    public void Sources_combine_without_overflowing_a_byte()
    {
        var config = Config();
        config.HapticsScale = 2.0;

        var (large, small) = TelemetryHaptics.Motors(
            Frame(rpm: 1.0, slip: 5.0, surface: 1.0, strip: true), config);

        Assert.Equal(255, large);
        Assert.Equal(255, small);
    }

    [Fact]
    public void The_scale_knob_turns_everything_down()
    {
        var config = Config();
        var full = TelemetryHaptics.Motors(Frame(rpm: 1.0, slip: 1.6), config);

        config.HapticsScale = 0.0;
        var off = TelemetryHaptics.Motors(Frame(rpm: 1.0, slip: 1.6), config);

        Assert.True(full.Large > 0 && full.Small > 0);
        Assert.Equal(0, off.Large);
        Assert.Equal(0, off.Small);
    }

    [Fact]
    public void Each_source_can_be_disabled_on_its_own()
    {
        var config = Config();
        config.EngineHaptics = 0;
        config.SurfaceHaptics = 0;

        var (large, small) = TelemetryHaptics.Motors(Frame(rpm: 1.0, surface: 1.0, slip: 1.6), config);

        Assert.Equal(0, large);
        Assert.True(small > 0, "slip should be unaffected");
    }

    [Fact]
    public void Defaults_produce_something_felt_in_ordinary_hard_driving()
    {
        // Near the limiter with the rears just breaking loose - should be obvious
        // without being pinned at maximum.
        var (large, small) = TelemetryHaptics.Motors(Frame(rpm: 0.95, slip: 0.9), Config());

        Assert.InRange(large, 20, 200);
        Assert.InRange(small, 40, 220);
    }
}
