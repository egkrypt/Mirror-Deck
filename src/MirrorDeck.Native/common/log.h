#pragma once

#include "../include/mirrordeck.h"

#include <cstdarg>
#include <cstdio>
#include <mutex>
#include <string>

namespace mirrordeck {

class Logger {
public:
    static Logger& instance() {
        static Logger logger;
        return logger;
    }

    void set_callback(void (*fn)(void*, int32_t, const char*), void* ctx) {
        std::lock_guard lock(mutex_);
        callback_ = fn;
        ctx_ = ctx;
    }

    void logf(md_log_level_t level, const char* fmt, ...) noexcept {
        char buffer[1024];
        va_list args;
        va_start(args, fmt);
        std::vsnprintf(buffer, sizeof(buffer), fmt, args);
        va_end(args);

        void (*fn)(void*, int32_t, const char*) = nullptr;
        void* ctx = nullptr;
        {
            std::lock_guard lock(mutex_);
            fn = callback_;
            ctx = ctx_;
        }
        if (fn) {
            fn(ctx, static_cast<int32_t>(level), buffer);
        }
    }

private:
    std::mutex mutex_;
    void (*callback_)(void*, int32_t, const char*) = nullptr;
    void* ctx_ = nullptr;
};

#define MD_LOGD(...) ::mirrordeck::Logger::instance().logf(MD_LOG_DEBUG, __VA_ARGS__)
#define MD_LOGI(...) ::mirrordeck::Logger::instance().logf(MD_LOG_INFO, __VA_ARGS__)
#define MD_LOGW(...) ::mirrordeck::Logger::instance().logf(MD_LOG_WARN, __VA_ARGS__)
#define MD_LOGE(...) ::mirrordeck::Logger::instance().logf(MD_LOG_ERROR, __VA_ARGS__)

} // namespace mirrordeck
