package com.krypttechnologies.mirrordeck.tv

import com.krypttechnologies.mirrordeck.tv.core.KeyMapBinding
import com.krypttechnologies.mirrordeck.tv.core.KeyMappingProfile
import com.krypttechnologies.mirrordeck.tv.core.VrProfileCatalog
import com.krypttechnologies.mirrordeck.tv.media.VideoCodecKind
import com.krypttechnologies.mirrordeck.tv.scrcpy.AndroidAudioMode
import com.krypttechnologies.mirrordeck.tv.scrcpy.KeyMapTranslator
import com.krypttechnologies.mirrordeck.tv.scrcpy.ScrcpyAudioCodec
import com.krypttechnologies.mirrordeck.tv.scrcpy.ScrcpyCodecHeader
import com.krypttechnologies.mirrordeck.tv.scrcpy.ScrcpyDeviceMessage
import com.krypttechnologies.mirrordeck.tv.scrcpy.ScrcpyFramePacket
import com.krypttechnologies.mirrordeck.tv.scrcpy.ScrcpyLaunchConfig
import com.krypttechnologies.mirrordeck.tv.scrcpy.ScrcpyOpusConfigParser
import com.krypttechnologies.mirrordeck.tv.scrcpy.ScrcpyProtocol
import com.krypttechnologies.mirrordeck.tv.scrcpy.ScrcpyValidators
import com.krypttechnologies.mirrordeck.tv.scrcpy.ScrcpyVideoCodec
import com.krypttechnologies.mirrordeck.tv.scrcpy.VrEyeMode
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNotNull
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertThrows
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.File
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.nio.charset.StandardCharsets

class ScrcpyProtocolAndConfigTest {

    @Test
    fun `staged scrcpy-server 5_1 binary matches pinned SHA-256`() {
        val candidates = listOf(
            File("build/generated/mirrordeckAssets/scrcpy-server"),
            File("../../../.deps/android-native/assets/scrcpy-server"),
            File("../../.deps/android-native/assets/scrcpy-server")
        )
        val staged = candidates.firstOrNull { it.isFile }
            ?: error("Could not locate staged scrcpy-server from ${File(".").absolutePath}")
        staged.inputStream().use { inp ->
            assertTrue(ScrcpyValidators.verifyAssetSha256(inp))
        }
        assertFalse(ScrcpyValidators.verifyAssetSha256(byteArrayOf(1, 2, 3)))
    }

    @Test
    fun `ScrcpyLaunchConfig builds accurate args for VR Deck Camera VirtualDisplay and Control`() {
        val dir = listOf(
            File("../../MirrorDeck.Core/Profiles"),
            File("../MirrorDeck.Core/Profiles"),
            File("src/MirrorDeck.Core/Profiles")
        ).firstOrNull { it.isDirectory }
            ?: error("Could not locate MirrorDeck.Core/Profiles from ${File(".").absolutePath}")
        val profiles = VrProfileCatalog.loadFromDirectory(dir)
        assertEquals(11, profiles.size)
        val quest3 = VrProfileCatalog.detect(profiles, "Quest 3")!!

        val calibratedQuest3 = quest3.copy(left = "2064:2208:0:0", right = "2064:2208:2064:0")

        // VR mode forces control=false and applies eye crop
        val vrLeft = ScrcpyLaunchConfig(
            deviceId = "quest3",
            displayName = "Quest 3",
            headset = true,
            vrProfile = calibratedQuest3,
            vrEyeMode = VrEyeMode.LEFT,
            control = true, // must still be forced false in VR mode
            audioMode = AndroidAudioMode.PHONE_AND_TV
        )
        assertFalse(vrLeft.effectiveControlEnabled())
        val vrArgs = vrLeft.buildServerArgs("1a2b3c4d")
        assertTrue("control=false" in vrArgs)
        assertTrue("crop=${calibratedQuest3.left}" in vrArgs)
        assertTrue("audio_dup=true" in vrArgs)

        val vrRight = vrLeft.copy(vrEyeMode = VrEyeMode.RIGHT)
        assertEquals("2064:2208:2064:0", vrRight.effectiveCrop())

        val vrBoth = vrLeft.copy(vrEyeMode = VrEyeMode.BOTH)
        assertNull(vrBoth.effectiveCrop())

        val vrManualCrop = vrBoth.copy(vrProfile = quest3, cropOverride = "1832:1920:0:0")
        assertEquals("1832:1920:0:0", vrManualCrop.effectiveCrop())

        // Phone + Control + Virtual Display + Launch App + Microphone
        val phone = ScrcpyLaunchConfig(
            deviceId = "pixel",
            displayName = "Pixel 8",
            maxSize = 2560,
            maxFps = 60,
            videoMbps = 24,
            videoCodec = ScrcpyVideoCodec.H265,
            audioMode = AndroidAudioMode.MICROPHONE,
            control = true,
            stayAwake = true,
            newDisplay = "1280x720/240",
            startApp = "+com.example.app"
        )
        val pArgs = phone.buildServerArgs("00ff1122")
        assertTrue("control=true" in pArgs)
        assertTrue("video_codec=h265" in pArgs)
        assertTrue("audio_source=mic" in pArgs)
        assertTrue("stay_awake=true" in pArgs)
        assertTrue("new_display=1280x720/240" in pArgs)
        assertTrue("start_app=+com.example.app" in pArgs)

        // Camera Mode + validators
        val cam = ScrcpyLaunchConfig(
            deviceId = "pixel",
            displayName = "Pixel Camera",
            cameraMode = true,
            cameraFacing = "back",
            cameraSize = "1920x1080",
            cameraFps = 60,
            control = true // forced false in camera mode
        )
        val cArgs = cam.buildServerArgs("deadbeef")
        assertTrue("video_source=camera" in cArgs)
        assertTrue("camera_facing=back" in cArgs)
        assertTrue("camera_size=1920x1080" in cArgs)
        assertTrue("camera_fps=60" in cArgs)
        assertTrue("control=false" in cArgs)

        val parsedCams = ScrcpyValidators.parseCameras(
            "--camera-id=0 (back, 4032x3024, fps=[30, 60])\n--camera-id=1 (front, 1920x1080)"
        )
        assertEquals(2, parsedCams.size)
        assertEquals("back", parsedCams[0].facing)

        assertThrows(IllegalArgumentException::class.java) {
            phone.copy(newDisplay = "99999x99999").buildServerArgs("00000001")
        }
        assertThrows(IllegalArgumentException::class.java) {
            phone.copy(startApp = "bad app;rm -rf").buildServerArgs("00000001")
        }
    }

    @Test
    fun `ScrcpyProtocol parses scrcpy 5_1 device meta codec headers session meta video frames and control messages`() {
        val streamBytes = ByteArrayOutputStream()
        streamBytes.write(0x00) // dummy byte
        val namePadded = ByteArray(64)
        "Pixel 8 Pro".toByteArray(StandardCharsets.UTF_8).copyInto(namePadded)
        streamBytes.write(namePadded)
        streamBytes.write(ByteBuffer.allocate(4).order(ByteOrder.BIG_ENDIAN).putInt(ScrcpyProtocol.CODEC_AV1).array())
        // PACKET_FLAG_SESSION (1L shl 63) | width=1080, int height=2400
        streamBytes.write(
            ByteBuffer.allocate(12).order(ByteOrder.BIG_ENDIAN)
                .putLong(ScrcpyProtocol.PACKET_FLAG_SESSION or 1080L)
                .putInt(2400)
                .array()
        )
        // Config frame (PACKET_FLAG_CONFIG)
        val cfg = byteArrayOf(0x00, 0x00, 0x00, 0x01, 0x67, 0x42)
        streamBytes.write(
            ByteBuffer.allocate(12).order(ByteOrder.BIG_ENDIAN)
                .putLong(ScrcpyProtocol.PACKET_FLAG_CONFIG)
                .putInt(cfg.size)
                .array()
        )
        streamBytes.write(cfg)
        // Keyframe with PTS 123456
        val idr = byteArrayOf(0x00, 0x00, 0x00, 0x01, 0x65, 0x88.toByte())
        streamBytes.write(
            ByteBuffer.allocate(12).order(ByteOrder.BIG_ENDIAN)
                .putLong(ScrcpyProtocol.PACKET_FLAG_KEY_FRAME or 123456L)
                .putInt(idr.size)
                .array()
        )
        streamBytes.write(idr)

        val inp = ByteArrayInputStream(streamBytes.toByteArray())
        assertEquals("Pixel 8 Pro", ScrcpyProtocol.readDummyAndDeviceName(inp))
        assertEquals(ScrcpyCodecHeader.Video(VideoCodecKind.AV1), ScrcpyProtocol.readVideoCodecHeader(inp))
        val meta = ScrcpyProtocol.readNextFrame(inp) as ScrcpyFramePacket.SessionMeta
        assertEquals(1080, meta.width)
        assertEquals(2400, meta.height)
        val cfgPkt = ScrcpyProtocol.readNextFrame(inp) as ScrcpyFramePacket.Media
        assertTrue(cfgPkt.isConfig)
        assertArrayEquals(cfg, cfgPkt.payload)
        val keyPkt = ScrcpyProtocol.readNextFrame(inp) as ScrcpyFramePacket.Media
        assertFalse(keyPkt.isConfig)
        assertTrue(keyPkt.isKeyFrame)
        assertEquals(123456L, keyPkt.ptsUs)
        assertArrayEquals(idr, keyPkt.payload)

        // Disabled & error audio headers
        val audDis = ByteBuffer.allocate(4).order(ByteOrder.BIG_ENDIAN).putInt(0).array()
        assertEquals(ScrcpyCodecHeader.Disabled, ScrcpyProtocol.readAudioCodecHeader(ByteArrayInputStream(audDis)))
        val audOpus = ByteBuffer.allocate(4).order(ByteOrder.BIG_ENDIAN).putInt(ScrcpyProtocol.CODEC_OPUS).array()
        assertEquals(ScrcpyCodecHeader.Audio(ScrcpyAudioCodec.OPUS), ScrcpyProtocol.readAudioCodecHeader(ByteArrayInputStream(audOpus)))

        // Opus AOPUSHDR CSD parser
        val opusHead = "OpusHead\u0001\u0002".toByteArray(StandardCharsets.US_ASCII)
        val opusCfg = ByteBuffer.allocate(16 + opusHead.size + 24).order(ByteOrder.LITTLE_ENDIAN)
            .put("AOPUSHDR".toByteArray(StandardCharsets.US_ASCII))
            .putLong(opusHead.size.toLong())
            .put(opusHead)
            .put("AOPUSDLY".toByteArray(StandardCharsets.US_ASCII))
            .putLong(8L)
            .putLong(6_500_000L)
            .array()
        val parsedOpus = ScrcpyOpusConfigParser.parse(opusCfg)
        assertNotNull(parsedOpus)
        assertArrayEquals(opusHead, parsedOpus!!.header)
        assertEquals(6_500_000L, parsedOpus.preSkipNs)

        // Control packet serialization + KeyMapTranslator gate
        val keyPktOut = ScrcpyProtocol.buildInjectKeycode(ScrcpyProtocol.ACTION_DOWN, 66, 0, 0)
        assertEquals(14, keyPktOut.size)
        val startAppOut = ScrcpyProtocol.buildStartApp("com.android.settings")
        assertEquals(ScrcpyProtocol.TYPE_START_APP.toByte(), startAppOut[0])
        assertEquals(20.toByte(), startAppOut[1])

        val profile = KeyMappingProfile(
            id = "wasd",
            name = "WASD",
            bindings = listOf(KeyMapBinding("W", 0.5, 0.25, "Forward"))
        )
        assertTrue(KeyMapTranslator.translateKeyPress(profile, "W", ScrcpyProtocol.ACTION_DOWN, 1000, 2000, enabled = false).isEmpty())
        val mapped = KeyMapTranslator.translateKeyPress(profile, "W", ScrcpyProtocol.ACTION_DOWN, 1000, 2000, enabled = true)
        assertEquals(1, mapped.size)
        assertEquals(32, mapped[0].size)

        // DeviceMessage clipboard read
        val clipBytes = "TV Clipboard".toByteArray(StandardCharsets.UTF_8)
        val devMsg = ByteBuffer.allocate(5 + clipBytes.size).order(ByteOrder.BIG_ENDIAN)
            .put(0.toByte())
            .putInt(clipBytes.size)
            .put(clipBytes)
            .array()
        val parsedMsg = ScrcpyProtocol.readDeviceMessage(ByteArrayInputStream(devMsg)) as ScrcpyDeviceMessage.Clipboard
        assertEquals("TV Clipboard", parsedMsg.text)
    }
}
