#pragma once

#include <cstdint>
#include <span>
#include <string>
#include <string_view>

namespace stello::cli {

/// Returns the uppercase 64-hex SHA-256 digest of `data` (RFC 6234 / FIPS 180-4).
std::string sha256_hex(std::span<const uint8_t> data);

/// Implements `stello-cpp capture` producing canonical `ctl01-capture-v1` JSON with
/// per-instance attestation and clean outer pass timing.
int cmd_capture(std::span<const std::string_view> args, std::string& error_out);

} // namespace stello::cli
