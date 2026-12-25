package com.pcdeck.app.ui

import android.view.HapticFeedbackConstants
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Add
import androidx.compose.material.icons.rounded.Apps
import androidx.compose.material.icons.rounded.ChevronLeft
import androidx.compose.material.icons.rounded.ChevronRight
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.Delete
import androidx.compose.material.icons.rounded.Keyboard
import androidx.compose.material.icons.rounded.Language
import androidx.compose.material.icons.rounded.Search
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.pointer.changedToUp
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.boundsInRoot
import androidx.compose.ui.layout.onGloballyPositioned
import androidx.compose.ui.layout.positionInRoot
import androidx.compose.ui.zIndex
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.ui.unit.Dp
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.scale
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.pcdeck.app.net.DeckClient
import com.pcdeck.app.net.Shortcut

/** Ekleme karesinin kimliği. */
private const val AddKey = "__add"

/**
 * Kısayol ızgarası.
 * - Dokun: çalıştır
 * - Basılı tut, bırak: silme penceresi
 * - Basılı tut, sürükle: sırayı değiştir (sürüklerken sayfa kaydırma kapalı)
 */
@Composable
fun ShortcutsPage(client: DeckClient, onReorderingChange: (Boolean) -> Unit = {}) {
    val items by client.shortcuts.collectAsStateWithLifecycle()
    val icons by client.icons.collectAsStateWithLifecycle()
    var showAdd by remember { mutableStateOf(false) }
    var deleting by remember { mutableStateOf<Shortcut?>(null) }
    val view = LocalView.current

    // Sürükleme sırasında gösterilen yerel sıra; sürükleme yokken sunucudaki sıraya eşitlenir.
    var order by remember { mutableStateOf(items.map { it.id }) }
    var dragId by remember { mutableStateOf<String?>(null) }
    var pressedId by remember { mutableStateOf<String?>(null) }
    var dragPos by remember { mutableStateOf(Offset.Zero) } // parmak (kök koordinatları)
    var grab by remember { mutableStateOf(Offset.Zero) }    // parmağın karenin sol üstüne uzaklığı
    val rects = remember { mutableStateMapOf<String, Rect>() } // karelerin yuvaları (kök koordinatları)
    var origin by remember { mutableStateOf(Offset.Zero) }  // kabın kökteki konumu
    // Yer değiştirdikten sonra yerleşim güncellenene kadar yeni değişim yapma (titremeyi önler).
    val pending = remember { booleanArrayOf(false) }

    LaunchedEffect(items) { if (dragId == null) order = items.map { it.id } }

    val byId = items.associateBy { it.id }
    val shown = order.mapNotNull { byId[it] } + items.filter { it.id !in order }
    val latestShown by rememberUpdatedState(shown)
    val latestItems by rememberUpdatedState(items)
    val latestReordering by rememberUpdatedState(onReorderingChange)

    fun hit(p: Offset, exclude: String? = null): String? =
        rects.entries.firstOrNull { it.key != exclude && it.value.contains(p) }?.key

    val gestures = Modifier.pointerInput(Unit) {
        awaitEachGesture {
            val down = awaitFirstDown(requireUnconsumed = false)
            val id = hit(down.position + origin) ?: return@awaitEachGesture
            val slop = viewConfiguration.touchSlop
            pressedId = id
            // 1: dokunma, 2: iptal (kaydırma vb.), null: uzun basma
            val result: Int? = withTimeoutOrNull(viewConfiguration.longPressTimeoutMillis) {
                var r: Int
                while (true) {
                    val ev = awaitPointerEvent()
                    val c = ev.changes.firstOrNull { it.id == down.id }
                    if (c == null) { r = 2; break }
                    if (c.changedToUp()) { r = 1; break }
                    if (c.isConsumed || (c.position - down.position).getDistance() > slop) { r = 2; break }
                }
                r
            }
            pressedId = null
            when {
                result == 1 -> {
                    view.performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY)
                    if (id == AddKey) showAdd = true else client.run(id)
                }
                result == null && id == AddKey -> showAdd = true
                result == null -> {
                    view.performHapticFeedback(HapticFeedbackConstants.LONG_PRESS)
                    val slot = rects[id] ?: return@awaitEachGesture
                    dragId = id
                    latestReordering(true)
                    grab = down.position + origin - slot.topLeft
                    dragPos = down.position + origin
                    var moved = false
                    try {
                        while (true) {
                            val ev = awaitPointerEvent()
                            val c = ev.changes.firstOrNull { it.id == down.id } ?: break
                            c.consume()
                            // changedToUp() işlenmiş olayları yok sayar: doğrudan basılı mı diye bak.
                            if (!c.pressed) break
                            dragPos = c.position + origin
                            if (!moved && (c.position - down.position).getDistance() > slop) moved = true
                            if (moved && !pending[0]) {
                                val target = hit(dragPos, exclude = id)
                                if (target != null && target != AddKey) {
                                    val cur = latestShown.map { it.id }.toMutableList()
                                    val from = cur.indexOf(id)
                                    val to = cur.indexOf(target)
                                    if (from >= 0 && to >= 0 && from != to) {
                                        cur.removeAt(from)
                                        cur.add(to, id)
                                        order = cur
                                        pending[0] = true
                                    }
                                }
                            }
                        }
                    } finally {
                        dragId = null
                        pending[0] = false
                        latestReordering(false)
                    }
                    if (!moved) {
                        deleting = latestItems.firstOrNull { it.id == id }
                    } else if (order != latestItems.map { it.id }) {
                        client.reorderShortcuts(order)
                    }
                }
            }
        }
    }

    /** Kare yuvası: sınırlarını kaydeder; sürüklenen kare parmağı izler ve üstte çizilir. */
    fun Modifier.slot(id: String): Modifier = this
        .onGloballyPositioned { c ->
            val r = c.boundsInRoot()
            if (rects[id] != r) {
                rects[id] = r
                if (id == dragId) pending[0] = false
            }
        }
        .zIndex(if (id == dragId) 1f else 0f)
        .graphicsLayer {
            if (id == dragId) {
                val s = rects[id]
                if (s != null) {
                    translationX = dragPos.x - grab.x - s.left
                    translationY = dragPos.y - grab.y - s.top
                }
                scaleX = 1.06f
                scaleY = 1.06f
                shadowElevation = 24f
                shape = RoundedCornerShape(22.dp)
                clip = false
            }
        }

    @Composable
    fun Tile(index: Int, modifier: Modifier, size: Dp) {
        if (index < shown.size) {
            val s = shown[index]
            DisposableEffect(s.id) { onDispose { rects.remove(s.id) } }
            DeckTile(
                label = s.name,
                sub = if (s.kind == "keys") s.target.uppercase() else null,
                image = s.icon?.let { icons[it] },
                fallback = kindIcon(s.kind),
                pressed = pressedId == s.id,
                lifted = dragId == s.id,
                modifier = modifier.slot(s.id),
                size = size,
            )
        } else {
            DisposableEffect(Unit) { onDispose { rects.remove(AddKey) } }
            AddTile(
                hint = items.isEmpty(),
                pressed = pressedId == AddKey,
                modifier = modifier.slot(AddKey),
                size = size,
            )
        }
    }

    fun keyOf(i: Int) = if (i < shown.size) shown[i].id else AddKey

    val count = shown.size + 1 // + ekleme karesi
    val gap = 12.dp
    BoxWithConstraints(
        Modifier
            .fillMaxSize()
            .padding(16.dp)
            .onGloballyPositioned { origin = it.positionInRoot() }
            .then(gestures)
    ) {
        val layout = fitGrid(count, maxWidth, maxHeight, gap)
        if (layout != null) {
            // Ekranı kare sayısına göre eşit hücrelere böl.
            val (cols, rows) = layout
            val cell = minOf((maxWidth - gap * (cols - 1)) / cols, (maxHeight - gap * (rows - 1)) / rows)
            Column(Modifier.fillMaxSize(), verticalArrangement = Arrangement.spacedBy(gap)) {
                for (r in 0 until rows) {
                    val start = r * cols
                    val inRow = minOf(cols, count - start)
                    val hasDragged = (start until start + inRow).any { keyOf(it) == dragId }
                    Row(
                        Modifier.fillMaxWidth().weight(1f).zIndex(if (hasDragged) 1f else 0f),
                        horizontalArrangement = Arrangement.spacedBy(gap),
                    ) {
                        // Eksik son satırı ortala: hücreler aynı genişlikte kalır.
                        val pad = (cols - inRow) / 2f
                        if (pad > 0f) Spacer(Modifier.weight(pad))
                        for (i in start until start + inRow) {
                            key(keyOf(i)) {
                                Tile(i, Modifier.weight(1f).fillMaxHeight(), cell)
                            }
                        }
                        if (pad > 0f) Spacer(Modifier.weight(pad))
                    }
                }
            }
        } else {
            // Çok fazla kısayol: kaydırılabilir ızgara (sürüklerken kaydırma kapalı).
            LazyVerticalGrid(
                columns = GridCells.Adaptive(MinCell),
                horizontalArrangement = Arrangement.spacedBy(gap),
                verticalArrangement = Arrangement.spacedBy(gap),
                userScrollEnabled = dragId == null,
                modifier = Modifier.fillMaxSize(),
            ) {
                items(count, key = { i -> keyOf(i) }) { i ->
                    Tile(i, Modifier.aspectRatio(1f), MinCell)
                }
            }
        }
    }

    deleting?.let { s ->
        DeleteDialog(
            s,
            onDismiss = { deleting = null },
            onDelete = { client.removeShortcut(s.id); deleting = null },
        )
    }
    if (showAdd) AddShortcutDialog(client, onDismiss = { showAdd = false })
}

/** Bundan küçük hücrelerde kaydırılabilir ızgaraya geçilir. */
private val MinCell = 96.dp

/**
 * n kareyi alana sığdıran sütun × satır düzeni: hücrenin kısa kenarı en büyük olanı seçer
 * (eşitlikte daha az boş hücre). Hücre MinCell'den küçük kalıyorsa null.
 */
private fun fitGrid(n: Int, w: Dp, h: Dp, gap: Dp): Pair<Int, Int>? {
    var best: Pair<Int, Int>? = null
    var bestSide = 0f
    var bestEmpty = Int.MAX_VALUE
    for (cols in 1..n) {
        val rows = (n + cols - 1) / cols
        val cw = (w - gap * (cols - 1)) / cols
        val ch = (h - gap * (rows - 1)) / rows
        val side = minOf(cw.value, ch.value)
        val empty = cols * rows - n
        if (side > bestSide + 0.5f || (side > bestSide - 0.5f && empty < bestEmpty)) {
            best = cols to rows
            bestSide = side
            bestEmpty = empty
        }
    }
    return if (bestSide >= MinCell.value) best else null
}

private fun kindIcon(kind: String): ImageVector = when (kind) {
    "keys" -> Icons.Rounded.Keyboard
    "url" -> Icons.Rounded.Language
    else -> Icons.Rounded.Apps
}

/** Görsel kare; dokunma işlemleri ızgaradan yönetilir (onClick verilirse kendisi de tıklanabilir). */
@Composable
private fun DeckTile(
    label: String,
    sub: String?,
    image: ImageBitmap?,
    fallback: ImageVector,
    modifier: Modifier = Modifier.aspectRatio(1f),
    /** Hücrenin kısa kenarı: ikon ve yazı buna göre ölçeklenir. */
    size: Dp = 118.dp,
    pressed: Boolean = false,
    lifted: Boolean = false,
    onClick: (() -> Unit)? = null,
) {
    val view = LocalView.current
    val scale by animateFloatAsState(if (pressed) 0.95f else 1f, label = "press")
    val shape = RoundedCornerShape(22.dp)
    val iconSize = (size.value * 0.44f).coerceIn(40f, 150f)
    val font = (size.value * 0.11f).coerceIn(12f, 22f)
    val active = pressed || lifted
    Column(
        modifier
            .scale(scale)
            .clip(shape)
            .background(if (active) Palette.Surface2 else Palette.Surface)
            .border(if (lifted) 2.dp else 1.dp, if (active) Palette.Accent else Palette.Border, shape)
            .then(
                if (onClick != null) Modifier.clickable {
                    view.performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY)
                    onClick()
                } else Modifier
            )
            .padding(10.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.Center,
    ) {
        if (image != null) {
            Image(image, contentDescription = null, modifier = Modifier.size(iconSize.dp))
        } else {
            Box(
                Modifier
                    .size(iconSize.dp)
                    .clip(RoundedCornerShape(14.dp))
                    .background(Palette.Accent.copy(alpha = 0.18f)),
                contentAlignment = Alignment.Center,
            ) {
                Icon(fallback, null, tint = Palette.Accent, modifier = Modifier.size((iconSize * 0.6f).dp))
            }
        }
        Spacer(Modifier.height((size.value * 0.07f).coerceIn(6f, 16f).dp))
        Text(
            label, color = Palette.Text, fontSize = font.sp, fontWeight = FontWeight.Medium,
            maxLines = 1, overflow = TextOverflow.Ellipsis, textAlign = TextAlign.Center,
        )
        if (sub != null) {
            Text(sub, color = Palette.TextDim, fontSize = (font * 0.75f).sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
    }
}

@Composable
private fun AddTile(
    hint: Boolean,
    modifier: Modifier = Modifier.aspectRatio(1f),
    size: Dp = 118.dp,
    pressed: Boolean = false,
) {
    val shape = RoundedCornerShape(22.dp)
    val scale by animateFloatAsState(if (pressed) 0.95f else 1f, label = "press")
    Column(
        modifier
            .scale(scale)
            .clip(shape)
            .border(1.5.dp, if (pressed) Palette.Accent else Palette.Border, shape)
            .padding(10.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.Center,
    ) {
        Icon(Icons.Rounded.Add, null, tint = Palette.TextDim, modifier = Modifier.size((size.value * 0.3f).coerceIn(32f, 96f).dp))
        Spacer(Modifier.height(6.dp))
        Text(
            if (hint) "Kısayol ekle" else "Ekle",
            color = Palette.TextDim, fontSize = (size.value * 0.11f).coerceIn(12f, 22f).sp, textAlign = TextAlign.Center,
        )
    }
}

@Composable
private fun DeleteDialog(s: Shortcut, onDismiss: () -> Unit, onDelete: () -> Unit) {
    Dialog(onDismissRequest = onDismiss) {
        DeckCard {
            Column(Modifier.padding(20.dp)) {
                Text(s.name, fontSize = 20.sp, fontWeight = FontWeight.SemiBold, color = Palette.Text)
                Text(s.target, color = Palette.TextDim, fontSize = 12.sp, maxLines = 2, overflow = TextOverflow.Ellipsis)
                Spacer(Modifier.height(6.dp))
                Text("Bu kısayol silinsin mi?", color = Palette.Text, fontSize = 14.sp)
                Spacer(Modifier.height(16.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalAlignment = Alignment.CenterVertically) {
                    Spacer(Modifier.weight(1f))
                    OutlinedButton(onClick = onDismiss) { Text("Vazgeç") }
                    Button(
                        onClick = onDelete,
                        colors = ButtonDefaults.buttonColors(containerColor = Palette.Red),
                    ) {
                        Icon(Icons.Rounded.Delete, null); Spacer(Modifier.width(4.dp)); Text("Sil")
                    }
                }
            }
        }
    }
}

// ---------------------------------------------------------------------- ekleme

private val addTabs = listOf("Uygulama", "Tuş kombinasyonu", "Web sitesi")

@Composable
private fun AddShortcutDialog(client: DeckClient, onDismiss: () -> Unit) {
    var tab by remember { mutableIntStateOf(0) }
    Dialog(onDismissRequest = onDismiss, properties = DialogProperties(usePlatformDefaultWidth = false)) {
        DeckCard(
            Modifier
                .fillMaxWidth(0.92f)
                .fillMaxSize(0.9f)
        ) {
            Column(Modifier.fillMaxSize().padding(16.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text("Kısayol ekle", fontSize = 20.sp, fontWeight = FontWeight.SemiBold, color = Palette.Text)
                    Spacer(Modifier.width(20.dp))
                    addTabs.forEachIndexed { i, t ->
                        val sel = i == tab
                        Text(
                            t,
                            color = if (sel) Palette.Text else Palette.TextDim,
                            fontSize = 14.sp,
                            modifier = Modifier
                                .padding(end = 6.dp)
                                .clip(RoundedCornerShape(50))
                                .background(if (sel) Palette.Accent.copy(alpha = 0.25f) else Palette.Surface)
                                .clickable { tab = i }
                                .padding(horizontal = 14.dp, vertical = 6.dp),
                        )
                    }
                    Spacer(Modifier.weight(1f))
                    IconButton(onClick = onDismiss) { Icon(Icons.Rounded.Close, "Kapat", tint = Palette.TextDim) }
                }
                Spacer(Modifier.height(10.dp))
                when (tab) {
                    0 -> AppPicker(client, onDismiss)
                    1 -> KeysForm(client, onDismiss)
                    else -> UrlForm(client, onDismiss)
                }
            }
        }
    }
}

@Composable
private fun AppPicker(client: DeckClient, onDone: () -> Unit) {
    val apps by client.apps.collectAsStateWithLifecycle()
    val icons by client.icons.collectAsStateWithLifecycle()
    var query by remember { mutableStateOf("") }
    LaunchedEffect(Unit) { client.requestApps() }

    OutlinedTextField(
        value = query,
        onValueChange = { query = it },
        leadingIcon = { Icon(Icons.Rounded.Search, null) },
        placeholder = { Text("Program ara") },
        singleLine = true,
        modifier = Modifier.fillMaxWidth(),
    )
    Spacer(Modifier.height(10.dp))
    val list = apps
    if (list == null) {
        Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
            CircularProgressIndicator(color = Palette.Accent)
        }
        return
    }
    val filtered = if (query.isBlank()) list else list.filter { it.name.contains(query.trim(), ignoreCase = true) }
    LazyVerticalGrid(
        columns = GridCells.Adaptive(96.dp),
        horizontalArrangement = Arrangement.spacedBy(8.dp),
        verticalArrangement = Arrangement.spacedBy(8.dp),
        modifier = Modifier.fillMaxSize(),
    ) {
        items(filtered, key = { it.target }) { app ->
            DeckTile(
                label = app.name,
                sub = null,
                image = app.icon?.let { icons[it] },
                fallback = Icons.Rounded.Apps,
                size = 96.dp,
                onClick = {
                    client.addShortcut(app.name, "app", app.target)
                    onDone()
                },
            )
        }
    }
}

@Composable
private fun KeysForm(client: DeckClient, onDone: () -> Unit) {
    var name by remember { mutableStateOf("") }
    var keys by remember { mutableStateOf("") }
    Column(Modifier.verticalScroll(rememberScrollState())) {
        Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            OutlinedTextField(
                value = name, onValueChange = { name = it },
                label = { Text("İsim (örn. Mikrofonu kapat)") }, singleLine = true,
                modifier = Modifier.weight(1f),
            )
            OutlinedTextField(
                value = keys, onValueChange = { keys = it.lowercase() },
                label = { Text("Tuşlar (örn. ctrl+shift+m)") }, singleLine = true,
                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Ascii),
                modifier = Modifier.weight(1f),
            )
        }
        Spacer(Modifier.height(10.dp))
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            listOf("ctrl", "shift", "alt", "win").forEach { k ->
                OutlinedButton(onClick = {
                    keys = if (keys.isEmpty() || keys.endsWith("+")) "$keys$k+" else "$keys+$k+"
                }) { Text(k.replaceFirstChar { it.uppercase() }) }
            }
            OutlinedButton(onClick = { keys = "" }) { Text("Temizle") }
        }
        Spacer(Modifier.height(10.dp))
        Text(
            "Tuşları + ile ayırın. Harfler, rakamlar, f1–f24, enter, esc, tab, space, delete, home, end, " +
                "pageup, pagedown, up/down/left/right, printscreen, volumeup, volumedown, mute, playpause, next, prev.\n" +
                "Örnekler: win+d (masaüstü), ctrl+shift+esc (görev yöneticisi), win+shift+s (ekran alıntısı), alt+f4.",
            color = Palette.TextDim, fontSize = 12.sp,
        )
        Spacer(Modifier.height(12.dp))
        Button(
            onClick = { client.addShortcut(name.trim(), "keys", keys.trim().trimEnd('+')); onDone() },
            enabled = name.isNotBlank() && keys.isNotBlank(),
            colors = ButtonDefaults.buttonColors(containerColor = Palette.Accent),
        ) { Text("Ekle") }
    }
}

@Composable
private fun UrlForm(client: DeckClient, onDone: () -> Unit) {
    var name by remember { mutableStateOf("") }
    var url by remember { mutableStateOf("") }
    Column(Modifier.verticalScroll(rememberScrollState())) {
        Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            OutlinedTextField(
                value = name, onValueChange = { name = it },
                label = { Text("İsim (örn. YouTube)") }, singleLine = true,
                modifier = Modifier.weight(1f),
            )
            OutlinedTextField(
                value = url, onValueChange = { url = it.trim() },
                label = { Text("Adres (örn. youtube.com)") }, singleLine = true,
                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Uri),
                modifier = Modifier.weight(1f),
            )
        }
        Spacer(Modifier.height(10.dp))
        Text("Bilgisayarınızdaki varsayılan tarayıcıda açılır.", color = Palette.TextDim, fontSize = 12.sp)
        Spacer(Modifier.height(12.dp))
        Button(
            onClick = { client.addShortcut(name.trim(), "url", url); onDone() },
            enabled = name.isNotBlank() && url.isNotBlank(),
            colors = ButtonDefaults.buttonColors(containerColor = Palette.Accent),
        ) { Text("Ekle") }
    }
}
