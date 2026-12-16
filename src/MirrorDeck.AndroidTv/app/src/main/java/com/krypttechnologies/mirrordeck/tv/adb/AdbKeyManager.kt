package com.krypttechnologies.mirrordeck.tv.adb

import android.annotation.SuppressLint
import com.krypttechnologies.mirrordeck.tv.NativeBridge
import com.krypttechnologies.mirrordeck.tv.core.TrustStore
import java.io.ByteArrayInputStream
import java.math.BigInteger
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.nio.charset.StandardCharsets
import java.security.KeyFactory
import java.security.KeyPair
import java.security.KeyPairGenerator
import java.security.KeyStore
import java.security.PrivateKey
import java.security.SecureRandom
import java.security.Signature
import java.security.cert.CertificateFactory
import java.security.cert.X509Certificate
import java.security.interfaces.RSAPublicKey
import java.security.spec.PKCS8EncodedKeySpec
import java.util.Base64
import javax.net.ssl.KeyManagerFactory
import javax.net.ssl.SSLContext
import javax.net.ssl.TrustManager
import javax.net.ssl.X509TrustManager

data class PemIdentity(
    val certPem: String,
    val keyPem: String,
    val fingerprintSha256: String
)

class AdbKeyManager(
    private val trustStore: TrustStore? = null,
    private val identityLabel: String = "mirrordeck@androidtv"
) {
    private val gate = Any()
    private var cachedKeyPair: KeyPair? = null
    private var cachedTlsIdentity: PemIdentity? = null

    fun getOrCreateRsaKeyPair(): KeyPair = synchronized(gate) {
        cachedKeyPair?.let { return it }

        val storedPkcs8 = trustStore?.getSecret(SECRET_ADB_RSA_PKCS8)
        val storedX509 = trustStore?.getSecret(SECRET_ADB_RSA_X509)
        if (!storedPkcs8.isNullOrBlank() && !storedX509.isNullOrBlank()) {
            val loaded = runCatching {
                val kf = KeyFactory.getInstance("RSA")
                val priv = kf.generatePrivate(PKCS8EncodedKeySpec(Base64.getDecoder().decode(storedPkcs8)))
                val pub = kf.generatePublic(java.security.spec.X509EncodedKeySpec(Base64.getDecoder().decode(storedX509)))
                KeyPair(pub, priv)
            }.getOrNull()
            if (loaded != null) {
                cachedKeyPair = loaded
                return loaded
            }
        }

        val generated = KeyPairGenerator.getInstance("RSA").apply {
            initialize(2048, SecureRandom())
        }.generateKeyPair()

        trustStore?.setSecret(
            SECRET_ADB_RSA_PKCS8,
            Base64.getEncoder().encodeToString(generated.private.encoded)
        )
        trustStore?.setSecret(
            SECRET_ADB_RSA_X509,
            Base64.getEncoder().encodeToString(generated.public.encoded)
        )
        cachedKeyPair = generated
        generated
    }

    fun getAdbPublicKeyBytes(): ByteArray {
        val kp = getOrCreateRsaKeyPair()
        val struct = encodeAdbRsaPublicKey(kp.public as RSAPublicKey)
        val b64 = Base64.getEncoder().encodeToString(struct)
        val full = "$b64 $identityLabel\u0000"
        return full.toByteArray(StandardCharsets.US_ASCII)
    }

    fun signAuthToken(token: ByteArray): ByteArray {
        require(token.size == 20) { "ADB AUTH token must be 20 bytes, got ${token.size}" }
        val kp = getOrCreateRsaKeyPair()
        return signAuthToken(token, kp.private)
    }

    fun getOrCreateTlsIdentity(): PemIdentity? = synchronized(gate) {
        cachedTlsIdentity?.let { return it }
        val certPem = trustStore?.getSecret(SECRET_ADB_TLS_CERT)
        val keyPem = trustStore?.getSecret(SECRET_ADB_TLS_KEY)
        val fp = trustStore?.getSecret(SECRET_ADB_TLS_FP).orEmpty()
        if (!certPem.isNullOrBlank() && !keyPem.isNullOrBlank()) {
            return PemIdentity(certPem, keyPem, fp).also { cachedTlsIdentity = it }
        }

        val created = NativeBridge.generateSelfSignedCert("MirrorDeck-ADB-TV", 3650) ?: return null
        if (created.size < 3 || created[0].isBlank() || created[1].isBlank()) return null
        val id = PemIdentity(created[0], created[1], created[2])
        trustStore?.setSecret(SECRET_ADB_TLS_CERT, id.certPem)
        trustStore?.setSecret(SECRET_ADB_TLS_KEY, id.keyPem)
        trustStore?.setSecret(SECRET_ADB_TLS_FP, id.fingerprintSha256)
        cachedTlsIdentity = id
        id
    }

    @SuppressLint("CustomX509TrustManager")
    fun buildStlsClientSslContext(): SSLContext? {
        val id = getOrCreateTlsIdentity() ?: return null
        return buildSslContextFromPem(id.certPem, id.keyPem)
    }

    companion object {
        private const val SECRET_ADB_RSA_PKCS8 = "adb_rsa_pkcs8"
        private const val SECRET_ADB_RSA_X509 = "adb_rsa_x509"
        private const val SECRET_ADB_TLS_CERT = "adb_tls_cert_pem"
        private const val SECRET_ADB_TLS_KEY = "adb_tls_key_pem"
        private const val SECRET_ADB_TLS_FP = "adb_tls_fp_sha256"

        private const val ADB_RSA_MODULUS_BYTES = 256
        private const val ADB_RSA_MODULUS_WORDS = 64

        // ASN.1 DER SHA-1 DigestInfo prefix: 30 21 30 09 06 05 2b 0e 03 02 1a 05 00 04 14
        private val SHA1_DIGEST_INFO_PREFIX = byteArrayOf(
            0x30, 0x21, 0x30, 0x09, 0x06, 0x05, 0x2b, 0x0e,
            0x03, 0x02, 0x1a, 0x05, 0x00, 0x04, 0x14
        )

        fun signAuthToken(token: ByteArray, privateKey: PrivateKey): ByteArray {
            val payload = ByteArray(SHA1_DIGEST_INFO_PREFIX.size + token.size)
            System.arraycopy(SHA1_DIGEST_INFO_PREFIX, 0, payload, 0, SHA1_DIGEST_INFO_PREFIX.size)
            System.arraycopy(token, 0, payload, SHA1_DIGEST_INFO_PREFIX.size, token.size)
            val sig = Signature.getInstance("NONEwithRSA")
            sig.initSign(privateKey)
            sig.update(payload)
            return sig.sign()
        }

        fun encodeAdbRsaPublicKey(rsaPub: RSAPublicKey): ByteArray {
            val modulus = rsaPub.modulus
            require(modulus.bitLength() == 2048) {
                "Expected 2048-bit RSA key for ADB, got ${modulus.bitLength()} bits"
            }
            val r32 = BigInteger.ONE.shiftLeft(32)
            val n0inv = r32.subtract(modulus.mod(r32).modInverse(r32)).toLong().toInt()
            val rr = BigInteger.ONE.shiftLeft(ADB_RSA_MODULUS_BYTES * 8 * 2).mod(modulus)
            val exponent = rsaPub.publicExponent.toInt()

            val buf = ByteBuffer.allocate(4 + 4 + ADB_RSA_MODULUS_BYTES + ADB_RSA_MODULUS_BYTES + 4)
                .order(ByteOrder.LITTLE_ENDIAN)
            buf.putInt(ADB_RSA_MODULUS_WORDS)
            buf.putInt(n0inv)
            buf.put(toLittleEndianFixed(modulus, ADB_RSA_MODULUS_BYTES))
            buf.put(toLittleEndianFixed(rr, ADB_RSA_MODULUS_BYTES))
            buf.putInt(exponent)
            return buf.array()
        }

        private fun toLittleEndianFixed(value: BigInteger, length: Int): ByteArray {
            val raw = value.toByteArray()
            val out = ByteArray(length)
            var outIdx = 0
            for (i in raw.size - 1 downTo 0) {
                if (i == 0 && raw[i] == 0.toByte() && outIdx == length) break
                if (outIdx >= length) break
                out[outIdx++] = raw[i]
            }
            return out
        }

        @SuppressLint("CustomX509TrustManager", "TrustAllX509TrustManager")
        fun buildSslContextFromPem(certPem: String, keyPem: String): SSLContext {
            val cf = CertificateFactory.getInstance("X.509")
            val cert = cf.generateCertificate(
                ByteArrayInputStream(certPem.toByteArray(StandardCharsets.US_ASCII))
            ) as X509Certificate

            val pkcs8Bytes = extractPemDer(keyPem)
            val kf = KeyFactory.getInstance("RSA")
            val privKey = kf.generatePrivate(PKCS8EncodedKeySpec(pkcs8Bytes))

            val pass = "mirrordeck".toCharArray()
            val ks = KeyStore.getInstance("PKCS12").apply {
                load(null, null)
                setKeyEntry("adb", privKey, pass, arrayOf(cert))
            }
            val kmf = KeyManagerFactory.getInstance(KeyManagerFactory.getDefaultAlgorithm()).apply {
                init(ks, pass)
            }
            val trustAll = arrayOf<TrustManager>(object : X509TrustManager {
                override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?) {}
                override fun checkServerTrusted(chain: Array<out X509Certificate>?, authType: String?) {}
                override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()
            })
            return SSLContext.getInstance("TLSv1.3").apply {
                init(kmf.keyManagers, trustAll, SecureRandom())
            }
        }

        private fun extractPemDer(pem: String): ByteArray {
            val cleaned = pem.lineSequence()
                .filterNot { it.startsWith("-----BEGIN") || it.startsWith("-----END") || it.isBlank() }
                .joinToString("")
            return Base64.getDecoder().decode(cleaned)
        }
    }
}
