package com.pcdeck.app.ui

import androidx.compose.animation.animateColorAsState
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.pager.HorizontalPager
import androidx.compose.foundation.pager.rememberPagerState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.MoreVert
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.pcdeck.app.net.ConnStatus
import com.pcdeck.app.net.DeckClient
import kotlinx.coroutines.launch

private val pages = listOf("Kısayollar", "Medya", "Performans")

@Composable
fun DeckScreen(client: DeckClient, status: ConnStatus) {
    val pager = rememberPagerState(initialPage = 0) { pages.size }
    val scope = rememberCoroutineScope()
    val pcName by client.pcName.collectAsStateWithLifecycle()

    // Kısayol sürüklenirken sayfalar arası kaydırma kapalı.
    var reordering by remember { mutableStateOf(false) }

    Column(Modifier.fillMaxSize()) {
        HorizontalPager(
            state = pager,
            beyondViewportPageCount = 1,
            userScrollEnabled = !reordering,
            modifier = Modifier
                .weight(1f)
                .fillMaxWidth(),
        ) { page ->
            when (page) {
                0 -> ShortcutsPage(client, onReorderingChange = { reordering = it })
                1 -> MediaPage(client)
                else -> PerfPage(client)
            }
        }

        // Alt çubuk: bağlantı durumu · sayfa sekmeleri · menü
        Row(
            Modifier
                .fillMaxWidth()
                .height(40.dp)
                .padding(horizontal = 16.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Row(Modifier.weight(1f), verticalAlignment = Alignment.CenterVertically) {
                val ok = status == ConnStatus.Connected
                Box(
                    Modifier
                        .size(8.dp)
                        .clip(CircleShape)
                        .background(if (ok) Palette.Green else Palette.Orange)
                )
                Spacer(Modifier.width(8.dp))
                Text(
                    if (ok) pcName else "Yeniden bağlanıyor…",
                    color = Palette.TextDim, fontSize = 12.sp, maxLines = 1,
                )
            }
            Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                pages.forEachIndexed { i, title ->
                    val selected = pager.currentPage == i
                    val bg by animateColorAsState(if (selected) Palette.Accent.copy(alpha = 0.22f) else Palette.Bg, label = "tab")
                    Text(
                        title,
                        color = if (selected) Palette.Text else Palette.TextDim,
                        fontSize = 13.sp,
                        fontWeight = if (selected) FontWeight.SemiBold else FontWeight.Normal,
                        modifier = Modifier
                            .clip(RoundedCornerShape(50))
                            .background(bg)
                            .clickable { scope.launch { pager.animateScrollToPage(i) } }
                            .padding(horizontal = 14.dp, vertical = 5.dp),
                    )
                }
            }
            Box(Modifier.weight(1f), contentAlignment = Alignment.CenterEnd) {
                var open by remember { mutableStateOf(false) }
                IconButton(onClick = { open = true }) {
                    Icon(Icons.Rounded.MoreVert, contentDescription = "Menü", tint = Palette.TextDim)
                }
                DropdownMenu(expanded = open, onDismissRequest = { open = false }) {
                    DropdownMenuItem(
                        text = { Text("Bağlantıyı unut / başka bilgisayar") },
                        onClick = { open = false; client.forget() },
                    )
                }
            }
        }
    }
}
