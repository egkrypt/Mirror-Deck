// Standalone libFuzzer target for DNS-SD TXT record parser.
// Build with clang++ -fsanitize=fuzzer,address -std=c++20 fuzz_dnssd_txt.cpp dnssd_publisher.cpp
#include "discovery/dnssd_publisher.h"
#include <cstddef>
#include <cstdint>
#include <vector>

extern "C" int LLVMFuzzerTestOneInput(const uint8_t* data, size_t size) {
    std::vector<mirrordeck::TxtEntry> entries;
    (void)mirrordeck::parse_dnssd_txt_record(data, size, entries);
    return 0;
}
