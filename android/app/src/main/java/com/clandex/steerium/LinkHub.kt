package com.clandex.steerium

import java.util.concurrent.CopyOnWriteArrayList

/** Something that accepts PC connections and hands them to the hub. */
interface Transport {
    /** For logs and the status line. */
    val name: String

    fun start()
    fun stop()
}

/**
 * Owns the running transports and every PC connected across them.
 *
 * Transports coexist rather than being mutually exclusive: the abstract-socket and
 * TCP listeners are both up, and whichever the PC actually reaches is the one that
 * gets used. That removes a whole class of "wrong mode selected" confusion, at the
 * cost of a listening socket that mostly sits idle.
 */
class LinkHub {

    var onError: ((String) -> Unit)? = null
    var onClientCountChanged: ((Int) -> Unit)? = null
    var onRumble: ((Int, Int) -> Unit)? = null

    /**
     * Cruise control's confirmed engaged state, from the PC. This is the only
     * source of truth for it: the PC can disengage on its own (a hard brake,
     * losing telemetry) that the phone has no other way to learn about.
     */
    var onCruiseState: ((Boolean) -> Unit)? = null

    private val transports = CopyOnWriteArrayList<Transport>()
    private val peers = CopyOnWriteArrayList<PeerLink>()

    val clientCount: Int get() = peers.size

    /**
     * True while any connected PC is still on the v5 JSON format, so the sample
     * loop knows whether it has to pay for formatting one. Normally false within
     * a few frames of connecting, which takes String.format off the hot path.
     */
    val needsJson: Boolean get() = peers.any { !it.wantsBinary }

    fun add(transport: Transport) {
        transports.add(transport)
    }

    fun start() {
        for (t in transports) {
            runCatching { t.start() }.onFailure { onError?.invoke("${t.name}: ${it.message}") }
        }
    }

    fun stop() {
        for (t in transports) runCatching { t.stop() }
        for (p in peers) p.close()
        peers.clear()
        transports.clear()
        onClientCountChanged?.invoke(0)
    }

    /** Called by a transport once it has a connected PC. */
    fun accept(peer: PeerLink, threadName: String) {
        peers.add(peer)
        onClientCountChanged?.invoke(peers.size)
        Thread(peer, threadName).apply { isDaemon = true }.start()
    }

    fun remove(peer: PeerLink) {
        if (peers.remove(peer)) onClientCountChanged?.invoke(peers.size)
    }

    fun fail(message: String) = onError?.invoke(message)

    /**
     * Hands the current sample to every connected PC.
     *
     * [json] is null unless some peer still needs it, so the binary path costs one
     * array copy per peer and nothing else.
     */
    fun broadcast(binary: ByteArray, binaryLen: Int, json: String?) {
        for (p in peers) {
            if (p.wantsBinary) {
                p.offer(binary, binaryLen)
            } else if (json != null) {
                val bytes = json.toByteArray(Charsets.US_ASCII)
                if (bytes.size < 255) {
                    // The JSON path keeps its newline framing; binary frames are
                    // self-delimiting and must not get one.
                    val withNewline = bytes.copyOf(bytes.size + 1)
                    withNewline[bytes.size] = '\n'.code.toByte()
                    p.offer(withNewline, withNewline.size)
                }
            }
        }
    }
}
