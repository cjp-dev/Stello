#pragma once

#include "endgame/stable.hpp"
#include "eval/eval.hpp"
#include "search/kernel.hpp"

#include <algorithm>
#include <array>
#include <bit>
#include <limits>
#include <optional>
#include <utility>

namespace stello::search {

namespace detail::endgame_search {

inline constexpr std::array<uint64_t, 4> QUADRANTS = {
    0x0000'0000'0F0F'0F0FULL,
    0x0000'0000'F0F0'F0F0ULL,
    0x0F0F'0F0F'0000'0000ULL,
    0xF0F0'F0F0'0000'0000ULL,
};

constexpr std::array<uint64_t, 16> create_parity_masks() noexcept {
    std::array<uint64_t, 16> masks{};
    for (size_t p = 0; p < 16; ++p) {
        uint64_t m = 0;
        for (size_t q = 0; q < 4; ++q) {
            if ((p & (size_t{1} << q)) != 0) {
                m |= QUADRANTS[q];
            }
        }
        masks[p] = m;
    }
    return masks;
}
inline constexpr auto PARITY_MASKS = create_parity_masks();

inline constexpr size_t DEEP_MOVES = MAX_MOVES;
inline constexpr size_t LOCAL_MOVES = static_cast<size_t>(END_LOCAL_EMPTIES);

template <cpu::CpuTier Tier>
inline std::optional<int32_t> stability_cut(uint64_t own, uint64_t opponent, int32_t alpha, int32_t empties) {
    if (alpha >= endgame::bits::STABILITY_THRESHOLD_NWS[static_cast<size_t>(64 - empties)]) {
        const int32_t limit = 64 - 2 * static_cast<int32_t>(std::popcount(Kernel<Tier>::stable_of(opponent, own)));
        if (limit <= alpha) {
            return limit;
        }
    }
    return std::nullopt;
}

struct LocalMove {
    uint64_t flips;
    uint64_t replies;
    int32_t value;
    uint16_t square;
    uint16_t slot;
};
static_assert(sizeof(LocalMove) == 24);

template <typename MoveT>
inline std::pair<uint64_t, uint64_t> child_pos(uint64_t own, uint64_t opponent, const MoveT& mv) noexcept {
    return {opponent ^ mv.flips, own ^ mv.flips ^ (uint64_t{1} << mv.square)};
}

template <cpu::CpuTier Tier, typename MoveT = EndMove>
inline bool fill_end_moves(uint64_t own, uint64_t opponent, uint64_t legal, std::span<MoveT> moves) noexcept {
    for (size_t idx = 0; idx < moves.size(); ++idx) {
        const uint32_t square = static_cast<uint32_t>(std::countr_zero(legal));
        legal &= (legal - 1ULL);
        const uint64_t flipped = Kernel<Tier>::flips(own, opponent, square);
        if (flipped == opponent) {
            return true;
        }
        moves[idx].square = static_cast<decltype(moves[idx].square)>(square);
        moves[idx].value = 0;
        moves[idx].flips = flipped;
        moves[idx].replies = endgame::bits::LEGAL_UNDEFINED;
    }
    return false;
}

template <typename MoveT>
inline void swap_next_best(std::span<MoveT> moves, size_t start) noexcept {
    size_t top = start;
    for (size_t i = start + 1; i < moves.size(); ++i) {
        if (moves[i].value > moves[top].value) {
            top = i;
        }
    }
    if (top != start) {
        std::swap(moves[start], moves[top]);
    }
}

template <typename MoveT>
inline size_t undone_first(std::span<MoveT> moves, uint64_t done) noexcept {
    if (done == 0) {
        return moves.size();
    }
    size_t remaining = 0;
    for (size_t i = 0; i < moves.size(); ++i) {
        if ((done & (uint64_t{1} << moves[i].square)) == 0) {
            if (remaining != i) {
                std::swap(moves[remaining], moves[i]);
            }
            ++remaining;
        }
    }
    return remaining;
}

template <cpu::CpuTier Tier>
STELLO_FORCEINLINE int32_t disc_score_after_move(
    const eval::EvalWeights& weights,
    const eval::PatternState& parent_state,
    uint32_t parent_discs,
    uint32_t square,
    uint64_t move_flips,
    uint64_t child_own,
    uint64_t child_opponent,
    uint64_t child_legal
) noexcept {
    const uint32_t child_discs = parent_discs + 1U;
    const int32_t* const child_w = weights.packed_weights_for_discs(child_discs);
    const bool parent_is_even = (parent_discs & 1U) == 0U;
    int32_t raw = Kernel<Tier>::sum_eval_after_move(
        weights.set(), parent_state, parent_is_even, square, move_flips, child_w, parent_is_even,
        weights.packed_vpaddw_safe());
    if (weights.has_mobility()) {
        const uint32_t m_own = static_cast<uint32_t>(std::popcount(child_legal));
        const uint32_t m_opp = static_cast<uint32_t>(std::popcount(Kernel<Tier>::legal_moves(child_opponent, child_own)));
        raw += weights.mobility_bonus_for_discs(child_discs, m_own, m_opp);
    }
    return std::clamp(raw / weights.units_per_disc(), -64, 64);
}

inline constexpr std::array<int32_t, 64> EDAX_SQUARE_VALUE = {
    18,  4, 16, 12, 12, 16,  4, 18,
     4,  2,  6,  8,  8,  6,  2,  4,
    16,  6, 14, 10, 10, 14,  6, 16,
    12,  8, 10,  0,  0, 10,  8, 12,
    12,  8, 10,  0,  0, 10,  8, 12,
    16,  6, 14, 10, 10, 14,  6, 16,
     4,  2,  6,  8,  8,  6,  2,  4,
    18,  4, 16, 12, 12, 16,  4, 18,
};

inline int32_t edax_corner_stability(uint64_t p) noexcept {
    const uint32_t p2187 = static_cast<uint32_t>((p >> 48) | (p << 16));
    uint32_t stable = 0x0081'8100U & p2187;
    stable |= ((((stable * 5U) >> 1) & 0x0042'4200U) | (stable << 8) | (stable >> 8)) & p2187;
    return static_cast<int32_t>(std::popcount(stable));
}

inline int32_t edax_fast_value(
    uint32_t square,
    uint64_t child_opponent,
    int32_t weighted_replies,
    int32_t pot_mob,
    int32_t par,
    int32_t parity_weight
) noexcept {
    return (36 - weighted_replies) * (1 << 15)
         + edax_corner_stability(child_opponent) * (1 << 11)
         + (36 - pot_mob) * (1 << 5)
         + EDAX_SQUARE_VALUE[square]
         + (((par & endgame::bits::QUADRANT_BIT[square]) != 0) ? parity_weight : 0);
}

inline size_t make_end_children(
    uint64_t own,
    uint64_t opponent,
    int32_t empties,
    std::span<EndMove> moves,
    size_t from,
    uint64_t done,
    std::array<EndgameChild, DEEP_MOVES>& out
) noexcept {
    size_t child_count = 0;
    for (size_t i = from; i < moves.size(); ++i) {
        swap_next_best(moves, i);
        const EndMove mv = moves[i];
        if ((done & (uint64_t{1} << mv.square)) == 0) {
            const auto [child_own, child_opponent] = child_pos(own, opponent, mv);
            out[child_count] = EndgameChild{
                child_own,
                child_opponent,
                empties - 1,
                mv.replies,
                static_cast<int32_t>(mv.square),
            };
            ++child_count;
        }
    }
    return child_count;
}

} // namespace detail::endgame_search

template <cpu::CpuTier Tier>
AbortResult<int32_t> Kernel<Tier>::solve_child(
    Searcher& s,
    uint64_t own,
    uint64_t opponent,
    int32_t alpha,
    int32_t beta,
    int32_t empties
) {
    if (beta - alpha == 1) {
        return end_null(s, own, opponent, alpha, empties, endgame::bits::LEGAL_UNDEFINED);
    }
    return end_window(s, own, opponent, alpha, beta, empties, false);
}

template <cpu::CpuTier Tier>
AbortResult<int32_t> Kernel<Tier>::end_null(
    Searcher& s,
    uint64_t own,
    uint64_t opponent,
    int32_t alpha,
    int32_t empties,
    uint64_t legal
) {
    if (empties <= 4) {
        return solve_shallow(s, own, opponent, alpha, alpha + 1, empties, false);
    }
    const int32_t local_cutoff = (s.end_mpc_stage > 0) ? SEL_END_LOCAL_EMPTIES : END_LOCAL_EMPTIES;
    if (empties <= local_cutoff) {
        return end_local(s, own, opponent, alpha, false, legal, empties);
    }
    return end_deep(s, own, opponent, alpha, empties, false, legal);
}

template <cpu::CpuTier Tier>
AbortResult<int32_t> Kernel<Tier>::end_window(
    Searcher& s,
    uint64_t own,
    uint64_t opponent,
    int32_t alpha,
    int32_t beta,
    int32_t empties,
    bool passed
) {
    using namespace detail::endgame_search;

    if (empties <= END_FAST_EMPTIES) {
        return solve_shallow(s, own, opponent, alpha, beta, empties, passed);
    }

    const uint64_t nodes_start = s.nodes;
    STELLO_TRY_VOID_I32(s.count_node());
    const uint64_t legal = legal_moves(own, opponent);
    if (legal == 0) {
        if (passed) {
            s.evaluations += 1;
            STELLO_RETURN_OK_R(int32_t, final_score(own, opponent));
        }
        STELLO_TRY_ASSIGN_I32(const int32_t sc, end_window(s, opponent, own, -beta, -alpha, empties, true));
        STELLO_RETURN_OK_R(int32_t, -sc);
    }

    if (!passed && beta >= endgame::bits::STABILITY_THRESHOLD[static_cast<size_t>(64 - empties)]) {
        const int32_t limit = 64 - 2 * static_cast<int32_t>(std::popcount(stable_of(opponent, own)));
        if (limit <= alpha) {
            STELLO_RETURN_OK_R(int32_t, limit);
        }
        if (limit < beta) {
            beta = limit;
        }
    }

    int32_t hash_move = -1;
    const uint8_t req_sel = (s.end_mpc_stage > 0) ? static_cast<uint8_t>(s.end_mpc_stage) : SEL_EXACT;
    const uint8_t sub_sel = (empties < SEL_END_MPC_MIN_EMPTIES) ? SEL_EXACT : req_sel;
    if (const auto entry = s.endgame_table->get_at_root(own, opponent, ENDGAME_TT_TAG, s.root_empties)) {
        if (static_cast<int32_t>(entry->depth) >= empties && entry->selectivity >= sub_sel) {
            const int32_t lo = static_cast<int32_t>(entry->lower);
            const int32_t hi = static_cast<int32_t>(entry->upper);
            if (lo == hi) {
                STELLO_RETURN_OK_R(int32_t, lo);
            }
            if (lo > TT_SCORE_MIN && lo >= beta) {
                STELLO_RETURN_OK_R(int32_t, lo);
            }
            if (hi < TT_SCORE_MAX && hi <= alpha) {
                STELLO_RETURN_OK_R(int32_t, hi);
            }
            if (lo > alpha) {
                alpha = lo;
            }
            if (hi < beta) {
                beta = hi;
            }
            if (alpha >= beta) {
                STELLO_RETURN_OK_R(int32_t, alpha);
            }
        }
        hash_move = static_cast<int32_t>(entry->mv);
    }

    if (!passed && empties >= SEL_END_MPC_MIN_EMPTIES && s.end_mpc_stage > 0 && s.probcut_level == 0 && s.end_probcut_errors != nullptr) {
        STELLO_TRY_ASSIGN_I32(const auto cut, try_end_probcut(s, own, opponent, alpha, beta, empties));
        if (cut.has_value()) {
            STELLO_RETURN_OK_R(int32_t, *cut);
        }
    }

    const size_t count = static_cast<size_t>(std::popcount(legal));
    std::array<EndMove, DEEP_MOVES> list;
    std::span<EndMove> moves(list.data(), count);
    if (fill_end_moves<Tier>(own, opponent, legal, moves)) {
        STELLO_RETURN_OK_R(int32_t, 64);
    }

    const int32_t alpha_start = alpha;
    int32_t best = -END_INFINITY;
    int32_t best_move = -1;
    uint64_t done = 0;

    if (empties >= END_ETC_MIN_EMPTIES) {
        const uint8_t child_sel = (empties - 1 < SEL_END_MPC_MIN_EMPTIES) ? SEL_EXACT : req_sel;
        for (const auto& mv : moves) {
            const auto [child_own, child_opponent] = child_pos(own, opponent, mv);
            if (const auto entry = s.endgame_table->get_at_root(child_own, child_opponent, ENDGAME_TT_TAG, s.root_empties)) {
                if (static_cast<int32_t>(entry->depth) >= empties - 1 && entry->selectivity >= child_sel) {
                    if (entry->upper < TT_SCORE_MAX) {
                        const int32_t low_bound = -static_cast<int32_t>(entry->upper);
                        if (low_bound >= beta) {
                            STELLO_RETURN_OK_R(int32_t, low_bound);
                        }
                    }
                }
            }
        }
    }

    const size_t rem_count = (done != 0) ? undone_first(moves, done) : count;
    std::span<EndMove> remaining = moves.subspan(0, rem_count);

    if (rem_count > 1) {
        const int32_t depth = (std::min)(empties >> 3, 2);
        const int32_t order_alpha = -(std::min)(beta + 8, 64);
        const int32_t order_beta = -(std::max)(alpha - 12, -64);

        for (auto& mv : remaining) {
            if (static_cast<int32_t>(mv.square) == hash_move) {
                mv.value = ORDER_HASH_MOVE;
                continue;
            }

            const auto [child_own, child_opponent] = child_pos(own, opponent, mv);
            int32_t pot = 0;
            legal_and_potential(child_own, child_opponent, mv.replies, pot);
            STELLO_TRY_ASSIGN_I32(
                const int32_t ov,
                ordering_value(s, child_own, child_opponent, depth, order_alpha, order_beta, mv.replies));
            mv.value = (ORDER_OFFSET - endgame::bits::weighted_moves(mv.replies)) * ORDER_MOBILITY
                     + (ORDER_OFFSET - pot) * ORDER_POTENTIAL_MOBILITY
                     + (64 - ov) * (ORDER_VALUE + depth * ORDER_VALUE_DEEP);
        }
    }

    for (size_t i = 0; i < rem_count; ++i) {
        if (i >= 1 && empties > YBWC_END_MIN_EMPTIES && s.may_split(rem_count - i)) {
            STELLO_TRY_VOID_I32(split_endgame(s, own, opponent, empties, remaining, i, 0, alpha, beta, best, best_move));
            break;
        }

        swap_next_best(remaining, i);
        const EndMove mv = remaining[i];
        const auto [child_own, child_opponent] = child_pos(own, opponent, mv);
        int32_t score = 0;

        if (i == 0) {
            STELLO_TRY_ASSIGN_I32(const int32_t sc, end_window(s, child_own, child_opponent, -beta, -alpha, empties - 1, false));
            score = -sc;
        } else {
            STELLO_TRY_ASSIGN_I32(const int32_t s_null, end_null(s, child_own, child_opponent, -alpha - 1, empties - 1, mv.replies));
            const int32_t probe = -s_null;
            if (probe > alpha && probe < beta) {
                STELLO_TRY_ASSIGN_I32(const int32_t s_full, end_window(s, child_own, child_opponent, -beta, -probe, empties - 1, false));
                score = -s_full;
            } else {
                score = probe;
            }
        }

        if (score > best) {
            best = score;
            best_move = static_cast<int32_t>(mv.square);
            if (best > alpha) {
                alpha = best;
                if (alpha >= beta) {
                    break;
                }
            }
        }
    }

    s.endgame_table->store_bounds_at_root(
        own, opponent, ENDGAME_TT_TAG, empties, sub_sel, alpha_start, beta, best, best_move, s.root_empties,
        search_cost(s.nodes - nodes_start));
    STELLO_RETURN_OK_R(int32_t, best);
}

template <cpu::CpuTier Tier>
AbortResult<int32_t> Kernel<Tier>::end_deep(
    Searcher& s,
    uint64_t own,
    uint64_t opponent,
    int32_t alpha,
    int32_t empties,
    bool passed,
    uint64_t legal
) {
    using namespace detail::endgame_search;

    const int32_t local_cutoff = (s.end_mpc_stage > 0) ? SEL_END_LOCAL_EMPTIES : END_LOCAL_EMPTIES;
    if (empties <= local_cutoff) {
        return end_local(s, own, opponent, alpha, passed, legal, empties);
    }

    const uint64_t nodes_start = s.nodes;
    STELLO_TRY_VOID_I32(s.count_node());
    if (legal == endgame::bits::LEGAL_UNDEFINED) {
        legal = legal_moves(own, opponent);
    }

    if (legal == 0) {
        if (passed) {
            s.evaluations += 1;
            STELLO_RETURN_OK_R(int32_t, final_score(own, opponent));
        }
        STELLO_TRY_ASSIGN_I32(const int32_t sc, end_deep(s, opponent, own, -alpha - 1, empties, true, endgame::bits::LEGAL_UNDEFINED));
        STELLO_RETURN_OK_R(int32_t, -sc);
    }

    if (!passed) {
        if (const auto cut = stability_cut<Tier>(own, opponent, alpha, empties)) {
            STELLO_RETURN_OK_R(int32_t, *cut);
        }
    }

    int32_t hash_move = -1;
    const uint8_t req_sel = (s.end_mpc_stage > 0) ? static_cast<uint8_t>(s.end_mpc_stage) : SEL_EXACT;
    const uint8_t sub_sel = (empties < SEL_END_MPC_MIN_EMPTIES) ? SEL_EXACT : req_sel;
    if (const auto entry = s.endgame_table->get_at_root(own, opponent, ENDGAME_TT_TAG, s.root_empties)) {
        if (static_cast<int32_t>(entry->depth) >= empties && entry->selectivity >= sub_sel) {
            const int32_t lo = static_cast<int32_t>(entry->lower);
            const int32_t hi = static_cast<int32_t>(entry->upper);
            if (lo > TT_SCORE_MIN && lo > alpha) {
                STELLO_RETURN_OK_R(int32_t, lo);
            }
            if (hi < TT_SCORE_MAX && hi <= alpha) {
                STELLO_RETURN_OK_R(int32_t, hi);
            }
        }
        hash_move = static_cast<int32_t>(entry->mv);
    }

    if (!passed && empties >= SEL_END_MPC_MIN_EMPTIES && s.end_mpc_stage > 0 && s.probcut_level == 0 && s.end_probcut_errors != nullptr) {
        STELLO_TRY_ASSIGN_I32(const auto cut, try_end_probcut(s, own, opponent, alpha, alpha + 1, empties));
        if (cut.has_value()) {
            STELLO_RETURN_OK_R(int32_t, *cut);
        }
    }

    const size_t count = static_cast<size_t>(std::popcount(legal));
    std::array<EndMove, DEEP_MOVES> list;
    std::span<EndMove> moves(list.data(), count);
    if (fill_end_moves<Tier>(own, opponent, legal, moves)) {
        STELLO_RETURN_OK_R(int32_t, 64);
    }

    int32_t best = -END_INFINITY;
    int32_t best_move = -1;
    uint64_t done = 0;
    bool hash_move_searched = false;

    const bool use_etc = (empties >= END_ETC_MIN_EMPTIES);
    if (use_etc) {
        const uint8_t child_sel = (empties - 1 < SEL_END_MPC_MIN_EMPTIES) ? SEL_EXACT : req_sel;
        for (const auto& mv : moves) {
            const auto [child_own, child_opponent] = child_pos(own, opponent, mv);
            s.endgame_table->prefetch(child_own, child_opponent, ENDGAME_TT_TAG);
        }
        for (const auto& mv : moves) {
            const auto [child_own, child_opponent] = child_pos(own, opponent, mv);
            const auto entry = s.endgame_table->get_at_root(child_own, child_opponent, ENDGAME_TT_TAG, s.root_empties);
            if (!entry.has_value()
                || static_cast<int32_t>(entry->depth) < empties - 1
                || entry->selectivity < child_sel)
            {
                continue;
            }
            if (entry->upper < TT_SCORE_MAX) {
                const int32_t low_bound = -static_cast<int32_t>(entry->upper);
                if (low_bound > alpha) {
                    STELLO_RETURN_OK_R(int32_t, low_bound);
                }
            }
            if (entry->lower > TT_SCORE_MIN) {
                const int32_t high_bound = -static_cast<int32_t>(entry->lower);
                if (high_bound <= alpha) {
                    if (high_bound > best) {
                        best = high_bound;
                        best_move = static_cast<int32_t>(mv.square);
                    }
                    done |= uint64_t{1} << mv.square;
                }
            }
        }
    }

    const bool direct_local = (empties - 1 <= local_cutoff);
    if (hash_move >= 0 && hash_move < 64 && ((legal & ~done) & (uint64_t{1} << hash_move)) != 0) {
        for (const auto& mv : moves) {
            if (static_cast<int32_t>(mv.square) == hash_move) {
                const auto [child_own, child_opponent] = child_pos(own, opponent, mv);
                STELLO_TRY_ASSIGN_I32(
                    const int32_t sc,
                    direct_local
                        ? end_local(s, child_own, child_opponent, -alpha - 1, false, endgame::bits::LEGAL_UNDEFINED, empties - 1)
                        : end_deep(s, child_own, child_opponent, -alpha - 1, empties - 1, false, endgame::bits::LEGAL_UNDEFINED));
                hash_move_searched = true;
                const int32_t score = -sc;
                if (score > best) {
                    best = score;
                    best_move = hash_move;
                }
                done |= uint64_t{1} << hash_move;
                break;
            }
        }
    }

    if (best <= alpha) {
        uint64_t deferred_mask = 0;
        const int32_t depth = empties >> 4;
        const int32_t order_alpha = -(std::min)(alpha + 6, 64);
        const int32_t order_beta = -(std::max)(alpha - 16, -64);

        if (count > 1) {
            if (depth == 0) {
                const uint32_t discs = 64U - static_cast<uint32_t>(empties);
                const eval::PatternState parent_eval = eval_state_of_node(s.pattern->set(), own, opponent, discs);
                for (auto& mv : moves) {
                    if ((done & (uint64_t{1} << mv.square)) != 0) {
                        mv.value = (std::numeric_limits<int32_t>::min)();
                        continue;
                    }
                    STELLO_TRY_VOID_I32(s.count_node());
                    s.evaluations += 1;
                    const auto [child_own, child_opponent] = child_pos(own, opponent, mv);
                    mv.replies = legal_moves(child_own, child_opponent);
                    const int32_t ov = disc_score_after_move<Tier>(
                        *s.pattern, parent_eval, discs, mv.square, mv.flips, child_own, child_opponent, mv.replies);
                    mv.value = (ORDER_OFFSET - endgame::bits::weighted_moves(mv.replies)) * ORDER_NULL_MOBILITY
                             + (64 - ov) * ORDER_NULL_VALUE;
                }
            } else if (depth == 1 && s.end_mpc_stage == 0
                       && !hash_move_searched && std::popcount(legal & ~done) >= 2)
            {
                static constexpr int32_t kDeepValWeight = ORDER_NULL_VALUE + ORDER_NULL_VALUE_DEEP; // 32
                static constexpr int32_t kDeepBaseOffset = ORDER_OFFSET * ORDER_NULL_MOBILITY + 64 * kDeepValWeight; // 2694
                const uint32_t child_discs = 65U - static_cast<uint32_t>(empties);
                int32_t best_full_penalty = (std::numeric_limits<int32_t>::max)();

                for (auto& mv : moves) {
                    const uint64_t sq_bit = uint64_t{1} << mv.square;
                    if ((done & sq_bit) != 0) {
                        mv.value = (std::numeric_limits<int32_t>::min)();
                        continue;
                    }

                    const auto [child_own, child_opponent] = child_pos(own, opponent, mv);
                    mv.replies = legal_moves(child_own, child_opponent);
                    if (mv.replies == 0) {
                        STELLO_TRY_ASSIGN_I32(
                            const int32_t ov,
                            ordering_value(s, child_own, child_opponent, 1, order_alpha, order_beta, 0));
                        const int32_t pen = kDeepValWeight * ov;
                        if (pen < best_full_penalty) {
                            best_full_penalty = pen;
                        }
                        mv.value = kDeepBaseOffset - pen;
                        continue;
                    }

                    STELLO_TRY_VOID_I32(s.count_node());
                    const int32_t mob_pen = ORDER_NULL_MOBILITY * endgame::bits::weighted_moves(mv.replies);
                    const eval::PatternState node_eval = eval_state_of_node(
                        s.pattern->set(), child_own, child_opponent, child_discs);
                    uint64_t rleg = mv.replies;
                    int32_t v = -END_INFINITY;
                    int32_t oa = order_alpha;
                    bool deferred = false;
                    while (rleg != 0) {
                        const uint32_t rsq = static_cast<uint32_t>(std::countr_zero(rleg));
                        rleg &= (rleg - 1ULL);
                        STELLO_TRY_VOID_I32(s.count_node());
                        s.evaluations += 1;
                        const uint64_t rf = flips(child_own, child_opponent, rsq);
                        const uint64_t gco = child_opponent ^ rf;
                        const uint64_t gcp = child_own ^ rf ^ (uint64_t{1} << rsq);
                        const uint64_t gcl = legal_moves(gco, gcp);
                        const int32_t sc = disc_score_after_move<Tier>(
                            *s.pattern, node_eval, child_discs, rsq, rf, gco, gcp, gcl);
                        const int32_t rscore = -sc;
                        if (rscore > v) {
                            v = rscore;
                            if (v > oa) {
                                oa = v;
                                if (oa >= order_beta) {
                                    break;
                                }
                            }
                            if (rleg != 0 && (mob_pen + kDeepValWeight * v >= best_full_penalty)) {
                                deferred = true;
                                break;
                            }
                        }
                    }
                    if (deferred) {
                        deferred_mask |= sq_bit;
                        mv.value = (std::numeric_limits<int32_t>::min)();
                    } else {
                        const int32_t pen = mob_pen + kDeepValWeight * v;
                        if (pen < best_full_penalty) {
                            best_full_penalty = pen;
                        }
                        mv.value = kDeepBaseOffset - pen;
                    }
                }
            } else {
                for (auto& mv : moves) {
                    if ((done & (uint64_t{1} << mv.square)) != 0) {
                        mv.value = (std::numeric_limits<int32_t>::min)();
                        continue;
                    }

                    const auto [child_own, child_opponent] = child_pos(own, opponent, mv);
                    mv.replies = legal_moves(child_own, child_opponent);
                    STELLO_TRY_ASSIGN_I32(
                        const int32_t ov,
                        ordering_value(s, child_own, child_opponent, depth, order_alpha, order_beta, mv.replies));
                    mv.value = (ORDER_OFFSET - endgame::bits::weighted_moves(mv.replies)) * ORDER_NULL_MOBILITY
                             + (64 - ov) * (ORDER_NULL_VALUE + depth * ORDER_NULL_VALUE_DEEP);
                }
            }
        }

        bool searched = hash_move_searched;
        uint64_t undone = legal & ~done;
        for (size_t i = 0; i < count; ++i) {
            if (searched && empties > YBWC_END_MIN_EMPTIES && s.may_split(static_cast<size_t>(std::popcount(undone)))) {
                STELLO_TRY_VOID_I32(split_endgame(s, own, opponent, empties, moves, i, done, alpha, alpha + 1, best, best_move));
                break;
            }

            swap_next_best(moves, i);
            const EndMove mv = moves[i];
            if ((done & (uint64_t{1} << mv.square)) != 0) {
                continue;
            }

            searched = true;
            undone &= ~(uint64_t{1} << mv.square);

            const auto [child_own, child_opponent] = child_pos(own, opponent, mv);
            STELLO_TRY_ASSIGN_I32(
                const int32_t sc,
                direct_local
                    ? end_local(s, child_own, child_opponent, -alpha - 1, false, mv.replies, empties - 1)
                    : end_deep(s, child_own, child_opponent, -alpha - 1, empties - 1, false, mv.replies));
            const int32_t score = -sc;
            if (score > best) {
                best = score;
                best_move = static_cast<int32_t>(mv.square);
                if (best > alpha) {
                    break;
                }
            }
            if (deferred_mask != 0) {
                for (size_t k = i + 1; k < count; ++k) {
                    auto& dm = moves[k];
                    if ((deferred_mask & (uint64_t{1} << dm.square)) != 0) {
                        const auto [d_own, d_opp] = child_pos(own, opponent, dm);
                        STELLO_TRY_ASSIGN_I32(
                            const int32_t dov,
                            ordering_value(s, d_own, d_opp, 1, order_alpha, order_beta, dm.replies));
                        dm.value = (ORDER_OFFSET - endgame::bits::weighted_moves(dm.replies)) * ORDER_NULL_MOBILITY
                                 + (64 - dov) * (ORDER_NULL_VALUE + ORDER_NULL_VALUE_DEEP);
                    }
                }
                deferred_mask = 0;
            }
        }
    }

    s.endgame_table->store_bounds_at_root(
        own, opponent, ENDGAME_TT_TAG, empties, sub_sel, alpha, alpha + 1, best, best_move, s.root_empties,
        search_cost(s.nodes - nodes_start));
    STELLO_RETURN_OK_R(int32_t, best);
}

template <cpu::CpuTier Tier>
AbortResult<std::optional<int32_t>> Kernel<Tier>::try_end_probcut(
    Searcher& s,
    uint64_t own,
    uint64_t opponent,
    int32_t alpha,
    int32_t beta,
    int32_t empties
) {
    assert(s.end_probcut_errors != nullptr && s.end_mpc_stage > 0 && s.end_mpc_stage <= END_MPC_STAGES);
    const int32_t shallow_depth = ((empties / 3) & ~1) + (empties & 1);
    if (shallow_depth < 1) {
        STELLO_RETURN_OK_R(std::optional<int32_t>, std::nullopt);
    }

    const int32_t error = (*s.end_probcut_errors)[static_cast<size_t>(s.end_mpc_stage)][static_cast<size_t>(empties)];
    const int32_t error0 = (std::max)(eval::PATTERN_UNITS_PER_DISC, error - 4 * eval::PATTERN_UNITS_PER_DISC);

    STELLO_TRY_VOID_R(std::optional<int32_t>, s.count_node());
    s.evaluations += 1;

    const uint32_t discs = 64U - static_cast<uint32_t>(empties);
    const eval::PatternState eval_state = eval_state_of_node(s.pattern->set(), own, opponent, discs);
    const int32_t* const w = s.pattern->packed_weights_for_discs(discs);
    const int32_t static0 = eval_state_score(
        *s.pattern, eval_state, own, opponent, discs, w);

    const auto normalize_score = [](int32_t sc) noexcept -> int32_t {
        if (sc >= WIN_SCORE - 64) {
            return (sc - WIN_SCORE) * eval::PATTERN_UNITS_PER_DISC;
        }
        if (sc <= -WIN_SCORE + 64) {
            return (sc + WIN_SCORE) * eval::PATTERN_UNITS_PER_DISC;
        }
        return sc;
    };

    // Intentional mixed nesting: outer endgame MPC calls arrive at probcut_level == 0 (non-recursive).
    // Raising to 1 allows 1 inner midgame ProbCut level (< PROBCUT_MAX_LEVEL = 2), cutting 12.1x nodes on the
    // 600-probe verifier panel; isolation scored 193/400 (48.2%, 95% CI 46.1-50.4%) in a 400g 500ms match.
    ProbCutGuard guard(s.probcut_level);
    const Board pc_board(own, opponent);

    if (beta <= 64) {
        const int32_t beta_units = beta * eval::PATTERN_UNITS_PER_DISC;
        const int32_t pc_beta = beta_units + error;
        if (static0 >= beta_units + error0 && pc_beta <= 64 * eval::PATTERN_UNITS_PER_DISC) {
            STELLO_TRY_ASSIGN_R(
                std::optional<int32_t>,
                const ScoreMove high,
                search_inc(s, pc_board, Player::Black, shallow_depth - 1, 1, -1, pc_beta - 1, pc_beta, eval_state));
            if (normalize_score(high.score) >= pc_beta) {
                STELLO_RETURN_OK_R(std::optional<int32_t>, std::optional<int32_t>(beta));
            }
        }
    }

    if (alpha >= -64) {
        const int32_t alpha_units = alpha * eval::PATTERN_UNITS_PER_DISC;
        const int32_t pc_alpha = alpha_units - error;
        if (static0 <= alpha_units - error0 && pc_alpha >= -64 * eval::PATTERN_UNITS_PER_DISC) {
            STELLO_TRY_ASSIGN_R(
                std::optional<int32_t>,
                const ScoreMove low,
                search_inc(s, pc_board, Player::Black, shallow_depth - 1, 1, -1, pc_alpha, pc_alpha + 1, eval_state));
            if (normalize_score(low.score) <= pc_alpha) {
                STELLO_RETURN_OK_R(std::optional<int32_t>, std::optional<int32_t>(alpha));
            }
        }
    }

    STELLO_RETURN_OK_R(std::optional<int32_t>, std::nullopt);
}

template <cpu::CpuTier Tier>
AbortVoid Kernel<Tier>::split_endgame(
    Searcher& s,
    uint64_t own,
    uint64_t opponent,
    int32_t empties,
    std::span<EndMove> moves,
    size_t from,
    uint64_t done,
    int32_t alpha,
    int32_t beta,
    int32_t& best,
    int32_t& best_move
) {
    using namespace detail::endgame_search;

    std::array<EndgameChild, DEEP_MOVES> children;
    const size_t child_count = make_end_children(own, opponent, empties, moves, from, done, children);
    if (child_count > 0) {
        return split(s, std::span<const EndgameChild>(children.data(), child_count), alpha, beta, best, best_move);
    }
    STELLO_RETURN_OK_VOID();
}

template <cpu::CpuTier Tier>
AbortResult<int32_t> Kernel<Tier>::ordering_value(
    Searcher& s,
    uint64_t own,
    uint64_t opponent,
    int32_t depth,
    int32_t alpha,
    int32_t beta,
    uint64_t known_legal
) {
    STELLO_TRY_VOID_I32(s.count_node());
    if (depth == 0) {
        s.evaluations += 1;
        STELLO_RETURN_OK_R(int32_t, disc_score(*s.pattern, own, opponent, known_legal));
    }

    uint64_t legal = (known_legal != endgame::bits::LEGAL_UNDEFINED)
        ? known_legal
        : legal_moves(own, opponent);
    if (legal == 0) {
        if (legal_moves(opponent, own) == 0) {
            s.evaluations += 1;
            STELLO_RETURN_OK_R(int32_t, final_score(own, opponent));
        }
        STELLO_TRY_ASSIGN_I32(const int32_t sc, ordering_value(s, opponent, own, depth, -beta, -alpha));
        STELLO_RETURN_OK_R(int32_t, -sc);
    }

    if (depth == 1) {
        const uint32_t discs = static_cast<uint32_t>(std::popcount(own | opponent));
        const eval::PatternState node_eval = eval_state_of_node(s.pattern->set(), own, opponent, discs);
        int32_t best = -END_INFINITY;
        while (legal != 0) {
            const uint32_t square = static_cast<uint32_t>(std::countr_zero(legal));
            legal &= (legal - 1ULL);
            STELLO_TRY_VOID_I32(s.count_node());
            s.evaluations += 1;
            const uint64_t flipped = flips(own, opponent, square);
            const uint64_t child_own = opponent ^ flipped;
            const uint64_t child_opponent = own ^ flipped ^ (uint64_t{1} << square);
            const uint64_t child_legal = legal_moves(child_own, child_opponent);
            const int32_t sc = detail::endgame_search::disc_score_after_move<Tier>(
                *s.pattern, node_eval, discs, square, flipped, child_own, child_opponent, child_legal);
            const int32_t score = -sc;
            if (score > best) {
                best = score;
                if (best > alpha) {
                    alpha = best;
                    if (alpha >= beta) {
                        break;
                    }
                }
            }
        }
        STELLO_RETURN_OK_R(int32_t, best);
    }

    int32_t best = -END_INFINITY;
    while (legal != 0) {
        const uint32_t square = static_cast<uint32_t>(std::countr_zero(legal));
        legal &= (legal - 1ULL);
        const uint64_t flipped = flips(own, opponent, square);
        STELLO_TRY_ASSIGN_I32(
            const int32_t sc,
            ordering_value(s, opponent ^ flipped, own ^ flipped ^ (uint64_t{1} << square), depth - 1, -beta, -alpha));
        const int32_t score = -sc;
        if (score > best) {
            best = score;
            if (best > alpha) {
                alpha = best;
                if (alpha >= beta) {
                    break;
                }
            }
        }
    }

    STELLO_RETURN_OK_R(int32_t, best);
}

template <cpu::CpuTier Tier>
AbortResult<int32_t> Kernel<Tier>::end_local(
    Searcher& s,
    uint64_t own,
    uint64_t opponent,
    int32_t alpha,
    bool passed,
    uint64_t legal,
    int32_t empties
) {
    using namespace detail::endgame_search;

    if (empties <= END_FAST_EMPTIES) {
        return end_fast(s, own, opponent, alpha, passed, empties, legal);
    }

    STELLO_TRY_VOID_I32(s.count_node());
    if (!passed) {
        if (const auto cut = stability_cut<Tier>(own, opponent, alpha, empties)) {
            STELLO_RETURN_OK_R(int32_t, *cut);
        }
    }

    if (legal == endgame::bits::LEGAL_UNDEFINED) {
        legal = legal_moves(own, opponent);
    }

    if (legal == 0) {
        if (passed) {
            s.evaluations += 1;
            STELLO_RETURN_OK_R(int32_t, final_score(own, opponent));
        }
        STELLO_TRY_ASSIGN_I32(const int32_t sc, end_local(s, opponent, own, -alpha - 1, true, endgame::bits::LEGAL_UNDEFINED, empties));
        STELLO_RETURN_OK_R(int32_t, -sc);
    }

    const size_t count = static_cast<size_t>(std::popcount(legal));
    std::array<LocalMove, LOCAL_MOVES> list;
    std::span<LocalMove> moves(list.data(), count);
    if (fill_end_moves<Tier, LocalMove>(own, opponent, legal, moves)) {
        STELLO_RETURN_OK_R(int32_t, 64);
    }

    const int32_t next_empties = empties - 1;
    const bool child_is_fast = (next_empties <= END_FAST_EMPTIES);
    const bool allow_local_write = (s.end_mpc_stage == 0) || (empties <= SEL_END_LOCAL_EMPTIES);
    int32_t best = -END_INFINITY;
    uint64_t done = 0;

    if (count > 1) {
        const int32_t par = endgame::bits::parity(~(own | opponent));
        const int32_t parity_w = (empties < 12) ? 8 : 4;
        for (auto& mv : moves) {
            const auto [child_own, child_opponent] = child_pos(own, opponent, mv);
            const size_t slot = s.endgame->local.slot(child_own, child_opponent, next_empties);
            mv.slot = static_cast<uint16_t>(slot);
            const auto stored = s.endgame->local.get(slot);
            if (stored.matches(child_own, child_opponent)) {
                if (alpha < stored.lower) {
                    STELLO_RETURN_OK_R(int32_t, stored.lower);
                }
                if (stored.upper <= alpha) {
                    if (stored.upper > best) {
                        best = stored.upper;
                    }
                    done |= uint64_t{1} << mv.square;
                    continue;
                }
            }

            int32_t pot = 0;
            legal_and_potential(child_own, child_opponent, mv.replies, pot);
            const int32_t replies = endgame::bits::moves_corners_twice(mv.replies);
            if (replies <= 1) {
                STELLO_TRY_ASSIGN_I32(
                    const int32_t sc,
                    child_is_fast
                        ? end_fast(s, child_own, child_opponent, -alpha - 1, false, next_empties, mv.replies)
                        : end_local(s, child_own, child_opponent, -alpha - 1, false, mv.replies, next_empties));
                const int32_t score = -sc;
                if (score > best) {
                    best = score;
                    if (alpha < best) {
                        if (allow_local_write) {
                            s.endgame->local.set(slot, child_own, child_opponent, best, 64);
                        }
                        STELLO_RETURN_OK_R(int32_t, best);
                    }
                }
                if (allow_local_write) {
                    s.endgame->local.set(slot, child_own, child_opponent, -64, score);
                }
                done |= uint64_t{1} << mv.square;
                continue;
            }

            mv.value = edax_fast_value(mv.square, child_opponent, replies, pot, par, parity_w);
        }
    } else {
        const auto [child_own, child_opponent] = child_pos(own, opponent, moves[0]);
        const size_t slot = s.endgame->local.slot(child_own, child_opponent, next_empties);
        moves[0].slot = static_cast<uint16_t>(slot);
        const auto stored = s.endgame->local.get(slot);
        if (stored.matches(child_own, child_opponent)) {
            if (alpha < stored.lower) {
                STELLO_RETURN_OK_R(int32_t, stored.lower);
            }
            if (stored.upper <= alpha) {
                STELLO_RETURN_OK_R(int32_t, stored.upper);
            }
        }
    }

    const size_t undone = undone_first(moves, done);
    std::span<LocalMove> remaining = moves.subspan(0, undone);
    for (size_t i = 0; i < remaining.size(); ++i) {
        swap_next_best(remaining, i);
        const LocalMove mv = remaining[i];
        const auto [child_own, child_opponent] = child_pos(own, opponent, mv);
        const size_t slot = static_cast<size_t>(mv.slot);
        STELLO_TRY_ASSIGN_I32(
            const int32_t sc,
            child_is_fast
                ? end_fast(s, child_own, child_opponent, -alpha - 1, false, next_empties, mv.replies)
                : end_local(s, child_own, child_opponent, -alpha - 1, false, mv.replies, next_empties));
        const int32_t score = -sc;
        if (score > best) {
            best = score;
            if (alpha < best) {
                if (allow_local_write) {
                    s.endgame->local.set(slot, child_own, child_opponent, best, 64);
                }
                break;
            }
        }
        if (allow_local_write) {
            s.endgame->local.set(slot, child_own, child_opponent, -64, score);
        }
    }

    STELLO_RETURN_OK_R(int32_t, best);
}

template <cpu::CpuTier Tier>
AbortResult<int32_t> Kernel<Tier>::end_fast(
    Searcher& s,
    uint64_t own,
    uint64_t opponent,
    int32_t alpha,
    bool passed,
    int32_t empties,
    uint64_t known_legal
) {
    using namespace detail::endgame_search;

    STELLO_TRY_VOID_I32(s.count_node());
    if (!passed) {
        if (const auto cut = stability_cut<Tier>(own, opponent, alpha, empties)) {
            STELLO_RETURN_OK_R(int32_t, *cut);
        }
    }

    uint64_t legal = (known_legal != endgame::bits::LEGAL_UNDEFINED)
        ? known_legal
        : legal_moves(own, opponent);
    if (legal == 0) {
        if (passed) {
            s.evaluations += 1;
            STELLO_RETURN_OK_R(int32_t, final_score(own, opponent));
        }
        STELLO_TRY_ASSIGN_I32(const int32_t sc, end_fast(s, opponent, own, -alpha - 1, true, empties));
        STELLO_RETURN_OK_R(int32_t, -sc);
    }

    int32_t best = -END_INFINITY;
    uint64_t first = legal & endgame::bits::lone_empties(own, opponent);
    if (first == 0) {
        first = legal;
    }

    uint64_t batch = first;
    while (batch != 0) {
        legal ^= batch;
        while (batch != 0) {
            const uint32_t square = static_cast<uint32_t>(std::countr_zero(batch));
            batch &= (batch - 1ULL);
            const uint64_t flipped = flips(own, opponent, square);
            const uint64_t child_own = opponent ^ flipped;
            const uint64_t child_opponent = own ^ flipped ^ (uint64_t{1} << square);
            int32_t score = 0;
            if (empties == 5) {
                STELLO_TRY_ASSIGN_EXISTING_I32(score, last4(s, child_own, child_opponent, alpha));
            } else {
                STELLO_TRY_ASSIGN_I32(const int32_t sc, end_fast(s, child_own, child_opponent, -alpha - 1, false, empties - 1));
                score = -sc;
            }
            if (score > alpha) {
                STELLO_RETURN_OK_R(int32_t, score);
            }
            if (score > best) {
                best = score;
            }
        }
        batch = legal;
    }

    STELLO_RETURN_OK_R(int32_t, best);
}

template <cpu::CpuTier Tier>
AbortResult<int32_t> Kernel<Tier>::solve_shallow(
    Searcher& s,
    uint64_t own,
    uint64_t opponent,
    int32_t alpha,
    int32_t beta,
    int32_t empties,
    bool passed
) {
    using namespace detail::endgame_search;

    STELLO_TRY_VOID_I32(s.count_node());

    const uint64_t empty = ~(own | opponent);
    if (empties == 1) {
        STELLO_RETURN_OK_R(int32_t, solve_last(s, own, opponent, empty));
    }
    if (empties == 2) {
        return solve_last2(s, own, opponent, alpha, beta, empty, passed);
    }

    uint64_t odd = 0;
    for (const uint64_t quadrant : QUADRANTS) {
        if ((std::popcount(empty & quadrant) & 1) != 0) {
            odd |= quadrant;
        }
    }

    int32_t best = -INFINITY_SCORE;
    for (int pass = 0; pass < 2; ++pass) {
        uint64_t squares = empty & ((pass == 0) ? odd : ~odd);
        while (squares != 0) {
            const uint32_t square = static_cast<uint32_t>(std::countr_zero(squares));
            squares &= (squares - 1ULL);
            const uint64_t f = flips(own, opponent, square);
            if (f == 0) {
                continue;
            }

            STELLO_TRY_ASSIGN_I32(
                const int32_t sc,
                solve_shallow(s, opponent & ~f, own | f | (uint64_t{1} << square), -beta, -alpha, empties - 1, false));
            const int32_t score = -sc;
            if (score > best) {
                best = score;
                if (best > alpha) {
                    alpha = best;
                    if (alpha >= beta) {
                        STELLO_RETURN_OK_R(int32_t, best);
                    }
                }
            }
        }
    }

    if (best > -INFINITY_SCORE) {
        STELLO_RETURN_OK_R(int32_t, best);
    }

    if (passed) {
        s.evaluations += 1;
        STELLO_RETURN_OK_R(int32_t, final_score(own, opponent));
    }

    STELLO_TRY_ASSIGN_I32(const int32_t s_pass, solve_shallow(s, opponent, own, -beta, -alpha, empties, true));
    STELLO_RETURN_OK_R(int32_t, -s_pass);
}

template <cpu::CpuTier Tier>
AbortResult<int32_t> Kernel<Tier>::solve_last2(
    Searcher& s,
    uint64_t own,
    uint64_t opponent,
    int32_t alpha,
    int32_t beta,
    uint64_t empty,
    bool passed
) {
    const uint32_t first = static_cast<uint32_t>(std::countr_zero(empty));
    const uint32_t second = static_cast<uint32_t>(std::countr_zero(empty & (empty - 1ULL)));
    int32_t best = -INFINITY_SCORE;

    const uint64_t f1 = flips(own, opponent, first);
    if (f1 != 0) {
        STELLO_TRY_VOID_I32(s.count_node());
        best = -solve_last(s, opponent & ~f1, own | f1 | (uint64_t{1} << first), uint64_t{1} << second);
        if (best >= beta) {
            STELLO_RETURN_OK_R(int32_t, best);
        }
    }

    const uint64_t f2 = flips(own, opponent, second);
    if (f2 != 0) {
        STELLO_TRY_VOID_I32(s.count_node());
        const int32_t s2 = -solve_last(s, opponent & ~f2, own | f2 | (uint64_t{1} << second), uint64_t{1} << first);
        if (s2 > best) {
            best = s2;
        }
    }

    if (best > -INFINITY_SCORE) {
        STELLO_RETURN_OK_R(int32_t, best);
    }

    if (passed) {
        s.evaluations += 1;
        STELLO_RETURN_OK_R(int32_t, final_score(own, opponent));
    }

    STELLO_TRY_VOID_I32(s.count_node());
    STELLO_TRY_ASSIGN_I32(const int32_t s_pass, solve_last2(s, opponent, own, -beta, -alpha, empty, true));
    STELLO_RETURN_OK_R(int32_t, -s_pass);
}

template <cpu::CpuTier Tier>
int32_t Kernel<Tier>::solve_last(Searcher& s, uint64_t own, uint64_t /*opponent*/, uint64_t empty) noexcept {
    s.evaluations += 1;
    const uint32_t square = static_cast<uint32_t>(std::countr_zero(empty));
    const uint16_t op_flip = simul_last_flip(own, square);
    const int32_t p2 = static_cast<int32_t>(op_flip & 0xFFU);
    const int32_t score = 2 * static_cast<int32_t>(std::popcount(own)) - 62 + p2;
    if (p2 != 0) {
        return score;
    }
    const int32_t neg_o = -static_cast<int32_t>(op_flip >> 8U);
    return score + neg_o - static_cast<int32_t>((neg_o | (score - 1)) < 0) * 2;
}

} // namespace stello::search
