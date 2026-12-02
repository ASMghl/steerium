package com.clandex.steerium

import android.content.Context
import android.content.SharedPreferences
import android.graphics.RectF

/**
 * Where a customised control deck is remembered.
 *
 * Rects are stored **normalised** - 0..1 of the view's width and height - rather
 * than in pixels. The deck is laid out proportionally to begin with, so a layout
 * arranged on one phone lands in the same place on a different screen size or
 * density, and survives the view being measured again. Pixels would pin a layout
 * to whichever device happened to save it.
 *
 * Only the slots the user actually moved are stored. Everything else falls back
 * to the computed default, so the deck keeps improving for untouched controls if
 * the default layout ever changes.
 */
object LayoutStore {

    private const val FILE = "steerium-layout"

    private var prefs: SharedPreferences? = null

    /** Live overrides, normalised. Read on every layout pass, so kept in memory. */
    private val overrides = mutableMapOf<String, RectF>()

    /** Slot ids. Stable strings, since they are persisted. */
    const val BRAKE = "brake"
    const val THROTTLE = "throttle"
    const val GEAR_DOWN = "gearDown"
    const val GEAR_UP = "gearUp"
    const val DPAD = "dpad"
    const val HORN = "horn"
    const val CRUISE = "cruise"
    const val HANDBRAKE = "handbrake"
    const val FACES = "faces"
    const val LS = "ls"
    const val BACK = "back"
    const val START = "start"
    const val RS = "rs"

    /** Human labels, for the editor's "selected: X" caption. */
    val labels = mapOf(
        BRAKE to "Brake", THROTTLE to "Throttle",
        GEAR_DOWN to "Gear down", GEAR_UP to "Gear up",
        DPAD to "D-pad", HORN to "Horn", CRUISE to "Cruise",
        HANDBRAKE to "Handbrake", FACES to "A / B / X / Y",
        LS to "LS", BACK to "Back", START to "Start", RS to "RS"
    )

    fun load(context: Context) {
        val p = context.applicationContext.getSharedPreferences(FILE, Context.MODE_PRIVATE)
        prefs = p

        overrides.clear()
        for ((key, value) in p.all) {
            val parts = (value as? String)?.split(',') ?: continue
            if (parts.size != 4) continue

            val nums = parts.mapNotNull { it.toFloatOrNull() }
            if (nums.size != 4) continue

            overrides[key] = RectF(nums[0], nums[1], nums[2], nums[3])
        }
    }

    fun get(id: String): RectF? = overrides[id]

    fun isCustomised(): Boolean = overrides.isNotEmpty()

    /** Stores one slot, given its pixel rect and the view size to normalise against. */
    fun put(id: String, rect: RectF, viewWidth: Float, viewHeight: Float) {
        if (viewWidth <= 0f || viewHeight <= 0f) return

        val n = RectF(
            rect.left / viewWidth,
            rect.top / viewHeight,
            rect.right / viewWidth,
            rect.bottom / viewHeight
        )
        overrides[id] = n
        prefs?.edit()?.putString(id, "${n.left},${n.top},${n.right},${n.bottom}")?.apply()
    }

    fun reset() {
        overrides.clear()
        prefs?.edit()?.clear()?.apply()
    }
}
