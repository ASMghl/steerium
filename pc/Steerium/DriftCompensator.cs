namespace Steerium;

/// <summary>
/// Continuously cancels sensor drift instead of waiting for a moment to re-zero.
///
/// TYPE_GAME_ROTATION_VECTOR excludes the magnetometer, so it cannot be jerked
/// around by nearby metal - but it also has no absolute yaw reference, so its idea
/// of "straight ahead" wanders slowly. That is inherent to the sensor, not a bug to
/// eliminate; the job is to keep correcting it.
///
/// The earlier attempt only re-zeroed when both pedals had been released for two
/// seconds. That sounded safe but was nearly useless in practice: on a straight you
/// are on the throttle, in a braking zone you are on the brake, so the two moments
/// you are most reliably pointed straight were exactly the two it refused to act on.
/// It almost never fired.
///
/// What makes continuous correction safe is the scale. With a 900 degree wheel,
/// full lock is 450 each way, so anything under ten degrees is about 2% of stick -
/// that is the "trying to go straight" regime, and any deliberate cornering input
/// is far larger and never touched. Within that band, and only while the wheel is
/// actually still, the estimate of centre is eased toward where the wheel is
/// sitting. Drift accumulating over minutes is fully tracked; a genuine small input
/// held for a second or two erodes by a fraction of a degree, which is
/// imperceptible.
///
/// Correction runs faster when both pedals are also idle, because that is the
/// unambiguous case - stopped, or coasting - where there is no input to protect.
///
/// While driving, correction additionally waits for the wheel to have already sat
/// still for a while (<see cref="SteeringConfig.DriftDwellMs"/>) before it is
/// allowed to start at all. A rate-of-turn test on its own cannot distinguish
/// "hands off, sensor drifting" from "hands on, holding a steady line through a
/// corner" - both read as still the moment the wheel settles, which includes right
/// as a corner is unwound back toward centre. Without the dwell requirement, a
/// corner that happened to end up briefly near-centre would start eroding
/// immediately, and only the pace of that erosion would be protected by a long
/// time constant. The dwell requirement protects the *decision* to correct at all.
/// </summary>
public sealed class DriftCompensator
{
    /// <summary>
    /// Averaging window for the motion estimate. A first-order filter lags a steady
    /// rotation by exactly rate * tau, so the gap between the raw angle and its own
    /// smoothed value recovers the true rate - while sensor jitter, which has no
    /// consistent direction, averages out and barely moves it.
    ///
    /// Differencing consecutive frames would be the obvious alternative and is much
    /// worse here: at 240 Hz, a tenth of a degree of noise across a 4 ms frame reads
    /// as 25 deg/s and would jam the stillness test permanently shut.
    /// </summary>
    private const double RateWindowMs = 250.0;

    private double _bias;
    private double _smoothedAngle;
    private double _rateDegreesPerSecond;
    private long _lastMs = -1;
    private long _primedMs;
    private bool _primed;

    /// <summary>
    /// When the wheel most recently became near-centre and still, or -1 while it is
    /// not currently both. Tracks one continuous stretch of stillness, not a single
    /// instant of it - see the dwell gate in <see cref="Correct"/>.
    /// </summary>
    private long _stillSinceMs = -1;

    /// <summary>Current estimate of how far centre has wandered, in degrees.</summary>
    public double Bias => _bias;

    /// <summary>Smoothed rotation rate, used to tell a still wheel from a moving one.</summary>
    public double RateDegreesPerSecond => _rateDegreesPerSecond;

    public void Reset()
    {
        _bias = 0.0;
        _smoothedAngle = 0.0;
        _rateDegreesPerSecond = 0.0;
        _lastMs = -1;
        _primedMs = 0;
        _primed = false;
        _stillSinceMs = -1;
    }

    /// <summary>Returns the drift-corrected angle.</summary>
    public double Correct(double rawAngle, double throttle, double brake, long nowMs, SteeringConfig config)
    {
        if (!config.AutoRecenter) return rawAngle;

        if (!_primed)
        {
            _primed = true;
            _smoothedAngle = rawAngle;
            _lastMs = nowMs;
            _primedMs = nowMs;
            return rawAngle - _bias;
        }

        // A long gap means the stream stalled, not that the wheel teleported.
        var dtMs = Math.Clamp(nowMs - _lastMs, 0, 250);
        _lastMs = nowMs;

        if (dtMs > 0)
        {
            var lagAlpha = 1.0 - Math.Exp(-dtMs / RateWindowMs);
            _smoothedAngle += lagAlpha * (rawAngle - _smoothedAngle);
            _rateDegreesPerSecond = Math.Abs(rawAngle - _smoothedAngle) / (RateWindowMs / 1000.0);
        }

        var corrected = rawAngle - _bias;

        var nearCentre = Math.Abs(corrected) <= config.AutoRecenterAngleThresholdDegrees;
        var still = _rateDegreesPerSecond <= config.DriftStillnessDegreesPerSecond;

        // The motion estimate starts at zero, which reads as "still" before it has
        // seen anything. Wait for the window to fill, or a wheel already turning
        // when the stream opens would briefly be mistaken for a wheel at rest.
        var settled = nowMs - _primedMs >= RateWindowMs;

        if (nearCentre && still && settled && dtMs > 0)
        {
            if (_stillSinceMs < 0) _stillSinceMs = nowMs;

            var pedalsIdle = throttle <= config.AutoRecenterPedalThreshold
                             && brake <= config.AutoRecenterPedalThreshold;

            // While driving, a rate-of-turn test alone cannot tell "hands off,
            // drifting" from "hands on, holding a steady line through a corner" -
            // both sit still the instant the wheel settles, including right as a
            // corner is unwound back toward centre. Requiring the stillness to have
            // already lasted a while before correction is allowed to start (not
            // just slowing it down once it has) is what actually protects a corner
            // that happens to end up briefly near-centre, rather than just making
            // the eventual erosion slower. Skipped when the pedals are idle: parked
            // or coasting has no cornering line to protect, so that case keeps
            // settling immediately, same as before.
            var dwelling = pedalsIdle || nowMs - _stillSinceMs >= config.DriftDwellMs;

            if (dwelling)
            {
                var tau = Math.Max(1.0, pedalsIdle ? config.DriftCorrectionFastMs : config.DriftCorrectionSlowMs);
                var alpha = 1.0 - Math.Exp(-dtMs / tau);

                _bias += alpha * (rawAngle - _bias);
                _bias = Math.Clamp(_bias, -config.DriftMaxDegrees, config.DriftMaxDegrees);
            }
        }
        else
        {
            _stillSinceMs = -1;
        }

        return rawAngle - _bias;
    }
}
