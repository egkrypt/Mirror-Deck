#include "socket_guard.h"

#include <winsock2.h>
#include <ws2tcpip.h>

extern "C" {
#include "mdnsd/mdnsd.h"
}

#include <climits>
#include <cstring>
#include <mutex>

namespace mirrordeck {
namespace {
std::mutex g_policy_mutex;
SocketBindPolicy g_policy;
} // namespace

void set_socket_bind_policy(const SocketBindPolicy& policy) {
    std::lock_guard lock(g_policy_mutex);
    g_policy = policy;
}

SocketBindPolicy get_socket_bind_policy() {
    std::lock_guard lock(g_policy_mutex);
    return g_policy;
}

} // namespace mirrordeck

// Link-time wrappers for UxPlay's socket creation and internal mDNS responder.
// Ensures:
// 1) SO_EXCLUSIVEADDRUSE is enforced on all UxPlay Windows sockets.
// 2) Loopback-only or explicit LAN IPv4 binding policy is respected.
// 3) UxPlay's internal mdnsd never emits multicast traffic (our DnsSdPublisher owns discovery).
extern "C" int __wrap_netutils_init_socket(unsigned short* port, int use_ipv6, int use_udp) {
    if (!port) {
        return -1;
    }

    const auto policy = mirrordeck::get_socket_bind_policy();

    // If an explicit IPv4 LAN address is configured, decline IPv6 wildcard listeners cleanly.
    if (use_ipv6 && !policy.explicit_ipv4.empty() && !policy.loopback_only) {
        return -1;
    }

    const int family = use_ipv6 ? AF_INET6 : AF_INET;
    const int type = use_udp ? SOCK_DGRAM : SOCK_STREAM;
    const int proto = use_udp ? IPPROTO_UDP : IPPROTO_TCP;

    const SOCKET s = socket(family, type, proto);
    if (s == INVALID_SOCKET) {
        return -1;
    }
    if (s > static_cast<SOCKET>(INT_MAX)) {
        closesocket(s);
        return -1;
    }

    const BOOL exclusive = TRUE;
    if (setsockopt(s, SOL_SOCKET, SO_EXCLUSIVEADDRUSE,
                   reinterpret_cast<const char*>(&exclusive), sizeof(exclusive)) != 0) {
        closesocket(s);
        return -1;
    }

    sockaddr_storage storage{};
    int addrlen = 0;

    if (use_ipv6) {
        auto& sin6 = reinterpret_cast<sockaddr_in6&>(storage);
        sin6.sin6_family = AF_INET6;
        sin6.sin6_addr = policy.loopback_only ? in6addr_loopback : in6addr_any;
        sin6.sin6_port = htons(*port);
        const DWORD v6only = 1;
        setsockopt(s, IPPROTO_IPV6, IPV6_V6ONLY, reinterpret_cast<const char*>(&v6only), sizeof(v6only));
        addrlen = sizeof(sin6);
    } else {
        auto& sin = reinterpret_cast<sockaddr_in&>(storage);
        sin.sin_family = AF_INET;
        sin.sin_port = htons(*port);
        if (policy.loopback_only) {
            sin.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
        } else if (!policy.explicit_ipv4.empty()) {
            if (inet_pton(AF_INET, policy.explicit_ipv4.c_str(), &sin.sin_addr) != 1) {
                closesocket(s);
                return -1;
            }
        } else {
            sin.sin_addr.s_addr = htonl(INADDR_ANY);
        }
        addrlen = sizeof(sin);
    }

    auto* sa = reinterpret_cast<sockaddr*>(&storage);
    if (bind(s, sa, addrlen) != 0 || getsockname(s, sa, &addrlen) != 0) {
        const int err = WSAGetLastError();
        closesocket(s);
        WSASetLastError(err);
        return -1;
    }

    *port = ntohs(use_ipv6 ? reinterpret_cast<sockaddr_in6&>(storage).sin6_port
                           : reinterpret_cast<sockaddr_in&>(storage).sin_port);
    return static_cast<int>(s);
}

extern "C" int __wrap_mdnsd_start(mdnsd_t*) { return 0; }
extern "C" void __wrap_mdnsd_announce(mdnsd_t*, uint32_t) {}
extern "C" void __wrap_mdnsd_goodbye(mdnsd_t*, const mdnsd_service_t*) {}
