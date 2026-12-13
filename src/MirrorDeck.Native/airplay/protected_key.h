// Mirror Deck changes to the UxPlay crypto.c key store, 2026-12-13. GPL-3.0.
#include <windows.h>
#include <wincrypt.h>

static int md_save_key(const char *path, EVP_PKEY *key) {
    unsigned char raw[32] = {0};
    size_t len = sizeof(raw);
    DATA_BLOB input = {sizeof(raw), raw}, output = {0};
    BOOL ok = EVP_PKEY_get_raw_private_key(key, raw, &len) == 1 && len == sizeof(raw) &&
        CryptProtectData(&input, NULL, NULL, NULL, NULL, CRYPTPROTECT_UI_FORBIDDEN, &output);
    SecureZeroMemory(raw, sizeof(raw));
    if (!ok) return 0;
    char tmp[MAX_PATH];
    int n = snprintf(tmp, sizeof(tmp), "%s.tmp", path);
    ok = 0;
    if (n > 0 && n < sizeof(tmp)) {
        FILE *out = fopen(tmp, "wb");
        if (out) {
            int complete = fwrite(output.pbData, 1, output.cbData, out) == output.cbData;
            if (fclose(out) == 0 && complete)
                ok = MoveFileExA(tmp, path, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH);
            if (!ok) DeleteFileA(tmp);
        }
    }
    LocalFree(output.pbData);
    return ok;
}

static EVP_PKEY *md_load_key(const char *path) {
    FILE *in = fopen(path, "rb");
    if (!in) return NULL;
    unsigned char data[4096];
    size_t n = fread(data, 1, sizeof(data), in);
    fclose(in);
    EVP_PKEY *key = NULL;
    if (n >= 11 && memcmp(data, "-----BEGIN ", 11) == 0) {
        BIO *bio = BIO_new_mem_buf(data, (int)n);
        if (bio) {
            key = PEM_read_bio_PrivateKey(bio, NULL, NULL, (void *)"");
            BIO_free(bio);
        }
        if (key && EVP_PKEY_base_id(key) != EVP_PKEY_ED25519) { EVP_PKEY_free(key); key = NULL; }
        if (key) md_save_key(path, key);
    } else {
        DATA_BLOB input = {(DWORD)n, data}, output = {0};
        if (CryptUnprotectData(&input, NULL, NULL, NULL, NULL, CRYPTPROTECT_UI_FORBIDDEN, &output)) {
            if (output.cbData == 32)
                key = EVP_PKEY_new_raw_private_key(EVP_PKEY_ED25519, NULL, output.pbData, output.cbData);
            SecureZeroMemory(output.pbData, output.cbData);
            LocalFree(output.pbData);
        }
    }
    SecureZeroMemory(data, sizeof(data));
    return key;
}
