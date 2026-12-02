package com.clandex.steerium

/**
 * The binary sample frame, protocol 6.
 *
 * Replaces the v5 JSON line, which cost far more than it looked like it did. Every
 * sample ran through `String.format` with six `%.6f` conversions - hundreds of
 * microseconds and a fistful of garbage each, 240 times a second - and arrived as
 * ~140 bytes the PC then had to hand to a JSON parser. This is 32 fixed bytes
 * written into a reused buffer with no allocation on either side.
 *
 * Over the cable that mostly buys back CPU and GC jitter rather than bandwidth,
 * which is not scarce there - but the jitter is exactly what a steering axis
 * sampled every 4 ms notices.
 *
 * Layout, little-endian throughout:
 *
 * ```
 *  off size field
 *   0   2   sync 'S' 'T'
 *   2   1   version (6)
 *   3   1   flags (reserved, 0)
 *   4   4   timestamp, ms
 *   8   2   quaternion x, i16, value * 32767
 *  10   2   quaternion y
 *  12   2   quaternion z
 *  14   2   quaternion w
 *  16   2   throttle, u16, value * 65535
 *  18   2   brake
 *  20   4   held button mask
 *  24   2   recenter counter
 *  26   2   cruise-toggle counter
 *  28   2   steering range, degrees
 *  30   2   checksum of bytes 0..29
 * ```
 *
 * Quantising the quaternion to i16 gives about 0.0035 degrees of angular
 * resolution, roughly four times finer than one step of the 16-bit axis it
 * eventually drives, so nothing measurable is lost.
 */
object Frame {

    const val SIZE = 32
    const val VERSION = 6

    const val SYNC0 = 'S'.code.toByte()
    const val SYNC1 = 'T'.code.toByte()

    /**
     * Writes one sample into [out], which must be at least [SIZE] long.
     *
     * The buffer is caller-owned and reused between samples - this allocates
     * nothing, which is the whole point of it.
     */
    fun encode(
        out: ByteArray,
        timestampMs: Long,
        qx: Float,
        qy: Float,
        qz: Float,
        qw: Float,
        throttle: Float,
        brake: Float,
        buttons: Int,
        recenter: Int,
        cruiseToggle: Int,
        rangeDegrees: Int
    ) {
        out[0] = SYNC0
        out[1] = SYNC1
        out[2] = VERSION.toByte()
        out[3] = 0

        putInt(out, 4, timestampMs.toInt())

        putShort(out, 8, quantise(qx))
        putShort(out, 10, quantise(qy))
        putShort(out, 12, quantise(qz))
        putShort(out, 14, quantise(qw))

        putShort(out, 16, unitToU16(throttle))
        putShort(out, 18, unitToU16(brake))

        putInt(out, 20, buttons)

        putShort(out, 24, recenter)
        putShort(out, 26, cruiseToggle)
        putShort(out, 28, rangeDegrees)

        putShort(out, 30, checksum(out))
    }

    /** Sum of the payload bytes. Guards the resync path against a false sync match. */
    fun checksum(buf: ByteArray, offset: Int = 0): Int {
        var sum = 0
        for (i in offset until offset + SIZE - 2) sum += buf[i].toInt() and 0xFF
        return sum and 0xFFFF
    }

    /**
     * -1..1 to i16.
     *
     * Clamped to -32767 rather than the representable -32768 so the mapping stays
     * symmetric - an off-by-one at full lock in one direction only would show up
     * as a steering axis that cannot quite reach the same angle both ways.
     */
    private fun quantise(v: Float): Int {
        val scaled = (v * 32767f).toInt()
        return scaled.coerceIn(-32767, 32767)
    }

    private fun unitToU16(v: Float): Int =
        (v.coerceIn(0f, 1f) * 65535f).toInt().coerceIn(0, 65535)

    private fun putShort(buf: ByteArray, at: Int, value: Int) {
        buf[at] = (value and 0xFF).toByte()
        buf[at + 1] = ((value ushr 8) and 0xFF).toByte()
    }

    private fun putInt(buf: ByteArray, at: Int, value: Int) {
        buf[at] = (value and 0xFF).toByte()
        buf[at + 1] = ((value ushr 8) and 0xFF).toByte()
        buf[at + 2] = ((value ushr 16) and 0xFF).toByte()
        buf[at + 3] = ((value ushr 24) and 0xFF).toByte()
    }
}
