#pragma once

#include <atomic>
#include <bit>
#include <cstddef>
#include <cstdint>

namespace stello::search {

/// Compact L2-resident lockless in-flight position table (64 KiB) for ABDADA younger-brother deferral.
/// Slot layout (uint64_t):
///   bits 14..63 (50 bits): non-zero position + tag fingerprint
///   bits  8..13 ( 6 bits): search depth (0..63)
///   bits  0.. 7 ( 8 bits): active in-flight reference count (0 = empty)
class InFlightTable {
public:
    static constexpr size_t SLOTS = 8192;
    static constexpr uint64_t MASK = SLOTS - 1ULL;

    InFlightTable() noexcept {
        clear();
    }

    void clear() noexcept {
        for (size_t i = 0; i < SLOTS; ++i) {
            slots_[i].store(0ULL, std::memory_order_relaxed);
        }
    }

    static uint64_t hash_position(uint64_t own, uint64_t opponent, int32_t tag) noexcept {
        const uint64_t a = own * 0x9E37'79B9'7F4A'7C15ULL;
        const uint64_t b = opponent * 0xC2B2'AE3D'27D4'EB4FULL;
        const uint64_t t = static_cast<uint64_t>(static_cast<uint32_t>(tag));
        uint64_t h = (a ^ std::rotl(b, 31) ^ (t * 0x94D0'49BB'1331'11EBULL)) * 0xD6E8'FEB8'6659'FD93ULL;
        h ^= h >> 32;
        return h;
    }

    bool is_in_flight(uint64_t own, uint64_t opponent, int32_t tag, int32_t min_depth) const noexcept {
        const uint64_t h = hash_position(own, opponent, tag);
        const size_t idx = static_cast<size_t>(h & MASK);
        const uint64_t cur = slots_[idx].load(std::memory_order_relaxed);
        if ((cur & 0xFFULL) == 0ULL) {
            return false;
        }
        const uint64_t fp50 = (h >> 14) | 1ULL;
        return (cur >> 14) == fp50 && static_cast<int32_t>((cur >> 8) & 0x3FULL) >= min_depth;
    }

    bool all_clear() const noexcept {
        for (size_t i = 0; i < SLOTS; ++i) {
            if ((slots_[i].load(std::memory_order_relaxed) & 0xFFULL) != 0ULL) {
                return false;
            }
        }
        return true;
    }

    class Guard {
    public:
        Guard() noexcept = default;

        Guard(InFlightTable* tbl, uint64_t own, uint64_t opponent, int32_t tag, int32_t depth) noexcept {
            if (tbl != nullptr) {
                arm(*tbl, own, opponent, tag, depth);
            }
        }

        void arm(InFlightTable& tbl, uint64_t own, uint64_t opponent, int32_t tag, int32_t depth) noexcept {
            const uint64_t h = hash_position(own, opponent, tag);
            const size_t idx = static_cast<size_t>(h & MASK);
            const uint64_t fp50 = (h >> 14) | 1ULL;
            const uint64_t key56 = (fp50 << 6) | static_cast<uint64_t>(depth & 0x3F);
            auto& cell = tbl.slots_[idx];
            uint64_t cur = cell.load(std::memory_order_relaxed);
            for (int tries = 0; tries < 4; ++tries) {
                const uint64_t rc = cur & 0xFFULL;
                if (rc == 0ULL) {
                    const uint64_t desired = (key56 << 8) | 1ULL;
                    if (cell.compare_exchange_weak(cur, desired, std::memory_order_acquire, std::memory_order_relaxed)) {
                        slot_ = &cell;
                        return;
                    }
                } else if ((cur >> 8) == key56 && rc < 255ULL) {
                    if (cell.compare_exchange_weak(cur, cur + 1ULL, std::memory_order_acquire, std::memory_order_relaxed)) {
                        slot_ = &cell;
                        return;
                    }
                } else {
                    return;
                }
            }
        }

        ~Guard() noexcept {
            if (slot_ != nullptr) {
                slot_->fetch_sub(1ULL, std::memory_order_release);
            }
        }

        Guard(const Guard&) = delete;
        Guard& operator=(const Guard&) = delete;

    private:
        std::atomic<uint64_t>* slot_{nullptr};
    };

private:
    alignas(64) std::atomic<uint64_t> slots_[SLOTS];
};

} // namespace stello::search
