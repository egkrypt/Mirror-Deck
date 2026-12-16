package com.krypttechnologies.mirrordeck.tv.media

import com.krypttechnologies.mirrordeck.tv.core.AppSettings
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import java.io.ByteArrayOutputStream
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.nio.charset.StandardCharsets

class MediaPipelineTest {

    @Test
    fun `AirPlay dB volume curve and buffer calculation match desktop contract`() {
        assertEquals(0.0f, AirPlayAudioMath.dbToLinearGain(-144.0f), 0.0001f)
        assertEquals(1.0f, AirPlayAudioMath.dbToLinearGain(0.0f), 0.0001f)
        val halfish = AirPlayAudioMath.dbToLinearGain(-6.0f)
        assertTrue(halfish in 0.49f..0.51f)
        assertEquals(36, AirPlayAudioMath.K_ALAC_MAGIC_COOKIE.size)
        assertEquals(2, AirPlayAudioMath.K_AAC_LC_CSD.size)
        assertEquals(4, AirPlayAudioMath.K_AAC_ELD_CSD.size)
        assertTrue(AirPlayAudioMath.computeBufferBytes(44100, 2, 220) >= 38000)
    }

    @Test
    fun `AnnexBNalInspector detects config and keyframe NALs for H264 and HEVC`() {
        val h264Config = byteArrayOf(0, 0, 0, 1, 0x67, 0x64, 0x00, 0x28)
        assertEquals(true to false, AnnexBNalInspector.isConfigOrKeyFrame(VideoCodecKind.H264, h264Config))

        val h264Idr = byteArrayOf(0, 0, 0, 1, 0x65, 0x88.toByte(), 0x80.toByte(), 0x01)
        assertEquals(false to true, AnnexBNalInspector.isConfigOrKeyFrame(VideoCodecKind.H264, h264Idr))

        val hevcVps = byteArrayOf(0, 0, 0, 1, 0x40, 0x01, 0x0C, 0x01) // NAL 32
        assertEquals(true to false, AnnexBNalInspector.isConfigOrKeyFrame(VideoCodecKind.HEVC, hevcVps))

        val hevcIdr = byteArrayOf(0, 0, 0, 1, 0x26, 0x01, 0xAF.toByte(), 0x08) // NAL 19
        assertEquals(false to true, AnnexBNalInspector.isConfigOrKeyFrame(VideoCodecKind.HEVC, hevcIdr))
    }

    @Test
    fun `BoundedVideoQueue preserves keyframes and drops non-IDR delta frames on backpressure`() {
        val q = BoundedVideoQueue(capacity = 3)
        q.enqueue(EncodedVideoPacket(VideoCodecKind.H264, byteArrayOf(1), 1L, isConfig = true, isKeyFrame = false))
        q.enqueue(EncodedVideoPacket(VideoCodecKind.H264, byteArrayOf(2), 2L, isConfig = false, isKeyFrame = false))
        q.enqueue(EncodedVideoPacket(VideoCodecKind.H264, byteArrayOf(3), 3L, isConfig = false, isKeyFrame = true))
        q.enqueue(EncodedVideoPacket(VideoCodecKind.H264, byteArrayOf(4), 4L, isConfig = false, isKeyFrame = false))

        assertEquals(3, q.size())
        assertEquals(1L, q.droppedCount)
        assertEquals(1L, q.takeBlocking(10)?.ptsUs)
        assertEquals(3L, q.takeBlocking(10)?.ptsUs)
        assertEquals(4L, q.takeBlocking(10)?.ptsUs)
    }

    @Test
    fun `DisplayCapabilityMath clamps 4K60 profile and gates HEVC on hardware capability`() {
        val base = AppSettings(autoAdvertisedDisplay = true, maxWidth = 3840, maxHeight = 2160, maxFps = 60, allowH265 = true)
        val ok4k = DisplayCapabilityMath.computeAdvertisedProfile(3840, 2160, 120f, base, hevcHardwareSupported = true)
        assertEquals(3840, ok4k.width)
        assertEquals(2160, ok4k.height)
        assertEquals(60, ok4k.fps)
        assertTrue(ok4k.allowH265)

        val noHevc = DisplayCapabilityMath.computeAdvertisedProfile(3840, 2160, 60f, base, hevcHardwareSupported = false)
        assertFalse(noHevc.allowH265)
    }

    @Test
    fun `DmapMetadataParser extracts title artist and album for Audio-only AirPlay`() {
        val dmap = buildDmap(
            "minm" to "Starlight",
            "asar" to "Krypt Test Artist",
            "asal" to "Mirror Album"
        )
        val state = DmapMetadataParser.parse(dmap)
        assertTrue(state.active)
        assertEquals("Starlight", state.title)
        assertEquals("Krypt Test Artist", state.artist)
        assertEquals("Mirror Album", state.album)
    }

    private fun buildDmap(vararg tags: Pair<String, String>): ByteArray {
        val inner = ByteArrayOutputStream()
        for ((k, v) in tags) {
            val vb = v.toByteArray(StandardCharsets.UTF_8)
            inner.write(k.toByteArray(StandardCharsets.US_ASCII))
            inner.write(ByteBuffer.allocate(4).order(ByteOrder.BIG_ENDIAN).putInt(vb.size).array())
            inner.write(vb)
        }
        val innerBytes = inner.toByteArray()
        return ByteArrayOutputStream().apply {
            write("mlit".toByteArray(StandardCharsets.US_ASCII))
            write(ByteBuffer.allocate(4).order(ByteOrder.BIG_ENDIAN).putInt(innerBytes.size).array())
            write(innerBytes)
        }.toByteArray()
    }
}
