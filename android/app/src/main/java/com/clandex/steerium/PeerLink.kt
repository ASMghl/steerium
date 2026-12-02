package com.clandex.steerium

import android.os.Process
import android.util.Log
import java.io.BufferedReader
import java.io.InputStream
import java.io.InputStreamReader
import java.io.OutputStream

/**
 * One connected PC, over whatever carried it.
 *
 * Holds a **single-slot mailbox**: a sample offered while the previous one is
 * still going out overwrites it rather than queueing behind it. That is what keeps
 * latency bounded when the link is slower than the sensor. A queue would let a
 * backlog build until the PC was steering from where the phone was a second ago;
 * this way a slow link simply delivers fewer samples, each of them current.
 *
 * That property is what keeps a slow or briefly stalled link honest: the stream
 * blocks once the socket buffer fills, so the writer below naturally settles at
 * whatever rate the link sustains, always sending the newest sample rather than
 * the oldest queued one.
 */
class PeerLink(
    private val input: InputStream,
    private val output: OutputStream,
    private val label: String,
    private val hub: LinkHub
) : Runnable {

    private val lock = java.lang.Object()

    /** Where offer() leaves the newest sample. Sized for a v5 JSON line too. */
    private val mailbox = ByteArray(256)
    private val outBuf = ByteArray(256)
    private var pendingLen = 0
    private var hasPending = false

    /**
     * Set once the PC says it speaks protocol 6. Until then this peer gets JSON,
     * so an older PC build still works against a current phone.
     */
    @Volatile
    var wantsBinary = false
        private set

    @Volatile
    private var alive = true

    fun offer(frame: ByteArray, len: Int) {
        synchronized(lock) {
            System.arraycopy(frame, 0, mailbox, 0, len)
            pendingLen = len
            hasPending = true
            lock.notify()
        }
    }

    fun close() {
        alive = false
        synchronized(lock) { lock.notifyAll() }
        runCatching { input.close() }
        runCatching { output.close() }
    }

    override fun run() {
        // The write path is the entire input latency budget, so it asks for the
        // scheduling class Android reserves for audio rather than competing with
        // ordinary background work.
        Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_AUDIO)

        startReadThread()

        try {
            while (alive) {
                var len: Int
                synchronized(lock) {
                    while (alive && !hasPending) lock.wait()
                    len = pendingLen
                    System.arraycopy(mailbox, 0, outBuf, 0, len)
                    hasPending = false
                }
                if (!alive) break

                // One write per frame, unbuffered. A BufferedOutputStream here
                // would coalesce frames and add exactly the delay we are trying
                // to remove.
                output.write(outBuf, 0, len)
                output.flush()
            }
        } catch (e: Exception) {
            Log.i(TAG, "$label dropped: ${e.message}")
        } finally {
            alive = false
            runCatching { output.close() }
            runCatching { input.close() }
            hub.remove(this)
        }
    }

    private fun startReadThread() {
        Thread({
            try {
                BufferedReader(InputStreamReader(input, Charsets.US_ASCII)).use { reader ->
                    while (alive) {
                        val line = reader.readLine() ?: break

                        if (parseHello(line)) {
                            wantsBinary = true
                            Log.i(TAG, "$label speaks protocol ${Frame.VERSION}, switching to binary")
                            continue
                        }

                        parseRumble(line)?.let { (large, small) -> hub.onRumble?.invoke(large, small) }
                        parseCruise(line)?.let { hub.onCruiseState?.invoke(it) }
                    }
                }
            } catch (e: Exception) {
                // Socket closed or torn down; the writer thread handles cleanup.
            }
        }, "peer-read").apply { isDaemon = true }.start()
    }

    /** {"hello":6} - the PC announcing it can decode binary frames. */
    private fun parseHello(line: String): Boolean {
        val idx = line.indexOf("\"hello\":")
        if (idx < 0) return false
        val version = line.substring(idx + 8).trimStart().takeWhile { it.isDigit() }.toIntOrNull()
        return version != null && version >= Frame.VERSION
    }

    /**
     * Pulls the two motor values out of {"r":[large,small]} without a JSON
     * parser - it is one shape, and this runs on every rumble update.
     */
    private fun parseRumble(line: String): Pair<Int, Int>? {
        val open = line.indexOf('[')
        val close = line.indexOf(']', open + 1)
        if (open < 0 || close < 0) return null

        val parts = line.substring(open + 1, close).split(',')
        if (parts.size != 2) return null

        val large = parts[0].trim().toIntOrNull() ?: return null
        val small = parts[1].trim().toIntOrNull() ?: return null
        return large.coerceIn(0, 255) to small.coerceIn(0, 255)
    }

    /**
     * Pulls the flag out of {"cc":1} without a JSON parser, mirroring
     * parseRumble. Sent as its own line rather than folded into the rumble
     * one, since the two are unrelated PC-side settings (SendRumbleToPhone
     * must never gate whether the CRUISE button's colour is accurate).
     */
    private fun parseCruise(line: String): Boolean? {
        val idx = line.indexOf("\"cc\":")
        if (idx < 0) return null

        val rest = line.substring(idx + 5).trimStart()
        return when {
            rest.startsWith("1") -> true
            rest.startsWith("0") -> false
            else -> null
        }
    }

    private companion object {
        const val TAG = "Steerium"
    }
}
