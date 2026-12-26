package com.namulabs.alarmnow

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.*
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

/**
 * Now 앱 공통 '심플 라이트 · 심플 다크' 팔레트 (ClaNotiNow · DeckNow 와 같은 값). 포인트 색만 AlarmNow 노랑.
 */
class Pal(
    val dark: Boolean, val window: Color, val surface: Color, val surface2: Color, val border: Color,
    val text: Color, val sub: Color, val accent: Color, val selBg: Color, val selText: Color, val danger: Color,
)
private fun c(rgb: Long) = Color(0xFF000000 or rgb)
val SimpleLight = Pal(false, c(0xF5F6FA), c(0xFFFFFF), c(0xF0F1F6), c(0xE3E5EC), c(0x15171C), c(0x6A6F7E),
    c(0x8A35BF), c(0xF1E4F9), c(0x6F2A9A), c(0xDC3545))
val SimpleDark = Pal(true, c(0x111215), c(0x1B1C21), c(0x24262D), c(0x2E3038), c(0xECECF1), c(0x9A9CAA),
    c(0xB87FDB), c(0x2B2035), c(0xFFFFFF), c(0xFF5D6C))
/** 켤 때 나오는 'Android 개발자 확인' 안내의 색 (설정 '안내 다시 보기'도 같이 씀) */
internal fun warnLook(c: android.content.Context) = (if (when (Store.theme) { "dark" -> true; "light" -> false; else -> NowBoot.systemDark(c) }) SimpleDark else SimpleLight).let { FreeDroidWarn.Look(it.surface.toArgb(), it.text.toArgb(), it.sub.toArgb(), it.border.toArgb(), it.accent.toArgb(), 16f) }
val LocalPal = staticCompositionLocalOf { SimpleDark }
val CardShape = RoundedCornerShape(16.dp)
val CtlShape = RoundedCornerShape(11.dp)

fun scheme(p: Pal) = if (p.dark)
    darkColorScheme(primary = p.accent, onPrimary = Color.Black, primaryContainer = p.selBg, onPrimaryContainer = p.selText,
        background = p.window, onBackground = p.text, surface = p.window, onSurface = p.text,
        surfaceVariant = p.surface2, onSurfaceVariant = p.sub, outline = p.border, outlineVariant = p.border, error = p.danger)
else lightColorScheme(primary = p.accent, onPrimary = Color.White, primaryContainer = p.selBg, onPrimaryContainer = p.selText,
        background = p.window, onBackground = p.text, surface = p.window, onSurface = p.text,
        surfaceVariant = p.surface2, onSurfaceVariant = p.sub, outline = p.border, outlineVariant = p.border, error = p.danger)

@Composable
fun NowTheme(dark: Boolean, content: @Composable () -> Unit) {
    val pal = if (dark) SimpleDark else SimpleLight
    CompositionLocalProvider(LocalPal provides pal) {
        MaterialTheme(colorScheme = scheme(pal), shapes = Shapes(extraSmall = CtlShape, small = CtlShape, medium = CardShape, large = CardShape)) {
            Surface(Modifier.fillMaxSize(), color = pal.window) { content() }
        }
    }
}

@Composable
fun NowCard(title: String? = null, sub: String? = null, modifier: Modifier = Modifier, content: @Composable ColumnScope.() -> Unit) {
    val p = LocalPal.current
    Surface(modifier.fillMaxWidth(), shape = CardShape, color = p.surface, border = if (p.dark) null else BorderStroke(1.dp, p.border)) {
        Column(Modifier.padding(horizontal = 18.dp, vertical = 16.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            title?.let { Text(it, fontWeight = FontWeight.Bold, fontSize = 17.sp, color = p.text) }
            sub?.let { Text(it, fontSize = 13.sp, color = p.sub) }
            if (title != null || sub != null) Spacer(Modifier.height(2.dp))
            content()
        }
    }
}

@Composable
fun NowButton(text: String, primary: Boolean = false, modifier: Modifier = Modifier, onClick: () -> Unit) {
    val p = LocalPal.current
    if (primary) Button(onClick = onClick, shape = CtlShape, modifier = modifier) { Text(text, fontWeight = FontWeight.Bold) }
    else OutlinedButton(onClick = onClick, shape = CtlShape, modifier = modifier, border = BorderStroke(1.dp, p.border)) { Text(text, color = p.text) }
}
