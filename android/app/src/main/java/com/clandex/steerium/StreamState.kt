package com.clandex.steerium

object StreamState {
    @Volatile var running = false
    @Volatile var port = 0
    @Volatile var clients = 0
    @Volatile var samplesSent = 0L
    @Volatile var sensorHz = 0.0
    @Volatile var lastError: String? = null

    /** Last rumble level received from the game, 0-255. For the on-screen readout. */
    @Volatile var rumble = 0

    val lastQuaternion = floatArrayOf(0f, 0f, 0f, 1f)
}
