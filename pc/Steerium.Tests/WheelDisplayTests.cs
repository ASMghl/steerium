using Steerium;
using Xunit;

namespace Steerium.Tests;

/// <summary>
/// The relationship between what the user is shown and what the game is sent.
///
/// <para>
/// These two had drifted apart in the worst possible way: the on-screen wheel was
/// driven from the pre-invert sensor angle while the game got the post-invert one,
/// and since Invert ships <c>true</c>, the displayed wheel turned the opposite way
/// to the car for every default install. Nothing caught it because every existing
/// test asserts on one side or the other, never on the two agreeing.
/// </para>
/// </summary>
public class WheelDisplayTests
{
    private static Quat AxisAngle(double ax, double ay, double az, double degrees)
    {
        var half = degrees * Math.PI / 360.0;
        var s = Math.Sin(half);
        return new Quat(ax * s, ay * s, az * s, Math.Cos(half));
    }

    /// <summary>
    /// The shipping defaults, with only the axis pinned to a directly-drivable one
    /// and smoothing disabled - the point here is the sign and the scale, not the
    /// filter. Invert deliberately keeps its shipped value.
    /// </summary>
    private static SteeringConfig ShippingConfig(double range = 900) => new()
    {
        SteeringAxis = "twistZ",
        AutoRecenter = false,
        RangeDegrees = range,
        DeadzoneDegrees = 0,
        Smoothing = 1.0,
        SteeringCurve = 1.0,
        TelemetryEnabled = false
    };

    /// <summary>
    /// Winds the wheel to <paramref name="degrees"/> and returns the pipeline.
    ///
    /// <para>
    /// Walked there in steps rather than jumped to in one update, because a
    /// quaternion cannot express more than half a turn: asking for 225 degrees
    /// produces the identical rotation to -135 and reads back as such. Past 180 the
    /// angle only exists as an accumulation of smaller moves, which is how a real
    /// wheel gets there too - the unwrapper adds up the deltas.
    /// </para>
    /// </summary>
    private static SteeringPipeline Turned(SteeringConfig config, double degrees)
    {
        var pipeline = new SteeringPipeline(config);
        pipeline.Update(new Sample(AxisAngle(0, 0, 1, 0), 0, 0, 0, 0));

        const double maxStep = 30.0;
        var steps = Math.Max(1, (int)Math.Ceiling(Math.Abs(degrees) / maxStep));

        for (var i = 1; i <= steps; i++)
        {
            pipeline.Update(new Sample(AxisAngle(0, 0, 1, degrees * i / steps), 0, 0, 0, 0));
        }

        return pipeline;
    }

    // ------------------------------------------------- display / output sign ----

    /// <summary>
    /// The invariant that was broken. Whatever Invert is set to, the wheel the user
    /// watches and the axis the game reads must never disagree about which way the
    /// wheel is turned.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DisplayedWheelAgreesWithTheGameOutput(bool invert)
    {
        var config = ShippingConfig();
        config.Invert = invert;

        var pipeline = Turned(config, 60);

        Assert.NotEqual(0.0, pipeline.Output);
        Assert.Equal(Math.Sign(pipeline.Output), Math.Sign(pipeline.WheelDegrees));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DisplayedWheelAgreesWithTheGameOutputTurningTheOtherWay(bool invert)
    {
        var config = ShippingConfig();
        config.Invert = invert;

        var pipeline = Turned(config, -60);

        Assert.NotEqual(0.0, pipeline.Output);
        Assert.Equal(Math.Sign(pipeline.Output), Math.Sign(pipeline.WheelDegrees));
    }

    /// <summary>Invert is what it is for: it must actually flip the output.</summary>
    [Fact]
    public void InvertFlipsBothTheDisplayAndTheOutputTogether()
    {
        var plain = ShippingConfig();
        plain.Invert = false;
        var normal = Turned(plain, 45);

        var flipped = ShippingConfig();
        flipped.Invert = true;
        var inverted = Turned(flipped, 45);

        Assert.Equal(-normal.WheelDegrees, inverted.WheelDegrees, 6);
        Assert.Equal(-normal.Output, inverted.Output, 6);
    }

    /// <summary>
    /// The sensor reading stays the physical angle regardless of Invert - that is
    /// what the axis-tuning tests are written against, and it must not start
    /// following the grip preference.
    /// </summary>
    [Fact]
    public void SensorAngleIsUnaffectedByInvert()
    {
        var plain = ShippingConfig();
        plain.Invert = false;

        var flipped = ShippingConfig();
        flipped.Invert = true;

        Assert.Equal(Turned(plain, 45).AngleDegrees, Turned(flipped, 45).AngleDegrees, 6);
    }

    [Fact]
    public void WheelIsCentredBeforeAnyInput()
    {
        var pipeline = new SteeringPipeline(ShippingConfig());
        pipeline.Update(new Sample(AxisAngle(0, 0, 1, 137), 0, 0, 0, 0));

        Assert.Equal(0.0, pipeline.WheelDegrees, 6);
    }

    [Fact]
    public void ResetRecentresTheDisplayedWheel()
    {
        var pipeline = Turned(ShippingConfig(), 80);
        Assert.NotEqual(0.0, pipeline.WheelDegrees);

        pipeline.Reset();
        Assert.Equal(0.0, pipeline.WheelDegrees, 6);
    }

    // ------------------------------------------------------- range and scale ----

    /// <summary>
    /// Our own mapping is exactly proportional on the shipping defaults: a 900
    /// degree wheel is 450 each way, so 90 degrees of phone is 90/450 = 0.2 of axis.
    ///
    /// <para>
    /// Worth pinning precisely because it is the thing to rule out when in-game
    /// travel does not match the phone. If this passes, any remaining discrepancy is
    /// the game's own steering curve applied on top - not arithmetic on this side.
    /// </para>
    /// </summary>
    [Fact]
    public void NinetyDegreesIsExactlyOneFifthOfAxisOnA900DegreeWheel()
    {
        var pipeline = Turned(ShippingConfig(range: 900), 90);

        Assert.Equal(90.0, Math.Abs(pipeline.WheelDegrees), 4);
        Assert.Equal(0.2, Math.Abs(pipeline.Output), 4);
    }

    [Theory]
    [InlineData(45, 0.1)]
    [InlineData(90, 0.2)]
    [InlineData(225, 0.5)]
    [InlineData(450, 1.0)]
    public void OutputIsProportionalToAngleAcrossTheWholeRange(double degrees, double expected)
    {
        var pipeline = Turned(ShippingConfig(range: 900), degrees);
        Assert.Equal(expected, Math.Abs(pipeline.Output), 4);
    }

    /// <summary>Full lock is half of lock-to-lock, and it saturates rather than wrapping.</summary>
    [Fact]
    public void PastFullLockSaturatesAtOne()
    {
        var pipeline = Turned(ShippingConfig(range: 900), 600);
        Assert.Equal(1.0, Math.Abs(pipeline.Output), 4);
    }

    [Fact]
    public void ANarrowerRangeReachesFullLockSooner()
    {
        var wide = Turned(ShippingConfig(range: 900), 90);
        var narrow = Turned(ShippingConfig(range: 450), 90);

        // Half the lock-to-lock is twice the sensitivity at the same phone angle.
        Assert.Equal(2.0 * Math.Abs(wide.Output), Math.Abs(narrow.Output), 4);
    }

    /// <summary>
    /// The phone's own slider wins over the config while connected, which is the
    /// path that actually determines scale in normal use.
    /// </summary>
    [Fact]
    public void ThePhonesRangeOverridesTheConfiguredOne()
    {
        var config = ShippingConfig(range: 1800);
        var pipeline = new SteeringPipeline(config) { RangeOverride = 900 };

        pipeline.Update(new Sample(AxisAngle(0, 0, 1, 0), 0, 0, 0, 0));
        pipeline.Update(new Sample(AxisAngle(0, 0, 1, 45), 0, 0, 0, 0));
        pipeline.Update(new Sample(AxisAngle(0, 0, 1, 90), 0, 0, 0, 0));

        // 900, not 1800: 0.2 rather than 0.1.
        Assert.Equal(0.2, Math.Abs(pipeline.Output), 4);
    }
}
