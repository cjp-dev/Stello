#include "core/large_pages.hpp"

#include <cstdint>
#include <cstring>

#ifdef _WIN32
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#endif

namespace stello::large_pages {

bool allowed_by(const char* setting) noexcept {
    return setting == nullptr || (std::strcmp(setting, "off") != 0 && std::strcmp(setting, "0") != 0);
}

#ifdef _WIN32

namespace {

// Not std::getenv: it misses variables that a .NET host sets while it runs.
bool allowed() noexcept {
    char value[8] = {};
    const DWORD length = ::GetEnvironmentVariableA("STELLO_LARGE_PAGES", value, sizeof(value));
    return length == 0 || length >= sizeof(value) || allowed_by(value);
}

// A right of the account is still off in each new process until the process turns it on.
bool enable_lock_memory_privilege() noexcept {
    HANDLE token = nullptr;
    if (::OpenProcessToken(::GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, &token) == 0) {
        return false;
    }
    TOKEN_PRIVILEGES privileges{};
    privileges.PrivilegeCount = 1;
    privileges.Privileges[0].Attributes = SE_PRIVILEGE_ENABLED;
    bool enabled = false;
    if (::LookupPrivilegeValueW(nullptr, L"SeLockMemoryPrivilege", &privileges.Privileges[0].Luid) != 0
        && ::AdjustTokenPrivileges(token, FALSE, &privileges, 0, nullptr, nullptr) != 0) {
        // It also "succeeds" when the account lacks the right; only the error code tells.
        enabled = ::GetLastError() == ERROR_SUCCESS;
    }
    ::CloseHandle(token);
    return enabled;
}

} // namespace

void* allocate(size_t bytes) noexcept {
    const size_t page = ::GetLargePageMinimum();
    if (page == 0 || bytes < page || bytes > SIZE_MAX - page || !allowed()) {
        return nullptr;
    }
    static const bool privileged = enable_lock_memory_privilege();
    if (!privileged) {
        return nullptr;
    }
    const size_t rounded = (bytes + page - 1) / page * page;
    return ::VirtualAlloc(nullptr, rounded, MEM_RESERVE | MEM_COMMIT | MEM_LARGE_PAGES, PAGE_READWRITE);
}

void release(void* memory) noexcept {
    ::VirtualFree(memory, 0, MEM_RELEASE);
}

#else

void* allocate(size_t) noexcept {
    return nullptr;
}

void release(void*) noexcept {
}

#endif

} // namespace stello::large_pages
