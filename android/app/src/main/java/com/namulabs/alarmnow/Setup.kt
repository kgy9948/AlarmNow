package com.namulabs.alarmnow

import android.Manifest
import android.app.AlarmManager
import android.app.NotificationManager
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.os.PowerManager
import android.provider.Settings
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.ContextCompat

/**
 * 처음 설정 마법사: 모양 → 권한(알람에 필요한 것) → 알람 → PC 연결 → 실험실 → 끝.
 * 처음 설치했을 때 한 번 뜨고, 설정 › '처음 설정 다시'로 언제든 다시 연다. 모든 단계는 건너뛸 수 있고,
 * 아무것도 바꾸지 않으면 지금 값 그대로다. 열기만 해도 '본 것'으로 친다 (업데이트 뒤 다시 뜨지 않게).
 */
private const val STEPS = 6

@Composable
fun SetupWizard(act: MainActivity, close: () -> Unit) {
    val p = LocalPal.current
    var step by rememberSaveable { mutableIntStateOf(0) }
    LaunchedEffect(Unit) { Store.setupSeen() }
    BackHandler { if (step > 0) step-- else close() }
    val titles = listOf(R.string.setup_look, R.string.setup_perms, R.string.setup_alarm, R.string.setup_pc, R.string.labs, R.string.setup_done)
    val scroll = rememberScrollState()
    LaunchedEffect(step) { scroll.scrollTo(0) }

    Column(Modifier.fillMaxSize().systemBarsPadding().padding(horizontal = 16.dp)) {
        Row(Modifier.fillMaxWidth().padding(top = 8.dp), verticalAlignment = Alignment.CenterVertically) {
            Text(stringResource(R.string.setup_step, step + 1, STEPS), fontSize = 13.sp, color = p.sub, modifier = Modifier.weight(1f))
            if (step < STEPS - 1) TextButton(close) { Text(stringResource(R.string.setup_skip_all)) }
        }
        Text(stringResource(titles[step]), fontSize = 26.sp, fontWeight = FontWeight.Bold, color = p.text)
        LinearProgressIndicator(progress = { (step + 1) / STEPS.toFloat() }, Modifier.fillMaxWidth().padding(vertical = 10.dp))
        Column(Modifier.weight(1f).verticalScroll(scroll), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            when (step) {
                0 -> LookStep()
                1 -> PermStep()
                2 -> AlarmStep()
                3 -> PcStep(act)
                4 -> { Text(stringResource(R.string.setup_labs_intro), fontSize = 14.sp, color = p.sub); LabsCard() }
                else -> DoneStep()
            }
            Spacer(Modifier.height(8.dp))
        }
        Row(Modifier.fillMaxWidth().padding(vertical = 10.dp), horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
            if (step > 0) NowButton(stringResource(R.string.setup_back)) { step-- }
            Spacer(Modifier.weight(1f))
            if (step < STEPS - 1) TextButton({ step++ }) { Text(stringResource(R.string.setup_skip)) }
            NowButton(stringResource(if (step == STEPS - 1) R.string.setup_start else R.string.setup_next), primary = true) { if (step < STEPS - 1) step++ else close() }
        }
    }
}

/** 2초마다 다시 그림 (설정 앱에서 허용하고 돌아왔을 때 상태가 바뀌도록) */
@Composable
private fun Ticker() {
    var tick by remember { mutableIntStateOf(0) }
    LaunchedEffect(Unit) { while (true) { kotlinx.coroutines.delay(1500); tick++ } }
    @Suppress("UNUSED_EXPRESSION") tick
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun LookStep() {
    val p = LocalPal.current
    val ctx = LocalContext.current
    Text(stringResource(R.string.setup_welcome), fontSize = 14.sp, color = p.sub)
    NowCard(stringResource(R.string.setup_screen)) {
        Text(stringResource(R.string.setup_theme), color = p.text)
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            listOf("system" to R.string.theme_system, "light" to R.string.theme_light, "dark" to R.string.theme_dark).forEach { (k, l) ->
                FilterChip(Store.theme == k, { Store.saveTheme(k) }, label = { Text(stringResource(l)) })
            }
        }
        Text(stringResource(R.string.setup_lang), color = p.text)
        if (Build.VERSION.SDK_INT >= 33) {
            Text(stringResource(R.string.setup_lang_desc), fontSize = 13.sp, color = p.sub)
            NowButton(stringResource(R.string.setup_lang_open)) {
                runCatching { ctx.startActivity(Intent(Settings.ACTION_APP_LOCALE_SETTINGS, Uri.parse("package:" + ctx.packageName)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }
            }
        } else Text(stringResource(R.string.setup_lang_old), fontSize = 13.sp, color = p.sub)
    }
}

/** 알람이 제대로 울리는 데 필요한 허용: 알림 · 정확한 알람 · 잠금 화면 전체 화면 · 배터리 최적화 제외 */
@Composable
private fun PermStep() {
    val p = LocalPal.current
    val ctx = LocalContext.current
    Ticker()
    val ask = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { ok -> if (!ok) openApp(ctx, Settings.ACTION_APP_NOTIFICATION_SETTINGS) }
    Text(stringResource(R.string.setup_perms_intro), fontSize = 14.sp, color = p.sub)
    val nm = ctx.getSystemService(NotificationManager::class.java)
    val notif = Build.VERSION.SDK_INT < 33 || ContextCompat.checkSelfPermission(ctx, Manifest.permission.POST_NOTIFICATIONS) == PackageManager.PERMISSION_GRANTED
    val exact = Build.VERSION.SDK_INT < 31 || ctx.getSystemService(AlarmManager::class.java).canScheduleExactAlarms()
    val full = Build.VERSION.SDK_INT < 34 || nm.canUseFullScreenIntent()
    val battery = (ctx.getSystemService(Context.POWER_SERVICE) as PowerManager).isIgnoringBatteryOptimizations(ctx.packageName)
    PermRow(R.string.perm_notif, R.string.perm_notif_desc, notif) {
        if (Build.VERSION.SDK_INT >= 33) ask.launch(Manifest.permission.POST_NOTIFICATIONS)
    }
    PermRow(R.string.perm_exact, R.string.perm_exact_desc, exact) {
        if (Build.VERSION.SDK_INT >= 31) runCatching { ctx.startActivity(Intent(Settings.ACTION_REQUEST_SCHEDULE_EXACT_ALARM, Uri.parse("package:" + ctx.packageName)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }
    }
    PermRow(R.string.perm_full, R.string.perm_full_desc, full) {
        if (Build.VERSION.SDK_INT >= 34) runCatching { ctx.startActivity(Intent(Settings.ACTION_MANAGE_APP_USE_FULL_SCREEN_INTENT, Uri.parse("package:" + ctx.packageName)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }
    }
    PermRow(R.string.perm_battery, R.string.perm_battery_desc, battery) {
        runCatching { ctx.startActivity(Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, Uri.parse("package:" + ctx.packageName)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }
    }
    Text(stringResource(R.string.setup_boot_note), fontSize = 12.sp, color = p.sub)
}

private fun openApp(ctx: Context, action: String) {
    runCatching { ctx.startActivity(Intent(action).putExtra(Settings.EXTRA_APP_PACKAGE, ctx.packageName).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }
}

@Composable
private fun PermRow(title: Int, desc: Int, ok: Boolean, allow: () -> Unit) {
    val p = LocalPal.current
    NowCard {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(stringResource(title), fontWeight = FontWeight.Bold, color = p.text, modifier = Modifier.weight(1f))
            Text(stringResource(if (ok) R.string.perm_ok else R.string.perm_needed), fontSize = 13.sp, color = if (ok) p.sub else p.accent, fontWeight = FontWeight.Bold)
        }
        Text(stringResource(desc), fontSize = 13.sp, color = p.sub)
        if (!ok) NowButton(stringResource(R.string.perm_allow), primary = true, onClick = allow)
    }
}

@Composable
private fun AlarmStep() {
    val p = LocalPal.current
    Text(stringResource(R.string.setup_alarm_intro), fontSize = 14.sp, color = p.sub)
    NowCard(stringResource(R.string.setup_alarm)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(stringResource(R.string.vibrate), Modifier.weight(1f), color = p.text)
            Switch(Store.vibrate, { Store.saveVibrate(it) })
        }
        SoundSettings()
        Text(stringResource(R.string.setup_alarm_volume), fontSize = 13.sp, color = p.sub)
    }
}

@Composable
private fun PcStep(act: MainActivity) {
    val p = LocalPal.current
    Text(stringResource(R.string.setup_pc_intro), fontSize = 14.sp, color = p.sub)
    if (!Store.paired) {
        NowCard(stringResource(R.string.setup_pc_connect), stringResource(R.string.setup_pc_how)) {
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                NowButton(stringResource(R.string.setup_scan), primary = true) { act.scanQr() }
                NowButton(stringResource(R.string.setup_paste)) { act.pasteCode() }
            }
            Text(stringResource(R.string.setup_pc_later), fontSize = 12.sp, color = p.sub)
        }
    } else {
        NowCard { Text(stringResource(R.string.setup_pc_paired, Store.pcName), fontWeight = FontWeight.Bold, color = p.text) }
        ShareCard()
    }
    Text(stringResource(R.string.setup_pc_privacy), fontSize = 12.sp, color = p.sub)
}

@Composable
private fun DoneStep() {
    val p = LocalPal.current
    val ctx = LocalContext.current
    Text(stringResource(R.string.setup_done_intro), fontSize = 14.sp, color = p.sub)
    val nm = ctx.getSystemService(NotificationManager::class.java)
    val missing = listOfNotNull(
        if (Build.VERSION.SDK_INT >= 33 && ContextCompat.checkSelfPermission(ctx, Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) R.string.perm_notif else null,
        if (Build.VERSION.SDK_INT >= 31 && !ctx.getSystemService(AlarmManager::class.java).canScheduleExactAlarms()) R.string.perm_exact else null,
        if (Build.VERSION.SDK_INT >= 34 && !nm.canUseFullScreenIntent()) R.string.perm_full else null,
        if (!(ctx.getSystemService(Context.POWER_SERVICE) as PowerManager).isIgnoringBatteryOptimizations(ctx.packageName)) R.string.perm_battery else null,
    ).map { stringResource(it) }
    val labs = listOf(Store.labShake to R.string.lab_shake, Store.labFlash to R.string.lab_flash, Store.labBright to R.string.lab_bright,
        Store.labWake to R.string.lab_wake, Store.labVol to R.string.lab_vol, Store.labDnd to R.string.lab_dnd).filter { it.first }.map { stringResource(it.second) }
    NowCard(stringResource(R.string.setup_summary)) {
        @Composable fun Line(k: Int, v: String) {
            Row { Text(stringResource(k), Modifier.width(110.dp), color = p.sub, fontSize = 14.sp); Text(v, color = p.text, fontSize = 14.sp) }
        }
        Line(R.string.setup_theme, stringResource(when (Store.theme) { "light" -> R.string.theme_light; "dark" -> R.string.theme_dark; else -> R.string.theme_system }))
        Line(R.string.setup_perms, if (missing.isEmpty()) stringResource(R.string.setup_perms_all) else stringResource(R.string.setup_perms_missing, missing.joinToString(", ")))
        Line(R.string.setup_alarm, stringResource(R.string.setup_alarm_sum, Store.snooze) + (if (Store.vibrate) " · " + stringResource(R.string.vibrate) else ""))
        Line(R.string.setup_pc, if (Store.paired) Store.pcName else stringResource(R.string.setup_pc_none))
        Line(R.string.labs, if (labs.isEmpty()) stringResource(R.string.setup_labs_off) else labs.joinToString(", "))
    }
    Text(stringResource(R.string.setup_done_tip), fontSize = 13.sp, color = p.sub)
}
