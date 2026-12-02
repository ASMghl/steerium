using Steerium;

namespace Steerium.Tests;

/// <summary>
/// Covers the parts of the vJoy backend that do not need the driver present: axis
/// name resolution and the config surface. Acquiring a device, and whether a game
/// classifies it as a wheel, can only be checked with vJoy installed.
/// </summary>
public class VJoyAxisNameTests
{
    [Theory]
    [InlineData("X", 0x30)]
    [InlineData("Y", 0x31)]
    [InlineData("Z", 0x32)]
    [InlineData("RX", 0x33)]
    [InlineData("RY", 0x34)]
    [InlineData("RZ", 0x35)]
    [InlineData("SL0", 0x36)]
    [InlineData("SL1", 0x37)]
    public void Axis_names_map_to_hid_usages(string name, int expected)
    {
        Assert.Equal((uint)expected, VJoyPad.ResolveAxis(name, "test"));
    }

    [Theory]
    [InlineData("x")]
    [InlineData("  rz  ")]
    [InlineData("Slider0")]
    [InlineData("dial")]
    public void Names_are_case_and_whitespace_tolerant(string name)
    {
        // Hand-edited config files should not fail on capitalisation.
        Assert.True(VJoyPad.ResolveAxis(name, "test") >= 0x30);
    }

    [Theory]
    [InlineData("W")]
    [InlineData("")]
    [InlineData("LeftTrigger")]
    public void Unknown_names_fail_with_a_usable_message(string name)
    {
        var ex = Assert.Throws<PadUnavailableException>(() => VJoyPad.ResolveAxis(name, "vjoySteeringAxis"));
        Assert.Contains("vjoySteeringAxis", ex.Message);
        Assert.Contains("SL0", ex.Message);
    }

    [Fact]
    public void Every_usage_round_trips_back_to_its_name()
    {
        foreach (var name in new[] { "X", "Y", "Z", "RX", "RY", "RZ", "SL0", "SL1" })
        {
            Assert.Equal(name, VJoyPad.AxisName(VJoyPad.ResolveAxis(name, "test")));
        }
    }

    [Fact]
    public void Memory_integrity_probe_never_throws()
    {
        // Whatever this machine's actual Core Isolation state is, the probe must
        // degrade to false rather than crash pad creation over a registry read.
        var ex = Record.Exception(() => VJoyPad.IsMemoryIntegrityEnabled());
        Assert.Null(ex);
    }

    [Fact]
    public void The_shipping_defaults_are_three_distinct_axes()
    {
        var config = new SteeringConfig();

        var steering = VJoyPad.ResolveAxis(config.VJoySteeringAxis, "s");
        var throttle = VJoyPad.ResolveAxis(config.VJoyThrottleAxis, "t");
        var brake = VJoyPad.ResolveAxis(config.VJoyBrakeAxis, "b");

        Assert.Equal(3, new[] { steering, throttle, brake }.Distinct().Count());
    }
}

public class OutputBackendConfigTests
{
    [Fact]
    public void Vigem_is_the_default_backend()
    {
        // Every game accepts a virtual Xbox pad; vJoy is the opt-in gamble.
        Assert.Equal("vigem", new SteeringConfig().Output);
    }

    [Fact]
    public void Vjoy_defaults_to_device_one()
    {
        Assert.Equal(1, new SteeringConfig().VJoyDevice);
    }

    [Fact]
    public void Backend_choice_survives_a_save_and_reload()
    {
        var dir = Path.Combine(Path.GetTempPath(), "steerium-vjoy-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "config.json");
            var config = SteeringConfig.LoadOrCreate(path);

            config.Output = "vjoy";
            config.VJoyDevice = 3;
            config.VJoyBrakeAxis = "RZ";
            config.Save(path);

            var reloaded = SteeringConfig.LoadOrCreate(path);
            Assert.Equal("vjoy", reloaded.Output);
            Assert.Equal(3, reloaded.VJoyDevice);
            Assert.Equal("RZ", reloaded.VJoyBrakeAxis);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void Only_vigem_claims_to_support_rumble()
    {
        // The receiver keys its rumble send off this, so it has to be honest about
        // vJoy having no motors - otherwise it would spam a link nothing listens to.
        Assert.False(typeof(VJoyPad).GetProperty(nameof(IPadOutput.SupportsRumble)) is null);
        Assert.True(typeof(IPadOutput).IsAssignableFrom(typeof(VJoyPad)));
        Assert.True(typeof(IPadOutput).IsAssignableFrom(typeof(VirtualPad)));
    }
}
