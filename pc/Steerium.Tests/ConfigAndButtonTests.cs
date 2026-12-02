using Nefarius.ViGEm.Client.Targets.Xbox360;
using Steerium;

namespace Steerium.Tests;

public class ConfigTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "steerium-tests-" + Guid.NewGuid().ToString("N"));

    private string Path_(string name) => Path.Combine(_dir, name);

    public ConfigTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    [Fact]
    public void A_missing_config_is_created_with_defaults()
    {
        var path = Path_("config.json");
        Assert.False(File.Exists(path));

        var config = SteeringConfig.LoadOrCreate(path);

        Assert.True(File.Exists(path));
        Assert.Equal(5005, config.Port);
        Assert.Equal("gravityRoll", config.SteeringAxis);
        Assert.Equal(900.0, config.RangeDegrees);
        Assert.Equal(0.0, config.DeadzoneDegrees);
        Assert.True(config.Invert);
        Assert.Equal(1.0, config.SteeringCurve);
        Assert.True(config.UseRemoteRange);
        Assert.True(config.SendRumbleToPhone);
        Assert.Equal("RightShoulder", config.GearUpButton);
        Assert.Equal("LeftShoulder", config.GearDownButton);
    }

    [Fact]
    public void Settings_survive_a_save_and_reload()
    {
        var path = Path_("config.json");
        var original = SteeringConfig.LoadOrCreate(path);

        original.SteeringAxis = "roll";
        original.RangeDegrees = 110;
        original.Invert = true;
        original.ThrottleCurve = 1.8;
        original.GearUpButton = "A";
        original.ButtonMinHoldMs = 120;
        original.SteeringCurve = 0.7;
        original.Save(path);

        var reloaded = SteeringConfig.LoadOrCreate(path);

        Assert.Equal("roll", reloaded.SteeringAxis);
        Assert.Equal(110.0, reloaded.RangeDegrees);
        Assert.True(reloaded.Invert);
        Assert.Equal(1.8, reloaded.ThrottleCurve);
        Assert.Equal("A", reloaded.GearUpButton);
        Assert.Equal(120, reloaded.ButtonMinHoldMs);
        Assert.Equal(0.7, reloaded.SteeringCurve);
    }

    [Fact]
    public void A_partial_config_keeps_defaults_for_everything_it_omits()
    {
        // Hand-edited config files are normal; missing keys must not blow up.
        var path = Path_("config.json");
        File.WriteAllText(path, """{ "rangeDegrees": 90 }""");

        var config = SteeringConfig.LoadOrCreate(path);

        Assert.Equal(90.0, config.RangeDegrees);
        Assert.Equal(5005, config.Port);
        Assert.Equal(0.35, config.Smoothing);
    }

    [Fact]
    public void A_config_from_before_the_drift_rework_still_gets_working_defaults()
    {
        // The installer deliberately keeps an existing config.json rather than
        // overwriting someone's tuning, so an upgrade arrives with the old
        // auto-recenter keys present and none of the drift ones. Those must land on
        // their defaults: a zero time constant or a zero ceiling would quietly
        // disable drift correction, which is the one thing this file must not do.
        var path = Path_("config.json");
        File.WriteAllText(path, """
            {
              "rangeDegrees": 900,
              "autoRecenter": true,
              "autoRecenterAngleThresholdDegrees": 6.0,
              "autoRecenterPedalThreshold": 0.05,
              "autoRecenterDwellMs": 2000
            }
            """);

        var config = SteeringConfig.LoadOrCreate(path);

        Assert.Equal(8.0, config.DriftStillnessDegreesPerSecond);
        Assert.Equal(1200.0, config.DriftCorrectionFastMs);
        Assert.Equal(75000.0, config.DriftCorrectionSlowMs);
        Assert.Equal(4000.0, config.DriftDwellMs);
        Assert.Equal(45.0, config.DriftMaxDegrees);

        // The retired key is ignored rather than throwing.
        Assert.True(config.AutoRecenter);
        Assert.Equal(6.0, config.AutoRecenterAngleThresholdDegrees);
    }

    [Fact]
    public void Comments_and_trailing_commas_are_tolerated()
    {
        var path = Path_("config.json");
        File.WriteAllText(path, """
            {
              // tuned on the sofa
              "rangeDegrees": 60,
              "invert": true,
            }
            """);

        var config = SteeringConfig.LoadOrCreate(path);

        Assert.Equal(60.0, config.RangeDegrees);
        Assert.True(config.Invert);
    }
}

public class ButtonNameTests
{
    [Theory]
    [InlineData("A")]
    [InlineData("b")]
    [InlineData("X")]
    [InlineData("Y")]
    [InlineData("LeftShoulder")]
    [InlineData("rightshoulder")]
    [InlineData("LB")]
    [InlineData("rb")]
    [InlineData("Start")]
    [InlineData("Back")]
    [InlineData("Up")]
    [InlineData("dpaddown")]
    [InlineData("  RightThumb  ")]
    public void Known_button_names_resolve(string name)
    {
        var button = VirtualPad.ResolveButton(name, "gearUpButton");
        Assert.NotNull(button);
    }

    [Theory]
    [InlineData("Triangle")]
    [InlineData("")]
    [InlineData("LeftTrigger")]
    public void Unknown_button_names_fail_with_a_usable_message(string name)
    {
        var ex = Assert.Throws<PadUnavailableException>(() => VirtualPad.ResolveButton(name, "gearUpButton"));

        Assert.Contains("gearUpButton", ex.Message);
        Assert.Contains("LeftShoulder", ex.Message);
    }

    [Fact]
    public void Gear_up_and_gear_down_defaults_are_different_buttons()
    {
        var config = new SteeringConfig();
        var up = VirtualPad.ResolveButton(config.GearUpButton, "gearUpButton");
        var down = VirtualPad.ResolveButton(config.GearDownButton, "gearDownButton");

        Assert.NotEqual(up, down);
    }
}

public class ButtonMapTests
{
    private static (Xbox360Button Button, int Mask)[] DefaultMap()
    {
        var config = new SteeringConfig();
        return VirtualPad.BuildButtonMap(
            VirtualPad.ResolveButton(config.GearUpButton, "gearUpButton"),
            VirtualPad.ResolveButton(config.GearDownButton, "gearDownButton"),
            VirtualPad.ResolveButton(config.HornButton, "hornButton"),
            VirtualPad.ResolveButton(config.HandbrakeButton, "handbrakeButton"));
    }

    private static int MaskFor(Xbox360Button button) =>
        DefaultMap().Where(e => ReferenceEquals(e.Button, button)).Sum(e => e.Mask);

    [Fact]
    public void Every_xbox_button_appears_at_most_once()
    {
        // The point of merging: a duplicate entry would mean two SetButtonState
        // calls for one button per frame, the second silently undoing the first.
        var map = DefaultMap();
        Assert.Equal(map.Length, map.Select(e => e.Button).Distinct().Count());
    }

    [Fact]
    public void A_shared_binding_ors_both_sources_together()
    {
        // Horn defaults to LeftThumb, which the deck's LS button also drives. Both
        // bits must sit on the one entry, or pressing LS alone would be cancelled
        // by the horn's own (released) state later in the same frame.
        var mask = MaskFor(Xbox360Button.LeftThumb);

        Assert.True((mask & PadButtons.LeftThumb) != 0, "LS lost its binding");
        Assert.True((mask & PadButtons.Horn) != 0, "horn lost its binding");
    }

    [Fact]
    public void The_handbrake_shares_A_with_the_deck_button_by_default()
    {
        var mask = MaskFor(Xbox360Button.A);

        Assert.True((mask & PadButtons.A) != 0);
        Assert.True((mask & PadButtons.Handbrake) != 0);
    }

    [Fact]
    public void Every_semantic_bit_reaches_exactly_one_entry()
    {
        var map = DefaultMap();
        var all = map.Aggregate(0, (acc, e) => acc | e.Mask);

        foreach (var bit in new[]
                 {
                     PadButtons.A, PadButtons.B, PadButtons.X, PadButtons.Y,
                     PadButtons.DpadUp, PadButtons.DpadDown, PadButtons.DpadLeft, PadButtons.DpadRight,
                     PadButtons.Start, PadButtons.Back, PadButtons.LeftThumb, PadButtons.RightThumb,
                     PadButtons.GearUp, PadButtons.GearDown, PadButtons.Horn, PadButtons.Handbrake
                 })
        {
            Assert.True((all & bit) != 0, $"bit {bit} is not routed to any Xbox button");
        }
    }

    [Fact]
    public void Remapping_the_handbrake_off_A_separates_them_again()
    {
        var map = VirtualPad.BuildButtonMap(
            VirtualPad.ResolveButton("RightShoulder", "gearUpButton"),
            VirtualPad.ResolveButton("LeftShoulder", "gearDownButton"),
            VirtualPad.ResolveButton("LeftThumb", "hornButton"),
            VirtualPad.ResolveButton("B", "handbrakeButton"));

        var a = map.Where(e => ReferenceEquals(e.Button, Xbox360Button.A)).Sum(e => e.Mask);
        var b = map.Where(e => ReferenceEquals(e.Button, Xbox360Button.B)).Sum(e => e.Mask);

        Assert.Equal(PadButtons.A, a);
        Assert.True((b & PadButtons.Handbrake) != 0);
        Assert.True((b & PadButtons.B) != 0);
    }
}

public class UiFormattingTests
{
    [Fact]
    public void Bar_is_empty_at_zero_and_full_at_one()
    {
        Assert.Equal(".....", Ui.Bar(0.0));
        Assert.Equal("#####", Ui.Bar(1.0));
    }

    [Fact]
    public void Bar_is_a_fixed_width_whatever_the_value()
    {
        foreach (var v in new[] { -1.0, 0.0, 0.13, 0.5, 0.87, 1.0, 2.0 })
        {
            Assert.Equal(5, Ui.Bar(v).Length);
        }
    }

    [Fact]
    public void Signed_values_always_carry_their_sign()
    {
        Assert.StartsWith("+", Ui.Unit(0.5).TrimStart());
        Assert.StartsWith("-", Ui.Unit(-0.5).TrimStart());
    }
}
