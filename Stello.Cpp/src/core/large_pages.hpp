#pragma once

#include <cstddef>

namespace stello::large_pages {

/// Allocates at least `bytes` zeroed bytes in large (2 MiB) pages, or returns `nullptr`: then use normal pages.
///
/// Windows only. It needs the "Lock pages in memory" right (`Stello.Net/tools/enable-large-pages.ps1`) and enough
/// unfragmented memory. The environment variable `STELLO_LARGE_PAGES=off` turns it off, for comparisons.
void* allocate(size_t bytes) noexcept;

/// Frees memory from `allocate`.
void release(void* memory) noexcept;

/// The meaning of a `STELLO_LARGE_PAGES` value: `off` and `0` turn large pages off, everything else leaves them on.
bool allowed_by(const char* setting) noexcept;

} // namespace stello::large_pages
