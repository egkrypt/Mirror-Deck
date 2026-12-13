#pragma once

#include <string>

namespace mirrordeck {

struct SocketBindPolicy {
    bool loopback_only = false;
    std::string explicit_ipv4; // Empty = bind LAN-appropriate address (or INADDR_ANY on multi-LAN hosts)
};

void set_socket_bind_policy(const SocketBindPolicy& policy);
SocketBindPolicy get_socket_bind_policy();

} // namespace mirrordeck
