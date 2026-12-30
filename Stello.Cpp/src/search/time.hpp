#pragma once

#include "search/limits.hpp"

#include <algorithm>
#include <cmath>
#include <cstdint>
#include <limits>
#include <optional>

namespace stello::time {

inline constexpr int64_t MAX_TIME_MS = (std::numeric_limits<int64_t>::max)() / 1024;

inline constexpr int64_t clamp_time_ms(int64_t ms) noexcept {
    return (std::clamp)(ms, int64_t{0}, MAX_TIME_MS);
}

inline constexpr int64_t clamp_add_ms(int64_t a, int64_t b) noexcept {
    const int64_t max_val = (std::numeric_limits<int64_t>::max)();
    if (a >= max_val - b) {
        return MAX_TIME_MS;
    }
    return clamp_time_ms(a + b);
}

/// C#: `TimeBudget`. Milliseconds since the search started; `INT64_MAX` is no limit.
struct TimeBudget {
    int64_t soft_ms;
    int64_t hard_ms;

    static constexpr TimeBudget unlimited() noexcept {
        return {
            (std::numeric_limits<int64_t>::max)(),
            (std::numeric_limits<int64_t>::max)(),
        };
    }

    constexpr TimeBudget with_soft_percent(std::optional<int32_t> percent, int64_t offset_ms) const noexcept {
        if (percent.has_value() && hard_ms != (std::numeric_limits<int64_t>::max)()) {
            const int64_t pct = (std::clamp)(static_cast<int64_t>(*percent), int64_t{0}, int64_t{100});
            const int64_t clamped_offset = (std::clamp)(offset_ms, int64_t{0}, hard_ms);
            const int64_t span = (std::min)(hard_ms - clamped_offset, MAX_TIME_MS);
            return {
                clamp_add_ms(clamped_offset, span * pct / 100),
                hard_ms,
            };
        }
        return *this;
    }

    friend constexpr bool operator==(const TimeBudget&, const TimeBudget&) noexcept = default;
};

/// The number of empty squares where the ending is usually solved, for the time left on the clock and the threads. Measured in
/// Plans/game-clock-findings.md (25 to 29 empty squares) and set about one lower, so that a late solve doesn't run short.
inline double solve_empties(int64_t remaining_ms, uint32_t threads) noexcept {
    const double clock = static_cast<double>((std::max)(remaining_ms, int64_t{1})) / 15'000.0;
    const double workers = static_cast<double>((std::max)(threads, uint32_t{1}));
    return (std::clamp)(24.0 + std::log2(clock) + 2.0 / 3.0 * std::log2(workers), 6.0, 34.0);
}

/// Shares the clock over the moves until the ending is solved; the moves after that take almost no time. A move gets 54 % of an
/// even share: the rest pays for extended moves and for the solve. The middle of the game gets more than the opening.
inline TimeBudget for_game(int64_t remaining_ms, int32_t empties, uint32_t threads) noexcept {
    remaining_ms = (remaining_ms < 0) ? int64_t{10} : clamp_time_ms(remaining_ms);
    const double moves = (std::max)(2.0, (empties - solve_empties(remaining_ms, threads)) / 2.0);
    const double share = 0.54 * (empties > 44 ? 0.85 : empties >= 36 ? 1.25 : 1.0);
    const auto move_time = static_cast<int64_t>(static_cast<double>(remaining_ms) / moves * share);
    return {move_time / 15 * 10 + (move_time % 15) * 10 / 15, move_time};
}

inline TimeBudget for_midgame(const SearchLimits& limits, int32_t empties) noexcept {
    switch (limits.mode()) {
        case TimeControlMode::TimePerMove: {
            const int64_t ms = clamp_time_ms(limits.time_ms());
            return {ms / 3 * 2 + (ms % 3) * 2 / 3, ms};
        }
        case TimeControlMode::TimePerGame:
            return for_game(limits.time_ms(), empties, limits.threads());
        default:
            return TimeBudget::unlimited();
    }
}

inline TimeBudget for_endgame(const SearchLimits& limits, TimeBudget midgame, int64_t elapsed_ms) noexcept {
    if (limits.mode() != TimeControlMode::TimePerGame) {
        return midgame;
    }

    const int64_t clamped_elapsed = clamp_time_ms(elapsed_ms);
    int64_t rest = 10;
    if (limits.time_ms() >= 0) {
        const int64_t clamped_limit = clamp_time_ms(limits.time_ms());
        rest = (clamped_limit < clamped_elapsed) ? 10 : (clamped_limit - clamped_elapsed);
    }

    const int64_t move_time = rest / 2;
    return {
        clamp_add_ms(clamped_elapsed, move_time / 15 * 10 + (move_time % 15) * 10 / 15),
        clamp_add_ms(clamped_elapsed, move_time),
    };
}

inline TimeBudget for_solver(
    const SearchLimits& limits,
    TimeBudget midgame,
    int64_t elapsed_ms,
    std::optional<int32_t> soft_percent
) noexcept {
    const int64_t offset_ms = (limits.mode() == TimeControlMode::TimePerGame) ? elapsed_ms : 0;
    return for_endgame(limits, midgame, elapsed_ms).with_soft_percent(soft_percent, offset_ms);
}

inline TimeBudget for_solver_capped(
    const SearchLimits& limits,
    TimeBudget midgame,
    int64_t elapsed_ms,
    std::optional<int32_t> soft_percent,
    int64_t max_span_ms
) noexcept {
    if (limits.mode() != TimeControlMode::TimePerGame) {
        return for_solver(limits, midgame, elapsed_ms, soft_percent);
    }
    const int64_t clamped_elapsed = clamp_time_ms(elapsed_ms);
    int64_t rest = 10;
    if (limits.time_ms() >= 0) {
        const int64_t clamped_limit = clamp_time_ms(limits.time_ms());
        rest = (clamped_limit < clamped_elapsed) ? 10 : (clamped_limit - clamped_elapsed);
    }
    const int64_t uncapped_span = rest / 2;
    const int64_t capped_span = (max_span_ms >= 0)
        ? (std::min)(uncapped_span, clamp_time_ms(max_span_ms))
        : uncapped_span;
    const TimeBudget base{
        clamp_add_ms(clamped_elapsed, capped_span / 15 * 10 + (capped_span % 15) * 10 / 15),
        clamp_add_ms(clamped_elapsed, capped_span),
    };
    return base.with_soft_percent(soft_percent, clamped_elapsed);
}

// Calibrated on midgame-exact (24-28 empties) cal/val splits + 30-empty boards for TimePerGame:
// median wld_ms / stage4_ms is 0.46-0.70; tight margins (|stage4_score| < 6) need a 12x bound, while
// clear margins (|stage4_score| >= 6) prove reliably within 4x stage4_ms.
inline int64_t estimate_wld_ms_after_stage4(
    int32_t empties,
    int64_t stage4_ms,
    int32_t stage4_score
) noexcept {
    if (empties <= 14) {
        return 1;
    }
    const int64_t base_ms = (std::max<int64_t>)(stage4_ms, int64_t{1});
    const int64_t mult = (std::abs(stage4_score) < 6) ? int64_t{12} : int64_t{4};
    if (base_ms > MAX_TIME_MS / mult) {
        return MAX_TIME_MS;
    }
    return base_ms * mult;
}

inline bool should_admit_wld_after_stage4(
    int32_t empties,
    int64_t stage4_ms,
    int32_t stage4_score,
    int64_t capped_rem_ms
) noexcept {
    if (capped_rem_ms <= 0) {
        return false;
    }
    return estimate_wld_ms_after_stage4(empties, stage4_ms, stage4_score) <= capped_rem_ms;
}

inline bool should_admit_exact_after_wld(
    int32_t empties,
    int64_t stage4_ms,
    int64_t wld_ms,
    int64_t rem_exact_ms
) noexcept {
    if (rem_exact_ms <= 0) {
        return false;
    }
    if (empties < 28) {
        return true;
    }
    const int64_t base_ms = (std::max<int64_t>)((std::max<int64_t>)(stage4_ms, wld_ms), int64_t{1});
    if (base_ms > MAX_TIME_MS / 8) {
        return false;
    }
    return base_ms * 8 <= rem_exact_ms;
}

} // namespace stello::time
