package com.krypttechnologies.mirrordeck.tv.scrcpy

import com.krypttechnologies.mirrordeck.tv.core.KeyMappingProfile
import com.krypttechnologies.mirrordeck.tv.media.VideoCodecKind
import java.io.DataInputStream
import java.io.IOException
import java.io.InputStream
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.nio.charset.StandardCharsets
import kotlin.math.roundToInt

sealed class ScrcpyCodecHeader {
    data class Video(val codec: VideoCodecKind) : ScrcpyCodecHeader()
    data class Audio(val codec: ScrcpyAudioCodec) : ScrcpyCodecHeader()
    data object Disabled : ScrcpyCodecHeader()
    data object ConfigError : ScrcpyCodecHeader()
}

sealed class ScrcpyFramePacket {
    data class SessionMeta(val width: Int, val height: Int, val isClientResize: Boolean) : ScrcpyFramePacket()
    data class Media(
        val ptsUs: Long,
        val isConfig: Boolean,
        val isKeyFrame: Boolean,
        val payload: ByteArray
    ) : ScrcpyFramePacket()
}

sealed class ScrcpyDeviceMessage {
    data class Clipboard(val text: String) : ScrcpyDeviceMessage()
    data class AckClipboard(val sequence: Long) : ScrcpyDeviceMessage()
}

object ScrcpyProtocol {
    const val PACKET_FLAG_SESSION: Long = 1L shl 63
    const val PACKET_FLAG_CONFIG: Long = 1L shl 62
    const val PACKET_FLAG_KEY_FRAME: Long = 1L shl 61
    private const val PTS_MASK: Long = (1L shl 61) - 1L

    const val CODEC_H264 = 0x68_32_36_34
    const val CODEC_H265 = 0x68_32_36_35
    const val CODEC_AV1 = 0x00_61_76_31
    const val CODEC_OPUS = 0x6f_70_75_73
    const val CODEC_AAC = 0x00_61_61_63
    const val CODEC_RAW = 0x00_72_61_77

    const val TYPE_INJECT_KEYCODE = 0
    const val TYPE_INJECT_TEXT = 1
    const val TYPE_INJECT_TOUCH_EVENT = 2
    const val TYPE_INJECT_SCROLL_EVENT = 3
    const val TYPE_BACK_OR_SCREEN_ON = 4
    const val TYPE_GET_CLIPBOARD = 8
    const val TYPE_SET_CLIPBOARD = 9
    const val TYPE_SET_DISPLAY_POWER = 10
    const val TYPE_ROTATE_DEVICE = 11
    const val TYPE_START_APP = 16

    const val ACTION_DOWN = 0
    const val ACTION_UP = 1
    const val ACTION_MOVE = 2

    private const val MAX_PACKET_BYTES = 32 * 1024 * 1024

    fun readDummyAndDeviceName(input: InputStream): String {
        val dis = input as? DataInputStream ?: DataInputStream(input)
        val dummy = dis.readUnsignedByte()
        if (dummy != 0) {
            throw IOException("Unexpected scrcpy dummy byte: $dummy")
        }
        val nameBuf = ByteArray(64)
        dis.readFully(nameBuf)
        val end = nameBuf.indexOf(0.toByte()).let { if (it < 0) nameBuf.size else it }
        return String(nameBuf, 0, end, StandardCharsets.UTF_8).trim()
    }

    fun readVideoCodecHeader(input: InputStream): ScrcpyCodecHeader {
        val dis = input as? DataInputStream ?: DataInputStream(input)
        return when (val id = dis.readInt()) {
            0 -> ScrcpyCodecHeader.Disabled
            1 -> ScrcpyCodecHeader.ConfigError
            CODEC_H264 -> ScrcpyCodecHeader.Video(VideoCodecKind.H264)
            CODEC_H265 -> ScrcpyCodecHeader.Video(VideoCodecKind.HEVC)
            CODEC_AV1 -> ScrcpyCodecHeader.Video(VideoCodecKind.AV1)
            else -> throw IOException("Unsupported scrcpy video codec id: 0x${id.toString(16)}")
        }
    }

    fun readAudioCodecHeader(input: InputStream): ScrcpyCodecHeader {
        val dis = input as? DataInputStream ?: DataInputStream(input)
        return when (val id = dis.readInt()) {
            0 -> ScrcpyCodecHeader.Disabled
            1 -> ScrcpyCodecHeader.ConfigError
            CODEC_OPUS -> ScrcpyCodecHeader.Audio(ScrcpyAudioCodec.OPUS)
            CODEC_AAC -> ScrcpyCodecHeader.Audio(ScrcpyAudioCodec.AAC)
            CODEC_RAW -> ScrcpyCodecHeader.Audio(ScrcpyAudioCodec.RAW)
            else -> throw IOException("Unsupported scrcpy audio codec id: 0x${id.toString(16)}")
        }
    }

    fun readNextFrame(input: InputStream): ScrcpyFramePacket {
        val dis = input as? DataInputStream ?: DataInputStream(input)
        val hdr = ByteArray(12)
        dis.readFully(hdr)
        val bb = ByteBuffer.wrap(hdr).order(ByteOrder.BIG_ENDIAN)
        val ptsAndFlags = bb.long
        val sizeOrHeight = bb.int

        if ((ptsAndFlags and PACKET_FLAG_SESSION) != 0L) {
            val flags = (ptsAndFlags ushr 32).toInt()
            val width = (ptsAndFlags and 0xFFFFFFFFL).toInt()
            val height = sizeOrHeight
            return ScrcpyFramePacket.SessionMeta(
                width = width,
                height = height,
                isClientResize = (flags and 1) != 0
            )
        }

        if (sizeOrHeight < 0 || sizeOrHeight > MAX_PACKET_BYTES) {
            throw IOException("Invalid scrcpy packet payload length: $sizeOrHeight")
        }
        val payload = ByteArray(sizeOrHeight)
        if (sizeOrHeight > 0) {
            dis.readFully(payload)
        }
        val isConfig = (ptsAndFlags and PACKET_FLAG_CONFIG) != 0L
        val isKey = !isConfig && (ptsAndFlags and PACKET_FLAG_KEY_FRAME) != 0L
        val ptsUs = if (isConfig) 0L else (ptsAndFlags and PTS_MASK)
        return ScrcpyFramePacket.Media(
            ptsUs = ptsUs,
            isConfig = isConfig,
            isKeyFrame = isKey,
            payload = payload
        )
    }

    fun readDeviceMessage(input: InputStream): ScrcpyDeviceMessage {
        val dis = input as? DataInputStream ?: DataInputStream(input)
        return when (val type = dis.readUnsignedByte()) {
            0 -> {
                val len = dis.readInt()
                if (len < 0 || len > 256 * 1024) throw IOException("Invalid clipboard length: $len")
                val bytes = ByteArray(len)
                dis.readFully(bytes)
                ScrcpyDeviceMessage.Clipboard(String(bytes, StandardCharsets.UTF_8))
            }
            1 -> ScrcpyDeviceMessage.AckClipboard(dis.readLong())
            else -> throw IOException("Unknown scrcpy device message type: $type")
        }
    }

    fun buildInjectKeycode(action: Int, keyCode: Int, repeat: Int = 0, metaState: Int = 0): ByteArray =
        ByteBuffer.allocate(14).order(ByteOrder.BIG_ENDIAN).apply {
            put(TYPE_INJECT_KEYCODE.toByte())
            put(action.toByte())
            putInt(keyCode)
            putInt(repeat)
            putInt(metaState)
        }.array()

    fun buildInjectText(text: String): ByteArray {
        val utf8 = text.toByteArray(StandardCharsets.UTF_8)
        val clipped = if (utf8.size > 300) utf8.copyOf(300) else utf8
        return ByteBuffer.allocate(5 + clipped.size).order(ByteOrder.BIG_ENDIAN).apply {
            put(TYPE_INJECT_TEXT.toByte())
            putInt(clipped.size)
            put(clipped)
        }.array()
    }

    fun buildInjectTouch(
        action: Int,
        pointerId: Long,
        x: Int,
        y: Int,
        screenWidth: Int,
        screenHeight: Int,
        pressure: Float = if (action == ACTION_UP) 0f else 1f,
        actionButton: Int = 0,
        buttons: Int = 0
    ): ByteArray {
        val u16Pressure = (pressure.coerceIn(0f, 1f) * 65535f).roundToInt().toShort()
        return ByteBuffer.allocate(32).order(ByteOrder.BIG_ENDIAN).apply {
            put(TYPE_INJECT_TOUCH_EVENT.toByte())
            put(action.toByte())
            putLong(pointerId)
            putInt(x)
            putInt(y)
            putShort(screenWidth.coerceIn(1, 65535).toShort())
            putShort(screenHeight.coerceIn(1, 65535).toShort())
            putShort(u16Pressure)
            putInt(actionButton)
            putInt(buttons)
        }.array()
    }

    fun buildInjectScroll(
        x: Int,
        y: Int,
        screenWidth: Int,
        screenHeight: Int,
        hScroll: Float,
        vScroll: Float,
        buttons: Int = 0
    ): ByteArray {
        val i16H = ((hScroll.coerceIn(-16f, 16f) / 16f) * 32767f).roundToInt().toShort()
        val i16V = ((vScroll.coerceIn(-16f, 16f) / 16f) * 32767f).roundToInt().toShort()
        return ByteBuffer.allocate(21).order(ByteOrder.BIG_ENDIAN).apply {
            put(TYPE_INJECT_SCROLL_EVENT.toByte())
            putInt(x)
            putInt(y)
            putShort(screenWidth.coerceIn(1, 65535).toShort())
            putShort(screenHeight.coerceIn(1, 65535).toShort())
            putShort(i16H)
            putShort(i16V)
            putInt(buttons)
        }.array()
    }

    fun buildBackOrScreenOn(action: Int): ByteArray =
        byteArrayOf(TYPE_BACK_OR_SCREEN_ON.toByte(), action.toByte())

    fun buildGetClipboard(copyKey: Int = 0): ByteArray =
        byteArrayOf(TYPE_GET_CLIPBOARD.toByte(), copyKey.toByte())

    fun buildSetClipboard(sequence: Long, text: String, paste: Boolean = false): ByteArray {
        val utf8 = text.toByteArray(StandardCharsets.UTF_8)
        return ByteBuffer.allocate(14 + utf8.size).order(ByteOrder.BIG_ENDIAN).apply {
            put(TYPE_SET_CLIPBOARD.toByte())
            putLong(sequence)
            put(if (paste) 1.toByte() else 0.toByte())
            putInt(utf8.size)
            put(utf8)
        }.array()
    }

    fun buildSetDisplayPower(on: Boolean): ByteArray =
        byteArrayOf(TYPE_SET_DISPLAY_POWER.toByte(), if (on) 1.toByte() else 0.toByte())

    fun buildRotateDevice(): ByteArray = byteArrayOf(TYPE_ROTATE_DEVICE.toByte())

    fun buildStartApp(appQuery: String): ByteArray {
        val utf8 = appQuery.trim().toByteArray(StandardCharsets.UTF_8)
        require(utf8.size <= 255) { "App query exceeds 255 UTF-8 bytes" }
        return ByteBuffer.allocate(2 + utf8.size).order(ByteOrder.BIG_ENDIAN).apply {
            put(TYPE_START_APP.toByte())
            put(utf8.size.toByte())
            put(utf8)
        }.array()
    }
}

object KeyMapTranslator {
    fun translateKeyPress(
        profile: KeyMappingProfile?,
        keyName: String,
        action: Int,
        screenWidth: Int,
        screenHeight: Int,
        enabled: Boolean
    ): List<ByteArray> {
        if (!enabled || profile == null || screenWidth <= 0 || screenHeight <= 0) return emptyList()
        val binding = profile.bindings.firstOrNull { it.key.equals(keyName, ignoreCase = true) }
            ?: return emptyList()
        val x = (binding.x.coerceIn(0.0, 1.0) * screenWidth).roundToInt()
        val y = (binding.y.coerceIn(0.0, 1.0) * screenHeight).roundToInt()
        val pointerId = binding.key.hashCode().toLong() and 0x7FFFFFFFL
        return listOf(
            ScrcpyProtocol.buildInjectTouch(action, pointerId, x, y, screenWidth, screenHeight)
        )
    }
}
