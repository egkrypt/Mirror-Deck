package com.krypttechnologies.mirrordeck.tv.viewer

import android.content.ContentValues
import android.content.Context
import android.graphics.Bitmap
import android.os.Build
import android.os.Environment
import android.os.Handler
import android.os.Looper
import android.provider.MediaStore
import android.view.PixelCopy
import android.view.SurfaceView
import android.view.TextureView
import com.krypttechnologies.mirrordeck.tv.core.MediaPaths
import java.io.File

sealed class ScreenshotResult {
    data class Saved(val displayName: String) : ScreenshotResult()
    data class Failed(val reason: String) : ScreenshotResult()
}

object TvScreenshotCapturer {
    fun captureTextureView(
        context: Context,
        textureView: TextureView,
        deviceName: String?,
        onComplete: (ScreenshotResult) -> Unit
    ) {
        val w = textureView.width
        val h = textureView.height
        if (w <= 0 || h <= 0 || !textureView.isAvailable) {
            onComplete(ScreenshotResult.Failed("Video texture is not ready yet."))
            return
        }
        val bitmap = textureView.bitmap ?: run {
            onComplete(ScreenshotResult.Failed("Unable to grab current video frame."))
            return
        }
        val handler = Handler(Looper.getMainLooper())
        Thread {
            val saved = savePngToMediaStore(context, bitmap, deviceName)
            bitmap.recycle()
            handler.post { onComplete(saved) }
        }.start()
    }

    fun captureSurfaceView(
        context: Context,
        surfaceView: SurfaceView,
        deviceName: String?,
        onComplete: (ScreenshotResult) -> Unit
    ) {
        val w = surfaceView.width
        val h = surfaceView.height
        if (w <= 0 || h <= 0 || !surfaceView.holder.surface.isValid) {
            onComplete(ScreenshotResult.Failed("Video surface is not ready yet."))
            return
        }

        val bitmap = Bitmap.createBitmap(w, h, Bitmap.Config.ARGB_8888)
        val handler = Handler(Looper.getMainLooper())
        PixelCopy.request(
            surfaceView,
            bitmap,
            { copyResult ->
                if (copyResult != PixelCopy.SUCCESS) {
                    bitmap.recycle()
                    onComplete(ScreenshotResult.Failed("PixelCopy failed (code $copyResult)."))
                    return@request
                }
                Thread {
                    val saved = savePngToMediaStore(context, bitmap, deviceName)
                    bitmap.recycle()
                    handler.post { onComplete(saved) }
                }.start()
            },
            handler
        )
    }

    private fun savePngToMediaStore(context: Context, bitmap: Bitmap, deviceName: String?): ScreenshotResult {
        val fileName = MediaPaths.buildCaptureFileName(deviceName, "png")
        val resolver = context.contentResolver
        val values = ContentValues().apply {
            put(MediaStore.Images.Media.DISPLAY_NAME, fileName)
            put(MediaStore.Images.Media.MIME_TYPE, "image/png")
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                put(MediaStore.Images.Media.RELATIVE_PATH, "${Environment.DIRECTORY_PICTURES}/Mirror Deck")
                put(MediaStore.Images.Media.IS_PENDING, 1)
            }
        }

        val uri = resolver.insert(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, values)
            ?: return ScreenshotResult.Failed("Unable to create MediaStore screenshot entry.")

        return try {
            resolver.openOutputStream(uri)?.use { os ->
                if (!bitmap.compress(Bitmap.CompressFormat.PNG, 100, os)) {
                    throw IllegalStateException("PNG compression failed.")
                }
            } ?: throw IllegalStateException("Cannot open screenshot output stream.")

            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                val clearPending = ContentValues().apply { put(MediaStore.Images.Media.IS_PENDING, 0) }
                resolver.update(uri, clearPending, null, null)
            }

            // Mirror lightweight copy in app filesDir/media/screenshots for Companion listing on API 26-34
            runCatching {
                val appShots = File(context.filesDir, "media/screenshots").apply { mkdirs() }
                File(appShots, fileName).outputStream().use { fos ->
                    bitmap.compress(Bitmap.CompressFormat.PNG, 100, fos)
                }
            }

            ScreenshotResult.Saved(fileName)
        } catch (e: Exception) {
            runCatching { resolver.delete(uri, null, null) }
            ScreenshotResult.Failed(e.message ?: "Screenshot write failed.")
        }
    }
}
