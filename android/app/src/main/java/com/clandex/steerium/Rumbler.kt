package com.clandex.steerium

import android.content.Context
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.os.VibrationEffect
import android.os.Vibrator
import android.os.VibratorManager
import kotlin.math.max
import kotlin.math.roundToInt

/**
 * Plays the game's force feedback on the phone's vibrator.
 *
 * The console pad has two motors; a phone has one. The strong low-frequency motor
 * is what carries engine load and impacts, so it leads, with the high-frequency
 * motor mixed in underneath for texture.
 *
 * Rather than vibrating once per packet - which would stutter, since updates only
 * arrive when the value changes - this holds a level and re-arms a short pulse on
 * a timer, giving a continuous rumble that tracks intensity.
 */
class Rumbler(context: Context) {

    private val vibrator: Vibrator? = resolveVibrator(context)
    private val hasAmplitude = vibrator?.hasAmplitudeControl() == true
    private val handler = Handler(Looper.getMainLooper())

    @Volatile
    private var amplitude = 0

    private var running = false

    private val pump = object : Runnable {
        override fun run() {
            val level = amplitude
            if (level <= 0) {
                running = false
                return
            }
            play(level)
            handler.postDelayed(this, PULSE_MS)
        }
    }

    /** Motor values straight from the game, 0-255 each. */
    fun set(large: Int, small: Int) {
        if (vibrator == null) {
            stop()
            return
        }

        val mixed = max(large, (small * 0.75f).roundToInt())
        val scaled = (mixed * STRENGTH_PERCENT / 100f).roundToInt().coerceIn(0, 255)

        // Below this the motor buzzes without being felt, so treat it as off.
        amplitude = if (scaled < FLOOR) 0 else scaled

        if (amplitude > 0) {
            if (!running) {
                running = true
                handler.post(pump)
            }
        } else {
            handler.removeCallbacks(pump)
            running = false
            runCatching { vibrator?.cancel() }
        }
    }

    fun stop() {
        amplitude = 0
        handler.removeCallbacks(pump)
        running = false
        runCatching { vibrator?.cancel() }
    }

    private fun play(level: Int) {
        val v = vibrator ?: return
        runCatching {
            val effect = if (hasAmplitude) {
                VibrationEffect.createOneShot(PULSE_MS + 40L, level.coerceIn(1, 255))
            } else {
                // No amplitude control: fall back to on/off above a threshold.
                VibrationEffect.createOneShot(PULSE_MS + 40L, VibrationEffect.DEFAULT_AMPLITUDE)
            }
            v.vibrate(effect)
        }
    }

    /** One-off tick for button presses. */
    fun click() {
        if (!Settings.haptics) return
        val v = vibrator ?: return
        runCatching {
            v.vibrate(
                if (hasAmplitude) VibrationEffect.createOneShot(18L, 110)
                else VibrationEffect.createOneShot(18L, VibrationEffect.DEFAULT_AMPLITUDE)
            )
        }
    }

    private fun resolveVibrator(context: Context): Vibrator? = runCatching {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            val manager = context.getSystemService(Context.VIBRATOR_MANAGER_SERVICE) as VibratorManager
            manager.defaultVibrator
        } else {
            @Suppress("DEPRECATION")
            context.getSystemService(Context.VIBRATOR_SERVICE) as Vibrator
        }
    }.getOrNull()?.takeIf { it.hasVibrator() }

    private companion object {
        const val PULSE_MS = 90L
        const val FLOOR = 12

        /**
         * Scales what the game sends, as a percentage.
         *
         * Was a slider in settings, alongside an on/off switch. Both went: the
         * rumble they controlled only arrives when the PC has live telemetry, so
         * for anyone without it the two controls did nothing at all no matter how
         * they were set. The value they defaulted to is kept here so the feature
         * behaves exactly as before for setups where it does work.
         */
        const val STRENGTH_PERCENT = 80
    }
}
