package com.pcdeck.app.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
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
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Computer
import androidx.compose.material.icons.rounded.GridView
import androidx.compose.material.icons.rounded.Refresh
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.pcdeck.app.net.ConnStatus
import com.pcdeck.app.net.DeckClient
import com.pcdeck.app.net.FoundPc

@Composable
fun ConnectScreen(client: DeckClient) {
    val status by client.status.collectAsStateWithLifecycle()
    val message by client.message.collectAsStateWithLifecycle()
    val found by client.found.collectAsStateWithLifecycle()
    val pcName by client.pcName.collectAsStateWithLifecycle()
    val busy = status == ConnStatus.Discovering || status == ConnStatus.Connecting || status == ConnStatus.Reconnecting

    Row(
        Modifier
            .fillMaxSize()
            .padding(24.dp),
        horizontalArrangement = Arrangement.spacedBy(24.dp),
    ) {
        // Sol: logo ve durum
        Column(
            Modifier
                .weight(1f)
                .fillMaxHeight(),
            verticalArrangement = Arrangement.Center,
        ) {
            Box(
                Modifier
                    .size(64.dp)
                    .clip(RoundedCornerShape(18.dp))
                    .background(Palette.Accent),
                contentAlignment = Alignment.Center,
            ) {
                Icon(Icons.Rounded.GridView, null, tint = Color.White, modifier = Modifier.size(36.dp))
            }
            Spacer(Modifier.height(16.dp))
            Text("PcDeck", fontSize = 32.sp, fontWeight = FontWeight.Bold, color = Palette.Text)
            Spacer(Modifier.height(6.dp))
            Text(
                "Bilgisayarınızdaki PcDeck uygulamasına Wi-Fi üzerinden bağlanın.",
                color = Palette.TextDim, fontSize = 14.sp,
            )
            Spacer(Modifier.height(20.dp))
            Row(verticalAlignment = Alignment.CenterVertically) {
                if (busy) {
                    CircularProgressIndicator(Modifier.size(18.dp), strokeWidth = 2.dp, color = Palette.Accent)
                    Spacer(Modifier.width(10.dp))
                }
                Text(message, color = Palette.Text, fontSize = 14.sp)
            }
            if (status == ConnStatus.Reconnecting || status == ConnStatus.Connecting) {
                TextButton(onClick = { client.discover() }) { Text("Vazgeç ve yeniden ara") }
            }
        }

        // Sağ: PIN girişi veya bilgisayar listesi
        DeckCard(
            Modifier
                .weight(1.2f)
                .fillMaxHeight()
        ) {
            Column(
                Modifier
                    .fillMaxSize()
                    .verticalScroll(rememberScrollState())
                    .padding(20.dp),
            ) {
                if (status == ConnStatus.NeedPin) {
                    PinEntry(pcName, onSubmit = client::submitPin, onBack = client::discover)
                } else {
                    PcList(found, busy, onPick = { client.connect(it) }, onRefresh = client::discover, onManual = { host ->
                        client.connect(FoundPc(host, host, 8765))
                    })
                }
            }
        }
    }
}

@Composable
private fun PinEntry(pcName: String, onSubmit: (String) -> Unit, onBack: () -> Unit) {
    var pin by remember { mutableStateOf("") }
    Text("Eşleştirme", fontSize = 20.sp, fontWeight = FontWeight.SemiBold, color = Palette.Text)
    Spacer(Modifier.height(6.dp))
    Text(
        "$pcName üzerindeki PcDeck tepsi simgesine tıklayın ve gösterilen 6 haneli PIN'i girin. " +
            "Ardından bilgisayarda açılan pencerede \"İzin ver\"e basın.",
        color = Palette.TextDim, fontSize = 14.sp,
    )
    Spacer(Modifier.height(16.dp))
    OutlinedTextField(
        value = pin,
        onValueChange = { v -> pin = v.filter(Char::isDigit).take(6) },
        label = { Text("PIN") },
        singleLine = true,
        textStyle = androidx.compose.ui.text.TextStyle(fontSize = 24.sp, letterSpacing = 6.sp, textAlign = TextAlign.Center),
        keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.NumberPassword, imeAction = ImeAction.Done),
        keyboardActions = KeyboardActions(onDone = { if (pin.length == 6) onSubmit(pin) }),
        modifier = Modifier.fillMaxWidth(),
    )
    Spacer(Modifier.height(16.dp))
    Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
        Button(
            onClick = { onSubmit(pin) },
            enabled = pin.length == 6,
            colors = ButtonDefaults.buttonColors(containerColor = Palette.Accent),
        ) { Text("Eşleştir") }
        TextButton(onClick = onBack) { Text("Geri") }
    }
}

@Composable
private fun PcList(
    found: List<FoundPc>,
    busy: Boolean,
    onPick: (FoundPc) -> Unit,
    onRefresh: () -> Unit,
    onManual: (String) -> Unit,
) {
    Row(verticalAlignment = Alignment.CenterVertically) {
        Text(
            "Bulunan bilgisayarlar",
            fontSize = 18.sp, fontWeight = FontWeight.SemiBold, color = Palette.Text,
            modifier = Modifier.weight(1f),
        )
        IconButton(onClick = onRefresh, enabled = !busy) {
            Icon(Icons.Rounded.Refresh, "Yeniden ara", tint = Palette.TextDim)
        }
    }
    Spacer(Modifier.height(8.dp))
    if (found.isEmpty()) {
        Text(
            if (busy) "Aranıyor…" else "Henüz bilgisayar bulunamadı.",
            color = Palette.TextDim, fontSize = 14.sp,
        )
    }
    found.forEach { pc ->
        Row(
            Modifier
                .fillMaxWidth()
                .padding(vertical = 4.dp)
                .clip(RoundedCornerShape(14.dp))
                .background(Palette.Surface2)
                .clickable { onPick(pc) }
                .padding(14.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Icon(Icons.Rounded.Computer, null, tint = Palette.Accent)
            Spacer(Modifier.width(12.dp))
            Column {
                Text(pc.name, color = Palette.Text, fontWeight = FontWeight.Medium)
                Text("${pc.host}:${pc.port}", color = Palette.TextDim, fontSize = 12.sp)
            }
        }
    }
    Spacer(Modifier.height(20.dp))
    Text("Ya da IP adresini elle girin", color = Palette.TextDim, fontSize = 13.sp)
    Spacer(Modifier.height(6.dp))
    var ip by remember { mutableStateOf("") }
    Row(verticalAlignment = Alignment.CenterVertically) {
        OutlinedTextField(
            value = ip,
            onValueChange = { ip = it.trim() },
            placeholder = { Text("192.168.1.20") },
            singleLine = true,
            keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Uri, imeAction = ImeAction.Go),
            keyboardActions = KeyboardActions(onGo = { if (ip.isNotBlank()) onManual(ip) }),
            modifier = Modifier.weight(1f),
        )
        Spacer(Modifier.width(10.dp))
        Button(
            onClick = { onManual(ip) },
            enabled = ip.isNotBlank(),
            colors = ButtonDefaults.buttonColors(containerColor = Palette.Accent),
        ) { Text("Bağlan") }
    }
}
