package com.tsubasalink.android

import android.content.Context
import java.io.File

/**
 * The one imported tsubasa:// link plus the config that is generated from it.
 * v1 keeps a single active link (no node list yet); the Android VPN service
 * takes yamabiko adapter-mode TOML, exactly like the Windows client's TUN
 * mode with a one-node list.
 */
object LinkStore {
    private const val PREFS = "tsubasalink"
    private const val KEY_LINK = "link"

    fun load(context: Context): String =
        context.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
            .getString(KEY_LINK, "") ?: ""

    fun save(context: Context, link: String) {
        context.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
            .edit().putString(KEY_LINK, link).apply()
    }

    /** Adapter-mode TOML for the tunnel, mirroring the Windows client. */
    fun tunnelConfig(link: String): String {
        val esc = link.replace("\\", "\\\\").replace("\"", "\\\"")
        return """
            nodes = ["$esc"]
            tun-addr = "10.9.0.2/24"

            [fec]
            enabled = true

            [streams]
            tcp = true
        """.trimIndent() + "\n"
    }

    /** Where the names desk keeps its encrypted findings between runs. */
    fun stateDir(context: Context): String {
        val d = File(context.filesDir, "state")
        d.mkdirs()
        return d.absolutePath
    }
}
