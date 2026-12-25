package com.pcdeck.app.ui

import android.os.SystemClock
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxScope
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.delay
import kotlin.math.roundToInt

/** Kartlar için ortak yüzey. */
@Composable
fun DeckCard(modifier: Modifier = Modifier, content: @Composable BoxScope.() -> Unit) {
    val shape = RoundedCornerShape(22.dp)
    Box(
        modifier
            .clip(shape)
            .background(Palette.Surface)
            .border(1.dp, Palette.Border, shape),
        content = content,
    )
}

/**
 * Sunucu değeriyle senkron kaydırıcı. Sürüklerken yerel değeri gösterir, değişiklikleri
 * seyreltilmiş olarak gönderir ve bırakınca kısa süre sunucudan gelen eski değeri yok sayar.
 */
@Composable
fun DeckSlider(
    value: Int,
    onChange: (Int) -> Unit,
    modifier: Modifier = Modifier,
    color: Color = Palette.Accent,
) {
    val server by rememberUpdatedState(value)
    var local by remember { mutableFloatStateOf(value.toFloat()) }
    var dragging by remember { mutableStateOf(false) }
    var holdUntil by remember { mutableLongStateOf(0L) }
    var lastSent by remember { mutableLongStateOf(0L) }

    LaunchedEffect(value) {
        if (!dragging && SystemClock.elapsedRealtime() > holdUntil) local = value.toFloat()
    }
    LaunchedEffect(holdUntil) {
        if (holdUntil == 0L) return@LaunchedEffect
        delay(1100)
        if (!dragging) local = server.toFloat()
    }

    Slider(
        value = local,
        onValueChange = { v ->
            dragging = true
            local = v
            val now = SystemClock.elapsedRealtime()
            if (now - lastSent > 60) {
                lastSent = now
                onChange(v.roundToInt())
            }
        },
        onValueChangeFinished = {
            dragging = false
            holdUntil = SystemClock.elapsedRealtime() + 1000
            onChange(local.roundToInt())
        },
        valueRange = 0f..100f,
        colors = SliderDefaults.colors(
            thumbColor = color,
            activeTrackColor = color,
            inactiveTrackColor = Palette.Surface2,
            activeTickColor = Color.Transparent,
            inactiveTickColor = Color.Transparent,
        ),
        modifier = modifier,
    )
}

/** Son N değerin dolgulu çizgi grafiği. max null ise otomatik ölçek. */
@Composable
fun Sparkline(
    values: List<Float>,
    color: Color,
    modifier: Modifier = Modifier,
    max: Float? = 100f,
    slots: Int = 60,
) {
    Canvas(modifier) {
        if (values.size < 2) return@Canvas
        val top = max ?: (values.maxOrNull() ?: 1f).coerceAtLeast(1f) * 1.15f
        val step = size.width / (slots - 1)
        val startX = size.width - step * (values.size - 1)
        fun y(v: Float) = size.height - (v / top).coerceIn(0f, 1f) * size.height
        val line = Path()
        values.forEachIndexed { i, v ->
            val x = startX + i * step
            if (i == 0) line.moveTo(x, y(v)) else line.lineTo(x, y(v))
        }
        val fill = Path().apply {
            addPath(line)
            lineTo(size.width, size.height)
            lineTo(startX, size.height)
            close()
        }
        drawPath(
            fill,
            Brush.verticalGradient(listOf(color.copy(alpha = 0.35f), color.copy(alpha = 0f)), startY = 0f, endY = size.height),
        )
        drawPath(line, color, style = Stroke(width = 2.dp.toPx(), cap = StrokeCap.Round, join = StrokeJoin.Round))
        val last = values.last()
        drawCircle(color, radius = 3.dp.toPx(), center = Offset(size.width, y(last)))
    }
}

fun formatRate(bytesPerSec: Float): String = when {
    bytesPerSec >= 1_048_576f -> "%.1f MB/s".format(bytesPerSec / 1_048_576f)
    bytesPerSec >= 1024f -> "%.0f KB/s".format(bytesPerSec / 1024f)
    else -> "%.0f B/s".format(bytesPerSec)
}

fun formatTime(seconds: Double): String {
    val s = seconds.toInt().coerceAtLeast(0)
    return if (s >= 3600) "%d:%02d:%02d".format(s / 3600, (s / 60) % 60, s % 60) else "%d:%02d".format(s / 60, s % 60)
}

fun tempColor(t: Float?): Color = when {
    t == null -> Palette.TextDim
    t < 60f -> Palette.Green
    t < 80f -> Palette.Orange
    else -> Palette.Red
}
