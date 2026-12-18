package com.namulabs.alarmnow

import android.app.Service
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.net.ConnectivityManager
import android.net.Network
import android.os.Build
import android.os.IBinder
import androidx.core.app.NotificationCompat
import androidx.core.content.ContextCompat
import kotlinx.coroutines.*
import okhttp3.OkHttpClient
import okhttp3.Request
import org.json.JSONObject
import java.util.concurrent.TimeUnit

/**
 * 중계 서버(ntfy)의 비밀 토픽(PC → 폰)을 계속 구독한다. 줄마다 JSON 이벤트, 45초마다 keepalive.
 * 알람(ring)이 오면 Ringer 가 울리고, stop 이 오면 멈춘다. 끊기면 점점 늦게 다시 붙고, 네트워크가 바뀌면 바로 다시 붙는다.
 */
class ListenService : Service() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private var job: Job? = null
    private var call: okhttp3.Call? = null
    private val http = OkHttpClient.Builder().readTimeout(100, TimeUnit.SECONDS).connectTimeout(15, TimeUnit.SECONDS).retryOnConnectionFailure(true).build()
    private var netCb: ConnectivityManager.NetworkCallback? = null

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        val n = NotificationCompat.Builder(this, Ringer.CH_SERVICE)
            .setSmallIcon(R.drawable.ic_stat).setContentTitle("AlarmNow 대기 중")
            .setContentText(if (Store.pcName.isNotEmpty()) "${Store.pcName} 와 알람을 함께 울립니다" else "PC 와 연결해 주세요")
            .setOngoing(true).setPriority(NotificationCompat.PRIORITY_MIN)
            .setContentIntent(Ringer.openApp(this)).build()
        if (Build.VERSION.SDK_INT >= 34) startForeground(1, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE) else startForeground(1, n)
        if (!Store.paired) { stopSelf(); return START_NOT_STICKY }
        restart()
        if (netCb == null) {
            val cm = getSystemService(ConnectivityManager::class.java)
            netCb = object : ConnectivityManager.NetworkCallback() {
                override fun onAvailable(network: Network) { if (!Store.connected) restart() }
            }.also { runCatching { cm.registerDefaultNetworkCallback(it) } }
        }
        return START_STICKY
    }

    private fun restart() {
        call?.cancel(); job?.cancel()
        job = scope.launch { loop() }
    }

    private suspend fun loop() {
        var wait = 2_000L
        while (currentCoroutineContext().isActive && Store.paired) {
            try {
                val since = Store.lastId ?: Store.pairedAt.toString()
                val req = Request.Builder().url("${Store.server}/${Store.down}/json?since=$since").header("User-Agent", "AlarmNow-Android").build()
                Store.status = "연결 중…"
                val c = http.newCall(req); call = c
                c.execute().use { res ->
                    if (!res.isSuccessful) throw java.io.IOException("HTTP ${res.code}")
                    Store.connected = true; Store.status = "연결됨"; wait = 2_000L
                    val src = res.body!!.source()
                    while (currentCoroutineContext().isActive) {
                        val line = src.readUtf8Line() ?: break
                        if (line.isBlank()) continue
                        handle(JSONObject(line))
                    }
                }
            } catch (e: CancellationException) { throw e }
            catch (e: Exception) { Store.status = "다시 연결 대기 (${e.javaClass.simpleName})" }
            Store.connected = false
            delay(wait); wait = (wait * 2).coerceAtMost(60_000L)
        }
    }

    private fun handle(ev: JSONObject) {
        if (ev.optString("event") != "message") return
        val id = ev.optString("id")
        val key = Store.key ?: return
        val m = Crypto.open(ev.optString("message"), key)
        Store.lastId = id
        if (m == null) return   // 다른 키 · 깨진 메시지
        // 오래된 알람(폰이 꺼져 있던 동안 쌓인 것)은 울리지 않는다
        val age = System.currentTimeMillis() / 1000 - m.optLong("ts", 0)
        when (m.optString("t")) {
            "ring" -> if (age < 120 && Store.ringHere) Ringer.start(this, m.optString("id"), m.optString("label"), m.optString("time"), m.optInt("max", 600), m.optInt("snooze", 5), m.optString("from").ifBlank { Store.pcName })
            "stop" -> {
                val id = m.optString("id")
                if (m.optBoolean("snooze") && id.startsWith("pa-") && Ringer.active?.id == id) PhoneAlarms.snooze(this, id, Ringer.active?.snooze ?: Store.snooze)   // 이 폰 알람을 다른 곳에서 '다시 알림'
                if (!m.optBoolean("snooze") && Ringer.active?.id == id) Labs.afterDismiss(this, id)   // 🧪 다른 곳에서 끔 → 일어났는지 확인
                Ringer.stop(this, id, reply = false); AlarmWatch.remoteStop(id, m.optBoolean("snooze"))
            }
            "next" -> Store.savePcNext(m.optLong("at"), m.optString("label"), m.optString("time"))
            "unpair" -> { Store.unpair(); stopSelf() }
        }
    }

    override fun onDestroy() {
        call?.cancel(); scope.cancel()
        netCb?.let { runCatching { getSystemService(ConnectivityManager::class.java).unregisterNetworkCallback(it) } }
        Store.connected = false
        super.onDestroy()
    }

    companion object {
        fun start(ctx: Context) {
            if (!Store.paired) return
            runCatching { ContextCompat.startForegroundService(ctx, Intent(ctx, ListenService::class.java)) }
        }
        fun stop(ctx: Context) { ctx.stopService(Intent(ctx, ListenService::class.java)) }
    }
}

class BootReceiver : BroadcastReceiver() {
    override fun onReceive(ctx: Context, intent: Intent) { PhoneAlarms.schedule(ctx); ListenService.start(ctx) }
}
