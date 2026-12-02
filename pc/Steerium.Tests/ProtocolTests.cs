using Steerium;

namespace Steerium.Tests;

public class ProtocolTests
{
    [Fact]
    public void Parses_a_full_v3_frame()
    {
        var line = """{"v":3,"t":123456,"x":0.100000,"y":-0.200000,"z":0.300000,"w":0.927362,"th":0.750,"br":0.125,"btn":5120,"rc":1}""";

        Assert.True(SensorLink.TryParseJson(line, out var sample, out var version));

        Assert.Equal(3, version);
        Assert.Equal(0.1, sample.Rotation.X, 6);
        Assert.Equal(-0.2, sample.Rotation.Y, 6);
        Assert.Equal(0.3, sample.Rotation.Z, 6);
        Assert.Equal(0.927362, sample.Rotation.W, 6);
        Assert.Equal(0.75, sample.Throttle, 6);
        Assert.Equal(0.125, sample.Brake, 6);
        Assert.Equal(1, sample.Recenter);

        // 5120 = GearUp (1<<12 = 4096) + LeftThumb (1<<10 = 1024)
        Assert.True((sample.Buttons & PadButtons.GearUp) != 0);
        Assert.True((sample.Buttons & PadButtons.LeftThumb) != 0);
        Assert.False((sample.Buttons & PadButtons.A) != 0);
    }

    [Fact]
    public void An_old_v1_frame_still_works_with_everything_at_rest()
    {
        // Steering-only phone app against a newer receiver.
        var line = """{"t":1,"x":0.0,"y":0.0,"z":0.0,"w":1.0}""";

        Assert.True(SensorLink.TryParseJson(line, out var sample, out var version));

        Assert.Equal(1, version);
        Assert.Equal(0.0, sample.Throttle);
        Assert.Equal(0.0, sample.Brake);
        Assert.Equal(0, sample.Buttons);
    }

    [Fact]
    public void Parses_the_cruise_toggle_counter()
    {
        var line = """{"v":5,"t":1,"x":0,"y":0,"z":0,"w":1,"th":0,"br":0,"btn":0,"rc":0,"cz":3}""";

        Assert.True(SensorLink.TryParseJson(line, out var sample, out var version));
        Assert.Equal(5, version);
        Assert.Equal(3, sample.CruiseToggle);
    }

    [Fact]
    public void An_older_phone_app_with_no_cruise_button_defaults_the_counter_to_zero()
    {
        var line = """{"v":4,"t":1,"x":0,"y":0,"z":0,"w":1,"th":0,"br":0,"btn":0,"rc":0}""";

        Assert.True(SensorLink.TryParseJson(line, out var sample, out var version));
        Assert.Equal(4, version);
        Assert.Equal(0, sample.CruiseToggle);
    }

    [Fact]
    public void Unknown_fields_are_ignored()
    {
        var line = """{"v":3,"t":1,"x":0,"y":0,"z":0,"w":1,"clutch":0.5,"handbrake":true}""";

        Assert.True(SensorLink.TryParseJson(line, out var sample, out var version));
        Assert.Equal(3, version);
        Assert.Equal(1.0, sample.Rotation.W, 6);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json at all")]
    [InlineData("{\"x\":0,\"y\":0,\"z\":0}")]          // no w
    [InlineData("{\"v\":2,\"t\":1")]                    // truncated mid-frame
    [InlineData("{\"x\":\"NaN\",\"y\":0,\"z\":0,\"w\":1}")]
    public void Malformed_frames_are_rejected_rather_than_throwing(string line)
    {
        Assert.False(SensorLink.TryParseJson(line, out _, out _));
    }

    [Fact]
    public void The_frame_the_phone_actually_builds_round_trips()
    {
        // Mirrors the String.format template in SteeringService.onSensorChanged,
        // including its %.6f / %.3f widths.
        var line = string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            "{{\"v\":3,\"t\":{0},\"x\":{1:F6},\"y\":{2:F6},\"z\":{3:F6},\"w\":{4:F6}," +
            "\"th\":{5:F3},\"br\":{6:F3},\"btn\":{7},\"rc\":{8}}}",
            987654321L, -0.012345, 0.678901, -0.5, 0.999, 1.0, 0.0, PadButtons.Y, 0);

        Assert.True(SensorLink.TryParseJson(line, out var sample, out var version));
        Assert.Equal(3, version);
        Assert.Equal(-0.012345, sample.Rotation.X, 6);
        Assert.Equal(1.0, sample.Throttle, 3);
        Assert.Equal(PadButtons.Y, sample.Buttons);
    }

    [Fact]
    public void Every_button_bit_is_distinct()
    {
        var all = new[]
        {
            PadButtons.A, PadButtons.B, PadButtons.X, PadButtons.Y,
            PadButtons.DpadUp, PadButtons.DpadDown, PadButtons.DpadLeft, PadButtons.DpadRight,
            PadButtons.Start, PadButtons.Back, PadButtons.LeftThumb, PadButtons.RightThumb,
            PadButtons.GearUp, PadButtons.GearDown, PadButtons.Horn, PadButtons.Handbrake
        };

        Assert.Equal(PadButtons.Count, all.Length);
        Assert.Equal(all.Length, all.Distinct().Count());
        foreach (var bit in all) Assert.Equal(0, bit & (bit - 1));   // exactly one bit set
    }

    [Fact]
    public void Describe_names_combined_buttons()
    {
        Assert.Equal("-", PadButtons.Describe(0));
        Assert.Equal("A", PadButtons.Describe(PadButtons.A));
        Assert.Equal("A+Y", PadButtons.Describe(PadButtons.A | PadButtons.Y));
    }
}
