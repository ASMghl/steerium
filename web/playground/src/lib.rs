//! Steerium's response curves, compiled to WebAssembly.
//!
//! This is the maths behind the playground page: how a phone angle becomes a stick
//! value, how a pedal's travel becomes a trigger value, and how smoothing eases a
//! step. It is a line-for-line port of `SteeringPipeline.MapToAxis`, `MapPedal` and the
//! exponential-average update in the C# receiver (pc/Steerium/SteeringPipeline.cs).
//!
//! **The app itself does not run this code.** The receiver is C#; this exists so the
//! documentation can let you *see* what a setting does, and every build checks that it
//! agrees with the C# implementation (`web/playground/golden.json` is asserted by a C#
//! test and by `test/parity.mjs`, so neither side can drift without a test failing).
//!
//! Plain C ABI, `f64` in and out: no bindgen, no glue code, no dependencies.

/// Phone angle (degrees, signed) to stick value in -1..1.
///
/// `full_lock` is *half* the lock-to-lock range: a 900 degree wheel has a full lock of
/// 450. A curve below 1 lifts the small-turn end without touching full lock;
/// `speed_gain` (>= 1) is applied after the range saturates, spending the stick
/// headroom a game's speed scaling takes away.
#[no_mangle]
pub extern "C" fn map_to_axis(degrees: f64, full_lock: f64, deadzone: f64, curve: f64, speed_gain: f64) -> f64 {
    let range = full_lock.max(5.0);
    let deadzone = deadzone.clamp(0.0, range - 1.0);

    let magnitude = degrees.abs();
    if magnitude <= deadzone {
        return 0.0;
    }

    let mut scaled = ((magnitude - deadzone) / (range - deadzone)).min(1.0);

    let gamma = curve.clamp(0.3, 3.0);
    if (gamma - 1.0).abs() > 1e-9 {
        scaled = scaled.powf(gamma);
    }

    scaled *= speed_gain.max(1.0);

    degrees.signum() * scaled.min(1.0)
}

/// Pedal travel 0..1 to trigger value 0..1: a deadzone, then a response exponent
/// (above 1 gives finer control low down). As in the receiver, the caller keeps the
/// deadzone within 0..0.9 (`UpdatePedals`); this function does not clamp it.
#[no_mangle]
pub extern "C" fn map_pedal(raw: f64, deadzone: f64, curve: f64) -> f64 {
    let value = raw.clamp(0.0, 1.0);
    if value <= deadzone {
        return 0.0;
    }

    let scaled = (value - deadzone) / (1.0 - deadzone);
    let gamma = curve.clamp(0.2, 5.0);
    scaled.powf(gamma).clamp(0.0, 1.0)
}

/// One step of the exponential moving average the receiver applies to steering and
/// pedals: `1.0` passes the value through raw, lower is steadier and laggier.
#[no_mangle]
pub extern "C" fn smooth(current: f64, target: f64, alpha: f64) -> f64 {
    current + alpha.clamp(0.01, 1.0) * (target - current)
}

/// Samples an exponential average needs to close `fraction` of a step, at a given
/// alpha. Answers "how laggy is this smoothing?" in samples (divide by the sample rate
/// for time). Returns -1 for a fraction outside (0, 1).
#[no_mangle]
pub extern "C" fn samples_to_reach(alpha: f64, fraction: f64) -> f64 {
    if !(fraction > 0.0 && fraction < 1.0) {
        return -1.0;
    }

    let alpha = alpha.clamp(0.01, 1.0);
    if alpha >= 1.0 {
        return 1.0;
    }

    // value after n samples of a unit step = 1 - (1 - alpha)^n
    ((1.0 - fraction).ln() / (1.0 - alpha).ln()).ceil()
}