package com.krypttechnologies.mirrordeck.tv.companion

import com.krypttechnologies.mirrordeck.tv.pccast.PinAttemptLimiter
import java.nio.charset.StandardCharsets
import java.security.MessageDigest
import java.security.SecureRandom

sealed class CompanionAuthResult {
    data class Success(val token: String) : CompanionAuthResult()
    data object InvalidPin : CompanionAuthResult()
    data class RateLimited(val retryAfterSeconds: Long) : CompanionAuthResult()
}

class CompanionAuth(
    initialPin: String = generateSixDigitPin(),
    private val limiter: PinAttemptLimiter = PinAttemptLimiter(
        maxFailures = 5,
        baseLockoutMs = 60_000L,
        maxLockoutMs = 300_000L
    ),
    @Volatile
    var requirePin: Boolean = true
) {
    private val gate = Any()
    private val random = SecureRandom()
    private val activeTokenHashes = HashSet<String>()

    @Volatile
    var currentPin: String = initialPin
        private set

    fun regeneratePin(): String = synchronized(gate) {
        generateSixDigitPin().also { currentPin = it }
    }

    internal fun setPinForTest(pin: String) {
        synchronized(gate) {
            currentPin = pin
        }
    }

    fun exchangePin(
        clientKey: String,
        suppliedPin: String,
        nowMs: Long = System.currentTimeMillis()
    ): CompanionAuthResult {
        val lockRem = limiter.checkLockedSeconds(clientKey, nowMs)
        if (lockRem > 0L) {
            return CompanionAuthResult.RateLimited(lockRem)
        }
        val expected = currentPin.toByteArray(StandardCharsets.UTF_8)
        val actual = suppliedPin.trim().toByteArray(StandardCharsets.UTF_8)
        val matched = MessageDigest.isEqual(expected, actual)
        val newLock = limiter.recordAttempt(clientKey, matched, nowMs)
        if (!matched) {
            return if (newLock > 0L) CompanionAuthResult.RateLimited(newLock) else CompanionAuthResult.InvalidPin
        }

        val tokenBytes = ByteArray(32).also { random.nextBytes(it) }
        val token = tokenBytes.joinToString("") { "%02x".format(it) }
        val tokenHash = sha256Hex(token)
        synchronized(gate) {
            activeTokenHashes.add(tokenHash)
        }
        return CompanionAuthResult.Success(token)
    }

    fun isAuthorized(authorizationHeader: String?): Boolean {
        if (!requirePin) return true
        if (authorizationHeader.isNullOrBlank()) return false
        if (!authorizationHeader.startsWith("Bearer ", ignoreCase = true)) return false
        val token = authorizationHeader.substring(7).trim()
        if (token.length < 32) return false
        val presentedHash = sha256Hex(token).toByteArray(StandardCharsets.US_ASCII)
        synchronized(gate) {
            for (expectedHash in activeTokenHashes) {
                if (MessageDigest.isEqual(expectedHash.toByteArray(StandardCharsets.US_ASCII), presentedHash)) {
                    return true
                }
            }
            return false
        }
    }

    fun revokeAll() = synchronized(gate) {
        activeTokenHashes.clear()
    }

    companion object {
        fun generateSixDigitPin(): String = "%06d".format(java.util.Locale.ROOT, SecureRandom().nextInt(1_000_000))

        private fun sha256Hex(value: String): String =
            MessageDigest.getInstance("SHA-256")
                .digest(value.toByteArray(StandardCharsets.UTF_8))
                .joinToString("") { "%02x".format(it) }
    }
}
