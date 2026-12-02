package com.clandex.steerium

import android.content.Context
import android.content.res.Configuration

/**
 * Steerium's design tokens.
 *
 * The look is deliberately restrained: near-black surfaces with a faint cool bias,
 * hairline borders, and colour used only where it carries meaning - one brand
 * colour (seagreen), with volt (see the launcher icon's centre marker) as the only
 * hot accent. Mirrors the PC app's Dark.xaml / Light.xaml token for token.
 *
 * These were `const val` when there was only one theme. They are now plain `var`s
 * swapped by [apply], because the control deck draws by reading them directly on
 * every frame - so a swap plus an invalidate repaints the whole surface with no
 * other machinery. Values mirror the PC app's Dark.xaml / Light.xaml so the two
 * halves of the product stay recognisably one thing.
 */
object Palette {

    // Surfaces, darkest to lightest in dark mode; the roles invert in light mode
    // but the names do not - BACKDROP is always "furthest back".
    var BACKDROP = 0xFF07090C.toInt(); private set
    var BACKDROP_TOP = 0xFF0C1016.toInt(); private set
    var SURFACE = 0xFF0F141B.toInt(); private set
    var SURFACE_RAISED = 0xFF161C25.toInt(); private set
    var HAIRLINE = 0xFF212935.toInt(); private set
    var TRACK = 0xFF090C10.toInt(); private set

    // Type.
    var TEXT = 0xFFF4F8FB.toInt(); private set
    var TEXT_MUTED = 0xFF8B97A7.toInt(); private set

    // Brand.
    var CYAN = 0xFF2ECC8F.toInt(); private set
    var VIOLET = 0xFF7C6BFF.toInt(); private set

    // Controls.
    var THROTTLE = 0xFF2ECC8F.toInt(); private set
    var BRAKE = 0xFFFF5D73.toInt(); private set
    var GEAR = 0xFF7C6BFF.toInt(); private set
    var RECENTRE = 0xFF7C6BFF.toInt(); private set
    var HORN = 0xFFFFC857.toInt(); private set
    var NEUTRAL = 0xFF48505F.toInt(); private set

    // Handbrake: orange, kept clear of BRAKE's pink-red and CRUISE_ON's red so the
    // three never blur together mid-corner, when all of them can be lit at once.
    var HANDBRAKE = 0xFFFF8A3D.toInt(); private set

    // Cruise control: blue at rest, red once it is actually holding throttle - a
    // different red from BRAKE so a hard-brake disengage (both lighting up for an
    // instant) never reads as one colour meaning two different things.
    var CRUISE_OFF = 0xFF4D9DFF.toInt(); private set
    var CRUISE_ON = 0xFFFF3B4E.toInt(); private set

    // Face buttons.
    var FACE_A = 0xFF35D9A0.toInt(); private set
    var FACE_B = 0xFFFF5D73.toInt(); private set
    var FACE_X = 0xFF4D9DFF.toInt(); private set
    var FACE_Y = 0xFFFFC857.toInt(); private set

    /** Whether the currently applied palette is the dark one. */
    var isDark = true
        private set

    /**
     * Resolves [Settings.theme] against the device for THEME_SYSTEM, then applies
     * the matching palette. Callers redraw afterwards.
     */
    fun apply(context: Context) {
        apply(
            when (Settings.theme) {
                Settings.THEME_LIGHT -> false
                Settings.THEME_DARK -> true
                else -> systemPrefersDark(context)
            }
        )
    }

    fun systemPrefersDark(context: Context): Boolean =
        (context.resources.configuration.uiMode and Configuration.UI_MODE_NIGHT_MASK) ==
            Configuration.UI_MODE_NIGHT_YES

    fun apply(dark: Boolean) {
        isDark = dark
        if (dark) applyDark() else applyLight()
    }

    private fun applyDark() {
        BACKDROP = 0xFF07090C.toInt()
        BACKDROP_TOP = 0xFF0C1016.toInt()
        SURFACE = 0xFF0F141B.toInt()
        SURFACE_RAISED = 0xFF161C25.toInt()
        HAIRLINE = 0xFF212935.toInt()
        TRACK = 0xFF090C10.toInt()

        TEXT = 0xFFF4F8FB.toInt()
        TEXT_MUTED = 0xFF8B97A7.toInt()

        CYAN = 0xFF2ECC8F.toInt()
        VIOLET = 0xFF7C6BFF.toInt()

        THROTTLE = 0xFF2ECC8F.toInt()
        BRAKE = 0xFFFF5D73.toInt()
        GEAR = 0xFF7C6BFF.toInt()
        RECENTRE = 0xFF7C6BFF.toInt()
        HORN = 0xFFFFC857.toInt()
        NEUTRAL = 0xFF48505F.toInt()
        HANDBRAKE = 0xFFFF8A3D.toInt()
        CRUISE_OFF = 0xFF4D9DFF.toInt()
        CRUISE_ON = 0xFFFF3B4E.toInt()

        FACE_A = 0xFF35D9A0.toInt()
        FACE_B = 0xFFFF5D73.toInt()
        FACE_X = 0xFF4D9DFF.toInt()
        FACE_Y = 0xFFFFC857.toInt()
    }

    /**
     * Not the dark palette inverted - that reliably looks washed out. Surfaces are
     * warm near-whites with real steps between them, hairlines are darker than the
     * surfaces rather than lighter, and every accent is darkened enough to hold
     * contrast against white instead of glowing on it.
     */
    private fun applyLight() {
        BACKDROP = 0xFFEDF5F1.toInt()
        BACKDROP_TOP = 0xFFF8FCFA.toInt()
        SURFACE = 0xFFFFFFFF.toInt()
        SURFACE_RAISED = 0xFFF1F7F4.toInt()
        HAIRLINE = 0xFFD3E2DA.toInt()
        TRACK = 0xFFDDEAE3.toInt()

        TEXT = 0xFF0B1A14.toInt()
        TEXT_MUTED = 0xFF475A50.toInt()

        CYAN = 0xFF1E8F5E.toInt()
        VIOLET = 0xFF5B49E0.toInt()

        THROTTLE = 0xFF1E8F5E.toInt()
        BRAKE = 0xFFE03048.toInt()
        GEAR = 0xFF5B49E0.toInt()
        RECENTRE = 0xFF5B49E0.toInt()
        HORN = 0xFFB07800.toInt()
        NEUTRAL = 0xFF8A93A2.toInt()
        HANDBRAKE = 0xFFD96A15.toInt()
        CRUISE_OFF = 0xFF1E72D6.toInt()
        CRUISE_ON = 0xFFE01B2E.toInt()

        FACE_A = 0xFF089E6E.toInt()
        FACE_B = 0xFFE03048.toInt()
        FACE_X = 0xFF1E72D6.toInt()
        FACE_Y = 0xFFB07800.toInt()
    }

    /** Same colour at a given alpha, for fills and haloes. */
    fun alpha(colour: Int, fraction: Float): Int {
        val a = (255 * fraction).toInt().coerceIn(0, 255)
        return (colour and 0x00FFFFFF) or (a shl 24)
    }
}
