namespace Steerium;

/// <summary>
/// Easing for what the window <i>draws</i>, never for what the game receives.
///
/// The receiver publishes every sample (up to 240 Hz) and the window repaints at
/// roughly 60 Hz. Drawing the raw value makes a pedal bar stutter as samples land
/// between frames; easing the drawn value toward the latest sample makes it glide
/// without delaying anything that matters - the virtual controller never sees this
/// number, so it adds no steering latency.
/// </summary>
public static class VisualSmoothing
{
    /// <summary>
    /// Moves <paramref name="current"/> toward <paramref name="target"/> by an
    /// exponential approach, independent of the frame rate: the same wall-clock
    /// time covers the same fraction of the gap whether the window ticks at 30 or
    /// 144 Hz. Never overshoots, and snaps once within a visually-zero distance so
    /// a bar settles at exactly 0 rather than creeping forever.
    /// </summary>
    /// <param name="ratePerSecond">
    /// Higher is snappier. 18 closes ~90% of a gap in about 130 ms.
    /// </param>
    public static double Approach(double current, double target, double dtSeconds, double ratePerSecond = 18.0)
    {
        if (dtSeconds <= 0 || ratePerSecond <= 0) return current;

        var k = 1.0 - Math.Exp(-ratePerSecond * dtSeconds);
        var next = current + (target - current) * k;

        return Math.Abs(target - next) < 0.0005 ? target : next;
    }
}
