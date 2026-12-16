#include <jni.h>

#include <arpa/inet.h>
#include <errno.h>
#include <fcntl.h>
#include <netdb.h>
#include <openssl/bn.h>
#include <openssl/bio.h>
#include <openssl/evp.h>
#include <openssl/pem.h>
#include <openssl/rand.h>
#include <openssl/rsa.h>
#include <openssl/sha.h>
#include <openssl/ssl.h>
#include <openssl/x509.h>
#include <poll.h>
#include <sys/socket.h>
#include <sys/time.h>
#include <unistd.h>

#include <atomic>
#include <cstdio>
#include <cstring>
#include <memory>
#include <mutex>
#include <string>
#include <unordered_map>
#include <vector>

namespace {

std::string jstring_to_std(JNIEnv* env, jstring str) {
    if (!str) return {};
    const char* chars = env->GetStringUTFChars(str, nullptr);
    if (!chars) return {};
    std::string out(chars);
    env->ReleaseStringUTFChars(str, chars);
    return out;
}

struct TlsSessionHandle {
    int fd = -1;
    SSL_CTX* ctx = nullptr;
    SSL* ssl = nullptr;
    std::mutex io_mutex;
};

std::mutex g_tls_handles_mutex;
std::unordered_map<jlong, std::shared_ptr<TlsSessionHandle>> g_tls_handles;
std::atomic<jlong> g_next_tls_handle{1};

std::shared_ptr<TlsSessionHandle> find_tls_handle(jlong id) {
    std::lock_guard<std::mutex> lock(g_tls_handles_mutex);
    auto it = g_tls_handles.find(id);
    if (it == g_tls_handles.end()) return nullptr;
    return it->second;
}

int connect_tcp_with_timeout(const std::string& host, int port, int timeout_ms) {
    if (host.empty() || port <= 0 || port > 65535) return -1;
    char port_str[16];
    std::snprintf(port_str, sizeof(port_str), "%d", port);

    struct addrinfo hints{};
    hints.ai_family = AF_UNSPEC;
    hints.ai_socktype = SOCK_STREAM;
    hints.ai_flags = AI_NUMERICHOST | AI_NUMERICSERV;

    struct addrinfo* res = nullptr;
    if (getaddrinfo(host.c_str(), port_str, &hints, &res) != 0) {
        hints.ai_flags = AI_NUMERICSERV;
        if (getaddrinfo(host.c_str(), port_str, &hints, &res) != 0) {
            return -1;
        }
    }

    int connected_fd = -1;
    for (struct addrinfo* rp = res; rp != nullptr; rp = rp->ai_next) {
        int fd = socket(rp->ai_family, rp->ai_socktype, rp->ai_protocol);
        if (fd < 0) continue;

        int flags = fcntl(fd, F_GETFL, 0);
        if (flags >= 0) {
            fcntl(fd, F_SETFL, flags | O_NONBLOCK);
        }

        int rc = connect(fd, rp->ai_addr, rp->ai_addrlen);
        if (rc < 0 && errno == EINPROGRESS) {
            struct pollfd pfd{};
            pfd.fd = fd;
            pfd.events = POLLOUT;
            int prc = poll(&pfd, 1, timeout_ms > 0 ? timeout_ms : 5000);
            if (prc > 0) {
                int so_err = 0;
                socklen_t err_len = sizeof(so_err);
                if (getsockopt(fd, SOL_SOCKET, SO_ERROR, &so_err, &err_len) == 0 && so_err == 0) {
                    rc = 0;
                }
            }
        }

        if (rc == 0) {
            if (flags >= 0) {
                fcntl(fd, F_SETFL, flags & ~O_NONBLOCK);
            }
            struct timeval tv{};
            const int rw_timeout = timeout_ms > 0 ? timeout_ms : 15000;
            tv.tv_sec = rw_timeout / 1000;
            tv.tv_usec = (rw_timeout % 1000) * 1000;
            setsockopt(fd, SOL_SOCKET, SO_RCVTIMEO, &tv, sizeof(tv));
            setsockopt(fd, SOL_SOCKET, SO_SNDTIMEO, &tv, sizeof(tv));
            connected_fd = fd;
            break;
        }
        close(fd);
    }

    freeaddrinfo(res);
    return connected_fd;
}

bool load_cert_and_key(SSL_CTX* ctx, const std::string& cert_pem, const std::string& key_pem) {
    if (cert_pem.empty() || key_pem.empty()) return false;
    BIO* cert_bio = BIO_new_mem_buf(cert_pem.data(), static_cast<int>(cert_pem.size()));
    BIO* key_bio = BIO_new_mem_buf(key_pem.data(), static_cast<int>(key_pem.size()));
    if (!cert_bio || !key_bio) {
        if (cert_bio) BIO_free(cert_bio);
        if (key_bio) BIO_free(key_bio);
        return false;
    }

    X509* cert = PEM_read_bio_X509(cert_bio, nullptr, nullptr, nullptr);
    EVP_PKEY* pkey = PEM_read_bio_PrivateKey(key_bio, nullptr, nullptr, nullptr);
    BIO_free(cert_bio);
    BIO_free(key_bio);

    bool ok = false;
    if (cert && pkey) {
        ok = SSL_CTX_use_certificate(ctx, cert) == 1 &&
             SSL_CTX_use_PrivateKey(ctx, pkey) == 1 &&
             SSL_CTX_check_private_key(ctx) == 1;
    }
    if (cert) X509_free(cert);
    if (pkey) EVP_PKEY_free(pkey);
    return ok;
}

} // namespace

extern "C" JNIEXPORT jobjectArray JNICALL
Java_com_krypttechnologies_mirrordeck_tv_NativeBridge_nativeGenerateSelfSignedCert(
    JNIEnv* env,
    jobject,
    jstring common_name_str,
    jint valid_days) {
    std::string cn = jstring_to_std(env, common_name_str);
    if (cn.empty()) cn = "Mirror Deck TV";
    const long days = valid_days > 0 ? static_cast<long>(valid_days) : 825L;

    EVP_PKEY_CTX* pctx = EVP_PKEY_CTX_new_id(EVP_PKEY_RSA, nullptr);
    if (!pctx) return nullptr;
    EVP_PKEY* pkey = nullptr;
    if (EVP_PKEY_keygen_init(pctx) <= 0 ||
        EVP_PKEY_CTX_set_rsa_keygen_bits(pctx, 2048) <= 0 ||
        EVP_PKEY_keygen(pctx, &pkey) <= 0) {
        EVP_PKEY_CTX_free(pctx);
        return nullptr;
    }
    EVP_PKEY_CTX_free(pctx);

    X509* x509 = X509_new();
    if (!x509) {
        EVP_PKEY_free(pkey);
        return nullptr;
    }

    X509_set_version(x509, 2); // v3

    uint8_t serial_bytes[8]{};
    RAND_bytes(serial_bytes, sizeof(serial_bytes));
    serial_bytes[0] &= 0x7F;
    if (serial_bytes[0] == 0) serial_bytes[0] = 1;
    BIGNUM* bn = BN_bin2bn(serial_bytes, sizeof(serial_bytes), nullptr);
    if (bn) {
        BN_to_ASN1_INTEGER(bn, X509_get_serialNumber(x509));
        BN_free(bn);
    } else {
        ASN1_INTEGER_set(X509_get_serialNumber(x509), 1);
    }

    X509_gmtime_adj(X509_getm_notBefore(x509), -300L);
    X509_gmtime_adj(X509_getm_notAfter(x509), days * 86400L);
    X509_set_pubkey(x509, pkey);

    X509_NAME* name = X509_get_subject_name(x509);
    X509_NAME_add_entry_by_txt(
        name,
        "CN",
        MBSTRING_UTF8,
        reinterpret_cast<const unsigned char*>(cn.c_str()),
        static_cast<int>(cn.size()),
        -1,
        0);
    X509_set_issuer_name(x509, name);

    if (X509_sign(x509, pkey, EVP_sha256()) <= 0) {
        X509_free(x509);
        EVP_PKEY_free(pkey);
        return nullptr;
    }

    BIO* cert_bio = BIO_new(BIO_s_mem());
    BIO* key_bio = BIO_new(BIO_s_mem());
    if (!cert_bio || !key_bio) {
        if (cert_bio) BIO_free(cert_bio);
        if (key_bio) BIO_free(key_bio);
        X509_free(x509);
        EVP_PKEY_free(pkey);
        return nullptr;
    }

    PEM_write_bio_X509(cert_bio, x509);
    PEM_write_bio_PKCS8PrivateKey(key_bio, pkey, nullptr, nullptr, 0, nullptr, nullptr);

    BUF_MEM* cert_buf = nullptr;
    BUF_MEM* key_buf = nullptr;
    BIO_get_mem_ptr(cert_bio, &cert_buf);
    BIO_get_mem_ptr(key_bio, &key_buf);
    std::string cert_pem(cert_buf ? cert_buf->data : "", cert_buf ? cert_buf->length : 0);
    std::string key_pem(key_buf ? key_buf->data : "", key_buf ? key_buf->length : 0);

    uint8_t digest[SHA256_DIGEST_LENGTH]{};
    unsigned int dlen = sizeof(digest);
    std::string fp_str;
    if (X509_digest(x509, EVP_sha256(), digest, &dlen) == 1 && dlen == SHA256_DIGEST_LENGTH) {
        char hex[4]{};
        for (unsigned int i = 0; i < dlen; ++i) {
            if (i > 0) fp_str.push_back(':');
            std::snprintf(hex, sizeof(hex), "%02X", digest[i]);
            fp_str.append(hex);
        }
    }

    BIO_free(cert_bio);
    BIO_free(key_bio);
    X509_free(x509);
    EVP_PKEY_free(pkey);

    jclass str_cls = env->FindClass("java/lang/String");
    jobjectArray result = env->NewObjectArray(3, str_cls, nullptr);
    if (!result) return nullptr;

    jstring jcert = env->NewStringUTF(cert_pem.c_str());
    jstring jkey = env->NewStringUTF(key_pem.c_str());
    jstring jfp = env->NewStringUTF(fp_str.c_str());
    env->SetObjectArrayElement(result, 0, jcert);
    env->SetObjectArrayElement(result, 1, jkey);
    env->SetObjectArrayElement(result, 2, jfp);
    env->DeleteLocalRef(jcert);
    env->DeleteLocalRef(jkey);
    env->DeleteLocalRef(jfp);
    env->DeleteLocalRef(str_cls);
    return result;
}

extern "C" JNIEXPORT jlong JNICALL
Java_com_krypttechnologies_mirrordeck_tv_NativeBridge_nativeTlsClientConnect(
    JNIEnv* env,
    jobject,
    jstring host_str,
    jint port,
    jstring cert_pem_str,
    jstring key_pem_str,
    jint timeout_ms) {
    const std::string host = jstring_to_std(env, host_str);
    const std::string cert_pem = jstring_to_std(env, cert_pem_str);
    const std::string key_pem = jstring_to_std(env, key_pem_str);

    int fd = connect_tcp_with_timeout(host, port, timeout_ms);
    if (fd < 0) return 0L;

    SSL_CTX* ctx = SSL_CTX_new(TLS_client_method());
    if (!ctx) {
        close(fd);
        return 0L;
    }

    SSL_CTX_set_min_proto_version(ctx, TLS1_3_VERSION);
    SSL_CTX_set_verify(ctx, SSL_VERIFY_NONE, nullptr);

    if (!cert_pem.empty() && !key_pem.empty() && !load_cert_and_key(ctx, cert_pem, key_pem)) {
        SSL_CTX_free(ctx);
        close(fd);
        return 0L;
    }

    SSL* ssl = SSL_new(ctx);
    if (!ssl) {
        SSL_CTX_free(ctx);
        close(fd);
        return 0L;
    }

    if (SSL_set_fd(ssl, fd) != 1 || SSL_connect(ssl) != 1) {
        SSL_free(ssl);
        SSL_CTX_free(ctx);
        close(fd);
        return 0L;
    }

    auto handle = std::make_shared<TlsSessionHandle>();
    handle->fd = fd;
    handle->ctx = ctx;
    handle->ssl = ssl;

    const jlong id = g_next_tls_handle.fetch_add(1);
    std::lock_guard<std::mutex> lock(g_tls_handles_mutex);
    g_tls_handles.emplace(id, std::move(handle));
    return id;
}

extern "C" JNIEXPORT jbyteArray JNICALL
Java_com_krypttechnologies_mirrordeck_tv_NativeBridge_nativeTlsExportKeyingMaterial(
    JNIEnv* env,
    jobject,
    jlong handle_id,
    jstring label_str,
    jint out_len) {
    if (out_len <= 0 || out_len > 4096) return nullptr;
    auto handle = find_tls_handle(handle_id);
    if (!handle) return nullptr;

    const std::string label = jstring_to_std(env, label_str);
    std::vector<uint8_t> out(static_cast<size_t>(out_len));
    int rc = 0;
    {
        std::lock_guard<std::mutex> io_lock(handle->io_mutex);
        if (!handle->ssl) return nullptr;
        rc = SSL_export_keying_material(
            handle->ssl,
            out.data(),
            out.size(),
            label.c_str(),
            label.size(),
            nullptr,
            0,
            0);
    }
    if (rc != 1) return nullptr;

    jbyteArray arr = env->NewByteArray(out_len);
    if (arr) {
        env->SetByteArrayRegion(arr, 0, out_len, reinterpret_cast<const jbyte*>(out.data()));
    }
    return arr;
}

extern "C" JNIEXPORT jint JNICALL
Java_com_krypttechnologies_mirrordeck_tv_NativeBridge_nativeTlsWrite(
    JNIEnv* env,
    jobject,
    jlong handle_id,
    jbyteArray data,
    jint offset,
    jint length) {
    if (!data || offset < 0 || length < 0) return -1;
    const jsize arr_len = env->GetArrayLength(data);
    if (offset + length > arr_len) return -1;
    if (length == 0) return 0;

    auto handle = find_tls_handle(handle_id);
    if (!handle) return -1;

    std::vector<uint8_t> buf(static_cast<size_t>(length));
    env->GetByteArrayRegion(data, offset, length, reinterpret_cast<jbyte*>(buf.data()));

    std::lock_guard<std::mutex> io_lock(handle->io_mutex);
    if (!handle->ssl) return -1;

    int sent = 0;
    while (sent < length) {
        int written = SSL_write(handle->ssl, buf.data() + sent, length - sent);
        if (written <= 0) {
            return -1;
        }
        sent += written;
    }
    return sent;
}

extern "C" JNIEXPORT jbyteArray JNICALL
Java_com_krypttechnologies_mirrordeck_tv_NativeBridge_nativeTlsReadExact(
    JNIEnv* env,
    jobject,
    jlong handle_id,
    jint length) {
    if (length < 0 || length > 1024 * 1024) return nullptr;
    auto handle = find_tls_handle(handle_id);
    if (!handle) return nullptr;

    std::vector<uint8_t> buf(static_cast<size_t>(length));
    {
        std::lock_guard<std::mutex> io_lock(handle->io_mutex);
        if (!handle->ssl) return nullptr;
        int received = 0;
        while (received < length) {
            int n = SSL_read(handle->ssl, buf.data() + received, length - received);
            if (n <= 0) {
                return nullptr;
            }
            received += n;
        }
    }

    jbyteArray arr = env->NewByteArray(length);
    if (arr && length > 0) {
        env->SetByteArrayRegion(arr, 0, length, reinterpret_cast<const jbyte*>(buf.data()));
    }
    return arr;
}

extern "C" JNIEXPORT void JNICALL
Java_com_krypttechnologies_mirrordeck_tv_NativeBridge_nativeTlsClose(
    JNIEnv*,
    jobject,
    jlong handle_id) {
    std::shared_ptr<TlsSessionHandle> handle;
    {
        std::lock_guard<std::mutex> lock(g_tls_handles_mutex);
        auto it = g_tls_handles.find(handle_id);
        if (it == g_tls_handles.end()) return;
        handle = std::move(it->second);
        g_tls_handles.erase(it);
    }

    if (!handle) return;
    std::lock_guard<std::mutex> io_lock(handle->io_mutex);
    if (handle->ssl) {
        SSL_shutdown(handle->ssl);
        SSL_free(handle->ssl);
        handle->ssl = nullptr;
    }
    if (handle->ctx) {
        SSL_CTX_free(handle->ctx);
        handle->ctx = nullptr;
    }
    if (handle->fd >= 0) {
        close(handle->fd);
        handle->fd = -1;
    }
}
