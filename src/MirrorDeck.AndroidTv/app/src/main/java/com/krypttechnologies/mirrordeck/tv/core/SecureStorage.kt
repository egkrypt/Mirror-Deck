package com.krypttechnologies.mirrordeck.tv.core

import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import kotlinx.serialization.Serializable
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import java.io.File
import java.io.FileOutputStream
import java.nio.ByteBuffer
import java.nio.charset.StandardCharsets
import java.nio.file.Files
import java.nio.file.StandardCopyOption
import java.security.KeyStore
import java.security.SecureRandom
import javax.crypto.Cipher
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec

interface SecretCipher {
    fun encrypt(plaintext: ByteArray): ByteArray
    fun decrypt(ciphertext: ByteArray): ByteArray
}

class AndroidKeystoreCipher(
    private val keyAlias: String = "mirrordeck_tv_master_v1"
) : SecretCipher {

    private fun getOrCreateKey(): SecretKey {
        val keyStore = KeyStore.getInstance("AndroidKeyStore").apply { load(null) }
        val existing = keyStore.getKey(keyAlias, null) as? SecretKey
        if (existing != null) return existing

        val spec = KeyGenParameterSpec.Builder(
            keyAlias,
            KeyProperties.PURPOSE_ENCRYPT or KeyProperties.PURPOSE_DECRYPT
        )
            .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
            .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
            .setKeySize(256)
            .build()

        val keyGen = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore")
        keyGen.init(spec)
        return keyGen.generateKey()
    }

    override fun encrypt(plaintext: ByteArray): ByteArray {
        val cipher = Cipher.getInstance("AES/GCM/NoPadding")
        cipher.init(Cipher.ENCRYPT_MODE, getOrCreateKey())
        val iv = cipher.iv
        val encrypted = cipher.doFinal(plaintext)
        return ByteBuffer.allocate(4 + iv.size + encrypted.size)
            .putInt(iv.size)
            .put(iv)
            .put(encrypted)
            .array()
    }

    override fun decrypt(ciphertext: ByteArray): ByteArray {
        require(ciphertext.size > 4) { "Invalid ciphertext" }
        val buf = ByteBuffer.wrap(ciphertext)
        val ivLen = buf.getInt()
        require(ivLen in 12..32 && buf.remaining() > ivLen) { "Invalid IV length" }
        val iv = ByteArray(ivLen)
        buf.get(iv)
        val body = ByteArray(buf.remaining())
        buf.get(body)
        val cipher = Cipher.getInstance("AES/GCM/NoPadding")
        cipher.init(Cipher.DECRYPT_MODE, getOrCreateKey(), GCMParameterSpec(128, iv))
        return cipher.doFinal(body)
    }
}

/**
 * Software AES-GCM cipher used strictly inside JVM unit tests (where AndroidKeyStore is absent).
 */
internal class SoftwareAesGcmCipher(secretKey: SecretKey? = null) : SecretCipher {
    private val key: SecretKey = secretKey ?: KeyGenerator.getInstance("AES").apply {
        init(256, SecureRandom())
    }.generateKey()

    private val random = SecureRandom()

    override fun encrypt(plaintext: ByteArray): ByteArray {
        val iv = ByteArray(12).also { random.nextBytes(it) }
        val cipher = Cipher.getInstance("AES/GCM/NoPadding")
        cipher.init(Cipher.ENCRYPT_MODE, key, GCMParameterSpec(128, iv))
        val encrypted = cipher.doFinal(plaintext)
        return ByteBuffer.allocate(4 + iv.size + encrypted.size)
            .putInt(iv.size)
            .put(iv)
            .put(encrypted)
            .array()
    }

    override fun decrypt(ciphertext: ByteArray): ByteArray {
        require(ciphertext.size > 4) { "Invalid ciphertext" }
        val buf = ByteBuffer.wrap(ciphertext)
        val ivLen = buf.getInt()
        require(ivLen in 12..32 && buf.remaining() > ivLen) { "Invalid IV length" }
        val iv = ByteArray(ivLen)
        buf.get(iv)
        val body = ByteArray(buf.remaining())
        buf.get(body)
        val cipher = Cipher.getInstance("AES/GCM/NoPadding")
        cipher.init(Cipher.DECRYPT_MODE, key, GCMParameterSpec(128, iv))
        return cipher.doFinal(body)
    }
}

@Serializable
data class TrustedDevice(
    val deviceId: String,
    val publicKey: String,
    val name: String,
    val mode: ReceiverMode,
    val blocked: Boolean = false,
    val lastSeenEpochMs: Long = System.currentTimeMillis()
)

@Serializable
private data class EncryptedVaultPayload(
    val schemaVersion: Int = 1,
    val devices: List<TrustedDevice> = emptyList(),
    val secrets: Map<String, String> = emptyMap()
)

class TrustStore(
    private val dataDirectory: File,
    private val cipher: SecretCipher = AndroidKeystoreCipher()
) {
    private val gate = Any()
    private val vaultFile: File get() = File(dataDirectory, "trust.enc")
    private val json = Json {
        ignoreUnknownKeys = true
        encodeDefaults = true
    }

    fun getAll(): List<TrustedDevice> = synchronized(gate) {
        readVaultLocked().devices.sortedByDescending { it.lastSeenEpochMs }
    }

    fun isTrusted(deviceId: String, mode: ReceiverMode? = null): Boolean = synchronized(gate) {
        readVaultLocked().devices.any {
            it.deviceId.equals(deviceId, ignoreCase = true) &&
                (mode == null || it.mode == mode) &&
                !it.blocked
        }
    }

    fun isBlocked(deviceId: String, mode: ReceiverMode? = null): Boolean = synchronized(gate) {
        readVaultLocked().devices.any {
            it.deviceId.equals(deviceId, ignoreCase = true) &&
                (mode == null || it.mode == mode) &&
                it.blocked
        }
    }

    fun trustDevice(deviceId: String, publicKey: String, name: String, mode: ReceiverMode) = synchronized(gate) {
        if (deviceId.isBlank()) return@synchronized
        val current = readVaultLocked()
        val now = System.currentTimeMillis()
        val updated = current.devices.filterNot {
            it.deviceId.equals(deviceId, ignoreCase = true) && it.mode == mode
        }.toMutableList()
        updated.add(
            TrustedDevice(
                deviceId = deviceId.trim(),
                publicKey = publicKey,
                name = name.ifBlank { "Device" }.take(64),
                mode = mode,
                blocked = false,
                lastSeenEpochMs = now
            )
        )
        writeVaultLocked(current.copy(devices = updated))
    }

    fun setBlocked(deviceId: String, name: String, mode: ReceiverMode, blocked: Boolean): Boolean = synchronized(gate) {
        if (deviceId.isBlank()) return@synchronized false
        val current = readVaultLocked()
        val existing = current.devices.firstOrNull {
            it.deviceId.equals(deviceId, ignoreCase = true) && it.mode == mode
        }
        val nextList = current.devices.filterNot {
            it.deviceId.equals(deviceId, ignoreCase = true) && it.mode == mode
        }.toMutableList()
        val entry = existing?.copy(blocked = blocked, lastSeenEpochMs = System.currentTimeMillis())
            ?: TrustedDevice(
                deviceId = deviceId.trim(),
                publicKey = "",
                name = name.ifBlank { "Device" }.take(64),
                mode = mode,
                blocked = blocked,
                lastSeenEpochMs = System.currentTimeMillis()
            )
        nextList.add(entry)
        writeVaultLocked(current.copy(devices = nextList))
        true
    }

    fun rename(deviceId: String, newName: String, mode: ReceiverMode? = null): Boolean = synchronized(gate) {
        val cleaned = newName.trim().filterNot { Character.isISOControl(it) }.take(64)
        if (deviceId.isBlank() || cleaned.isEmpty()) return@synchronized false
        val current = readVaultLocked()
        var found = false
        val updated = current.devices.map {
            if (it.deviceId.equals(deviceId, ignoreCase = true) && (mode == null || it.mode == mode)) {
                found = true
                it.copy(name = cleaned)
            } else it
        }
        if (found) writeVaultLocked(current.copy(devices = updated))
        found
    }

    fun remove(deviceId: String, mode: ReceiverMode? = null): Boolean = synchronized(gate) {
        if (deviceId.isBlank()) return@synchronized false
        val current = readVaultLocked()
        val updated = current.devices.filterNot {
            it.deviceId.equals(deviceId, ignoreCase = true) && (mode == null || it.mode == mode)
        }
        if (updated.size == current.devices.size) return@synchronized false
        writeVaultLocked(current.copy(devices = updated))
        true
    }

    fun setSecret(key: String, value: String?) = synchronized(gate) {
        require(key.isNotBlank())
        val current = readVaultLocked()
        val nextSecrets = current.secrets.toMutableMap()
        if (value == null) nextSecrets.remove(key) else nextSecrets[key] = value
        writeVaultLocked(current.copy(secrets = nextSecrets))
    }

    fun getSecret(key: String): String? = synchronized(gate) {
        readVaultLocked().secrets[key]
    }

    fun clearAll() = synchronized(gate) {
        val current = readVaultLocked()
        writeVaultLocked(current.copy(devices = emptyList()))
    }

    private fun readVaultLocked(): EncryptedVaultPayload {
        if (!vaultFile.isFile) return EncryptedVaultPayload()
        return try {
            val raw = Files.readAllBytes(vaultFile.toPath())
            val plaintext = cipher.decrypt(raw)
            json.decodeFromString(EncryptedVaultPayload.serializer(), plaintext.toString(StandardCharsets.UTF_8))
        } catch (_: Exception) {
            EncryptedVaultPayload()
        }
    }

    private fun writeVaultLocked(payload: EncryptedVaultPayload) {
        dataDirectory.mkdirs()
        val jsonBytes = json.encodeToString(payload).toByteArray(StandardCharsets.UTF_8)
        val encrypted = cipher.encrypt(jsonBytes)
        val tmp = File(dataDirectory, "trust.enc.tmp.${System.nanoTime()}")
        FileOutputStream(tmp).use { fos ->
            fos.write(encrypted)
            fos.fd.sync()
        }
        try {
            Files.move(
                tmp.toPath(),
                vaultFile.toPath(),
                StandardCopyOption.REPLACE_EXISTING,
                StandardCopyOption.ATOMIC_MOVE
            )
        } catch (_: Exception) {
            Files.move(tmp.toPath(), vaultFile.toPath(), StandardCopyOption.REPLACE_EXISTING)
        }
    }
}
