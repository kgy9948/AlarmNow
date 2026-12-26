package com.namulabs.alarmnow

import android.Manifest
import android.app.NotificationManager
import android.content.ClipboardManager
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.PowerManager
import android.provider.Settings
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.ContextCompat
import com.google.mlkit.vision.barcode.common.Barcode
import com.google.mlkit.vision.codescanner.GmsBarcodeScannerOptions
import com.google.mlkit.vision.codescanner.GmsBarcodeScanning
import org.json.JSONObject

class MainActivity : ComponentActivity() {
    private val notifPerm = registerForActivityResult(ActivityResultContracts.RequestPermission()) {}

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        handleLink(intent)
        Store.checkSetup(this)
        // 처음 설정 마법사가 뜨면 거기서 설명과 함께 묻는다
        if (!Store.showSetup && Build.VERSION.SDK_INT >= 33 && ContextCompat.checkSelfPermission(this, Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED)
            notifPerm.launch(Manifest.permission.POST_NOTIFICATIONS)
        ListenService.start(this)
        setContent {
            val sys = isSystemInDarkTheme()
            val dark = when (Store.theme) { "dark" -> true; "light" -> false; else -> sys }
            DisposableEffect(dark) {
                enableEdgeToEdge(
                    statusBarStyle = SystemBarStyle.auto(android.graphics.Color.TRANSPARENT, android.graphics.Color.TRANSPARENT) { dark },
                    navigationBarStyle = SystemBarStyle.auto(0xE6FFFFFF.toInt(), 0x801B1B1B.toInt()) { dark })
                onDispose {}
            }
            NowTheme(dark) { if (Store.showSetup) SetupWizard(this) { Store.showSetup = false } else Screen(this) }
        }
        NowBoot.play(this, savedInstanceState, when (Store.theme) { "dark" -> true; "light" -> false; else -> NowBoot.systemDark(this) })
        FreeDroidWarn.attach(this, savedInstanceState, { warnLook(this) }, ready = { !Store.showSetup && Ringer.active == null && !NowBoot.showing })
    }

    override fun onNewIntent(intent: Intent) { super.onNewIntent(intent); FreeDroidWarn.newIntent(this, intent); handleLink(intent) }

    private fun handleLink(i: Intent?) {
        val d = i?.data ?: return
        if (d.scheme == "alarmnow") pairWith(d.toString())
    }

    /** PC 의 연결 QR 찍기 (Google 코드 스캐너, 카메라 권한 없이) */
    fun scanQr() {
        val opts = GmsBarcodeScannerOptions.Builder().setBarcodeFormats(Barcode.FORMAT_QR_CODE).build()
        GmsBarcodeScanning.getClient(this, opts).startScan()
            .addOnSuccessListener { b -> b.rawValue?.let { pairWith(it) } }
            .addOnFailureListener { Toast.makeText(this, "QR 스캐너를 열지 못했습니다. '코드 붙여넣기'를 쓰세요. (${it.message})", Toast.LENGTH_LONG).show() }
    }

    /** PC 창의 '코드 복사'로 복사한 연결 코드 붙여넣기 */
    fun pasteCode() {
        val clip = getSystemService(ClipboardManager::class.java).primaryClip?.getItemAt(0)?.coerceToText(this)?.toString()
        if (clip.isNullOrBlank()) Toast.makeText(this, "클립보드가 비어 있습니다. PC 창에서 '코드 복사'를 누르세요.", Toast.LENGTH_LONG).show() else pairWith(clip)
    }

    fun pairWith(code: String) {
        val err = Store.pair(code)
        if (err != null) { Toast.makeText(this, err, Toast.LENGTH_LONG).show(); return }
        Relay.send(JSONObject().put("t", "hello").put("name", Relay.deviceName))
        Toast.makeText(this, "${Store.pcName} 와 연결했습니다", Toast.LENGTH_SHORT).show()
        ListenService.stop(this); ListenService.start(this)
    }
}

@Composable
private fun Screen(act: MainActivity) {
    val p = LocalPal.current
    val ctx = LocalContext.current
    Column(Modifier.fillMaxSize().systemBarsPadding().verticalScroll(rememberScrollState()).padding(16.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        Text("WakeMesh", fontSize = 26.sp, fontWeight = FontWeight.Bold, color = p.text)
        Text("PC 든 이 폰이든 한 곳에서 알람이 울리면, 연결된 모든 기기(PC · 폰 · 이어진 워치)가 같이 울립니다. 어디서 꺼도 전부 멈춥니다.", fontSize = 14.sp, color = p.sub)

        if (!Store.paired) {
            NowCard("PC 연결", "PC 의 WakeMesh › 기기 › '새 기기 연결 (QR)' 을 누르고 그 QR 을 찍으세요.") {
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    NowButton("QR 찍기", primary = true) { act.scanQr() }
                    NowButton("코드 붙여넣기") { act.pasteCode() }
                }
            }
        } else {
            NowCard {
                Text(if (Store.connected) "연결됨 · 알람을 기다리는 중" else Store.status.ifEmpty { "연결 준비 중" }, fontWeight = FontWeight.Bold, fontSize = 17.sp, color = p.text)
                Text("PC: ${Store.pcName}", fontSize = 14.sp, color = p.sub)
                if (Store.last.isNotEmpty()) Text("마지막 알람: ${Store.last}", fontSize = 13.sp, color = p.sub)
                PcNextLine()
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    NowButton("이 폰에서 시험 울림") { Ringer.start(ctx, "local-test", "시험 울림", java.text.SimpleDateFormat("HH:mm").format(java.util.Date()), 60, 5) }
                    NowButton("다른 기기 울려 보기") {
                        Relay.send(JSONObject().put("t", "ring").put("id", "ph-test" + System.currentTimeMillis().toString(36)).put("label", "시험 울림 (${Relay.deviceName})")
                            .put("time", java.text.SimpleDateFormat("HH:mm").format(java.util.Date())).put("dev", Relay.deviceName))
                        Toast.makeText(ctx, "PC 와 다른 기기에서 울립니다. 거기서 끄세요.", Toast.LENGTH_SHORT).show()
                    }
                    NowButton("연결 끊기") {
                        Relay.send(JSONObject().put("t", "bye"))
                        Store.unpair(); ListenService.stop(ctx)
                    }
                }
            }
        }

        Permissions()

        PhoneAlarmsCard()

        if (Store.paired) ShareCard()

        NowCard("설정") {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text("진동", Modifier.weight(1f), color = p.text)
                Switch(Store.vibrate, { Store.saveVibrate(it) })
            }
            Text("화면", color = p.text)
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                listOf("system" to "시스템 따라가기", "light" to "심플 라이트", "dark" to "심플 다크").forEach { (k, l) ->
                    FilterChip(Store.theme == k, { Store.saveTheme(k) }, label = { Text(l) })
                }
            }
            val bootCtx = androidx.compose.ui.platform.LocalContext.current
            var boot by androidx.compose.runtime.remember { androidx.compose.runtime.mutableStateOf(NowBoot.wanted(bootCtx)) }
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(androidx.compose.ui.res.stringResource(R.string.boot_anim), Modifier.weight(1f), color = p.text)
                Switch(boot, { boot = it; NowBoot.setWanted(bootCtx, it) })
            }
            SoundSettings()
            Text("알람은 휴대폰의 알람 음량으로 울립니다 (무음 모드에서도 울림).", fontSize = 13.sp, color = p.sub)
            NowButton(androidx.compose.ui.res.stringResource(R.string.setup_again)) { Store.showSetup = true }
        }
        LabsCard()
        NowCard("문의 · 후원") {
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                NowButton("이메일") { open(ctx, "mailto:kgy9948@naver.com?subject=" + Uri.encode("[WakeMesh Android] 문의")) }
                NowButton("X") { open(ctx, "https://x.com/daenamu_Labs") }
                NowButton("후원") { open(ctx, "https://kgy9948.github.io/#support") }
            }
            NowButton("'Android 개발자 확인' 안내 다시 보기") { FreeDroidWarn.again(ctx) { warnLook(ctx) } }
            Text(FreeDroidWarn.creditText(), fontSize = 12.sp, color = p.sub)
            Text("NAMU.LABS · MIT 라이선스 · 메시지는 기기마다 다른 키로 암호화되어 중계 서버(ntfy)를 거칩니다.", fontSize = 12.sp, color = p.sub)
        }
    }
}

/** 함께 울리기: 다른 기기 알람을 여기서 울릴지 · 이 폰 알람을 다른 기기에 알릴지 */
@Composable
fun ShareCard() {
    val p = LocalPal.current
    val ctx = LocalContext.current
    var tick by remember { mutableIntStateOf(0) }
    LaunchedEffect(Unit) { while (true) { kotlinx.coroutines.delay(2000); tick++ } }
    @Suppress("UNUSED_EXPRESSION") tick
    val access = AlarmWatch.allowed(ctx)
    NowCard("함께 울리기") {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text("다른 기기(PC 등)의 알람을 이 폰에서도 울리기", Modifier.weight(1f), color = p.text)
            Switch(Store.ringHere, { Store.saveRingHere(it) })
        }
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text("이 폰 알람을 다른 기기에도 알리기", Modifier.weight(1f), color = p.text)
            Switch(Store.share, { Store.saveShare(it) })
        }
        if (Store.share && !access) {
            Text("이 폰 시계 앱의 알람이 울리는 것을 알아채려면 '알림 접근'을 허용해야 합니다. 알람 알림만 보고, 다른 알림 내용은 보내지 않습니다.", fontSize = 13.sp, color = p.sub)
            NowButton("알림 접근 허용", primary = true) {
                val i = if (Build.VERSION.SDK_INT >= 30) Intent(Settings.ACTION_NOTIFICATION_LISTENER_DETAIL_SETTINGS).putExtra(Settings.EXTRA_NOTIFICATION_LISTENER_COMPONENT_NAME, AlarmWatch.component(ctx).flattenToString())
                        else Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS)
                runCatching { ctx.startActivity(i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }.onFailure { runCatching { ctx.startActivity(Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) } }
            }
        } else if (Store.share) Text("시계 앱 알람이 울리면 PC 와 다른 기기도 같이 울립니다. 어디서 끄면 이 폰의 알람도 꺼집니다.", fontSize = 13.sp, color = p.sub)
        Text("PC 에서도 기기마다 '이 기기에서 울리기'를 끌 수 있습니다.", fontSize = 12.sp, color = p.sub)
    }
}

private fun open(ctx: android.content.Context, url: String) { runCatching { ctx.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(url)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) } }

/** 알람이 제대로 울리는 데 필요한 허용들 (알림 · 잠금 화면 전체 화면 · 배터리 최적화 제외) */
@Composable
private fun Permissions() {
    val p = LocalPal.current
    val ctx = LocalContext.current
    var tick by remember { mutableIntStateOf(0) }
    LaunchedEffect(Unit) { while (true) { kotlinx.coroutines.delay(2000); tick++ } }
    @Suppress("UNUSED_EXPRESSION") tick
    val nm = ctx.getSystemService(NotificationManager::class.java)
    val notif = Build.VERSION.SDK_INT < 33 || ContextCompat.checkSelfPermission(ctx, Manifest.permission.POST_NOTIFICATIONS) == PackageManager.PERMISSION_GRANTED
    val full = Build.VERSION.SDK_INT < 34 || nm.canUseFullScreenIntent()
    val battery = (ctx.getSystemService(android.content.Context.POWER_SERVICE) as PowerManager).isIgnoringBatteryOptimizations(ctx.packageName)
    if (notif && full && battery) return
    NowCard("허용이 필요합니다", "알람을 놓치지 않으려면 아래를 허용해 주세요.") {
        if (!notif) NowButton("알림 허용") { runCatching { ctx.startActivity(Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(Settings.EXTRA_APP_PACKAGE, ctx.packageName).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) } }
        if (!full) NowButton("잠금 화면 위 전체 화면 알람 허용") {
            runCatching { ctx.startActivity(Intent(Settings.ACTION_MANAGE_APP_USE_FULL_SCREEN_INTENT, Uri.parse("package:" + ctx.packageName)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }
        }
        if (!battery) NowButton("배터리 최적화에서 빼기 (연결 유지)") {
            runCatching { ctx.startActivity(Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, Uri.parse("package:" + ctx.packageName)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }
        }
        Text("워치: 폰과 이어진 워치 앱(Galaxy Wearable · Wear OS)에서 WakeMesh 알림을 켜 두면 워치도 진동하고 버튼으로 끌 수 있습니다.", fontSize = 12.sp, color = p.sub)
    }
}
