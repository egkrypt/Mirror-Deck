cmake_minimum_required(VERSION 3.22.1)
project(mirrordeck_airplay LANGUAGES C CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_C_STANDARD 11)

get_filename_component(REPO_ROOT "${CMAKE_CURRENT_SOURCE_DIR}/../../../../../.." ABSOLUTE)
set(UXPLAY_LIB "${REPO_ROOT}/.deps/UxPlay/lib")
set(NATIVE_DEPS "${REPO_ROOT}/.deps/android-native")
set(OPENSSL_PREFIX "${NATIVE_DEPS}/install/${ANDROID_ABI}")
set(LIBPLIST_ROOT "${NATIVE_DEPS}/src/libplist-2.7.0")
set(ALAC_CODEC "${NATIVE_DEPS}/src/alac/codec")

if(NOT EXISTS "${UXPLAY_LIB}/raop.c")
    message(FATAL_ERROR "Pinned UxPlay not found at ${UXPLAY_LIB}. Run scripts/build-android-native-deps.sh first.")
endif()
if(NOT EXISTS "${OPENSSL_PREFIX}/lib/libcrypto.a" OR NOT EXISTS "${OPENSSL_PREFIX}/include/openssl/evp.h")
    message(FATAL_ERROR "OpenSSL 3.6.5 for ${ANDROID_ABI} not found at ${OPENSSL_PREFIX}. Run scripts/build-android-native-deps.sh first.")
endif()
if(NOT EXISTS "${LIBPLIST_ROOT}/src/plist.c")
    message(FATAL_ERROR "libplist 2.7.0 not found at ${LIBPLIST_ROOT}. Run scripts/build-android-native-deps.sh first.")
endif()
if(NOT EXISTS "${ALAC_CODEC}/ALACDecoder.cpp")
    message(FATAL_ERROR "Apple ALAC codec not found at ${ALAC_CODEC}. Run scripts/build-android-native-deps.sh first.")
endif()

# ---------------------------------------------------------------------------
# 1. Shared LGPL-2.1+ libplist-2.0 (relocatable shared library per LGPL)
# ---------------------------------------------------------------------------
add_library(plist-2.0 SHARED
    "${LIBPLIST_ROOT}/src/base64.c"
    "${LIBPLIST_ROOT}/src/bytearray.c"
    "${LIBPLIST_ROOT}/src/hashtable.c"
    "${LIBPLIST_ROOT}/src/ptrarray.c"
    "${LIBPLIST_ROOT}/src/time64.c"
    "${LIBPLIST_ROOT}/src/xplist.c"
    "${LIBPLIST_ROOT}/src/bplist.c"
    "${LIBPLIST_ROOT}/src/jsmn.c"
    "${LIBPLIST_ROOT}/src/jplist.c"
    "${LIBPLIST_ROOT}/src/oplist.c"
    "${LIBPLIST_ROOT}/src/out-default.c"
    "${LIBPLIST_ROOT}/src/out-plutil.c"
    "${LIBPLIST_ROOT}/src/out-limd.c"
    "${LIBPLIST_ROOT}/src/plist.c"
    "${LIBPLIST_ROOT}/libcnary/node.c"
    "${LIBPLIST_ROOT}/libcnary/node_list.c"
)
target_include_directories(plist-2.0 PUBLIC
    "${LIBPLIST_ROOT}/include"
    PRIVATE "${LIBPLIST_ROOT}"
    PRIVATE "${LIBPLIST_ROOT}/src"
    PRIVATE "${LIBPLIST_ROOT}/libcnary/include"
)
target_compile_definitions(plist-2.0 PRIVATE
    PACKAGE_VERSION="2.7.0"
    HAVE_STRNDUP=1
    HAVE_STRPTIME=1
    HAVE_TIMEGM=1
    HAVE_TM_TM_GMTOFF=1
    LIBPLIST_STATIC=0
)
target_compile_options(plist-2.0 PRIVATE
    -O2 -fPIC -Wno-unused-parameter -Wno-sign-compare -Wno-format
)

# ---------------------------------------------------------------------------
# 2. Static Apache-2.0 Apple ALAC decoder
# ---------------------------------------------------------------------------
add_library(alac_static STATIC
    "${ALAC_CODEC}/EndianPortable.c"
    "${ALAC_CODEC}/ALACBitUtilities.c"
    "${ALAC_CODEC}/ag_dec.c"
    "${ALAC_CODEC}/dp_dec.c"
    "${ALAC_CODEC}/matrix_dec.c"
    "${ALAC_CODEC}/ALACDecoder.cpp"
)
target_include_directories(alac_static PUBLIC "${ALAC_CODEC}")
target_compile_options(alac_static PRIVATE -O2 -fPIC -Wno-unused-parameter -Wno-sign-compare)

# ---------------------------------------------------------------------------
# 3. Static UxPlay 1.74 core libraries (keeping .deps/UxPlay untouched)
# ---------------------------------------------------------------------------
set(UXPLAY_COMMON_DEFS
    STANDALONE
    __STDC_CONSTANT_MACROS
    __STDC_LIMIT_MACROS
    TARGET_POSIX
    _LINUX
    NOHOLD
    PLIST_210
    PLIST_230
    OPENSSL_API_COMPAT=0x10101000L
    _REENTRANT
    _FILE_OFFSET_BITS=64
)

file(GLOB UXPLAY_LLHTTP_SRCS CONFIGURE_DEPENDS "${UXPLAY_LIB}/llhttp/*.c")
add_library(uxplay_llhttp STATIC ${UXPLAY_LLHTTP_SRCS})
target_include_directories(uxplay_llhttp PUBLIC "${UXPLAY_LIB}/llhttp")
target_compile_options(uxplay_llhttp PRIVATE -O2 -fPIC -Wno-unused-parameter)

file(GLOB UXPLAY_PLAYFAIR_SRCS CONFIGURE_DEPENDS "${UXPLAY_LIB}/playfair/*.c")
add_library(uxplay_playfair STATIC ${UXPLAY_PLAYFAIR_SRCS})
target_include_directories(uxplay_playfair PUBLIC "${UXPLAY_LIB}/playfair")
target_compile_options(uxplay_playfair PRIVATE -O2 -fPIC -Wno-unused-parameter)

file(GLOB UXPLAY_FAIRPLAY_V2_SRCS CONFIGURE_DEPENDS "${UXPLAY_LIB}/fairplay_v2/*.c")
add_library(uxplay_fairplay_v2 STATIC ${UXPLAY_FAIRPLAY_V2_SRCS})
target_include_directories(uxplay_fairplay_v2 PUBLIC "${UXPLAY_LIB}/fairplay_v2" PRIVATE "${OPENSSL_PREFIX}/include")
target_compile_definitions(uxplay_fairplay_v2 PRIVATE ${UXPLAY_COMMON_DEFS})
target_compile_options(uxplay_fairplay_v2 PRIVATE -O2 -fPIC -Wno-unused-parameter)

file(GLOB UXPLAY_MDNSD_SRCS CONFIGURE_DEPENDS "${UXPLAY_LIB}/mdnsd/*.c")
add_library(uxplay_mdnsd STATIC ${UXPLAY_MDNSD_SRCS})
target_include_directories(uxplay_mdnsd PUBLIC "${UXPLAY_LIB}/mdnsd" PRIVATE "${UXPLAY_LIB}")
target_compile_definitions(uxplay_mdnsd PRIVATE ${UXPLAY_COMMON_DEFS})
target_compile_options(uxplay_mdnsd PRIVATE -O2 -fPIC -Wno-unused-parameter)

# Generate Keystore-backed Ed25519 key storage copy of crypto.c in build dir
set(CRYPTO_C "${UXPLAY_LIB}/crypto.c")
set_property(DIRECTORY APPEND PROPERTY CMAKE_CONFIGURE_DEPENDS "${CRYPTO_C}")
file(READ "${CRYPTO_C}" CRYPTO_SRC)
string(FIND "${CRYPTO_SRC}" "ed25519_key_t *ed25519_key_generate(" KEYGEN_BEGIN)
string(FIND "${CRYPTO_SRC}" "ed25519_key_t *ed25519_key_from_raw(" KEYGEN_END)
if(KEYGEN_BEGIN LESS 0 OR KEYGEN_END LESS KEYGEN_BEGIN)
    message(FATAL_ERROR "Unexpected UxPlay crypto.c layout")
endif()
string(SUBSTRING "${CRYPTO_SRC}" 0 ${KEYGEN_BEGIN} CRYPTO_PREFIX)
string(SUBSTRING "${CRYPTO_SRC}" ${KEYGEN_END} -1 CRYPTO_SUFFIX)
set(CRYPTO_REPLACEMENT [=[
#include "android_key_bridge.h"
ed25519_key_t *ed25519_key_generate(const char *device_id, const char *keyfile, int *result) {
    (void)device_id;
    *result = 0;
    ed25519_key_t *key = calloc(1, sizeof(*key));
    if (!key) handle_error(__func__);
    if (keyfile && *keyfile) key->pkey = md_android_load_key(keyfile);
    if (!key->pkey) {
        EVP_PKEY_CTX *pctx = EVP_PKEY_CTX_new_id(EVP_PKEY_ED25519, NULL);
        if (!pctx || EVP_PKEY_keygen_init(pctx) <= 0 || EVP_PKEY_keygen(pctx, &key->pkey) <= 0) {
            if (pctx) EVP_PKEY_CTX_free(pctx);
            handle_error(__func__);
        }
        EVP_PKEY_CTX_free(pctx);
        if (keyfile && *keyfile) *result = md_android_save_key(keyfile, key->pkey);
    }
    return key;
}
]=])
set(PROTECTED_CRYPTO_C "${CMAKE_CURRENT_BINARY_DIR}/protected_crypto.c")
file(CONFIGURE OUTPUT "${PROTECTED_CRYPTO_C}" CONTENT "${CRYPTO_PREFIX}${CRYPTO_REPLACEMENT}\n${CRYPTO_SUFFIX}" @ONLY)

file(GLOB UXPLAY_CORE_SRCS CONFIGURE_DEPENDS "${UXPLAY_LIB}/*.c")
list(REMOVE_ITEM UXPLAY_CORE_SRCS "${UXPLAY_LIB}/crypto.c")
add_library(uxplay_airplay STATIC
    ${UXPLAY_CORE_SRCS}
    "${PROTECTED_CRYPTO_C}"
)
target_include_directories(uxplay_airplay PRIVATE
    "${UXPLAY_LIB}"
    "${UXPLAY_LIB}/playfair"
    "${UXPLAY_LIB}/fairplay_v2"
    "${UXPLAY_LIB}/llhttp"
    "${UXPLAY_LIB}/mdnsd"
    "${LIBPLIST_ROOT}/include"
    "${OPENSSL_PREFIX}/include"
    "${CMAKE_CURRENT_SOURCE_DIR}"
)
target_compile_definitions(uxplay_airplay PRIVATE ${UXPLAY_COMMON_DEFS})
target_compile_options(uxplay_airplay PRIVATE -O2 -fPIC -Wno-unused-parameter -Wno-sign-compare)

# ---------------------------------------------------------------------------
# 4. Shared JNI bridge library libmirrordeck_airplay.so
# ---------------------------------------------------------------------------
add_library(mirrordeck_airplay SHARED
    socket_guard_android.cpp
    android_key_bridge.cpp
    airplay_bridge.cpp
    alac_decoder_jni.cpp
    airplay_jni.cpp
    tls_crypto_jni.cpp
)

target_include_directories(mirrordeck_airplay PRIVATE
    "${CMAKE_CURRENT_SOURCE_DIR}"
    "${UXPLAY_LIB}"
    "${UXPLAY_LIB}/mdnsd"
    "${OPENSSL_PREFIX}/include"
    "${LIBPLIST_ROOT}/include"
    "${ALAC_CODEC}"
)

target_compile_definitions(mirrordeck_airplay PRIVATE
    _FORTIFY_SOURCE=2
    MIRRORDECK_TV_VERSION="1.2.0-beta.2"
    OPENSSL_API_COMPAT=0x10101000L
)

target_compile_options(mirrordeck_airplay PRIVATE
    -Wall
    -Wextra
    -Wno-unused-parameter
    -fstack-protector-strong
)

target_link_options(mirrordeck_airplay PRIVATE
    -Wl,--wrap=netutils_init_socket
    -Wl,--wrap=mdnsd_start
    -Wl,--wrap=mdnsd_announce
    -Wl,--wrap=mdnsd_goodbye
)

find_library(log-lib log REQUIRED)
target_link_libraries(mirrordeck_airplay PRIVATE
    uxplay_airplay
    uxplay_playfair
    uxplay_fairplay_v2
    uxplay_llhttp
    uxplay_mdnsd
    plist-2.0
    alac_static
    "${OPENSSL_PREFIX}/lib/libcrypto.a"
    "${OPENSSL_PREFIX}/lib/libssl.a"
    ${log-lib}
)
