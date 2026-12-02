namespace Steerium;

public enum CruiseToggleResult
{
    Engaged,
    Disengaged,

    /// <summary>The pedal was at (or near) rest, so there was nothing worth locking.</summary>
    NoThrottle
}

/// <summary>
/// A throttle lock, standing in for the cruise control Forza does not have.
///
/// Tapping the phone's CRUISE button captures whatever throttle the pedal is
/// holding right now and keeps applying it, so your thumb can come off the strip
/// on a long straight and the car keeps pulling. Tap again to let go.
///
/// This is deliberately <em>not</em> a speed-hold. An earlier version was: it read
/// the car's speed from Forza's Data Out telemetry and ran a two-term controller
/// to sit on a target. That only works when telemetry is actually arriving, which
/// rules out a lot of setups, so this holds the one quantity we always know for
/// certain - the pedal position the driver themselves chose. The trade-off is
/// honest and worth stating: on flat road it holds speed closely, but there is no
/// speed feedback, so a climb bleeds speed and a descent gains it, exactly like a
/// motorcycle throttle lock rather than a car's cruise control.
/// </summary>
public sealed class CruiseControl
{
    public bool Engaged { get; private set; }

    /// <summary>Throttle fraction captured when the lock was engaged, 0-1.</summary>
    public double LockedThrottle { get; private set; }

    public void Reset()
    {
        Engaged = false;
        LockedThrottle = 0.0;
    }

    /// <summary>
    /// Handles one press of the CRUISE button - the caller has already turned the
    /// phone's monotonic counter into a single edge (see <see cref="ShiftPulse"/>).
    /// Toggles off if already engaged; otherwise locks the current pedal position.
    /// </summary>
    public CruiseToggleResult Toggle(double currentThrottle, SteeringConfig config)
    {
        if (Engaged)
        {
            Engaged = false;
            return CruiseToggleResult.Disengaged;
        }

        // Locking a released pedal would arm something that does nothing, and then
        // the next tap would read as "off" - two presses to get back to where you
        // started. Refusing outright is less confusing.
        if (currentThrottle < config.CruiseMinEngageThrottle) return CruiseToggleResult.NoThrottle;

        Engaged = true;
        LockedThrottle = Math.Clamp(currentThrottle, 0.0, 1.0);
        return CruiseToggleResult.Engaged;
    }

    /// <summary>
    /// The throttle the lock wants to apply this tick, or null if it is not
    /// currently driving the car - either not armed, or it just disengaged itself
    /// because the brake came down hard.
    /// </summary>
    public double? Update(double brake, SteeringConfig config)
    {
        if (!Engaged) return null;

        if (brake >= config.CruiseBrakeCutoff)
        {
            Engaged = false;
            return null;
        }

        // Any brake at all backs the lock off instantly, without giving up the
        // armed state - a light tap in traffic should not need re-engaging
        // afterwards, only a hard one (the check above) does.
        if (brake > 0.0) return 0.0;

        return LockedThrottle;
    }
}
