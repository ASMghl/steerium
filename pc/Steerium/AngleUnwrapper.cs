namespace Steerium;

/// <summary>
/// Turns a wrapped ±180° angle into a continuous one that can span several turns.
///
/// A quaternion describes an *orientation*, not a history: 190° and -170° are the
/// same orientation, and there is no way to tell them apart from a single sample.
/// That is why reading the angle directly caps steering at half a turn and flips
/// sign beyond it - the classic symptom being the output jumping from +0.34 to
/// -0.34 mid-turn, which makes a U-turn impossible.
///
/// The information that is missing from one sample is present across two. Sampled
/// at 240 Hz a fast turn moves only a few degrees per frame, so a jump of more
/// than half a turn between frames cannot be real motion - it is the wrap. Adding
/// up the small corrected deltas recovers the true accumulated rotation, letting a
/// 900° wheel work exactly as it should.
///
/// The accumulator is clamped to the wheel's own lock, which behaves like the
/// physical end stop on a real wheel: winding further does nothing, and turning
/// back responds immediately rather than having to unwind slack first.
/// </summary>
public sealed class AngleUnwrapper
{
    private double _lastWrapped;
    private bool _primed;
    private double _total;

    /// <summary>Accumulated angle in degrees. Can exceed ±180 - that is the point.</summary>
    public double Total => _total;

    public void Reset()
    {
        _primed = false;
        _total = 0.0;
        _lastWrapped = 0.0;
    }

    /// <summary>
    /// Feed the current wrapped angle. <paramref name="limitDegrees"/> is the
    /// end stop, normally full lock in one direction.
    /// </summary>
    public double Update(double wrappedDegrees, double limitDegrees)
    {
        if (double.IsNaN(wrappedDegrees) || double.IsInfinity(wrappedDegrees)) return _total;

        var limit = Math.Abs(limitDegrees);

        if (!_primed)
        {
            // Start from wherever the wheel already is rather than snapping to zero.
            _primed = true;
            _lastWrapped = wrappedDegrees;
            _total = Math.Clamp(wrappedDegrees, -limit, limit);
            return _total;
        }

        var delta = wrappedDegrees - _lastWrapped;

        // The correction that makes multi-turn work: a step bigger than half a turn
        // is the ±180 seam being crossed, not the wheel genuinely spinning that far
        // between two frames.
        if (delta > 180.0) delta -= 360.0;
        else if (delta < -180.0) delta += 360.0;

        _lastWrapped = wrappedDegrees;
        _total = Math.Clamp(_total + delta, -limit, limit);
        return _total;
    }
}
