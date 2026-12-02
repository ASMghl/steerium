using Steerium;

namespace Steerium.Tests;

public class AngleUnwrapperTests
{
    private const double NoLimit = 100000.0;

    /// <summary>Wraps a true angle the way a quaternion would report it.</summary>
    private static double Wrapped(double trueDegrees)
    {
        var d = trueDegrees % 360.0;
        if (d > 180.0) d -= 360.0;
        if (d <= -180.0) d += 360.0;
        return d;
    }

    [Fact]
    public void Starts_from_wherever_the_wheel_already_is()
    {
        var unwrapper = new AngleUnwrapper();
        Assert.Equal(40.0, unwrapper.Update(40.0, NoLimit), 9);
    }

    [Fact]
    public void Small_movements_pass_straight_through()
    {
        var unwrapper = new AngleUnwrapper();
        unwrapper.Update(0, NoLimit);

        Assert.Equal(10.0, unwrapper.Update(10, NoLimit), 9);
        Assert.Equal(25.0, unwrapper.Update(25, NoLimit), 9);
        Assert.Equal(-15.0, unwrapper.Update(-15, NoLimit), 9);
    }

    // ------------------------------------------------- the actual bug ----

    [Fact]
    public void Rotating_past_a_half_turn_keeps_going_instead_of_flipping_sign()
    {
        // The reported symptom: output jumped +0.339 -> -0.339 mid-turn because the
        // raw angle wrapped 179 -> -179. It must read 181, not -179.
        var unwrapper = new AngleUnwrapper();
        unwrapper.Update(Wrapped(170), NoLimit);

        Assert.Equal(179.0, unwrapper.Update(Wrapped(179), NoLimit), 6);
        Assert.Equal(181.0, unwrapper.Update(Wrapped(181), NoLimit), 6);
        Assert.Equal(200.0, unwrapper.Update(Wrapped(200), NoLimit), 6);
    }

    [Fact]
    public void The_sign_never_flips_while_turning_one_way()
    {
        // Sweep a full 1.5 turns one way and assert the output only ever increases.
        var unwrapper = new AngleUnwrapper();
        var previous = unwrapper.Update(Wrapped(0), NoLimit);

        for (var trueAngle = 1.0; trueAngle <= 540.0; trueAngle += 1.0)
        {
            var current = unwrapper.Update(Wrapped(trueAngle), NoLimit);
            Assert.True(current > previous - 1e-9,
                $"went backwards at {trueAngle}deg: {previous:0.00} -> {current:0.00}");
            Assert.True(current > 0, $"sign flipped at {trueAngle}deg: {current:0.00}");
            previous = current;
        }

        Assert.Equal(540.0, previous, 6);
    }

    [Theory]
    [InlineData(540)]    // 1.5 turns, what the user asked for
    [InlineData(-540)]
    [InlineData(450)]    // full lock on a 900 wheel
    [InlineData(-450)]
    [InlineData(720)]    // two full turns
    public void Tracks_multiple_turns_in_both_directions(double target)
    {
        var unwrapper = new AngleUnwrapper();
        var step = target > 0 ? 2.0 : -2.0;

        unwrapper.Update(Wrapped(0), NoLimit);
        for (var a = step; Math.Abs(a) <= Math.Abs(target); a += step)
        {
            unwrapper.Update(Wrapped(a), NoLimit);
        }

        Assert.Equal(target, unwrapper.Total, 6);
    }

    [Fact]
    public void Winding_out_and_back_returns_to_centre()
    {
        // A U-turn: wind on 400 degrees, then unwind all of it.
        var unwrapper = new AngleUnwrapper();
        unwrapper.Update(Wrapped(0), NoLimit);

        // Step size divides 400 exactly, so the unwind lands back on zero rather
        // than one step short of it.
        for (var a = 0; a <= 400; a += 4) unwrapper.Update(Wrapped(a), NoLimit);
        for (var a = 400; a >= 0; a -= 4) unwrapper.Update(Wrapped(a), NoLimit);

        Assert.Equal(0.0, unwrapper.Total, 6);
    }

    // ------------------------------------------------------ end stop ----

    [Fact]
    public void The_limit_acts_as_a_physical_end_stop()
    {
        var unwrapper = new AngleUnwrapper();
        unwrapper.Update(Wrapped(0), 450.0);

        for (var a = 0.0; a <= 800.0; a += 5.0) unwrapper.Update(Wrapped(a), 450.0);

        Assert.Equal(450.0, unwrapper.Total, 6);
    }

    [Fact]
    public void Turning_back_from_the_end_stop_responds_immediately()
    {
        // The reason for clamping rather than letting it run away: if the total had
        // reached 800 there would be 350 degrees of dead slack to unwind first.
        var unwrapper = new AngleUnwrapper();
        unwrapper.Update(Wrapped(0), 450.0);
        for (var a = 0.0; a <= 800.0; a += 5.0) unwrapper.Update(Wrapped(a), 450.0);

        Assert.Equal(445.0, unwrapper.Update(Wrapped(795), 450.0), 6);
    }

    // -------------------------------------------------------- safety ----

    [Fact]
    public void Reset_clears_accumulated_turns()
    {
        var unwrapper = new AngleUnwrapper();
        unwrapper.Update(Wrapped(0), NoLimit);
        for (var a = 0.0; a <= 400.0; a += 5.0) unwrapper.Update(Wrapped(a), NoLimit);
        Assert.True(unwrapper.Total > 300);

        unwrapper.Reset();
        Assert.Equal(0.0, unwrapper.Total);
        Assert.Equal(12.0, unwrapper.Update(12.0, NoLimit), 9);
    }

    [Fact]
    public void Bad_readings_are_ignored_rather_than_poisoning_the_total()
    {
        var unwrapper = new AngleUnwrapper();
        unwrapper.Update(30.0, NoLimit);

        Assert.Equal(30.0, unwrapper.Update(double.NaN, NoLimit), 9);
        Assert.Equal(30.0, unwrapper.Update(double.PositiveInfinity, NoLimit), 9);
        Assert.Equal(35.0, unwrapper.Update(35.0, NoLimit), 9);
    }

    [Fact]
    public void Crossing_the_seam_the_other_way_works_too()
    {
        // -179 -> +179 is a small move backwards, not a huge jump forwards.
        var unwrapper = new AngleUnwrapper();
        unwrapper.Update(-179.0, NoLimit);
        Assert.Equal(-181.0, unwrapper.Update(179.0, NoLimit), 6);
    }

    [Fact]
    public void A_genuine_fast_turn_is_still_tracked_correctly()
    {
        // 30 degrees per frame at 240 Hz is 7200 deg/s - far faster than anyone
        // turns - and must still be read as motion, not mistaken for a wrap.
        var unwrapper = new AngleUnwrapper();
        unwrapper.Update(Wrapped(0), NoLimit);

        for (var a = 30.0; a <= 600.0; a += 30.0) unwrapper.Update(Wrapped(a), NoLimit);

        Assert.Equal(600.0, unwrapper.Total, 6);
    }
}
