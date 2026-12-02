namespace Steerium;

/// <summary>
/// Where processed input goes. Two very different devices sit behind this:
///
///   ViGEm  a virtual Xbox 360 pad, seen through XInput. Universally recognised,
///          but games apply gamepad assists to it - the speed-sensitive steering
///          and soft-centre curve that <see cref="SpeedCompensation"/> exists to
///          undo. Triggers are 8-bit. Gives us rumble back.
///
///   vJoy   a virtual DirectInput device, which a game may treat as a wheel and so
///          skip those assists entirely. Axes are 16-bit, so pedals gain a lot of
///          resolution. No rumble: a DirectInput device receives force-feedback
///          effects instead, which this does not implement yet.
/// </summary>
public interface IPadOutput : IDisposable
{
    /// <summary>One line for the startup banner.</summary>
    string Describe();

    /// <summary>Low-frequency rumble motor the game asked for, 0-255. Zero if unsupported.</summary>
    byte LargeMotor { get; }

    /// <summary>High-frequency rumble motor, 0-255. Zero if unsupported.</summary>
    byte SmallMotor { get; }

    /// <summary>True when this backend can report rumble at all.</summary>
    bool SupportsRumble { get; }

    PadSnapshot SetState(double steering, double throttle, double brake, int buttons);

    void Center();
}
