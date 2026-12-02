namespace Steerium;

/// <summary>
/// The parts of a Forza "Data Out" frame we actually use.
///
/// Every field here lives in the base "Sled" block that all Forza layouts share,
/// so this holds across FM7, FH4 and FH5 and does not shift when a title appends
/// fields to the tail.
/// </summary>
public readonly record struct ForzaFrame(
    bool RaceOn,
    double SpeedMetresPerSecond,
    double RpmFraction,
    double MaxTyreSlip,
    double MaxSurfaceRumble,
    bool OnRumbleStrip)
{
    public double SpeedKph => SpeedMetresPerSecond * 3.6;

    public static ForzaFrame Empty => new(false, 0, 0, 0, 0, false);
}
