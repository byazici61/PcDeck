package com.pcdeck.app.net

enum class ConnStatus { Idle, Discovering, Connecting, NeedPin, Connected, Reconnecting }

data class FoundPc(val name: String, val host: String, val port: Int)

data class Shortcut(
    val id: String,
    val name: String,
    val kind: String, // app | url | keys
    val target: String,
    val icon: String?,
)

data class AppEntry(val name: String, val target: String, val icon: String?)

data class MediaState(
    val hasSession: Boolean = false,
    val title: String = "",
    val artist: String = "",
    val album: String = "",
    val app: String = "",
    val playing: Boolean = false,
    val position: Double = 0.0,
    val duration: Double = 0.0,
    val canNext: Boolean = false,
    val canPrev: Boolean = false,
    val canSeek: Boolean = false,
    /** null: uygulama desteklemiyor */
    val shuffle: Boolean? = null,
    /** none | track | list; null: desteklenmiyor */
    val repeat: String? = null,
    val sourceId: String? = null,
    val sources: List<MediaSource> = emptyList(),
    val receivedAt: Long = 0L,
)

data class MediaSource(val id: String, val app: String)

/** kind: speakers | headphones | display | mic | other */
data class AudioDevice(val id: String, val name: String, val kind: String)

data class MicState(val id: String, val name: String, val level: Int, val muted: Boolean)

data class AudioSession(
    val key: String,
    val name: String,
    val level: Int,
    val muted: Boolean,
    val icon: String?,
)

data class AudioState(
    val master: Int = 0,
    val muted: Boolean = false,
    val device: String = "",
    val sessions: List<AudioSession> = emptyList(),
    val deviceId: String = "",
    val outputs: List<AudioDevice> = emptyList(),
    val mic: MicState? = null,
    val inputs: List<AudioDevice> = emptyList(),
)

data class PerfSample(
    val cpu: Float?,
    val cpuTemp: Float?,
    val ram: Float?,
    val ramUsed: Float?,
    val ramTotal: Float?,
    val gpu: Float?,
    val gpuTemp: Float?,
    val vramUsed: Float?,
    val vramTotal: Float?,
    val netDown: Float,
    val netUp: Float,
    val disk: Float?,
    val cpuTempHint: String?,
    val fps: Float?,
    val fpsApp: String?,
    val fpsHint: String?,
    val monitorHz: Int?,
)

data class PerfHistory(
    val cpu: List<Float> = emptyList(),
    val gpu: List<Float> = emptyList(),
    val ram: List<Float> = emptyList(),
    val disk: List<Float> = emptyList(),
    val down: List<Float> = emptyList(),
    val up: List<Float> = emptyList(),
    val fps: List<Float> = emptyList(),
) {
    fun add(p: PerfSample): PerfHistory {
        fun List<Float>.push(v: Float?) = (this + (v ?: 0f)).takeLast(SIZE)
        return PerfHistory(
            cpu.push(p.cpu), gpu.push(p.gpu), ram.push(p.ram), disk.push(p.disk),
            down.push(p.netDown), up.push(p.netUp), fps.push(p.fps),
        )
    }

    companion object {
        const val SIZE = 60
    }
}
