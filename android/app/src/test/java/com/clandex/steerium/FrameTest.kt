package com.clandex.steerium

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

/**
 * Pins the binary wire format from the phone's end.
 *
 * [GOLDEN] is byte-for-byte the same constant as `FrameTests.Golden` in the PC
 * test suite. The encoder here and the decoder there are hand-written mirrors of
 * one another, and a disagreement between them - a swapped offset, a sign, an
 * endianness - would not throw anywhere. It would just quietly produce a wrong
 * steering angle. Both suites asserting the identical bytes is what turns that
 * into a failing test on whichever side moved.
 */
class FrameTest {

    private fun hex(bytes: ByteArray) = bytes.joinToString("") { "%02x".format(it) }

    /**
     * The encoding of one fully-populated sample. Do not "fix" this to match the
     * code: if it fails, either the format changed on purpose - in which case
     * update it here and in the PC suite together - or something broke.
     */
    private val GOLDEN = "535406002a000000cc0c67e666263273" +
        "ffbfff3fa50000000700030038041408"

    private fun sample(out: ByteArray) = Frame.encode(
        out,
        timestampMs = 42,
        qx = 0.1f, qy = -0.2f, qz = 0.3f, qw = 0.9f,
        throttle = 0.75f, brake = 0.25f,
        buttons = 0b1010_0101,
        recenter = 7,
        cruiseToggle = 3,
        rangeDegrees = 1080
    )

    @Test
    fun `encodes the golden vector exactly`() {
        val buf = ByteArray(Frame.SIZE)
        sample(buf)
        assertEquals(GOLDEN, hex(buf))
    }

    @Test
    fun `frame is the advertised size`() {
        assertEquals(32, Frame.SIZE)
    }

    @Test
    fun `starts with the sync bytes and version`() {
        val buf = ByteArray(Frame.SIZE)
        sample(buf)
        assertEquals('S'.code.toByte(), buf[0])
        assertEquals('T'.code.toByte(), buf[1])
        assertEquals(Frame.VERSION.toByte(), buf[2])
    }

    @Test
    fun `checksum covers the payload and lands in the last two bytes`() {
        val buf = ByteArray(Frame.SIZE)
        sample(buf)

        val stored = (buf[30].toInt() and 0xFF) or ((buf[31].toInt() and 0xFF) shl 8)
        assertEquals(Frame.checksum(buf), stored)
    }

    @Test
    fun `a changed payload byte breaks the checksum`() {
        val buf = ByteArray(Frame.SIZE)
        sample(buf)
        val before = Frame.checksum(buf)

        buf[20] = (buf[20] + 1).toByte()
        assertTrue(Frame.checksum(buf) != before)
    }

    /**
     * Full lock has to quantise to the same magnitude both ways, or the wheel
     * reaches very slightly further one way than the other.
     */
    @Test
    fun `quantisation is symmetric at full scale`() {
        val pos = ByteArray(Frame.SIZE)
        val neg = ByteArray(Frame.SIZE)

        Frame.encode(pos, 0, 1f, 0f, 0f, 0f, 0f, 0f, 0, 0, 0, 900)
        Frame.encode(neg, 0, -1f, 0f, 0f, 0f, 0f, 0f, 0, 0, 0, 900)

        assertEquals(32767, readShort(pos, 8))
        assertEquals(-32767, readShort(neg, 8))
    }

    @Test
    fun `out of range values are clamped rather than wrapping`() {
        val buf = ByteArray(Frame.SIZE)

        // A quaternion component should never exceed 1, but a wrap here would flip
        // the steering to full opposite lock rather than merely being wrong.
        Frame.encode(buf, 0, 2f, 0f, 0f, 0f, 5f, -3f, 0, 0, 0, 900)

        assertEquals(32767, readShort(buf, 8))
        assertEquals(65535, readUShort(buf, 16))
        assertEquals(0, readUShort(buf, 18))
    }

    @Test
    fun `writes little endian`() {
        val buf = ByteArray(Frame.SIZE)
        Frame.encode(buf, 0, 0f, 0f, 0f, 0f, 0f, 0f, 0x04030201, 0, 0, 900)

        assertEquals(0x01, buf[20].toInt() and 0xFF)
        assertEquals(0x02, buf[21].toInt() and 0xFF)
        assertEquals(0x03, buf[22].toInt() and 0xFF)
        assertEquals(0x04, buf[23].toInt() and 0xFF)
    }

    @Test
    fun `encoding twice into the same buffer gives the same bytes`() {
        val a = ByteArray(Frame.SIZE)
        val b = ByteArray(Frame.SIZE)
        sample(a)
        sample(b)
        assertEquals(hex(a), hex(b))
    }

    private fun readShort(buf: ByteArray, at: Int): Int =
        ((buf[at].toInt() and 0xFF) or ((buf[at + 1].toInt() and 0xFF) shl 8)).toShort().toInt()

    private fun readUShort(buf: ByteArray, at: Int): Int =
        (buf[at].toInt() and 0xFF) or ((buf[at + 1].toInt() and 0xFF) shl 8)
}
