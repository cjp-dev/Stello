#include "search/kernel.hpp"
#include "search/kernel_impl.hpp"
#include "search/microbench_impl.hpp"

#if STELLO_HAS_X86_64_V3
namespace stello::search::detail::microbench {
extern template std::vector<MicrobenchStats> run_kernel<cpu::CpuTier::V3>(const MicrobenchOptions& opts);
} // namespace stello::search::detail::microbench
#endif
#if STELLO_HAS_X86_64_V4
namespace stello::search::detail::microbench {
extern template std::vector<MicrobenchStats> run_kernel<cpu::CpuTier::V4>(const MicrobenchOptions& opts);
} // namespace stello::search::detail::microbench
#endif

#include "endgame/last_impl.hpp"
#include "endgame/search_impl.hpp"
#include "search/engine_impl.hpp"
#include "search/ybwc_impl.hpp"

namespace stello::search {

namespace detail {

bool fill_end_moves_for_test(uint64_t own, uint64_t opponent, uint64_t legal, std::span<EndMove> moves) noexcept {
    return endgame_search::fill_end_moves<cpu::CpuTier::Portable>(own, opponent, legal, moves);
}

size_t undone_first_for_test(std::span<EndMove> moves, uint64_t done) noexcept {
    return endgame_search::undone_first(moves, done);
}

void swap_next_best_for_test(std::span<EndMove> moves, size_t start) noexcept {
    endgame_search::swap_next_best(moves, start);
}

int32_t last_flip_count_for_test(uint64_t own, uint32_t square) noexcept {
    return last::last_flip_count(own, square);
}

} // namespace detail

template struct Kernel<cpu::CpuTier::Portable>;

template AbortVoid Kernel<cpu::CpuTier::Portable>::split<MidgameChild>(
    Searcher&,
    std::span<const MidgameChild>,
    int32_t,
    int32_t,
    int32_t&,
    int32_t&,
    bool,
    std::array<RootMoveBounds, MAX_MOVES>*
);

template AbortVoid Kernel<cpu::CpuTier::Portable>::split<EndgameChild>(
    Searcher&,
    std::span<const EndgameChild>,
    int32_t,
    int32_t,
    int32_t&,
    int32_t&,
    bool,
    std::array<RootMoveBounds, MAX_MOVES>*
);

namespace detail::microbench {

STELLO_NOINLINE std::array<BoardPair, 16> make_classic_ring() noexcept {
    // Classic Edax bench.c board: border O's, 6x6 interior X's.
    constexpr uint64_t kBorder = 0xFF81'8181'8181'81FFULL;
    constexpr uint64_t kInner6 = 0x007E'7E7E'7E7E'7E00ULL;
    constexpr std::array<uint32_t, 16> kSaltBits = {
        18U, 19U, 20U, 21U, 26U, 27U, 28U, 29U,
        34U, 35U, 36U, 37U, 42U, 43U, 44U, 45U,
    };
    std::array<BoardPair, 16> ring{};
    for (size_t i = 0; i < ring.size(); ++i) {
        const uint64_t hole = uint64_t{1} << kSaltBits[i];
        ring[i] = BoardPair{kBorder, kInner6 & ~hole};
    }
    return ring;
}

STELLO_NOINLINE std::vector<BoardPair> make_midgame_boards(size_t count) {
    std::vector<BoardPair> boards;
    boards.reserve(count);
    uint64_t rng = 0x9E37'79B9'7F4A'7C15ULL;
    auto next_rng = [&]() noexcept -> uint64_t {
        rng += 0x9E37'79B9'7F4A'7C15ULL;
        uint64_t z = rng;
        z = (z ^ (z >> 30U)) * 0xBF58'476D'1CE4'E5B9ULL;
        z = (z ^ (z >> 27U)) * 0x94D0'49BB'1331'11EBULL;
        return z ^ (z >> 31U);
    };

    while (boards.size() < count) {
        Board board = Board::initial();
        Player player = Player::Black;
        const uint32_t target_plies = 16U + static_cast<uint32_t>(next_rng() % 30ULL);
        for (uint32_t ply = 0; ply < target_plies; ++ply) {
            uint64_t moves = board.legal_moves(player);
            if (moves == 0) {
                player = opponent(player);
                moves = board.legal_moves(player);
                if (moves == 0) {
                    break;
                }
            }
            const uint32_t move_count = static_cast<uint32_t>(std::popcount(moves));
            uint32_t pick = static_cast<uint32_t>(next_rng() % move_count);
            uint64_t rem = moves;
            uint32_t sq = 0;
            for (uint32_t k = 0; k <= pick; ++k) {
                sq = static_cast<uint32_t>(std::countr_zero(rem));
                rem &= rem - 1ULL;
            }
            const uint64_t f = board.flips(player, Square(static_cast<uint8_t>(sq)));
            board = board.play_flips(player, sq, f);
            player = opponent(player);
        }
        if (board.legal_moves(player) != 0) {
            boards.push_back(BoardPair{board.discs(player), board.discs(opponent(player))});
        }
    }
    return boards;
}

STELLO_NOINLINE std::vector<EvalSample> make_eval_samples(size_t count) {
    const eval::EvalWeights& ew = eval::EvalWeights::built_in();
    const eval::PatternSet& set = ew.set();
    const std::vector<BoardPair> raw = make_midgame_boards(count);
    std::vector<EvalSample> out(count);
    for (size_t i = 0; i < count; ++i) {
        EvalSample& s = out[i];
        s.own = raw[i].own;
        s.opp = raw[i].opp;
        s.discs = static_cast<uint32_t>(std::popcount(s.own | s.opp));
        s.is_even_disc = (s.discs & 1U) == 0U;
        s.state = set.state_of_node(s.own, s.opp, s.discs);
        const uint64_t legal = bits::legal_moves(s.own, s.opp);
        s.square = static_cast<uint32_t>(std::countr_zero(legal));
        s.flips = bits::flips(s.own, s.opp, s.square);
        const uint32_t child_discs = (std::min)(s.discs + 1U, 64U);
        s.weights = ew.packed_weights_for_discs(s.discs);
        s.child_weights = ew.packed_weights_for_discs(child_discs);
    }
    return out;
}

} // namespace detail::microbench

std::vector<std::string_view> microbench_names() {
    return {
        "flips",
        "flips_smartclr",
        "flips_gfni",
        "last_flip_count",
        "solve_1",
        "legal_moves",
        "potential_mobility",
        "legal_and_potential",
        "dual_legal_moves",
        "stable_of",
        "transpose",
        "horizontal_mirror",
        "hash_board",
        "eval_state_of",
        "eval_sum",
        "eval_after_move",
        "eval_advance",
    };
}

std::vector<MicrobenchStats> run_microbench(const MicrobenchOptions& opts, cpu::CpuTier tier) {
#if STELLO_HAS_X86_64_V4
    if (tier == cpu::CpuTier::V4) {
        return detail::microbench::run_kernel<cpu::CpuTier::V4>(opts);
    }
#endif
#if STELLO_HAS_X86_64_V3
    if (tier == cpu::CpuTier::V3) {
        return detail::microbench::run_kernel<cpu::CpuTier::V3>(opts);
    }
#endif
    (void)tier;
    return detail::microbench::run_kernel<cpu::CpuTier::Portable>(opts);
}

} // namespace stello::search
