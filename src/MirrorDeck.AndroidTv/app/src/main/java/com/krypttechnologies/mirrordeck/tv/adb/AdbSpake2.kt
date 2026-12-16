package com.krypttechnologies.mirrordeck.tv.adb

import java.math.BigInteger
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.nio.charset.StandardCharsets
import java.security.MessageDigest
import java.security.SecureRandom
import javax.crypto.Cipher
import javax.crypto.Mac
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.SecretKeySpec

/**
 * Pure-Kotlin BoringSSL-compatible SPAKE2 over Ed25519 + HKDF-SHA256 + AES-128-GCM
 * implementing AOSP `pairing_auth.cpp` & `aes_128_gcm.cpp` for Android 11+ wireless ADB pairing.
 */
object AdbSpake2Math {
    val P: BigInteger = BigInteger.ONE.shiftLeft(255).subtract(BigInteger.valueOf(19))
    val L: BigInteger = BigInteger.ONE.shiftLeft(252)
        .add(BigInteger("27742317777372353535851937790883648493"))
    val D: BigInteger = BigInteger.valueOf(-121665)
        .multiply(BigInteger.valueOf(121666).modInverse(P))
        .mod(P)
    private val TWO_D: BigInteger = D.shiftLeft(1).mod(P)
    private val SQRT_M1: BigInteger = BigInteger.valueOf(2)
        .modPow(P.subtract(BigInteger.ONE).divide(BigInteger.valueOf(4)), P)
    private val EXP_P5_8: BigInteger = P.subtract(BigInteger.valueOf(5)).divide(BigInteger.valueOf(8))

    val B: Point = run {
        val by = BigInteger.valueOf(4).multiply(BigInteger.valueOf(5).modInverse(P)).mod(P)
        val bx = BigInteger("15112221349535400772501151409588531511454012693041857206046113283949847762202")
        Point.fromAffine(bx, by)
    }

    // Exact compressed point M & N constants from BoringSSL crypto/curve25519/spake25519.cc
    val POINT_M: Point = decodePoint(
        hexToBytes("5ada7e4bf6ddd9adb6626d32131c6b5c51a1e347a3478f53cfcf441b88eed12e")
    ) ?: error("Invalid BoringSSL M constant")

    val POINT_N: Point = decodePoint(
        hexToBytes("10e3df0ae37d8e7a99b5fe74b44672103dbddcbd06af680d71329a11693bc778")
    ) ?: error("Invalid BoringSSL N constant")

    data class Point(
        val x: BigInteger,
        val y: BigInteger,
        val z: BigInteger,
        val t: BigInteger
    ) {
        fun negate(): Point = Point(P.subtract(x).mod(P), y, z, P.subtract(t).mod(P))

        fun add(other: Point): Point {
            val a = y.subtract(x).mod(P).multiply(other.y.subtract(other.x).mod(P)).mod(P)
            val b = y.add(x).mod(P).multiply(other.y.add(other.x).mod(P)).mod(P)
            val c = t.multiply(TWO_D).mod(P).multiply(other.t).mod(P)
            val d = z.shiftLeft(1).multiply(other.z).mod(P)
            val e = b.subtract(a).mod(P)
            val f = d.subtract(c).mod(P)
            val g = d.add(c).mod(P)
            val h = b.add(a).mod(P)
            return Point(
                e.multiply(f).mod(P),
                g.multiply(h).mod(P),
                f.multiply(g).mod(P),
                e.multiply(h).mod(P)
            )
        }

        fun subtract(other: Point): Point = add(other.negate())

        fun scalarMul(scalar: BigInteger): Point {
            var res = IDENTITY
            var cur = this
            val k = scalar
            val bits = k.bitLength()
            for (i in 0 until bits) {
                if (k.testBit(i)) {
                    res = res.add(cur)
                }
                if (i + 1 < bits) {
                    cur = cur.add(cur)
                }
            }
            return res
        }

        fun encode(): ByteArray {
            val invZ = z.modInverse(P)
            val ax = x.multiply(invZ).mod(P)
            val ay = y.multiply(invZ).mod(P)
            val out = toLittleEndian32(ay)
            if (ax.testBit(0)) {
                out[31] = (out[31].toInt() or 0x80).toByte()
            }
            return out
        }

        fun isOnCurve(): Boolean {
            if (z.signum() == 0) return false
            val invZ = z.modInverse(P)
            val ax = x.multiply(invZ).mod(P)
            val ay = y.multiply(invZ).mod(P)
            val x2 = ax.multiply(ax).mod(P)
            val y2 = ay.multiply(ay).mod(P)
            val lhs = y2.subtract(x2).mod(P)
            val rhs = BigInteger.ONE.add(D.multiply(x2).mod(P).multiply(y2)).mod(P)
            return lhs == rhs
        }

        companion object {
            val IDENTITY = Point(BigInteger.ZERO, BigInteger.ONE, BigInteger.ONE, BigInteger.ZERO)

            fun fromAffine(x: BigInteger, y: BigInteger): Point =
                Point(x.mod(P), y.mod(P), BigInteger.ONE, x.multiply(y).mod(P))
        }
    }

    fun decodePoint(encoded: ByteArray): Point? {
        if (encoded.size != 32) return null
        val copy = encoded.copyOf()
        val xSign = (copy[31].toInt() ushr 7) and 1
        copy[31] = (copy[31].toInt() and 0x7F).toByte()
        val y = fromLittleEndian(copy)
        if (y >= P) return null

        val y2 = y.multiply(y).mod(P)
        val u = y2.subtract(BigInteger.ONE).mod(P)
        val v = D.multiply(y2).add(BigInteger.ONE).mod(P)
        val v3 = v.multiply(v).mod(P).multiply(v).mod(P)
        val v7 = v3.multiply(v3).mod(P).multiply(v).mod(P)
        var x = u.multiply(v3).mod(P).multiply(u.multiply(v7).mod(P).modPow(EXP_P5_8, P)).mod(P)
        val check = v.multiply(x.multiply(x).mod(P)).mod(P)
        if (check != u) {
            x = x.multiply(SQRT_M1).mod(P)
            val check2 = v.multiply(x.multiply(x).mod(P)).mod(P)
            if (check2 != u) return null
        }
        if (x.signum() == 0 && xSign == 1) return null
        if ((if (x.testBit(0)) 1 else 0) != xSign) {
            x = P.subtract(x).mod(P)
        }
        val pt = Point.fromAffine(x, y)
        return if (pt.isOnCurve()) pt else null
    }

    fun passwordHashAndScalar(password: ByteArray): Pair<ByteArray, BigInteger> {
        val hash = MessageDigest.getInstance("SHA-512").digest(password)
        var w = fromLittleEndian(hash).mod(L)
        // Replicate BoringSSL x25519 cofactor-clearing multiple of L addition
        if (w.testBit(0)) w = w.add(L)
        if (w.testBit(1)) w = w.add(L.shiftLeft(1))
        if (w.testBit(2)) w = w.add(L.shiftLeft(2))
        return hash to w
    }

    fun fromLittleEndian(bytes: ByteArray): BigInteger {
        val be = ByteArray(bytes.size + 1)
        for (i in bytes.indices) {
            be[bytes.size - i] = bytes[i]
        }
        return BigInteger(1, be)
    }

    fun toLittleEndian32(value: BigInteger): ByteArray {
        val raw = value.toByteArray()
        val out = ByteArray(32)
        var outIdx = 0
        for (i in raw.size - 1 downTo 0) {
            if (i == 0 && raw[i] == 0.toByte() && outIdx == 32) break
            if (outIdx >= 32) break
            out[outIdx++] = raw[i]
        }
        return out
    }

    fun hexToBytes(hex: String): ByteArray {
        require(hex.length % 2 == 0)
        return ByteArray(hex.length / 2) { i ->
            hex.substring(i * 2, i * 2 + 2).toInt(16).toByte()
        }
    }
}

class AdbSpake2Session(
    private val role: Role,
    password: ByteArray,
    private val random: SecureRandom = SecureRandom()
) {
    enum class Role { CLIENT, SERVER }

    private val myName: ByteArray = if (role == Role.CLIENT) CLIENT_NAME_NUL else SERVER_NAME_NUL
    private val theirName: ByteArray = if (role == Role.CLIENT) SERVER_NAME_NUL else CLIENT_NAME_NUL
    private val passwordHash: ByteArray
    private val passwordScalar: BigInteger
    private val privateKeyScalar: BigInteger
    val myMessage: ByteArray

    private var aesKey: ByteArray? = null
    private var encSeq: Long = 0L
    private var decSeq: Long = 0L

    init {
        val (pwHash, pwScalar) = AdbSpake2Math.passwordHashAndScalar(password)
        passwordHash = pwHash
        passwordScalar = pwScalar

        val rnd = ByteArray(64).also { random.nextBytes(it) }
        val reduced = AdbSpake2Math.fromLittleEndian(rnd).mod(AdbSpake2Math.L)
        privateKeyScalar = reduced.shiftLeft(3)

        val p = AdbSpake2Math.B.scalarMul(privateKeyScalar)
        val genMask = if (role == Role.CLIENT) AdbSpake2Math.POINT_M else AdbSpake2Math.POINT_N
        val mask = genMask.scalarMul(passwordScalar)
        myMessage = p.add(mask).encode()
    }

    fun processPeerMessage(theirMessage: ByteArray): Boolean {
        if (aesKey != null || theirMessage.size != 32) return false
        val qStar = AdbSpake2Math.decodePoint(theirMessage) ?: return false

        val peerGenMask = if (role == Role.CLIENT) AdbSpake2Math.POINT_N else AdbSpake2Math.POINT_M
        val peerMask = peerGenMask.scalarMul(passwordScalar)
        val q = qStar.subtract(peerMask)
        val dhShared = q.scalarMul(privateKeyScalar).encode()

        val md = MessageDigest.getInstance("SHA-512")
        fun feed(bytes: ByteArray) {
            val lenLe = ByteBuffer.allocate(8).order(ByteOrder.LITTLE_ENDIAN).putLong(bytes.size.toLong()).array()
            md.update(lenLe)
            md.update(bytes)
        }
        if (role == Role.CLIENT) {
            feed(myName)
            feed(theirName)
            feed(myMessage)
            feed(theirMessage)
        } else {
            feed(theirName)
            feed(myName)
            feed(theirMessage)
            feed(myMessage)
        }
        feed(dhShared)
        feed(passwordHash)
        val rawKeyMaterial = md.digest()
        aesKey = hkdfSha256Expand16(rawKeyMaterial)
        return true
    }

    fun encrypt(plaintext: ByteArray): ByteArray? {
        val key = aesKey ?: return null
        val nonce = buildNonce(encSeq++)
        return runCatching {
            val cipher = Cipher.getInstance("AES/GCM/NoPadding")
            cipher.init(Cipher.ENCRYPT_MODE, SecretKeySpec(key, "AES"), GCMParameterSpec(128, nonce))
            cipher.doFinal(plaintext)
        }.getOrNull()
    }

    fun decrypt(ciphertext: ByteArray): ByteArray? {
        val key = aesKey ?: return null
        val nonce = buildNonce(decSeq++)
        return runCatching {
            val cipher = Cipher.getInstance("AES/GCM/NoPadding")
            cipher.init(Cipher.DECRYPT_MODE, SecretKeySpec(key, "AES"), GCMParameterSpec(128, nonce))
            cipher.doFinal(ciphertext)
        }.getOrNull()
    }

    companion object {
        // Exact C sizeof("adb pair client") / sizeof("adb pair server") bytes from AOSP pairing_auth.cpp
        private val CLIENT_NAME_NUL = "adb pair client\u0000".toByteArray(StandardCharsets.US_ASCII)
        private val SERVER_NAME_NUL = "adb pair server\u0000".toByteArray(StandardCharsets.US_ASCII)
        private val HKDF_INFO = "adb pairing_auth aes-128-gcm key".toByteArray(StandardCharsets.US_ASCII)

        private fun buildNonce(seq: Long): ByteArray =
            ByteBuffer.allocate(12).order(ByteOrder.LITTLE_ENDIAN).putLong(seq).array()

        private fun hkdfSha256Expand16(ikm: ByteArray): ByteArray {
            // HKDF-Extract with zero-byte salt (32 zeros per RFC 5869)
            val prkMac = Mac.getInstance("HmacSHA256").apply {
                init(SecretKeySpec(ByteArray(32), "HmacSHA256"))
            }
            val prk = prkMac.doFinal(ikm)

            // HKDF-Expand single 16-byte block: HMAC(prk, info || 0x01)
            val expandMac = Mac.getInstance("HmacSHA256").apply {
                init(SecretKeySpec(prk, "HmacSHA256"))
                update(HKDF_INFO)
                update(1.toByte())
            }
            return expandMac.doFinal().copyOf(16)
        }
    }
}
