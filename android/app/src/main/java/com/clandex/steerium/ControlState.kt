package com.clandex.steerium

/**
 * Live state of the on-screen driving controls, written by the touch handler and
 * read by the sensor thread when it builds each outgoing sample.
 *
 * The gear and recenter fields are monotonic counters rather than pressed/released
 * flags: the PC acts on each increment, so a shift still lands even if the sample
 * carrying it never makes it across.
 */
object ControlState {
    @Volatile var throttle = 0f
    @Volatile var brake = 0f

    /** Held buttons, in [PadButtons] layout. Matches the PC's PadButtons.cs. */
    @Volatile var buttons = 0

    /** Discrete action, so a counter rather than a held flag. */
    @Volatile var recenter = 0

    /** Discrete action (a tap of the CRUISE button), so a counter rather than a held flag. */
    @Volatile var cruiseToggle = 0

    /**
     * Whether the PC has cruise control actually engaged right now. Not a local
     * guess from the last tap: the PC can also disengage this on its own (a hard
     * brake, losing telemetry), so this only ever reflects the state the PC most
     * recently reported back down the link - see TcpServer.onCruiseState.
     */
    @Volatile var cruiseEngaged = false

    fun releasePedals() {
        throttle = 0f
        brake = 0f
    }

    fun releaseAll() {
        releasePedals()
        buttons = 0
    }
}

/**
 * Button bit layout. Must stay in step with PadButtons.cs on the PC.
 *
 * Semantic rather than XInput's own masks: the gear paddles stay separate so the
 * PC can remap them to whatever the game expects.
 */
object PadButtons {
    const val A = 1 shl 0
    const val B = 1 shl 1
    const val X = 1 shl 2
    const val Y = 1 shl 3
    const val DPAD_UP = 1 shl 4
    const val DPAD_DOWN = 1 shl 5
    const val DPAD_LEFT = 1 shl 6
    const val DPAD_RIGHT = 1 shl 7
    const val START = 1 shl 8
    const val BACK = 1 shl 9
    const val LEFT_THUMB = 1 shl 10
    const val RIGHT_THUMB = 1 shl 11
    const val GEAR_UP = 1 shl 12
    const val GEAR_DOWN = 1 shl 13
    const val HORN = 1 shl 14
    const val HANDBRAKE = 1 shl 15
}
