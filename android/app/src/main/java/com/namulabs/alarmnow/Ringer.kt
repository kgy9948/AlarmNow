package com.namulabs.alarmnow

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.media.AudioAttributes
import android.media.MediaPlayer
import android.media.RingtoneManager
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.os.PowerManager
import android.os.VibrationEffect
import android.os.Vibrator
import android.os.VibratorManager
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.core.app.NotificationCompat
import androidx.core.app.NotificationManagerCompat
import org.json.JSONObject

/**
 * 폰에서 울리기: 알람 소리(USAGE_ALARM, 무음 모드에서도) + 진동 + 잠금 화면 위 전체 화면 알람 + 알림 버튼(끄기 · 다시 알림).
 * 알림은 폰과 이어진 워치(Wear OS · Galaxy Watch 등)로도 넘어가, 워치에서 진동하고 버튼으로 끌 수 있다.
 * 어디서든 끄면 PC 로 알리고(PC 가 다른 기기들도 멈춤), PC 에서 stop 이 오면 여기서도 멈춘다.
 */
object Ringer {
    const val CH_SERVICE = "service"
    private const val CH_ALARM = "alarm"
    private const val NOTE_ID = 7

    /** 지금 울리는 알람 (없으면 null) — 알람 화면이 따라온다 */
    var active by mutableStateOf<Ring?>(null); private set
    data class Ring(val id: String, val label: String, val time: String, val snooze: Int)

    private var player: MediaPlayer? = null
    private var wake: PowerManager.WakeLock? = null
    private val main = Handler(Looper.getMainLooper())
    private var timeout: Runnable? = null

    fun channels(ctx: Context) {
        val nm = ctx.getSystemService(NotificationManager::class.java)
        nm.createNotificationChannel(NotificationChannel(CH_SERVICE, "연결 유지", NotificationManager.IMPORTANCE_MIN).apply { setShowBadge(false) })
        nm.createNotificationChannel(NotificationChannel(CH_ALARM, "알람", NotificationManager.IMPORTANCE_HIGH).apply {
            setSound(null, null)   // 소리는 앱이 알람 음량으로 직접 (무음 모드에서도 울리게)
            enableVibration(true); vibrationPattern = longArrayOf(0, 600, 400, 600)   // 워치로 넘어갈 때의 진동
            lockscreenVisibility = Notification.VISIBILITY_PUBLIC
            setBypassDnd(true)
        })
    }

    fun openApp(ctx: Context): PendingIntent = PendingIntent.getActivity(ctx, 0,
        Intent(ctx, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)

    private fun action(ctx: Context, what: String, req: Int): PendingIntent = PendingIntent.getBroadcast(ctx, req,
        Intent(ctx, ActionReceiver::class.java).setAction(what), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)

    fun start(ctx: Context, id: String, label: String, time: String, maxSeconds: Int, snooze: Int, from: String = Store.pcName) {
        main.post {
            stopSound(ctx)
            val r = Ring(id, label.ifBlank { "알람" }, time, snooze.coerceIn(1, 60))
            active = r
            Store.saveLast("${r.time} ${r.label}")
            wake = (ctx.getSystemService(Context.POWER_SERVICE) as PowerManager).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "AlarmNow:ring").apply { acquire(maxSeconds.coerceIn(30, 3600) * 1000L) }
            // 소리
            runCatching {
                val uri = RingtoneManager.getActualDefaultRingtoneUri(ctx, RingtoneManager.TYPE_ALARM) ?: RingtoneManager.getDefaultUri(RingtoneManager.TYPE_RINGTONE)
                player = MediaPlayer().apply {
                    setAudioAttributes(AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_ALARM).setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION).build())
                    setDataSource(ctx, uri); isLooping = true; prepare(); start()
                }
            }
            // 진동
            if (Store.vibrate) runCatching { vibrator(ctx).vibrate(VibrationEffect.createWaveform(longArrayOf(0, 800, 600), 0)) }
            // 알림 (잠금 화면 위 전체 화면 + 버튼)
            val full = PendingIntent.getActivity(ctx, 1, Intent(ctx, AlarmActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_NO_USER_ACTION),
                PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
            val n = NotificationCompat.Builder(ctx, CH_ALARM)
                .setSmallIcon(R.drawable.ic_stat).setContentTitle("${r.time}  ${r.label}").setContentText("$from 의 알람")
                .setCategory(NotificationCompat.CATEGORY_ALARM).setPriority(NotificationCompat.PRIORITY_MAX)
                .setOngoing(true).setAutoCancel(false).setFullScreenIntent(full, true).setContentIntent(full)
                .setVisibility(NotificationCompat.VISIBILITY_PUBLIC)
                .addAction(0, "끄기", action(ctx, "dismiss", 2))
                .addAction(0, "${r.snooze}분 뒤 다시", action(ctx, "snooze", 3))
                .build()
            runCatching { NotificationManagerCompat.from(ctx).notify(NOTE_ID, n) }
            // 잠금이 풀려 있으면 바로 알람 화면 (전체 화면 알림은 잠금 화면 · 화면 꺼짐에서만 뜨는 기기가 있음)
            runCatching { ctx.startActivity(Intent(ctx, AlarmActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }
            timeout?.let { main.removeCallbacks(it) }
            timeout = Runnable { stop(ctx, r.id, reply = false) }.also { main.postDelayed(it, maxSeconds.coerceIn(30, 3600) * 1000L) }
        }
    }

    /** 끄기 · 다시 알림 (폰 · 워치에서 누름) → PC 로 알리고 멈춤 */
    fun reply(ctx: Context, what: String) {
        val r = active ?: return
        if (!r.id.startsWith("local")) Relay.send(JSONObject().put("t", what).put("id", r.id).put("dev", Relay.deviceName))
        stop(ctx, r.id, reply = false)
    }

    fun stop(ctx: Context, id: String?, reply: Boolean) {
        main.post {
            val r = active ?: return@post
            if (id != null && id != r.id) return@post
            if (reply && !r.id.startsWith("local")) Relay.send(JSONObject().put("t", "dismiss").put("id", r.id).put("dev", Relay.deviceName))
            active = null
            stopSound(ctx)
            runCatching { NotificationManagerCompat.from(ctx).cancel(NOTE_ID) }
        }
    }

    private fun stopSound(ctx: Context) {
        timeout?.let { main.removeCallbacks(it) }; timeout = null
        runCatching { player?.stop() }; runCatching { player?.release() }; player = null
        runCatching { vibrator(ctx).cancel() }
        runCatching { if (wake?.isHeld == true) wake?.release() }; wake = null
    }

    private fun vibrator(ctx: Context): Vibrator =
        if (Build.VERSION.SDK_INT >= 31) (ctx.getSystemService(Context.VIBRATOR_MANAGER_SERVICE) as VibratorManager).defaultVibrator
        else @Suppress("DEPRECATION") (ctx.getSystemService(Context.VIBRATOR_SERVICE) as Vibrator)
}

/** 알림의 '끄기' · '다시 알림' 버튼 (폰 · 워치) */
class ActionReceiver : BroadcastReceiver() {
    override fun onReceive(ctx: Context, intent: Intent) {
        when (intent.action) { "dismiss", "snooze" -> Ringer.reply(ctx, intent.action!!) }
    }
}
