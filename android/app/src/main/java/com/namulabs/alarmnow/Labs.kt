package com.namulabs.alarmnow

import android.app.AlarmManager
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.media.AudioManager
import android.os.Build
import androidx.core.app.NotificationCompat
import androidx.core.app.NotificationManagerCompat

/**
 * 🧪 실험실 2차 (모두 기본 꺼짐, 꺼져 있으면 아무것도 하지 않음)
 *  lab.alarmvol   울리는 동안 시스템 '알람 음량'이 60 % 보다 작으면 60 % 로 (백업 lab.alarmvol.bak, 끝나면 되돌림)          ← 시스템 값
 *  lab.dnd        울리는 동안 방해 금지가 알람을 막고 있으면 '알람만 허용'으로 (알림 정책 접근 필요, Android 14 까지)
 *                 (백업 lab.dnd.bak = 원래 interruption filter, 끝나면 되돌림)                                              ← 시스템 값
 *  lab.wakecheck  끈 뒤 3분 뒤 '일어났나요?' 알림, 90초 안에 누르지 않으면 다시 울림
 * 시스템 값은 울리는 동안만 바꾸고, 끝나면(또는 앱이 갑자기 꺼졌으면 다음 시작 때) 되돌린다.
 * 울리는 동안 사용자가 직접 바꿨으면 그 값을 둔다. '모두 되돌리기'는 지금 값과 상관없이 원래 값으로.
 */
object Labs {
    const val VOL = "lab.alarmvol"; const val DND = "lab.dnd"; const val WAKE = "lab.wakecheck"
    private const val VOL_BAK = "lab.alarmvol.bak"; private const val VOL_SET = "lab.alarmvol.set"; private const val DND_BAK = "lab.dnd.bak"
    const val FLOOR = 0.6f
    const val WC_ID = "local-wakecheck"
    private const val NOTE_WC = 11
    const val ASK_MS = 3 * 60_000L; const val GRACE_MS = 90_000L

    private fun p(ctx: Context) = ctx.getSharedPreferences("alarmnow", Context.MODE_PRIVATE)
    private fun am(ctx: Context) = ctx.getSystemService(AudioManager::class.java)
    private fun nm(ctx: Context) = ctx.getSystemService(NotificationManager::class.java)

    /** Android 15+ 는 앱이 사용자가 켠 방해 금지를 풀 수 없음 (앱 몫의 규칙만 바뀜) */
    val dndSupported get() = Build.VERSION.SDK_INT < 35
    fun dndAccess(ctx: Context) = runCatching { nm(ctx).isNotificationPolicyAccessGranted }.getOrDefault(false)

    fun ringStarted(ctx: Context) {
        if (Store.labVol) raiseVolume(ctx)
        if (Store.labDnd) openDnd(ctx)
    }
    fun ringEnded(ctx: Context) { restoreVolume(ctx, userWins = true); restoreDnd(ctx, userWins = true) }

    /** 앱 시작: 갑자기 꺼져 남은 일시 변경 되돌리기 */
    fun recover(ctx: Context) { if (Ringer.active == null) { restoreVolume(ctx, true); restoreDnd(ctx, true) } }

    /** 바꿔 둔 채 남은 시스템 값 (없으면 빈 목록) */
    fun pending(ctx: Context): List<String> = listOfNotNull(
        if (p(ctx).contains(VOL_BAK)) ctx.getString(R.string.lab_pending_vol, p(ctx).getInt(VOL_BAK, 0)) else null,
        if (p(ctx).contains(DND_BAK)) ctx.getString(R.string.lab_pending_dnd, p(ctx).getInt(DND_BAK, 0)) else null)

    // ── 알람 음량 보장 ──
    fun volText(ctx: Context): String { val a = am(ctx); return "${a.getStreamVolume(AudioManager.STREAM_ALARM)} / ${a.getStreamMaxVolume(AudioManager.STREAM_ALARM)}" }

    fun raiseVolume(ctx: Context) {
        val a = am(ctx); val pr = p(ctx)
        if (pr.contains(VOL_BAK)) return   // 이미 올려 둠 (이어서 울리는 중)
        val max = a.getStreamMaxVolume(AudioManager.STREAM_ALARM)
        val cur = a.getStreamVolume(AudioManager.STREAM_ALARM)
        val target = Math.ceil((max * FLOOR).toDouble()).toInt().coerceIn(1, max)
        if (cur >= target) return
        pr.edit().putInt(VOL_BAK, cur).putInt(VOL_SET, target).commit()   // 바꾸기 전에 먼저 (앱이 꺼져도 되돌릴 수 있게)
        runCatching { a.setStreamVolume(AudioManager.STREAM_ALARM, target, 0) }
            .onFailure { pr.edit().remove(VOL_BAK).remove(VOL_SET).commit() }
    }

    fun restoreVolume(ctx: Context, userWins: Boolean) {
        val pr = p(ctx); if (!pr.contains(VOL_BAK)) return
        val a = am(ctx)
        val orig = pr.getInt(VOL_BAK, 0); val set = pr.getInt(VOL_SET, -1)
        if (!userWins || a.getStreamVolume(AudioManager.STREAM_ALARM) == set) runCatching { a.setStreamVolume(AudioManager.STREAM_ALARM, orig, 0) }
        pr.edit().remove(VOL_BAK).remove(VOL_SET).commit()
    }

    // ── 방해 금지: 울리는 동안만 '알람만 허용' ──
    /** 지금 방해 금지가 알람 소리를 막는지 */
    fun dndBlocksAlarms(ctx: Context): Boolean {
        val n = nm(ctx)
        val f = n.currentInterruptionFilter
        if (f == NotificationManager.INTERRUPTION_FILTER_NONE) return true
        if (f == NotificationManager.INTERRUPTION_FILTER_PRIORITY && Build.VERSION.SDK_INT >= 28)
            return runCatching { n.notificationPolicy.priorityCategories and NotificationManager.Policy.PRIORITY_CATEGORY_ALARMS == 0 }.getOrDefault(false)
        return false
    }

    fun openDnd(ctx: Context) {
        if (!dndSupported || !dndAccess(ctx)) return
        val pr = p(ctx); if (pr.contains(DND_BAK)) return
        if (!dndBlocksAlarms(ctx)) return
        val n = nm(ctx)
        pr.edit().putInt(DND_BAK, n.currentInterruptionFilter).commit()
        runCatching { n.setInterruptionFilter(NotificationManager.INTERRUPTION_FILTER_ALARMS) }.onFailure { pr.edit().remove(DND_BAK).commit() }
    }

    fun restoreDnd(ctx: Context, userWins: Boolean) {
        val pr = p(ctx); if (!pr.contains(DND_BAK)) return
        val n = nm(ctx)
        val orig = pr.getInt(DND_BAK, NotificationManager.INTERRUPTION_FILTER_ALL)
        if (dndAccess(ctx) && (!userWins || n.currentInterruptionFilter == NotificationManager.INTERRUPTION_FILTER_ALARMS)) runCatching { n.setInterruptionFilter(orig) }
        pr.edit().remove(DND_BAK).commit()
    }

    // ── 일어났는지 확인 ──
    private fun pi(ctx: Context, action: String): PendingIntent = PendingIntent.getBroadcast(ctx, action.hashCode(),
        Intent(ctx, LabReceiver::class.java).setAction(action), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)

    /** 알람을 '끄기' 함 (이 폰 · PC · 다른 기기 어디서든) → 3분 뒤 확인 */
    fun afterDismiss(ctx: Context, ringId: String) {
        if (!Store.labWake || ringId == WC_ID) return
        val a = ctx.getSystemService(AlarmManager::class.java)
        val now = System.currentTimeMillis()
        runCatching { a.setExactAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, now + ASK_MS, pi(ctx, "wc.ask")) }
            .onFailure { runCatching { a.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, now + ASK_MS, pi(ctx, "wc.ask")) } }
        val show = PendingIntent.getActivity(ctx, 9, Intent(ctx, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        runCatching { a.setAlarmClock(AlarmManager.AlarmClockInfo(now + ASK_MS + GRACE_MS, show), pi(ctx, "wc.ring")) }
            .onFailure { runCatching { a.setExactAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, now + ASK_MS + GRACE_MS, pi(ctx, "wc.ring")) } }
    }

    fun cancelWakeCheck(ctx: Context) {
        val a = ctx.getSystemService(AlarmManager::class.java)
        runCatching { a.cancel(pi(ctx, "wc.ask")) }; runCatching { a.cancel(pi(ctx, "wc.ring")) }
        runCatching { NotificationManagerCompat.from(ctx).cancel(NOTE_WC) }
    }

    fun ask(ctx: Context) {
        val n = NotificationCompat.Builder(ctx, Ringer.CH_ALARM)
            .setSmallIcon(R.drawable.ic_stat).setContentTitle(ctx.getString(R.string.wc_title)).setContentText(ctx.getString(R.string.wc_text))
            .setCategory(NotificationCompat.CATEGORY_ALARM).setPriority(NotificationCompat.PRIORITY_MAX).setVisibility(NotificationCompat.VISIBILITY_PUBLIC)
            .setAutoCancel(true).setContentIntent(pi(ctx, "wc.ok"))
            .addAction(0, ctx.getString(R.string.wc_ok), pi(ctx, "wc.ok"))
            .build()
        runCatching { NotificationManagerCompat.from(ctx).notify(NOTE_WC, n) }
    }

    fun ringAgain(ctx: Context) {
        runCatching { NotificationManagerCompat.from(ctx).cancel(NOTE_WC) }
        if (Ringer.active != null) return   // 이미 다른 알람이 울리는 중
        val time = java.text.SimpleDateFormat("HH:mm", java.util.Locale.ROOT).format(java.util.Date())
        RingService.start(ctx)
        Ringer.start(ctx, WC_ID, ctx.getString(R.string.wc_title), time, Store.ringMax * 60, Store.snooze, ctx.getString(R.string.this_phone))
    }

    /** 실험실 › 모두 되돌리기: 바꾼 시스템 값을 지금 값과 상관없이 원래대로 + 실험 기능 모두 끔 */
    fun revertAll(ctx: Context) {
        restoreVolume(ctx, userWins = false)
        restoreDnd(ctx, userWins = false)
        cancelWakeCheck(ctx)
        listOf("lab.shake", "lab.flash", "lab.bright", VOL, DND, WAKE).forEach { Store.saveLab(it, false) }
    }
}

/** 일어났는지 확인: 묻기 · '일어났어요' · 다시 울리기 */
class LabReceiver : BroadcastReceiver() {
    override fun onReceive(ctx: Context, intent: Intent) {
        when (intent.action) {
            "wc.ask" -> if (Store.labWake) Labs.ask(ctx)
            "wc.ok" -> Labs.cancelWakeCheck(ctx)
            "wc.ring" -> if (Store.labWake) Labs.ringAgain(ctx)
        }
    }
}
