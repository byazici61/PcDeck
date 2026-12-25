package com.pcdeck.app.ui

import android.os.SystemClock
import android.view.HapticFeedbackConstants
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.VolumeOff
import androidx.compose.material.icons.automirrored.rounded.VolumeUp
import androidx.compose.material.icons.rounded.Check
import androidx.compose.material.icons.rounded.DesktopWindows
import androidx.compose.material.icons.rounded.ExpandMore
import androidx.compose.material.icons.rounded.Forward10
import androidx.compose.material.icons.rounded.Headphones
import androidx.compose.material.icons.rounded.Mic
import androidx.compose.material.icons.rounded.MicOff
import androidx.compose.material.icons.rounded.MusicNote
import androidx.compose.material.icons.rounded.Pause
import androidx.compose.material.icons.rounded.PlayArrow
import androidx.compose.material.icons.rounded.Repeat
import androidx.compose.material.icons.rounded.RepeatOne
import androidx.compose.material.icons.rounded.Replay10
import androidx.compose.material.icons.rounded.SettingsSuggest
import androidx.compose.material.icons.rounded.Shuffle
import androidx.compose.material.icons.rounded.SkipNext
import androidx.compose.material.icons.rounded.SkipPrevious
import androidx.compose.material.icons.rounded.Speaker
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.FilledIconButton
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.IconButtonDefaults
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.blur
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.pcdeck.app.net.AudioDevice
import com.pcdeck.app.net.AudioState
import com.pcdeck.app.net.DeckClient
import com.pcdeck.app.net.MediaState
import com.pcdeck.app.net.MicState
import kotlinx.coroutines.delay

@Composable
fun MediaPage(client: DeckClient) {
    val media by client.media.collectAsStateWithLifecycle()
    val art by client.art.collectAsStateWithLifecycle()
    val audio by client.audio.collectAsStateWithLifecycle()
    val icons by client.icons.collectAsStateWithLifecycle()

    Row(
        Modifier
            .fillMaxSize()
            .padding(16.dp),
        horizontalArrangement = Arrangement.spacedBy(16.dp),
    ) {
        NowPlaying(media, art, client, Modifier.weight(0.85f).fillMaxHeight())
        VolumeMixer(audio, icons, client, Modifier.weight(1.25f).fillMaxHeight())
    }
}

@Composable
private fun NowPlaying(media: MediaState, art: ImageBitmap?, client: DeckClient, modifier: Modifier) {
    val view = LocalView.current
    val now by produceState(SystemClock.elapsedRealtime()) {
        while (true) {
            value = SystemClock.elapsedRealtime()
            delay(500)
        }
    }
    val pos = if (media.playing && media.duration > 0)
        (media.position + (now - media.receivedAt) / 1000.0).coerceAtMost(media.duration)
    else media.position

    fun tap(action: String) {
        view.performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY)
        client.media(action)
    }

    DeckCard(modifier) {
        // Bulanık kapak arka planı
        if (art != null) {
            Image(
                art, null,
                contentScale = ContentScale.Crop,
                modifier = Modifier
                    .fillMaxSize()
                    .blur(40.dp)
                    .alpha(0.35f),
            )
            Box(
                Modifier
                    .fillMaxSize()
                    .background(Brush.verticalGradient(listOf(Color.Transparent, Palette.Surface.copy(alpha = 0.9f))))
            )
        }
        Column(
            Modifier
                .fillMaxSize()
                .padding(horizontal = 20.dp, vertical = 16.dp),
            verticalArrangement = Arrangement.SpaceBetween,
        ) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Box(
                    Modifier
                        .size(100.dp)
                        .clip(RoundedCornerShape(18.dp))
                        .background(Palette.Surface2),
                    contentAlignment = Alignment.Center,
                ) {
                    if (art != null) {
                        Image(art, null, contentScale = ContentScale.Crop, modifier = Modifier.fillMaxSize())
                    } else {
                        Icon(Icons.Rounded.MusicNote, null, tint = Palette.TextDim, modifier = Modifier.size(48.dp))
                    }
                }
                Spacer(Modifier.width(14.dp))
                Column(Modifier.weight(1f)) {
                    if (media.app.isNotEmpty()) {
                        SourcePicker(media, client)
                        Spacer(Modifier.height(6.dp))
                    }
                    Text(
                        if (media.hasSession) media.title.ifEmpty { "Bilinmeyen parça" } else "Şu an bir şey çalmıyor",
                        color = Palette.Text, fontSize = 18.sp, fontWeight = FontWeight.Bold,
                        maxLines = 2, overflow = TextOverflow.Ellipsis, lineHeight = 24.sp,
                    )
                    if (media.artist.isNotEmpty()) {
                        Spacer(Modifier.height(4.dp))
                        Text(media.artist, color = Palette.TextDim, fontSize = 14.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    }
                }
            }

            if (media.duration > 0) SeekBar(pos, media, client)

            Row(
                Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceEvenly,
                verticalAlignment = Alignment.CenterVertically,
            ) {
                ToggleButton(
                    icon = Icons.Rounded.Shuffle, desc = "Karıştır",
                    active = media.shuffle == true, enabled = media.shuffle != null,
                ) { tap("shuffle") }
                SmallButton(Icons.Rounded.Replay10, "10 sn geri", media.canSeek) { tap("back10") }
                IconButton(onClick = { tap("prev") }, modifier = Modifier.size(46.dp)) {
                    Icon(Icons.Rounded.SkipPrevious, "Önceki", tint = Palette.Text, modifier = Modifier.size(30.dp))
                }
                FilledIconButton(
                    onClick = { tap("playpause") },
                    colors = IconButtonDefaults.filledIconButtonColors(containerColor = Palette.Accent),
                    modifier = Modifier.size(60.dp),
                ) {
                    Icon(
                        if (media.playing) Icons.Rounded.Pause else Icons.Rounded.PlayArrow,
                        "Oynat / duraklat", tint = Color.White, modifier = Modifier.size(34.dp),
                    )
                }
                IconButton(onClick = { tap("next") }, modifier = Modifier.size(46.dp)) {
                    Icon(Icons.Rounded.SkipNext, "Sonraki", tint = Palette.Text, modifier = Modifier.size(30.dp))
                }
                SmallButton(Icons.Rounded.Forward10, "10 sn ileri", media.canSeek) { tap("fwd10") }
                ToggleButton(
                    icon = if (media.repeat == "track") Icons.Rounded.RepeatOne else Icons.Rounded.Repeat,
                    desc = "Tekrarla",
                    active = media.repeat == "track" || media.repeat == "list",
                    enabled = media.repeat != null,
                ) { tap("repeat") }
            }
        }
    }
}

/** Birden fazla uygulama medya çalıyorsa hangisinin kontrol edileceğini seçer. */
@Composable
private fun SourcePicker(media: MediaState, client: DeckClient) {
    var open by remember { mutableStateOf(false) }
    val many = media.sources.size > 1
    Box {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            modifier = Modifier
                .clip(RoundedCornerShape(50))
                .background(if (many) Palette.Accent.copy(alpha = 0.15f) else Color.Transparent)
                .clickable(enabled = many) { open = true }
                .padding(horizontal = if (many) 10.dp else 0.dp, vertical = 3.dp),
        ) {
            Text(
                media.app.uppercase(), color = Palette.Accent, fontSize = 11.sp,
                fontWeight = FontWeight.SemiBold, letterSpacing = 1.sp,
            )
            if (many) {
                Text(
                    "  ${media.sources.size} kaynak", color = Palette.TextDim, fontSize = 11.sp,
                )
                Icon(Icons.Rounded.ExpandMore, null, tint = Palette.Accent, modifier = Modifier.size(16.dp))
            }
        }
        DropdownMenu(open, { open = false }, containerColor = Palette.Surface2) {
            media.sources.forEach { s ->
                DropdownMenuItem(
                    text = { Text(s.app.ifEmpty { s.id }, color = Palette.Text) },
                    leadingIcon = {
                        if (s.id == media.sourceId) Icon(Icons.Rounded.Check, null, tint = Palette.Accent)
                        else Spacer(Modifier.size(24.dp))
                    },
                    onClick = {
                        open = false
                        client.selectMediaSource(s.id)
                    },
                )
            }
        }
    }
}

/** Sürüklenebilir zaman çubuğu: bırakınca o noktaya sarar. */
@Composable
private fun SeekBar(pos: Double, media: MediaState, client: DeckClient) {
    var dragging by remember { mutableStateOf(false) }
    var local by remember { mutableFloatStateOf(0f) }
    var holdUntil by remember { mutableLongStateOf(0L) }
    val held = SystemClock.elapsedRealtime() < holdUntil
    val shown = if (dragging || held) local.toDouble() else pos
    LaunchedEffect(holdUntil) {
        if (holdUntil > 0) {
            delay(1600)
            holdUntil = 0L
        }
    }

    Column {
        Slider(
            value = shown.toFloat().coerceIn(0f, media.duration.toFloat()),
            onValueChange = { dragging = true; local = it },
            onValueChangeFinished = {
                dragging = false
                holdUntil = SystemClock.elapsedRealtime() + 1500
                client.seek(local.toDouble())
            },
            enabled = media.canSeek,
            valueRange = 0f..media.duration.toFloat().coerceAtLeast(1f),
            colors = SliderDefaults.colors(
                thumbColor = Palette.Accent,
                activeTrackColor = Palette.Accent,
                inactiveTrackColor = Palette.Surface2,
                disabledThumbColor = Color.Transparent,
                disabledActiveTrackColor = Palette.Accent,
                disabledInactiveTrackColor = Palette.Surface2,
            ),
            modifier = Modifier.fillMaxWidth().height(28.dp),
        )
        Row {
            Text(formatTime(shown), color = Palette.TextDim, fontSize = 11.sp)
            Spacer(Modifier.weight(1f))
            Text(formatTime(media.duration), color = Palette.TextDim, fontSize = 11.sp)
        }
    }
}

@Composable
private fun SmallButton(icon: ImageVector, desc: String, enabled: Boolean, onClick: () -> Unit) {
    IconButton(onClick = onClick, enabled = enabled, modifier = Modifier.size(38.dp)) {
        Icon(icon, desc, tint = if (enabled) Palette.Text else Palette.TextDim.copy(alpha = 0.35f), modifier = Modifier.size(24.dp))
    }
}

@Composable
private fun ToggleButton(icon: ImageVector, desc: String, active: Boolean, enabled: Boolean, onClick: () -> Unit) {
    IconButton(onClick = onClick, enabled = enabled, modifier = Modifier.size(36.dp)) {
        Box(
            Modifier
                .aspectRatio(1f)
                .clip(CircleShape)
                .background(if (active) Palette.Accent.copy(alpha = 0.2f) else Color.Transparent),
            contentAlignment = Alignment.Center,
        ) {
            Icon(
                icon, desc,
                tint = when {
                    !enabled -> Palette.TextDim.copy(alpha = 0.35f)
                    active -> Palette.Accent
                    else -> Palette.TextDim
                },
                modifier = Modifier.size(20.dp),
            )
        }
    }
}

@Composable
private fun VolumeMixer(audio: AudioState, icons: Map<String, ImageBitmap>, client: DeckClient, modifier: Modifier) {
    DeckCard(modifier) {
        Column(Modifier.fillMaxSize().padding(16.dp)) {
            // Başlık: etkin çıkış aygıtı, dokununca değiştirilebilir
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text("Ses", color = Palette.Text, fontSize = 18.sp, fontWeight = FontWeight.SemiBold)
                Spacer(Modifier.width(10.dp))
                DevicePicker(
                    current = audio.outputs.firstOrNull { it.id == audio.deviceId }
                        ?: AudioDevice(audio.deviceId, audio.device, "other"),
                    devices = audio.outputs,
                    onPick = { client.setAudioDevice(it.id) },
                    modifier = Modifier.weight(1f, fill = false),
                )
            }
            Spacer(Modifier.height(6.dp))
            Row(verticalAlignment = Alignment.CenterVertically) {
                BigToggle(
                    on = !audio.muted, label = "Ses",
                    onIcon = Icons.AutoMirrored.Rounded.VolumeUp, offIcon = Icons.AutoMirrored.Rounded.VolumeOff,
                    onColor = Palette.Accent,
                ) { client.setMute(!audio.muted) }
                Spacer(Modifier.width(10.dp))
                DeckSlider(audio.master, client::setVolume, Modifier.weight(1f))
                Text(
                    "${audio.master}", color = Palette.Text, fontSize = 16.sp, fontWeight = FontWeight.SemiBold,
                    modifier = Modifier.width(40.dp).padding(start = 8.dp),
                )
            }
            audio.mic?.let { MicRow(it, audio.inputs, client) }
            Spacer(Modifier.height(4.dp))
            Box(Modifier.fillMaxWidth().height(1.dp).background(Palette.Border))
            Spacer(Modifier.height(6.dp))
            LazyColumn(Modifier.fillMaxSize()) {
                items(audio.sessions, key = { it.key }) { s ->
                    Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.padding(vertical = 2.dp)) {
                        val img = s.icon?.let { icons[it] }
                        Box(Modifier.size(30.dp), contentAlignment = Alignment.Center) {
                            if (img != null) Image(img, null, Modifier.fillMaxSize())
                            else Icon(Icons.Rounded.SettingsSuggest, null, tint = Palette.TextDim)
                        }
                        Spacer(Modifier.width(10.dp))
                        Column(Modifier.weight(1f)) {
                            Text(
                                s.name, color = Palette.Text, fontSize = 12.sp,
                                maxLines = 1, overflow = TextOverflow.Ellipsis,
                            )
                            DeckSlider(
                                s.level, { client.setAppVolume(s.key, it) },
                                color = Palette.Cyan,
                                modifier = Modifier.height(28.dp),
                            )
                        }
                        MuteButton(s.muted, size = 36) { client.setAppMute(s.key, !s.muted) }
                        Text(
                            "${s.level}", color = Palette.TextDim, fontSize = 12.sp,
                            modifier = Modifier.width(30.dp),
                        )
                    }
                }
            }
        }
    }
}

@Composable
private fun MicRow(mic: MicState, inputs: List<AudioDevice>, client: DeckClient) {
    Spacer(Modifier.height(8.dp))
    Row(verticalAlignment = Alignment.CenterVertically) {
        BigToggle(
            on = !mic.muted, label = "Mikrofon",
            onIcon = Icons.Rounded.Mic, offIcon = Icons.Rounded.MicOff,
            onColor = Palette.Green,
        ) { client.setMicMute(!mic.muted) }
        Spacer(Modifier.width(10.dp))
        DeckSlider(mic.level, client::setMicVolume, Modifier.weight(1f), color = Palette.Green)
        Text(
            "${mic.level}", color = Palette.Text, fontSize = 16.sp, fontWeight = FontWeight.SemiBold,
            modifier = Modifier.width(40.dp).padding(start = 8.dp),
        )
    }
    if (inputs.size > 1) {
        DevicePicker(
            current = inputs.firstOrNull { it.id == mic.id } ?: AudioDevice(mic.id, mic.name, "mic"),
            devices = inputs,
            onPick = { client.setAudioDevice(it.id) },
            modifier = Modifier.padding(start = 160.dp, top = 2.dp),
        )
    }
}

/**
 * Tek dokunuşla aç/kapat düğmesi. Açıkken renkli çerçeveli, kapalıyken kırmızı dolgulu
 * ve "Kapalı" yazar: durumu uzaktan bile bir bakışta anlaşılır.
 */
@Composable
private fun BigToggle(
    on: Boolean,
    label: String,
    onIcon: ImageVector,
    offIcon: ImageVector,
    onColor: Color,
    onClick: () -> Unit,
) {
    val view = LocalView.current
    val bg = if (on) onColor.copy(alpha = 0.16f) else Palette.Red
    val fg = if (on) onColor else Color.White
    Row(
        verticalAlignment = Alignment.CenterVertically,
        modifier = Modifier
            .width(150.dp)
            .height(54.dp)
            .clip(RoundedCornerShape(16.dp))
            .background(bg)
            .border(1.5.dp, if (on) onColor.copy(alpha = 0.5f) else Palette.Red, RoundedCornerShape(16.dp))
            .clickable {
                view.performHapticFeedback(HapticFeedbackConstants.KEYBOARD_TAP)
                onClick()
            }
            .padding(horizontal = 12.dp),
    ) {
        Icon(if (on) onIcon else offIcon, null, tint = fg, modifier = Modifier.size(26.dp))
        Spacer(Modifier.width(8.dp))
        Column {
            Text(label, color = fg, fontSize = 14.sp, fontWeight = FontWeight.Bold, maxLines = 1)
            Text(
                if (on) "Açık" else "Kapalı",
                color = fg.copy(alpha = 0.8f), fontSize = 11.sp, fontWeight = FontWeight.SemiBold,
            )
        }
    }
}

private fun deviceIcon(kind: String): ImageVector = when (kind) {
    "headphones" -> Icons.Rounded.Headphones
    "display" -> Icons.Rounded.DesktopWindows
    "mic" -> Icons.Rounded.Mic
    else -> Icons.Rounded.Speaker
}

/** Aygıt adı rozeti; dokununca aygıt listesini açar ve seçileni varsayılan yapar. */
@Composable
private fun DevicePicker(
    current: AudioDevice,
    devices: List<AudioDevice>,
    onPick: (AudioDevice) -> Unit,
    modifier: Modifier = Modifier,
) {
    var open by remember { mutableStateOf(false) }
    val can = devices.size > 1
    Box(modifier) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            modifier = Modifier
                .clip(RoundedCornerShape(50))
                .background(Palette.Surface2)
                .clickable(enabled = can) { open = true }
                .padding(start = 8.dp, end = if (can) 4.dp else 10.dp, top = 4.dp, bottom = 4.dp),
        ) {
            Icon(deviceIcon(current.kind), null, tint = Palette.TextDim, modifier = Modifier.size(14.dp))
            Spacer(Modifier.width(6.dp))
            Text(
                current.name, color = Palette.TextDim, fontSize = 11.sp,
                maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f, fill = false),
            )
            if (can) Icon(Icons.Rounded.ExpandMore, "Aygıt değiştir", tint = Palette.TextDim, modifier = Modifier.size(18.dp))
        }
        DropdownMenu(open, { open = false }, containerColor = Palette.Surface2, modifier = Modifier.widthIn(min = 260.dp)) {
            devices.forEach { d ->
                val sel = d.id == current.id
                DropdownMenuItem(
                    text = {
                        Text(
                            d.name, color = if (sel) Palette.Accent else Palette.Text, fontSize = 14.sp,
                            maxLines = 2, overflow = TextOverflow.Ellipsis,
                        )
                    },
                    leadingIcon = { Icon(deviceIcon(d.kind), null, tint = if (sel) Palette.Accent else Palette.TextDim) },
                    trailingIcon = { if (sel) Icon(Icons.Rounded.Check, null, tint = Palette.Accent) },
                    onClick = {
                        open = false
                        if (!sel) onPick(d)
                    },
                )
            }
        }
    }
}

@Composable
private fun MuteButton(muted: Boolean, size: Int, onClick: () -> Unit) {
    IconButton(onClick = onClick, modifier = Modifier.size(size.dp)) {
        Box(
            Modifier
                .aspectRatio(1f)
                .clip(CircleShape)
                .background(if (muted) Palette.Red.copy(alpha = 0.2f) else Color.Transparent),
            contentAlignment = Alignment.Center,
        ) {
            Icon(
                if (muted) Icons.AutoMirrored.Rounded.VolumeOff else Icons.AutoMirrored.Rounded.VolumeUp,
                if (muted) "Sesi aç" else "Sessize al",
                tint = if (muted) Palette.Red else Palette.Text,
                modifier = Modifier.size((size * 0.55f).dp),
            )
        }
    }
}
