package com.clandex.steerium

import android.net.LocalServerSocket
import android.util.Log

/**
 * The USB fast path: a Unix domain socket in Linux's abstract namespace, which
 * `adb forward tcp:5005 localabstract:steerium` connects the PC straight to.
 *
 * The usual `adb forward tcp:… tcp:…` makes the PC's bytes climb the phone's whole
 * loopback TCP stack - three-way handshake, congestion control, Nagle, the lot -
 * only to be handed to a process on the same device. None of that buys anything
 * over a cable that is already reliable and ordered. Talking to adbd through an
 * abstract socket instead skips the entire stack, and takes its buffering and
 * scheduling jitter with it.
 *
 * The name has no filesystem entry, so there is nothing to clean up if the app
 * dies, and no permissions to get wrong.
 */
class LocalServer(private val socketName: String, private val hub: LinkHub) : Transport {

    override val name = "USB @$socketName"

    private var server: LocalServerSocket? = null

    @Volatile
    private var running = false

    override fun start() {
        if (running) return
        running = true
        Thread({ acceptLoop() }, "local-accept").apply { isDaemon = true }.start()
    }

    override fun stop() {
        running = false
        runCatching { server?.close() }
        server = null
    }

    private fun acceptLoop() {
        try {
            val socket = LocalServerSocket(socketName)
            server = socket
            Log.i(TAG, "listening on localabstract:$socketName")

            while (running) {
                val client = socket.accept()
                Log.i(TAG, "client connected over the abstract socket")

                val peer = PeerLink(
                    client.inputStream,
                    client.outputStream,
                    "usb",
                    hub
                )
                hub.accept(peer, "local-client")
            }
        } catch (e: Exception) {
            if (running) {
                Log.e(TAG, "local accept loop failed", e)
                hub.fail("USB socket $socketName: ${e.message}")
            }
        }
    }

    private companion object {
        const val TAG = "Steerium"
    }
}
