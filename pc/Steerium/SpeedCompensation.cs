namespace Steerium;

/// <summary>
/// Cancels the game's speed-sensitive steering.
///
/// Forza shrinks how much steering lock a given stick deflection buys as speed
/// rises - good for a thumbstick, wrong for a wheel, and the reason the same phone
/// angle turns the car sharply when parked and barely at all at 100 km/h.
///
/// Since we cannot switch that off from outside, we invert it: multiply our output
/// by a gain that grows with speed, so that
///
///     stickOut x gameGain(v)  ~  constant
///
/// Compensation cannot exceed full stick. Past the speed where the gain would push
/// us beyond 1.0 the car simply will not turn any harder, which is the game's own
/// limit rather than something this can fix.
/// </summary>
public static class SpeedCompensation
{
    /// <summary>Fraction of the available headroom that stays perfectly linear.</summary>
    private const double Knee = 0.75;

    /// <summary>
    /// Output multiplier for a given speed.
    ///
    /// Forza's reduction is close to 1 / (1 + v/v0), whose inverse is linear in
    /// speed - so for most of the range this *is* that straight line, giving exact
    /// cancellation rather than an approximation.
    ///
    /// Only the last quarter of the available headroom is rounded off, easing into
    /// <paramref name="maxGain"/> instead of striking a hard clamp. A clamp would
    /// put a corner in the response: cross it mid-corner and the steering ratio
    /// changes abruptly under your hands. The two halves meet with matching value
    /// and matching slope, so there is no kink at the join either.
    ///
    /// Returns 1.0 (no change) when disabled, stopped, or given a bad reading.
    /// </summary>
    public static double Gain(double speedKph, double strength, double maxGain)
    {
        if (strength <= 0) return 1.0;
        if (double.IsNaN(speedKph) || speedKph <= 0) return 1.0;

        var headroom = Math.Max(1.0, maxGain) - 1.0;
        if (headroom <= 0) return 1.0;

        // Extra gain the exact inverse asks for, as a fraction of what we have.
        var wanted = strength * speedKph / 100.0;
        var fraction = wanted / headroom;

        // tanh is scaled so its slope at the join is exactly 1, matching the line.
        var shaped = fraction <= Knee
            ? fraction
            : Knee + (1.0 - Knee) * Math.Tanh((fraction - Knee) / (1.0 - Knee));

        return 1.0 + headroom * shaped;
    }
}

/// <summary>
/// Eases the speed gain toward its target instead of stepping to it.
///
/// Telemetry arrives in bursts and can stop entirely when you pause or leave a
/// race. Without this, the gain would jump the instant a packet landed or went
/// stale - and a sudden change in steering ratio is a sudden change in how far the
/// car is turning, which is exactly the sort of thing that puts you into a wall.
///
/// The smoothing is expressed as a time constant rather than a per-frame factor,
/// so it behaves identically whether samples arrive at 50 Hz or 240 Hz.
/// </summary>
public sealed class SpeedGainSmoother
{
    private double _gain = 1.0;
    private long _lastMs = -1;

    public double Gain => _gain;

    public void Reset()
    {
        _gain = 1.0;
        _lastMs = -1;
    }

    public double Update(double target, long nowMs, double timeConstantMs)
    {
        if (_lastMs < 0)
        {
            _lastMs = nowMs;
            return _gain;
        }

        // A long gap means we were stalled, not that the gain should leap.
        var dt = Math.Clamp(nowMs - _lastMs, 0, 250);
        _lastMs = nowMs;

        var tau = Math.Max(1.0, timeConstantMs);
        var alpha = 1.0 - Math.Exp(-dt / tau);

        _gain += alpha * (target - _gain);
        return _gain;
    }
}
