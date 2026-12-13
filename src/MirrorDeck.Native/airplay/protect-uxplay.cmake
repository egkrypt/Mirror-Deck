# Generate a private copy so the pinned upstream checkout stays unmodified.
set(crypto "${UXPLAY_LIB}/crypto.c")
set_property(DIRECTORY APPEND PROPERTY CMAKE_CONFIGURE_DEPENDS "${crypto}")
file(READ "${crypto}" source)
string(FIND "${source}" "ed25519_key_t *ed25519_key_generate(" begin)
string(FIND "${source}" "ed25519_key_t *ed25519_key_from_raw(" end)
if(begin LESS 0 OR end LESS begin)
    message(FATAL_ERROR "Unexpected UxPlay crypto.c")
endif()
string(SUBSTRING "${source}" 0 ${begin} prefix)
string(SUBSTRING "${source}" ${end} -1 suffix)
set(replacement [=[
#include "protected_key.h"
ed25519_key_t *ed25519_key_generate(const char *device_id, const char *keyfile, int *result) {
    *result = 0;
    ed25519_key_t *key = calloc(1, sizeof(*key));
    if (!key) handle_error(__func__);
    if (keyfile && *keyfile) key->pkey = md_load_key(keyfile);
    if (!key->pkey) {
        key->pkey = EVP_PKEY_Q_keygen(NULL, NULL, "ED25519");
        if (!key->pkey) handle_error(__func__);
        if (keyfile && *keyfile) *result = md_save_key(keyfile, key->pkey);
    }
    return key;
}
]=])
set(output "${CMAKE_CURRENT_BINARY_DIR}/protected_crypto.c")
file(CONFIGURE OUTPUT "${output}" CONTENT "${prefix}${replacement}\n${suffix}" @ONLY)
set_source_files_properties("${crypto}" TARGET_DIRECTORY airplay PROPERTIES HEADER_FILE_ONLY TRUE)
target_sources(airplay PRIVATE "${output}")
target_include_directories(airplay PRIVATE "${UXPLAY_LIB}" "${CMAKE_CURRENT_SOURCE_DIR}/airplay")
target_link_libraries(airplay crypt32)
