package com.namulabs.alarmnow

import android.app.Activity
import android.content.Intent
import android.media.RingtoneManager
import android.net.Uri
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import java.text.DateFormat
import java.util.Date

/** 요일 글 (한 번 · 매일 · 평일 · 주말 · 월 수 금) */
@Composable
fun daysText(days: Int): String {
    val names = stringResource(R.string.days_short).split(',')
    return when (days) {
        0 -> stringResource(R.string.once); 127 -> stringResource(R.string.every_day)
        31 -> stringResource(R.string.weekdays); 96 -> stringResource(R.string.weekends)
        else -> (0..6).filter { days and (1 shl it) != 0 }.joinToString(" ") { names[it] }
    }
}

private fun whenText(ms: Long): String {
    val df = DateFormat.getDateTimeInstance(DateFormat.SHORT, DateFormat.SHORT)
    return df.format(Date(ms))
}

/** 이 폰에서 만든 알람 목록 + 추가 */
@Composable
fun PhoneAlarmsCard() {
    val p = LocalPal.current
    val ctx = LocalContext.current
    var editing by remember { mutableStateOf<PAlarm?>(null) }
    NowCard(stringResource(R.string.phone_alarms), stringResource(R.string.phone_alarms_sub)) {
        val list = PhoneAlarms.list
        if (list.isEmpty()) Text(stringResource(R.string.phone_alarms_empty), fontSize = 13.sp, color = p.sub)
        val now = System.currentTimeMillis()
        list.forEach { a ->
            Row(Modifier.fillMaxWidth().clickable { editing = a }.padding(vertical = 4.dp), verticalAlignment = Alignment.CenterVertically) {
                Text(a.timeText, fontSize = 30.sp, fontWeight = FontWeight.Bold, color = if (a.on) p.text else p.sub)
                Spacer(Modifier.width(14.dp))
                Column(Modifier.weight(1f)) {
                    Text(a.label.ifBlank { stringResource(R.string.alarm) }, color = if (a.on) p.text else p.sub, fontSize = 15.sp)
                    val sub = buildString {
                        append(daysText(a.days))
                        if (a.snoozeAt > now) append(" · " + stringResource(R.string.snooze_until, whenText(a.snoozeAt)))
                        else a.next(now)?.let { append(" · " + stringResource(R.string.next_in, whenText(it))) }
                    }
                    Text(sub, fontSize = 12.sp, color = p.sub)
                }
                Switch(a.on, { on -> PhoneAlarms.put(ctx, a.copy(on = on, snoozeAt = 0)) })
            }
        }
        NowButton(stringResource(R.string.add_alarm), primary = true) {
            val c = java.util.Calendar.getInstance().apply { add(java.util.Calendar.HOUR_OF_DAY, 1) }
            editing = PAlarm(hour = c.get(java.util.Calendar.HOUR_OF_DAY), minute = 0, id = "")
        }
        if (!Store.paired && list.isNotEmpty()) Text(stringResource(R.string.not_paired_note), fontSize = 12.sp, color = p.sub)
    }
    editing?.let { e -> AlarmEditor(e) { editing = null } }
}

@OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)
@Composable
private fun AlarmEditor(start: PAlarm, close: () -> Unit) {
    val p = LocalPal.current
    val ctx = LocalContext.current
    val isNew = start.id.isEmpty()
    val time = rememberTimePickerState(start.hour, start.minute, is24Hour = true)
    var days by remember { mutableIntStateOf(start.days) }
    var label by remember { mutableStateOf(start.label) }
    var vib by remember { mutableStateOf(start.vibrate) }
    var share by remember { mutableStateOf(start.share) }
    var sound by remember { mutableStateOf(start.sound) }
    var askDelete by remember { mutableStateOf(false) }
    val picker = rememberLauncherForActivityResult(ActivityResultContracts.StartActivityForResult()) { res ->
        if (res.resultCode == Activity.RESULT_OK) {
            @Suppress("DEPRECATION") val u = res.data?.getParcelableExtra<Uri>(RingtoneManager.EXTRA_RINGTONE_PICKED_URI)
            sound = u?.toString() ?: ""
        }
    }
    val names = stringResource(R.string.days_short).split(',')
    AlertDialog(onDismissRequest = close,
        title = { Text(stringResource(if (isNew) R.string.new_alarm else R.string.edit_alarm)) },
        text = {
            Column(Modifier.verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                TimeInput(time)
                Text(stringResource(R.string.repeat), color = p.text)
                FlowRow(horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                    names.forEachIndexed { i, n -> FilterChip(days and (1 shl i) != 0, { days = days xor (1 shl i) }, label = { Text(n) }) }
                }
                FlowRow(horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                    listOf(0 to R.string.once, 127 to R.string.every_day, 31 to R.string.weekdays, 96 to R.string.weekends).forEach { (m, s) ->
                        AssistChip({ days = m }, label = { Text(stringResource(s)) })
                    }
                }
                OutlinedTextField(label, { label = it.take(60) }, label = { Text(stringResource(R.string.label)) }, singleLine = true, modifier = Modifier.fillMaxWidth())
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text(stringResource(R.string.sound) + ": " + soundName(ctx, sound, true), Modifier.weight(1f), color = p.text, fontSize = 14.sp)
                    TextButton({ picker.launch(ringtonePicker(sound)) }) { Text(stringResource(R.string.pick_sound)) }
                }
                Row(verticalAlignment = Alignment.CenterVertically) { Text(stringResource(R.string.vibrate), Modifier.weight(1f), color = p.text); Switch(vib, { vib = it }) }
                Row(verticalAlignment = Alignment.CenterVertically) { Text(stringResource(R.string.ring_others), Modifier.weight(1f), color = p.text); Switch(share, { share = it }) }
                if (!isNew) TextButton({ askDelete = true }) { Text(stringResource(R.string.delete), color = p.danger) }
            }
        },
        confirmButton = {
            TextButton({
                val base = if (isNew) PAlarm() else start
                PhoneAlarms.put(ctx, base.copy(hour = time.hour, minute = time.minute, days = days, label = label.trim(), vibrate = vib, share = share, sound = sound, on = true, snoozeAt = 0))
                close()
            }) { Text(stringResource(R.string.save)) }
        },
        dismissButton = { TextButton(close) { Text(stringResource(R.string.cancel)) } })
    if (askDelete) AlertDialog(onDismissRequest = { askDelete = false },
        text = { Text(stringResource(R.string.delete_q)) },
        confirmButton = { TextButton({ PhoneAlarms.remove(ctx, start); askDelete = false; close() }) { Text(stringResource(R.string.delete), color = p.danger) } },
        dismissButton = { TextButton({ askDelete = false }) { Text(stringResource(R.string.cancel)) } })
}

private fun ringtonePicker(current: String) = Intent(RingtoneManager.ACTION_RINGTONE_PICKER)
    .putExtra(RingtoneManager.EXTRA_RINGTONE_TYPE, RingtoneManager.TYPE_ALARM)
    .putExtra(RingtoneManager.EXTRA_RINGTONE_SHOW_SILENT, false)
    .putExtra(RingtoneManager.EXTRA_RINGTONE_SHOW_DEFAULT, true)
    .putExtra(RingtoneManager.EXTRA_RINGTONE_EXISTING_URI, if (current.isBlank()) null else Uri.parse(current))

private fun soundName(ctx: android.content.Context, uri: String, perAlarm: Boolean): String {
    if (uri.isBlank()) return ctx.getString(if (perAlarm) R.string.sound_default else R.string.sound_phone_default)
    return runCatching { RingtoneManager.getRingtone(ctx, Uri.parse(uri))?.getTitle(ctx) }.getOrNull() ?: uri.substringAfterLast('/')
}

/** 알람 소리 · 점점 크게 · 다시 알림 (설정 카드 안) */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun SoundSettings() {
    val p = LocalPal.current
    val ctx = LocalContext.current
    val picker = rememberLauncherForActivityResult(ActivityResultContracts.StartActivityForResult()) { res ->
        if (res.resultCode == Activity.RESULT_OK) {
            @Suppress("DEPRECATION") val u = res.data?.getParcelableExtra<Uri>(RingtoneManager.EXTRA_RINGTONE_PICKED_URI)
            Store.saveSound(u?.toString() ?: "")
        }
    }
    Row(verticalAlignment = Alignment.CenterVertically) {
        Text(stringResource(R.string.alarm_sound) + ": " + soundName(ctx, Store.sound, false), Modifier.weight(1f), color = p.text)
        TextButton({ picker.launch(ringtonePicker(Store.sound)) }) { Text(stringResource(R.string.pick_sound)) }
    }
    Text(stringResource(R.string.fade_in), color = p.text)
    FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
        listOf(0, 15, 30, 60).forEach { s -> FilterChip(Store.fade == s, { Store.saveFade(s) }, label = { Text(if (s == 0) stringResource(R.string.off) else stringResource(R.string.sec_n, s)) }) }
    }
    Text(stringResource(R.string.snooze_min), color = p.text)
    FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
        listOf(5, 10, 15).forEach { m -> FilterChip(Store.snooze == m, { Store.saveSnooze(m) }, label = { Text(stringResource(R.string.min_n, m)) }) }
    }
}

/** PC 가 알려 준 '이 폰에서 울릴 PC 다음 알람' */
@Composable
fun PcNextLine() {
    val p = LocalPal.current
    // 옛 PC 버전은 알려 주지 않으므로, 받은 적이 없으면 아무것도 표시하지 않음
    if (Store.pcNextAt > 0 && Store.pcNextAt * 1000 > System.currentTimeMillis())
        Text(stringResource(R.string.pc_next, whenText(Store.pcNextAt * 1000) + " " + Store.pcNextLabel), fontSize = 13.sp, color = p.sub)
}

/** 🧪 실험실 */
@Composable
fun LabsCard() {
    val p = LocalPal.current
    val ctx = LocalContext.current
    var tick by remember { mutableIntStateOf(0) }
    LaunchedEffect(Unit) { while (true) { kotlinx.coroutines.delay(2000); tick++ } }
    @Suppress("UNUSED_EXPRESSION") tick
    var warn by remember { mutableStateOf<String?>(null) }   // 경고를 띄울 실험 기능 키
    var revert by remember { mutableStateOf(false) }
    @Composable
    fun LabRow(key: String, title: Int, desc: Int, on: Boolean, enabled: Boolean = true, onChange: (Boolean) -> Unit = { Store.saveLab(key, it) }) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Column(Modifier.weight(1f)) {
                Text(stringResource(title), color = if (enabled) p.text else p.sub)
                Text(stringResource(desc), fontSize = 12.sp, color = p.sub)
            }
            Switch(on, onChange, enabled = enabled)
        }
    }
    NowCard(stringResource(R.string.labs)) {
        Text("⚠ " + stringResource(R.string.labs_warn), fontSize = 13.sp, color = p.accent, fontWeight = FontWeight.Bold)
        listOf(Triple("lab.shake", R.string.lab_shake, R.string.lab_shake_desc) to Store.labShake,
            Triple("lab.flash", R.string.lab_flash, R.string.lab_flash_desc) to Store.labFlash,
            Triple("lab.bright", R.string.lab_bright, R.string.lab_bright_desc) to Store.labBright).forEach { (t, on) ->
            LabRow(t.first, t.second, t.third, on)
        }
        LabRow(Labs.WAKE, R.string.lab_wake, R.string.lab_wake_desc, Store.labWake) { Store.saveLab(Labs.WAKE, it); if (!it) Labs.cancelWakeCheck(ctx) }

        // ── 시스템 값을 바꾸는 것 (켤 때 경고 · 울리는 동안만 · 끝나면 되돌림) ──
        HorizontalDivider(Modifier.padding(vertical = 6.dp))
        Text("⚠ " + stringResource(R.string.labs_sys_warn), fontSize = 13.sp, color = p.accent, fontWeight = FontWeight.Bold)
        LabRow(Labs.VOL, R.string.lab_vol, R.string.lab_vol_desc, Store.labVol) { if (it) warn = Labs.VOL else { Store.saveLab(Labs.VOL, false); Labs.restoreVolume(ctx, false) } }
        Text(stringResource(R.string.lab_vol_now, Labs.volText(ctx)), fontSize = 12.sp, color = p.sub)
        LabRow(Labs.DND, R.string.lab_dnd, R.string.lab_dnd_desc, Store.labDnd, enabled = Labs.dndSupported || Store.labDnd) {
            if (it) warn = Labs.DND else { Store.saveLab(Labs.DND, false); Labs.restoreDnd(ctx, false) }
        }
        if (!Labs.dndSupported) Text(stringResource(R.string.lab_dnd_unsupported), fontSize = 12.sp, color = p.sub)
        else if (Store.labDnd && !Labs.dndAccess(ctx)) {
            Text(stringResource(R.string.lab_dnd_need), fontSize = 12.sp, color = p.accent)
            NowButton(stringResource(R.string.lab_dnd_allow), primary = true) { openDndAccess(ctx) }
        }
        val left = Labs.pending(ctx)
        Text(if (left.isEmpty()) stringResource(R.string.lab_pending_none) else left.joinToString("\n"), fontSize = 12.sp, color = p.sub)
        NowButton(stringResource(R.string.lab_revert_all)) { revert = true }
    }

    warn?.let { k ->
        AlertDialog(onDismissRequest = { warn = null },
            title = { Text(stringResource(R.string.lab_sys_title)) },
            text = { Text(stringResource(if (k == Labs.VOL) R.string.lab_vol_warn else R.string.lab_dnd_warn), fontSize = 14.sp) },
            confirmButton = { TextButton({
                Store.saveLab(k, true); warn = null
                if (k == Labs.DND && !Labs.dndAccess(ctx)) openDndAccess(ctx)
            }) { Text(stringResource(R.string.lab_understood)) } },
            dismissButton = { TextButton({ warn = null }) { Text(stringResource(R.string.cancel)) } })
    }
    if (revert) AlertDialog(onDismissRequest = { revert = false },
        title = { Text(stringResource(R.string.lab_revert_all)) },
        text = { Text(stringResource(R.string.lab_revert_q)) },
        confirmButton = { TextButton({ Labs.revertAll(ctx); revert = false }) { Text(stringResource(R.string.lab_revert_all)) } },
        dismissButton = { TextButton({ revert = false }) { Text(stringResource(R.string.cancel)) } })
}

private fun openDndAccess(ctx: android.content.Context) {
    runCatching { ctx.startActivity(Intent(android.provider.Settings.ACTION_NOTIFICATION_POLICY_ACCESS_SETTINGS).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }
}
