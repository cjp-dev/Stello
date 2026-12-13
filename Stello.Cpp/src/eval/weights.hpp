#pragma once

#include "core/bits.hpp"
#include "eval/patterns.hpp"

#include <algorithm>
#include <array>
#include <bit>
#include <cstdint>
#include <filesystem>
#include <optional>
#include <span>
#include <string>
#include <vector>

namespace stello::eval {

inline constexpr size_t MOBILITY_SLOTS_PER_SIDE = 48;
inline constexpr size_t MOBILITY_WEIGHTS_PER_STAGE = 2 * MOBILITY_SLOTS_PER_SIDE;
inline constexpr size_t MOBILITY_2D_BINS = 16;
inline constexpr size_t MOBILITY_2D_RESIDUALS_PER_STAGE = MOBILITY_2D_BINS * MOBILITY_2D_BINS;
inline constexpr size_t MOBILITY_2D_TABLE_STRIDE = MOBILITY_SLOTS_PER_SIDE * MOBILITY_SLOTS_PER_SIDE;

constexpr size_t coarse_mob_bin(uint32_t mobility) noexcept {
    if (mobility <= 9U) return static_cast<size_t>(mobility);
    if (mobility <= 11U) return 10U;
    if (mobility <= 13U) return 11U;
    if (mobility <= 16U) return 12U;
    if (mobility <= 20U) return 13U;
    if (mobility <= 25U) return 14U;
    return 15U;
}

enum class EvalErrorKind : uint8_t {
    None = 0,
    Io,
    Gzip,
    NotAnEvaluationFile,
    UnknownPatternSet,
    CutShort,
    DoesNotFit,
};

struct EvalError {
    EvalErrorKind kind{EvalErrorKind::None};
    std::string detail;

    bool ok() const noexcept { return kind == EvalErrorKind::None; }
    std::string message() const;
};

class EvalWeights {
public:
    static std::optional<EvalWeights> create(
        const PatternSet* set,
        std::span<const uint8_t> stage_of_discs,
        int32_t units_per_disc,
        std::span<const std::vector<int16_t>> stage_tables,
        EvalError* error = nullptr,
        std::span<const std::vector<int16_t>> mobility_tables = {},
        std::span<const std::vector<int16_t>> mobility_2d_residuals = {}
    );

    static const EvalWeights& built_in();
    static std::span<const uint8_t> built_in_file() noexcept;

    static std::optional<EvalWeights> load(const std::filesystem::path& path, EvalError* error = nullptr);
    static std::optional<EvalWeights> read(
        std::span<const uint8_t> compressed,
        EvalError* error = nullptr,
        bool permute_packed = true
    );
    static std::array<uint8_t, 65> even_stages(int32_t stages);

    const PatternSet& set() const noexcept { return *set_; }
    size_t stages() const noexcept { return stages_; }
    int32_t units_per_disc() const noexcept { return units_per_disc_; }
    bool has_mobility() const noexcept { return !mob_weights_.empty(); }
    bool has_mobility_2d() const noexcept { return has_mob_2d_; }
    bool packed_vpaddw_safe() const noexcept { return packed_vpaddw_safe_; }

    size_t stage_of(uint32_t discs) const noexcept {
        return static_cast<size_t>(stage_of_discs_[discs]);
    }

    const int32_t* packed_weights_for_discs(uint32_t discs) const noexcept {
        return parity_ptrs_[discs];
    }

    /// Reconstructs raw un-bucketed, un-permuted stage weights (for test verification without doubling RAM).
    std::vector<int16_t> stage_weights_copy(size_t stage) const;

    std::span<const int16_t> stage_mobility_weights(size_t stage) const noexcept {
        if (mob_weights_.empty()) {
            return {};
        }
        return {mob_weights_.data() + stage * MOBILITY_WEIGHTS_PER_STAGE, MOBILITY_WEIGHTS_PER_STAGE};
    }

    int32_t mobility_bonus(size_t stage, uint32_t own_mobility, uint32_t opponent_mobility) const noexcept {
        if (mob_2d_table_.empty()) {
            return 0;
        }
        const size_t om = static_cast<size_t>((std::min)(own_mobility, static_cast<uint32_t>(MOBILITY_SLOTS_PER_SIDE - 1U)));
        const size_t pm = static_cast<size_t>((std::min)(opponent_mobility, static_cast<uint32_t>(MOBILITY_SLOTS_PER_SIDE - 1U)));
        return static_cast<int32_t>(mob_2d_table_[(stage * MOBILITY_SLOTS_PER_SIDE + om) * MOBILITY_SLOTS_PER_SIDE + pm]);
    }

    int32_t mobility_bonus_for_discs(uint32_t discs, uint32_t own_mobility, uint32_t opponent_mobility) const noexcept {
        return mobility_bonus(stage_of(discs), own_mobility, opponent_mobility);
    }

    int32_t evaluate(uint64_t own, uint64_t opponent) const noexcept {
        const uint32_t discs = static_cast<uint32_t>(std::popcount(own | opponent));
        const int32_t* const pw = parity_ptrs_[discs];
        const bool is_odd = (discs & 1U) != 0U;
        int32_t sum = !is_odd
            ? set_->sum_weights_packed(own, opponent, pw, false)
            : set_->sum_weights_packed(opponent, own, pw, true);
        if (!mob_weights_.empty()) {
            const uint32_t om = static_cast<uint32_t>(std::popcount(stello::bits::legal_moves(own, opponent)));
            const uint32_t pm = static_cast<uint32_t>(std::popcount(stello::bits::legal_moves(opponent, own)));
            sum += mobility_bonus(stage_of(discs), om, pm);
        }
        return sum;
    }

private:
    const PatternSet* set_{nullptr};
    std::array<uint8_t, 65> stage_of_discs_{};
    int32_t units_per_disc_{0};
    size_t stages_{0};
    std::vector<int32_t> weights_;
    std::vector<int16_t> mob_weights_;
    std::vector<int16_t> mob_2d_table_;
    std::array<const int32_t*, 65> parity_ptrs_{};
    std::vector<uint32_t> stage_even_slot_;
    std::vector<uint32_t> stage_odd_slot_;
    bool packed_vpaddw_safe_{false};
    bool has_mob_2d_{false};
};

} // namespace stello::eval
