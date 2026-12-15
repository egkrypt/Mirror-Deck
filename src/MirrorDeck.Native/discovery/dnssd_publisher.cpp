#include "dnssd_publisher.h"
#include "../common/log.h"

#include <winsock2.h>
#include <windows.h>
#include <ws2tcpip.h>
#include <iphlpapi.h>
#include <netioapi.h>
#include <windns.h>

#include <cstring>
#include <memory>

namespace mirrordeck {
namespace {

using ServiceRef = void*;
using RegisterCallback = void (WINAPI*)(ServiceRef, uint32_t, int32_t, const char*, const char*, const char*, void*);
using FnRegister = int32_t (WINAPI*)(ServiceRef*, uint32_t, uint32_t, const char*, const char*, const char*, const char*,
                                     uint16_t, uint16_t, const void*, RegisterCallback, void*);
using FnDeallocate = void (WINAPI*)(ServiceRef);
using FnSockFd = int (WINAPI*)(ServiceRef);
using FnProcessResult = int32_t (WINAPI*)(ServiceRef);

template <typename Fn>
Fn load_proc(HMODULE mod, const char* name) {
    return reinterpret_cast<Fn>(reinterpret_cast<void*>(GetProcAddress(mod, name)));
}

std::wstring utf8_to_wide(const std::string& s) {
    if (s.empty()) return {};
    int len = MultiByteToWideChar(CP_UTF8, 0, s.c_str(), static_cast<int>(s.size()), nullptr, 0);
    if (len <= 0) return {};
    std::wstring out(static_cast<size_t>(len), L'\0');
    MultiByteToWideChar(CP_UTF8, 0, s.c_str(), static_cast<int>(s.size()), out.data(), len);
    return out;
}

// The API may complete after our deadline. Both parties own the request,
// including the cancellation handle and a copy of the service instance.
struct WinDnsSync {
    HANDLE event = CreateEventW(nullptr, FALSE, FALSE, nullptr);
    std::atomic<DWORD> status{ERROR_TIMEOUT};
    DNS_SERVICE_REGISTER_REQUEST request{};
    DNS_SERVICE_CANCEL cancel{};
    ~WinDnsSync() {
        if (request.pServiceInstance) DnsServiceFreeInstance(request.pServiceInstance);
        if (event) CloseHandle(event);
    }
};

using DnsOperation = std::shared_ptr<WinDnsSync>;

void WINAPI win_dns_callback(DWORD status, void* context, DNS_SERVICE_INSTANCE* instance) {
    std::unique_ptr<DnsOperation> owner(static_cast<DnsOperation*>(context));
    auto& op = **owner;
    if (instance && instance != op.request.pServiceInstance) DnsServiceFreeInstance(instance);
    op.status.store(status);
    SetEvent(op.event);
}

bool apply_win_dnssd(DNS_SERVICE_INSTANCE* instance, bool add, DWORD* out_status) {
    auto op = std::make_shared<WinDnsSync>();
    auto& req = op->request;
    req.Version = DNS_QUERY_REQUEST_VERSION1;
    req.pServiceInstance = DnsServiceCopyInstance(instance);
    if (!op->event || !req.pServiceInstance) {
        if (out_status) *out_status = ERROR_NOT_ENOUGH_MEMORY;
        return false;
    }
    req.pRegisterCompletionCallback = win_dns_callback;
    auto* context = new DnsOperation(op);
    req.pQueryContext = context;
    DWORD status = add ? DnsServiceRegister(&req, &op->cancel) : DnsServiceDeRegister(&req, nullptr);
    if (status == DNS_REQUEST_PENDING) {
        if (WaitForSingleObject(op->event, 2400) == WAIT_OBJECT_0) {
            status = op->status.load();
        } else {
            if (add) DnsServiceRegisterCancel(&op->cancel);
            status = ERROR_TIMEOUT;
        }
    } else {
        delete context; // No asynchronous callback for an immediate failure.
    }
    if (out_status) *out_status = status;
    return status == ERROR_SUCCESS;
}

DNS_SERVICE_INSTANCE* construct_win_instance(const std::wstring& full_instance_name,
                                             const std::wstring& host_fqdn,
                                             uint16_t port,
                                             const std::vector<TxtEntry>& txt) {
    std::vector<std::wstring> keys_storage;
    std::vector<std::wstring> vals_storage;
    keys_storage.reserve(txt.size());
    vals_storage.reserve(txt.size());
    std::vector<PCWSTR> keys;
    std::vector<PCWSTR> vals;
    keys.reserve(txt.size());
    vals.reserve(txt.size());

    for (const auto& entry : txt) {
        keys_storage.push_back(utf8_to_wide(entry.key));
        vals_storage.push_back(utf8_to_wide(entry.value));
    }
    for (size_t i = 0; i < keys_storage.size(); ++i) {
        keys.push_back(keys_storage[i].c_str());
        vals.push_back(vals_storage[i].c_str());
    }

    return DnsServiceConstructInstance(
        full_instance_name.c_str(),
        host_fqdn.c_str(),
        nullptr, nullptr,
        port, 0, 0,
        static_cast<DWORD>(keys.size()),
        keys.empty() ? nullptr : keys.data(),
        vals.empty() ? nullptr : vals.data());
}

void WINAPI bonjour_reg_callback(ServiceRef, uint32_t, int32_t error, const char* name,
                                 const char* type, const char* domain, void* context) {
    if (context) {
        *static_cast<int32_t*>(context) = error;
    }
    if (error == 0) {
        MD_LOGI("Bonjour registered %s.%s%s", name ? name : "", type ? type : "", domain ? domain : "");
    } else {
        MD_LOGE("Bonjour registration callback error %d for %s.%s", error, name ? name : "", type ? type : "");
    }
}

void WINAPI ip_interface_changed_cb(void* ctx, PMIB_IPINTERFACE_ROW, MIB_NOTIFICATION_TYPE) {
    auto* self = static_cast<DnsSdPublisher*>(ctx);
    if (self && self->is_active()) {
        MD_LOGI("Network interface change detected while DNS-SD is active.");
    }
}

} // namespace

bool parse_dnssd_txt_record(const uint8_t* data, size_t len, std::vector<TxtEntry>& out_entries) {
    out_entries.clear();
    if (!data && len > 0) {
        return false;
    }
    size_t pos = 0;
    while (pos < len) {
        const size_t entry_len = data[pos++];
        if (entry_len > len - pos) {
            out_entries.clear();
            return false;
        }
        if (entry_len > 0) {
            const char* start = reinterpret_cast<const char*>(data + pos);
            const char* eq = static_cast<const char*>(std::memchr(start, '=', entry_len));
            TxtEntry entry;
            if (eq) {
                const size_t key_len = static_cast<size_t>(eq - start);
                if (key_len == 0) {
                    out_entries.clear();
                    return false;
                }
                entry.key.assign(start, key_len);
                entry.value.assign(eq + 1, entry_len - key_len - 1);
            } else {
                entry.key.assign(start, entry_len);
            }
            out_entries.push_back(std::move(entry));
        }
        pos += entry_len;
    }
    return true;
}

bool is_bonjour_service_running() {
    const SC_HANDLE manager = OpenSCManagerW(nullptr, nullptr, SC_MANAGER_CONNECT);
    if (!manager) {
        return false;
    }
    const SC_HANDLE service = OpenServiceW(manager, L"Bonjour Service", SERVICE_QUERY_STATUS);
    SERVICE_STATUS status{};
    const bool running = service && QueryServiceStatus(service, &status) &&
                         status.dwCurrentState == SERVICE_RUNNING;
    if (service) CloseServiceHandle(service);
    CloseServiceHandle(manager);
    return running;
}

DnsSdPublisher::DnsSdPublisher() = default;
DnsSdPublisher::~DnsSdPublisher() {
    stop();
}

bool DnsSdPublisher::start(const AirPlayServiceRecords& records, bool prefer_windows_dnssd, StatusCallback on_status) {
    stop();

    std::lock_guard lock(mutex_);
    current_records_ = records;
    prefer_windows_ = prefer_windows_dnssd;
    status_cb_ = std::move(on_status);
    stop_requested_.store(false, std::memory_order_release);

    std::string detail;
    bool ok = false;
    md_discovery_backend_t chosen = MD_DISCOVERY_NONE;

    if (!prefer_windows_dnssd && is_bonjour_service_running()) {
        if (start_bonjour(records, detail)) {
            ok = true;
            chosen = MD_DISCOVERY_BONJOUR;
        } else {
            MD_LOGW("Bonjour registration failed (%s); falling back to Windows DNS-SD.", detail.c_str());
        }
    }

    if (!ok) {
        if (start_windows_dnssd(records, detail)) {
            ok = true;
            chosen = MD_DISCOVERY_WINDOWS_DNSSD;
        }
    }

    backend_.store(chosen, std::memory_order_release);
    active_.store(ok, std::memory_order_release);

    if (ok) {
        start_interface_watch();
    }
    if (status_cb_) {
        status_cb_(chosen, ok, records.airplay_port, detail);
    }
    return ok;
}

void DnsSdPublisher::stop() {
    stop_requested_.store(true, std::memory_order_release);
    stop_interface_watch();

    std::lock_guard lock(mutex_);
    stop_bonjour();
    stop_windows_dnssd();
    const bool was_active = active_.exchange(false, std::memory_order_acq_rel);
    const auto prev_backend = backend_.exchange(MD_DISCOVERY_NONE, std::memory_order_acq_rel);
    if (was_active && status_cb_) {
        status_cb_(prev_backend, false, 0, "Discovery stopped.");
    }
}

bool DnsSdPublisher::start_bonjour(const AirPlayServiceRecords& records, std::string& detail) {
    HMODULE mod = LoadLibraryExW(L"dnssd.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (!mod) {
        detail = "Bonjour Service is running, but dnssd.dll could not be loaded from System32.";
        return false;
    }

    const auto fn_reg = load_proc<FnRegister>(mod, "DNSServiceRegister");
    const auto fn_dealloc = load_proc<FnDeallocate>(mod, "DNSServiceRefDeallocate");
    const auto fn_sockfd = load_proc<FnSockFd>(mod, "DNSServiceRefSockFD");
    const auto fn_process = load_proc<FnProcessResult>(mod, "DNSServiceProcessResult");
    if (!fn_reg || !fn_dealloc || !fn_sockfd || !fn_process) {
        FreeLibrary(mod);
        detail = "Bonjour dnssd.dll is missing required entry points.";
        return false;
    }

    ServiceRef ap_ref = nullptr;
    ServiceRef raop_ref = nullptr;
    bonjour_ap_result_ = ERROR_TIMEOUT;
    bonjour_raop_result_ = ERROR_TIMEOUT;

    int32_t err = fn_reg(
        &ap_ref, 0, 0,
        records.airplay_name.c_str(), "_airplay._tcp", nullptr, nullptr,
        htons(records.airplay_port),
        static_cast<uint16_t>(records.airplay_txt.size()),
        records.airplay_txt.empty() ? nullptr : records.airplay_txt.data(),
        bonjour_reg_callback, &bonjour_ap_result_);
    if (err != 0 || !ap_ref) {
        FreeLibrary(mod);
        detail = "Bonjour failed to register _airplay._tcp (code " + std::to_string(err) + ").";
        return false;
    }

    err = fn_reg(
        &raop_ref, 0, 0,
        records.raop_name.c_str(), "_raop._tcp", nullptr, nullptr,
        htons(records.raop_port),
        static_cast<uint16_t>(records.raop_txt.size()),
        records.raop_txt.empty() ? nullptr : records.raop_txt.data(),
        bonjour_reg_callback, &bonjour_raop_result_);
    if (err != 0 || !raop_ref) {
        fn_dealloc(ap_ref);
        FreeLibrary(mod);
        detail = "Bonjour failed to register _raop._tcp (code " + std::to_string(err) + ").";
        return false;
    }

    // Pump initial registration confirmation with bounded timeout
    auto wait_confirm = [&](ServiceRef ref, int32_t& cb_err) -> bool {
        const int fd = fn_sockfd(ref);
        if (fd < 0) return false;
        fd_set fds{};
        FD_ZERO(&fds);
        FD_SET(static_cast<SOCKET>(fd), &fds);
        timeval tv{ 1, 400000 };
        if (select(0, &fds, nullptr, nullptr, &tv) > 0) {
            const int32_t pr = fn_process(ref);
            return pr == 0 && cb_err == 0;
        }
        return false;
    };

    if (!wait_confirm(ap_ref, bonjour_ap_result_) || !wait_confirm(raop_ref, bonjour_raop_result_)) {
        fn_dealloc(raop_ref);
        fn_dealloc(ap_ref);
        FreeLibrary(mod);
        detail = "Bonjour did not confirm AirPlay/RAOP registration within timeout.";
        return false;
    }

    bonjour_module_ = mod;
    bonjour_airplay_ref_ = ap_ref;
    bonjour_raop_ref_ = raop_ref;
    bonjour_thread_ = std::thread(&DnsSdPublisher::bonjour_event_loop, this);
    detail = "Advertising _airplay._tcp and _raop._tcp via Apple Bonjour.";
    return true;
}

void DnsSdPublisher::bonjour_event_loop() {
    auto mod = static_cast<HMODULE>(bonjour_module_);
    if (!mod) return;
    const auto fn_sockfd = load_proc<FnSockFd>(mod, "DNSServiceRefSockFD");
    const auto fn_process = load_proc<FnProcessResult>(mod, "DNSServiceProcessResult");
    if (!fn_sockfd || !fn_process) return;

    while (!stop_requested_.load(std::memory_order_acquire)) {
        fd_set fds{};
        FD_ZERO(&fds);
        const int fd1 = bonjour_airplay_ref_ ? fn_sockfd(bonjour_airplay_ref_) : -1;
        const int fd2 = bonjour_raop_ref_ ? fn_sockfd(bonjour_raop_ref_) : -1;
        if (fd1 < 0 && fd2 < 0) break;
        if (fd1 >= 0) FD_SET(static_cast<SOCKET>(fd1), &fds);
        if (fd2 >= 0) FD_SET(static_cast<SOCKET>(fd2), &fds);

        timeval tv{ 0, 250000 }; // 250 ms
        const int ready = select(0, &fds, nullptr, nullptr, &tv);
        if (ready > 0) {
            if (fd1 >= 0 && FD_ISSET(static_cast<SOCKET>(fd1), &fds)) {
                if (fn_process(bonjour_airplay_ref_) != 0) break;
            }
            if (fd2 >= 0 && FD_ISSET(static_cast<SOCKET>(fd2), &fds)) {
                if (fn_process(bonjour_raop_ref_) != 0) break;
            }
        }
    }
}

void DnsSdPublisher::stop_bonjour() {
    if (bonjour_thread_.joinable()) {
        bonjour_thread_.join();
    }
    if (bonjour_module_) {
        auto mod = static_cast<HMODULE>(bonjour_module_);
        const auto fn_dealloc = load_proc<FnDeallocate>(mod, "DNSServiceRefDeallocate");
        if (fn_dealloc) {
            if (bonjour_raop_ref_) fn_dealloc(bonjour_raop_ref_);
            if (bonjour_airplay_ref_) fn_dealloc(bonjour_airplay_ref_);
        }
        bonjour_raop_ref_ = nullptr;
        bonjour_airplay_ref_ = nullptr;
        FreeLibrary(mod);
        bonjour_module_ = nullptr;
    }
}

bool DnsSdPublisher::start_windows_dnssd(const AirPlayServiceRecords& records, std::string& detail) {
    std::vector<TxtEntry> ap_txt;
    std::vector<TxtEntry> raop_txt;
    if (!parse_dnssd_txt_record(records.airplay_txt.data(), records.airplay_txt.size(), ap_txt) ||
        !parse_dnssd_txt_record(records.raop_txt.data(), records.raop_txt.size(), raop_txt)) {
        detail = "Failed to parse AirPlay/RAOP TXT payloads for Windows DNS-SD.";
        return false;
    }

    wchar_t hostname[MAX_COMPUTERNAME_LENGTH + 1]{};
    DWORD host_len = MAX_COMPUTERNAME_LENGTH + 1;
    if (!GetComputerNameW(hostname, &host_len)) {
        detail = "GetComputerNameW failed.";
        return false;
    }
    const std::wstring fqdn = std::wstring(hostname) + L".local";
    const std::wstring ap_inst_name = utf8_to_wide(records.airplay_name) + L"._airplay._tcp.local";
    const std::wstring raop_inst_name = utf8_to_wide(records.raop_name) + L"._raop._tcp.local";

    DNS_SERVICE_INSTANCE* ap_inst = construct_win_instance(ap_inst_name, fqdn, records.airplay_port, ap_txt);
    DNS_SERVICE_INSTANCE* raop_inst = construct_win_instance(raop_inst_name, fqdn, records.raop_port, raop_txt);
    if (!ap_inst || !raop_inst) {
        if (ap_inst) DnsServiceFreeInstance(ap_inst);
        if (raop_inst) DnsServiceFreeInstance(raop_inst);
        detail = "DnsServiceConstructInstance failed.";
        return false;
    }

    DWORD status = 0;
    if (!apply_win_dnssd(ap_inst, true, &status)) {
        DnsServiceFreeInstance(ap_inst);
        DnsServiceFreeInstance(raop_inst);
        detail = "Windows DNS-SD failed to register _airplay._tcp (error " + std::to_string(status) + ").";
        return false;
    }
    if (!apply_win_dnssd(raop_inst, true, &status)) {
        apply_win_dnssd(ap_inst, false, nullptr);
        DnsServiceFreeInstance(ap_inst);
        DnsServiceFreeInstance(raop_inst);
        detail = "Windows DNS-SD failed to register _raop._tcp (error " + std::to_string(status) + ").";
        return false;
    }

    win_airplay_instance_ = ap_inst;
    win_raop_instance_ = raop_inst;
    detail = "Advertising _airplay._tcp and _raop._tcp via Windows DNS-SD API.";
    MD_LOGI("%s", detail.c_str());
    return true;
}

void DnsSdPublisher::stop_windows_dnssd() {
    if (win_raop_instance_) {
        auto* inst = static_cast<DNS_SERVICE_INSTANCE*>(win_raop_instance_);
        apply_win_dnssd(inst, false, nullptr);
        DnsServiceFreeInstance(inst);
        win_raop_instance_ = nullptr;
    }
    if (win_airplay_instance_) {
        auto* inst = static_cast<DNS_SERVICE_INSTANCE*>(win_airplay_instance_);
        apply_win_dnssd(inst, false, nullptr);
        DnsServiceFreeInstance(inst);
        win_airplay_instance_ = nullptr;
    }
}

void DnsSdPublisher::start_interface_watch() {
    if (ip_notify_handle_) return;
    HANDLE handle = nullptr;
    if (NotifyIpInterfaceChange(AF_UNSPEC, ip_interface_changed_cb, this, FALSE, &handle) == NO_ERROR) {
        ip_notify_handle_ = handle;
    }
}

void DnsSdPublisher::stop_interface_watch() {
    if (ip_notify_handle_) {
        CancelMibChangeNotify2(ip_notify_handle_);
        ip_notify_handle_ = nullptr;
    }
}

} // namespace mirrordeck
