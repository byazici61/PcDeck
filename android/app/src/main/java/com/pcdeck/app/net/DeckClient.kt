package com.pcdeck.app.net

import android.content.Context
import android.graphics.BitmapFactory
import android.os.Build
import android.os.SystemClock
import android.provider.Settings
import android.util.Base64
import android.util.Log
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.Response
import okhttp3.WebSocket
import okhttp3.WebSocketListener
import org.json.JSONObject
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.net.NetworkInterface
import java.net.SocketTimeoutException
import java.util.concurrent.TimeUnit

/**
 * Bilgisayardaki PcDeck sunucusuyla WebSocket bağlantısı.
 * Keşif (UDP yayını), eşleştirme (PIN → token), otomatik yeniden bağlanma ve tüm durum akışları burada.
 */
class DeckClient(context: Context) {
    private val prefs = context.getSharedPreferences("pcdeck", Context.MODE_PRIVATE)
    private val deviceName: String = runCatching {
        Settings.Global.getString(context.contentResolver, "device_name")
    }.getOrNull()?.takeIf { it.isNotBlank() } ?: Build.MODEL

    private val http = OkHttpClient.Builder()
        .connectTimeout(4, TimeUnit.SECONDS)
        .readTimeout(0, TimeUnit.MILLISECONDS)
        .pingInterval(5, TimeUnit.SECONDS)
        .build()
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)

    @Volatile private var ws: WebSocket? = null
    @Volatile private var generation = 0
    @Volatile private var target: FoundPc? = null
    @Volatile private var pendingPin: String? = null
    @Volatile private var userStopped = false
    private var failures = 0
    private var reconnectJob: Job? = null
    private var discoverJob: Job? = null

    val status = MutableStateFlow(ConnStatus.Idle)
    val message = MutableStateFlow("")
    val found = MutableStateFlow<List<FoundPc>>(emptyList())
    val pcName = MutableStateFlow(prefs.getString(KEY_NAME, "") ?: "")
    val shortcuts = MutableStateFlow<List<Shortcut>>(emptyList())
    val apps = MutableStateFlow<List<AppEntry>?>(null)
    val media = MutableStateFlow(MediaState())
    val art = MutableStateFlow<ImageBitmap?>(null)
    val audio = MutableStateFlow(AudioState())
    val perf = MutableStateFlow<PerfSample?>(null)
    val history = MutableStateFlow(PerfHistory())
    val icons = MutableStateFlow<Map<String, ImageBitmap>>(emptyMap())
    val toasts = MutableSharedFlow<String>(extraBufferCapacity = 8)

    // ------------------------------------------------------------------ yaşam döngüsü

    fun start() {
        val host = prefs.getString(KEY_HOST, null)
        val name = prefs.getString(KEY_NAME, null)
        if (host != null && name != null && tokenFor(name) != null) {
            connect(FoundPc(name, host, prefs.getInt(KEY_PORT, 8765)))
        } else {
            discover()
        }
    }

    /** Uygulama ön plana geldiğinde: bağlantı kopmuşsa hemen tekrar dene. */
    fun ensureConnected() {
        if (status.value == ConnStatus.Reconnecting) {
            reconnectJob?.cancel()
            openSocket()
        }
    }

    fun close() {
        userStopped = true
        ws?.cancel()
        scope.cancel()
    }

    /** Kayıtlı bilgisayarı unut ve yeniden ara. */
    fun forget() {
        pcName.value.takeIf { it.isNotEmpty() }?.let { prefs.edit().remove(KEY_TOKEN_PREFIX + it).apply() }
        prefs.edit().remove(KEY_HOST).remove(KEY_NAME).remove(KEY_PORT).apply()
        pcName.value = ""
        disconnect()
        discover()
    }

    private fun disconnect() {
        userStopped = true
        reconnectJob?.cancel()
        generation++
        ws?.cancel()
        ws = null
        target = null
    }

    // ------------------------------------------------------------------ keşif

    fun discover() {
        disconnect()
        status.value = ConnStatus.Discovering
        message.value = "Ağdaki bilgisayarlar aranıyor…"
        discoverJob?.cancel()
        discoverJob = scope.launch {
            val list = discoverOnce(2500)
            found.value = list
            if (status.value == ConnStatus.Discovering) {
                status.value = ConnStatus.Idle
                message.value = if (list.isEmpty())
                    "Bilgisayar bulunamadı. PcDeck bilgisayarda açık mı, ikisi aynı ağda mı?"
                else "Bağlanmak istediğiniz bilgisayarı seçin."
                // Daha önce eşleşmiş tek bilgisayar bulunduysa otomatik bağlan.
                list.firstOrNull { tokenFor(it.name) != null }?.let { connect(it) }
            }
        }
    }

    private suspend fun discoverOnce(timeoutMs: Long): List<FoundPc> = withContext(Dispatchers.IO) {
        val result = LinkedHashMap<String, FoundPc>()
        runCatching {
            DatagramSocket().use { sock ->
                sock.broadcast = true
                sock.soTimeout = 300
                val data = "PCDECK_DISCOVER".toByteArray()
                val targets = buildList {
                    add(InetAddress.getByName("255.255.255.255"))
                    runCatching {
                        NetworkInterface.getNetworkInterfaces().toList()
                            .filter { it.isUp && !it.isLoopback }
                            .flatMap { it.interfaceAddresses }
                            .mapNotNull { it.broadcast }
                            .forEach { add(it) }
                    }
                }.distinct()
                repeat(2) {
                    targets.forEach { addr ->
                        runCatching { sock.send(DatagramPacket(data, data.size, addr, DISCOVERY_PORT)) }
                    }
                }
                val end = SystemClock.elapsedRealtime() + timeoutMs
                val buf = ByteArray(2048)
                while (SystemClock.elapsedRealtime() < end) {
                    try {
                        val p = DatagramPacket(buf, buf.size)
                        sock.receive(p)
                        val o = JSONObject(String(p.data, 0, p.length))
                        if (o.optString("t") == "pcdeck") {
                            val host = p.address.hostAddress ?: continue
                            val pc = FoundPc(o.optString("name", host), host, o.optInt("port", 8765))
                            result[pc.name] = pc
                        }
                    } catch (_: SocketTimeoutException) {
                    }
                }
            }
        }.onFailure { Log.w(TAG, "discover", it) }
        result.values.toList()
    }

    // ------------------------------------------------------------------ bağlantı

    fun connect(pc: FoundPc, pin: String? = null) {
        discoverJob?.cancel()
        reconnectJob?.cancel()
        target = pc
        pendingPin = pin
        userStopped = false
        failures = 0
        openSocket()
    }

    fun submitPin(pin: String) {
        val socket = ws
        if (socket != null && status.value == ConnStatus.NeedPin) {
            pendingPin = pin
            message.value = "Kontrol ediliyor…"
            socket.send(hello(pin))
        } else {
            target?.let { connect(it, pin) }
        }
    }

    private fun openSocket() {
        val pc = target ?: return
        val gen = ++generation
        ws?.cancel()
        if (status.value != ConnStatus.Reconnecting) status.value = ConnStatus.Connecting
        message.value = "${pc.name} (${pc.host}) bağlanılıyor…"
        val req = Request.Builder().url("ws://${pc.host}:${pc.port}/ws").build()
        ws = http.newWebSocket(req, object : WebSocketListener() {
            override fun onOpen(webSocket: WebSocket, response: Response) {
                if (gen != generation) return
                webSocket.send(hello(pendingPin))
            }

            override fun onMessage(webSocket: WebSocket, text: String) {
                if (gen != generation) return
                runCatching { handle(JSONObject(text)) }.onFailure { Log.w(TAG, "mesaj", it) }
            }

            override fun onClosing(webSocket: WebSocket, code: Int, reason: String) {
                webSocket.close(1000, null)
            }

            override fun onClosed(webSocket: WebSocket, code: Int, reason: String) {
                if (gen == generation) onDisconnected()
            }

            override fun onFailure(webSocket: WebSocket, t: Throwable, response: Response?) {
                if (gen == generation) onDisconnected()
            }
        })
    }

    private fun hello(pin: String?): String = JSONObject().apply {
        put("t", "hello")
        put("device", deviceName)
        target?.let { pc -> tokenFor(pc.name)?.let { put("token", it) } }
        if (!pin.isNullOrBlank()) put("pin", pin)
    }.toString()

    private fun onDisconnected() {
        ws = null
        if (userStopped) return
        if (status.value == ConnStatus.NeedPin) {
            message.value = "Bağlantı kesildi."
        }
        failures++
        status.value = ConnStatus.Reconnecting
        message.value = "Bağlantı yok, yeniden deneniyor…"
        reconnectJob?.cancel()
        reconnectJob = scope.launch {
            delay(minOf(1000L * failures, 5000L))
            // IP değişmiş olabilir: birkaç başarısız denemeden sonra isimle yeniden ara.
            if (failures % 3 == 0) {
                val name = target?.name
                discoverOnce(1500).firstOrNull { it.name == name }?.let { target = it }
            }
            if (!userStopped) openSocket()
        }
    }

    // ------------------------------------------------------------------ gelen mesajlar

    private fun handle(o: JSONObject) {
        when (o.optString("t")) {
            "auth_ok" -> {
                val pc = target ?: return
                val name = o.str("pcName").ifEmpty { pc.name }
                prefs.edit()
                    .putString(KEY_TOKEN_PREFIX + name, o.str("token"))
                    .putString(KEY_HOST, pc.host)
                    .putString(KEY_NAME, name)
                    .putInt(KEY_PORT, pc.port)
                    .apply()
                target = pc.copy(name = name)
                pcName.value = name
                pendingPin = null
                failures = 0
                status.value = ConnStatus.Connected
                message.value = ""
            }
            "auth_pending" -> {
                val reason = o.str("reason").ifEmpty { "Bilgisayardaki onay bekleniyor…" }
                message.value = reason
                toasts.tryEmit(reason)
            }
            "auth_required", "auth_fail" -> {
                pcName.value = target?.name ?: ""
                status.value = ConnStatus.NeedPin
                val reason = o.str("reason")
                message.value = reason.ifEmpty { "Bilgisayardaki PcDeck simgesinde görünen PIN'i girin." }
                if (o.optString("t") == "auth_fail") toasts.tryEmit(reason.ifEmpty { "PIN hatalı" })
            }
            "shortcuts" -> {
                val arr = o.getJSONArray("items")
                shortcuts.value = (0 until arr.length()).map { i ->
                    val s = arr.getJSONObject(i)
                    Shortcut(s.str("id"), s.str("name"), s.str("kind"), s.str("target"), s.strOrNull("icon"))
                }
            }
            "apps" -> {
                val arr = o.getJSONArray("items")
                apps.value = (0 until arr.length()).map { i ->
                    val s = arr.getJSONObject(i)
                    AppEntry(s.str("name"), s.str("target"), s.strOrNull("icon"))
                }
            }
            "media_state" -> media.value = MediaState(
                hasSession = o.optBoolean("hasSession"),
                title = o.str("title"),
                artist = o.str("artist"),
                album = o.str("album"),
                app = o.str("app"),
                playing = o.optBoolean("playing"),
                position = o.optDouble("position", 0.0),
                duration = o.optDouble("duration", 0.0),
                canNext = o.optBoolean("canNext"),
                canPrev = o.optBoolean("canPrev"),
                canSeek = o.optBoolean("canSeek"),
                shuffle = if (o.isNull("shuffle")) null else o.optBoolean("shuffle"),
                repeat = o.strOrNull("repeat"),
                sourceId = o.strOrNull("sourceId"),
                sources = o.optJSONArray("sources")?.let { a ->
                    (0 until a.length()).map { i -> a.getJSONObject(i).let { MediaSource(it.str("id"), it.str("app")) } }
                } ?: emptyList(),
                receivedAt = SystemClock.elapsedRealtime(),
            )
            "media_art" -> art.value = o.strOrNull("data")?.let(::decodeImage)
            "audio_state" -> {
                val arr = o.getJSONArray("sessions")
                audio.value = AudioState(
                    master = o.optInt("master"),
                    muted = o.optBoolean("muted"),
                    device = o.str("device"),
                    sessions = (0 until arr.length()).map { i ->
                        val s = arr.getJSONObject(i)
                        AudioSession(s.str("key"), s.str("name"), s.optInt("level"), s.optBoolean("muted"), s.strOrNull("icon"))
                    },
                    deviceId = o.str("deviceId"),
                    outputs = devices(o.optJSONArray("outputs")),
                    mic = o.optJSONObject("mic")?.let {
                        MicState(it.str("id"), it.str("name"), it.optInt("level"), it.optBoolean("muted"))
                    },
                    inputs = devices(o.optJSONArray("inputs")),
                )
            }
            "perf" -> {
                val p = PerfSample(
                    cpu = o.f("cpu"), cpuTemp = o.f("cpuTemp"),
                    ram = o.f("ram"), ramUsed = o.f("ramUsed"), ramTotal = o.f("ramTotal"),
                    gpu = o.f("gpu"), gpuTemp = o.f("gpuTemp"),
                    vramUsed = o.f("vramUsed"), vramTotal = o.f("vramTotal"),
                    netDown = o.f("netDown") ?: 0f, netUp = o.f("netUp") ?: 0f,
                    disk = o.f("disk"),
                    cpuTempHint = o.strOrNull("cpuTempHint"),
                    fps = o.f("fps"),
                    fpsApp = o.strOrNull("fpsApp"),
                    fpsHint = o.strOrNull("fpsHint"),
                    monitorHz = if (o.isNull("monitorHz")) null else o.optInt("monitorHz"),
                )
                perf.value = p
                history.update { it.add(p) }
            }
            "icon" -> {
                val key = o.str("key")
                val bmp = o.strOrNull("data")?.let(::decodeImage) ?: return
                icons.update { it + (key to bmp) }
            }
            "toast" -> toasts.tryEmit(o.str("text"))
        }
    }

    // ------------------------------------------------------------------ komutlar

    private fun send(t: String, build: JSONObject.() -> Unit = {}) {
        val json = JSONObject().apply { put("t", t); build() }
        ws?.send(json.toString())
    }

    private fun devices(a: org.json.JSONArray?): List<AudioDevice> =
        if (a == null) emptyList()
        else (0 until a.length()).map { i -> a.getJSONObject(i).let { AudioDevice(it.str("id"), it.str("name"), it.str("kind")) } }

    fun media(action: String) = send("media") { put("action", action) }
    fun seek(seconds: Double) = send("media") { put("action", "seek"); put("value", seconds) }
    fun selectMediaSource(id: String) = send("media_source") { put("id", id) }
    fun setMicVolume(level: Int) = send("mic_volume") { put("level", level) }
    fun setMicMute(value: Boolean) = send("mic_mute") { put("value", value) }
    fun setAudioDevice(id: String) = send("audio_device") { put("id", id) }
    fun setVolume(level: Int) = send("volume") { put("level", level) }
    fun setMute(value: Boolean) = send("mute") { put("value", value) }
    fun setAppVolume(key: String, level: Int) = send("app_volume") { put("key", key); put("level", level) }
    fun setAppMute(key: String, value: Boolean) = send("app_mute") { put("key", key); put("value", value) }
    fun run(id: String) = send("run") { put("id", id) }
    fun requestApps() {
        apps.value = null
        send("apps")
    }

    fun addShortcut(name: String, kind: String, target: String) = send("shortcut_add") {
        put("item", JSONObject().apply {
            put("name", name)
            put("kind", kind)
            put("target", target)
        })
    }

    fun removeShortcut(id: String) = send("shortcut_remove") { put("id", id) }
    fun moveShortcut(id: String, delta: Int) = send("shortcut_move") { put("id", id); put("delta", delta) }
    fun reorderShortcuts(ids: List<String>) = send("shortcut_order") { put("ids", org.json.JSONArray(ids)) }

    // ------------------------------------------------------------------ yardımcılar

    private fun tokenFor(name: String): String? = prefs.getString(KEY_TOKEN_PREFIX + name, null)

    private fun decodeImage(b64: String): ImageBitmap? = runCatching {
        val bytes = Base64.decode(b64, Base64.DEFAULT)
        BitmapFactory.decodeByteArray(bytes, 0, bytes.size)?.asImageBitmap()
    }.getOrNull()

    private fun JSONObject.str(name: String): String = if (isNull(name)) "" else optString(name, "")
    private fun JSONObject.strOrNull(name: String): String? = if (isNull(name)) null else optString(name).ifEmpty { null }
    private fun JSONObject.f(name: String): Float? = if (isNull(name)) null else optDouble(name).takeIf { !it.isNaN() }?.toFloat()

    companion object {
        private const val TAG = "PcDeck"
        private const val DISCOVERY_PORT = 8766
        private const val KEY_HOST = "host"
        private const val KEY_PORT = "port"
        private const val KEY_NAME = "name"
        private const val KEY_TOKEN_PREFIX = "token_"
    }
}
