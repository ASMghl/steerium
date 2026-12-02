namespace Steerium;

public readonly record struct AngleSet(
    double TwistX,
    double TwistY,
    double TwistZ,
    double Roll,
    double Pitch,
    double Yaw)
{
    public double Select(string axis) => axis.Trim().ToLowerInvariant() switch
    {
        "twistx" => TwistX,
        "twisty" => TwistY,
        "twistz" => TwistZ,
        "roll" or "eulerroll" => Roll,
        "pitch" or "eulerpitch" => Pitch,
        "yaw" or "euleryaw" => Yaw,
        _ => TwistZ
    };
}

public sealed class SteeringPipeline
{
    public static readonly string[] AxisNames =
        ["gravityRoll", "twistZ", "twistY", "twistX", "roll", "pitch", "yaw"];

    private const double Rad2Deg = 180.0 / Math.PI;

    /// <summary>
    /// Below this, the device's twist axis is close enough to parallel with gravity
    /// (phone held near screen-flat) that gravityRoll's atan2 is chasing noise
    /// rather than measuring anything - roughly within 8.6 degrees of straight up or
    /// down. Not a real driving grip, so Update freezes the reading there instead of
    /// trusting it.
    /// </summary>
    private const double MinGravityConfidence = 0.15;

    private readonly SteeringConfig _config;

    private readonly AngleUnwrapper _unwrapper = new();
    private readonly DriftCompensator _drift = new();

    /// <summary>Current drift correction in degrees, for the status readout.</summary>
    public double DriftBias => _drift.Bias;

    private Quat _reference = new(0, 0, 0, 1);
    private bool _hasReference;
    private double _rollReference;
    private double _lastGravityRoll;
    private double _smoothed;
    private double _throttle;
    private double _brake;

    public SteeringPipeline(SteeringConfig config) => _config = config;

    /// <summary>
    /// Steering range sent live by the phone's settings slider. Null falls back to
    /// the config file's value. Lock-to-lock, like a real wheel is quoted.
    /// </summary>
    public double? RangeOverride { get; set; }

    private double EffectiveRange => RangeOverride ?? _config.RangeDegrees;

    /// <summary>
    /// Full lock in one direction. The configured range is lock-to-lock - a "900
    /// degree wheel" turns 450 each way - so half of it is the end stop, and the
    /// value the axis mapping actually scales against.
    /// </summary>
    private double FullLock => Math.Max(5.0, EffectiveRange / 2.0);

    /// <summary>
    /// Output multiplier cancelling the game's speed-sensitive steering. 1.0 leaves
    /// the mapping untouched; see <see cref="SpeedCompensation"/>.
    /// </summary>
    public double SpeedGain { get; set; } = 1.0;

    public AngleSet Angles { get; private set; }

    /// <summary>
    /// Live gravity-roll reading relative to the calibrated centre, shown on the
    /// probe display alongside the legacy axes for comparison regardless of which
    /// one is actually selected for steering.
    /// </summary>
    public double GravityRollDegrees { get; private set; }

    /// <summary>
    /// The sensor's own reading, before <see cref="SteeringConfig.Invert"/>. This is
    /// the physical angle the phone is at, which is what the axis tuning and the
    /// tests are written against.
    /// </summary>
    public double AngleDegrees { get; private set; }

    /// <summary>
    /// Where the virtual wheel actually is - <see cref="AngleDegrees"/> with Invert
    /// applied, so it always agrees in sign with <see cref="Output"/>.
    ///
    /// This is the one to show a user. Anything drawing a wheel from
    /// <see cref="AngleDegrees"/> instead disagrees with the game whenever Invert is
    /// on, which it is by default: the on-screen wheel turned left while the car
    /// turned right, for every single user, until this existed.
    /// </summary>
    public double WheelDegrees { get; private set; }

    public double Raw { get; private set; }
    public double Output => _smoothed;
    public bool Calibrated => _hasReference;

    /// <summary>Processed pedal values, 0..1, ready to scale into the triggers.</summary>
    public double Throttle => _throttle;
    public double Brake => _brake;

    /// <summary>The next incoming sample becomes the new straight-ahead reference.</summary>
    public void Recenter()
    {
        _hasReference = false;

        // Accumulated turns are measured from the old centre, so they are
        // meaningless against a new one - carrying them over would offset the
        // wheel by however far it had been wound at the moment you recentred.
        _unwrapper.Reset();

        // Likewise the drift estimate: recentring makes it zero by definition.
        _drift.Reset();
    }

    public void Reset()
    {
        _hasReference = false;
        _rollReference = 0;
        _lastGravityRoll = 0;
        _unwrapper.Reset();
        _drift.Reset();
        _smoothed = 0;
        _throttle = 0;
        _brake = 0;
        Raw = 0;
        AngleDegrees = 0;
        WheelDegrees = 0;
        Angles = default;
        GravityRollDegrees = 0;
    }

    public void CenterOutput()
    {
        _smoothed = 0;
        _throttle = 0;
        _brake = 0;
        Raw = 0;
    }

    /// <summary>Convenience overload for callers with no clock of their own.</summary>
    public void Update(Sample sample) => Update(sample, Environment.TickCount64);

    public void Update(Sample sample, long nowMs)
    {
        // Pedals first: drift correction reads them, and this frame's values are a
        // better answer than the previous frame's.
        UpdatePedals(sample.Throttle, sample.Brake);
        UpdateSteering(sample.Rotation, nowMs);
    }

    private void UpdatePedals(double throttle, double brake)
    {
        var alpha = Math.Clamp(_config.PedalSmoothing, 0.01, 1.0);
        var deadzone = Math.Clamp(_config.PedalDeadzone, 0.0, 0.9);

        var targetThrottle = MapPedal(throttle, deadzone, _config.ThrottleCurve);
        var targetBrake = MapPedal(brake, deadzone, _config.BrakeCurve);

        _throttle += alpha * (targetThrottle - _throttle);
        _brake += alpha * (targetBrake - _brake);
    }

    internal static double MapPedal(double raw, double deadzone, double curve)
    {
        var value = Math.Clamp(raw, 0.0, 1.0);
        if (value <= deadzone) return 0.0;

        var scaled = (value - deadzone) / (1.0 - deadzone);
        var gamma = Math.Clamp(curve, 0.2, 5.0);
        return Math.Clamp(Math.Pow(scaled, gamma), 0.0, 1.0);
    }

    private void UpdateSteering(Quat sample, long nowMs)
    {
        var q = Normalize(sample);

        // Gravity-roll is computed from the raw sample, not from a delta against a
        // captured reference: it never looks at the past, only at where "down"
        // currently falls relative to the device's own axes. See GravityRoll.
        var gravityRollRaw = GravityRoll(q, out var confidence);
        double gravityRoll;
        if (!_hasReference)
        {
            // Nothing to hold yet - this sample's reading is the best available,
            // however confident it is.
            gravityRoll = gravityRollRaw;
        }
        else
        {
            gravityRoll = confidence >= MinGravityConfidence ? gravityRollRaw : _lastGravityRoll;
        }
        _lastGravityRoll = gravityRoll;

        if (!_hasReference)
        {
            _reference = q;
            _rollReference = gravityRoll;
            _hasReference = true;
        }

        var delta = Multiply(Conjugate(_reference), q);

        // A quaternion and its negation are the same rotation; pick the short way round
        // so the twist angle stays continuous through zero.
        if (delta.W < 0) delta = new Quat(-delta.X, -delta.Y, -delta.Z, -delta.W);

        Angles = ComputeAngles(delta);
        GravityRollDegrees = Wrap(gravityRoll - _rollReference);

        // Angles are wrapped to +/-180 because that is all an orientation can say.
        // Unwrapping accumulates the frame-to-frame deltas instead, so a 900 degree
        // wheel keeps reading past a half turn rather than flipping sign. Full lock
        // doubles as the end stop.
        var fullLock = FullLock;
        // A hand-edited config.json can carry an explicit JSON null here even though
        // the property itself is non-nullable, so fall back to the shipped default
        // rather than letting AngleSet.Select throw on it.
        var axis = _config.SteeringAxis ?? "gravityRoll";
        var source = string.Equals(axis.Trim(), "gravityroll", StringComparison.OrdinalIgnoreCase)
            ? GravityRollDegrees
            : Angles.Select(axis);
        var unwrapped = _unwrapper.Update(source, fullLock);

        // The sensor's idea of straight-ahead wanders over a session, so subtract a
        // continuously-maintained estimate of how far it has moved. Correcting here,
        // before the axis mapping, means the end stops stay symmetric about the
        // corrected centre rather than about a stale one.
        AngleDegrees = Math.Clamp(
            _drift.Correct(unwrapped, _throttle, _brake, nowMs, _config), -fullLock, fullLock);

        var angle = _config.Invert ? -AngleDegrees : AngleDegrees;
        WheelDegrees = angle;
        Raw = MapToAxis(angle, fullLock, _config.DeadzoneDegrees, _config.SteeringCurve, SpeedGain);

        var alpha = Math.Clamp(_config.Smoothing, 0.01, 1.0);
        _smoothed += alpha * (Raw - _smoothed);
    }

    public static string NextAxis(string current)
    {
        var index = Array.FindIndex(AxisNames, n => n.Equals(current, StringComparison.OrdinalIgnoreCase));
        return AxisNames[(index + 1) % AxisNames.Length];
    }

    internal static AngleSet ComputeAngles(Quat d)
    {
        var sinPitch = Math.Clamp(2.0 * (d.W * d.Y - d.Z * d.X), -1.0, 1.0);

        return new AngleSet(
            TwistX: Wrap(2.0 * Math.Atan2(d.X, d.W) * Rad2Deg),
            TwistY: Wrap(2.0 * Math.Atan2(d.Y, d.W) * Rad2Deg),
            TwistZ: Wrap(2.0 * Math.Atan2(d.Z, d.W) * Rad2Deg),
            Roll: Math.Atan2(2.0 * (d.W * d.X + d.Y * d.Z), 1.0 - 2.0 * (d.X * d.X + d.Y * d.Y)) * Rad2Deg,
            Pitch: Math.Asin(sinPitch) * Rad2Deg,
            Yaw: Math.Atan2(2.0 * (d.W * d.Z + d.X * d.Y), 1.0 - 2.0 * (d.Y * d.Y + d.Z * d.Z)) * Rad2Deg);
    }

    internal static double MapToAxis(
        double degrees, double range, double deadzone, double curve = 1.0, double speedGain = 1.0)
    {
        range = Math.Max(5.0, range);
        deadzone = Math.Clamp(deadzone, 0.0, range - 1.0);

        var magnitude = Math.Abs(degrees);
        if (magnitude <= deadzone) return 0.0;

        var scaled = Math.Min(1.0, (magnitude - deadzone) / (range - deadzone));

        // A curve below 1.0 lifts the small-turn end without touching full lock,
        // which is what "more sensitive" usually means in practice.
        var gamma = Math.Clamp(curve, 0.3, 3.0);
        if (Math.Abs(gamma - 1.0) > 1e-9) scaled = Math.Pow(scaled, gamma);

        // Speed compensation goes on after the phone's own range has saturated, so
        // it spends the stick headroom the game's speed scaling just took away.
        scaled *= Math.Max(1.0, speedGain);

        return Math.Sign(degrees) * Math.Min(1.0, scaled);
    }

    private static double Wrap(double degrees)
    {
        var d = degrees % 360.0;
        if (d > 180.0) d -= 360.0;
        if (d <= -180.0) d += 360.0;
        return d;
    }

    private static Quat Normalize(Quat q)
    {
        var n = Math.Sqrt(q.X * q.X + q.Y * q.Y + q.Z * q.Z + q.W * q.W);
        return n < 1e-9 ? new Quat(0, 0, 0, 1) : new Quat(q.X / n, q.Y / n, q.Z / n, q.W / n);
    }

    /// <summary>
    /// Roll of the device around its own Z axis - the "twist the wrist like a
    /// wheel" axis - measured against the fixed direction of gravity rather than
    /// any captured reference orientation.
    ///
    /// This is what makes it immune to how the phone got into your hand. Swing-twist
    /// about a frozen reference (the old approach - still available as twistZ etc.)
    /// only holds up close to the orientation it was calibrated at: 3D rotations do
    /// not commute, so once your grip has swung far from the calibration pose,
    /// composing pitch and yaw motion that were never meant as steering injects a
    /// real, large offset into the twist reading - a plain 90 degree tip followed by
    /// a 45 degree pan measures out to 45 degrees of phantom twist under that
    /// formula. Gravity-relative roll has no such reference to be thrown off by: it
    /// only ever looks at where "down" currently falls relative to the device's own
    /// axes, so it reads the same value for the same physical grip no matter what
    /// path you took to get there.
    ///
    /// It is also immune to yaw drift, for the same reason: yaw is rotation about
    /// the world-up axis, and world-up rotated about itself is unchanged, so no
    /// amount of accumulated yaw error moves this reading - unlike the swing-twist
    /// axes, which inherit whatever the sensor's yaw has drifted to.
    ///
    /// It goes singular when the device's Z axis points near straight up or down -
    /// the phone held screen-flat, not a real driving grip - which is what
    /// <paramref name="confidence"/> is for; UpdateSteering freezes the reading
    /// rather than trusting it near that pole.
    /// </summary>
    private static double GravityRoll(Quat q, out double confidence)
    {
        var (ux, uy, _) = RotateVector(Conjugate(q), 0.0, 0.0, 1.0);
        confidence = Math.Sqrt(ux * ux + uy * uy);
        return Math.Atan2(ux, uy) * Rad2Deg;
    }

    /// <summary>Rotates a vector by a unit quaternion (the standard Hamilton sandwich product).</summary>
    private static (double X, double Y, double Z) RotateVector(Quat q, double vx, double vy, double vz)
    {
        var uvx = q.Y * vz - q.Z * vy;
        var uvy = q.Z * vx - q.X * vz;
        var uvz = q.X * vy - q.Y * vx;

        var uuvx = q.Y * uvz - q.Z * uvy;
        var uuvy = q.Z * uvx - q.X * uvz;
        var uuvz = q.X * uvy - q.Y * uvx;

        return (
            vx + 2.0 * (q.W * uvx + uuvx),
            vy + 2.0 * (q.W * uvy + uuvy),
            vz + 2.0 * (q.W * uvz + uuvz));
    }

    private static Quat Conjugate(Quat q) => new(-q.X, -q.Y, -q.Z, q.W);

    private static Quat Multiply(Quat a, Quat b) => new(
        a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
        a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
        a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
        a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);
}
