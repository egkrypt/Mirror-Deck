package com.krypttechnologies.mirrordeck.tv.pccast

import com.krypttechnologies.mirrordeck.tv.NativeBridge
import com.krypttechnologies.mirrordeck.tv.adb.AdbKeyManager
import com.krypttechnologies.mirrordeck.tv.core.TrustStore
import java.net.ServerSocket
import javax.net.ServerSocketFactory

data class LocalTlsIdentity(
    val certPem: String,
    val keyPem: String,
    val sha256Fingerprint: String
) {
    fun buildSslServerSocketFactory(): ServerSocketFactory {
        val ctx = AdbKeyManager.buildSslContextFromPem(certPem, keyPem)
        return ctx.serverSocketFactory
    }

    companion object {
        private const val SECRET_CERT = "pc_tls_cert_pem"
        private const val SECRET_KEY = "pc_tls_key_pem"
        private const val SECRET_FP = "pc_tls_fp_sha256"

        fun loadOrCreate(trustStore: TrustStore?, commonName: String = "Mirror Deck TV"): LocalTlsIdentity? {
            val savedCert = trustStore?.getSecret(SECRET_CERT)
            val savedKey = trustStore?.getSecret(SECRET_KEY)
            val savedFp = trustStore?.getSecret(SECRET_FP).orEmpty()
            if (!savedCert.isNullOrBlank() && !savedKey.isNullOrBlank()) {
                return LocalTlsIdentity(savedCert, savedKey, savedFp)
            }
            val generated = NativeBridge.generateSelfSignedCert(commonName, 825) ?: return null
            if (generated.size < 3 || generated[0].isBlank() || generated[1].isBlank()) return null
            val id = LocalTlsIdentity(generated[0], generated[1], generated[2])
            trustStore?.setSecret(SECRET_CERT, id.certPem)
            trustStore?.setSecret(SECRET_KEY, id.keyPem)
            trustStore?.setSecret(SECRET_FP, id.sha256Fingerprint)
            return id
        }

        fun plainTestSocketFactory(): ServerSocketFactory = ServerSocketFactory.getDefault()

        fun bindServerSocket(
            factory: ServerSocketFactory,
            bindHost: String,
            port: Int
        ): ServerSocket {
            val inet = java.net.InetAddress.getByName(bindHost)
            return factory.createServerSocket(port, 8, inet)
        }
    }
}
