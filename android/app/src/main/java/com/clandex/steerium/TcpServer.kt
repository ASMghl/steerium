package com.clandex.steerium

import android.util.Log
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.ServerSocket

/**
 * The Wi-Fi transport, and the fallback for USB. Listens on loopback only unless Wi-Fi
 * was enabled in Settings (see [Settings.wifiEnabled]).
 *
 * Over USB this is reached through `adb forward tcp:… tcp:…`, which routes the PC
 * through the phone's loopback TCP stack. [LocalServer] skips that hop and is
 * preferred when adb is in play; this one stays because Wi-Fi has no alternative.
 */
class TcpServer(
    private val port: Int,
    private val hub: LinkHub,
    /** True to listen on every interface (Wi-Fi); false to listen on loopback only. */
    private val allowNetwork: Boolean = false
) : Transport {

    override val name = "TCP :$port"

    private var serverSocket: ServerSocket? = null

    @Volatile
    private var running = false

    override fun start() {
        if (running) return
        running = true
        Thread({ acceptLoop() }, "tcp-accept").apply { isDaemon = true }.start()
    }

    override fun stop() {
        running = false
        runCatching { serverSocket?.close() }
        serverSocket = null
    }

    private fun acceptLoop() {
        try {
            val socket = ServerSocket()
            socket.reuseAddress = true
            // Loopback unless Wi-Fi was explicitly enabled: the stream has no
            // authentication, so listening on the network is an opt-in. USB reaches
            // this through `adb forward`, which connects to the phone's loopback.
            val bindAddress = if (allowNetwork) InetSocketAddress(port)
            else InetSocketAddress(InetAddress.getLoopbackAddress(), port)
            socket.bind(bindAddress)
            serverSocket = socket
            Log.i(TAG, "listening on ${if (allowNetwork) "0.0.0.0" else "127.0.0.1"}:$port")

            while (running) {
                val client = socket.accept()
                client.tcpNoDelay = true
                Log.i(TAG, "client connected: ${client.inetAddress?.hostAddress}")

                val peer = PeerLink(
                    client.getInputStream(),
                    client.getOutputStream(),
                    "tcp ${client.inetAddress?.hostAddress}",
                    hub
                )
                hub.accept(peer, "tcp-client")
            }
        } catch (e: Exception) {
            if (running) {
                Log.e(TAG, "accept loop failed", e)
                hub.fail("TCP server on port $port: ${e.message}")
            }
        }
    }

    private companion object {
        const val TAG = "Steerium"
    }
}
