#pragma once

#include <string>

namespace mirrordeck::android {

struct AndroidSocketBindPolicy {
    bool loopback_only = false;
    std::string explicit_ipv4;
    bool enable_internal_mdnsd = false;
};

void set_socket_bind_policy(const AndroidSocketBindPolicy& policy);
AndroidSocketBindPolicy get_socket_bind_policy();

} // namespace mirrordeck::android
