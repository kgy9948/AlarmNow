package com.namulabs.alarmnow

import android.os.Build
import android.os.Bundle
import android.view.WindowManager
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.*
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

/** 잠금 화면 위에 뜨는 알람 화면: 큰 시각 · 이름 · 끄기 · 다시 알림. 다른 곳에서 꺼지면 저절로 닫힌다 */
class AlarmActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        if (Build.VERSION.SDK_INT >= 27) { setShowWhenLocked(true); setTurnScreenOn(true) }
        @Suppress("DEPRECATION") window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON or WindowManager.LayoutParams.FLAG_SHOW_WHEN_LOCKED or WindowManager.LayoutParams.FLAG_TURN_SCREEN_ON)
        if (Store.labBright) window.attributes = window.attributes.apply { screenBrightness = 1f }   // 🧪 울릴 때 화면 밝기 최대 (이 화면에서만)
        setContent {
            val dark = when (Store.theme) { "dark" -> true; "light" -> false; else -> isSystemInDarkTheme() }
            NowTheme(dark) { AlarmScreen { finish() } }
        }
    }
}

@Composable
private fun AlarmScreen(close: () -> Unit) {
    val p = LocalPal.current
    val r = Ringer.active
    LaunchedEffect(r) { if (r == null) close() }
    if (r == null) return
    val ctx = androidx.compose.ui.platform.LocalContext.current
    Column(Modifier.fillMaxSize().systemBarsPadding().padding(28.dp), verticalArrangement = Arrangement.Center, horizontalAlignment = Alignment.CenterHorizontally) {
        Text(r.time, fontSize = 72.sp, fontWeight = FontWeight.Bold, color = p.accent)
        Spacer(Modifier.height(8.dp))
        Text(r.label, fontSize = 26.sp, color = p.text, textAlign = TextAlign.Center)
        Text(androidx.compose.ui.res.stringResource(R.string.alarm_of, r.from), fontSize = 14.sp, color = p.sub)
        Spacer(Modifier.height(48.dp))
        NowButton("끄기", primary = true, modifier = Modifier.fillMaxWidth().height(64.dp)) { Ringer.reply(ctx, "dismiss") }
        Spacer(Modifier.height(12.dp))
        NowButton("${r.snooze}분 뒤 다시", modifier = Modifier.fillMaxWidth().height(56.dp)) { Ringer.reply(ctx, "snooze") }
    }
}
