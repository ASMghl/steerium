using Steerium;

namespace Steerium.Tests;

public class SteeringMathTests
{
    /// <summary>Quaternion for a rotation of <paramref name="degrees"/> about a unit axis.</summary>
    private static Quat AxisAngle(double ax, double ay, double az, double degrees)
    {
        var half = degrees * Math.PI / 360.0;
        var s = Math.Sin(half);
        return new Quat(ax * s, ay * s, az * s, Math.Cos(half));
    }

    // Invert is pinned false here even though it now ships true, so these tests
    // describe the raw maths rather than the shipping grip preference.
    // RangeDegrees is lock-to-lock, so 150 here means 75 degrees of full lock each
    // way - the per-side figure these tests' expectations are written against.
    private static SteeringConfig Config() => new()
    {
        SteeringAxis = "twistZ",
        Invert = false,

        // Off here for the same reason: drift correction is deliberately
        // time-dependent, and these tests are about the mapping, not the clock.
        AutoRecenter = false,
        RangeDegrees = 150,
        DeadzoneDegrees = 1,
        Smoothing = 1.0,
        SteeringCurve = 1.0,
        PedalSmoothing = 1.0,
        PedalDeadzone = 0.02
    };

    // ---------------------------------------------------------------- axis map ----

    [Fact]
    public void Centre_maps_to_zero()
    {
        Assert.Equal(0.0, SteeringPipeline.MapToAxis(0, 75, 1));
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(-0.5)]
    [InlineData(0.99)]
    public void Inside_the_deadzone_maps_to_zero(double degrees)
    {
        Assert.Equal(0.0, SteeringPipeline.MapToAxis(degrees, 75, 1));
    }

    [Fact]
    public void Full_range_maps_to_full_lock()
    {
        Assert.Equal(1.0, SteeringPipeline.MapToAxis(75, 75, 1), 6);
        Assert.Equal(-1.0, SteeringPipeline.MapToAxis(-75, 75, 1), 6);
    }

    [Fact]
    public void Beyond_full_range_clamps()
    {
        Assert.Equal(1.0, SteeringPipeline.MapToAxis(140, 75, 1), 6);
        Assert.Equal(-1.0, SteeringPipeline.MapToAxis(-140, 75, 1), 6);
    }

    [Fact]
    public void Deadzone_edge_is_continuous_not_a_step()
    {
        // Just outside the deadzone the output must still be near zero. A naive
        // implementation that skips re-normalisation jumps to dz/range here.
        var justOutside = SteeringPipeline.MapToAxis(1.001, 75, 1);
        Assert.InRange(justOutside, 0.0, 0.001);
    }

    [Fact]
    public void Deadzone_is_removed_from_the_usable_range()
    {
        // Halfway between deadzone and full lock should be half output.
        var midpoint = (1.0 + 75.0) / 2.0;
        Assert.Equal(0.5, SteeringPipeline.MapToAxis(midpoint, 75, 1), 6);
    }

    // ------------------------------------------- uniform response, no deadzone ----

    [Fact]
    public void With_no_deadzone_output_is_exactly_proportional_to_angle()
    {
        for (var degrees = -40.0; degrees <= 40.0; degrees += 0.5)
        {
            Assert.Equal(degrees / 40.0, SteeringPipeline.MapToAxis(degrees, 40, 0.0), 9);
        }
    }

    [Fact]
    public void With_no_deadzone_equal_angle_steps_give_equal_output_steps()
    {
        // "Uniform change in steering with change in angle": the same 5 degrees of
        // turn must move the stick by the same amount wherever you are in the range.
        var reference = SteeringPipeline.MapToAxis(5, 40, 0.0) - SteeringPipeline.MapToAxis(0, 40, 0.0);

        for (var start = 0.0; start <= 34.0; start += 1.0)
        {
            var step = SteeringPipeline.MapToAxis(start + 5, 40, 0.0)
                     - SteeringPipeline.MapToAxis(start, 40, 0.0);
            Assert.Equal(reference, step, 9);
        }
    }

    [Fact]
    public void With_no_deadzone_even_the_smallest_turn_moves_the_stick()
    {
        Assert.True(SteeringPipeline.MapToAxis(0.05, 40, 0.0) > 0.0);
        Assert.True(SteeringPipeline.MapToAxis(-0.05, 40, 0.0) < 0.0);
    }

    [Fact]
    public void With_no_deadzone_centre_is_still_exactly_zero()
    {
        Assert.Equal(0.0, SteeringPipeline.MapToAxis(0.0, 40, 0.0));
    }

    [Fact]
    public void With_no_deadzone_there_is_no_step_anywhere_in_the_range()
    {
        // Sweep finely and assert no jump larger than the smooth increment.
        var previous = SteeringPipeline.MapToAxis(-40, 40, 0.0);
        for (var degrees = -40.0; degrees <= 40.0; degrees += 0.1)
        {
            var current = SteeringPipeline.MapToAxis(degrees, 40, 0.0);
            Assert.True(Math.Abs(current - previous) < 0.005,
                $"discontinuity at {degrees} degrees: {previous} -> {current}");
            previous = current;
        }
    }

    [Fact]
    public void The_shipping_defaults_are_a_straight_line()
    {
        var config = new SteeringConfig();
        Assert.Equal(0.0, config.DeadzoneDegrees);
        Assert.Equal(1.0, config.SteeringCurve);

        var half = SteeringPipeline.MapToAxis(
            config.RangeDegrees / 2, config.RangeDegrees, config.DeadzoneDegrees, config.SteeringCurve);
        Assert.Equal(0.5, half, 9);
    }

    // -------------------------------------------------------------- pedal map ----

    [Fact]
    public void Pedal_released_is_zero()
    {
        Assert.Equal(0.0, SteeringPipeline.MapPedal(0.0, 0.02, 1.0));
    }

    [Fact]
    public void Pedal_below_deadzone_is_zero()
    {
        Assert.Equal(0.0, SteeringPipeline.MapPedal(0.01, 0.02, 1.0));
    }

    [Fact]
    public void Pedal_fully_pressed_is_one()
    {
        Assert.Equal(1.0, SteeringPipeline.MapPedal(1.0, 0.02, 1.0), 6);
    }

    [Fact]
    public void Pedal_is_fractional_in_between()
    {
        // This is the whole point of the sliders: partial travel, not on/off.
        var half = SteeringPipeline.MapPedal(0.51, 0.02, 1.0);
        Assert.InRange(half, 0.49, 0.51);
    }

    [Fact]
    public void Pedal_curve_above_one_softens_the_low_end()
    {
        var linear = SteeringPipeline.MapPedal(0.5, 0.0, 1.0);
        var softened = SteeringPipeline.MapPedal(0.5, 0.0, 2.0);
        Assert.True(softened < linear, $"expected {softened} < {linear}");
    }

    [Fact]
    public void Pedal_input_is_clamped()
    {
        Assert.Equal(1.0, SteeringPipeline.MapPedal(5.0, 0.02, 1.0), 6);
        Assert.Equal(0.0, SteeringPipeline.MapPedal(-5.0, 0.02, 1.0));
    }

    // ------------------------------------------------------ twist extraction ----

    [Theory]
    [InlineData(30.0)]
    [InlineData(-30.0)]
    [InlineData(75.0)]
    [InlineData(120.0)]
    public void Twist_about_z_recovers_the_rotation(double degrees)
    {
        var angles = SteeringPipeline.ComputeAngles(AxisAngle(0, 0, 1, degrees));
        Assert.Equal(degrees, angles.TwistZ, 4);
    }

    [Fact]
    public void Twist_about_z_ignores_rotation_about_other_axes()
    {
        var angles = SteeringPipeline.ComputeAngles(AxisAngle(1, 0, 0, 40));
        Assert.Equal(0.0, angles.TwistZ, 4);
        Assert.Equal(40.0, angles.TwistX, 4);
    }

    [Fact]
    public void Identity_rotation_is_zero_on_every_axis()
    {
        var angles = SteeringPipeline.ComputeAngles(new Quat(0, 0, 0, 1));
        Assert.Equal(0.0, angles.TwistX, 6);
        Assert.Equal(0.0, angles.TwistY, 6);
        Assert.Equal(0.0, angles.TwistZ, 6);
        Assert.Equal(0.0, angles.Roll, 6);
        Assert.Equal(0.0, angles.Pitch, 6);
        Assert.Equal(0.0, angles.Yaw, 6);
    }

    // ------------------------------------------------------------- pipeline ----

    [Fact]
    public void First_sample_becomes_the_reference_so_output_starts_centred()
    {
        var pipeline = new SteeringPipeline(Config());
        pipeline.Update(new Sample(AxisAngle(0, 0, 1, 137), 0, 0, 0, 0));

        Assert.Equal(0.0, pipeline.AngleDegrees, 4);
        Assert.Equal(0.0, pipeline.Output, 4);
    }

    [Fact]
    public void Angle_is_measured_relative_to_the_reference_not_absolutely()
    {
        var pipeline = new SteeringPipeline(Config());
        pipeline.Update(new Sample(AxisAngle(0, 0, 1, 20), 0, 0, 0, 0));
        pipeline.Update(new Sample(AxisAngle(0, 0, 1, 50), 0, 0, 0, 0));

        Assert.Equal(30.0, pipeline.AngleDegrees, 4);
    }

    [Fact]
    public void Recentre_adopts_the_next_sample_as_straight_ahead()
    {
        var pipeline = new SteeringPipeline(Config());
        pipeline.Update(new Sample(AxisAngle(0, 0, 1, 0), 0, 0, 0, 0));
        pipeline.Update(new Sample(AxisAngle(0, 0, 1, 45), 0, 0, 0, 0));
        Assert.Equal(45.0, pipeline.AngleDegrees, 4);

        pipeline.Recenter();
        pipeline.Update(new Sample(AxisAngle(0, 0, 1, 45), 0, 0, 0, 0));
        Assert.Equal(0.0, pipeline.AngleDegrees, 4);

        pipeline.Update(new Sample(AxisAngle(0, 0, 1, 60), 0, 0, 0, 0));
        Assert.Equal(15.0, pipeline.AngleDegrees, 4);
    }

    [Fact]
    public void Negated_quaternion_is_the_same_rotation()
    {
        // Sensors flip quaternion sign freely; that must not flip the steering.
        var pipeline = new SteeringPipeline(Config());
        pipeline.Update(new Sample(new Quat(0, 0, 0, 1), 0, 0, 0, 0));

        var turned = AxisAngle(0, 0, 1, 40);
        pipeline.Update(new Sample(turned, 0, 0, 0, 0));
        var normal = pipeline.AngleDegrees;

        pipeline.Update(new Sample(new Quat(-turned.X, -turned.Y, -turned.Z, -turned.W), 0, 0, 0, 0));
        Assert.Equal(normal, pipeline.AngleDegrees, 4);
    }

    [Fact]
    public void Turning_right_and_left_give_opposite_signs()
    {
        var pipeline = new SteeringPipeline(Config());
        pipeline.Update(new Sample(new Quat(0, 0, 0, 1), 0, 0, 0, 0));

        pipeline.Update(new Sample(AxisAngle(0, 0, 1, 40), 0, 0, 0, 0));
        var right = pipeline.Output;

        pipeline.Recenter();
        pipeline.Update(new Sample(new Quat(0, 0, 0, 1), 0, 0, 0, 0));
        pipeline.Update(new Sample(AxisAngle(0, 0, 1, -40), 0, 0, 0, 0));
        var left = pipeline.Output;

        Assert.True(right > 0, $"expected right turn positive, got {right}");
        Assert.True(left < 0, $"expected left turn negative, got {left}");
        Assert.Equal(right, -left, 4);
    }

    [Fact]
    public void Invert_flips_the_steering_direction()
    {
        var config = Config();
        var pipeline = new SteeringPipeline(config);
        pipeline.Update(new Sample(new Quat(0, 0, 0, 1), 0, 0, 0, 0));
        pipeline.Update(new Sample(AxisAngle(0, 0, 1, 40), 0, 0, 0, 0));
        var normal = pipeline.Output;

        config.Invert = true;
        pipeline.Update(new Sample(AxisAngle(0, 0, 1, 40), 0, 0, 0, 0));
        Assert.Equal(-normal, pipeline.Output, 4);
    }

    [Fact]
    public void Smoothing_moves_toward_the_target_without_overshooting()
    {
        var config = Config();
        config.Smoothing = 0.5;
        var pipeline = new SteeringPipeline(config);
        pipeline.Update(new Sample(new Quat(0, 0, 0, 1), 0, 0, 0, 0));

        var previous = 0.0;
        for (var i = 0; i < 20; i++)
        {
            pipeline.Update(new Sample(AxisAngle(0, 0, 1, 75), 0, 0, 0, 0));
            Assert.True(pipeline.Output >= previous, "EMA should be monotonic toward the target");
            Assert.True(pipeline.Output <= 1.0000001, $"EMA overshot: {pipeline.Output}");
            previous = pipeline.Output;
        }

        Assert.True(previous > 0.99, $"EMA should converge, reached {previous}");
    }

    [Fact]
    public void Pedals_flow_through_the_pipeline()
    {
        var pipeline = new SteeringPipeline(Config());
        pipeline.Update(new Sample(new Quat(0, 0, 0, 1), 0.75, 0.25, 0, 0));

        Assert.InRange(pipeline.Throttle, 0.73, 0.76);
        Assert.InRange(pipeline.Brake, 0.22, 0.26);
    }

    [Fact]
    public void CenterOutput_releases_steering_and_both_pedals()
    {
        var pipeline = new SteeringPipeline(Config());
        pipeline.Update(new Sample(new Quat(0, 0, 0, 1), 1.0, 1.0, 0, 0));
        pipeline.Update(new Sample(AxisAngle(0, 0, 1, 60), 1.0, 1.0, 0, 0));

        pipeline.CenterOutput();

        Assert.Equal(0.0, pipeline.Output);
        Assert.Equal(0.0, pipeline.Throttle);
        Assert.Equal(0.0, pipeline.Brake);
    }

    // ------------------------------------------------------------- gravityRoll ----

    private static Quat Multiply(Quat a, Quat b) => new(
        a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
        a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
        a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
        a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);

    private static SteeringConfig GravityConfig() => new()
    {
        SteeringAxis = "gravityRoll",
        Invert = false,
        AutoRecenter = false,
        RangeDegrees = 900,
        Smoothing = 1.0
    };

    [Fact]
    public void GravityRoll_is_the_shipped_default()
    {
        // The installer and every fresh install rely on this; a config.json that
        // never mentions steeringAxis at all must still get the robust axis.
        Assert.Equal("gravityRoll", new SteeringConfig().SteeringAxis);
    }

    [Fact]
    public void A_pure_wrist_twist_in_driving_grip_reads_out_1_to_1()
    {
        // Tip up 90 degrees from flat (a landscape driving grip), then twist the
        // wrist by 30 degrees about the phone's own current axis - an actual
        // steering input, unlike the reorientation tests below.
        var tip = AxisAngle(1, 0, 0, 90);
        var pipeline = new SteeringPipeline(GravityConfig());
        pipeline.Update(new Sample(tip, 0, 0, 0, 0));
        Assert.Equal(0.0, pipeline.AngleDegrees, 4);

        pipeline.Update(new Sample(Multiply(tip, AxisAngle(0, 0, 1, 30)), 0, 0, 0, 0));
        Assert.Equal(30.0, pipeline.AngleDegrees, 3);
    }

    [Fact]
    public void GravityRoll_ignores_reorientation_that_never_touches_the_twist_axis()
    {
        // A pure tip (rotation about an axis perpendicular to the device's own Z)
        // from a flat start is not a wheel twist under either scheme - this is the
        // sanity check that gravityRoll agrees with the legacy axes on the easy
        // case, before the harder compound-rotation cases in
        // DriftCompensatorTests prove where they part ways.
        var pipeline = new SteeringPipeline(GravityConfig());
        pipeline.Update(new Sample(new Quat(0, 0, 0, 1), 0, 0, 0, 0));
        pipeline.Update(new Sample(AxisAngle(1, 0, 0, 60), 0, 0, 0, 0));

        Assert.Equal(0.0, pipeline.AngleDegrees, 4);
    }

    [Fact]
    public void Near_the_singularity_the_reading_freezes_instead_of_following_noise()
    {
        // Just inside the confidence threshold from vertical (screen held near
        // flat) - not a real driving grip, but it must degrade gracefully rather
        // than let atan2-of-near-zero noise through to the output.
        var pipeline = new SteeringPipeline(GravityConfig());
        pipeline.Update(new Sample(AxisAngle(1, 0, 0, 90), 0, 0, 0, 0));
        pipeline.Update(new Sample(Multiply(AxisAngle(1, 0, 0, 90), AxisAngle(0, 0, 1, 20)), 0, 0, 0, 0));
        var held = pipeline.AngleDegrees;

        // Tip almost all the way back down to flat - deep inside the singularity
        // cone - while still nominally twisted by the same 20 degrees.
        var nearFlat = Multiply(AxisAngle(1, 0, 0, 5), AxisAngle(0, 0, 1, 20));
        pipeline.Update(new Sample(nearFlat, 0, 0, 0, 0));

        Assert.Equal(held, pipeline.AngleDegrees, 6);
    }

    [Fact]
    public void Recentre_captures_a_fresh_gravity_reference()
    {
        var pipeline = new SteeringPipeline(GravityConfig());
        var tip = AxisAngle(1, 0, 0, 90);

        pipeline.Update(new Sample(tip, 0, 0, 0, 0));
        pipeline.Update(new Sample(Multiply(tip, AxisAngle(0, 0, 1, 25)), 0, 0, 0, 0));
        Assert.Equal(25.0, pipeline.AngleDegrees, 3);

        pipeline.Recenter();
        pipeline.Update(new Sample(Multiply(tip, AxisAngle(0, 0, 1, 25)), 0, 0, 0, 0));
        Assert.Equal(0.0, pipeline.AngleDegrees, 4);

        pipeline.Update(new Sample(Multiply(tip, AxisAngle(0, 0, 1, 40)), 0, 0, 0, 0));
        Assert.Equal(15.0, pipeline.AngleDegrees, 3);
    }
}
