using System.Text.Json;

namespace Steerium;

public sealed class SteeringConfig
{
    /// <summary>Local port the PC connects to (the PC end of the adb forward).</summary>
    public int Port { get; set; } = 5005;

    /// <summary>Port the Android app listens on (the device end of the adb forward).</summary>
    public int PhonePort { get; set; } = 5005;

    public bool AutoAdbForward { get; set; } = true;

    /// <summary>Empty means "search PATH and the usual SDK locations".</summary>
    public string AdbPath { get; set; } = "";

    /// <summary>
    /// gravityRoll | twistX | twistY | twistZ | roll | pitch | yaw. Run with
    /// --probe to compare them live.
    ///
    /// gravityRoll (the default) measures wrist-twist against the fixed direction
    /// of gravity instead of a captured reference orientation, which is what makes
    /// it immune to how the phone got into your hand - picking it up off a table,
    /// twisting it every which way to get into grip, none of that moves the
    /// reading, only your actual grip does. It is also immune to yaw drift, for the
    /// same reason gravity never moves.
    ///
    /// The other axes remain available for mounts or grips where a phone held
    /// closer to screen-flat than gravityRoll can resolve is unavoidable.
    /// </summary>
    public string SteeringAxis { get; set; } = "gravityRoll";

    /// <summary>Defaults true: matches how the phone is actually held as a wheel.</summary>
    public bool Invert { get; set; } = true;

    /// <summary>
    /// Total rotation lock-to-lock, exactly as a real wheel is quoted: 900 means
    /// 2.5 turns end to end, so 450 each way from centre. Smaller is more
    /// sensitive.
    ///
    /// Lock-to-lock rather than per-side because that is the universal convention -
    /// every wheel and sim quotes 900 or 1080 that way, so matching it means the
    /// number here is the number on the box.
    ///
    /// Normally driven live by the phone's settings slider; see UseRemoteRange.
    /// </summary>
    public double RangeDegrees { get; set; } = 900.0;

    /// <summary>Let the phone's settings slider drive RangeDegrees while connected.</summary>
    public bool UseRemoteRange { get; set; } = true;

    /// <summary>Forward the game's rumble to the phone's vibrator.</summary>
    public bool SendRumbleToPhone { get; set; } = true;

    /// <summary>
    /// Listen to Forza's "Data Out" UDP telemetry so steering can be made
    /// speed-independent. Enable Data Out in the game and point it at this port.
    ///
    /// Off by default. Data Out is unavailable or non-functional in a fair number
    /// of setups, and when it is, everything downstream of it (speed compensation,
    /// telemetry haptics) sits idle while the status line reports a problem the
    /// user often cannot fix. Nothing else depends on it any more - the throttle
    /// lock deliberately does not - so this is opt-in rather than opt-out. Turn it
    /// on if Data Out genuinely works for you; the tools/telemetry-tap.ps1 script
    /// answers that in one run.
    /// </summary>
    public bool TelemetryEnabled { get; set; } = false;

    public int TelemetryPort { get; set; } = 5300;

    /// <summary>
    /// How hard to cancel the game's speed-sensitive steering. 0 disables it.
    /// 1.0 doubles the output at 100 km/h, triples it at 200, and so on, which is
    /// roughly the inverse of Forza's own reduction. Raise it if the car still
    /// feels stiff at speed, lower it if it turns in too eagerly.
    /// </summary>
    public double SpeedCompensation { get; set; } = 1.0;

    /// <summary>Ceiling the speed gain eases into, so a bad frame cannot spike the steering.</summary>
    public double MaxSpeedGain { get; set; } = 4.0;

    /// <summary>
    /// Continuously nudge the centre back toward wherever the wheel actually rests.
    /// With the default gravityRoll axis this mostly has nothing to do - gravityRoll
    /// does not depend on the sensor's drifting yaw, so it needs no correction for
    /// that. What is left for this to correct is your own grip settling slightly
    /// over a long session (hands relaxing, phone easing a degree or two off where
    /// it started). On the legacy twist axes it is doing more work, since those
    /// inherit the sensor's yaw drift directly. See <see cref="DriftCompensator"/>.
    /// </summary>
    public bool AutoRecenter { get; set; } = true;

    /// <summary>
    /// Correction only acts inside this band around centre, so deliberate cornering
    /// is never touched. On a 900 degree wheel this is about 2% of stick.
    /// </summary>
    public double AutoRecenterAngleThresholdDegrees { get; set; } = 10.0;

    /// <summary>How close to released (0..1) both pedals must be to count as idle.</summary>
    public double AutoRecenterPedalThreshold { get; set; } = 0.05;

    /// <summary>Correction only acts while the wheel is turning slower than this.</summary>
    public double DriftStillnessDegreesPerSecond { get; set; } = 8.0;

    /// <summary>
    /// Correction time constant when both pedals are idle - stopped or coasting,
    /// where there is no steering input to protect, so it can settle quickly.
    /// </summary>
    public double DriftCorrectionFastMs { get; set; } = 1200.0;

    /// <summary>
    /// Correction time constant while driving. Deliberately slow: drift builds over
    /// minutes and is fully tracked, while a small input held for a second or two
    /// erodes by a fraction of a degree.
    ///
    /// Was 20 seconds, which sounds slow but is not: a rate-of-turn test cannot tell
    /// "hands off, sensor drifting" from "hands on, holding a steady line through a
    /// long corner" - both sit still. At 20s, a corner held for 15s had already
    /// eroded past half its angle, which reads as the car straightening itself out
    /// mid-corner. Stretched further so the same held corner erodes by only a few
    /// percent, while genuine drift - which has no reason to resolve within any one
    /// corner - still gets fully cancelled over the course of a session.
    /// </summary>
    public double DriftCorrectionSlowMs { get; set; } = 75000.0;

    /// <summary>
    /// While driving, how long the wheel must already have sat still before
    /// correction is allowed to start at all - not how slowly it then proceeds,
    /// which is <see cref="DriftCorrectionSlowMs"/>'s job. The two work together:
    /// this stops a corner that happens to settle back near centre from being
    /// touched in the first place, and the slow time constant limits the damage if
    /// a hold does outlast it. Skipped when both pedals are idle (parked or
    /// coasting), where there is no cornering line to protect.
    /// </summary>
    public double DriftDwellMs { get; set; } = 4000.0;

    /// <summary>Ceiling on the accumulated correction, so a bad run cannot run away.</summary>
    public double DriftMaxDegrees { get; set; } = 45.0;

    /// <summary>
    /// How long the speed gain takes to follow a change, in milliseconds. Larger is
    /// more gradual. This is what stops the steering ratio stepping when telemetry
    /// arrives, drops out, or jumps.
    /// </summary>
    public double SpeedGainSmoothingMs { get; set; } = 400.0;

    /// <summary>Xbox button the horn maps to. Check the game's own horn binding and match it.</summary>
    public string HornButton { get; set; } = "LeftThumb";

    /// <summary>
    /// Xbox button the handbrake maps to. A by default, which is Forza's own pad
    /// binding for it - so out of the box this shares a button with the deck's A,
    /// which is fine: both are meant to pull the handbrake.
    /// </summary>
    public string HandbrakeButton { get; set; } = "A";

    /// <summary>Brake fraction (0-1) that disengages the throttle lock outright, not just backs it off.</summary>
    public double CruiseBrakeCutoff { get; set; } = 0.5;

    /// <summary>
    /// Least throttle (0-1) the lock will engage at. Below this the pedal counts as
    /// released and there is nothing worth holding. See <see cref="CruiseControl"/>.
    /// </summary>
    public double CruiseMinEngageThrottle { get; set; } = 0.05;

    /// <summary>
    /// Which virtual device to drive: "vigem" for a virtual Xbox 360 pad, or "vjoy"
    /// for a DirectInput device a game may treat as a wheel.
    ///
    /// vigem is the default because every game accepts it. vjoy can sidestep the
    /// gamepad steering assists entirely, but only if the game classifies it as a
    /// wheel - and it gives up rumble. See the README.
    /// </summary>
    public string Output { get; set; } = "vigem";

    /// <summary>vJoy device number, 1-16, as shown in "Configure vJoy".</summary>
    public int VJoyDevice { get; set; } = 1;

    /// <summary>
    /// Build vibration from telemetry instead of the pad's rumble motors. Required
    /// on the vJoy backend, which has no motors, and richer than the game's rumble
    /// on ViGEm too. Falls back to pad rumble when telemetry is not arriving.
    /// </summary>
    public bool HapticsFromTelemetry { get; set; } = true;

    /// <summary>Strength of the engine-load buzz, 0 to disable.</summary>
    public double EngineHaptics { get; set; } = 0.40;

    /// <summary>Fraction of the rev range where engine vibration starts building.</summary>
    public double EngineHapticsThreshold { get; set; } = 0.75;

    /// <summary>Strength of wheelspin, lockup and slide vibration.</summary>
    public double SlipHaptics { get; set; } = 0.85;

    /// <summary>Strength of kerb, gravel and rumble-strip vibration.</summary>
    public double SurfaceHaptics { get; set; } = 0.70;

    /// <summary>Overall multiplier on telemetry haptics.</summary>
    public double HapticsScale { get; set; } = 1.0;

    /// <summary>vJoy axis names: X, Y, Z, RX, RY, RZ, SL0, SL1.</summary>
    public string VJoySteeringAxis { get; set; } = "X";

    public string VJoyThrottleAxis { get; set; } = "Y";

    public string VJoyBrakeAxis { get; set; } = "Z";

    /// <summary>
    /// Zero by default: every degree of turn moves the stick, with no dead band and
    /// no discontinuity at the edge of one. Combined with the linear
    /// <see cref="SteeringCurve"/> this makes output exactly proportional to angle.
    ///
    /// The cost is that sensor noise around centre is no longer filtered out here,
    /// so <see cref="Smoothing"/> is now the only thing damping it. If the car
    /// wanders while you hold the phone still, lower Smoothing rather than
    /// reintroducing a dead band.
    /// </summary>
    public double DeadzoneDegrees { get; set; } = 0.0;

    /// <summary>EMA factor: 1.0 is no smoothing, lower is smoother and laggier.</summary>
    public double Smoothing { get; set; } = 0.35;

    /// <summary>
    /// Shape of the steering response. 1.0 is linear. Below 1.0 gives more output
    /// for a small turn, which sharpens the feel around centre without making full
    /// lock any twitchier; above 1.0 calms the centre for high-speed stability.
    /// </summary>
    public double SteeringCurve { get; set; } = 1.0;

    /// <summary>Minimum time any button stays held, so a quick tap is never missed.</summary>
    public int ButtonMinHoldMs { get; set; } = 60;

    /// <summary>Ignore pedal values below this fraction, then re-normalise.</summary>
    public double PedalDeadzone { get; set; } = 0.02;

    /// <summary>Response curve exponent. 1.0 is linear; above 1 gives finer control low down.</summary>
    public double ThrottleCurve { get; set; } = 1.0;

    public double BrakeCurve { get; set; } = 1.0;

    /// <summary>EMA factor for the pedals. Higher is more responsive.</summary>
    public double PedalSmoothing { get; set; } = 0.6;

    /// <summary>
    /// Xbox button pulsed on an upshift. Check this matches Forza's own binding:
    /// A, B, X, Y, LeftShoulder, RightShoulder, Up, Down, Left, Right, Start, Back,
    /// LeftThumb, RightThumb.
    /// </summary>
    public string GearUpButton { get; set; } = "RightShoulder";

    public string GearDownButton { get; set; } = "LeftShoulder";

    /// <summary>Let the phone's on-screen RECENTER button recalibrate straight-ahead.</summary>
    public bool AcceptRemoteRecenter { get; set; } = true;

    /// <summary>Centre the stick if no sample arrives within this many milliseconds.</summary>
    public int SignalTimeoutMs { get; set; } = 400;

    public string RecenterHotkey { get; set; } = "Ctrl+Alt+R";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static SteeringConfig LoadOrCreate(string path)
    {
        if (!File.Exists(path))
        {
            var created = new SteeringConfig();
            created.Save(path);
            return created;
        }

        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<SteeringConfig>(json, Options) ?? new SteeringConfig();
    }

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, Options));
}
