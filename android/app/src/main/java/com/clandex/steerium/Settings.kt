package com.clandex.steerium

import android.content.Context
import android.content.SharedPreferences

/**
 * User settings, cached in volatile fields because the sensor thread reads them
 * on every sample at up to 240 Hz and must not touch SharedPreferences there.
 */
object Settings {

    private const val FILE = "steerium-settings"
    private const val KEY_RANGE = "rangeDegrees"
    private const val KEY_HAPTICS = "haptics"
    private const val KEY_AUTO_STOP = "autoStopOnDisconnect"
    private const val KEY_THEME = "theme"
    private const val KEY_WIFI = "wifiEnabled"

    /** [theme] values. Matches the PC app's three-way choice. */
    const val THEME_DARK = 0
    const val THEME_LIGHT = 1
    const val THEME_SYSTEM = 2

    const val RANGE_MIN = 30

    // 1080 comfortably covers both common real-wheel rotation figures - 900
    // degrees (2.5 turns lock-to-lock, the most common sim-racing default) and
    // 1080 (3 turns, common on GT-style wheels) - with the slider's own max
    // matching exactly rather than needing headroom guesswork.
    const val RANGE_MAX = 1080

    private var prefs: SharedPreferences? = null

    /**
     * Total rotation lock-to-lock, exactly as a real wheel is quoted: 900 means
     * 2.5 turns end to end, so 450 each way from centre.
     *
     * Lock-to-lock rather than per-side because that is the universal convention -
     * every wheel and sim quotes 900 or 1080 that way, so the number here is the
     * number on the box.
     */
    @Volatile
    var rangeDegrees = 900
        set(value) {
            field = value.coerceIn(RANGE_MIN, RANGE_MAX)
            prefs?.edit()?.putInt(KEY_RANGE, field)?.apply()
        }

    /**
     * Whether the phone's TCP port listens on the Wi-Fi network, not just on the
     * phone itself.
     *
     * Off by default, and it matters: the TCP stream carries no authentication, so
     * with this on anything on the same network can connect and read the controls
     * (and send rumble back). USB needs none of it - adb forwards to the phone's own
     * loopback, and the abstract-socket path skips TCP altogether - so only someone
     * deliberately driving over Wi-Fi should turn it on.
     */
    @Volatile
    var wifiEnabled = false
        set(value) {
            field = value
            prefs?.edit()?.putBoolean(KEY_WIFI, value)?.apply()
        }

    /** Haptic tick when a button is pressed. */
    @Volatile
    var haptics = true
        set(value) {
            field = value
            prefs?.edit()?.putBoolean(KEY_HAPTICS, value)?.apply()
        }

    /**
     * Stop streaming a few seconds after the PC disconnects.
     *
     * On by default: with the PC app closed there is nothing to steer, and the
     * alternative is the phone holding a wake lock and pushing 240 samples a
     * second into a socket nobody is reading.
     */
    @Volatile
    var autoStopOnDisconnect = true
        set(value) {
            field = value
            prefs?.edit()?.putBoolean(KEY_AUTO_STOP, value)?.apply()
        }

    /** One of [THEME_DARK], [THEME_LIGHT], [THEME_SYSTEM]. */
    @Volatile
    var theme = THEME_DARK
        set(value) {
            field = value.coerceIn(THEME_DARK, THEME_SYSTEM)
            prefs?.edit()?.putInt(KEY_THEME, field)?.apply()
        }

    fun load(context: Context) {
        val p = context.applicationContext.getSharedPreferences(FILE, Context.MODE_PRIVATE)
        prefs = p

        // Assign through the backing fields directly so loading does not write back.
        rangeDegrees = p.getInt(KEY_RANGE, 900)
        haptics = p.getBoolean(KEY_HAPTICS, true)
        autoStopOnDisconnect = p.getBoolean(KEY_AUTO_STOP, true)
        theme = p.getInt(KEY_THEME, THEME_DARK)
        wifiEnabled = p.getBoolean(KEY_WIFI, false)
    }
}
