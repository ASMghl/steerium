namespace Steerium;

/// <summary>
/// Builds vibration from telemetry rather than from the pad's rumble motors.
///
/// Two reasons this exists. A vJoy device has no motors at all, so without this the
/// wheel backend would be silent. And even on ViGEm, telemetry is richer than what
/// the game hands a controller: instead of two opaque bytes we know the actual
/// engine load, per-wheel slip and road surface, so each can be shaped separately.
///
/// Three sources, mapped to what you actually feel:
///
///   engine   revs above a threshold, so it builds toward the limiter rather than
///            buzzing constantly at idle
///   slip     combined tyre slip - wheelspin under power, lockup under braking,
///            and the front tyres letting go mid-corner
///   surface  kerbs, gravel and rumble strips
///
/// Engine and surface are low-frequency and go to the large motor; slip is sharper
/// and goes to the small one. The phone mixes them, leading with the large.
/// </summary>
public static class TelemetryHaptics
{
    /// <summary>Motor pair, 0-255 each, in the same shape the pad would have given us.</summary>
    public static (byte Large, byte Small) Motors(ForzaFrame frame, SteeringConfig config)
    {
        // Nothing should buzz in a menu or on a results screen.
        if (!frame.RaceOn) return (0, 0);

        var engine = Engine(frame.RpmFraction, config.EngineHapticsThreshold) * config.EngineHaptics;
        var surface = Math.Clamp(frame.MaxSurfaceRumble, 0.0, 1.0) * config.SurfaceHaptics;
        var strip = frame.OnRumbleStrip ? config.SurfaceHaptics * 0.5 : 0.0;
        var slip = Slip(frame.MaxTyreSlip) * config.SlipHaptics;

        var large = Math.Clamp(engine + Math.Max(surface, strip), 0.0, 1.0);
        var small = Math.Clamp(slip, 0.0, 1.0);

        var scale = Math.Clamp(config.HapticsScale, 0.0, 2.0);
        return (Byte(large * scale), Byte(small * scale));
    }

    /// <summary>
    /// Zero below the threshold, then ramping to full at the limiter. Squared so it
    /// builds rather than switching on, which is what makes it feel like load.
    /// </summary>
    internal static double Engine(double rpmFraction, double threshold)
    {
        var start = Math.Clamp(threshold, 0.0, 0.98);
        var revs = Math.Clamp(rpmFraction, 0.0, 1.0);
        if (revs <= start) return 0.0;

        var above = (revs - start) / (1.0 - start);
        return above * above;
    }

    /// <summary>
    /// Tyre slip is unbounded and small values are just normal cornering, so this
    /// ignores the noise floor and saturates well before the extremes.
    /// </summary>
    internal static double Slip(double combinedSlip)
    {
        const double floor = 0.35;
        const double full = 1.6;

        var slip = Math.Abs(combinedSlip);
        if (double.IsNaN(slip) || slip <= floor) return 0.0;

        return Math.Clamp((slip - floor) / (full - floor), 0.0, 1.0);
    }

    private static byte Byte(double unit) =>
        (byte)Math.Round(Math.Clamp(unit, 0.0, 1.0) * 255.0);
}
