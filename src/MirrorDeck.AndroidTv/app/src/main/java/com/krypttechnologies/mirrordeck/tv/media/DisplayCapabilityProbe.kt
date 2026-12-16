package com.krypttechnologies.mirrordeck.tv.media

import android.content.Context
import android.hardware.display.DisplayManager
import android.media.MediaCodecInfo
import android.media.MediaCodecList
import android.view.Display
import com.krypttechnologies.mirrordeck.tv.core.AppSettings
import kotlin.math.roundToInt

data class DecoderInventory(
    val hasHardwareAvc: Boolean = false,
    val hasHardwareHevc: Boolean = false,
    val hasHardwareAv1: Boolean = false,
    val hasAospAacDecoder: Boolean = false,
    val maxVideoInstances: Int = 1,
    val decoderNames: List<String> = emptyList()
)

data class AdvertisedDisplayProfile(
    val width: Int,
    val height: Int,
    val fps: Int,
    val allowH265: Boolean
)

object DisplayCapabilityMath {
    fun computeAdvertisedProfile(
        tvWidth: Int,
        tvHeight: Int,
        tvRefreshHz: Float,
        settings: AppSettings,
        hevcHardwareSupported: Boolean
    ): AdvertisedDisplayProfile {
        val rawW = if (settings.autoAdvertisedDisplay && tvWidth > 0) tvWidth else settings.maxWidth
        val rawH = if (settings.autoAdvertisedDisplay && tvHeight > 0) tvHeight else settings.maxHeight
        val rawFps = if (settings.autoAdvertisedDisplay && tvRefreshHz >= 15f) tvRefreshHz.roundToInt() else settings.maxFps

        val w = rawW.coerceIn(640, minOf(settings.maxWidth, 3840))
        val h = rawH.coerceIn(480, minOf(settings.maxHeight, 2160))
        val fps = rawFps.coerceIn(15, minOf(settings.maxFps, 60))
        val hevc = settings.allowH265 && hevcHardwareSupported
        return AdvertisedDisplayProfile(width = w, height = h, fps = fps, allowH265 = hevc)
    }

    fun isHardwareCodec(info: MediaCodecInfo): Boolean {
        val name = info.name.lowercase()
        if (name.startsWith("c2.android.") || name.startsWith("omx.google.") || name.contains(".sw.")) {
            return false
        }
        return if (android.os.Build.VERSION.SDK_INT >= android.os.Build.VERSION_CODES.Q) {
            info.isHardwareAccelerated
        } else {
            true
        }
    }
}

object DisplayCapabilityProbe {
    fun probeDecoders(): DecoderInventory {
        val list = MediaCodecList(MediaCodecList.REGULAR_CODECS).codecInfos
        var hwAvc = false
        var hwHevc = false
        var hwAv1 = false
        var aospAac = false
        var maxInst = Int.MAX_VALUE
        val names = mutableListOf<String>()

        for (info in list) {
            if (info.isEncoder) continue
            val isHw = DisplayCapabilityMath.isHardwareCodec(info)
            val types = info.supportedTypes.map { it.lowercase() }
            if ("video/avc" in types) {
                names.add(info.name)
                if (isHw) {
                    hwAvc = true
                    runCatching {
                        maxInst = minOf(maxInst, info.getCapabilitiesForType("video/avc").maxSupportedInstances)
                    }
                }
            }
            if ("video/hevc" in types) {
                names.add(info.name)
                if (isHw) {
                    hwHevc = true
                    runCatching {
                        maxInst = minOf(maxInst, info.getCapabilitiesForType("video/hevc").maxSupportedInstances)
                    }
                }
            }
            if ("video/av01" in types && isHw) {
                hwAv1 = true
                names.add(info.name)
            }
            if ("audio/mp4a-latm" in types &&
                (info.name.equals("c2.android.aac.decoder", ignoreCase = true) ||
                    info.name.equals("OMX.google.aac.decoder", ignoreCase = true))
            ) {
                aospAac = true
                names.add(info.name)
            }
        }
        if (maxInst == Int.MAX_VALUE || maxInst < 1) maxInst = 1
        return DecoderInventory(
            hasHardwareAvc = hwAvc,
            hasHardwareHevc = hwHevc,
            hasHardwareAv1 = hwAv1,
            hasAospAacDecoder = aospAac,
            maxVideoInstances = maxInst,
            decoderNames = names.distinct()
        )
    }

    fun probeDisplay(context: Context): Triple<Int, Int, Float> {
        val dm = context.getSystemService(DisplayManager::class.java)
        val display = dm?.getDisplay(Display.DEFAULT_DISPLAY) ?: return Triple(1920, 1080, 60f)
        val mode = display.mode ?: return Triple(1920, 1080, 60f)
        return Triple(mode.physicalWidth, mode.physicalHeight, mode.refreshRate)
    }

    fun buildAdvertisedProfile(context: Context, settings: AppSettings): AdvertisedDisplayProfile {
        val (w, h, hz) = probeDisplay(context)
        val decoders = probeDecoders()
        return DisplayCapabilityMath.computeAdvertisedProfile(
            tvWidth = w,
            tvHeight = h,
            tvRefreshHz = hz,
            settings = settings,
            hevcHardwareSupported = decoders.hasHardwareHevc
        )
    }
}
