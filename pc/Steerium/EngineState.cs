namespace Steerium;

/// <summary>
/// The live picture of a running session, published by the receiver loop and read
/// by whatever is displaying it.
///
/// Deliberately a snapshot of plain fields rather than an event stream: the loop
/// runs at the phone's sample rate and a UI only ever wants "what is true now", so
/// pushing every frame through events would be a lot of allocation and marshalling
/// to render values that are stale by the time they land. The console renderer and
/// the WPF window both poll this at their own comfortable rate instead.
///
/// Every field is written by the receiver thread and read by others, so each is
/// volatile or an atomic type. Doubles cannot be volatile in C#, so they are held
/// as their bit patterns behind <see cref="Interlocked"/> - the values are
/// independent gauges, and no reader needs several of them to agree with each
/// other, so per-field atomicity is enough and a lock would only add contention on
/// the hot path.
/// </summary>
public sealed class EngineState
{
    private long _steering, _throttle, _brake, _lockedThrottle, _hz, _rangeDegrees, _driftDegrees;

    private static double Read(ref long slot) => BitConverter.Int64BitsToDouble(Interlocked.Read(ref slot));
    private static void Write(ref long slot, double value) =>
        Interlocked.Exchange(ref slot, BitConverter.DoubleToInt64Bits(value));

    /// <summary>Whether the receiver loop is running at all, as opposed to a live phone.</summary>
    public volatile bool Running;

    /// <summary>A phone is connected and sending samples.</summary>
    public volatile bool Connected;

    /// <summary>Connected, but nothing has arrived recently enough to trust.</summary>
    public volatile bool SignalLost;

    public volatile bool ThrottleLockEngaged;

    /// <summary>Held button bits, in <see cref="PadButtons"/> layout.</summary>
    public volatile int Buttons;

    /// <summary>
    /// Set by a host to ask for a recentre; the receiver clears it once done.
    ///
    /// A flag the loop drains rather than a method it exposes, because recentring
    /// has to happen between frames on the receiver's own thread - calling into
    /// the pipeline from the UI thread would race the update it is midway through.
    /// </summary>
    public volatile bool RecenterRequested;

    /// <summary>Last thing that went wrong, or null. Sticky: cleared only on a fresh connect.</summary>
    public volatile string? LastError;

    /// <summary>What the virtual controller is, once created ("Xbox 360 pad", a vJoy device...).</summary>
    public volatile string? PadDescription;

    /// <summary>Where the receiver is listening or connecting.</summary>
    public volatile string? Endpoint;

    /// <summary>Steering as the game sees it, -1 (full left) to +1 (full right).</summary>
    public double Steering { get => Read(ref _steering); set => Write(ref _steering, value); }

    /// <summary>Steering in degrees of wheel rotation, signed. Drives the on-screen wheel.</summary>
    public double SteeringDegrees { get => Read(ref _rangeDegrees); set => Write(ref _rangeDegrees, value); }

    public double Throttle { get => Read(ref _throttle); set => Write(ref _throttle, value); }
    public double Brake { get => Read(ref _brake); set => Write(ref _brake, value); }

    /// <summary>Throttle the lock is holding, 0-1. Only meaningful while engaged.</summary>
    public double LockedThrottle { get => Read(ref _lockedThrottle); set => Write(ref _lockedThrottle, value); }

    /// <summary>Samples per second arriving from the phone.</summary>
    public double Hz { get => Read(ref _hz); set => Write(ref _hz, value); }

    /// <summary>Accumulated auto-recentre correction, in degrees.</summary>
    public double DriftDegrees { get => Read(ref _driftDegrees); set => Write(ref _driftDegrees, value); }

    /// <summary>Back to the "nothing is happening" picture, without clearing the error.</summary>
    public void ClearLive()
    {
        Connected = false;
        SignalLost = false;
        ThrottleLockEngaged = false;
        Buttons = 0;
        Steering = 0;
        SteeringDegrees = 0;
        Throttle = 0;
        Brake = 0;
        LockedThrottle = 0;
        Hz = 0;
    }
}
