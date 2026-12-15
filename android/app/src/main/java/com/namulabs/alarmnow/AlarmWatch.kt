package com.namulabs.alarmnow

import android.app.Notification
import android.content.ComponentName
import android.content.Context
import android.service.notification.NotificationListenerService
import android.service.notification.StatusBarNotification
import androidx.core.app.NotificationManagerCompat
import org.json.JSONObject

/**
 * 이 폰의 시계 앱 알람이 울리는 것을 알아채 PC 로 알린다 (PC 가 자기와 다른 기기들도 울림).
 * 울리는 알람 = 다른 앱의 '알람' 분류 알림 + 전체 화면 표시 (곧 울릴 알람 안내 같은 것은 전체 화면이 아니라 빠짐).
 * 폰에서 끄면 알림이 사라지므로 PC 에 '끔'을 보내고, PC · 다른 기기에서 끄면 시계 앱 알림의 끄기(또는 다시 알림) 버튼을 대신 누른다.
 */
class AlarmWatch : NotificationListenerService() {
    override fun onListenerConnected() { me = this }
    override fun onListenerDisconnected() { if (me === this) me = null }

    override fun onNotificationPosted(sbn: StatusBarNotification) {
        if (!isRinging(sbn) || tracked.containsKey(sbn.key)) return
        if (!Store.paired || !Store.share) return
        val e = sbn.notification.extras
        val title = e.getCharSequence(Notification.EXTRA_TITLE)?.toString().orEmpty()
        val text = e.getCharSequence(Notification.EXTRA_TEXT)?.toString().orEmpty()
        val id = "ph" + System.currentTimeMillis().toString(36)
        tracked[sbn.key] = id
        val label = listOf(title, text).filter { it.isNotBlank() }.joinToString(" · ").take(60).ifBlank { "알람" }
        val time = java.text.SimpleDateFormat("HH:mm", java.util.Locale.ROOT).format(java.util.Date())
        Relay.send(JSONObject().put("t", "ring").put("id", id).put("label", label).put("time", time).put("dev", Relay.deviceName))
        Store.saveLast("$time $label (이 폰)")
    }

    override fun onNotificationRemoved(sbn: StatusBarNotification) {
        val id = tracked.remove(sbn.key) ?: return
        if (remoteStopped.remove(id)) return   // PC 에서 끈 것 — 다시 알릴 필요 없음
        Relay.send(JSONObject().put("t", "dismiss").put("id", id).put("dev", Relay.deviceName))
    }

    companion object {
        @Volatile private var me: AlarmWatch? = null
        private val tracked = java.util.concurrent.ConcurrentHashMap<String, String>()   // 알림 key → 알람 id
        private val remoteStopped = java.util.Collections.newSetFromMap(java.util.concurrent.ConcurrentHashMap<String, Boolean>())

        private val DISMISS = Regex("(?i)dismiss|stop|turn off|해제|끄기|중지|닫기|그만")
        private val SNOOZE = Regex("(?i)snooze|다시 ?알림|나중에|스누즈")

        fun isRinging(sbn: StatusBarNotification): Boolean {
            val n = sbn.notification
            return sbn.packageName != "com.namulabs.alarmnow" && n.category == Notification.CATEGORY_ALARM && n.fullScreenIntent != null
        }

        /** 알림 접근이 허용됐나 */
        fun allowed(ctx: Context) = NotificationManagerCompat.getEnabledListenerPackages(ctx).contains(ctx.packageName)
        fun component(ctx: Context) = ComponentName(ctx, AlarmWatch::class.java)

        /** PC · 다른 기기에서 껐음 → 시계 앱 알람도 끄기 (다시 알림이면 다시 알림 버튼) */
        fun remoteStop(id: String, snooze: Boolean) {
            val key = tracked.entries.firstOrNull { it.value == id }?.key ?: return
            val svc = me ?: return
            val sbn = runCatching { svc.activeNotifications.firstOrNull { it.key == key } }.getOrNull() ?: return
            val acts = sbn.notification.actions ?: emptyArray()
            val pick = (if (snooze) acts.firstOrNull { SNOOZE.containsMatchIn(it.title ?: "") } else null)
                ?: acts.firstOrNull { DISMISS.containsMatchIn(it.title ?: "") }
            remoteStopped.add(id)
            if (pick != null) runCatching { pick.actionIntent.send() }
            else runCatching { svc.cancelNotification(key) }   // 버튼을 못 찾으면 알림만 치움 (시계 앱에 따라 소리는 남을 수 있음)
        }
    }
}
