#include "socket_guard_android.h"

#include <arpa/inet.h>
#include <netinet/in.h>
#include <sys/socket.h>
#include <unistd.h>

extern "C" {
#include "mdnsd/mdnsd.h"
int __real_mdnsd_start(mdnsd_t* mdnsd);
void __real_mdnsd_announce(mdnsd_t* mdnsd, uint32_t ttl);
void __real_mdnsd_goodbye(mdnsd_t* mdnsd, const mdnsd_service_t* service);
}

#include <cerrno>
#include <cstring>
#include <mutex>

namespace mirrordeck::android {
namespace {
std::mutex g_policy_mutex;
AndroidSocketBindPolicy g_policy{};
} // namespace

void set_socket_bind_policy(const AndroidSocketBindPolicy& policy) {
    std::lock_guard<std::mutex> lock(g_policy_mutex);
    g_policy = policy;
}

AndroidSocketBindPolicy get_socket_bind_policy() {
    std::lock_guard<std::mutex> lock(g_policy_mutex);
    return g_policy;
}

} // namespace mirrordeck::android

extern "C" int __wrap_netutils_init_socket(unsigned short* port, int use_ipv6, int use_udp) {
    if (!port) {
        return -1;
    }

    const auto policy = mirrordeck::android::get_socket_bind_policy();
    // The receiver must never fall back to listening on all interfaces.
    if (!policy.loopback_only && (policy.explicit_ipv4.empty() || use_ipv6)) {
        return -1;
    }

    const int family = use_ipv6 ? AF_INET6 : AF_INET;
    const int type = use_udp ? SOCK_DGRAM : SOCK_STREAM;
    const int proto = use_udp ? IPPROTO_UDP : IPPROTO_TCP;

    const int fd = ::socket(family, type | SOCK_CLOEXEC, proto);
    if (fd < 0) {
        return -1;
    }

    const int reuse = 1;
    ::setsockopt(fd, SOL_SOCKET, SO_REUSEADDR, &reuse, sizeof(reuse));

    sockaddr_storage storage{};
    socklen_t addrlen = 0;

    if (use_ipv6) {
        auto& sin6 = reinterpret_cast<sockaddr_in6&>(storage);
        sin6.sin6_family = AF_INET6;
        sin6.sin6_addr = policy.loopback_only ? in6addr_loopback : in6addr_any;
        sin6.sin6_port = htons(*port);
        const int v6only = 1;
        ::setsockopt(fd, IPPROTO_IPV6, IPV6_V6ONLY, &v6only, sizeof(v6only));
        addrlen = sizeof(sin6);
    } else {
        auto& sin = reinterpret_cast<sockaddr_in&>(storage);
        sin.sin_family = AF_INET;
        sin.sin_port = htons(*port);
        if (policy.loopback_only) {
            sin.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
        } else if (!policy.explicit_ipv4.empty()) {
            if (::inet_pton(AF_INET, policy.explicit_ipv4.c_str(), &sin.sin_addr) != 1) {
                ::close(fd);
                return -1;
            }
        } else {
            sin.sin_addr.s_addr = htonl(INADDR_ANY);
        }
        addrlen = sizeof(sin);
    }

    auto* sa = reinterpret_cast<sockaddr*>(&storage);
    if (::bind(fd, sa, addrlen) != 0 || ::getsockname(fd, sa, &addrlen) != 0) {
        const int saved_errno = errno;
        ::close(fd);
        errno = saved_errno;
        return -1;
    }

    *port = ntohs(use_ipv6 ? reinterpret_cast<sockaddr_in6&>(storage).sin6_port
                           : reinterpret_cast<sockaddr_in&>(storage).sin_port);
    return fd;
}

extern "C" int __wrap_mdnsd_start(mdnsd_t* mdnsd) {
    if (!mirrordeck::android::get_socket_bind_policy().enable_internal_mdnsd) {
        return 0;
    }
    return __real_mdnsd_start(mdnsd);
}

extern "C" void __wrap_mdnsd_announce(mdnsd_t* mdnsd, uint32_t ttl) {
    if (!mirrordeck::android::get_socket_bind_policy().enable_internal_mdnsd) {
        return;
    }
    __real_mdnsd_announce(mdnsd, ttl);
}

extern "C" void __wrap_mdnsd_goodbye(mdnsd_t* mdnsd, const mdnsd_service_t* service) {
    if (!mirrordeck::android::get_socket_bind_policy().enable_internal_mdnsd) {
        return;
    }
    __real_mdnsd_goodbye(mdnsd, service);
}
