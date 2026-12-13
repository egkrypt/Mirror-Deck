#include <winsock2.h>
#include <ws2tcpip.h>
#include <plist/plist.h>

#include "raop.h"
extern "C" {
#include "mdnsd/mdnsd.h"
#include "utils.h"
}

#include <array>
#include <charconv>
#include <climits>
#include <cstdlib>
#include <cstdio>
#include <memory>
#include <stdexcept>
#include <string>
#include <string_view>

// These link-time overrides belong to the test executable. All UxPlay listeners
// bind to loopback and UxPlay builds its real TXT payloads without multicast traffic.
extern "C" int __wrap_netutils_init_socket(unsigned short* port, int ipv6, int udp) {
    const int family = ipv6 ? AF_INET6 : AF_INET;
    const auto socket_handle = socket(family, udp ? SOCK_DGRAM : SOCK_STREAM, udp ? IPPROTO_UDP : IPPROTO_TCP);
    if (socket_handle == INVALID_SOCKET)
        return -1;
    if (socket_handle > INT_MAX) {
        closesocket(socket_handle);
        return -1;
    }

    const BOOL exclusive = TRUE;
    if (setsockopt(socket_handle, SOL_SOCKET, SO_EXCLUSIVEADDRUSE, reinterpret_cast<const char*>(&exclusive), sizeof(exclusive)) != 0) {
        closesocket(socket_handle);
        return -1;
    }

    sockaddr_storage address{};
    int length = 0;
    if (ipv6) {
        auto& local = reinterpret_cast<sockaddr_in6&>(address);
        local.sin6_family = AF_INET6;
        local.sin6_addr = in6addr_loopback;
        local.sin6_port = htons(*port);
        length = sizeof(local);
    } else {
        auto& local = reinterpret_cast<sockaddr_in&>(address);
        local.sin_family = AF_INET;
        local.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
        local.sin_port = htons(*port);
        length = sizeof(local);
    }
    auto* endpoint = reinterpret_cast<sockaddr*>(&address);
    if (bind(socket_handle, endpoint, length) != 0 || getsockname(socket_handle, endpoint, &length) != 0) {
        const auto error = WSAGetLastError();
        closesocket(socket_handle);
        WSASetLastError(error);
        return -1;
    }
    *port = ntohs(ipv6 ? reinterpret_cast<const sockaddr_in6&>(address).sin6_port
                      : reinterpret_cast<const sockaddr_in&>(address).sin_port);
    return static_cast<int>(socket_handle);
}

extern "C" int __wrap_mdnsd_start(mdnsd_t*) { return 0; }
extern "C" void __wrap_mdnsd_announce(mdnsd_t*, uint32_t) {}
extern "C" void __wrap_mdnsd_goodbye(mdnsd_t*, const mdnsd_service_t*) {}

namespace {
constexpr std::string_view DeviceId = "02:00:00:00:00:01";
constexpr int Width = 1920;
constexpr int Height = 1080;
constexpr int MaxFps = 60;

void require(bool condition, const char* message) {
    if (!condition)
        throw std::runtime_error(message);
}

std::string_view find_txt(std::string_view record, std::string_view key) {
    while (!record.empty()) {
        const auto entry_size = static_cast<unsigned char>(record.front());
        record.remove_prefix(1);
        require(entry_size <= record.size(), "Malformed DNS-SD TXT entry.");
        const auto entry = record.substr(0, entry_size);
        const auto equals = entry.find('=');
        if (equals != std::string_view::npos && entry.substr(0, equals) == key)
            return entry.substr(equals + 1);
        record.remove_prefix(entry_size);
    }
    return {};
}

std::string query_info(unsigned short port) {
    struct ClientSocket {
        SOCKET handle = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
        ~ClientSocket() { if (handle != INVALID_SOCKET) closesocket(handle); }
    } client;
    require(client.handle != INVALID_SOCKET, "Could not create loopback client.");
    sockaddr_in address{};
    address.sin_family = AF_INET;
    address.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
    address.sin_port = htons(port);
    require(connect(client.handle, reinterpret_cast<sockaddr*>(&address), sizeof(address)) == 0,
        "Could not connect to the UxPlay loopback listener.");

    const DWORD timeout = 3000;
    require(setsockopt(client.handle, SOL_SOCKET, SO_RCVTIMEO, reinterpret_cast<const char*>(&timeout), sizeof(timeout)) == 0,
        "Could not set loopback response timeout.");
    std::string_view request = "GET /info RTSP/1.0\r\nCSeq: 1\r\nUser-Agent: MirrorDeck-Loopback\r\n\r\n";
    while (!request.empty()) {
        const int count = send(client.handle, request.data(), static_cast<int>(request.size()), 0);
        require(count > 0, "Could not send loopback /info request.");
        request.remove_prefix(count);
    }

    constexpr size_t MaxResponse = 64 * 1024;
    std::string response;
    std::array<char, 4096> buffer{};
    while (response.size() < MaxResponse) {
        const auto count = recv(client.handle, buffer.data(), static_cast<int>(buffer.size()), 0);
        require(count > 0, "The loopback /info response was incomplete.");
        response.append(buffer.data(), count);
        const auto separator = response.find("\r\n\r\n");
        if (separator == std::string::npos)
            continue;

        require(response.starts_with("RTSP/1.0 200 "), "UxPlay did not return RTSP success for /info.");
        constexpr std::string_view Header = "\r\nContent-Length: ";
        const auto length_header = response.find(Header);
        require(length_header < separator, "The /info response omitted Content-Length.");
        const auto number = length_header + Header.size();
        const auto number_end = response.find("\r\n", number);
        size_t length = 0;
        const auto parsed = std::from_chars(response.data() + number, response.data() + number_end, length);
        require(parsed.ec == std::errc{} && parsed.ptr == response.data() + number_end && length <= MaxResponse,
            "Invalid /info content length.");
        const auto body = separator + 4;
        if (response.size() - body >= length)
            return response.substr(body, length);
    }
    throw std::runtime_error("The loopback /info response exceeded the probe limit.");
}

uint64_t plist_uint(plist_t dict, const char* key) {
    const auto node = plist_dict_get_item(dict, key);
    require(node && plist_get_node_type(node) == PLIST_UINT, "A display capability was missing from /info.");
    uint64_t value = 0;
    plist_get_uint_val(node, &value);
    return value;
}
} // namespace

int test_loopback_info(raop_t* receiver) {
    try {
        constexpr char Name[] = "MirrorDeck Loopback";
        constexpr char Address[] = {0x02, 0, 0, 0, 0, 1};
        int error = 0;
        const std::unique_ptr<dnssd_t, decltype(&dnssd_destroy)> records(
            dnssd_init(Name, sizeof(Name) - 1, Address, sizeof(Address), 1, &error), dnssd_destroy);
        require(static_cast<bool>(records), "Could not initialize UxPlay discovery records.");
        raop_set_dnssd(receiver, records.get());
        raop_set_plist(receiver, "width", Width);
        raop_set_plist(receiver, "height", Height);
        raop_set_plist(receiver, "maxFPS", MaxFps);
        raop_set_plist(receiver, "pin", 0);

        unsigned short port = 0;
        require(raop_start_httpd(receiver, &port) == 1 && port != 0, "Could not start the UxPlay loopback listener.");
        struct ListenerScope {
            raop_t* receiver;
            ~ListenerScope() { raop_stop_httpd(receiver); }
        } listener{receiver};
        raop_set_port(receiver, port);
        require(dnssd_register_airplay(records.get(), port) == 0 && dnssd_register_raop(records.get(), port) == 0,
            "Could not build UxPlay discovery records.");

        int airplay_length = 0;
        int raop_length = 0;
        const auto airplay_data = dnssd_get_airplay_txt(records.get(), &airplay_length);
        const auto raop_data = dnssd_get_raop_txt(records.get(), &raop_length);
        const std::string_view airplay(airplay_data, airplay_length);
        const std::string_view raop(raop_data, raop_length);
        const auto key = find_txt(airplay, "pk");
        require(find_txt(airplay, "deviceid") == DeviceId && key.size() == 64 && key == find_txt(raop, "pk") &&
            !find_txt(airplay, "features").empty() && find_txt(airplay, "features") == find_txt(raop, "ft") &&
            find_txt(airplay, "pw") == "true" && find_txt(raop, "pw") == "true", "UxPlay TXT records did not match.");

        const auto response = query_info(port);
        plist_t decoded = nullptr;
        require(plist_from_memory(response.data(), static_cast<uint32_t>(response.size()), &decoded, nullptr) == PLIST_ERR_SUCCESS,
            "UxPlay /info did not contain a valid plist.");
        const std::unique_ptr<void, decltype(&plist_free)> info(decoded, plist_free);
        uint64_t public_key_length = 0;
        const auto public_key = plist_get_data_ptr(plist_dict_get_item(info.get(), "pk"), &public_key_length);
        require(public_key && public_key_length == 32, "The /info response was missing its public key.");
        const std::unique_ptr<char, decltype(&std::free)> response_key(
            utils_hex_to_string(reinterpret_cast<const unsigned char*>(public_key), static_cast<int>(public_key_length)), std::free);
        const auto device_id = plist_get_string_ptr(plist_dict_get_item(info.get(), "deviceID"), nullptr);
        require(response_key && key == response_key.get() && device_id && DeviceId == device_id &&
            plist_uint(info.get(), "features") == dnssd_get_airplay_features(records.get()),
            "The /info identity or features did not match the discovery records.");
        const auto displays = plist_dict_get_item(info.get(), "displays");
        const auto display = plist_array_get_item(displays, 0);
        require(display && plist_uint(display, "width") == Width && plist_uint(display, "height") == Height &&
            plist_uint(display, "maxFPS") == MaxFps, "Returned display capabilities did not match the probe settings.");
        std::printf("UxPlay /info passed on 127.0.0.1:%u with %dx%d at %d fps.\n", port, Width, Height, MaxFps);
        std::puts("AirPlay and RAOP TXT payloads agree on pairing and features. Multicast was suppressed.");
        return 0;
    } catch (const std::exception& error) {
        std::fprintf(stderr, "%s\n", error.what());
        return 1;
    }
}
