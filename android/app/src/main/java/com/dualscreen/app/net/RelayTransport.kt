package com.dualscreen.app.net

import android.util.Log
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.Response
import okhttp3.WebSocket
import okhttp3.WebSocketListener
import okio.ByteString
import okio.ByteString.Companion.toByteString
import java.io.IOException
import java.net.InetAddress
import java.net.ServerSocket
import java.net.Socket
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit

/**
 * "Por Internet" through the DualScreen relay (Cloudflare Worker, relay/ in the repo). Phone and PC both open an
 * outbound WebSocket (port 443) to their private room, so it works on mobile data and behind any NAT/firewall.
 * Mirror of windows/.../Remote/RelayStream.cs + RelayHost.cs.
 *
 * The relay only forwards bytes: TLS runs end to end inside it (the phone pins the PC certificate). To reuse the
 * normal TLS socket code, the WebSocket is bridged to a loopback socket pair.
 */
object RelayTransport {
    const val DEFAULT_URL = "https://dualscreen-relay.devecchianderson12.workers.dev"
    /** Relay base address (overridable for tests). */
    @Volatile var baseUrl = DEFAULT_URL
    private const val TAG = "DualScreen.Relay"
    private const val CHUNK = 64 * 1024
    private val http = OkHttpClient.Builder()
        .readTimeout(0, TimeUnit.MILLISECONDS)
        .pingInterval(0, TimeUnit.SECONDS) // we send "ping" text (answered by the relay without waking it)
        .build()

    /** sha256("dualscreen/relay/1|hostId|sha256hex(token)") first 40 hex chars — same as RelayStream.RoomId. */
    fun roomId(hostId: String, token: String): String =
        Protocol.sha256Hex("dualscreen/relay/1|${hostId.lowercase()}|${Protocol.sha256Hex(token.toByteArray())}".toByteArray()).take(40)

    /**
     * Is the paired PC connected to the relay right now (DualScreen open, with Internet)? Works from any network.
     * null = unknown (no Internet, or a relay without /presence).
     */
    fun isPcOnline(hostId: String, token: String): Boolean? = runCatching {
        val url = baseUrl.replace("wss://", "https://").replace("ws://", "http://") + "/v1/${roomId(hostId, token)}/presence"
        quick.newCall(Request.Builder().url(url).build()).execute().use { r ->
            if (!r.isSuccessful) null else org.json.JSONObject(r.body?.string() ?: "").optBoolean("pc")
        }
    }.getOrNull()

    private val quick = OkHttpClient.Builder().callTimeout(6, TimeUnit.SECONDS).build()

    @Throws(IOException::class)
    fun connect(hostId: String, token: String, fingerprint: String, timeoutSec: Long = 20): Transport {
        val url = baseUrl.replace("https://", "wss://").replace("http://", "ws://") + "/v1/${roomId(hostId, token)}?role=dev"
        val peer = CountDownLatch(1)
        val failureRef = java.util.concurrent.atomic.AtomicReference<String?>(null)
        val bridgeOutRef = java.util.concurrent.atomic.AtomicReference<java.io.OutputStream?>(null)
        val bridgeRef = java.util.concurrent.atomic.AtomicReference<Socket?>(null)
        val early = java.io.ByteArrayOutputStream() // bytes that arrive before the bridge is ready

        val ws = http.newWebSocket(Request.Builder().url(url).build(), object : WebSocketListener() {
            override fun onMessage(webSocket: WebSocket, text: String) {
                when (text) {
                    "peer:1" -> peer.countDown()
                    "peer:0" -> runCatching { bridgeRef.get()?.shutdownOutput() }
                }
            }
            override fun onMessage(webSocket: WebSocket, bytes: ByteString) {
                synchronized(early) {
                    val out = bridgeOutRef.get()
                    if (out == null) early.write(bytes.toByteArray())
                    else runCatching { out.write(bytes.toByteArray()); out.flush() }.onFailure { webSocket.cancel() }
                }
            }
            override fun onFailure(webSocket: WebSocket, t: Throwable, response: Response?) {
                failureRef.set("sin acceso al relé (${t.message})")
                peer.countDown()
                runCatching { bridgeRef.get()?.close() }
            }
            override fun onClosed(webSocket: WebSocket, code: Int, reason: String) {
                runCatching { bridgeRef.get()?.close() }
            }
        })

        if (!peer.await(timeoutSec, TimeUnit.SECONDS)) {
            ws.cancel()
            throw IOException("el PC no está conectado al relé (¿DualScreen abierto y con Internet?)")
        }
        failureRef.get()?.let { ws.cancel(); throw IOException(it) }

        // Loopback bridge: relay WebSocket <-> accepted socket; TLS runs on the other end of the pair.
        val server = ServerSocket(0, 1, InetAddress.getLoopbackAddress())
        val client = Socket(InetAddress.getLoopbackAddress(), server.localPort)
        val accepted = server.accept()
        server.close()
        accepted.tcpNoDelay = true
        bridgeRef.set(accepted)
        synchronized(early) {
            bridgeOutRef.set(accepted.getOutputStream())
            if (early.size() > 0) { accepted.getOutputStream().write(early.toByteArray()); early.reset() }
        }
        Thread({
            val buf = ByteArray(CHUNK)
            try {
                val input = accepted.getInputStream()
                while (true) {
                    val n = input.read(buf)
                    if (n < 0) break
                    while (ws.queueSize() > 2 * 1024 * 1024) Thread.sleep(2)
                    if (!ws.send(buf.copyOf(n).toByteString())) break
                }
            } catch (_: Exception) {
            } finally {
                ws.close(1000, "bye")
                runCatching { accepted.close() }
            }
        }, "DualScreen.RelayUp").apply { isDaemon = true; start() }
        // Keep the WebSocket alive through carrier NATs without waking the relay.
        Thread({
            try { while (true) { Thread.sleep(25_000); if (!ws.send("ping")) break } } catch (_: InterruptedException) {}
        }, "DualScreen.RelayPing").apply { isDaemon = true; start() }

        return try {
            LanTransport.secureOver(client, fingerprint, hostId, "Por Internet (relé)")
        } catch (e: Exception) {
            Log.w(TAG, "TLS over relay failed", e)
            ws.cancel(); runCatching { client.close() }; runCatching { accepted.close() }
            throw IOException("el PC no respondió por el relé: ${e.message}")
        }
    }
}
