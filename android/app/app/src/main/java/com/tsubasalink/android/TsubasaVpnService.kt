package com.tsubasalink.android

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Intent
import android.net.VpnService
import android.os.Build
import android.os.ParcelFileDescriptor
import mobile.FdProtector
import mobile.Mobile
import mobile.PacketFlow
import java.io.FileInputStream
import java.io.FileOutputStream
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit

/**
 * The system-wide tunnel: Android owns the adapter (VpnService), and the
 * patched Go core pumps IP packets between it and the tsubasa wire.
 *
 * Start order (per upstream mobile/tunnel.go design):
 *  1. the activity derives the PSK keys (64 MiB) and passes them in,
 *  2. Build() + establish() makes the adapter,
 *  3. SetFdProtector registers VpnService.protect BEFORE the wire's
 *     sockets exist — each new UDP socket is exempted from the VPN routes
 *     or the tunnel's own packets would loop back in,
 *  4. Mobile.startTunnel(config, stateDir, flow) brings the session up.
 */
class TsubasaVpnService : VpnService() {

    companion object {
        const val ACTION_CONNECT = "com.tsubasalink.android.CONNECT"
        const val ACTION_DISCONNECT = "com.tsubasalink.android.DISCONNECT"
        const val EXTRA_CONFIG = "config"
        const val EXTRA_KEYS = "keys"
        const val CHANNEL_ID = "tsubasa_vpn"
        var instance: TsubasaVpnService? = null
            private set
    }

    private var tunFd: ParcelFileDescriptor? = null
    private var pumpIn: Thread? = null
    private var pumpOut: Thread? = null
    private val outQueue = LinkedBlockingQueue<ByteArray>(1024)
    @Volatile private var running = false

    /** The Go core hands outbound packets to the system here. */
    private val flow = object : PacketFlow {
        override fun writePacket(packet: ByteArray) {
            if (running && packet.isNotEmpty()) {
                val copy = packet.copyOf()
                outQueue.offer(copy)
            }
        }
    }

    private val fdProtector = object : FdProtector {
        // gomobile maps Go's int to Java's long.
        override fun protect(fd: Long) {
            this@TsubasaVpnService.protect(fd.toInt())
        }
    }

    override fun onCreate() {
        super.onCreate()
        instance = this
        createChannel()
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        when (intent?.action) {
            ACTION_DISCONNECT -> {
                stopTunnel()
                stopSelf()
                return START_NOT_STICKY
            }
            ACTION_CONNECT -> {
                val config = intent.getStringExtra(EXTRA_CONFIG) ?: return START_NOT_STICKY
                val keys = intent.getStringExtra(EXTRA_KEYS)
                startForeground(1, notification("TsubasaLink is connecting…"))
                Thread {
                    startTunnel(config, keys)
                }.start()
                return START_STICKY
            }
        }
        return START_NOT_STICKY
    }

    private fun startTunnel(config: String, keys: String?) {
        if (Mobile.tunnelRunning()) return
        try {
            // Prime the PSK keys derived in the activity process's memory
            // budget (a derivation takes 64 MiB; the service may not).
            if (!keys.isNullOrEmpty()) Mobile.primeKeys(keys)

            Mobile.setFdProtector(fdProtector)
            Mobile.setMemoryLimit(160)

            // The adapter: address/prefix/mtu/dns mirror the config's
            // defaults (tun-addr 10.9.0.2/24, mtu 1380, dns 1.1.1.1/8.8.8.8)
            // so what the system owns matches what the core assumes.
            val fd = Builder().apply {
                addAddress("10.9.0.2", 24)
                setMtu(1380)
                addDnsServer("1.1.1.1")
                addDnsServer("8.8.8.8")
                addRoute("0.0.0.0", 0)
                addRoute("::", 0) // v6 is refused inside; no traffic leaks outside
                setSession("TsubasaLink")
                setBlocking(true)
            }.establish() ?: throw IllegalStateException("VPN permission denied")
            tunFd = fd

            running = true
            startPumpIn(fd)                    // system adapter -> Go core
            pumpOut = threadOut(FileOutputStream(fd.fileDescriptor))
            pumpOut?.start()

            // Bring the tunnel up; returns the adapter settings JSON the
            // system already has (address/prefix/mtu/dns) once established.
            Mobile.startTunnel(config, LinkStore.stateDir(this), flow)
            updateNotification("Tunnel running")
        } catch (e: Throwable) {
            running = false
            Mobile.tunnelLastError()
            stopTunnel()
            updateNotification("Tunnel failed: " + (e.message ?: e.toString()))
            stopSelf()
        }
    }

    /** System adapter -> Go core, one IP packet per read. */
    private fun pumpInputThread(input: FileInputStream): Thread = Thread {
        val buf = ByteArray(65535)
        while (running) {
            try {
                val n = input.read(buf)
                if (n <= 0) break
                Mobile.inputPacket(buf.copyOf(n))
            } catch (_: InterruptedException) {
                break
            } catch (_: Exception) {
                if (running) continue else break
            }
        }
    }

    private fun threadOut(output: FileOutputStream): Thread = Thread {
        while (running || outQueue.isNotEmpty()) {
            try {
                val pkt = outQueue.poll(1, TimeUnit.SECONDS) ?: continue
                output.write(pkt)
                output.flush()
            } catch (_: InterruptedException) {
                break
            } catch (_: Exception) {
                if (!running) break
            }
        }
    }

    private fun stopTunnel() {
        running = false
        Mobile.stopTunnel()
        Mobile.setFdProtector(null)
        pumpIn?.interrupt()
        pumpOut?.interrupt()
        try { tunFd?.close() } catch (_: Exception) {}
        tunFd = null
    }

    override fun onRevoke() { // user turned the VPN off in system settings
        stopTunnel()
        stopSelf()
    }

    override fun onDestroy() {
        stopTunnel()
        instance = null
        super.onDestroy()
    }

    // ── the input pump starts once the fd exists ──────────────────────────

    private fun startPumpIn(fd: ParcelFileDescriptor) {
        pumpIn = pumpInputThread(FileInputStream(fd.fileDescriptor))
        pumpIn?.start()
    }

    private fun createChannel() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            val ch = NotificationChannel(
                CHANNEL_ID, "VPN tunnel", NotificationManager.IMPORTANCE_LOW
            )
            getSystemService(NotificationManager::class.java).createNotificationChannel(ch)
        }
    }

    private fun notification(text: String): Notification {
        val pi = PendingIntent.getActivity(
            this, 0,
            Intent(this, MainActivity::class.java),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
        )
        val b = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O)
            Notification.Builder(this, CHANNEL_ID) else Notification.Builder(this)
        return b
            .setSmallIcon(R.drawable.ic_stat_vpn)
            .setContentTitle("TsubasaLink")
            .setContentText(text)
            .setContentIntent(pi)
            .setOngoing(true)
            .build()
    }

    private fun updateNotification(text: String) {
        val nm = getSystemService(NotificationManager::class.java)
        nm.notify(1, notification(text))
    }
}
