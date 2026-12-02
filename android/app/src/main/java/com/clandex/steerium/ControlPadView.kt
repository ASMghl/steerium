package com.clandex.steerium

import android.content.Context
import android.graphics.Canvas
import android.graphics.LinearGradient
import android.graphics.Paint
import android.graphics.Path
import android.graphics.RectF
import android.graphics.Shader
import android.os.SystemClock
import android.util.AttributeSet
import android.util.SparseIntArray
import android.view.HapticFeedbackConstants
import android.view.MotionEvent
import android.view.View

/**
 * Steerium's control deck.
 *
 * Grid, unchanged from the layout that was verified for overlaps:
 *
 *   deck            20% brake | 60% centre | 20% throttle
 *   centre row 1    GEAR down .................. GEAR up
 *   centre row 2    D-pad | HORN over CRUISE | A/B/X/Y
 *   centre row 3    LS | BACK | START | RS
 *
 * The finish is minimal rather than skeuomorphic: flat surfaces, hairline borders,
 * and one soft accent halo on press. Round buttons are hit-tested as circles,
 * because the diamond's bounding boxes overlap at their corners even when the
 * circles themselves are well clear.
 *
 * CRUISE is not one of the regular [PadButton]s below even though it lives in the
 * same middle column as HORN: those are all held bitmask buttons whose on-screen
 * colour is just "is this bit currently down", where CRUISE is a tap that toggles
 * a state the PC confirms back (see [ControlState.cruiseEngaged]) - closer in
 * spirit to the gear paddles' shift counter than to a face button, so it gets its
 * own rect, zone and draw path instead of forcing that into the shared shape.
 */
class ControlPadView @JvmOverloads constructor(
    context: Context,
    attrs: AttributeSet? = null,
    defStyleAttr: Int = 0
) : View(context, attrs, defStyleAttr) {

    private enum class Shape { RECT, CIRCLE, DPAD_ARM }

    private class PadButton(
        val bit: Int,
        val label: String,
        val shape: Shape = Shape.RECT
    ) {
        val rect = RectF()
        var flash = 0L

        /**
         * Re-read from [Palette] on every theme change rather than captured once
         * at construction - these objects outlive a theme swap, so a captured
         * colour would leave the deck painted in whichever theme was active when
         * the view happened to be built.
         */
        var accent = accentFor(bit)
            private set

        fun refreshAccent() {
            accent = accentFor(bit)
        }

        private companion object {
            fun accentFor(bit: Int) = when (bit) {
                PadButtons.GEAR_UP, PadButtons.GEAR_DOWN -> Palette.GEAR
                PadButtons.HORN -> Palette.HORN
                PadButtons.HANDBRAKE -> Palette.HANDBRAKE
                PadButtons.A -> Palette.FACE_A
                PadButtons.B -> Palette.FACE_B
                PadButtons.X -> Palette.FACE_X
                PadButtons.Y -> Palette.FACE_Y
                else -> Palette.NEUTRAL
            }
        }
    }

    private val density = resources.displayMetrics.density

    private val brakePanel = RectF()
    private val brakeTrack = RectF()
    private val throttlePanel = RectF()
    private val throttleTrack = RectF()

    private val dpadBounds = RectF()
    private val dpadPath = Path()

    /** The box the A/B/X/Y diamond is arranged inside. Its own slot, like the D-pad's. */
    private val facesBounds = RectF()

    private val cruiseRect = RectF()
    private var cruiseFlash = 0L

    /**
     * Every rect the layout editor can move, by [LayoutStore] id.
     *
     * These are the same RectF objects the drawing code uses, not copies, so
     * writing an override into one is immediately what gets painted. Clusters
     * (the D-pad, the face diamond) expose the box rather than their individual
     * arms and circles - those are re-derived from the box afterwards, so the
     * cluster keeps its shape while moving and resizing as one piece.
     */
    private val slots = linkedMapOf<String, RectF>()

    // ------------------------------------------------------------ edit mode ----

    /**
     * Layout editing. While on, the deck sends nothing to the PC - every touch
     * moves or resizes a control instead of pressing it, which is the only safe
     * way to drag a throttle pedal around without flooring the car.
     */
    var editing = false
        private set

    /** Told when the selection changes, so the host can show which control it is. */
    var onSelectionChanged: ((String?) -> Unit)? = null

    private var selected: String? = null
    private var dragMode = DragMode.NONE
    private var dragDx = 0f
    private var dragDy = 0f

    private enum class DragMode { NONE, MOVE, RESIZE }

    fun setEditing(on: Boolean) {
        if (editing == on) return
        editing = on

        // Anything held when the mode flips would otherwise stay held forever -
        // nothing is going to deliver its release to the other mode.
        ControlState.releaseAll()
        pointerZones.clear()

        if (!on) {
            selected = null
            onSelectionChanged?.invoke(null)
        }
        invalidate()
    }

    fun resetLayout() {
        LayoutStore.reset()
        selected = null
        onSelectionChanged?.invoke(null)
        requestLayout()

        // onSizeChanged will not fire if the size did not change, so redo the pass
        // directly - otherwise a reset silently does nothing until a rotation.
        if (width > 0 && height > 0) onSizeChanged(width, height, width, height)
        invalidate()
    }

    private val buttons = listOf(
        PadButton(PadButtons.GEAR_DOWN, "GEAR ▼"),
        PadButton(PadButtons.GEAR_UP, "GEAR ▲"),

        PadButton(PadButtons.DPAD_UP, "", Shape.DPAD_ARM),
        PadButton(PadButtons.DPAD_LEFT, "", Shape.DPAD_ARM),
        PadButton(PadButtons.DPAD_RIGHT, "", Shape.DPAD_ARM),
        PadButton(PadButtons.DPAD_DOWN, "", Shape.DPAD_ARM),

        // Horn takes the prime central slot; recentring moved to the status bar
        // since it is a setup action, not something you reach for while driving.
        PadButton(PadButtons.HORN, "HORN"),

        // Handbrake is a driving control, not a utility one, so it gets the
        // largest share of the middle column rather than a place among LS/BACK/
        // START/RS - it has to be findable without looking, mid-corner.
        PadButton(PadButtons.HANDBRAKE, "HANDBRAKE"),

        PadButton(PadButtons.Y, "Y", Shape.CIRCLE),
        PadButton(PadButtons.X, "X", Shape.CIRCLE),
        PadButton(PadButtons.B, "B", Shape.CIRCLE),
        PadButton(PadButtons.A, "A", Shape.CIRCLE),

        PadButton(PadButtons.LEFT_THUMB, "LS"),
        PadButton(PadButtons.BACK, "BACK"),
        PadButton(PadButtons.START, "START"),
        PadButton(PadButtons.RIGHT_THUMB, "RS")
    )

    private fun button(bit: Int) = buttons.first { it.bit == bit }

    private val pointerZones = SparseIntArray()

    private val fill = Paint(Paint.ANTI_ALIAS_FLAG)
    private val stroke = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.STROKE }
    private val halo = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.STROKE }
    private val label = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        textAlign = Paint.Align.CENTER
        isFakeBoldText = true
        color = Palette.TEXT
    }
    private val caption = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        textAlign = Paint.Align.CENTER
        isFakeBoldText = true
        letterSpacing = 0.14f
        color = Palette.TEXT_MUTED
    }
    private val readout = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        textAlign = Paint.Align.CENTER
        isFakeBoldText = true
        color = Palette.TEXT
    }

    private var backdrop: Shader? = null
    private var radius = 12f
    private var hairline = 1.5f

    /**
     * Re-reads every colour this view cached and repaints.
     *
     * Needed because the deck holds three kinds of captured colour: each button's
     * accent, the text Paints' colours, and the backdrop gradient (a Shader built
     * from two palette entries, normally only rebuilt on resize). A theme swap
     * touches none of those on its own.
     */
    fun refreshTheme() {
        for (b in buttons) b.refreshAccent()

        label.color = Palette.TEXT
        caption.color = Palette.TEXT_MUTED
        readout.color = Palette.TEXT

        rebuildBackdrop(width.toFloat(), height.toFloat())
        invalidate()
    }

    private fun rebuildBackdrop(width: Float, height: Float) {
        if (width <= 0f || height <= 0f) return
        backdrop = LinearGradient(
            0f, 0f, 0f, height,
            Palette.BACKDROP_TOP, Palette.BACKDROP, Shader.TileMode.CLAMP
        )
    }

    // ---------------------------------------------------------------- layout ----
    override fun onSizeChanged(w: Int, h: Int, oldw: Int, oldh: Int) {
        super.onSizeChanged(w, h, oldw, oldh)
        if (w <= 0 || h <= 0) return

        val width = w.toFloat()
        val height = h.toFloat()
        val shortEdge = minOf(width, height)

        rebuildBackdrop(width, height)

        radius = shortEdge * 0.038f
        hairline = (density * 1.1f).coerceAtLeast(1f)
        val gap = shortEdge * 0.030f

        val sideW = width * 0.20f
        val centreX0 = sideW + gap
        val centreX1 = width - sideW - gap

        brakePanel.set(gap * 0.6f, gap * 0.6f, sideW - gap * 0.4f, height - gap * 0.6f)
        throttlePanel.set(width - sideW + gap * 0.4f, gap * 0.6f, width - gap * 0.6f, height - gap * 0.6f)
        val cy0 = gap * 0.6f
        val cy1 = height - gap * 0.6f
        val ch = cy1 - cy0
        val cw = centreX1 - centreX0

        val gearH = ch * 0.19f
        val utilH = ch * 0.17f
        val midTop = cy0 + gearH + gap
        val midBottom = cy1 - utilH - gap

        val gearW = (cw - gap) / 2f
        button(PadButtons.GEAR_DOWN).rect.set(centreX0, cy0, centreX0 + gearW, cy0 + gearH)
        button(PadButtons.GEAR_UP).rect.set(centreX1 - gearW, cy0, centreX1, cy0 + gearH)

        val third = (cw - gap * 2f) / 3f
        val midH = midBottom - midTop

        // Both clusters get a square box centred in their column rather than the
        // full column rectangle. The arms and circles inside are sized off the
        // box's shorter side either way, so this changes nothing on screen - but
        // it makes the editor's outline hug what is actually drawn, instead of
        // floating around it with dead space above and below.
        squareIn(dpadBounds, centreX0, midTop, third, midH)

        // The middle column stacks three controls, sized by how urgently each is
        // reached for while driving rather than evenly: HANDBRAKE largest (grabbed
        // mid-corner, must be hit without looking), HORN next, and CRUISE smallest
        // since it is a deliberate one-off tap on a straight.
        val midColX0 = centreX0 + third + gap
        val midColX1 = midColX0 + third
        button(PadButtons.HORN).rect.set(
            midColX0, midTop + midH * 0.00f, midColX1, midTop + midH * 0.28f
        )
        cruiseRect.set(
            midColX0, midTop + midH * 0.33f, midColX1, midTop + midH * 0.55f
        )
        button(PadButtons.HANDBRAKE).rect.set(
            midColX0, midTop + midH * 0.60f, midColX1, midTop + midH * 1.00f
        )

        squareIn(facesBounds, centreX1 - third, midTop, third, midH)

        val util = listOf(PadButtons.LEFT_THUMB, PadButtons.BACK, PadButtons.START, PadButtons.RIGHT_THUMB)
        val utilW = (cw - gap * (util.size - 1)) / util.size
        util.forEachIndexed { i, bit ->
            val left = centreX0 + i * (utilW + gap)
            button(bit).rect.set(left, midBottom + gap, left + utilW, cy1)
        }

        label.textSize = (shortEdge * 0.050f).coerceIn(15f, 36f)
        caption.textSize = (shortEdge * 0.034f).coerceIn(11f, 24f)
        readout.textSize = (shortEdge * 0.072f).coerceIn(20f, 52f)
        stroke.strokeWidth = hairline

        // Defaults are now in place. Registering the slots, applying any saved
        // overrides on top, and re-deriving the dependent geometry all has to
        // happen in that order - the fader tracks and the D-pad arms are computed
        // *from* boxes the user may have just moved.
        registerSlots()
        applyOverrides(width, height)
        deriveFromSlots()
    }

    private fun registerSlots() {
        if (slots.isNotEmpty()) return

        slots[LayoutStore.BRAKE] = brakePanel
        slots[LayoutStore.THROTTLE] = throttlePanel
        slots[LayoutStore.GEAR_DOWN] = button(PadButtons.GEAR_DOWN).rect
        slots[LayoutStore.GEAR_UP] = button(PadButtons.GEAR_UP).rect
        slots[LayoutStore.DPAD] = dpadBounds
        slots[LayoutStore.HORN] = button(PadButtons.HORN).rect
        slots[LayoutStore.CRUISE] = cruiseRect
        slots[LayoutStore.HANDBRAKE] = button(PadButtons.HANDBRAKE).rect
        slots[LayoutStore.FACES] = facesBounds
        slots[LayoutStore.LS] = button(PadButtons.LEFT_THUMB).rect
        slots[LayoutStore.BACK] = button(PadButtons.BACK).rect
        slots[LayoutStore.START] = button(PadButtons.START).rect
        slots[LayoutStore.RS] = button(PadButtons.RIGHT_THUMB).rect
    }

    private fun applyOverrides(width: Float, height: Float) {
        for ((id, rect) in slots) {
            val n = LayoutStore.get(id) ?: continue
            rect.set(n.left * width, n.top * height, n.right * width, n.bottom * height)
        }
    }

    /** Rebuilds everything positioned relative to a slot rather than to the view. */
    private fun deriveFromSlots() {
        layoutFader(brakePanel, brakeTrack)
        layoutFader(throttlePanel, throttleTrack)
        layoutDpad(dpadBounds)
        layoutDiamond(facesBounds)
    }

    /** Largest square that fits in the given box, centred in it. */
    private fun squareIn(out: RectF, left: Float, top: Float, w: Float, h: Float) {
        val side = minOf(w, h)
        val cx = left + w / 2f
        val cy = top + h / 2f
        out.set(cx - side / 2f, cy - side / 2f, cx + side / 2f, cy + side / 2f)
    }

    private fun layoutFader(panel: RectF, track: RectF) {
        val w = panel.width() * 0.115f
        track.set(
            panel.centerX() - w,
            panel.top + panel.height() * 0.155f,
            panel.centerX() + w,
            panel.bottom - panel.height() * 0.135f
        )
    }

    /**
     * Arranges the four arms inside [box].
     *
     * [box] is the editable slot, so this is re-run whenever it moves or resizes.
     * Note it does not write back to dpadBounds: that IS the box, and squaring it
     * up here would shrink the slot a little on every layout pass.
     */
    private fun layoutDpad(box: RectF) {
        val size = minOf(box.width(), box.height()) * 0.92f
        val cx = box.centerX()
        val cy = box.centerY()
        val arm = size / 2f
        val half = size / 6f

        button(PadButtons.DPAD_UP).rect.set(cx - half, cy - arm, cx + half, cy - half)
        button(PadButtons.DPAD_DOWN).rect.set(cx - half, cy + half, cx + half, cy + arm)
        button(PadButtons.DPAD_LEFT).rect.set(cx - arm, cy - half, cx - half, cy + half)
        button(PadButtons.DPAD_RIGHT).rect.set(cx + half, cy - half, cx + arm, cy + half)

        val r = half * 0.42f
        dpadPath.reset()
        dpadPath.addRoundRect(
            RectF(cx - half, cy - arm, cx + half, cy + arm), r, r, Path.Direction.CW
        )
        dpadPath.addRoundRect(
            RectF(cx - arm, cy - half, cx + arm, cy + half), r, r, Path.Direction.CW
        )
    }

    private fun layoutDiamond(box: RectF) {
        val size = minOf(box.width(), box.height()) * 0.96f
        val cx = box.centerX()
        val cy = box.centerY()
        val spread = size / 2f
        val r = size / 5.6f

        fun place(bit: Int, dx: Float, dy: Float) {
            button(bit).rect.set(cx + dx - r, cy + dy - r, cx + dx + r, cy + dy + r)
        }

        place(PadButtons.Y, 0f, -spread + r)
        place(PadButtons.A, 0f, spread - r)
        place(PadButtons.X, -spread + r, 0f)
        place(PadButtons.B, spread - r, 0f)
    }

    // ----------------------------------------------------------------- touch ----
    override fun onTouchEvent(event: MotionEvent): Boolean {
        if (editing) return editTouch(event)

        when (event.actionMasked) {
            MotionEvent.ACTION_DOWN, MotionEvent.ACTION_POINTER_DOWN -> {
                val index = event.actionIndex
                val id = event.getPointerId(index)
                val zone = zoneAt(event.getX(index), event.getY(index))
                pointerZones.put(id, zone)
                press(zone, event.getY(index))
            }

            MotionEvent.ACTION_MOVE -> {
                for (i in 0 until event.pointerCount) {
                    when (pointerZones.get(event.getPointerId(i), ZONE_NONE)) {
                        ZONE_BRAKE -> ControlState.brake = faderValue(brakeTrack, event.getY(i))
                        ZONE_THROTTLE -> ControlState.throttle = faderValue(throttleTrack, event.getY(i))
                    }
                }
                invalidate()
            }

            MotionEvent.ACTION_UP, MotionEvent.ACTION_POINTER_UP -> {
                val id = event.getPointerId(event.actionIndex)
                release(pointerZones.get(id, ZONE_NONE))
                pointerZones.delete(id)
                refreshButtons()
                if (event.actionMasked == MotionEvent.ACTION_UP) performClick()
                invalidate()
            }

            MotionEvent.ACTION_CANCEL -> {
                pointerZones.clear()
                ControlState.releaseAll()
                invalidate()
            }
        }
        return true
    }

    override fun performClick(): Boolean {
        super.performClick()
        return true
    }

    // -------------------------------------------------------- edit-mode touch ----

    /**
     * Single-pointer only, deliberately. Editing is a deliberate, one-at-a-time
     * act, and honouring extra fingers here would mean deciding what a second
     * drag on a different control should do mid-gesture.
     */
    private fun editTouch(event: MotionEvent): Boolean {
        val x = event.x
        val y = event.y

        when (event.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                // The resize corner of the already-selected slot wins over picking
                // a different one, since it deliberately overhangs the edge and
                // may sit on top of a neighbour.
                val current = selected?.let { slots[it] }
                if (current != null && inHandle(current, x, y)) {
                    dragMode = DragMode.RESIZE
                    return true
                }

                val hit = slotAt(x, y)
                if (hit == null) {
                    selected = null
                    dragMode = DragMode.NONE
                    onSelectionChanged?.invoke(null)
                    invalidate()
                    return true
                }

                selected = hit
                onSelectionChanged?.invoke(hit)

                val rect = slots.getValue(hit)
                dragMode = DragMode.MOVE
                dragDx = x - rect.left
                dragDy = y - rect.top
                invalidate()
            }

            MotionEvent.ACTION_MOVE -> {
                val id = selected ?: return true
                val rect = slots[id] ?: return true

                when (dragMode) {
                    DragMode.MOVE -> {
                        val w = rect.width()
                        val h = rect.height()
                        val left = (x - dragDx).coerceIn(0f, width - w)
                        val top = (y - dragDy).coerceIn(0f, height - h)
                        rect.set(left, top, left + w, top + h)
                    }

                    DragMode.RESIZE -> {
                        val minSize = MIN_SLOT_DP * density
                        rect.right = x.coerceIn(rect.left + minSize, width.toFloat())
                        rect.bottom = y.coerceIn(rect.top + minSize, height.toFloat())
                    }

                    DragMode.NONE -> return true
                }

                deriveFromSlots()
                invalidate()
            }

            MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> {
                val id = selected
                if (dragMode != DragMode.NONE && id != null) {
                    LayoutStore.put(id, slots.getValue(id), width.toFloat(), height.toFloat())
                }
                dragMode = DragMode.NONE
                if (event.actionMasked == MotionEvent.ACTION_UP) performClick()
            }
        }
        return true
    }

    /** Topmost slot under the point. Reversed, so the last-drawn wins a overlap. */
    private fun slotAt(x: Float, y: Float): String? =
        slots.entries.reversed().firstOrNull { it.value.contains(x, y) }?.key

    private fun inHandle(rect: RectF, x: Float, y: Float): Boolean {
        val r = HANDLE_DP * density
        val dx = x - rect.right
        val dy = y - rect.bottom
        return dx * dx + dy * dy <= r * r * 1.6f
    }

    private fun zoneAt(x: Float, y: Float): Int {
        if (brakePanel.contains(x, y)) return ZONE_BRAKE
        if (throttlePanel.contains(x, y)) return ZONE_THROTTLE
        if (cruiseRect.contains(x, y)) return ZONE_CRUISE

        buttons.forEachIndexed { i, b ->
            val hit = if (b.shape == Shape.CIRCLE) {
                val r = minOf(b.rect.width(), b.rect.height()) / 2f
                val dx = x - b.rect.centerX()
                val dy = y - b.rect.centerY()
                dx * dx + dy * dy <= r * r
            } else {
                b.rect.contains(x, y)
            }
            if (hit) return i
        }
        return ZONE_NONE
    }

    private fun press(zone: Int, y: Float) {
        when (zone) {
            ZONE_BRAKE -> ControlState.brake = faderValue(brakeTrack, y)
            ZONE_THROTTLE -> ControlState.throttle = faderValue(throttleTrack, y)
            ZONE_NONE -> Unit
            ZONE_CRUISE -> {
                // A tap, not a hold: the PC acts on each increment of this counter
                // exactly like a gear shift, so releasing the finger does not need
                // to send anything of its own.
                ControlState.cruiseToggle++
                cruiseFlash = SystemClock.uptimeMillis()
                if (Settings.haptics) performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY)
                postInvalidateDelayed(FLASH_MS)
            }
            else -> {
                buttons[zone].flash = SystemClock.uptimeMillis()
                refreshButtons()
                if (Settings.haptics) performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY)
                postInvalidateDelayed(FLASH_MS)
            }
        }
        invalidate()
    }

    private fun release(zone: Int) {
        when (zone) {
            ZONE_BRAKE -> ControlState.brake = 0f
            ZONE_THROTTLE -> ControlState.throttle = 0f
        }
    }

    private fun refreshButtons() {
        var bits = 0
        for (i in 0 until pointerZones.size()) {
            val zone = pointerZones.valueAt(i)
            if (zone >= 0) bits = bits or buttons[zone].bit
        }
        ControlState.buttons = bits
    }

    /** Fixed scale along the knob's travel: bottom of the track is 0%, top is 100%. */
    private fun faderValue(track: RectF, y: Float): Float {
        val knob = knobHeight(track)
        val top = track.top + knob / 2f
        val bottom = track.bottom - knob / 2f
        if (bottom <= top) return 0f
        return ((bottom - y.coerceIn(top, bottom)) / (bottom - top)).coerceIn(0f, 1f)
    }

    private fun knobHeight(track: RectF) = (track.height() * 0.10f).coerceAtLeast(22f * density)

    // ------------------------------------------------------------------ draw ----
    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)

        backdrop?.let {
            fill.shader = it
            canvas.drawRect(0f, 0f, width.toFloat(), height.toFloat(), fill)
            fill.shader = null
        }

        drawFader(canvas, brakePanel, brakeTrack, ControlState.brake,
            resources.getString(R.string.brake), Palette.BRAKE)
        drawFader(canvas, throttlePanel, throttleTrack, ControlState.throttle,
            resources.getString(R.string.throttle), Palette.THROTTLE)

        val now = SystemClock.uptimeMillis()
        val held = ControlState.buttons

        drawDpad(canvas, now, held)

        for (b in buttons) {
            if (b.shape == Shape.DPAD_ARM) continue
            val down = isDown(b, now, held)
            if (b.shape == Shape.CIRCLE) drawCircleButton(canvas, b, down)
            else drawRectButton(canvas, b, down)
        }

        drawCruiseButton(canvas, now)

        if (editing) drawEditOverlay(canvas)
    }

    /**
     * Outlines every movable slot, and gives the selected one a resize handle.
     *
     * Drawn over the finished deck rather than replacing it, so what is being
     * arranged still looks like the thing it will be - moving an unlabelled grey
     * box around tells you nothing about whether your thumb will reach the horn.
     */
    private fun drawEditOverlay(canvas: Canvas) {
        fill.shader = null

        for ((id, rect) in slots) {
            val chosen = id == selected

            fill.color = Palette.alpha(if (chosen) Palette.CYAN else Palette.TEXT_MUTED, 0.10f)
            canvas.drawRoundRect(rect, radius, radius, fill)

            stroke.color = if (chosen) Palette.CYAN else Palette.alpha(Palette.TEXT_MUTED, 0.55f)
            stroke.strokeWidth = if (chosen) hairline * 2.4f else hairline * 1.2f
            canvas.drawRoundRect(rect, radius, radius, stroke)
        }

        val rect = selected?.let { slots[it] } ?: return

        // Bottom-right grab handle, overhanging the corner so it stays reachable
        // even when the slot has been shrunk to its minimum.
        val r = HANDLE_DP * density
        fill.color = Palette.CYAN
        canvas.drawCircle(rect.right, rect.bottom, r, fill)

        fill.color = Palette.BACKDROP
        canvas.drawCircle(rect.right, rect.bottom, r * 0.42f, fill)

        stroke.strokeWidth = hairline
    }

    private fun isDown(b: PadButton, now: Long, held: Int) =
        (held and b.bit) != 0 || (now - b.flash < FLASH_MS)

    /** One soft ring at low alpha. Restraint is the whole point of the look. */
    private fun glow(canvas: Canvas, rect: RectF, r: Float, accent: Int) {
        halo.color = Palette.alpha(accent, 0.22f)
        halo.strokeWidth = hairline * 5f
        canvas.drawRoundRect(rect, r, r, halo)
        halo.color = Palette.alpha(accent, 0.40f)
        halo.strokeWidth = hairline * 2.2f
        canvas.drawRoundRect(rect, r, r, halo)
    }

    private fun drawFader(
        canvas: Canvas, panel: RectF, track: RectF, value: Float, name: String, accent: Int
    ) {
        fill.shader = null
        fill.color = Palette.SURFACE
        canvas.drawRoundRect(panel, radius, radius, fill)

        stroke.color = if (value > 0.01f) Palette.alpha(accent, 0.55f) else Palette.HAIRLINE
        stroke.strokeWidth = hairline
        canvas.drawRoundRect(panel, radius, radius, stroke)

        caption.color = Palette.TEXT_MUTED
        canvas.drawText(name, panel.centerX(), panel.top + caption.textSize * 2.2f, caption)

        val trackRadius = track.width() / 2f
        fill.color = Palette.TRACK
        canvas.drawRoundRect(track, trackRadius, trackRadius, fill)

        val knob = knobHeight(track)
        val travelTop = track.top + knob / 2f
        val travelBottom = track.bottom - knob / 2f
        val knobY = travelBottom - (travelBottom - travelTop) * value

        if (value > 0.004f) {
            fill.shader = LinearGradient(
                track.left, knobY, track.left, track.bottom,
                accent, Palette.alpha(accent, 0.45f), Shader.TileMode.CLAMP
            )
            canvas.drawRoundRect(
                RectF(track.left, knobY, track.right, track.bottom), trackRadius, trackRadius, fill
            )
            fill.shader = null
        }

        drawKnob(canvas, panel, knobY, knob, accent, value > 0.01f)

        readout.color = if (value > 0.01f) accent else Palette.TEXT_MUTED
        canvas.drawText(
            "${(value * 100f).toInt()}%",
            panel.centerX(),
            panel.bottom - readout.textSize * 0.55f,
            readout
        )
    }

    /** A clean pill. No ribbing, no label — the readout below carries the value. */
    private fun drawKnob(
        canvas: Canvas, panel: RectF, centreY: Float, knobH: Float, accent: Int, active: Boolean
    ) {
        val knobW = panel.width() * 0.40f
        val r = RectF(
            panel.centerX() - knobW / 2f, centreY - knobH / 2f,
            panel.centerX() + knobW / 2f, centreY + knobH / 2f
        )
        val kr = knobH / 2f

        if (active) glow(canvas, r, kr, accent)

        fill.shader = LinearGradient(
            r.left, r.top, r.left, r.bottom,
            Palette.SURFACE_RAISED, Palette.SURFACE, Shader.TileMode.CLAMP
        )
        canvas.drawRoundRect(r, kr, kr, fill)
        fill.shader = null

        stroke.color = if (active) accent else Palette.HAIRLINE
        stroke.strokeWidth = hairline * 1.4f
        canvas.drawRoundRect(r, kr, kr, stroke)

        // A single accent bar reads as a grip without any texture.
        fill.color = if (active) accent else Palette.NEUTRAL
        val barW = r.width() * 0.34f
        val barH = (hairline * 1.6f).coerceAtLeast(2f)
        canvas.drawRoundRect(
            RectF(r.centerX() - barW / 2f, r.centerY() - barH / 2f,
                  r.centerX() + barW / 2f, r.centerY() + barH / 2f),
            barH, barH, fill
        )
    }

    private fun drawRectButton(canvas: Canvas, b: PadButton, down: Boolean) {
        val r = b.rect
        if (down) glow(canvas, r, radius, b.accent)

        fill.shader = null
        fill.color = if (down) Palette.alpha(b.accent, 0.16f) else Palette.SURFACE
        canvas.drawRoundRect(r, radius, radius, fill)

        stroke.color = if (down) b.accent else Palette.HAIRLINE
        stroke.strokeWidth = if (down) hairline * 1.6f else hairline
        canvas.drawRoundRect(r, radius, radius, stroke)

        val paint = if (b.label.length > 3) caption else label
        paint.color = if (down) b.accent else Palette.TEXT
        canvas.drawText(b.label, r.centerX(), r.centerY() + paint.textSize * 0.35f, paint)
        paint.color = if (paint === caption) Palette.TEXT_MUTED else Palette.TEXT
    }

    /**
     * Styled like [drawRectButton], but colour tracks [ControlState.cruiseEngaged]
     * (confirmed by the PC) rather than whether a finger is currently on it - a tap
     * flashes for feel, then the button settles into whichever of the two states
     * the PC actually landed in, which is not always the one that was tapped for:
     * a press that could not engage (too slow, no telemetry) leaves it blue.
     */
    private fun drawCruiseButton(canvas: Canvas, now: Long) {
        val engaged = ControlState.cruiseEngaged
        val flashing = now - cruiseFlash < FLASH_MS
        val accent = if (engaged) Palette.CRUISE_ON else Palette.CRUISE_OFF
        val r = cruiseRect

        if (engaged || flashing) glow(canvas, r, radius, accent)

        fill.shader = null
        fill.color = if (engaged) Palette.alpha(accent, 0.20f)
                     else if (flashing) Palette.alpha(accent, 0.16f)
                     else Palette.SURFACE
        canvas.drawRoundRect(r, radius, radius, fill)

        stroke.color = if (engaged) accent else Palette.alpha(accent, 0.55f)
        stroke.strokeWidth = if (engaged) hairline * 1.6f else hairline
        canvas.drawRoundRect(r, radius, radius, stroke)

        caption.color = if (engaged) accent else Palette.TEXT_MUTED
        canvas.drawText("CRUISE", r.centerX(), r.centerY() + caption.textSize * 0.35f, caption)
        caption.color = Palette.TEXT_MUTED
    }

    private fun drawCircleButton(canvas: Canvas, b: PadButton, down: Boolean) {
        val cx = b.rect.centerX()
        val cy = b.rect.centerY()
        val rad = minOf(b.rect.width(), b.rect.height()) / 2f

        if (down) {
            halo.color = Palette.alpha(b.accent, 0.22f)
            halo.strokeWidth = hairline * 5f
            canvas.drawCircle(cx, cy, rad, halo)
            halo.color = Palette.alpha(b.accent, 0.40f)
            halo.strokeWidth = hairline * 2.2f
            canvas.drawCircle(cx, cy, rad, halo)
        }

        fill.shader = null
        fill.color = if (down) Palette.alpha(b.accent, 0.20f) else Palette.SURFACE
        canvas.drawCircle(cx, cy, rad, fill)

        stroke.color = if (down) b.accent else Palette.alpha(b.accent, 0.55f)
        stroke.strokeWidth = if (down) hairline * 1.8f else hairline * 1.2f
        canvas.drawCircle(cx, cy, rad, stroke)

        label.color = b.accent
        canvas.drawText(b.label, cx, cy + label.textSize * 0.36f, label)
        label.color = Palette.TEXT
    }

    private fun drawDpad(canvas: Canvas, now: Long, held: Int) {
        if (dpadPath.isEmpty) return

        val anyDown = buttons.any { it.shape == Shape.DPAD_ARM && isDown(it, now, held) }

        fill.shader = null
        fill.color = if (anyDown) Palette.SURFACE_RAISED else Palette.SURFACE
        canvas.drawPath(dpadPath, fill)

        stroke.color = if (anyDown) Palette.alpha(Palette.CYAN, 0.6f) else Palette.HAIRLINE
        stroke.strokeWidth = hairline
        canvas.drawPath(dpadPath, stroke)

        for (b in buttons) {
            if (b.shape != Shape.DPAD_ARM) continue
            drawArrow(canvas, b, isDown(b, now, held))
        }
    }

    private fun drawArrow(canvas: Canvas, b: PadButton, down: Boolean) {
        val r = b.rect
        val size = minOf(r.width(), r.height()) * 0.26f
        val cx = r.centerX()
        val cy = r.centerY()
        val path = Path()

        when (b.bit) {
            PadButtons.DPAD_UP -> {
                path.moveTo(cx, cy - size); path.lineTo(cx + size, cy + size * 0.72f)
                path.lineTo(cx - size, cy + size * 0.72f)
            }
            PadButtons.DPAD_DOWN -> {
                path.moveTo(cx, cy + size); path.lineTo(cx + size, cy - size * 0.72f)
                path.lineTo(cx - size, cy - size * 0.72f)
            }
            PadButtons.DPAD_LEFT -> {
                path.moveTo(cx - size, cy); path.lineTo(cx + size * 0.72f, cy - size)
                path.lineTo(cx + size * 0.72f, cy + size)
            }
            else -> {
                path.moveTo(cx + size, cy); path.lineTo(cx - size * 0.72f, cy - size)
                path.lineTo(cx - size * 0.72f, cy + size)
            }
        }
        path.close()

        fill.shader = null
        fill.color = if (down) Palette.CYAN else Palette.TEXT_MUTED
        canvas.drawPath(path, fill)
    }

    private companion object {
        const val ZONE_NONE = -1
        const val ZONE_BRAKE = -2
        const val ZONE_THROTTLE = -3
        const val ZONE_CRUISE = -4

        const val FLASH_MS = 140L

        /** Radius of the resize grab handle, in dp. */
        const val HANDLE_DP = 13f

        /** Smallest a slot can be resized to, in dp - below this it stops being hittable. */
        const val MIN_SLOT_DP = 44f
    }
}
