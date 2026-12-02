namespace Steerium;

/// <summary>
/// Bit layout the phone uses for its button cluster.
///
/// These are semantic, not XInput's own masks: the gear paddles stay separate so
/// they can be remapped from config without the phone knowing or caring which
/// Xbox button they end up as.
/// </summary>
public static class PadButtons
{
    public const int A = 1 << 0;
    public const int B = 1 << 1;
    public const int X = 1 << 2;
    public const int Y = 1 << 3;
    public const int DpadUp = 1 << 4;
    public const int DpadDown = 1 << 5;
    public const int DpadLeft = 1 << 6;
    public const int DpadRight = 1 << 7;
    public const int Start = 1 << 8;
    public const int Back = 1 << 9;
    public const int LeftThumb = 1 << 10;
    public const int RightThumb = 1 << 11;
    public const int GearUp = 1 << 12;
    public const int GearDown = 1 << 13;
    public const int Horn = 1 << 14;
    public const int Handbrake = 1 << 15;

    public const int Count = 16;

    public static string Describe(int bits)
    {
        if (bits == 0) return "-";

        var names = new List<string>();
        if ((bits & A) != 0) names.Add("A");
        if ((bits & B) != 0) names.Add("B");
        if ((bits & X) != 0) names.Add("X");
        if ((bits & Y) != 0) names.Add("Y");
        if ((bits & DpadUp) != 0) names.Add("Up");
        if ((bits & DpadDown) != 0) names.Add("Down");
        if ((bits & DpadLeft) != 0) names.Add("Left");
        if ((bits & DpadRight) != 0) names.Add("Right");
        if ((bits & Start) != 0) names.Add("Start");
        if ((bits & Back) != 0) names.Add("Back");
        if ((bits & LeftThumb) != 0) names.Add("LS");
        if ((bits & RightThumb) != 0) names.Add("RS");
        if ((bits & GearUp) != 0) names.Add("Gear+");
        if ((bits & GearDown) != 0) names.Add("Gear-");
        if ((bits & Horn) != 0) names.Add("Horn");
        if ((bits & Handbrake) != 0) names.Add("Hbrake");
        return string.Join("+", names);
    }
}

/// <summary>
/// Holds each button down for a minimum time.
///
/// A tap can be shorter than the game's own polling interval, so a button that is
/// only true for one or two frames can be missed entirely. This guarantees every
/// press survives long enough to be seen, without altering a genuine long hold.
/// </summary>
public sealed class ButtonLatch
{
    private readonly long[] _releaseAt = new long[PadButtons.Count];

    public int Held { get; private set; }

    public void Reset()
    {
        Array.Clear(_releaseAt);
        Held = 0;
    }

    public int Apply(int incoming, long nowMs, int minHoldMs)
    {
        var hold = Math.Max(0, minHoldMs);
        var result = 0;

        for (var i = 0; i < PadButtons.Count; i++)
        {
            var mask = 1 << i;

            if ((incoming & mask) != 0)
            {
                _releaseAt[i] = nowMs + hold;
                result |= mask;
            }
            else if (nowMs < _releaseAt[i])
            {
                result |= mask;
            }
        }

        Held = result;
        return result;
    }
}
