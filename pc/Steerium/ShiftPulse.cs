namespace Steerium;

/// <summary>
/// Turns the phone's monotonic shift counter into a momentary button press.
///
/// Compares against the last value seen rather than testing for an increase, so a
/// phone-app restart (counter back to zero) still registers instead of wedging.
/// The first sample after connecting only adopts the counter â€” it never fires a
/// shift for history that happened before we were listening.
/// </summary>
public sealed class ShiftPulse
{
    private int _lastSeen;
    private bool _primed;
    private long _releaseAtMs;

    public bool Active { get; private set; }

    public int Fired { get; private set; }

    public void Reset()
    {
        _primed = false;
        Active = false;
        _releaseAtMs = 0;
    }

    /// <summary>Advance time without a new sample, so an active pulse still expires.</summary>
    public void Tick(long nowMs) => Active = nowMs < _releaseAtMs;

    public void Observe(int counter, long nowMs, int pulseMs)
    {
        if (!_primed)
        {
            _lastSeen = counter;
            _primed = true;
        }
        else if (counter != _lastSeen)
        {
            _lastSeen = counter;
            _releaseAtMs = nowMs + Math.Max(1, pulseMs);
            Fired++;
        }

        Active = nowMs < _releaseAtMs;
    }
}
