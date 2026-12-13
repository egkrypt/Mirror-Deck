#include <winsock2.h>
#include <windows.h>
#include <windns.h>

#include <cstdint>
#include <cstdio>
#include <memory>
#include <string>

namespace {
bool bonjour_running() {
    const auto manager = OpenSCManagerW(nullptr, nullptr, SC_MANAGER_CONNECT);
    if (!manager)
        return false;
    const auto service = OpenServiceW(manager, L"Bonjour Service", SERVICE_QUERY_STATUS);
    SERVICE_STATUS status{};
    const bool running = service && QueryServiceStatus(service, &status) && status.dwCurrentState == SERVICE_RUNNING;
    if (service)
        CloseServiceHandle(service);
    CloseServiceHandle(manager);
    return running;
}

struct RegistrationResult {
    HANDLE ready;
    DWORD status = ERROR_TIMEOUT;
};

void WINAPI completed(DWORD status, void* context, DNS_SERVICE_INSTANCE* instance) {
    if (instance)
        DnsServiceFreeInstance(instance);
    auto& result = *static_cast<RegistrationResult*>(context);
    result.status = status;
    SetEvent(result.ready);
}

bool apply_registration(DNS_SERVICE_INSTANCE* instance, bool add) {
    RegistrationResult result{CreateEventW(nullptr, FALSE, FALSE, nullptr)};
    if (!result.ready)
        return false;
    DNS_SERVICE_REGISTER_REQUEST request{};
    request.Version = DNS_QUERY_REQUEST_VERSION1;
    request.pServiceInstance = instance;
    request.pRegisterCompletionCallback = completed;
    request.pQueryContext = &result;
    auto status = add ? DnsServiceRegister(&request, nullptr) : DnsServiceDeRegister(&request, nullptr);
    if (status == DNS_REQUEST_PENDING) {
        if (WaitForSingleObject(result.ready, 5000) != WAIT_OBJECT_0) {
            std::fprintf(stderr, "Windows DNS-SD callback timed out.\n");
            ExitProcess(1);
        }
        status = result.status;
    }
    CloseHandle(result.ready);
    if (status != ERROR_SUCCESS)
        std::fprintf(stderr, "Windows DNS-SD %s error: %lu\n", add ? "registration" : "removal", status);
    return status == ERROR_SUCCESS;
}

bool run_windows_probe() {
    wchar_t hostname[MAX_COMPUTERNAME_LENGTH + 1]{};
    DWORD length = MAX_COMPUTERNAME_LENGTH + 1;
    if (!GetComputerNameW(hostname, &length))
        return false;
    const std::wstring fqdn = std::wstring(hostname) + L".local";
    PCWSTR keys[] = {L"probe"};
    PCWSTR values[] = {L"1"};
    const std::unique_ptr<DNS_SERVICE_INSTANCE, decltype(&DnsServiceFreeInstance)> instance(
        DnsServiceConstructInstance(L"MirrorDeck Phase 0._mirrordeck-probe._tcp.local", fqdn.c_str(),
            nullptr, nullptr, 47990, 0, 0, 1, keys, values), DnsServiceFreeInstance);
    if (!instance || !apply_registration(instance.get(), true))
        return false;
    std::puts("Windows DNS-SD registered MirrorDeck Phase 0._mirrordeck-probe._tcp.local.");
    std::puts("Press Enter to remove the service.");
    std::fflush(stdout);
    std::getchar();
    return apply_registration(instance.get(), false);
}

using ServiceRef = void*;
using RegisterCallback = void (WINAPI*)(ServiceRef, uint32_t, int32_t, const char*, const char*, const char*, void*);
using Register = int32_t (WINAPI*)(ServiceRef*, uint32_t, uint32_t, const char*, const char*, const char*, const char*,
    uint16_t, uint16_t, const void*, RegisterCallback, void*);
using Deallocate = void (WINAPI*)(ServiceRef);
using SockFd = int (WINAPI*)(ServiceRef);
using ProcessResult = int32_t (WINAPI*)(ServiceRef);

void WINAPI bonjour_completed(ServiceRef, uint32_t, int32_t error, const char* name,
    const char* type, const char* domain, void* context) {
    *static_cast<int32_t*>(context) = error;
    if (error == 0)
        std::printf("Bonjour registered %s.%s%s\n", name, type, domain);
}

bool run_bonjour_probe() {
    const auto module = LoadLibraryExW(L"dnssd.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (!module) {
        std::fputs("Bonjour is running but its native client library is unavailable.\n", stderr);
        return false;
    }
    const auto register_service = reinterpret_cast<Register>(GetProcAddress(module, "DNSServiceRegister"));
    const auto deallocate = reinterpret_cast<Deallocate>(GetProcAddress(module, "DNSServiceRefDeallocate"));
    const auto sockfd = reinterpret_cast<SockFd>(GetProcAddress(module, "DNSServiceRefSockFD"));
    const auto process_result = reinterpret_cast<ProcessResult>(GetProcAddress(module, "DNSServiceProcessResult"));
    if (!register_service || !deallocate || !sockfd || !process_result) {
        FreeLibrary(module);
        return false;
    }
    WSADATA winsock{};
    if (WSAStartup(MAKEWORD(2, 2), &winsock) != 0) {
        FreeLibrary(module);
        return false;
    }

    ServiceRef service{};
    int32_t result = ERROR_TIMEOUT;
    const char txt[] = {7, 'p', 'r', 'o', 'b', 'e', '=', '1'};
    const auto error = register_service(&service, 0, 0, "MirrorDeck Phase 0", "_mirrordeck-probe._tcp",
        nullptr, nullptr, htons(47990), sizeof(txt), txt, bonjour_completed, &result);
    if (error == 0) {
        fd_set sockets{};
        FD_SET(static_cast<SOCKET>(sockfd(service)), &sockets);
        timeval timeout{5, 0};
        if (select(0, &sockets, nullptr, nullptr, &timeout) > 0) {
            const auto processing = process_result(service);
            if (processing != 0)
                result = processing;
        }
    } else {
        result = error;
    }

    if (result == 0) {
        std::puts("Press Enter to remove the service.");
        std::fflush(stdout);
        std::getchar();
    } else {
        std::fprintf(stderr, "Bonjour registration failed: %d\n", result);
    }
    if (service)
        deallocate(service);
    WSACleanup();
    FreeLibrary(module);
    return result == 0;
}
} // namespace

int main() {
    return (bonjour_running() ? run_bonjour_probe() : run_windows_probe()) ? 0 : 1;
}
