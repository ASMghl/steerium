namespace Steerium.Tests;

public class VisualSmoothingTests
{
    [Fact]
    public void Zero_time_or_zero_rate_changes_nothing()
    {
        Assert.Equal(0.3, VisualSmoothing.Approach(0.3, 1.0, 0));
        Assert.Equal(0.3, VisualSmoothing.Approach(0.3, 1.0, 0.016, 0));
    }

    [Fact]
    public void Moves_toward_the_target_without_overshooting()
    {
        var v = 0.0;
        for (var i = 0; i < 600; i++)
        {
            var next = VisualSmoothing.Approach(v, 1.0, 1 / 60.0);
            Assert.True(next >= v, "must be monotonic toward the target");
            Assert.True(next <= 1.0, "must never overshoot");
            v = next;
        }

        Assert.Equal(1.0, v);
    }

    [Fact]
    public void Works_downward_too_and_lands_exactly_on_zero()
    {
        var v = 1.0;
        for (var i = 0; i < 600; i++) v = VisualSmoothing.Approach(v, 0.0, 1 / 60.0);
        Assert.Equal(0.0, v);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(144)]
    public void Covers_the_same_fraction_in_the_same_wall_clock_time_at_any_frame_rate(int fps)
    {
        // Frame-rate independence: after 100 ms the gap should have closed by the same
        // amount whether that took 3 frames or 14.
        var v = 0.0;
        var frames = (int)Math.Round(fps * 0.1);
        for (var i = 0; i < frames; i++) v = VisualSmoothing.Approach(v, 1.0, 1.0 / fps);

        var expected = 1.0 - Math.Exp(-18.0 * frames / fps);
        Assert.Equal(expected, v, 6);
    }
}
