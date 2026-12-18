package com.namulabs.alarmnow

import android.app.AlarmManager
import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.SharedPreferences
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import org.json.JSONArray
import org.json.JSONObject
import java.util.Calendar

/**
 * 이 폰에서 만든 알람. 폰이 직접 시각을 지키고(AlarmManager.setAlarmClock — 절전 · Doze 에서도 정확히),
 * 울리면 이 폰에서 울리고 PC 로 알려 PC · 연결된 다른 기기도 같이 울린다 (PC 알람과 같은 방식).
 * 어디서 끄면 전부 멈추고, 다시 알림은 이 폰이 맡는다 (몇 분 뒤 다시 울리고 다시 알림).
 */
data class PAlarm(
    val id: String = java.lang.Long.toString(System.nanoTime() and 0xFFFFFFFFFFL, 36),
    val hour: Int = 7, val minute: Int = 0,
    /** 요일 비트 (1 = 월 … 64 = 일, PC 와 같음). 0 = 한 번만 */
    val days: Int = 0,
    val label: String = "", val on: Boolean = true, val vibrate: Boolean = true,
    /** 소리 uri ("" = 앱 설정의 소리) */
    val sound: String = "",
    /** 울리면 PC · 다른 기기도 같이 */
    val share: Boolean = true,
    /** 다시 알림 시각 (ms, 0 = 없음) */
    val snoozeAt: Long = 0,
) {
    val timeText get() = "%02d:%02d".format(hour, minute)
    fun toJson(): JSONObject = JSONObject().put("id", id).put("h", hour).put("m", minute).put("days", days).put("label", label)
        .put("on", on).put("vib", vibrate).put("sound", sound).put("share", share).put("snooze", snoozeAt)

    /** from(ms) 이후 처음 울릴 시각 (ms, 없으면 null) */
    fun next(from: Long): Long? {
        if (!on) return null
        var best: Long? = if (snoozeAt > from) snoozeAt else null
        val c = Calendar.getInstance().apply { timeInMillis = from; set(Calendar.HOUR_OF_DAY, hour); set(Calendar.MINUTE, minute); set(Calendar.SECOND, 0); set(Calendar.MILLISECOND, 0) }
        for (i in 0..7) {
            if (c.timeInMillis > from && (days == 0 || days and bit(c) != 0)) { val t = c.timeInMillis; if (best == null || t < best) best = t; break }
            c.add(Calendar.DAY_OF_MONTH, 1)
        }
        return best
    }

    companion object {
        fun bit(c: Calendar) = 1 shl ((c.get(Calendar.DAY_OF_WEEK) + 5) % 7)   // 월 = 0
        fun from(o: JSONObject) = PAlarm(o.optString("id"), o.optInt("h", 7), o.optInt("m"), o.optInt("days"), o.optString("label"),
            o.optBoolean("on", true), o.optBoolean("vib", true), o.optString("sound"), o.optBoolean("share", true), o.optLong("snooze"))
    }
}

object PhoneAlarms {
    private lateinit var p: SharedPreferences
    var list by mutableStateOf<List<PAlarm>>(emptyList()); private set

    fun init(ctx: Context) {
        p = ctx.getSharedPreferences("alarmnow", Context.MODE_PRIVATE)
        list = runCatching { JSONArray(p.getString("alarms", "[]")).let { a -> (0 until a.length()).map { PAlarm.from(a.getJSONObject(it)) } } }.getOrDefault(emptyList())
    }

    private fun save(ctx: Context, l: List<PAlarm>) {
        list = l.sortedBy { it.hour * 60 + it.minute }
        p.edit().putString("alarms", JSONArray().apply { list.forEach { put(it.toJson()) } }.toString()).apply()
        schedule(ctx)
    }

    fun put(ctx: Context, a: PAlarm) = save(ctx, list.filter { it.id != a.id } + a)
    fun remove(ctx: Context, a: PAlarm) { cancel(ctx, a.id); save(ctx, list.filter { it.id != a.id }) }

    /** 가장 가까운 이 폰 알람 (알람, 시각 ms) */
    fun upcoming(now: Long = System.currentTimeMillis()): Pair<PAlarm, Long>? =
        list.mapNotNull { a -> a.next(now)?.let { a to it } }.minByOrNull { it.second }

    private fun pi(ctx: Context, id: String): PendingIntent = PendingIntent.getBroadcast(ctx, id.hashCode(),
        Intent(ctx, AlarmReceiver::class.java).setAction("ring").putExtra("id", id), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)

    private fun cancel(ctx: Context, id: String) { runCatching { ctx.getSystemService(AlarmManager::class.java).cancel(pi(ctx, id)) } }

    /** 알람마다 다음 시각을 시스템에 맡김 (상태 표시줄의 알람 아이콘 · 다음 알람으로도 보임) */
    fun schedule(ctx: Context) {
        val am = ctx.getSystemService(AlarmManager::class.java)
        val now = System.currentTimeMillis()
        for (a in list) {
            val at = a.next(now)
            if (at == null) { cancel(ctx, a.id); continue }
            val show = PendingIntent.getActivity(ctx, 9, Intent(ctx, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
            runCatching { am.setAlarmClock(AlarmManager.AlarmClockInfo(at, show), pi(ctx, a.id)) }
                .onFailure { runCatching { am.setExactAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, at, pi(ctx, a.id)) }.onFailure { am.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, at, pi(ctx, a.id)) } }
        }
    }

    /** 시각이 됨 → 이 폰에서 울리고, PC · 다른 기기에도 알림 */
    fun fire(ctx: Context, id: String) {
        val a = list.firstOrNull { it.id == id } ?: return
        val now = System.currentTimeMillis()
        val snoozed = a.snoozeAt in 1..(now + 60_000)
        val time = java.text.SimpleDateFormat("HH:mm", java.util.Locale.ROOT).format(java.util.Date())
        val label = a.label.ifBlank { ctx.getString(R.string.alarm) } + if (snoozed) " (" + ctx.getString(R.string.snoozed) + ")" else ""
        val ringId = "pa-${a.id}-" + java.lang.Long.toString(now, 36)
        RingService.start(ctx)
        Ringer.start(ctx, ringId, label, time, Store.ringMax * 60, Store.snooze, ctx.getString(R.string.this_phone), a.sound, a.vibrate)
        if (a.share && Store.paired)
            Relay.send(JSONObject().put("t", "ring").put("id", ringId).put("label", label).put("time", time).put("dev", Relay.deviceName))
        put(ctx, a.copy(snoozeAt = 0, on = a.on && a.days != 0))   // 한 번 알람은 울리면 꺼짐
    }

    /** 다시 알림 (이 폰 · PC · 다른 기기 어디서 눌렀든): minutes 분 뒤 다시 */
    fun snooze(ctx: Context, ringId: String, minutes: Int) {
        val id = ringId.removePrefix("pa-").substringBeforeLast('-')
        val a = list.firstOrNull { it.id == id } ?: return
        put(ctx, a.copy(on = true, snoozeAt = System.currentTimeMillis() + minutes.coerceIn(1, 60) * 60_000L))
    }
}

/** AlarmManager → 울리기 · 부팅 / 시각 바뀜 → 다시 맡기기 */
class AlarmReceiver : BroadcastReceiver() {
    override fun onReceive(ctx: Context, intent: Intent) {
        if (intent.action == "ring") intent.getStringExtra("id")?.let { PhoneAlarms.fire(ctx, it) }
        else PhoneAlarms.schedule(ctx)
    }
}

/** 이 폰 알람이 울리는 동안만 앞에 두는 서비스 (앱이 꺼져 있어도 울림 · 시간 초과 · 다시 알림이 멈추지 않게) */
class RingService : android.app.Service() {
    override fun onBind(intent: Intent?): android.os.IBinder? = null
    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        val n = androidx.core.app.NotificationCompat.Builder(this, Ringer.CH_SERVICE)
            .setSmallIcon(R.drawable.ic_stat).setContentTitle(getString(R.string.alarm)).setOngoing(true)
            .setPriority(androidx.core.app.NotificationCompat.PRIORITY_MIN).setContentIntent(Ringer.openApp(this)).build()
        runCatching {
            if (android.os.Build.VERSION.SDK_INT >= 34) startForeground(8, n, android.content.pm.ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE) else startForeground(8, n)
        }
        if (Ringer.active == null && intent?.getBooleanExtra("starting", false) != true) stopSelf()
        return START_NOT_STICKY
    }
    companion object {
        fun start(ctx: Context) { runCatching { androidx.core.content.ContextCompat.startForegroundService(ctx, Intent(ctx, RingService::class.java).putExtra("starting", true)) } }
        fun stop(ctx: Context) { runCatching { ctx.stopService(Intent(ctx, RingService::class.java)) } }
    }
}
