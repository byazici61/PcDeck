package com.pcdeck.app.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.ArrowDownward
import androidx.compose.material.icons.rounded.ArrowUpward
import androidx.compose.material.icons.rounded.DeveloperBoard
import androidx.compose.material.icons.rounded.Memory
import androidx.compose.material.icons.rounded.SdStorage
import androidx.compose.material.icons.rounded.SportsEsports
import androidx.compose.material.icons.rounded.Storage
import androidx.compose.material.icons.rounded.SwapVert
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.pcdeck.app.net.DeckClient
import kotlin.math.roundToInt

@Composable
fun PerfPage(client: DeckClient) {
    val p by client.perf.collectAsStateWithLifecycle()
    val h by client.history.collectAsStateWithLifecycle()
    val s = p

    Column(
        Modifier
            .fillMaxSize()
            .padding(16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        Row(Modifier.weight(1f), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            MetricCard(
                title = "CPU", icon = Icons.Rounded.Memory, color = Palette.Accent,
                value = s?.cpu, temp = s?.cpuTemp,
                sub = s?.cpuTempHint ?: "İşlemci kullanımı",
                history = h.cpu, modifier = Modifier.weight(1f),
            )
            MetricCard(
                title = "GPU", icon = Icons.Rounded.DeveloperBoard, color = Palette.Cyan,
                value = s?.gpu, temp = s?.gpuTemp,
                sub = if (s?.vramUsed != null && s.vramTotal != null)
                    "VRAM %.1f / %.0f GB".format(s.vramUsed, s.vramTotal) else "Ekran kartı",
                history = h.gpu, modifier = Modifier.weight(1f),
            )
            MetricCard(
                title = "RAM", icon = Icons.Rounded.Storage, color = Palette.Green,
                value = s?.ram, temp = null,
                sub = if (s?.ramUsed != null && s.ramTotal != null)
                    "%.1f / %.0f GB".format(s.ramUsed, s.ramTotal) else "Bellek",
                history = h.ram, modifier = Modifier.weight(1f),
            )
        }
        Row(Modifier.weight(1f), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            MetricCard(
                title = "FPS", icon = Icons.Rounded.SportsEsports, color = Palette.Pink,
                value = s?.fps, temp = null,
                sub = s?.fpsApp ?: s?.fpsHint ?: "Oyun kare hızı",
                history = h.fps, modifier = Modifier.weight(1f),
                unit = "FPS", max = null,
                badge = s?.monitorHz?.let { "$it Hz" },
            )
            NetworkCard(
                down = s?.netDown ?: 0f, up = s?.netUp ?: 0f,
                downHistory = h.down, upHistory = h.up,
                modifier = Modifier.weight(1f),
            )
            MetricCard(
                title = "Disk", icon = Icons.Rounded.SdStorage, color = Palette.Orange,
                value = s?.disk, temp = null, sub = "Disk etkinliği",
                history = h.disk, modifier = Modifier.weight(1f),
            )
        }
    }
}

@Composable
private fun MetricCard(
    title: String,
    icon: ImageVector,
    color: Color,
    value: Float?,
    temp: Float?,
    sub: String,
    history: List<Float>,
    modifier: Modifier,
    unit: String = "%",
    max: Float? = 100f,
    badge: String? = null,
) {
    DeckCard(modifier.fillMaxHeight()) {
        Column(Modifier.fillMaxSize().padding(14.dp)) {
            Row(Modifier.height(24.dp), verticalAlignment = Alignment.CenterVertically) {
                Icon(icon, null, tint = color, modifier = Modifier.size(18.dp))
                Spacer(Modifier.width(6.dp))
                Text(title, color = Palette.TextDim, fontSize = 13.sp, fontWeight = FontWeight.SemiBold)
                Spacer(Modifier.weight(1f))
                if (temp != null) TempChip(temp)
                else if (badge != null) Chip(badge, color)
            }
            Row(verticalAlignment = Alignment.Bottom) {
                Text(
                    value?.roundToInt()?.toString() ?: "—",
                    color = Palette.Text, fontSize = 34.sp, fontWeight = FontWeight.Bold,
                )
                Text(unit, color = Palette.TextDim, fontSize = 16.sp, modifier = Modifier.padding(start = 4.dp, bottom = 6.dp))
            }
            Text(sub, color = Palette.TextDim, fontSize = 11.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Spacer(Modifier.height(6.dp))
            Sparkline(history, color, Modifier.fillMaxWidth().weight(1f), max = max)
        }
    }
}

@Composable
private fun TempChip(temp: Float) = Chip("${temp.roundToInt()}°C", tempColor(temp))

@Composable
private fun Chip(text: String, c: Color) {
    Text(
        text,
        color = c, fontSize = 12.sp, fontWeight = FontWeight.SemiBold,
        modifier = Modifier
            .clip(RoundedCornerShape(50))
            .background(c.copy(alpha = 0.15f))
            .padding(horizontal = 8.dp, vertical = 2.dp),
    )
}

@Composable
private fun NetworkCard(
    down: Float,
    up: Float,
    downHistory: List<Float>,
    upHistory: List<Float>,
    modifier: Modifier,
) {
    DeckCard(modifier.fillMaxHeight()) {
        Column(Modifier.fillMaxSize().padding(14.dp)) {
            Row(Modifier.height(24.dp), verticalAlignment = Alignment.CenterVertically) {
                Icon(Icons.Rounded.SwapVert, null, tint = Palette.Pink, modifier = Modifier.size(18.dp))
                Spacer(Modifier.width(6.dp))
                Text("Ağ", color = Palette.TextDim, fontSize = 13.sp, fontWeight = FontWeight.SemiBold)
            }
            Row(verticalAlignment = Alignment.CenterVertically) {
                RateText(Icons.Rounded.ArrowDownward, "İndirme", down, Palette.Pink, Modifier.weight(1f))
                RateText(Icons.Rounded.ArrowUpward, "Yükleme", up, Palette.Cyan, Modifier.weight(1f))
            }
            Spacer(Modifier.height(6.dp))
            val top = ((downHistory + upHistory).maxOrNull() ?: 1f).coerceAtLeast(1024f) * 1.15f
            Box(Modifier.fillMaxWidth().weight(1f)) {
                Sparkline(downHistory, Palette.Pink, Modifier.fillMaxSize(), max = top)
                Sparkline(upHistory, Palette.Cyan, Modifier.fillMaxSize(), max = top)
            }
        }
    }
}

@Composable
private fun RateText(icon: ImageVector, label: String, value: Float, color: Color, modifier: Modifier) {
    Row(modifier, verticalAlignment = Alignment.CenterVertically) {
        Icon(icon, null, tint = color, modifier = Modifier.size(20.dp))
        Spacer(Modifier.width(4.dp))
        Column {
            Text(formatRate(value), color = Palette.Text, fontSize = 19.sp, fontWeight = FontWeight.Bold, maxLines = 1)
            Text(label, color = Palette.TextDim, fontSize = 11.sp)
        }
    }
}
