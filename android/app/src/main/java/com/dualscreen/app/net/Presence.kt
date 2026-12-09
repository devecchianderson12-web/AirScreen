package com.dualscreen.app.net

import com.dualscreen.app.data.Store
import java.util.concurrent.ConcurrentHashMap

/**
 * Which paired PCs are on, seen through the relay (so it works from mobile data or another Wi-Fi, not only on
 * the PC's network). Refreshed in the background at most every [EVERY_MS]; [onChange] runs when a value changes.
 */
object Presence {
    private const val EVERY_MS = 15_000L
    private val online = ConcurrentHashMap<String, Boolean>()
    @Volatile private var lastCheck = 0L
    @Volatile private var busy = false

    /** true = on, false = off, null = not known yet (or no Internet). */
    fun of(hostId: String): Boolean? = online[hostId]

    fun signature(): String = online.entries.sortedBy { it.key }.joinToString { "${it.key}=${it.value}" }

    fun refresh(store: Store, force: Boolean = false, onChange: () -> Unit) {
        val now = System.currentTimeMillis()
        if (busy || (!force && now - lastCheck < EVERY_MS)) return
        busy = true
        lastCheck = now
        Thread({
            try {
                var changed = false
                for (h in store.hosts()) {
                    val token = store.decrypt(h.tokenEnc) ?: continue
                    val v = RelayTransport.isPcOnline(h.hostId, token)
                    val old = online[h.hostId]
                    if (v == null) { if (old != null) { online.remove(h.hostId); changed = true } }
                    else if (old != v) { online[h.hostId] = v; changed = true }
                }
                if (changed) onChange()
            } finally { busy = false }
        }, "DualScreen.Presence").apply { isDaemon = true; start() }
    }
}
