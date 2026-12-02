using Steerium;

namespace Steerium.Tests;

public class DriftCompensatorTests
{
    private const double FrameMs = 1000.0 / 240.0;

    private static SteeringConfig Config(Action<SteeringConfig>? tweak = null)
    {
        var config = new SteeringConfig();
        tweak?.Invoke(config);
        return config;
    }

    /// <summary>
    /// Feeds frames at the real 240 Hz rate. <paramref name="angleAt"/> is the raw
    /// unwrapped angle as a function of elapsed seconds; the last corrected value is
    /// returned.
    /// </summary>
    private static double Run(
        DriftCompensator drift,
        SteeringConfig config,
        double seconds,
        Func<double, double> angleAt,
        double throttle = 0.0,
        double brake = 0.0,
        long startMs = 10_000)
    {
        var frames = (int)(seconds * 1000.0 / FrameMs);
        var corrected = 0.0;

        for (var i = 0; i <= frames; i++)
        {
            var elapsedMs = i * FrameMs;
            corrected = drift.Correct(
                angleAt(elapsedMs / 1000.0), throttle, brake, startMs + (long)elapsedMs, config);
        }

        return corrected;
    }

    [Fact]
    public void Disabled_leaves_the_angle_untouched()
    {
        var config = Config(c => c.AutoRecenter = false);
        var drift = new DriftCompensator();

        for (var ms = 0; ms <= 60_000; ms += 4)
        {
            var raw = 0.003 * ms;
            Assert.Equal(raw, drift.Correct(raw, 0.9, 0.0, 10_000 + ms, config), 9);
        }

        Assert.Equal(0.0, drift.Bias, 9);
    }

    [Fact]
    public void Cancels_a_realistic_drift_ramp_while_driving()
    {
        // Two degrees a minute, on the throttle the whole time - the case the old
        // pedals-idle detector could never act on. Five minutes of it.
        const double DegreesPerSecond = 2.0 / 60.0;

        var config = Config();
        var drift = new DriftCompensator();

        var corrected = Run(
            drift, config, 300.0, t => DegreesPerSecond * t, throttle: 0.9);

        // Uncorrected this would have reached ten degrees.
        Assert.Equal(10.0, DegreesPerSecond * 300.0, 3);

        // A first-order filter trails a ramp by rate * tau, so the residual settles
        // near 0.033 * 75, about two and a half degrees, against ten uncorrected.
        // That is a deliberate trade: the time constant is long so a held corner is
        // not eroded away, and the price is a larger steady-state residual on a
        // continuous drift ramp. Two and a half degrees is 0.5% of travel on a 900
        // degree wheel - far below what the erosion it buys off was costing.
        Assert.True(Math.Abs(corrected) < 3.0, $"residual was {corrected:F3} degrees");

        // The same fact from the other side: the bias trails the ten-degree ramp by
        // that same rate * tau, so it lands near 7.5 rather than past 9.
        Assert.True(drift.Bias > 7.0, $"bias only reached {drift.Bias:F3} degrees");
    }

    [Fact]
    public void Settles_faster_when_parked_than_when_driving()
    {
        const double Offset = 6.0;

        var parked = new DriftCompensator();
        var parkedResidual = Run(parked, Config(), 5.0, _ => Offset);

        var driving = new DriftCompensator();
        var drivingResidual = Run(driving, Config(), 5.0, _ => Offset, throttle: 0.9);

        // Parked runs on the 1.2 s constant with no dwell requirement, so five
        // seconds is four time constants and it is essentially there. Driving needs
        // 4 s of dwell before the 75 s constant even starts, so five seconds in
        // leaves only one second of actual correction - barely off 6.
        Assert.True(Math.Abs(parkedResidual) < 0.5, $"parked residual {parkedResidual:F3}");
        Assert.True(drivingResidual > 4.5, $"driving residual {drivingResidual:F3}");
        Assert.True(drivingResidual > parkedResidual);
    }

    [Fact]
    public void Held_cornering_input_is_never_eroded()
    {
        var config = Config();
        var drift = new DriftCompensator();

        // Turn in over half a second, then hold the corner for fifteen.
        var corrected = Run(drift, config, 15.5, t => t < 0.5 ? 120.0 * (t / 0.5) : 120.0,
            throttle: 0.8);

        Assert.Equal(120.0, corrected, 3);
        Assert.Equal(0.0, drift.Bias, 6);
    }

    [Fact]
    public void A_corner_settling_briefly_near_centre_on_exit_is_never_touched()
    {
        var config = Config();
        var drift = new DriftCompensator();

        // The actual shape a corner exit takes: in from centre, out to a real
        // corner, held, then unwound back down to a small residual angle that
        // happens to land inside the correction band - and held there only briefly,
        // well under the dwell requirement. A rate-of-turn test alone cannot tell
        // this apart from a wheel that has been sitting at 8 degrees for a while;
        // the dwell gate is what protects it instead.
        var corrected = Run(drift, config, 12.0,
            t => t < 2.0 ? 60.0 * (t / 2.0)
               : t < 10.0 ? 60.0
               : 8.0,
            throttle: 0.8, startMs: 20_000);

        Assert.Equal(8.0, corrected, 3);
        Assert.Equal(0.0, drift.Bias, 6);
    }

    [Fact]
    public void Correction_does_not_start_until_the_wheel_has_dwelled_near_centre()
    {
        var config = Config();

        // Same steady near-centre hold while driving, sampled just under and just
        // over the 4 s dwell requirement via two fresh compensators - deterministic
        // given identical inputs, so this stands in for sampling one run's bias at
        // two different moments.
        var beforeDwell = new DriftCompensator();
        Run(beforeDwell, config, 3.9, _ => 8.0, throttle: 0.8);
        Assert.Equal(0.0, beforeDwell.Bias, 6);

        var afterDwell = new DriftCompensator();
        Run(afterDwell, config, 4.5, _ => 8.0, throttle: 0.8);
        Assert.True(afterDwell.Bias > 0.0, $"bias still exactly {afterDwell.Bias:F4} after the dwell period");
    }

    [Fact]
    public void Weaving_in_and_out_of_the_band_never_accumulates_correction()
    {
        var config = Config();
        var drift = new DriftCompensator();

        // Alternates between just inside the band (8 degrees) and well outside it
        // (20 degrees) every second, driving throughout. Leaving the band resets
        // the dwell clock, so no one second-long visit ever comes close to
        // completing it, regardless of how many times it repeats.
        var corrected = Run(drift, config, 20.0,
            t => (int)t % 2 == 0 ? 8.0 : 20.0,
            throttle: 0.8, startMs: 30_000);

        Assert.Equal(0.0, drift.Bias, 6);
        Assert.Equal(8.0, corrected, 3);
    }

    [Fact]
    public void A_small_input_held_briefly_barely_moves()
    {
        var config = Config();
        var drift = new DriftCompensator();

        // Five degrees of genuine steering, inside the correction band, held for two
        // seconds while driving. It should survive essentially intact.
        var corrected = Run(drift, config, 2.0, _ => 5.0, throttle: 0.7);

        Assert.True(corrected > 4.5, $"eroded to {corrected:F3} degrees");
    }

    [Fact]
    public void Does_not_correct_while_the_wheel_is_moving()
    {
        var config = Config();
        var drift = new DriftCompensator();

        // Sweep through centre at 60 deg/s. It sits inside the near-centre band for
        // a third of a second, but it is plainly moving, so nothing is learnt.
        Run(drift, config, 1.0, t => -30.0 + 60.0 * t);

        Assert.Equal(0.0, drift.Bias, 6);
    }

    [Fact]
    public void Sensor_jitter_does_not_block_correction()
    {
        var config = Config();
        var drift = new DriftCompensator();

        // Frame-to-frame noise, which a naive derivative would read as tens of
        // degrees per second and let jam the stillness test shut.
        var random = new Random(1234);
        var corrected = Run(drift, config, 6.0, _ => 8.0 + (random.NextDouble() - 0.5) * 0.3);

        Assert.True(drift.RateDegreesPerSecond < 4.0,
            $"noise read as {drift.RateDegreesPerSecond:F2} deg/s");
        Assert.True(Math.Abs(corrected) < 1.0, $"residual was {corrected:F3} degrees");
    }

    [Fact]
    public void Bias_is_clamped()
    {
        var config = Config(c =>
        {
            c.DriftMaxDegrees = 5.0;
            c.AutoRecenterAngleThresholdDegrees = 90.0;
        });

        var drift = new DriftCompensator();
        Run(drift, config, 120.0, _ => 40.0);

        Assert.Equal(5.0, drift.Bias, 6);
    }

    [Fact]
    public void Reset_clears_the_bias()
    {
        var config = Config();
        var drift = new DriftCompensator();

        Run(drift, config, 10.0, _ => 7.0);
        Assert.True(drift.Bias > 1.0);

        drift.Reset();

        Assert.Equal(0.0, drift.Bias, 6);
        Assert.Equal(9.0, drift.Correct(9.0, 0, 0, 50_000, config), 6);
    }

    [Fact]
    public void A_stalled_stream_does_not_lurch()
    {
        var config = Config();
        var drift = new DriftCompensator();

        drift.Correct(4.0, 0, 0, 1_000, config);
        var before = drift.Bias;

        // Thirty seconds of silence, then a frame. The gap is clamped, so this
        // advances the estimate by one frame's worth, not thirty seconds' worth.
        drift.Correct(4.0, 0, 0, 31_000, config);

        Assert.True(drift.Bias - before < 1.0, $"jumped by {drift.Bias - before:F3} degrees");
    }

    [Fact]
    public void Correction_survives_a_corner_and_keeps_the_centre()
    {
        var config = Config();
        var drift = new DriftCompensator();

        // Build up a real bias on a straight. Sixty seconds of it: the while-driving
        // time constant is deliberately long enough that a held corner is not eroded
        // away (see DriftCorrectionSlowMs), which necessarily means real drift takes
        // proportionally longer to learn too - past half of it needs ~52 s.
        Run(drift, config, 60.0, _ => 8.0, throttle: 0.9);
        var learned = drift.Bias;
        Assert.True(learned > 4.0, $"only learned {learned:F3} degrees");

        // Take a corner well outside the band, then come back to the same physical
        // straight-ahead. Cornering must not discard what was learnt.
        // Picks up after the straight above ends (10 s start + 60 s of running), so
        // the clock still moves forward - a backward step would be clamped to a zero
        // delta and silently skip every correction, passing the test for the wrong
        // reason.
        var corrected = Run(drift, config, 6.0,
            t => t < 3.0 ? 8.0 + 150.0 * Math.Min(1.0, t) : 8.0,
            throttle: 0.9, startMs: 80_000);

        Assert.True(drift.Bias >= learned, $"bias fell from {learned:F3} to {drift.Bias:F3}");
        Assert.True(corrected < 4.0, $"centre came back as {corrected:F3} of the raw 8 degrees");
    }

    // ------------------------------------------------------- through the pipeline ----
    //
    // These exercise the shipped default (gravityRoll), not the legacy swing-twist
    // axes: gravityRoll measures wrist-twist against the fixed direction of gravity
    // instead of a reference orientation captured at some past moment, which is what
    // the rest of this section is proving out.

    private static Quat AxisAngle(double ax, double ay, double az, double degrees)
    {
        var half = degrees * Math.PI / 360.0;
        var s = Math.Sin(half);
        return new Quat(ax * s, ay * s, az * s, Math.Cos(half));
    }

    private static Quat Multiply(Quat a, Quat b) => new(
        a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
        a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
        a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
        a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);

    /// <summary>
    /// A landscape driving grip: tipped up 90 degrees from flat-on-a-table, so the
    /// device's Z axis - the "twist the wrist" axis - sits horizontal, comfortably
    /// clear of gravityRoll's singularity at the pole. <paramref name="twistDegrees"/>
    /// is then applied as a further rotation about the device's OWN current Z axis:
    /// an actual wrist twist, on top of however it got into this grip.
    /// </summary>
    private static Quat DrivingGrip(double twistDegrees = 0.0) =>
        Multiply(AxisAngle(1, 0, 0, 90.0), AxisAngle(0, 0, 1, twistDegrees));

    private static SteeringConfig PipelineConfig(string axis) => new()
    {
        SteeringAxis = axis,
        Invert = false,
        AutoRecenter = false,
        RangeDegrees = 900,
        Smoothing = 1.0
    };

    [Fact]
    public void Picking_the_phone_up_off_a_table_does_not_masquerade_as_steering()
    {
        // The exact motion from the bug report: flat on a table, then picked up and
        // turned to face the driver - tipped 90 degrees, then panned 45 degrees
        // while already tipped. Nobody would call that "steering," but composing
        // two rotations about different axes does not commute, so under the old
        // approach (swing-twist about the orientation captured back when it was
        // still flat on the table) this measures out to 45 degrees of phantom
        // twist - a tenth of a 900 degree wheel's full lock, from a motion that
        // never touched the wheel axis. gravityRoll has no stale reference to be
        // thrown off by: it looks only at where gravity currently falls relative to
        // the device's own axes, so the same motion reads as zero.
        var pickup = Multiply(AxisAngle(1, 0, 0, 90.0), AxisAngle(0, 1, 0, 45.0));

        var legacy = new SteeringPipeline(PipelineConfig("twistZ"));
        legacy.Update(new Sample(new Quat(0, 0, 0, 1), 0, 0, 0, 0));
        legacy.Update(new Sample(pickup, 0, 0, 0, 0));
        Assert.Equal(45.0, legacy.AngleDegrees, 1);

        var gravity = new SteeringPipeline(PipelineConfig("gravityRoll"));
        gravity.Update(new Sample(new Quat(0, 0, 0, 1), 0, 0, 0, 0));
        gravity.Update(new Sample(pickup, 0, 0, 0, 0));
        Assert.Equal(0.0, gravity.AngleDegrees, 6);
    }

    [Fact]
    public void Wandering_through_3D_and_returning_to_the_same_grip_reads_the_same()
    {
        var grip = DrivingGrip();
        var pipeline = new SteeringPipeline(PipelineConfig("gravityRoll"));
        pipeline.Update(new Sample(grip, 0, 0, 0, 0));
        Assert.Equal(0.0, pipeline.AngleDegrees, 6);

        // Tip further up, pan off-axis, tip back part way - none of this is
        // "steering," it is someone re-settling their grip mid-drive, or the exact
        // table-then-pulled-upward motion from the bug report played out longer.
        var wander1 = Multiply(grip, AxisAngle(1, 0, 0, 25.0));
        var wander2 = Multiply(wander1, AxisAngle(0, 1, 0, -40.0));
        var wander3 = Multiply(wander2, AxisAngle(1, 0, 0, -15.0));
        pipeline.Update(new Sample(wander1, 0, 0, 0, 0));
        pipeline.Update(new Sample(wander2, 0, 0, 0, 0));
        pipeline.Update(new Sample(wander3, 0, 0, 0, 0));

        // Back to exactly the calibrated grip.
        pipeline.Update(new Sample(grip, 0, 0, 0, 0));
        Assert.Equal(0.0, pipeline.AngleDegrees, 6);
    }

    [Fact]
    public void Simulated_sensor_yaw_drift_never_reaches_the_output()
    {
        // The mechanism behind the earlier "centre shifts after a while" complaint -
        // modelled as a slowly growing rotation about the world-up axis, composed on
        // top of a steady driving grip. AutoRecenter is switched off here
        // specifically to show this isn't auto-recentering papering over the drift
        // after the fact: gravityRoll only ever looks at where gravity falls
        // relative to the device's own axes, and yaw drift is rotation about that
        // exact axis, so it never reaches the reading at all.
        var pipeline = new SteeringPipeline(PipelineConfig("gravityRoll"));

        var grip = DrivingGrip();
        pipeline.Update(new Sample(grip, 0.9, 0.0, 0, 0));

        const double DegreesPerSecond = 2.0 / 60.0;
        var frames = (int)(300_000 / FrameMs);

        for (var i = 1; i <= frames; i++)
        {
            var elapsedMs = i * FrameMs;
            var yawDrift = AxisAngle(0, 0, 1, DegreesPerSecond * (elapsedMs / 1000.0));
            pipeline.Update(new Sample(Multiply(yawDrift, grip), 0.9, 0.0, 0, 0), 10_000 + (long)elapsedMs);
        }

        Assert.Equal(0.0, pipeline.AngleDegrees, 3);
        Assert.Equal(0.0, pipeline.Output, 3);
    }

    [Fact]
    public void AutoRecenter_still_settles_a_genuine_slow_grip_change()
    {
        // Unlike sensor yaw drift, an actual slow roll of the physical grip - hands
        // relaxing over a long session - does move gravityRoll, since it genuinely
        // changes where gravity falls relative to the device. This is what
        // AutoRecenter is left to do under the new default; confirm the wiring
        // still settles it through the full pipeline, not just on the isolated
        // component.
        var config = PipelineConfig("gravityRoll");
        config.AutoRecenter = true;

        var pipeline = new SteeringPipeline(config);
        pipeline.Update(new Sample(DrivingGrip(), 0.9, 0.0, 0, 0), 10_000);

        const double DegreesPerSecond = 2.0 / 60.0;
        var frames = (int)(300_000 / FrameMs);

        for (var i = 1; i <= frames; i++)
        {
            var elapsedMs = i * FrameMs;
            var settling = DrivingGrip(DegreesPerSecond * (elapsedMs / 1000.0));
            pipeline.Update(new Sample(settling, 0.9, 0.0, 0, 0), 10_000 + (long)elapsedMs);
        }

        // Uncorrected this would have reached 10 degrees. The residual tracks
        // rate * tau for the same reason as the isolated ramp test above, so the
        // long while-driving time constant leaves about two and a half rather than
        // under one - still a quarter of what it is correcting away.
        Assert.True(Math.Abs(pipeline.AngleDegrees) < 3.0, $"residual {pipeline.AngleDegrees:F3} degrees");
    }
}
