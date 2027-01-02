#include "cli/capture.hpp"

#include "cli/bench.hpp"
#include "cli/options.hpp"
#include "core/board.hpp"
#include "core/cpu.hpp"
#include "core/version.hpp"
#include "eval/embedded_eval.hpp"
#include "eval/weights.hpp"
#include "search/engine.hpp"
#include "search/kernel.hpp"
#include "search/limits.hpp"
#include "search/options.hpp"

#include <algorithm>
#include <array>
#include <charconv>
#include <chrono>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <ctime>
#include <filesystem>
#include <fstream>
#include <limits>
#include <memory>
#include <optional>
#include <sstream>
#include <string>
#include <string_view>
#include <thread>
#include <utility>
#include <vector>

#if defined(_WIN32)
#  ifndef WIN32_LEAN_AND_MEAN
#    define WIN32_LEAN_AND_MEAN
#  endif
#  ifndef NOMINMAX
#    define NOMINMAX
#  endif
#  ifndef PSAPI_VERSION
#    define PSAPI_VERSION 2
#  endif
#  include <windows.h>
#  include <psapi.h>
#  include <tlhelp32.h>
#endif

namespace stello::cli {

namespace {

// --- RFC 6234 / FIPS 180-4 SHA-256 ---

constexpr std::array<uint32_t, 64> kSha256K = {
    0x428a2f98u, 0x71374491u, 0xb5c0fbcfu, 0xe9b5dba5u, 0x3956c25bu, 0x59f111f1u, 0x923f82a4u, 0xab1c5ed5u,
    0xd807aa98u, 0x12835b01u, 0x243185beu, 0x550c7dc3u, 0x72be5d74u, 0x80deb1feu, 0x9bdc06a7u, 0xc19bf174u,
    0xe49b69c1u, 0xefbe4786u, 0x0fc19dc6u, 0x240ca1ccu, 0x2de92c6fu, 0x4a7484aau, 0x5cb0a9dcu, 0x76f988dau,
    0x983e5152u, 0xa831c66du, 0xb00327c8u, 0xbf597fc7u, 0xc6e00bf3u, 0xd5a79147u, 0x06ca6351u, 0x14292967u,
    0x27b70a85u, 0x2e1b2138u, 0x4d2c6dfcu, 0x53380d13u, 0x650a7354u, 0x766a0abbu, 0x81c2c92eu, 0x92722c85u,
    0xa2bfe8a1u, 0xa81a664bu, 0xc24b8b70u, 0xc76c51a3u, 0xd192e819u, 0xd6990624u, 0xf40e3585u, 0x106aa070u,
    0x19a4c116u, 0x1e376c08u, 0x2748774cu, 0x34b0bcb5u, 0x391c0cb3u, 0x4ed8aa4au, 0x5b9cca4fu, 0x682e6ff3u,
    0x748f82eeu, 0x78a5636fu, 0x84c87814u, 0x8cc70208u, 0x90befffau, 0xa4506cebu, 0xbef9a3f7u, 0xc67178f2u,
};

constexpr uint32_t rotr32(uint32_t x, uint32_t n) noexcept {
    return (x >> n) | (x << (32u - n));
}

struct Sha256 {
    std::array<uint32_t, 8> state = {
        0x6a09e667u, 0xbb67ae85u, 0x3c6ef372u, 0xa54ff53au,
        0x510e527fu, 0x9b05688cu, 0x1f83d9abu, 0x5be0cd19u,
    };
    std::array<uint8_t, 64> buf{};
    size_t buf_len = 0;
    uint64_t total_bits = 0;

    void process_block(const uint8_t* block) noexcept {
        std::array<uint32_t, 64> w{};
        for (size_t i = 0; i < 16; ++i) {
            w[i] = (static_cast<uint32_t>(block[i * 4 + 0]) << 24)
                 | (static_cast<uint32_t>(block[i * 4 + 1]) << 16)
                 | (static_cast<uint32_t>(block[i * 4 + 2]) << 8)
                 | (static_cast<uint32_t>(block[i * 4 + 3]));
        }
        for (size_t i = 16; i < 64; ++i) {
            const uint32_t s0 = rotr32(w[i - 15], 7) ^ rotr32(w[i - 15], 18) ^ (w[i - 15] >> 3);
            const uint32_t s1 = rotr32(w[i - 2], 17) ^ rotr32(w[i - 2], 19) ^ (w[i - 2] >> 10);
            w[i] = w[i - 16] + s0 + w[i - 7] + s1;
        }
        uint32_t a = state[0], b = state[1], c = state[2], d = state[3];
        uint32_t e = state[4], f = state[5], g = state[6], h = state[7];
        for (size_t i = 0; i < 64; ++i) {
            const uint32_t S1 = rotr32(e, 6) ^ rotr32(e, 11) ^ rotr32(e, 25);
            const uint32_t ch = (e & f) ^ ((~e) & g);
            const uint32_t temp1 = h + S1 + ch + kSha256K[i] + w[i];
            const uint32_t S0 = rotr32(a, 2) ^ rotr32(a, 13) ^ rotr32(a, 22);
            const uint32_t maj = (a & b) ^ (a & c) ^ (b & c);
            const uint32_t temp2 = S0 + maj;
            h = g;
            g = f;
            f = e;
            e = d + temp1;
            d = c;
            c = b;
            b = a;
            a = temp1 + temp2;
        }
        state[0] += a; state[1] += b; state[2] += c; state[3] += d;
        state[4] += e; state[5] += f; state[6] += g; state[7] += h;
    }

    void update(std::span<const uint8_t> data) noexcept {
        total_bits += static_cast<uint64_t>(data.size()) * 8u;
        size_t offset = 0;
        if (buf_len > 0) {
            const size_t take = (std::min)(size_t{64} - buf_len, data.size());
            std::memcpy(buf.data() + buf_len, data.data(), take);
            buf_len += take;
            offset += take;
            if (buf_len == 64) {
                process_block(buf.data());
                buf_len = 0;
            }
        }
        while (offset + 64 <= data.size()) {
            process_block(data.data() + offset);
            offset += 64;
        }
        if (offset < data.size()) {
            buf_len = data.size() - offset;
            std::memcpy(buf.data(), data.data() + offset, buf_len);
        }
    }

    std::string finish_hex_upper() noexcept {
        buf[buf_len++] = 0x80u;
        if (buf_len > 56) {
            while (buf_len < 64) buf[buf_len++] = 0u;
            process_block(buf.data());
            buf_len = 0;
        }
        while (buf_len < 56) buf[buf_len++] = 0u;
        for (int i = 0; i < 8; ++i) {
            buf[56 + i] = static_cast<uint8_t>((total_bits >> (56 - i * 8)) & 0xFFu);
        }
        process_block(buf.data());

        static constexpr char kHex[] = "0123456789ABCDEF";
        std::string out;
        out.reserve(64);
        for (uint32_t word : state) {
            for (int shift = 28; shift >= 0; shift -= 4) {
                out.push_back(kHex[(word >> shift) & 0xFu]);
            }
        }
        return out;
    }
};

// --- Helpers ---

std::string json_quote(std::string_view text) {
    std::string out;
    out.reserve(text.size() + 2);
    out.push_back('"');
    for (unsigned char c : text) {
        switch (c) {
            case '"': out += "\\\""; break;
            case '\\': out += "\\\\"; break;
            case '\b': out += "\\b"; break;
            case '\f': out += "\\f"; break;
            case '\n': out += "\\n"; break;
            case '\r': out += "\\r"; break;
            case '\t': out += "\\t"; break;
            default:
                if (c < 0x20u) {
                    char esc[8];
                    std::snprintf(esc, sizeof(esc), "\\u%04x", static_cast<unsigned>(c));
                    out += esc;
                } else {
                    out.push_back(static_cast<char>(c));
                }
                break;
        }
    }
    out.push_back('"');
    return out;
}

std::string json_opt_u64(std::optional<uint64_t> v) {
    return v.has_value() ? std::to_string(*v) : "null";
}

std::string json_opt_u32(std::optional<uint32_t> v) {
    return v.has_value() ? std::to_string(*v) : "null";
}

std::string json_opt_str(const std::optional<std::string>& v) {
    return v.has_value() ? json_quote(*v) : "null";
}

std::string format_double_fixed3(double v) {
    char buf[64];
    std::snprintf(buf, sizeof(buf), "%.6f", v);
    return std::string(buf);
}

std::string utc_now_iso() {
    const auto now = std::chrono::system_clock::now();
    const std::time_t t = std::chrono::system_clock::to_time_t(now);
    std::tm utc_tm{};
#if defined(_WIN32)
    gmtime_s(&utc_tm, &t);
#else
    gmtime_r(&t, &utc_tm);
#endif
    char buf[32];
    std::snprintf(
        buf,
        sizeof(buf),
        "%04d-%02d-%02dT%02d:%02d:%02dZ",
        utc_tm.tm_year + 1900,
        utc_tm.tm_mon + 1,
        utc_tm.tm_mday,
        utc_tm.tm_hour,
        utc_tm.tm_min,
        utc_tm.tm_sec);
    return std::string(buf);
}

std::string trim_sv(std::string_view sv) {
    size_t a = 0;
    while (a < sv.size() && (sv[a] == ' ' || sv[a] == '\t' || sv[a] == '\r' || sv[a] == '\n')) ++a;
    size_t b = sv.size();
    while (b > a && (sv[b - 1] == ' ' || sv[b - 1] == '\t' || sv[b - 1] == '\r' || sv[b - 1] == '\n')) --b;
    return std::string(sv.substr(a, b - a));
}

bool read_file_bytes(const std::filesystem::path& path, std::vector<uint8_t>& out, std::string& error_out) {
    std::ifstream file(path, std::ios::binary | std::ios::ate);
    if (!file) {
        error_out = path.string() + ": cannot open file.";
        return false;
    }
    const auto sz = file.tellg();
    if (sz < 0) {
        error_out = path.string() + ": cannot determine file size.";
        return false;
    }
    out.resize(static_cast<size_t>(sz));
    file.seekg(0, std::ios::beg);
    if (sz > 0 && !file.read(reinterpret_cast<char*>(out.data()), sz)) {
        error_out = path.string() + ": failed to read file.";
        return false;
    }
    return true;
}

template <typename Int>
bool parse_u_range(
    std::string_view name,
    std::string_view txt,
    Int min_val,
    Int max_val,
    Int& out,
    std::string& error_out
) {
    Int v{};
    const auto [ptr, ec] = std::from_chars(txt.data(), txt.data() + txt.size(), v);
    if (ec != std::errc{} || ptr != txt.data() + txt.size() || v < min_val || v > max_val) {
        error_out = "--" + std::string(name) + " must be a whole number from " + std::to_string(min_val)
                  + " to " + std::to_string(max_val) + ".";
        return false;
    }
    out = v;
    return true;
}

bool parse_hex_u64(std::string_view txt, uint64_t& out) noexcept {
    if (txt.starts_with("0x") || txt.starts_with("0X")) {
        txt.remove_prefix(2);
    }
    if (txt.empty()) {
        return false;
    }
    uint64_t v = 0;
    const auto [ptr, ec] = std::from_chars(txt.data(), txt.data() + txt.size(), v, 16);
    if (ec != std::errc{} || ptr != txt.data() + txt.size()) {
        return false;
    }
    out = v;
    return true;
}

const char* tier_label(cpu::CpuTier tier) noexcept {
    switch (tier) {
        case cpu::CpuTier::Portable: return "portable";
        case cpu::CpuTier::V3: return "v3";
        case cpu::CpuTier::V4: return "v4";
    }
    return "unknown";
}

const char* host_os_name() noexcept {
#if defined(_WIN32)
    return "windows";
#elif defined(__APPLE__)
    return "macos";
#elif defined(__linux__)
    return "linux";
#else
    return "unknown";
#endif
}

const char* host_arch_name() noexcept {
#if defined(__x86_64__) || defined(_M_X64)
    return "x86_64";
#elif defined(__aarch64__) || defined(_M_ARM64)
    return "arm64";
#else
    return "unknown";
#endif
}

struct ProcessSnapshot {
    std::optional<uint32_t> os_threads;
    std::optional<uint64_t> private_bytes;
    std::optional<uint64_t> working_set_bytes;
    std::optional<uint64_t> peak_working_set_bytes;
};

ProcessSnapshot snapshot_process() {
    ProcessSnapshot snap;
#if defined(_WIN32)
    PROCESS_MEMORY_COUNTERS_EX pmc{};
    pmc.cb = sizeof(pmc);
    if (K32GetProcessMemoryInfo(
            GetCurrentProcess(),
            reinterpret_cast<PROCESS_MEMORY_COUNTERS*>(&pmc),
            sizeof(pmc)))
    {
        snap.private_bytes = static_cast<uint64_t>(pmc.PrivateUsage);
        snap.working_set_bytes = static_cast<uint64_t>(pmc.WorkingSetSize);
        snap.peak_working_set_bytes = static_cast<uint64_t>(pmc.PeakWorkingSetSize);
    }

    const DWORD pid = GetCurrentProcessId();
    HANDLE hSnap = CreateToolhelp32Snapshot(TH32CS_SNAPTHREAD, 0);
    if (hSnap != INVALID_HANDLE_VALUE) {
        THREADENTRY32 te{};
        te.dwSize = sizeof(te);
        uint32_t count = 0;
        if (Thread32First(hSnap, &te)) {
            do {
                if (te.th32OwnerProcessID == pid) {
                    ++count;
                }
            } while (Thread32Next(hSnap, &te));
        }
        CloseHandle(hSnap);
        snap.os_threads = count;
    }
#endif
    return snap;
}

std::filesystem::path current_exe_path() {
#if defined(_WIN32)
    std::wstring buf(MAX_PATH, L'\0');
    for (;;) {
        const DWORD len = GetModuleFileNameW(nullptr, buf.data(), static_cast<DWORD>(buf.size()));
        if (len == 0) {
            return {};
        }
        if (len < buf.size() - 1) {
            buf.resize(len);
            return std::filesystem::path(buf);
        }
        buf.resize(buf.size() * 2);
    }
#else
    std::error_code ec;
    auto p = std::filesystem::read_symlink("/proc/self/exe", ec);
    return ec ? std::filesystem::path{} : p;
#endif
}

enum class StopMode : uint8_t {
    None = 0,
    MoveNowImmediate = 1,
    CancelImmediate = 2,
};

struct CaptureCase {
    std::string file_label;
    std::string id;
    Board board;
    Player player{Player::Black};
    std::string limit_text;
    SearchLimits limits{SearchLimits::solve()};
    std::optional<uint64_t> only_moves;
    StopMode stop_mode{StopMode::None};
};

struct CaptureRow {
    std::string file_label;
    std::string id;
    std::string limit_text;
    uint32_t execution_order{0};
    std::string completion_status;
    bool eligible_for_parity{false};
    uint32_t empties{0};
    std::string mv;
    int32_t score{0};
    std::string kind;
    int32_t depth{0};
    uint64_t nodes{0};
    uint64_t evaluations{0};
    uint64_t outer_elapsed_ns{0};
    uint64_t engine_elapsed_ns{0};
};

bool parse_limit(std::string_view txt, uint32_t threads, SearchLimits& out, std::string& norm_text, std::string& error_out) {
    if (txt == "solve") {
        auto l = SearchLimits::solve().with_threads(threads);
        if (!l) {
            error_out = "Invalid thread count.";
            return false;
        }
        out = *l;
        norm_text = "solve";
        return true;
    }
    if (txt.starts_with("depth=")) {
        int32_t depth = 0;
        if (!parse_u_range("depth", txt.substr(6), 1, 60, depth, error_out)) {
            return false;
        }
        auto l = SearchLimits::fixed_depth(depth).with_threads(threads);
        if (!l) {
            error_out = "Invalid thread count.";
            return false;
        }
        out = *l;
        norm_text = "depth=" + std::to_string(depth);
        return true;
    }
    error_out = "Limit must be 'solve' or 'depth=<1..60>', got: " + std::string(txt);
    return false;
}

bool load_custom_tsv(const std::filesystem::path& path, uint32_t threads, std::vector<CaptureCase>& out, std::string& error_out) {
    std::ifstream file(path);
    if (!file) {
        error_out = path.string() + ": cannot open custom cases TSV.";
        return false;
    }
    out.clear();
    std::string line;
    size_t line_no = 0;
    while (std::getline(file, line)) {
        ++line_no;
        const std::string trimmed = trim_sv(line);
        if (trimmed.empty() || trimmed[0] == '#') {
            continue;
        }
        if (!line.empty() && line.back() == '\r') {
            line.pop_back();
        }
        std::vector<std::string_view> cols;
        size_t pos = 0;
        while (pos <= line.size()) {
            const size_t tab = line.find('\t', pos);
            if (tab == std::string::npos) {
                cols.emplace_back(line.data() + pos, line.size() - pos);
                break;
            }
            cols.emplace_back(line.data() + pos, tab - pos);
            pos = tab + 1;
        }
        if (cols.size() < 5 || cols.size() > 7) {
            error_out = path.string() + ":" + std::to_string(line_no) + ": expected 5 to 7 tab-separated columns.";
            return false;
        }
        if (cols[2].size() != 64) {
            error_out = path.string() + ":" + std::to_string(line_no) + ": board must be 64 characters.";
            return false;
        }
        BoardParseError parse_err;
        const auto board = Board::parse(cols[2], &parse_err);
        if (!board) {
            error_out = path.string() + ":" + std::to_string(line_no) + ": " + parse_err.message();
            return false;
        }
        Player player = Player::Black;
        if (cols[3] == "X" || cols[3] == "x") {
            player = Player::Black;
        } else if (cols[3] == "O" || cols[3] == "o") {
            player = Player::White;
        } else {
            error_out = path.string() + ":" + std::to_string(line_no) + ": side must be X or O.";
            return false;
        }

        CaptureCase cc;
        cc.file_label = std::string(cols[0]);
        cc.id = std::string(cols[1]);
        cc.board = *board;
        cc.player = player;
        if (!parse_limit(cols[4], threads, cc.limits, cc.limit_text, error_out)) {
            error_out = path.string() + ":" + std::to_string(line_no) + ": " + error_out;
            return false;
        }
        if (cols.size() >= 6 && !cols[5].empty() && cols[5] != "-") {
            uint64_t mask = 0;
            if (!parse_hex_u64(cols[5], mask)) {
                error_out = path.string() + ":" + std::to_string(line_no) + ": invalid only_moves hex mask.";
                return false;
            }
            cc.only_moves = mask;
        }
        if (cols.size() >= 7 && !cols[6].empty() && cols[6] != "none") {
            if (cols[6] == "move_now_immediate") {
                cc.stop_mode = StopMode::MoveNowImmediate;
            } else if (cols[6] == "cancel_immediate") {
                cc.stop_mode = StopMode::CancelImmediate;
            } else {
                error_out = path.string() + ":" + std::to_string(line_no) + ": unknown stop_mode '" + std::string(cols[6]) + "'.";
                return false;
            }
        }
        out.push_back(std::move(cc));
    }
    if (out.empty()) {
        error_out = path.string() + ": no cases found.";
        return false;
    }
    return true;
}

} // namespace

std::string sha256_hex(std::span<const uint8_t> data) {
    Sha256 h;
    h.update(data);
    return h.finish_hex_upper();
}

int cmd_capture(std::span<const std::string_view> args, std::string& error_out) {
    static constexpr std::array<std::string_view, 15> kAllowed = {
        "cpu", "eval-mode", "eval", "suite", "midgame", "ffo", "cases",
        "hash-bits", "threads", "selective", "probcut-pct", "ybwc", "state", "run-id", "out"
    };

    const auto opts = Options::parse(args, kAllowed, error_out);
    if (!opts) {
        return 1;
    }
    if (!opts->positional.empty()) {
        error_out = "capture takes no positional arguments.";
        return 1;
    }

    // 1. Validate required --cpu (reject auto / missing / unknown).
    const auto cpu_opt = opts->text("cpu");
    if (!cpu_opt.has_value()) {
        error_out = "--cpu is required (portable, v3, or v4).";
        return 1;
    }
    cpu::CpuTier requested_tier = cpu::CpuTier::Portable;
    if (*cpu_opt == "portable") {
        requested_tier = cpu::CpuTier::Portable;
    } else if (*cpu_opt == "v3") {
        requested_tier = cpu::CpuTier::V3;
    } else if (*cpu_opt == "v4") {
        requested_tier = cpu::CpuTier::V4;
    } else {
        error_out = "--cpu must be portable, v3, or v4 ('auto' is rejected for attested capture).";
        return 1;
    }

    // 2. Validate required --eval-mode and --eval (explicitly reject literal "default").
    const auto eval_mode_opt = opts->text("eval-mode");
    if (!eval_mode_opt.has_value() || (*eval_mode_opt != "file" && *eval_mode_opt != "embedded")) {
        error_out = "--eval-mode is required and must be 'file' or 'embedded'.";
        return 1;
    }
    const bool eval_is_file = (*eval_mode_opt == "file");
    const auto eval_path_opt = opts->text("eval");
    if (eval_path_opt.has_value() && *eval_path_opt == "default") {
        error_out = "--eval default is forbidden in attested capture; use --eval-mode embedded or an explicit immutable file path.";
        return 1;
    }
    if (eval_is_file && !eval_path_opt.has_value()) {
        error_out = "--eval <path> is required when --eval-mode file.";
        return 1;
    }
    if (!eval_is_file && eval_path_opt.has_value()) {
        error_out = "--eval must not be supplied when --eval-mode embedded.";
        return 1;
    }

    // 3. Validate required --out and optional configuration flags.
    const auto out_opt = opts->text("out");
    if (!out_opt.has_value() || out_opt->empty()) {
        error_out = "--out <file.json> is required.";
        return 1;
    }
    const std::string run_id = opts->text("run-id").has_value()
        ? std::string(*opts->text("run-id"))
        : ("capture-" + std::string(tier_label(requested_tier)));

    uint32_t hash_bits = 19;
    uint32_t threads = 1;
    int32_t probcut_pct = 100;
    if (const auto v = opts->text("hash-bits")) {
        if (!parse_u_range("hash-bits", *v, uint32_t{10}, uint32_t{26}, hash_bits, error_out)) return 1;
    }
    if (const auto v = opts->text("threads")) {
        if (!parse_u_range("threads", *v, uint32_t{1}, SearchLimits::MAX_THREADS, threads, error_out)) return 1;
    }
    if (const auto v = opts->text("probcut-pct")) {
        if (!parse_u_range("probcut-pct", *v, 1, 1000, probcut_pct, error_out)) return 1;
    }

    bool selective = true;
    if (const auto v = opts->text("selective")) {
        if (*v == "on") selective = true;
        else if (*v == "off") selective = false;
        else { error_out = "--selective must be on or off."; return 1; }
    }

    bool ybwc = true;
    if (const auto v = opts->text("ybwc")) {
        if (*v == "on") ybwc = true;
        else if (*v == "off") ybwc = false;
        else { error_out = "--ybwc must be on or off."; return 1; }
    }

    bool cold_state = true;
    if (const auto v = opts->text("state")) {
        if (*v == "cold") cold_state = true;
        else if (*v == "retained") cold_state = false;
        else { error_out = "--state must be cold or retained."; return 1; }
    }

    const std::string suite = opts->text("suite").has_value() ? std::string(*opts->text("suite")) : "r06-par";
    if (suite != "r06-par" && suite != "custom") {
        error_out = "--suite must be r06-par or custom.";
        return 1;
    }

    // 4. Load cases and hash input files.
    std::vector<CaptureCase> cases;
    std::vector<std::pair<std::string, std::string>> input_digests;
    if (suite == "r06-par") {
        std::filesystem::path mid_path;
        std::filesystem::path ffo_path;
        if (const auto mp = opts->text("midgame")) {
            mid_path = std::filesystem::path(*mp);
        } else {
            const auto root = repository_folder();
            if (!root) { error_out = "No --midgame given and no repository found."; return 1; }
            mid_path = *root / "Stello.Net" / "tools" / "Stello.Benchmark" / "Data" / "midgame.txt";
        }
        if (const auto fp = opts->text("ffo")) {
            ffo_path = std::filesystem::path(*fp);
        } else {
            const auto root = repository_folder();
            if (!root) { error_out = "No --ffo given and no repository found."; return 1; }
            ffo_path = *root / "Stello.Net" / "tools" / "Stello.Benchmark" / "Data" / "ffo-40-59.txt";
        }

        std::vector<uint8_t> mid_bytes, ffo_bytes;
        if (!read_file_bytes(mid_path, mid_bytes, error_out)) return 1;
        if (!read_file_bytes(ffo_path, ffo_bytes, error_out)) return 1;
        input_digests.emplace_back(mid_path.filename().string(), sha256_hex(mid_bytes));
        input_digests.emplace_back(ffo_path.filename().string(), sha256_hex(ffo_bytes));

        std::vector<BenchPosition> mid_pos, ffo_all;
        if (!load_positions(mid_path, mid_pos, error_out)) return 1;
        if (!load_positions(ffo_path, ffo_all, error_out)) return 1;
        std::vector<BenchPosition> ffo_pos = select_by_id_range(std::move(ffo_all), 40, 44);
        const auto d10 = *SearchLimits::fixed_depth(10).with_threads(threads);
        const auto slv = *SearchLimits::solve().with_threads(threads);
        for (auto& p : mid_pos) {
            cases.push_back(CaptureCase{"midgame.txt", p.id, p.board, p.player, "depth=10", d10, std::nullopt, StopMode::None});
        }
        for (auto& p : ffo_pos) {
            cases.push_back(CaptureCase{"ffo-40-59.txt", p.id, p.board, p.player, "solve", slv, std::nullopt, StopMode::None});
        }
    } else {
        const auto cases_opt = opts->text("cases");
        if (!cases_opt.has_value()) {
            error_out = "--cases <tsv> is required when --suite custom.";
            return 1;
        }
        const std::filesystem::path cases_path(*cases_opt);
        std::vector<uint8_t> cases_bytes;
        if (!read_file_bytes(cases_path, cases_bytes, error_out)) return 1;
        input_digests.emplace_back(cases_path.filename().string(), sha256_hex(cases_bytes));
        if (!load_custom_tsv(cases_path, threads, cases, error_out)) return 1;
    }

    // 5. Force CPU tier BEFORE any eval decoding or engine construction.
    if (!cpu::set_forced_tier(requested_tier)) {
        error_out = "Requested --cpu " + std::string(tier_label(requested_tier))
                  + " is not supported on this hardware.";
        return 1;
    }
    const cpu::CpuTier effective_before = search::dispatch_tier();
    if (effective_before != requested_tier) {
        error_out = "Effective dispatch tier mismatch after set_forced_tier.";
        return 1;
    }

    // 6. Load & hash evaluator bytes strictly from the selected source.
    SearchOptions search_options;
    search_options.selective = selective;
    search_options.probcut_percent = probcut_pct;
    search_options.ybwc = ybwc;

    std::optional<std::string> eval_path_str;
    uint64_t eval_bytes_len = 0;
    std::string eval_sha256;
    std::string eval_identity_note;

    if (eval_is_file) {
        const std::filesystem::path eval_path(*eval_path_opt);
        std::vector<uint8_t> eval_bytes;
        if (!read_file_bytes(eval_path, eval_bytes, error_out)) return 1;
        eval_bytes_len = static_cast<uint64_t>(eval_bytes.size());
        eval_sha256 = sha256_hex(eval_bytes);
        eval_path_str = std::filesystem::absolute(eval_path).string();
        eval::EvalError eval_err;
        auto weights = eval::EvalWeights::read(eval_bytes, &eval_err);
        if (!weights) {
            error_out = eval_path.string() + ": " + eval_err.message();
            return 1;
        }
        search_options.pattern = std::make_shared<const eval::EvalWeights>(std::move(*weights));
        eval_identity_note = "explicit_file_bytes_hashed_and_loaded";
    } else {
        const auto embedded = eval::detail::embedded_eval_bytes();
        eval_bytes_len = static_cast<uint64_t>(embedded.size());
        eval_sha256 = sha256_hex(embedded);
        eval_identity_note = "embedded_eval_bytes_hashed";
    }

    // Hash actual loaded executable bytes.
    const std::filesystem::path exe_path = current_exe_path();
    std::string exe_sha256;
    if (!exe_path.empty()) {
        std::vector<uint8_t> exe_bytes;
        if (read_file_bytes(exe_path, exe_bytes, error_out)) {
            exe_sha256 = sha256_hex(exe_bytes);
        } else {
            return 1;
        }
    }

    const std::string path_name = tier_label(requested_tier);
    const std::string eval_canonical_token = eval_is_file
        ? ("file:" + eval_sha256)
        : ("embedded:" + eval_sha256);
    const std::string canonical_config =
        "path=" + path_name +
        ";eval=" + eval_canonical_token +
        ";hb=" + std::to_string(hash_bits) +
        ";t=" + std::to_string(threads) +
        ";sel=" + (selective ? "on" : "off") +
        ";mpc=" + std::to_string(probcut_pct) +
        ";ybwc=" + (ybwc ? "on" : "off") +
        ";state=" + (cold_state ? "cold" : "retained");

    // 7. Per-instance attestation BEFORE and AFTER engine construction (outside timed pass).
    const ProcessSnapshot snap_before = snapshot_process();
    search::SearchEngine engine(hash_bits, std::move(search_options));
    const bool large_pages_after_create = engine.table().large_pages();
    const uint32_t actual_hash_bits = engine.hash_bits();
    const uint64_t tt_payload_bytes = (uint64_t{1} << actual_hash_bits) * sizeof(search::Slot);
    const ProcessSnapshot snap_after_create = snapshot_process();

    std::vector<CaptureRow> rows;
    rows.reserve(cases.size());

    // 8. Clean outer timed pass: ZERO progress callbacks, ZERO probes, ZERO stdout.
    const std::string started_utc = utc_now_iso();
    const auto pass_t0 = std::chrono::steady_clock::now();
    uint64_t sum_case_outer_ns = 0;
    uint64_t sum_engine_ns = 0;
    uint64_t total_nodes = 0;
    uint64_t total_evals = 0;
    size_t completed_count = 0;
    size_t eligible_count = 0;

    for (size_t i = 0; i < cases.size(); ++i) {
        const CaptureCase& cc = cases[i];
        if (cold_state) {
            engine.clear_hash();
        }
        search::SearchSignals signals;
        if (cc.stop_mode == StopMode::MoveNowImmediate) {
            signals.move_now();
        } else if (cc.stop_mode == StopMode::CancelImmediate) {
            signals.cancel();
        }

        const auto case_t0 = std::chrono::steady_clock::now();
        const search::SearchOutcome outcome = engine.search(
            cc.board,
            cc.player,
            cc.limits,
            {},
            signals,
            cc.only_moves);
        const auto case_t1 = std::chrono::steady_clock::now();
        const uint64_t case_outer_ns = static_cast<uint64_t>(
            (std::max)(int64_t{0}, std::chrono::duration_cast<std::chrono::nanoseconds>(case_t1 - case_t0).count()));

        CaptureRow row;
        row.file_label = cc.file_label;
        row.id = cc.id;
        row.limit_text = cc.limit_text;
        row.execution_order = static_cast<uint32_t>(i + 1);
        row.empties = cc.board.empty_count();
        row.outer_elapsed_ns = case_outer_ns;

        if (!outcome.ok) {
            if (outcome.error == search::SearchError::Cancelled) {
                row.completion_status = "cancelled";
            } else if (outcome.error == search::SearchError::NoLegalOnlyMove) {
                row.completion_status = "error_no_legal_only_move";
            } else {
                row.completion_status = "cancelled";
            }
            row.eligible_for_parity = false;
            row.mv = "";
            row.score = 0;
            row.kind = "None";
            row.depth = 0;
            row.nodes = 0;
            row.evaluations = 0;
            row.engine_elapsed_ns = 0;
        } else {
            if (cc.stop_mode == StopMode::MoveNowImmediate) {
                row.completion_status = "interrupted_move_now";
                row.eligible_for_parity = false;
            } else {
                row.completion_status = "completed";
                row.eligible_for_parity = true;
                ++completed_count;
                ++eligible_count;
            }
            row.mv = outcome.result.mv.to_string();
            row.score = outcome.result.score;
            row.kind = std::string(score_kind_name(outcome.result.kind));
            row.depth = outcome.result.depth;
            row.nodes = outcome.result.nodes;
            row.evaluations = outcome.result.evaluations;
            const auto eng_ticks = outcome.result.elapsed.count();
            row.engine_elapsed_ns = eng_ticks <= 0 ? 0u : static_cast<uint64_t>(eng_ticks);
        }

        sum_case_outer_ns += row.outer_elapsed_ns;
        sum_engine_ns += row.engine_elapsed_ns;
        total_nodes += row.nodes;
        total_evals += row.evaluations;
        rows.push_back(std::move(row));
    }

    const auto pass_t1 = std::chrono::steady_clock::now();
    const std::string finished_utc = utc_now_iso();
    const uint64_t pass_outer_ns = static_cast<uint64_t>(
        (std::max)(int64_t{0}, std::chrono::duration_cast<std::chrono::nanoseconds>(pass_t1 - pass_t0).count()));

    // 9. Post-pass attestation (outside timed pass).
    const bool large_pages_after_pass = engine.table().large_pages();
    const ProcessSnapshot snap_after_pass = snapshot_process();
    const cpu::CpuTier effective_after = search::dispatch_tier();
    const bool isa_match = (effective_before == requested_tier && effective_after == requested_tier);
    const uint32_t pool_workers = (threads > 1) ? (threads - 1) : 0;

    unsigned int logical_processors = std::thread::hardware_concurrency();
    if (logical_processors == 0) logical_processors = 1;

    // 10. Emit canonical ctl01-capture-v1 JSON.
    std::ostringstream oss;
    oss << "{\n";
    oss << "  \"schema_version\": \"ctl01-capture-v1\",\n";
    oss << "  \"run_id\": " << json_quote(run_id) << ",\n";
    oss << "  \"path\": " << json_quote(path_name) << ",\n";
    oss << "  \"driver\": \"stello-cpp capture\",\n";
    oss << "  \"host\": {\n";
    oss << "    \"os\": " << json_quote(host_os_name()) << ",\n";
    oss << "    \"arch\": " << json_quote(host_arch_name()) << ",\n";
    oss << "    \"logical_processors\": " << logical_processors << "\n";
    oss << "  },\n";
    oss << "  \"binary\": {\n";
    oss << "    \"path\": " << json_quote(exe_path.string()) << ",\n";
    oss << "    \"sha256\": " << json_quote(exe_sha256) << ",\n";
    oss << "    \"auxiliary_path\": null,\n";
    oss << "    \"auxiliary_sha256\": null,\n";
    oss << "    \"engine_version\": " << json_quote(kEngineVersion) << ",\n";
    oss << "    \"engine_version_code\": " << kEngineVersionCode << ",\n";
    oss << "    \"abi_version\": " << kAbiVersion << "\n";
    oss << "  },\n";
    oss << "  \"configuration\": {\n";
    oss << "    \"canonical\": " << json_quote(canonical_config) << ",\n";
    oss << "    \"path\": " << json_quote(path_name) << ",\n";
    oss << "    \"eval_mode\": " << json_quote(eval_is_file ? "file" : "embedded") << ",\n";
    oss << "    \"eval_path\": " << json_opt_str(eval_path_str) << ",\n";
    oss << "    \"eval_bytes_length\": " << eval_bytes_len << ",\n";
    oss << "    \"eval_sha256\": " << json_quote(eval_sha256) << ",\n";
    oss << "    \"eval_identity_note\": " << json_quote(eval_identity_note) << ",\n";
    oss << "    \"hash_bits\": " << hash_bits << ",\n";
    oss << "    \"threads\": " << threads << ",\n";
    oss << "    \"selective\": " << (selective ? "true" : "false") << ",\n";
    oss << "    \"probcut_percent\": " << probcut_pct << ",\n";
    oss << "    \"ybwc\": " << (ybwc ? "true" : "false") << ",\n";
    oss << "    \"state\": " << json_quote(cold_state ? "cold" : "retained") << ",\n";
    oss << "    \"progress_callbacks\": false,\n";
    oss << "    \"probes_during_pass\": false\n";
    oss << "  },\n";
    oss << "  \"attestation\": {\n";
    oss << "    \"requested_isa\": " << json_quote(path_name) << ",\n";
    oss << "    \"effective_isa\": " << json_quote(tier_label(effective_after)) << ",\n";
    oss << "    \"isa_match\": " << (isa_match ? "true" : "false") << ",\n";
    oss << "    \"isa_attestation_source\": \"stello::search::dispatch_tier\",\n";
    oss << "    \"cpu_flags\": {\n";
    oss << "      \"fast_pext\": " << (cpu::fast_pext() ? "true" : "false") << ",\n";
    oss << "      \"sse42\": " << (cpu::has_sse42() ? "true" : "false") << ",\n";
    oss << "      \"avx2_bmi2\": " << (cpu::has_avx2_bmi2() ? "true" : "false") << ",\n";
    oss << "      \"avx512_v4\": " << (cpu::has_avx512_v4() ? "true" : "false") << ",\n";
    oss << "      \"gfni\": " << (cpu::has_gfni() ? "true" : "false") << "\n";
    oss << "    },\n";
    oss << "    \"requested_threads\": " << threads << ",\n";
    oss << "    \"effective_threads\": " << threads << ",\n";
    oss << "    \"pool_workers_spawned\": " << pool_workers << ",\n";
    oss << "    \"tt_hash_bits\": " << actual_hash_bits << ",\n";
    oss << "    \"tt_payload_bytes\": " << tt_payload_bytes << ",\n";
#if defined(_WIN32)
    oss << "    \"large_pages_supported\": true,\n";
#else
    oss << "    \"large_pages_supported\": false,\n";
#endif
    oss << "    \"large_pages_after_create\": " << (large_pages_after_create ? "true" : "false") << ",\n";
    oss << "    \"large_pages_after_pass\": " << (large_pages_after_pass ? "true" : "false") << ",\n";
    oss << "    \"large_pages_trial_probe_used\": false,\n";
    oss << "    \"os_threads_before_create\": " << json_opt_u32(snap_before.os_threads) << ",\n";
    oss << "    \"os_threads_after_create\": " << json_opt_u32(snap_after_create.os_threads) << ",\n";
    oss << "    \"os_threads_after_pass\": " << json_opt_u32(snap_after_pass.os_threads) << ",\n";
    oss << "    \"private_bytes_before_create\": " << json_opt_u64(snap_before.private_bytes) << ",\n";
    oss << "    \"private_bytes_after_create\": " << json_opt_u64(snap_after_create.private_bytes) << ",\n";
    oss << "    \"private_bytes_after_pass\": " << json_opt_u64(snap_after_pass.private_bytes) << ",\n";
    oss << "    \"working_set_bytes_after_create\": " << json_opt_u64(snap_after_create.working_set_bytes) << ",\n";
    oss << "    \"working_set_bytes_after_pass\": " << json_opt_u64(snap_after_pass.working_set_bytes) << ",\n";
    oss << "    \"peak_working_set_bytes\": " << json_opt_u64(snap_after_pass.peak_working_set_bytes) << ",\n";
    oss << "    \"wasm_linear_memory_bytes_before_init\": null,\n";
    oss << "    \"wasm_linear_memory_bytes_after_init\": null,\n";
    oss << "    \"wasm_linear_memory_bytes_after_pass\": null\n";
    oss << "  },\n";
    oss << "  \"pass\": {\n";
    oss << "    \"suite\": " << json_quote(suite) << ",\n";
    oss << "    \"case_count\": " << rows.size() << ",\n";
    oss << "    \"completed_count\": " << completed_count << ",\n";
    oss << "    \"eligible_for_parity_count\": " << eligible_count << ",\n";
    oss << "    \"started_utc\": " << json_quote(started_utc) << ",\n";
    oss << "    \"finished_utc\": " << json_quote(finished_utc) << ",\n";
    oss << "    \"outer_elapsed_ns\": " << pass_outer_ns << ",\n";
    oss << "    \"outer_elapsed_ms\": " << format_double_fixed3(static_cast<double>(pass_outer_ns) / 1e6) << ",\n";
    oss << "    \"sum_case_outer_elapsed_ns\": " << sum_case_outer_ns << ",\n";
    oss << "    \"sum_engine_elapsed_ns\": " << sum_engine_ns << ",\n";
    oss << "    \"total_nodes\": " << total_nodes << ",\n";
    oss << "    \"total_evaluations\": " << total_evals << ",\n";
    oss << "    \"input_digests\": {\n";
    for (size_t i = 0; i < input_digests.size(); ++i) {
        oss << "      " << json_quote(input_digests[i].first) << ": " << json_quote(input_digests[i].second)
            << ((i + 1 < input_digests.size()) ? ",\n" : "\n");
    }
    oss << "    }\n";
    oss << "  },\n";
    oss << "  \"rows\": [\n";
    for (size_t i = 0; i < rows.size(); ++i) {
        const CaptureRow& r = rows[i];
        oss << "    {\n";
        oss << "      \"key\": { \"file\": " << json_quote(r.file_label)
            << ", \"id\": " << json_quote(r.id)
            << ", \"limit\": " << json_quote(r.limit_text)
            << ", \"configuration\": " << json_quote(canonical_config) << " },\n";
        oss << "      \"execution_order\": " << r.execution_order << ",\n";
        oss << "      \"completion_status\": " << json_quote(r.completion_status) << ",\n";
        oss << "      \"eligible_for_parity\": " << (r.eligible_for_parity ? "true" : "false") << ",\n";
        oss << "      \"id\": " << json_quote(r.id) << ",\n";
        oss << "      \"empties\": " << r.empties << ",\n";
        oss << "      \"move\": " << json_quote(r.mv) << ",\n";
        oss << "      \"score\": " << r.score << ",\n";
        oss << "      \"kind\": " << json_quote(r.kind) << ",\n";
        oss << "      \"depth\": " << r.depth << ",\n";
        oss << "      \"nodes\": " << r.nodes << ",\n";
        oss << "      \"evaluations\": " << r.evaluations << ",\n";
        oss << "      \"outer_elapsed_ns\": " << r.outer_elapsed_ns << ",\n";
        oss << "      \"engine_elapsed_ns\": " << r.engine_elapsed_ns << "\n";
        oss << ((i + 1 < rows.size()) ? "    },\n" : "    }\n");
    }
    oss << "  ]\n";
    oss << "}\n";

    const std::filesystem::path out_path(*out_opt);
    if (!out_path.parent_path().empty()) {
        std::error_code ec;
        std::filesystem::create_directories(out_path.parent_path(), ec);
        if (ec) {
            error_out = out_path.parent_path().string() + ": cannot create output directory: " + ec.message();
            return 1;
        }
    }
    const std::string json = oss.str();
    std::ofstream out_file(out_path, std::ios::binary | std::ios::trunc);
    if (!out_file) {
        error_out = out_path.string() + ": cannot open output file.";
        return 1;
    }
    out_file.write(json.data(), static_cast<std::streamsize>(json.size()));
    if (!out_file) {
        error_out = out_path.string() + ": write failed.";
        return 1;
    }
    if (!isa_match) {
        error_out = "Post-pass ISA attestation mismatch.";
        return 1;
    }
    return 0;
}

} // namespace stello::cli
