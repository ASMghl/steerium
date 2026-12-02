package com.clandex.steerium

import android.graphics.Color
import android.graphics.drawable.Drawable
import android.graphics.drawable.GradientDrawable
import android.graphics.drawable.LayerDrawable

/**
 * Builds the status-bar chrome from [Palette] at runtime.
 *
 * These shapes used to be XML drawables with the colours written into them, which
 * is the normal Android way and was right when there was one theme. With two, the
 * options are a parallel set of files under res/drawable-night (which only tracks
 * the *system* setting, and so cannot honour an in-app Dark/Light/System choice)
 * or building them in code. Code wins here: one definition, and the in-app
 * override works.
 */
object Theming {

    /** Rounded panel: flat fill, hairline border. */
    fun panel(density: Float, radiusDp: Float = 10f, fill: Int = Palette.SURFACE): Drawable =
        GradientDrawable().apply {
            shape = GradientDrawable.RECTANGLE
            cornerRadius = radiusDp * density
            setColor(fill)
            setStroke(hairline(density), Palette.HAIRLINE)
        }

    /**
     * The top bar: a flat surface with a hairline along its bottom edge only.
     * Drawn as a bordered rectangle pushed off the other three sides, which is
     * cheaper than a second view and keeps the divider aligned to the pixel grid.
     */
    fun statusBar(density: Float): Drawable {
        val solid = GradientDrawable().apply { setColor(Palette.BACKDROP_TOP) }
        val line = GradientDrawable().apply {
            setColor(Color.TRANSPARENT)
            setStroke(hairline(density), Palette.HAIRLINE)
        }

        val inset = (2 * density).toInt()
        return LayerDrawable(arrayOf(solid, line)).apply {
            setLayerInset(1, -inset, -inset, -inset, 0)
        }
    }

    /** Pill button, tinted by its accent: faint fill, accent border. */
    fun pill(density: Float, accent: Int): Drawable =
        GradientDrawable().apply {
            shape = GradientDrawable.RECTANGLE
            cornerRadius = 100f * density
            setColor(Palette.alpha(accent, if (Palette.isDark) 0.12f else 0.10f))
            setStroke(hairline(density, 1.4f), accent)
        }

    /** Round icon button. */
    fun circle(density: Float, accent: Int): Drawable =
        GradientDrawable().apply {
            shape = GradientDrawable.OVAL
            setColor(Palette.alpha(accent, if (Palette.isDark) 0.12f else 0.10f))
            setStroke(hairline(density, 1.4f), Palette.alpha(accent, 0.55f))
        }

    private fun hairline(density: Float, scale: Float = 1f) =
        (density * scale).toInt().coerceAtLeast(1)
}
