package com.tsubasalink.android

import android.app.Activity
import android.content.Intent
import android.net.VpnService
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.text.method.ScrollingMovementMethod
import android.widget.Button
import android.widget.EditText
import android.widget.TextView
import mobile.Mobile
import org.json.JSONObject

/**
 * v1 UI: paste (or share) the tsubasa:// link, Connect, watch the status.
 * The 64 MiB key derivation runs here — the service gets the derived keys.
 */
class MainActivity : Activity() {

    private lateinit var editLink: EditText
    private lateinit var btnConnect: Button
    private lateinit var btnDisconnect: Button
    private lateinit var txtStatus: TextView
    private lateinit var txtLog: TextView
    private val ui = Handler(Looper.getMainLooper())
    private var polling = false

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_main)

        editLink = findViewById(R.id.edit_link)
        btnConnect = findViewById(R.id.btn_connect)
        btnDisconnect = findViewById(R.id.btn_disconnect)
        txtStatus = findViewById(R.id.txt_status)
        txtLog = findViewById(R.id.txt_log)
        txtLog.movementMethod = ScrollingMovementMethod()

        editLink.setText(LinkStore.load(this))

        // tsubasa:// shared or clicked from a browser
        intent?.data?.toString()?.takeIf { it.startsWith("tsubasa://") }?.let {
            editLink.setText(it)
            LinkStore.save(this, it)
        }

        btnConnect.setOnClickListener { connect() }
        btnDisconnect.setOnClickListener { disconnect() }
        refreshButtons()
        startStatusPolling()
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        intent.data?.toString()?.takeIf { it.startsWith("tsubasa://") }?.let {
            editLink.setText(it)
            LinkStore.save(this, it)
        }
    }

    private fun connect() {
        val link = editLink.text.toString().trim()
        if (!link.startsWith("tsubasa://")) {
            status("Paste a tsubasa:// link first.")
            return
        }
        LinkStore.save(this, link)
        val config = LinkStore.tunnelConfig(link)

        // Ask for the VPN permission first; onAllow starts the service.
        val prep = VpnService.prepare(this)
        if (prep != null) {
            startActivityForResult(prep, 1)
            pendingConfig = config
            return
        }
        startVpn(config)
    }

    private var pendingConfig: String? = null

    override fun onActivityResult(requestCode: Int, resultCode: Int, data: Intent?) {
        if (requestCode == 1) {
            if (resultCode == RESULT_OK) startVpn(pendingConfig ?: return)
            else status("VPN permission denied.")
        }
    }

    private fun startVpn(config: String) {
        status("Deriving keys…")
        Thread {
            try {
                // 64 MiB, once, here in the activity's memory budget.
                val keys = try { Mobile.deriveKeys(config) } catch (e: Exception) { "" }
                val svc = Intent(this, TsubasaVpnService::class.java).apply {
                    action = TsubasaVpnService.ACTION_CONNECT
                    putExtra(TsubasaVpnService.EXTRA_CONFIG, config)
                    if (keys.isNotEmpty())
                        putExtra(TsubasaVpnService.EXTRA_KEYS, keys)
                }
                startForegroundService(svc)
                ui.post { status("Starting tunnel…") }
            } catch (e: Exception) {
                ui.post { status("Failed: ${e.message}") }
            }
        }.start()
    }

    private fun disconnect() {
        val svc = Intent(this, TsubasaVpnService::class.java).apply {
            action = TsubasaVpnService.ACTION_DISCONNECT
        }
        startService(svc)
        status("Disconnected.")
    }

    // ── status polling through the in-process control API ────────────────

    private fun startStatusPolling() {
        if (polling) return
        polling = true
        Thread {
            while (polling) {
                try {
                    if (Mobile.tunnelRunning()) {
                        val resp = Mobile.tunnelControl("GET", "/status", "")
                        ui.post { renderStatus(resp) }
                    } else {
                        val err = Mobile.tunnelLastError()
                        if (err.isNotEmpty()) ui.post { status("Tunnel ended: $err") }
                        else ui.post { refreshButtons() }
                    }
                } catch (_: Exception) {}
                Thread.sleep(2000)
            }
        }.start()
    }

    private fun renderStatus(json: String) {
        try {
            val o = JSONObject(json)
            val body = o.optJSONObject("body")
            val status = JSONObject(body?.optString("body") ?: "{}")
            val active = status.optString("active", "")
            val stats = status.optJSONObject("stats")
            val rtt = stats?.optDouble("rtt_ms", 0.0) ?: 0.0
            val loss = stats?.optDouble("loss_pct", 0.0) ?: 0.0
            val up = stats?.optLong("bytes_up", 0L) ?: 0L
            val down = stats?.optLong("bytes_down", 0L) ?: 0L
            status("Connected · $active · ${rtt.toInt()} ms · loss $loss%" +
                " · ↑${up / 1048576}MB ↓${down / 1048576}MB")
        } catch (_: Exception) {
            status("Connected (parsing status…)")
        }
        refreshButtons()
    }

    private fun status(text: String) {
        txtStatus.text = text
        txtLog.append(text + "\n")
    }

    private fun refreshButtons() {
        val running = try { Mobile.tunnelRunning() } catch (_: Exception) { false }
        btnConnect.isEnabled = !running
        btnDisconnect.isEnabled = running
    }

    override fun onDestroy() {
        polling = false
        super.onDestroy()
    }
}
