package com.krypttechnologies.mirrordeck.tv.adb

import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.hardware.usb.UsbConstants
import android.hardware.usb.UsbDevice
import android.hardware.usb.UsbDeviceConnection
import android.hardware.usb.UsbEndpoint
import android.hardware.usb.UsbInterface
import android.hardware.usb.UsbManager
import android.os.Build
import java.io.EOFException
import java.io.IOException
import java.nio.ByteBuffer
import java.nio.ByteOrder

data class UsbAdbCandidate(
    val device: UsbDevice,
    val adbInterface: UsbInterface,
    val inEndpoint: UsbEndpoint,
    val outEndpoint: UsbEndpoint,
    val displayLabel: String,
    val hasPermission: Boolean
)

object AdbUsbHelper {
    const val ACTION_USB_PERMISSION = "com.krypttechnologies.mirrordeck.tv.USB_ADB_PERMISSION"
    private const val ADB_CLASS = 0xFF
    private const val ADB_SUBCLASS = 0x42
    private const val ADB_PROTOCOL = 0x01

    fun scanCandidates(context: Context): List<UsbAdbCandidate> {
        val usbManager = context.getSystemService(UsbManager::class.java) ?: return emptyList()
        val out = mutableListOf<UsbAdbCandidate>()
        for (device in usbManager.deviceList.values) {
            val match = findAdbEndpoints(device) ?: continue
            val label = device.productName?.takeIf { it.isNotBlank() } ?: "USB Android Device"
            out.add(
                UsbAdbCandidate(
                    device = device,
                    adbInterface = match.first,
                    inEndpoint = match.second,
                    outEndpoint = match.third,
                    displayLabel = label,
                    hasPermission = usbManager.hasPermission(device)
                )
            )
        }
        return out
    }

    fun requestPermission(context: Context, device: UsbDevice) {
        val usbManager = context.getSystemService(UsbManager::class.java) ?: return
        val flags = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            PendingIntent.FLAG_MUTABLE
        } else {
            PendingIntent.FLAG_UPDATE_CURRENT
        }
        val pi = PendingIntent.getBroadcast(context, device.deviceId, Intent(ACTION_USB_PERMISSION), flags)
        usbManager.requestPermission(device, pi)
    }

    fun openTransport(context: Context, candidate: UsbAdbCandidate): AdbUsbTransport? {
        val usbManager = context.getSystemService(UsbManager::class.java) ?: return null
        if (!usbManager.hasPermission(candidate.device)) return null
        val conn = usbManager.openDevice(candidate.device) ?: return null
        if (!conn.claimInterface(candidate.adbInterface, true)) {
            conn.close()
            return null
        }
        return AdbUsbTransport(
            connection = conn,
            usbInterface = candidate.adbInterface,
            inEndpoint = candidate.inEndpoint,
            outEndpoint = candidate.outEndpoint
        )
    }

    private fun findAdbEndpoints(device: UsbDevice): Triple<UsbInterface, UsbEndpoint, UsbEndpoint>? {
        for (i in 0 until device.interfaceCount) {
            val intf = device.getInterface(i)
            if (intf.interfaceClass != ADB_CLASS ||
                intf.interfaceSubclass != ADB_SUBCLASS ||
                intf.interfaceProtocol != ADB_PROTOCOL
            ) {
                continue
            }
            var epIn: UsbEndpoint? = null
            var epOut: UsbEndpoint? = null
            for (e in 0 until intf.endpointCount) {
                val ep = intf.getEndpoint(e)
                if (ep.type != UsbConstants.USB_ENDPOINT_XFER_BULK) continue
                if (ep.direction == UsbConstants.USB_DIR_IN) epIn = ep
                else if (ep.direction == UsbConstants.USB_DIR_OUT) epOut = ep
            }
            if (epIn != null && epOut != null) {
                return Triple(intf, epIn, epOut)
            }
        }
        return null
    }
}

class AdbUsbTransport(
    private val connection: UsbDeviceConnection,
    private val usbInterface: UsbInterface,
    private val inEndpoint: UsbEndpoint,
    private val outEndpoint: UsbEndpoint,
    private val timeoutMs: Int = 15_000
) : AdbTransport {
    private val readGate = Any()
    private val writeGate = Any()

    override val transportLabel: String = "usb"

    override fun readMessage(): AdbMessage = synchronized(readGate) {
        val hdrBytes = readExact(AdbConstants.HEADER_BYTES)
        val hdr = ByteBuffer.wrap(hdrBytes).order(ByteOrder.LITTLE_ENDIAN)
        val cmd = hdr.int
        val arg0 = hdr.int
        val arg1 = hdr.int
        val dataLen = hdr.int
        val checksum = hdr.int
        val magic = hdr.int
        if (magic != (cmd xor -1)) {
            throw IOException("Invalid USB ADB magic header")
        }
        if (dataLen < 0 || dataLen > AdbConstants.MAX_PAYLOAD) {
            throw IOException("Invalid USB ADB payload length: $dataLen")
        }
        val payload = if (dataLen > 0) readExact(dataLen) else AdbMessage.EMPTY_BYTES
        if (dataLen > 0 && AdbConstants.computeChecksum(payload) != checksum) {
            throw IOException("USB ADB payload checksum mismatch")
        }
        AdbMessage(cmd, arg0, arg1, payload)
    }

    override fun writeMessage(message: AdbMessage) = synchronized(writeGate) {
        val hdrBytes = ByteBuffer.allocate(AdbConstants.HEADER_BYTES).order(ByteOrder.LITTLE_ENDIAN).apply {
            putInt(message.command)
            putInt(message.arg0)
            putInt(message.arg1)
            putInt(message.payload.size)
            putInt(AdbConstants.computeChecksum(message.payload))
            putInt(message.command xor -1)
        }.array()
        writeBulk(hdrBytes)
        if (message.payload.isNotEmpty()) {
            writeBulk(message.payload)
        }
    }

    private fun readExact(length: Int): ByteArray {
        val out = ByteArray(length)
        var offset = 0
        while (offset < length) {
            val n = connection.bulkTransfer(inEndpoint, out, offset, length - offset, timeoutMs)
            if (n < 0) throw EOFException("USB bulk IN read failed")
            offset += n
        }
        return out
    }

    private fun writeBulk(data: ByteArray) {
        var offset = 0
        while (offset < data.size) {
            val chunk = minOf(16 * 1024, data.size - offset)
            val n = connection.bulkTransfer(outEndpoint, data, offset, chunk, timeoutMs)
            if (n <= 0) throw IOException("USB bulk OUT write failed")
            offset += n
        }
    }

    override fun close() {
        runCatching { connection.releaseInterface(usbInterface) }
        runCatching { connection.close() }
    }
}
