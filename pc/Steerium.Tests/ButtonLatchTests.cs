using Steerium;

namespace Steerium.Tests;

public class ButtonLatchTests
{
    [Fact]
    public void Nothing_held_gives_nothing_out()
    {
        var latch = new ButtonLatch();
        Assert.Equal(0, latch.Apply(0, 1000, 60));
    }

    [Fact]
    public void A_held_button_passes_straight_through()
    {
        var latch = new ButtonLatch();
        Assert.Equal(PadButtons.A, latch.Apply(PadButtons.A, 1000, 60));
    }

    [Fact]
    public void A_tap_shorter_than_the_minimum_is_stretched()
    {
        // The whole point: a game polling every 16 ms can miss a 5 ms press.
        var latch = new ButtonLatch();
        latch.Apply(PadButtons.GearUp, 1000, 60);

        Assert.Equal(PadButtons.GearUp, latch.Apply(0, 1005, 60));
        Assert.Equal(PadButtons.GearUp, latch.Apply(0, 1059, 60));
        Assert.Equal(0, latch.Apply(0, 1060, 60));
    }

    [Fact]
    public void A_long_hold_is_not_cut_short()
    {
        var latch = new ButtonLatch();
        for (var t = 1000; t < 2000; t += 20)
        {
            Assert.Equal(PadButtons.B, latch.Apply(PadButtons.B, t, 60));
        }

        // Released at 2000, so it should still be held until 2060.
        Assert.Equal(PadButtons.B, latch.Apply(0, 2030, 60));
        Assert.Equal(0, latch.Apply(0, 2100, 60));
    }

    [Fact]
    public void Buttons_are_latched_independently()
    {
        var latch = new ButtonLatch();
        latch.Apply(PadButtons.A, 1000, 60);
        latch.Apply(PadButtons.Y, 1040, 60);

        // A expires at 1060, Y at 1100.
        var atA = latch.Apply(0, 1070, 60);
        Assert.Equal(0, atA & PadButtons.A);
        Assert.Equal(PadButtons.Y, atA & PadButtons.Y);

        Assert.Equal(0, latch.Apply(0, 1110, 60));
    }

    [Fact]
    public void Several_buttons_at_once_all_survive()
    {
        var latch = new ButtonLatch();
        var combo = PadButtons.A | PadButtons.DpadLeft | PadButtons.Start;

        Assert.Equal(combo, latch.Apply(combo, 1000, 60));
        Assert.Equal(combo, latch.Apply(0, 1030, 60));
    }

    [Fact]
    public void Reset_drops_everything_immediately()
    {
        var latch = new ButtonLatch();
        latch.Apply(PadButtons.GearDown, 1000, 500);
        Assert.NotEqual(0, latch.Held);

        latch.Reset();
        Assert.Equal(0, latch.Held);
        Assert.Equal(0, latch.Apply(0, 1010, 500));
    }

    [Fact]
    public void A_zero_minimum_hold_still_reports_a_live_press()
    {
        var latch = new ButtonLatch();
        Assert.Equal(PadButtons.X, latch.Apply(PadButtons.X, 1000, 0));
        Assert.Equal(0, latch.Apply(0, 1000, 0));
    }

    [Fact]
    public void Re_pressing_within_the_window_extends_the_hold()
    {
        var latch = new ButtonLatch();
        latch.Apply(PadButtons.A, 1000, 60);
        latch.Apply(PadButtons.A, 1050, 60);

        Assert.Equal(PadButtons.A, latch.Apply(0, 1100, 60));
        Assert.Equal(0, latch.Apply(0, 1111, 60));
    }
}
