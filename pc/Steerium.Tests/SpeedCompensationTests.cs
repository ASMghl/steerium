using Steerium;

namespace Steerium.Tests;

public class SpeedCompensationTests
{
    [Fact]
    public void Disabled_leaves_the_output_untouched()
    {
        Assert.Equal(1.0, SpeedCompensation.Gain(200, strength: 0, maxGain: 4));
    }

    [Fact]
    public void Stopped_needs_no_compensation()
    {
        Assert.Equal(1.0, SpeedCompensation.Gain(0, 1.0, 4));
    }

    [Fact]
    public void Gain_rises_with_speed()
    {
        var slow = SpeedCompensation.Gain(50, 1.0, 8);
        var fast = SpeedCompensation.Gain(200, 1.0, 8);
        Assert.True(fast > slow, $"expected {fast} > {slow}");
    }

    [Fact]
    public void Near_zero_the_slope_is_the_linear_inverse()
    {
        // The correction has to be accurate where it is small, so the curve starts
        // out matching 1 + strength * kph/100 before the knee bends it.
        var atFive = SpeedCompensation.Gain(5, 1.0, 8);
        Assert.Equal(1.05, atFive, 3);
    }

    [Fact]
    public void Strength_scales_the_effect()
    {
        Assert.True(SpeedCompensation.Gain(100, 2.0, 8) > SpeedCompensation.Gain(100, 0.5, 8));
        Assert.Equal(1.0, SpeedCompensation.Gain(100, 0.0, 8), 9);
    }

    [Fact]
    public void The_ceiling_is_approached_but_never_crossed()
    {
        foreach (var kph in new[] { 100.0, 400.0, 2000.0, 9000.0 })
        {
            var gain = SpeedCompensation.Gain(kph, 1.0, 4);
            Assert.True(gain <= 4.0 + 1e-9, $"gain {gain} at {kph} kph exceeded the ceiling");
        }
        Assert.True(SpeedCompensation.Gain(9000, 1.0, 4) > 3.9, "should still get close to it");
    }

    [Fact]
    public void Most_of_the_range_is_the_exact_linear_inverse()
    {
        // Accuracy where it matters: below the knee this is precisely
        // 1 + strength * kph/100, so the cancellation is exact rather than close.
        foreach (var kph in new[] { 10.0, 60.0, 120.0, 200.0 })
        {
            Assert.Equal(1.0 + kph / 100.0, SpeedCompensation.Gain(kph, 1.0, 8), 9);
        }
    }

    [Fact]
    public void The_curve_has_no_corner_in_it()
    {
        // A hard clamp would put a kink in the response: cross it mid-corner and
        // the steering ratio changes abruptly. Sweep and check the slope only ever
        // eases off, never jumps.
        double? previousStep = null;
        var previous = SpeedCompensation.Gain(0, 1.0, 4);

        for (var kph = 1.0; kph <= 400.0; kph += 1.0)
        {
            var gain = SpeedCompensation.Gain(kph, 1.0, 4);
            var step = gain - previous;

            Assert.True(step >= -1e-12, $"gain went backwards at {kph} kph");
            if (previousStep is { } last)
            {
                Assert.True(step <= last + 1e-9,
                    $"slope increased at {kph} kph: {last:0.000000} -> {step:0.000000}");
            }

            previousStep = step;
            previous = gain;
        }
    }

    [Fact]
    public void Gain_never_reduces_the_output()
    {
        foreach (var kph in new[] { -50.0, 0.0, 1.0, 10.0, 300.0 })
        {
            Assert.True(SpeedCompensation.Gain(kph, 1.0, 4) >= 1.0);
        }
    }

    [Fact]
    public void A_bad_speed_reading_is_ignored()
    {
        Assert.Equal(1.0, SpeedCompensation.Gain(double.NaN, 1.0, 4));
    }

    // ------------------------------------------------ the point of the feature ----

    /// <summary>
    /// Models Forza shrinking steering authority as speed rises, then checks the
    /// compensation cancels it. This is the whole point of the feature.
    /// </summary>
    private static double InGameAngle(double phoneAngle, double range, double kph)
    {
        var gain = SpeedCompensation.Gain(kph, 1.0, 8);
        var stick = SteeringPipeline.MapToAxis(phoneAngle, range, 0, 1.0, gain);
        var gameScaling = 1.0 / (1.0 + kph / 100.0);   // what Forza does to us
        return stick * gameScaling;
    }

    [Fact]
    public void A_small_turn_means_the_same_thing_at_any_speed()
    {
        // The realistic case: at speed you make small corrections, and those have
        // plenty of stick headroom for the compensation to spend.
        const double range = 90.0;
        const double phoneAngle = 9.0;    // a tenth of lock

        var parked = InGameAngle(phoneAngle, range, 0);

        foreach (var kph in new[] { 10.0, 50.0, 100.0, 200.0, 310.0 })
        {
            var moving = InGameAngle(phoneAngle, range, kph);
            Assert.True(Math.Abs(moving - parked) < 1e-9,
                $"at {kph} kph the effective angle was {moving:0.0000}, parked was {parked:0.0000}");
        }
    }

    [Fact]
    public void Compensation_holds_until_the_stick_runs_out_of_headroom()
    {
        // Half lock has only 2x of headroom, so it tracks to 100 kph and then
        // necessarily falls away - there is no more stick left to give.
        const double range = 90.0;
        const double phoneAngle = 45.0;

        var parked = InGameAngle(phoneAngle, range, 0);

        Assert.Equal(parked, InGameAngle(phoneAngle, range, 50), 9);
        Assert.Equal(parked, InGameAngle(phoneAngle, range, 100), 9);

        // Past that the gain is clamped by full stick, so authority drops away.
        Assert.True(InGameAngle(phoneAngle, range, 200) < parked);
    }

    [Fact]
    public void Bigger_turns_saturate_sooner_than_small_ones()
    {
        const double range = 90.0;
        var smallHolds = Math.Abs(InGameAngle(9, range, 200) - InGameAngle(9, range, 0)) < 1e-9;
        var largeHolds = Math.Abs(InGameAngle(72, range, 200) - InGameAngle(72, range, 0)) < 1e-9;

        Assert.True(smallHolds, "a tenth of lock should still hold at 200 kph");
        Assert.False(largeHolds, "four fifths of lock cannot hold at 200 kph");
    }

    [Fact]
    public void Compensation_cannot_push_past_full_stick()
    {
        // Already at full lock, so there is no headroom left to spend.
        var stick = SteeringPipeline.MapToAxis(90, 90, 0, 1.0, speedGain: 4.0);
        Assert.Equal(1.0, stick, 9);
    }

    [Fact]
    public void With_no_gain_the_mapping_is_exactly_as_before()
    {
        for (var degrees = -90.0; degrees <= 90.0; degrees += 1.0)
        {
            Assert.Equal(
                degrees / 90.0,
                SteeringPipeline.MapToAxis(degrees, 90, 0, 1.0, 1.0),
                9);
        }
    }
}

public class SpeedGainSmootherTests
{
    [Fact]
    public void Starts_at_unity()
    {
        Assert.Equal(1.0, new SpeedGainSmoother().Gain);
    }

    [Fact]
    public void Does_not_jump_straight_to_the_target()
    {
        var smoother = new SpeedGainSmoother();
        smoother.Update(4.0, 1000, 400);            // first call only seeds the clock
        var after = smoother.Update(4.0, 1050, 400);

        Assert.True(after > 1.0, "should have started moving");
        Assert.True(after < 2.0, $"50 ms into a 400 ms constant should barely move, got {after}");
    }

    [Fact]
    public void Converges_on_the_target_given_time()
    {
        var smoother = new SpeedGainSmoother();
        var t = 1000L;
        smoother.Update(3.0, t, 200);
        for (var i = 0; i < 200; i++) smoother.Update(3.0, t += 16, 200);

        Assert.Equal(3.0, smoother.Gain, 3);
    }

    [Fact]
    public void Eases_back_down_when_telemetry_stops()
    {
        // The dangerous direction: gain snapping 4x -> 1x would wrench the wheel.
        var smoother = new SpeedGainSmoother();
        var t = 1000L;
        smoother.Update(4.0, t, 300);
        for (var i = 0; i < 200; i++) smoother.Update(4.0, t += 16, 300);
        Assert.Equal(4.0, smoother.Gain, 2);

        var next = smoother.Update(1.0, t += 16, 300);
        Assert.True(next > 3.7, $"a single frame should barely move it, got {next}");
    }

    [Fact]
    public void Is_frame_rate_independent()
    {
        // Same elapsed time, very different sample rates: same result.
        var slow = new SpeedGainSmoother();
        var fast = new SpeedGainSmoother();

        var t = 0L;
        slow.Update(3.0, t, 250);
        for (var i = 0; i < 50; i++) slow.Update(3.0, t += 20, 250);   // 50 Hz, 1000 ms

        t = 0L;
        fast.Update(3.0, t, 250);
        for (var i = 0; i < 240; i++) fast.Update(3.0, t += 4, 250);   // 240 Hz, 960 ms

        Assert.Equal(slow.Gain, fast.Gain, 2);
    }

    [Fact]
    public void A_long_stall_does_not_let_the_gain_leap()
    {
        var smoother = new SpeedGainSmoother();
        smoother.Update(4.0, 1000, 400);

        // Ten seconds of nothing, then one frame. dt is capped, so it steps once.
        var after = smoother.Update(4.0, 11000, 400);
        Assert.True(after < 3.0, $"a stall should not fast-forward the ramp, got {after}");
    }

    [Fact]
    public void Reset_returns_to_unity()
    {
        var smoother = new SpeedGainSmoother();
        var t = 1000L;
        smoother.Update(4.0, t, 100);
        for (var i = 0; i < 100; i++) smoother.Update(4.0, t += 16, 100);

        smoother.Reset();
        Assert.Equal(1.0, smoother.Gain);
    }
}

public class ForzaTelemetryTests
{
    /// <summary>Builds a Forza "Sled" datagram with known contents.</summary>
    internal static byte[] Packet(
        float vx = 0, float vy = 0, float vz = 0,
        int raceOn = 1, int length = 232,
        float maxRpm = 8000, float rpm = 0,
        float slip = 0, float surface = 0, float rumbleStrip = 0)
    {
        var bytes = new byte[length];
        BitConverter.GetBytes(raceOn).CopyTo(bytes, 0);
        if (length >= 232)
        {
            BitConverter.GetBytes(maxRpm).CopyTo(bytes, 8);
            BitConverter.GetBytes(rpm).CopyTo(bytes, 16);
        }
        BitConverter.GetBytes(vx).CopyTo(bytes, 32);
        BitConverter.GetBytes(vy).CopyTo(bytes, 36);
        BitConverter.GetBytes(vz).CopyTo(bytes, 40);

        if (length >= 232)
        {
            for (var i = 0; i < 4; i++)
            {
                BitConverter.GetBytes(rumbleStrip).CopyTo(bytes, 116 + i * 4);
                BitConverter.GetBytes(surface).CopyTo(bytes, 148 + i * 4);
                BitConverter.GetBytes(slip).CopyTo(bytes, 180 + i * 4);
            }
        }
        return bytes;
    }

    [Fact]
    public void Reads_speed_from_the_velocity_vector()
    {
        // 3-4-5 triangle: magnitude is exactly 5 m/s.
        Assert.True(ForzaTelemetry.TryParse(Packet(vx: 3, vz: 4), out var frame));
        Assert.Equal(5.0, frame.SpeedMetresPerSecond, 6);
        Assert.Equal(18.0, frame.SpeedKph, 6);
    }

    [Fact]
    public void Reads_the_race_on_flag()
    {
        Assert.True(ForzaTelemetry.TryParse(Packet(raceOn: 1), out var on));
        Assert.True(on.RaceOn);

        Assert.True(ForzaTelemetry.TryParse(Packet(raceOn: 0), out var off));
        Assert.False(off.RaceOn);
    }

    [Fact]
    public void Reads_revs_as_a_fraction_of_the_limiter()
    {
        Assert.True(ForzaTelemetry.TryParse(Packet(maxRpm: 8000, rpm: 6000), out var frame));
        Assert.Equal(0.75, frame.RpmFraction, 6);
    }

    [Fact]
    public void Reads_the_worst_wheel_for_slip_and_surface()
    {
        Assert.True(ForzaTelemetry.TryParse(Packet(slip: 1.2f, surface: 0.4f), out var frame));
        Assert.Equal(1.2, frame.MaxTyreSlip, 5);
        Assert.Equal(0.4, frame.MaxSurfaceRumble, 5);
    }

    [Fact]
    public void Detects_a_wheel_on_a_rumble_strip()
    {
        Assert.True(ForzaTelemetry.TryParse(Packet(rumbleStrip: 1f), out var on));
        Assert.True(on.OnRumbleStrip);

        Assert.True(ForzaTelemetry.TryParse(Packet(rumbleStrip: 0f), out var off));
        Assert.False(off.OnRumbleStrip);
    }

    [Fact]
    public void Works_for_the_longer_dash_layouts_too()
    {
        // Everything we read lives in the shared Sled block, so appended fields
        // cannot shift it.
        foreach (var length in new[] { 232, 311, 324, 331 })
        {
            Assert.True(ForzaTelemetry.TryParse(Packet(vx: 10, length: length), out var frame));
            Assert.Equal(10.0, frame.SpeedMetresPerSecond, 6);
        }
    }

    [Fact]
    public void A_short_frame_still_yields_speed_with_haptics_left_at_zero()
    {
        // Degrade rather than reject: speed only needs the first 44 bytes.
        Assert.True(ForzaTelemetry.TryParse(Packet(vx: 10, length: 60), out var frame));
        Assert.Equal(10.0, frame.SpeedMetresPerSecond, 6);
        Assert.Equal(0.0, frame.RpmFraction);
        Assert.Equal(0.0, frame.MaxTyreSlip);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(20)]
    [InlineData(43)]
    public void Datagrams_too_short_for_speed_are_rejected(int length)
    {
        Assert.False(ForzaTelemetry.TryParse(new byte[length], out _));
    }

    [Fact]
    public void Null_is_rejected()
    {
        Assert.False(ForzaTelemetry.TryParse(null!, out _));
    }

    [Fact]
    public void Absurd_speeds_are_rejected_rather_than_driving_the_gain()
    {
        Assert.False(ForzaTelemetry.TryParse(Packet(vx: 5000), out _));
    }

    [Fact]
    public void Nan_velocity_is_rejected()
    {
        Assert.False(ForzaTelemetry.TryParse(Packet(vx: float.NaN), out _));
    }

    [Fact]
    public void A_nonsense_rev_limit_does_not_produce_a_bogus_fraction()
    {
        Assert.True(ForzaTelemetry.TryParse(Packet(maxRpm: 0, rpm: 5000), out var frame));
        Assert.Equal(0.0, frame.RpmFraction);
    }
}
