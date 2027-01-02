#include "tests/test_harness.hpp"

#include "cli/bench.hpp"
#include "cli/capture.hpp"
#include "core/bits.hpp"
#include "core/board.hpp"
#include "core/cpu.hpp"
#include "core/large_pages.hpp"
#include "core/square.hpp"
#include "endgame/bits.hpp"
#include "endgame/local.hpp"
#include "endgame/stable.hpp"
#include "eval/eval.hpp"
#include "eval/weights.hpp"
#include "search/abort.hpp"
#include "search/engine.hpp"
#include "search/kernel.hpp"
#include "search/limits.hpp"
#include "search/microbench.hpp"
#include "search/options.hpp"
#include "search/ordering.hpp"
#include "search/table.hpp"
#include "search/time.hpp"

#include <algorithm>
#include <array>
#include <atomic>
#include <bit>
#include <chrono>
#include <cmath>
#include <cstdint>
#include <fstream>
#include <limits>
#include <optional>
#include <sstream>
#include <string>
#include <string_view>
#include <thread>
#include <vector>

namespace stello::tests {

namespace {

struct ForcedCpuTierGuard {
    explicit ForcedCpuTierGuard(std::optional<cpu::CpuTier> tier) noexcept {
        STELLO_CHECK(cpu::set_forced_tier(tier));
    }
    ~ForcedCpuTierGuard() noexcept {
        (void)cpu::set_forced_tier(std::nullopt);
    }
    ForcedCpuTierGuard(const ForcedCpuTierGuard&) = delete;
    ForcedCpuTierGuard& operator=(const ForcedCpuTierGuard&) = delete;
};

std::string read_repo_text(const std::filesystem::path& rel) {
    const auto full = repo_root() / rel;
    std::ifstream file(full, std::ios::binary);
    STELLO_CHECK_MSG(static_cast<bool>(file), full.string());
    std::ostringstream oss;
    oss << file.rdbuf();
    return oss.str();
}

std::vector<std::string> split_lines(const std::string& text) {
    std::vector<std::string> out;
    std::istringstream iss(text);
    std::string line;
    while (std::getline(iss, line)) {
        if (!line.empty() && line.back() == '\r') {
            line.pop_back();
        }
        out.push_back(std::move(line));
    }
    return out;
}

std::vector<std::string> split_char(std::string_view sv, char sep) {
    std::vector<std::string> out;
    size_t start = 0;
    for (;;) {
        const size_t pos = sv.find(sep, start);
        if (pos == std::string_view::npos) {
            out.emplace_back(sv.substr(start));
            break;
        }
        out.emplace_back(sv.substr(start, pos - start));
        start = pos + 1;
    }
    return out;
}

std::vector<cli::BenchPosition> load_bench_file(const char* name) {
    std::vector<cli::BenchPosition> positions;
    std::string err;
    const auto path = repo_root() / "Stello.Net" / "tools" / "Stello.Benchmark" / "Data" / name;
    const bool ok = cli::load_positions(path, positions, err);
    STELLO_CHECK_MSG(ok, err);
    return positions;
}

std::pair<Board, Player> find_bench_pos(const char* file, std::string_view id) {
    const auto all = load_bench_file(file);
    for (const auto& p : all) {
        if (p.id == id) {
            return {p.board, p.player};
        }
    }
    STELLO_CHECK_MSG(false, std::string(file) + " missing " + std::string(id));
    return {Board::initial(), Player::Black};
}

int32_t exact_minimax(const Board& board, Player player, bool passed) {
    const uint64_t moves = board.legal_moves(player);
    if (moves == 0) {
        if (passed) {
            return search::final_score(board.discs(player), board.discs(opponent(player)));
        }
        return -exact_minimax(board, opponent(player), true);
    }

    int32_t best = -(std::numeric_limits<int32_t>::max)();
    for (const Square sq : Square::in_mask(moves)) {
        const int32_t s = -exact_minimax(board.play_unchecked(player, sq.index()), opponent(player), false);
        if (s > best) {
            best = s;
        }
    }
    return best;
}

int32_t exact_bits_minimax(uint64_t own, uint64_t opp, bool passed) {
    uint64_t moves = bits::legal_moves(own, opp);
    if (moves == 0) {
        if (passed) {
            return search::final_score(own, opp);
        }
        return -exact_bits_minimax(opp, own, true);
    }
    int32_t best = -(std::numeric_limits<int32_t>::max)();
    while (moves != 0) {
        const uint32_t sq = static_cast<uint32_t>(std::countr_zero(moves));
        moves &= (moves - 1ULL);
        const uint64_t f = bits::flips(own, opp, sq);
        const int32_t s = -exact_bits_minimax(opp & ~f, own | f | (uint64_t{1} << sq), false);
        if (s > best) {
            best = s;
        }
    }
    return best;
}

} // namespace

// ---- TranspositionTable unit tests ----

STELLO_TEST(large_pages_setting) {
    STELLO_CHECK(large_pages::allowed_by(nullptr));
    STELLO_CHECK(large_pages::allowed_by("on"));
    STELLO_CHECK(!large_pages::allowed_by("off"));
    STELLO_CHECK(!large_pages::allowed_by("0"));
}

STELLO_TEST(large_pages_are_zeroed_and_writable_or_refused) {
    STELLO_CHECK(large_pages::allocate(4096) == nullptr);
    constexpr size_t bytes = (size_t{4} << 20) + 1;
    auto* memory = static_cast<unsigned char*>(large_pages::allocate(bytes));
    if (memory == nullptr) {
        return; // no right, no free large pages, or not Windows: the table uses normal pages
    }
    STELLO_CHECK_EQ(reinterpret_cast<uintptr_t>(memory) % (size_t{2} << 20), uintptr_t{0});
    STELLO_CHECK_EQ(static_cast<int>(memory[0]) + memory[bytes - 1], 0);
    memory[bytes - 1] = 7;
    large_pages::release(memory);
}

STELLO_TEST(table_of_every_page_kind_starts_empty_and_survives_a_move) {
    // 64 KiB always has normal pages; 4 MiB has large ones where they are available.
    for (const uint32_t bits : {10U, 16U}) {
        search::TranspositionTable first(bits);
        STELLO_CHECK(bits != 10U || !first.large_pages());
        for (size_t i = 0; i < (size_t{1} << bits); ++i) {
            STELLO_CHECK_EQ(first.data()[i].entries[3].data, uint64_t{0});
        }
        first.store(1, 2, 0, 5, search::Bound::Exact, 42, 19);
        const bool large = first.large_pages();
        search::TranspositionTable second(12);
        second = std::move(first);
        STELLO_CHECK_EQ(second.large_pages(), large);
        const auto entry = second.get(1, 2, 0);
        STELLO_CHECK(entry.has_value());
        STELLO_CHECK_EQ(static_cast<int>(entry->lower), 42);
    }
}

STELLO_TEST(table_keeps_deeper_entry_and_replaces_other) {
    search::TranspositionTable table(10);
    STELLO_CHECK_EQ(reinterpret_cast<uintptr_t>(table.data()) & 63ULL, uint64_t{0});

    table.store(1, 2, 0, 5, search::Bound::Exact, 100, 7);
    const auto hit = table.get(1, 2, 0);
    STELLO_CHECK(hit.has_value());
    STELLO_CHECK_EQ(static_cast<int32_t>(hit->lower), 100);
    STELLO_CHECK_EQ(static_cast<int32_t>(hit->upper), 100);
    STELLO_CHECK_EQ(static_cast<int32_t>(hit->depth), 5);
    STELLO_CHECK_EQ(static_cast<int32_t>(hit->mv), 7);
    STELLO_CHECK(!table.get(1, 2, 1).has_value());

    table.store(1, 2, 0, 3, search::Bound::Lower, 50, 8);
    const auto still_deep = table.get(1, 2, 0);
    STELLO_CHECK(still_deep.has_value());
    STELLO_CHECK_EQ(static_cast<int32_t>(still_deep->lower), 100);
    STELLO_CHECK_EQ(static_cast<int32_t>(still_deep->upper), 100);

    table.clear();
    STELLO_CHECK(!table.get(1, 2, 0).has_value());
}

STELLO_TEST(table_entries_before_clear_are_empty_for_replacement) {
    search::TranspositionTable table(10);
    table.store(1, 2, 0, 9, search::Bound::Exact, 100, 7);
    table.clear();
    table.store(1, 2, 0, 3, search::Bound::Lower, 50, 8);
    const auto hit = table.get(1, 2, 0);
    STELLO_CHECK(hit.has_value());
    STELLO_CHECK_EQ(static_cast<int32_t>(hit->lower), 50);
    STELLO_CHECK_EQ(static_cast<int32_t>(hit->upper), static_cast<int32_t>(search::TT_SCORE_MAX));
    STELLO_CHECK_EQ(static_cast<int32_t>(hit->depth), 3);
    STELLO_CHECK_EQ(static_cast<int32_t>(hit->mv), 8);

    for (int i = 0; i < 70'000; ++i) {
        table.clear();
        STELLO_CHECK(!table.get(1, 2, 0).has_value());
        table.store(1, 2, 0, 3, search::Bound::Lower, 50, 8);
    }
    STELLO_CHECK(table.get(1, 2, 0).has_value());
}

STELLO_TEST(table_entries_from_older_root_are_ignored_and_replaced) {
    search::TranspositionTable table(10);
    const uint64_t old_own = 1;
    const uint64_t old_opp = 2;
    const size_t target_slot = table.slot_index(old_own, old_opp, 0);

    std::vector<uint64_t> others;
    for (uint64_t seed = 1; seed <= 1'000'000 && others.size() < search::TranspositionTable::WAYS; ++seed) {
        const uint64_t cand = seed * 0x9E37'79B9'7F4A'7C15ULL;
        if (std::popcount(cand) >= 4 && table.slot_index(cand, 0, 0) == target_slot) {
            others.push_back(cand);
        }
    }
    STELLO_CHECK_EQ(others.size(), search::TranspositionTable::WAYS);

    table.store_at_root(old_own, old_opp, 0, 9, search::Bound::Exact, 100, 7, 64);
    for (size_t i = 0; i < search::TranspositionTable::WAYS - 1; ++i) {
        table.store_at_root(others[i], 0, 0, static_cast<int32_t>(2 + i), search::Bound::Lower, static_cast<int32_t>(40 + i), static_cast<int32_t>(i), 64);
    }
    STELLO_CHECK(table.get_at_root(old_own, old_opp, 0, 64).has_value());
    STELLO_CHECK(!table.get_at_root(old_own, old_opp, 0, 60).has_value());

    table.store_at_root(others[3], 0, 0, 1, search::Bound::Lower, 50, 8, 60);
    const auto hit_last = table.get_at_root(others[3], 0, 0, 60);
    STELLO_CHECK(hit_last.has_value());
    STELLO_CHECK_EQ(static_cast<int32_t>(hit_last->depth), 1);
    for (size_t i = 0; i < search::TranspositionTable::WAYS - 1; ++i) {
        const auto hit = table.get_at_root(others[i], 0, 0, 60);
        STELLO_CHECK(hit.has_value());
        STELLO_CHECK_EQ(static_cast<int32_t>(hit->depth), static_cast<int32_t>(2 + i));
    }
    STELLO_CHECK(!table.get_at_root(old_own, old_opp, 0, 64).has_value());
}

STELLO_TEST(table_packing_keeps_every_field) {
    struct Case {
        int16_t lower;
        int16_t upper;
        int8_t mv;
        uint8_t depth;
        uint8_t selectivity;
        uint8_t tag;
        uint8_t cost;
        uint8_t date;
        uint8_t generation;
    };
    const std::array<Case, 4> cases = {{
        {-32768, 32767, -1, 63, 7, 3, 31, 3, 127},
        {32767, -32768, 63, 0, 0, 0, 0, 0, 1},
        {-150, 420, 0, 28, 4, 2, 19, 2, 64},
        {0, 0, -1, 60, 1, 1, 1, 1, 2},
    }};
    for (const auto& c : cases) {
        search::Entry e;
        e.verify = (uint64_t{40} << search::detail::VERIFY_EMPTIES_SHIFT) | 0x0123'4567'89AB'CDEFULL;
        e.lower = c.lower;
        e.upper = c.upper;
        e.mv = c.mv;
        e.depth = c.depth;
        e.selectivity = c.selectivity;
        e.tag = c.tag;
        e.cost = c.cost;
        e.date = c.date;
        e.generation = c.generation;
        const auto unpacked = search::Entry::unpack(e.verify, e.pack());
        STELLO_CHECK(unpacked == e);
        STELLO_CHECK_EQ(
            search::detail::writeable_level_packed(e.pack(), c.date),
            search::detail::writeable_level(e, c.date));
        const uint8_t other_date = static_cast<uint8_t>((c.date + 1U) & 3U);
        STELLO_CHECK_EQ(
            search::detail::writeable_level_packed(e.pack(), other_date),
            search::detail::writeable_level(e, other_date));
    }
    STELLO_CHECK_EQ(search::Entry{}.pack(), uint64_t{0});
    STELLO_CHECK(search::Entry::unpack(0, 0) == search::Entry{});
}

STELLO_TEST(table_dual_bounds_and_composite_level) {
    search::TranspositionTable table(10);
    const uint64_t own = 0x1111'2222'3333'4444ULL;
    const size_t target_slot = table.slot_index(own, 0, search::ENDGAME_TT_TAG);

    // 1. Same-level Lower + Upper merges into [lower, upper] preserving valid move.
    table.store_bounds_at_root(own, 0, search::ENDGAME_TT_TAG, 16, 7, 40, 50, 50, 12, 64, 5);
    table.store_bounds_at_root(own, 0, search::ENDGAME_TT_TAG, 16, 7, 80, 90, 80, -1, 64, 9);
    auto h = table.get_at_root(own, 0, search::ENDGAME_TT_TAG, 64);
    STELLO_CHECK(h.has_value());
    STELLO_CHECK_EQ(static_cast<int32_t>(h->lower), 50);
    STELLO_CHECK_EQ(static_cast<int32_t>(h->upper), 80);
    STELLO_CHECK_EQ(static_cast<int32_t>(h->mv), 12);
    STELLO_CHECK_EQ(static_cast<int32_t>(h->cost), 9);

    // 2. Meeting bounds ([50, 80] + fail-low at 50) narrows to exact [50, 50] & keeps Cut move;
    // contradiction resets cleanly; same-level fail-low updates mv only when prior lower == TT_SCORE_MIN.
    table.store_bounds_at_root(own, 0, search::ENDGAME_TT_TAG, 16, 7, 50, 51, 50, 15, 64, 3);
    h = table.get_at_root(own, 0, search::ENDGAME_TT_TAG, 64);
    STELLO_CHECK(h.has_value());
    STELLO_CHECK_EQ(static_cast<int32_t>(h->lower), 50);
    STELLO_CHECK_EQ(static_cast<int32_t>(h->upper), 50);
    STELLO_CHECK_EQ(static_cast<int32_t>(h->mv), 12);
    table.store_bounds_at_root(own, 0, search::ENDGAME_TT_TAG, 16, 7, 30, 40, 30, 17, 64, 3);
    h = table.get_at_root(own, 0, search::ENDGAME_TT_TAG, 64);
    STELLO_CHECK(h.has_value());
    STELLO_CHECK_EQ(static_cast<int32_t>(h->lower), static_cast<int32_t>(search::TT_SCORE_MIN));
    STELLO_CHECK_EQ(static_cast<int32_t>(h->upper), 30);
    STELLO_CHECK_EQ(static_cast<int32_t>(h->mv), 12);
    table.store_bounds_at_root(own, 0, search::ENDGAME_TT_TAG, 16, 7, 25, 35, 25, 19, 64, 3);
    h = table.get_at_root(own, 0, search::ENDGAME_TT_TAG, 64);
    STELLO_CHECK(h.has_value());
    STELLO_CHECK_EQ(static_cast<int32_t>(h->mv), 19);

    // 3. Bidirectional same-level lower-bound move preservation & upgrade:
    // - A weaker same-level fail-high must NEVER steal the move of an existing lower bound.
    // - A stronger same-level fail-high or fresh exact search with a valid move MUST adopt the new move.
    const uint64_t mv_own = 0x3333'4444'5555'6666ULL;
    const int8_t sq_c4 = static_cast<int8_t>(Square::parse("c4")->index());
    const int8_t sq_h3 = static_cast<int8_t>(Square::parse("h3")->index());
    const int8_t sq_d3 = static_cast<int8_t>(Square::parse("d3")->index());
    table.store_bounds_at_root(mv_own, 0, 0, 8, 7, -32665, 32665, -193, sq_c4, 48, 2);
    table.store_bounds_at_root(mv_own, 0, 0, 8, 7, -6401, -6400, -1131, sq_h3, 48, 1);
    h = table.get_at_root(mv_own, 0, 0, 48);
    STELLO_CHECK(h.has_value());
    STELLO_CHECK_EQ(static_cast<int32_t>(h->lower), -193);
    STELLO_CHECK_EQ(static_cast<int32_t>(h->upper), -193);
    STELLO_CHECK_EQ(static_cast<int32_t>(h->mv), static_cast<int32_t>(sq_c4));

    const uint64_t mv_up_own = 0x4444'5555'6666'7777ULL;
    table.store_bounds_at_root(mv_up_own, 0, 0, 8, 7, -6401, -6400, -1131, sq_h3, 48, 1);
    table.store_bounds_at_root(mv_up_own, 0, 0, 8, 7, -200, -193, -193, sq_c4, 48, 2);
    h = table.get_at_root(mv_up_own, 0, 0, 48);
    STELLO_CHECK(h.has_value());
    STELLO_CHECK_EQ(static_cast<int32_t>(h->lower), -193);
    STELLO_CHECK_EQ(static_cast<int32_t>(h->mv), static_cast<int32_t>(sq_c4));
    table.store_bounds_at_root(mv_up_own, 0, 0, 8, 7, -500, 0, -250, sq_d3, 48, 3);
    h = table.get_at_root(mv_up_own, 0, 0, 48);
    STELLO_CHECK(h.has_value());
    STELLO_CHECK_EQ(static_cast<int32_t>(h->lower), -250);
    STELLO_CHECK_EQ(static_cast<int32_t>(h->upper), -250);
    STELLO_CHECK_EQ(static_cast<int32_t>(h->mv), static_cast<int32_t>(sq_d3));

    // 4. Upgrade (new_level > old_level) resets stale bounds while preserving mv if mv == -1, or adopting valid deeper mv even on fail-low.
    const uint64_t up_own = 0x2222'3333'4444'5555ULL;
    table.store_bounds_at_root(up_own, 0, search::ENDGAME_TT_TAG, 16, 4, 0, 10, 10, 22, 64, 15);
    table.store_bounds_at_root(up_own, 0, search::ENDGAME_TT_TAG, 16, 7, -20, -10, -20, -1, 64, 4);
    h = table.get_at_root(up_own, 0, search::ENDGAME_TT_TAG, 64);
    STELLO_CHECK(h.has_value());
    STELLO_CHECK_EQ(static_cast<int32_t>(h->selectivity), 7);
    STELLO_CHECK_EQ(static_cast<int32_t>(h->lower), static_cast<int32_t>(search::TT_SCORE_MIN));
    STELLO_CHECK_EQ(static_cast<int32_t>(h->upper), -20);
    STELLO_CHECK_EQ(static_cast<int32_t>(h->mv), 22);
    STELLO_CHECK_EQ(static_cast<int32_t>(h->cost), 15);
    table.store_bounds_at_root(up_own, 0, search::ENDGAME_TT_TAG, 18, 7, -15, -5, -15, 27, 64, 4);
    h = table.get_at_root(up_own, 0, search::ENDGAME_TT_TAG, 64);
    STELLO_CHECK(h.has_value());
    STELLO_CHECK_EQ(static_cast<int32_t>(h->mv), 27);

    // 5. Composite level ordering: empties=28 sel=4 (level=228) outlives empties=14 sel=7 (level=119).
    table.clear();
    std::vector<uint64_t> col;
    for (uint64_t seed = 1; seed <= 1'000'000 && col.size() < 5; ++seed) {
        const uint64_t cand = seed * 0x9E37'79B9'7F4A'7C15ULL;
        if (std::popcount(cand) >= 4 && table.slot_index(cand, 0, search::ENDGAME_TT_TAG) == target_slot) {
            col.push_back(cand);
        }
    }
    STELLO_CHECK_EQ(col.size(), size_t{5});
    table.store_bounds_at_root(col[0], 0, search::ENDGAME_TT_TAG, 28, 4, 0, 2, 2, 1, 64, 10);
    table.store_bounds_at_root(col[1], 0, search::ENDGAME_TT_TAG, 14, 7, 0, 2, 2, 2, 64, 25);
    table.store_bounds_at_root(col[2], 0, search::ENDGAME_TT_TAG, 20, 7, 0, 2, 2, 3, 64, 10);
    table.store_bounds_at_root(col[3], 0, search::ENDGAME_TT_TAG, 22, 7, 0, 2, 2, 4, 64, 10);
    table.store_bounds_at_root(col[4], 0, search::ENDGAME_TT_TAG, 18, 7, 0, 2, 2, 5, 64, 10);
    STELLO_CHECK(table.get(col[0], 0, search::ENDGAME_TT_TAG).has_value());
    STELLO_CHECK(!table.get(col[1], 0, search::ENDGAME_TT_TAG).has_value());
}

STELLO_TEST(table_same_level_weaker_fail_high_preserves_exact_move) {
    const auto [board, player] = find_bench_pos("midgame-deep.txt", "g01e48");
    const auto c4 = Square::parse("c4");
    const auto h3 = Square::parse("h3");
    STELLO_CHECK(c4.has_value() && h3.has_value());

    SearchOptions opts;
    opts.selective = false;
    search::TranspositionTable table(12);
    search::ThreadState thread;
    const auto ctx = search::SearchContext::create(
        opts, nullptr, nullptr, table, table, search::system_clock, board.empty_count());
    search::Searcher searcher(ctx, thread, search::no_stop());
    searcher.hash_put_height = 1;

    auto unwrap = [](search::AbortResult<search::ScoreMove> r) -> search::ScoreMove {
#if STELLO_ABORT_EXCEPTIONS
        return r;
#else
        STELLO_CHECK(r.is_ok());
        return r.value;
#endif
    };

    // 1. Exact full-window 1-ply interior search stores c4 = -43.
    searcher.hash_get_height = 0;
    const search::ScoreMove step1 = unwrap(searcher.search(board, player, 0, 1, -1, -32665, 32665));
    STELLO_CHECK_EQ(step1.score, -43);
    STELLO_CHECK_EQ(step1.mv, static_cast<int32_t>(c4->index()));

    // 2. Weaker narrow fail-high search (h3 = -1050) must NOT overwrite c4 in the TT.
    searcher.hash_get_height = 0;
    const search::ScoreMove step2 = unwrap(searcher.search(board, player, 0, 1, -1, -6401, -6399));
    STELLO_CHECK_EQ(step2.score, -1050);
    STELLO_CHECK_EQ(step2.mv, static_cast<int32_t>(h3->index()));

    // 3. Exact TT hit must return c4 = -43 in 1 node.
    searcher.hash_get_height = 1;
    const uint64_t nodes_before = searcher.nodes;
    const search::ScoreMove step3 = unwrap(searcher.search(board, player, 0, 1, -1, -32665, 32665));
    STELLO_CHECK_EQ(searcher.nodes - nodes_before, uint64_t{1});
    STELLO_CHECK_EQ(step3.score, -43);
    STELLO_CHECK_EQ(step3.mv, static_cast<int32_t>(c4->index()));

    // 4. Confirm h3 alone scores -1050 at depth 1.
    search::SearchEngine engine(12, opts);
    const auto step4 = engine.search(board, player, SearchLimits::fixed_depth(1), {}, search::no_stop(), h3->bit());
    STELLO_CHECK(step4.ok);
    STELLO_CHECK(step4.result.mv == Move(*h3));
    STELLO_CHECK_EQ(step4.result.score, -1050);
}

STELLO_TEST(table_4way_replacement_and_domain_isolation) {
    search::TranspositionTable table(10);
    const uint64_t base_own = 0x1111'2222'3333'4444ULL;
    const size_t target_slot = table.slot_index(base_own, 0, 0);

    constexpr size_t ways = search::TranspositionTable::WAYS;
    std::vector<uint64_t> colliding;
    for (uint64_t seed = 1; seed <= 1'000'000 && colliding.size() < ways + 1; ++seed) {
        const uint64_t cand = seed * 0x9E37'79B9'7F4A'7C15ULL;
        if (cand != base_own && std::popcount(cand) >= 4 && table.slot_index(cand, 0, 0) == target_slot) {
            colliding.push_back(cand);
        }
    }
    STELLO_CHECK_EQ(colliding.size(), ways + 1);

    // Advance date for colliding[0] (even with higher depth/cost, stale date gets evicted once overwritten by a current entry).
    table.store(colliding[0], 0, 0, 12, search::Bound::Exact, 100, 1, 30);
    table.advance_date();
    for (size_t i = 1; i < ways; ++i) {
        table.store(colliding[i], 0, 0, static_cast<int32_t>(4 + i), search::Bound::Lower, static_cast<int32_t>(i), 2, 10);
    }
    for (size_t i = 0; i < ways; ++i) {
        STELLO_CHECK(table.get(colliding[i], 0, 0).has_value());
    }

    // Extra colliding entry must evict the stale-date entry colliding[0], keeping all current-date entries.
    table.store(colliding[ways], 0, 0, 3, search::Bound::Upper, -5, 3, 2);
    STELLO_CHECK(!table.get(colliding[0], 0, 0).has_value());
    for (size_t i = 1; i <= ways; ++i) {
        STELLO_CHECK(table.get(colliding[i], 0, 0).has_value());
    }

    // In-place update: deeper overwrites, equal preserves max(cost), shallower does not overwrite.
    table.store(colliding[ways], 0, 0, 3, search::Bound::Exact, -4, 4, 8);
    auto updated = table.get(colliding[ways], 0, 0);
    STELLO_CHECK(updated.has_value());
    STELLO_CHECK_EQ(static_cast<int32_t>(updated->lower), -4);
    STELLO_CHECK_EQ(static_cast<int32_t>(updated->upper), -4);
    STELLO_CHECK_EQ(static_cast<int32_t>(updated->cost), 8);
    table.store(colliding[ways], 0, 0, 2, search::Bound::Lower, 99, 5, 1);
    updated = table.get(colliding[ways], 0, 0);
    STELLO_CHECK(updated.has_value());
    STELLO_CHECK_EQ(static_cast<int32_t>(updated->depth), 3);
    STELLO_CHECK_EQ(static_cast<int32_t>(updated->lower), -4);
    STELLO_CHECK_EQ(static_cast<int32_t>(updated->upper), -4);

    // Domain isolation: tags 0, 1 (midgame Black/White) and ENDGAME_TT_TAG (2) never collide or alias.
    table.clear();
    table.store(base_own, 42, 0, 6, search::Bound::Exact, 111, 10, 5);
    table.store(base_own, 42, 1, 7, search::Bound::Lower, 222, 11, 6);
    table.store(base_own, 42, search::ENDGAME_TT_TAG, 18, search::Bound::Exact, -14, 12, 7);
    const auto h0 = table.get(base_own, 42, 0);
    const auto h1 = table.get(base_own, 42, 1);
    const auto h2 = table.get(base_own, 42, search::ENDGAME_TT_TAG);
    STELLO_CHECK(h0.has_value() && h0->lower == 111 && h0->upper == 111 && h0->mv == 10);
    STELLO_CHECK(h1.has_value() && h1->lower == 222 && h1->upper == search::TT_SCORE_MAX && h1->mv == 11);
    STELLO_CHECK(h2.has_value() && h2->lower == -14 && h2->upper == -14 && h2->mv == 12);
}

// ---- MoveOrdering & Time unit tests ----

STELLO_TEST(ordering_sort_and_responses) {
    std::array<int32_t, 5> moves = {1, 2, 3, 4, 5};
    std::array<int32_t, 5> keys = {0, 5, 0, 5, 7};
    search::sort_descending(moves, keys);
    STELLO_CHECK((moves == std::array<int32_t, 5>{5, 2, 4, 1, 3}));
    STELLO_CHECK((keys == std::array<int32_t, 5>{7, 5, 5, 0, 0}));

    search::MoveOrdering ordering;
    const Board board = Board::initial();
    ordering.record_response(Player::White, 19, 34, false);
    ordering.record_response(Player::White, 19, 20, true);
    std::array<int32_t, 4> o_moves = {18, 20, 34, 44};
    ordering.order(o_moves, 44, 19, Player::White, board);
    STELLO_CHECK((o_moves == std::array<int32_t, 4>{44, 20, 34, 18}));
}

STELLO_TEST(time_budget_and_for_solver_tests) {
    const auto b_per_move = time::for_midgame(SearchLimits::time_per_move_ms(900), 40);
    STELLO_CHECK(b_per_move == (time::TimeBudget{600, 900}));
    STELLO_CHECK(b_per_move.with_soft_percent(50, 0) == (time::TimeBudget{450, 900}));
    STELLO_CHECK(time::TimeBudget::unlimited().with_soft_percent(50, 0) == time::TimeBudget::unlimited());
    STELLO_CHECK(time::for_midgame(SearchLimits::fixed_depth(5), 40) == time::TimeBudget::unlimited());

    // The values changed on 2026-12-30, when for_game began to share the clock over the moves until the ending is solved instead of
    // until 6 squares are empty (Plans/game-clock-findings.md). The other tests with a game clock got new times for the same reason.
    STELLO_CHECK(time::for_midgame(SearchLimits::time_per_game_ms(60'000), 40) == (time::TimeBudget{3856, 5785}));
    STELLO_CHECK(time::for_midgame(*SearchLimits::time_per_game_ms(60'000).with_threads(8), 40) == (time::TimeBudget{4500, 6750}));
    STELLO_CHECK(time::for_midgame(SearchLimits::time_per_game_ms(-5), 6) == (time::TimeBudget{1, 2}));
    const time::TimeBudget mid{1, 2};
    STELLO_CHECK(time::for_endgame(SearchLimits::time_per_move_ms(100), mid, 50) == mid);
    STELLO_CHECK(time::for_endgame(SearchLimits::time_per_game_ms(10'000), mid, 1'000) == (time::TimeBudget{4000, 5500}));

    STELLO_CHECK(
        time::for_solver(SearchLimits::time_per_game_ms(10'000), time::TimeBudget::unlimited(), 1'000, std::nullopt)
        == (time::TimeBudget{4000, 5500}));
    STELLO_CHECK(
        time::for_solver(SearchLimits::time_per_game_ms(10'000), time::TimeBudget::unlimited(), 1'000, 1)
        == (time::TimeBudget{1045, 5500}));
    STELLO_CHECK(
        time::for_solver(SearchLimits::time_per_game_ms(10'000), time::TimeBudget::unlimited(), 1'000, 50)
        == (time::TimeBudget{3250, 5500}));
    STELLO_CHECK(
        time::for_solver(SearchLimits::time_per_game_ms(10'000), time::TimeBudget::unlimited(), 1'000, 100)
        == (time::TimeBudget{5500, 5500}));

    const auto pm = SearchLimits::time_per_move_ms(900);
    const auto pm_b = time::for_midgame(pm, 40);
    STELLO_CHECK(time::for_solver(pm, pm_b, 300, std::nullopt) == pm_b);
    STELLO_CHECK(time::for_solver(pm, pm_b, 300, 50) == (time::TimeBudget{450, 900}));
    STELLO_CHECK(time::for_solver(SearchLimits::fixed_depth(5), time::TimeBudget::unlimited(), 300, 50) == time::TimeBudget::unlimited());
    STELLO_CHECK(time::for_solver(SearchLimits::solve(), time::TimeBudget::unlimited(), 300, 50) == time::TimeBudget::unlimited());

    // Capped solver budgets: soft percentage applies to the capped span above elapsed_ms, not the uncapped span.
    const auto g10 = SearchLimits::time_per_game_ms(10'000);
    STELLO_CHECK(time::for_solver_capped(g10, time::TimeBudget::unlimited(), 0, 10, 3'500) == (time::TimeBudget{350, 3500}));
    // Nonzero solver start offset (elapsed = 1,000 ms, rest/2 = 4,500 ms capped to 3,500 ms).
    STELLO_CHECK(time::for_solver_capped(g10, time::TimeBudget::unlimited(), 1'000, std::nullopt, 3'500) == (time::TimeBudget{3333, 4500}));
    STELLO_CHECK(time::for_solver_capped(g10, time::TimeBudget::unlimited(), 1'000, 10, 3'500) == (time::TimeBudget{1350, 4500}));
    STELLO_CHECK(time::for_solver_capped(g10, time::TimeBudget::unlimited(), 1'000, 100, 3'500) == (time::TimeBudget{4500, 4500}));
    STELLO_CHECK(time::for_solver_capped(g10, time::TimeBudget::unlimited(), 1'000, 10, 6'000) == (time::TimeBudget{1450, 5500}));
    STELLO_CHECK(time::for_solver_capped(pm, pm_b, 300, 50, 100) == (time::TimeBudget{450, 900}));
    STELLO_CHECK(time::for_solver_capped(SearchLimits::fixed_depth(5), time::TimeBudget::unlimited(), 300, 50, 100) == time::TimeBudget::unlimited());
    STELLO_CHECK(time::for_solver_capped(SearchLimits::solve(), time::TimeBudget::unlimited(), 300, 50, 100) == time::TimeBudget::unlimited());
}

STELLO_TEST(game_clock_share_tests) {
    // From 1 ms to 60 minutes, 1 to 60 empty squares and 1 to 256 threads: a move never gets more than 34 % of the clock (half of
    // it when it is extended), and more time on the clock never gives a move less.
    for (const uint32_t threads : {uint32_t{1}, uint32_t{8}, uint32_t{24}, uint32_t{256}}) {
        for (int32_t empties = 1; empties <= 60; ++empties) {
            time::TimeBudget last{0, 0};
            for (int64_t clock_ms = 1; clock_ms <= 3'600'000; clock_ms += 1 + clock_ms / 50) {
                const time::TimeBudget budget = time::for_game(clock_ms, empties, threads);
                STELLO_CHECK(budget.hard_ms >= 0 && budget.hard_ms * 100 <= clock_ms * 34);
                STELLO_CHECK(budget.soft_ms >= 0 && budget.soft_ms <= budget.hard_ms);
                STELLO_CHECK(budget.hard_ms >= last.hard_ms && budget.soft_ms >= last.soft_ms);
                last = budget;
            }
        }
    }

    // Longer clocks and more threads solve the ending earlier.
    STELLO_CHECK_EQ(time::solve_empties(15'000, 1), 24.0);
    STELLO_CHECK_EQ(time::solve_empties(60'000, 1), 26.0);
    STELLO_CHECK_EQ(time::solve_empties(15'000, 8), 26.0);
    STELLO_CHECK_EQ(time::solve_empties(0, 1), time::solve_empties(1, 1));
    STELLO_CHECK_EQ(time::solve_empties(time::MAX_TIME_MS, 256), 34.0);
}

STELLO_TEST(wld_admission_decision_tests) {
    // Recorded stage-4 metrics: clear margin (|score| >= 6) uses 4x stage4_ms; tight margin (< 6) uses 12x.
    STELLO_CHECK_EQ(time::estimate_wld_ms_after_stage4(28, 361, 30), int64_t{1'444});
    STELLO_CHECK(time::should_admit_wld_after_stage4(28, 361, 30, 4'040));   // g46e28 @ 15s
    STELLO_CHECK(!time::should_admit_wld_after_stage4(28, 361, 30, 1'000));  // insufficient remaining allowance
    STELLO_CHECK_EQ(time::estimate_wld_ms_after_stage4(30, 0, 64), int64_t{4});      // r0139e30 clamped >= 1ms * 4
    STELLO_CHECK(time::should_admit_wld_after_stage4(30, 2'778, 18, 28'748));        // g01e30 @ 120s
    STELLO_CHECK(!time::should_admit_exact_after_wld(30, 2'778, 408, 14'374));       // g01e30 skips expensive Exact

    // Tight margin (|stage4_score| < 6): g62e28 skips at 15s (4,040ms cap) and admits at 30s (8,092ms cap).
    STELLO_CHECK_EQ(time::estimate_wld_ms_after_stage4(28, 500, 0), int64_t{6'000});
    STELLO_CHECK(!time::should_admit_wld_after_stage4(28, 500, 0, 4'040));
    STELLO_CHECK(time::should_admit_wld_after_stage4(28, 500, 0, 8'092));

    // Boundary & overflow guards.
    STELLO_CHECK(!time::should_admit_wld_after_stage4(24, 10, 20, 0));
    STELLO_CHECK_EQ(time::estimate_wld_ms_after_stage4(14, 50, 0), int64_t{1});
    STELLO_CHECK(time::should_admit_wld_after_stage4(14, 50, 0, 1));
    STELLO_CHECK_EQ(time::estimate_wld_ms_after_stage4(28, time::MAX_TIME_MS, 0), time::MAX_TIME_MS);
    STELLO_CHECK(time::should_admit_exact_after_wld(26, 2'000, 1'000, 1));
    STELLO_CHECK(!time::should_admit_exact_after_wld(26, 2'000, 1'000, 0));
}

// ---- Stable & Last4..1 unit tests ----

STELLO_TEST(stable_discs_unit_test) {
    STELLO_CHECK_EQ(endgame::stable::of(1, 0), uint64_t{1});
    STELLO_CHECK_EQ(endgame::stable::of(2, 0), uint64_t{0});
    STELLO_CHECK_EQ(endgame::stable::of(0xFFULL, 0), uint64_t{0xFFULL});
    STELLO_CHECK_EQ(endgame::stable::of(0x0000'0008'1000'0000ULL, 0x0000'0010'0800'0000ULL), uint64_t{0});
    STELLO_CHECK_EQ(
        endgame::stable::of(0x5555'5555'5555'5555ULL, 0xAAAA'AAAA'AAAA'AAAAULL),
        uint64_t{0x5555'5555'5555'5555ULL});
}

STELLO_TEST(last_flip_counts_equal_flips_and_abort_paths) {
    uint64_t state = 0x9E37'79B9'7F4A'7C15ULL;
    auto next = [&]() noexcept {
        state ^= state << 13;
        state ^= state >> 7;
        state ^= state << 17;
        return state;
    };

    for (int round = 0; round < 2'000; ++round) {
        uint64_t own = 0;
        switch (round % 4) {
            case 0: own = next(); break;
            case 1: own = next() & next(); break;
            case 2: own = next() | next(); break;
            default: own = next() & next() & next(); break;
        }
        for (uint32_t sq = 0; sq < 64; ++sq) {
            const uint64_t bit = uint64_t{1} << sq;
            const int32_t expected = static_cast<int32_t>(std::popcount(endgame::bits::flips(own & ~bit, ~own & ~bit, sq)));
            STELLO_CHECK_EQ(search::detail::last_flip_count_for_test(own, sq), expected);
        }
    }

    search::SearchEngine engine(10);
    search::SearchSignals stop;
    stop.cancel();
    search::Searcher searcher = engine.searcher({}, stop, 4);

    auto check_cancelled = [&](auto fn) {
#if STELLO_ABORT_EXCEPTIONS
        bool caught = false;
        try {
            (void)fn();
        } catch (search::Abort a) {
            caught = (a == search::Abort::Cancelled);
        }
        STELLO_CHECK(caught);
#else
        const auto res = fn();
        STELLO_CHECK(res.is_err() && res.abort_reason() == search::Abort::Cancelled);
#endif
    };

    searcher.nodes = 1022;
    searcher.next_abort_check = 1024;
    check_cancelled([&]() { return searcher.last4(0, ~uint64_t{0b1111}, 0); });

    searcher.nodes = 1022;
    searcher.next_abort_check = 1024;
    check_cancelled([&]() { return searcher.last3(0, ~uint64_t{0b111}, 0, 0, 1, 2, 0b111); });

    searcher.nodes = 1022;
    searcher.next_abort_check = 1024;
    check_cancelled([&]() { return searcher.last2(0, ~uint64_t{0b11}, 0, 0, 1); });

    searcher.nodes = 1022;
    searcher.next_abort_check = 1024;
    check_cancelled([&]() { return searcher.last1(0, 0, 0); });
}

// ---- Endgame search unit tests ----

STELLO_TEST(endgame_shallow_and_unit_regressions) {
    search::SearchEngine engine(10);
    search::Searcher searcher = engine.searcher({}, search::no_stop(), 64);

    uint64_t seed = 0x2545'F491'4F6C'DD1DULL;
    int checked = 0;
    for (int game = 0; game < 300; ++game) {
        Board board = Board::initial();
        Player player = Player::Black;
        while (board.empty_count() > 6 && !board.is_game_over()) {
            const uint64_t moves = board.legal_moves(player);
            if (moves != 0) {
                seed ^= seed << 13;
                seed ^= seed >> 7;
                seed ^= seed << 17;
                uint32_t pick = static_cast<uint32_t>(seed % static_cast<uint64_t>(std::popcount(moves)));
                uint64_t rest = moves;
                while (pick > 0) {
                    rest &= (rest - 1ULL);
                    --pick;
                }
                board = board.play_unchecked(player, static_cast<uint32_t>(std::countr_zero(rest)));
            }
            player = opponent(player);
        }

        const uint64_t own = board.discs(player);
        const uint64_t opp = board.discs(opponent(player));
        const int32_t empties = static_cast<int32_t>(board.empty_count());
        if (empties == 0) {
            continue;
        }

        const int32_t score = exact_bits_minimax(own, opp, false);
        const auto unwrap = [](auto res) {
#if STELLO_ABORT_EXCEPTIONS
            return res;
#else
            STELLO_CHECK(res.is_ok());
            return res.value;
#endif
        };
        STELLO_CHECK_EQ(unwrap(searcher.solve_shallow(own, opp, -64, 64, empties, false)), score);
        for (const int32_t alpha : {-10, -1, 0, 4}) {
            const int32_t b = unwrap(searcher.solve_shallow(own, opp, alpha, alpha + 1, empties, false));
            STELLO_CHECK_EQ(b > alpha, score > alpha);
        }
        ++checked;
    }
    STELLO_CHECK(checked > 200);
    STELLO_CHECK(searcher.nodes > 0 && searcher.evaluations > 0);

    // ordering_value terminal evaluations & abort check paths
    {
        search::SearchEngine e2(10);
        search::Searcher s2 = e2.searcher({}, search::no_stop(), 64);
#if STELLO_ABORT_EXCEPTIONS
        (void)s2.ordering_value(0, ~uint64_t{0}, 0, -64, 64);
        STELLO_CHECK_EQ(s2.nodes, uint64_t{1});
        STELLO_CHECK_EQ(s2.evaluations, uint64_t{1});
        STELLO_CHECK_EQ(s2.ordering_value(0, ~uint64_t{0}, 1, -64, 64), search::final_score(0, ~uint64_t{0}));
        STELLO_CHECK_EQ(s2.nodes, uint64_t{2});
        STELLO_CHECK_EQ(s2.evaluations, uint64_t{2});
#else
        STELLO_CHECK(s2.ordering_value(0, ~uint64_t{0}, 0, -64, 64).is_ok());
        STELLO_CHECK_EQ(s2.nodes, uint64_t{1});
        STELLO_CHECK_EQ(s2.evaluations, uint64_t{1});
        const auto ov1 = s2.ordering_value(0, ~uint64_t{0}, 1, -64, 64);
        STELLO_CHECK(ov1.is_ok() && ov1.value == search::final_score(0, ~uint64_t{0}));
        STELLO_CHECK_EQ(s2.nodes, uint64_t{2});
        STELLO_CHECK_EQ(s2.evaluations, uint64_t{2});
#endif
    }

    // undone_first_keeps_decided_moves_out_of_the_sort
    {
        std::array<search::EndMove, 4> moves = {{
            {1, -5, 0, 0},
            {2, 100, 0, 0},
            {3, 5, 0, 0},
            {4, 200, 0, 0},
        }};
        const size_t order_count = search::detail::undone_first_for_test(moves, (uint64_t{1} << 2) | (uint64_t{1} << 4));
        STELLO_CHECK_EQ(order_count, size_t{2});
        STELLO_CHECK_EQ(moves[0].square, uint32_t{1});
        STELLO_CHECK_EQ(moves[1].square, uint32_t{3});
        for (size_t i = 0; i < order_count; ++i) {
            search::detail::swap_next_best_for_test(std::span<search::EndMove>(moves.data(), order_count), i);
        }
        STELLO_CHECK_EQ(moves[0].square, uint32_t{3});
        STELLO_CHECK_EQ(moves[1].square, uint32_t{1});
    }

    // end_deep_stores_the_move_with_the_best_etc_fail_low_value
    {
        uint64_t s = 0x2545'F491'4F6C'DD1DULL;
        Board board;
        Player player = Player::Black;
        uint64_t legal = 0;
        for (;;) {
            board = Board::initial();
            player = Player::Black;
            while (board.empty_count() > 14) {
                uint64_t mv = board.legal_moves(player);
                if (mv == 0) {
                    player = opponent(player);
                    mv = board.legal_moves(player);
                }
                if (mv == 0) {
                    break;
                }
                s ^= s << 13;
                s ^= s >> 7;
                s ^= s << 17;
                uint32_t pick = static_cast<uint32_t>(s % static_cast<uint64_t>(std::popcount(mv)));
                while (pick > 0) {
                    mv &= (mv - 1ULL);
                    --pick;
                }
                board = board.play_unchecked(player, static_cast<uint32_t>(std::countr_zero(mv)));
                player = opponent(player);
            }
            if (board.empty_count() != 14) {
                continue;
            }
            legal = board.legal_moves(player);
            if (legal == 0) {
                player = opponent(player);
                legal = board.legal_moves(player);
            }
            if (legal == 0) {
                continue;
            }
            const size_t count = static_cast<size_t>(std::popcount(legal));
            std::array<search::EndMove, 64> buf{};
            if (!search::detail::fill_end_moves_for_test(
                    board.discs(player), board.discs(opponent(player)), legal, std::span<search::EndMove>(buf.data(), count)))
            {
                break;
            }
        }

        search::SearchEngine e3(12);
        const uint32_t root_empties = board.empty_count();
        const uint64_t own = board.discs(player);
        const uint64_t opp = board.discs(opponent(player));
        search::Searcher s3 = e3.searcher({}, search::no_stop(), root_empties);
        int32_t best_move = -1;
        int32_t best_value = -search::END_INFINITY;
        int32_t index = 0;
        uint64_t remaining = legal;
        while (remaining != 0) {
            const uint32_t sq = static_cast<uint32_t>(std::countr_zero(remaining));
            remaining &= (remaining - 1ULL);
            const uint64_t f = bits::flips(own, opp, sq);
            const uint64_t child_own = opp ^ f;
            const uint64_t child_opp = own ^ f ^ (uint64_t{1} << sq);
            const int32_t val = 10 + index;
            if (val > best_value) {
                best_value = val;
                best_move = static_cast<int32_t>(sq);
            }
            s3.endgame_table->store_at_root(
                child_own, child_opp, search::ENDGAME_TT_TAG, static_cast<int32_t>(root_empties) - 1,
                search::Bound::Exact, -val, -1, root_empties);
            ++index;
        }
#if STELLO_ABORT_EXCEPTIONS
        STELLO_CHECK_EQ(s3.end_deep(own, opp, 63, 14, true, legal), best_value);
#else
        const auto deep_res = s3.end_deep(own, opp, 63, 14, true, legal);
        STELLO_CHECK(deep_res.is_ok() && deep_res.value == best_value);
#endif
        const auto hit = s3.endgame_table->get_at_root(own, opp, search::ENDGAME_TT_TAG, root_empties);
        STELLO_CHECK(hit.has_value());
        STELLO_CHECK_EQ(static_cast<int32_t>(hit->mv), best_move);
    }
}

// ---- Midgame SearchEngine unit regressions ----

STELLO_TEST(midgame_hash_cutoffs_and_model_unit_tests) {
    const int32_t mv = static_cast<int32_t>(std::countr_zero(Board::initial().legal_moves(Player::Black)));
    auto check_cached = [&](search::Bound bound, int32_t value, int32_t depth, int32_t stored_move, bool expected_cut) {
        SearchOptions opts;
        opts.selective = false;
        search::SearchEngine engine(10, opts);
        const Board board = Board::initial();
        const Player player = Player::Black;
        search::Searcher s = engine.searcher({}, search::no_stop(), 64);
        s.midgame_table->store(
            board.discs(player), board.discs(opponent(player)), static_cast<int32_t>(player_index(player)),
            depth, bound, value, stored_move);
        s.hash_get_height = 0;
        s.hash_put_height = 0;
#if STELLO_ABORT_EXCEPTIONS
        const auto res = s.search(board, player, 2, 0, -1, 0, 1);
#else
        const auto boxed = s.search(board, player, 2, 0, -1, 0, 1);
        STELLO_CHECK(boxed.is_ok());
        const auto res = boxed.value;
#endif
        STELLO_CHECK_EQ(s.nodes == 1, expected_cut);
        if (expected_cut && bound == search::Bound::Upper && value == 0 && stored_move == mv && depth == 2) {
            STELLO_CHECK_EQ(res.score, 0);
            STELLO_CHECK_EQ(res.mv, mv);
        }
    };

    check_cached(search::Bound::Upper, 0, 2, mv, true);
    check_cached(search::Bound::Upper, -1, 2, mv, true);
    check_cached(search::Bound::Upper, 1, 2, mv, false);
    check_cached(search::Bound::Upper, 0, 1, mv, false);
    check_cached(search::Bound::Upper, 0, 2, -1, false);
    check_cached(search::Bound::Upper, 0, 2, 0, false);
    check_cached(search::Bound::Lower, 1, 2, mv, true);
    check_cached(search::Bound::Lower, 0, 2, mv, false);
    check_cached(search::Bound::Exact, 0, 2, mv, true);

    // shallow_depth_keeps_the_parity
    const std::array<int32_t, 10> expected_shallow = {1, 0, 1, 2, 3, 2, 3, 4, 5, 4};
    for (int32_t d = 1; d <= 10; ++d) {
        STELLO_CHECK_EQ(search::detail::probcut_shallow_depth(d), expected_shallow[static_cast<size_t>(d - 1)]);
    }

    // errors_follow_the_fitted_model
    const auto errors = search::detail::make_probcut_errors(1.0);
    STELLO_CHECK_EQ((*errors)[30][6], 361);
    for (size_t discs = 0; discs < 65; ++discs) {
        for (size_t d = 1; d <= 60; ++d) {
            STELLO_CHECK((*errors)[discs][d] >= 50);
        }
    }

    // move_to_front
    std::array<int32_t, 4> mtf = {1, 2, 3, 4};
    const std::array<int32_t, 2> imp = {3, 4};
    search::detail::move_to_front(mtf, imp);
    STELLO_CHECK((mtf == std::array<int32_t, 4>{4, 3, 1, 2}));

    // final_scores
    STELLO_CHECK_EQ(search::final_score(0b111ULL, 0b1ULL), 2 + 60);
    STELLO_CHECK_EQ(search::final_score(0b1ULL, 0b111ULL), -2 - 60);
    STELLO_CHECK_EQ(search::game_over_score(0b11ULL, 0b1100ULL), 0);
    STELLO_CHECK_EQ(search::game_over_score(~uint64_t{0}, 0), 64 + search::WIN_SCORE);
}

STELLO_TEST(persistent_engine_ages_full_table_across_game_positions) {
    search::SearchEngine engine(12);
    Board board = Board::initial();
    Player player = Player::Black;
    uint64_t total_nodes = 0;

    for (uint32_t ply = 0; ply < 34; ++ply) {
        uint64_t moves = board.legal_moves(player);
        if (moves == 0) {
            player = opponent(player);
            moves = board.legal_moves(player);
        }
        STELLO_CHECK(moves != 0);
        const SearchResult res = engine.search_simple(board, player, SearchLimits::fixed_depth(12));
        STELLO_CHECK_EQ(res.depth, 12);
        total_nodes += res.nodes;

        const uint32_t steps = (ply * 7U) % static_cast<uint32_t>(std::popcount(moves));
        for (uint32_t k = 0; k < steps; ++k) {
            moves &= (moves - 1ULL);
        }
        board = board.play_unchecked(player, static_cast<uint32_t>(std::countr_zero(moves)));
        player = opponent(player);
    }

    STELLO_CHECK_EQ(total_nodes, uint64_t{1'117'317});
}

// ---- Full 105-signature baseline integration test (Stello 3.1) ----

STELLO_TEST(stello_v3_all_105_signatures_match_baseline) {
    const auto lines = split_lines(read_repo_text("Stello.Net/Stello.Engine.Tests/Data/stello-v3-signatures.txt"));
    const auto mid_positions = load_bench_file("midgame.txt");
    const auto ffo_positions = load_bench_file("ffo-40-59.txt");

    const cpu::CpuTier saved_tier = cpu::active_tier();
    struct RestoreTier {
        cpu::CpuTier tier;
        ~RestoreTier() { (void)cpu::set_forced_tier(tier); }
    } restore_tier{saved_tier};

    std::vector<cpu::CpuTier> tiers = {cpu::CpuTier::Portable};
    if (cpu::has_avx2_bmi2()) {
        tiers.push_back(cpu::CpuTier::V3);
    }
    if (cpu::has_avx512_v4()) {
        tiers.push_back(cpu::CpuTier::V4);
    }

    for (const cpu::CpuTier tier : tiers) {
        STELLO_CHECK(cpu::set_forced_tier(tier));
        search::SearchEngine engine(19);
        size_t mid_count = 0;
        size_t ffo_count = 0;

        for (const auto& line : lines) {
            if (line.empty() || line[0] == '#') {
                continue;
            }
            const auto fields = split_char(line, ' ');
            STELLO_CHECK_EQ(fields.size(), size_t{8});

            const auto& catalog = (fields[0] == "midgame.txt") ? mid_positions : ffo_positions;
            const auto it = std::find_if(catalog.begin(), catalog.end(), [&](const auto& p) { return p.id == fields[1]; });
            STELLO_CHECK_MSG(it != catalog.end(), line);

            SearchLimits limits = SearchLimits::solve();
            if (fields[2] != "solve") {
                STELLO_CHECK(fields[2].rfind("depth=", 0) == 0);
                const int32_t depth = std::stoi(fields[2].substr(6));
                limits = SearchLimits::fixed_depth(depth);
                ++mid_count;
            } else {
                ++ffo_count;
            }

            engine.clear_hash();
            const SearchResult res = engine.search_simple(it->board, it->player, limits);
            const std::string actual = fields[0] + " " + fields[1] + " " + fields[2] + " "
                                     + res.mv.to_string() + " " + std::to_string(res.score) + " "
                                     + std::string(score_kind_name(res.kind)) + " "
                                     + std::to_string(res.depth) + " " + std::to_string(res.nodes);
            STELLO_CHECK_EQ_MSG(actual, line, fields[1]);
        }

        STELLO_CHECK_EQ(mid_count, size_t{100});
        STELLO_CHECK_EQ(ffo_count, size_t{5});
    }
}

// ---- Random endings & interactive/time tests ----

STELLO_TEST(solver_finds_exact_score_of_random_endings) {
    search::SearchEngine engine(14);
    uint64_t seed = 0x9E37'79B9'7F4A'7C15ULL;
    auto random_idx = [&](uint32_t n) noexcept -> uint32_t {
        seed ^= seed << 13;
        seed ^= seed >> 7;
        seed ^= seed << 17;
        return static_cast<uint32_t>(seed % static_cast<uint64_t>(n));
    };

    int checked = 0;
    for (int game = 0; game < 120; ++game) {
        const uint32_t target = 2U + static_cast<uint32_t>(game % 10); // 2-11 empties
        Board board = Board::initial();
        Player player = Player::Black;
        while (board.empty_count() > target && !board.is_game_over()) {
            const uint64_t moves = board.legal_moves(player);
            if (moves != 0) {
                std::vector<Square> sqs;
                for (const Square sq : Square::in_mask(moves)) {
                    sqs.push_back(sq);
                }
                board = board.play_unchecked(player, sqs[random_idx(static_cast<uint32_t>(sqs.size()))].index());
            }
            player = opponent(player);
        }

        if (board.legal_moves(player) == 0) {
            continue;
        }

        engine.clear_hash();
        const SearchResult res = engine.search_simple(board, player, SearchLimits::solve());
        const int32_t score = exact_minimax(board, player, false);
        STELLO_CHECK_EQ(res.score, score);
        STELLO_CHECK(res.kind == ScoreKind::Exact);
        STELLO_CHECK(res.mv.square.has_value());
        const Board after = board.play_unchecked(player, res.mv.square->index());
        STELLO_CHECK_EQ(-exact_minimax(after, opponent(player), false), score);
        ++checked;
    }

    STELLO_CHECK(checked > 100);
}

STELLO_TEST(move_now_and_cancel_stop_a_solve) {
    const auto [board, player] = find_bench_pos("ffo-40-59.txt", "49");
    (void)eval::EvalWeights::built_in();

    for (const bool do_move_now : {true, false}) {
        search::SearchSignals signals;
        const auto t0 = std::chrono::steady_clock::now();
        std::thread setter([&]() {
            std::this_thread::sleep_for(std::chrono::milliseconds(300));
            if (do_move_now) {
                signals.move_now();
            } else {
                signals.cancel();
            }
        });

        search::SearchEngine engine(16);
        uint64_t nodes = 0;
        const auto outcome = engine.search(
            board,
            player,
            SearchLimits::solve(),
            [&](const SearchInfo& info) { nodes = info.nodes; },
            signals);
        const auto elapsed = std::chrono::steady_clock::now() - t0;
        setter.join();

        STELLO_CHECK(elapsed >= std::chrono::milliseconds(290));
        STELLO_CHECK(elapsed < std::chrono::seconds(5));
        STELLO_CHECK(nodes > 100'000);
        if (do_move_now) {
            STELLO_CHECK(outcome.ok);
            STELLO_CHECK(outcome.result.mv.square.has_value());
            STELLO_CHECK((board.legal_moves(player) & outcome.result.mv.square->bit()) != 0);
            STELLO_CHECK(outcome.result.nodes > 0);
        } else {
            STELLO_CHECK(!outcome.ok);
            STELLO_CHECK(outcome.error == search::SearchError::Cancelled);
        }
    }
}

namespace {

template <typename Pred>
SearchResult solve_with_move_now_at(const Board& board, Player player, Pred stop_at) {
    search::SearchSignals signals;
    search::SearchEngine engine(16);
    bool stopped = false;
    const auto outcome = engine.search(
        board,
        player,
        SearchLimits::solve(),
        [&](const SearchInfo& info) {
            if (!stopped && stop_at(info)) {
                stopped = true;
                signals.move_now();
            }
        },
        signals);
    STELLO_CHECK(outcome.ok);
    STELLO_CHECK(stopped);
    return outcome.result;
}

} // namespace

STELLO_TEST(stopped_solve_score_kinds) {
    {
        const auto [board, player] = find_bench_pos("ffo-40-59.txt", "40");
        const int32_t empties = static_cast<int32_t>(board.empty_count());
        const SearchResult res = solve_with_move_now_at(
            board, player, [&](const SearchInfo& info) { return info.depth == empties && info.kind == ScoreKind::Exact; });
        STELLO_CHECK(res.kind == ScoreKind::WinLossDraw);
        STELLO_CHECK(res.score > 0);
        STELLO_CHECK_EQ(res.depth, empties);
        STELLO_CHECK(res.mv.square.has_value());
        STELLO_CHECK((board.legal_moves(player) & res.mv.square->bit()) != 0);
    }

    {
        const auto [board, player] = find_bench_pos("ffo-40-59.txt", "40");
        const int32_t empties = static_cast<int32_t>(board.empty_count());
        const SearchResult res = solve_with_move_now_at(
            board,
            player,
            [&](const SearchInfo& info) {
                return info.depth == empties
                    && info.kind == ScoreKind::Exact
                    && info.best_move.has_value()
                    && info.best_move->to_string() == "a2";
            });
        STELLO_CHECK(res.kind == ScoreKind::WinLossDraw);
        STELLO_CHECK(res.score > 0);
        STELLO_CHECK_EQ(res.depth, empties);
        STELLO_CHECK_EQ(res.mv.to_string(), std::string("a2"));
    }

    {
        const auto [board, player] = find_bench_pos("ffo-40-59.txt", "41");
        const int32_t empties = static_cast<int32_t>(board.empty_count());
        SearchOptions ns_opts;
        ns_opts.selective = false;
        search::SearchSignals signals;
        search::SearchEngine engine(16, ns_opts);
        bool stopped = false;
        const auto outcome = engine.search(
            board,
            player,
            SearchLimits::solve(),
            [&](const SearchInfo& info) {
                if (!stopped && info.depth == empties && info.kind == ScoreKind::WinLossDraw && info.score == 0) {
                    stopped = true;
                    signals.move_now();
                }
            },
            signals);
        STELLO_CHECK(outcome.ok);
        STELLO_CHECK(stopped);
        const SearchResult res = outcome.result;
        STELLO_CHECK(res.kind == ScoreKind::Heuristic);
        STELLO_CHECK_EQ(res.score, 0);
        STELLO_CHECK_EQ(res.depth, search::SOLVE_ORDERING_LOOKS);
        STELLO_CHECK(res.mv.square.has_value());
        STELLO_CHECK((board.legal_moves(player) & res.mv.square->bit()) != 0);
    }

    {
        const auto board = Board::parse("XXXXXXXO--OOOXXXOOOOXOOXXOXXXOOX-XOXOX-XOOXOOO---XOXOOO-XOOOOOOO");
        STELLO_CHECK(board.has_value());
        const Player player = Player::Black;
        const SearchResult res = solve_with_move_now_at(
            *board, player, [&](const SearchInfo& info) {
                return info.depth == 8 && info.kind == ScoreKind::WinLossDraw && info.score < 0;
            });
        STELLO_CHECK(res.kind == ScoreKind::None);
        STELLO_CHECK(res.mv.square.has_value());
        STELLO_CHECK((board->legal_moves(player) & res.mv.square->bit()) != 0);
    }
}

STELLO_TEST(trivial_positions_only_moves_and_selective) {
    search::SearchEngine engine(10);
    const std::string text = "XO" + std::string(62, '-');
    const auto trivial = Board::parse(text);
    STELLO_CHECK(trivial.has_value());

    const SearchResult single = engine.search_simple(*trivial, Player::Black, SearchLimits::fixed_depth(8));
    STELLO_CHECK_EQ(single.mv.to_string(), std::string("c1"));
    STELLO_CHECK(single.kind == ScoreKind::None);
    STELLO_CHECK_EQ(single.nodes, uint64_t{0});

    const SearchResult pass = engine.search_simple(*trivial, Player::White, SearchLimits::fixed_depth(8));
    STELLO_CHECK(pass.mv.is_pass());
    STELLO_CHECK(pass.kind == ScoreKind::None);

    // only_moves
    search::SearchEngine e2(12);
    const auto [board, player] = find_bench_pos("midgame.txt", "g01e48");
    const uint64_t legal = board.legal_moves(player);
    const uint64_t only = uint64_t{1} << std::countr_zero(legal);
    const SearchLimits d6 = SearchLimits::fixed_depth(6);

    const auto ok_res = e2.search(board, player, d6, {}, search::no_stop(), only);
    STELLO_CHECK(ok_res.ok);
    STELLO_CHECK(ok_res.result.mv.square.has_value());
    STELLO_CHECK_EQ(ok_res.result.mv.square->bit(), only);
    STELLO_CHECK(ok_res.result.kind == ScoreKind::Heuristic);
    STELLO_CHECK_EQ(ok_res.result.depth, 6);
    STELLO_CHECK(ok_res.result.nodes > 0);

    const auto bad_res = e2.search(board, player, d6, {}, search::no_stop(), ~legal);
    STELLO_CHECK(!bad_res.ok);
    STELLO_CHECK(bad_res.error == search::SearchError::NoLegalOnlyMove);

    // selective_search_cuts_nodes
    const auto [b42, p42] = find_bench_pos("midgame.txt", "g01e42");
    const SearchLimits d8 = SearchLimits::fixed_depth(8);
    const SearchResult selective = search::SearchEngine(16).search_simple(b42, p42, d8);
    SearchOptions plain_opts;
    plain_opts.selective = false;
    const SearchResult plain = search::SearchEngine(16, plain_opts).search_simple(b42, p42, d8);
    STELLO_CHECK(plain.nodes > selective.nodes);

    // select_by_id_range FFO #50-#59
    const auto selected = cli::select_by_id_range(load_bench_file("ffo-40-59.txt"), 50, 59);
    STELLO_CHECK_EQ(selected.size(), size_t{10});
    for (size_t i = 0; i < 10; ++i) {
        STELLO_CHECK_EQ(selected[i].id, std::to_string(50 + i));
    }
}

namespace {

std::atomic<uint64_t> g_jumping_ms{0};
Duration jumping_clock() {
    return std::chrono::milliseconds(g_jumping_ms.fetch_add(200, std::memory_order_relaxed));
}

std::atomic<uint64_t> g_manual_ms{0};
Duration manual_clock() {
    return std::chrono::milliseconds(g_manual_ms.load(std::memory_order_relaxed));
}

} // namespace

STELLO_TEST(progress_and_time_limit_tests) {
    // progress_reports_every_root_move_and_heartbeats
    {
        g_jumping_ms.store(0, std::memory_order_relaxed);
        search::SearchEngine engine(16);
        engine.set_clock(&jumping_clock);
        const auto [board, player] = find_bench_pos("midgame.txt", "g01e36");
        const size_t root_moves = static_cast<size_t>(std::popcount(board.legal_moves(player)));
        std::vector<SearchInfo> reports;
        const auto outcome = engine.search(
            board, player, SearchLimits::fixed_depth(8),
            [&](const SearchInfo& info) { reports.push_back(info); });
        STELLO_CHECK(outcome.ok);

        size_t depth1 = 0;
        for (const auto& r : reports) {
            if (r.depth == 1) {
                ++depth1;
            }
            STELLO_CHECK((board.legal_moves(player) & r.current_move.bit()) != 0);
        }
        STELLO_CHECK_EQ(depth1, root_moves);

        size_t heartbeats = 0;
        for (size_t i = 1; i < reports.size(); ++i) {
            STELLO_CHECK(reports[i - 1].depth <= reports[i].depth);
            STELLO_CHECK(reports[i - 1].nodes <= reports[i].nodes);
            if (reports[i - 1].depth == reports[i].depth
                && reports[i - 1].current_move == reports[i].current_move
                && reports[i - 1].best_move == reports[i].best_move)
            {
                ++heartbeats;
            }
        }
        STELLO_CHECK(heartbeats > 0);
        STELLO_CHECK_EQ(reports.back().depth, 8);
        STELLO_CHECK(reports.back().best_move == outcome.result.mv.square);
        STELLO_CHECK_EQ(reports.back().score, outcome.result.score);
        STELLO_CHECK(reports.back().kind == ScoreKind::Heuristic);
    }

    // soft_time_rule_stops_before_a_new_iteration
    {
        const auto [board, player] = find_bench_pos("midgame.txt", "g02e42");
        const SearchLimits limits = SearchLimits::time_per_move_ms(3000);
        struct Case {
            std::optional<int32_t> pct;
            uint64_t (*time_after)(int32_t);
            int32_t expected;
        };
        const std::array<Case, 3> cases = {{
            {std::nullopt, [](int32_t d) -> uint64_t { return d >= 3 ? 2001 : 0; }, 3},
            {std::nullopt, [](int32_t d) -> uint64_t { return (d == 3 || d == 4) ? 2000 : (d >= 5 ? 2500 : 0); }, 5},
            {50, [](int32_t d) -> uint64_t { return d >= 2 ? 1600 : 0; }, 2},
        }};

        for (const auto& c : cases) {
            g_manual_ms.store(0, std::memory_order_relaxed);
            SearchOptions opts;
            opts.soft_time_percent = c.pct;
            search::SearchEngine engine(16, opts);
            engine.set_clock(&manual_clock);
            engine.set_iteration_done([&](int32_t d, int32_t) {
                g_manual_ms.store(c.time_after(d), std::memory_order_relaxed);
            });
            int32_t deepest = 0;
            const auto outcome = engine.search(
                board, player, limits,
                [&](const SearchInfo& info) { deepest = (std::max)(deepest, info.depth); });
            STELLO_CHECK(outcome.ok);
            STELLO_CHECK_EQ(outcome.result.depth, c.expected);
            STELLO_CHECK(outcome.result.kind == ScoreKind::Heuristic);
            STELLO_CHECK_EQ(deepest, c.expected);
        }
    }

    // hard_time_limit_stops_within_an_iteration
    {
        g_manual_ms.store(0, std::memory_order_relaxed);
        search::SearchEngine engine(16);
        engine.set_clock(&manual_clock);
        const auto [board, player] = find_bench_pos("midgame.txt", "g11e42");
        std::vector<SearchInfo> reports;
        const auto outcome = engine.search(
            board, player, SearchLimits::time_per_move_ms(1000),
            [&](const SearchInfo& info) {
                if (info.depth == 9) {
                    g_manual_ms.store(1000, std::memory_order_relaxed);
                }
                reports.push_back(info);
            });
        STELLO_CHECK(outcome.ok);
        STELLO_CHECK_EQ(outcome.result.depth, 9);
        STELLO_CHECK(outcome.result.kind == ScoreKind::Heuristic);
        std::vector<SearchInfo> nines;
        for (const auto& r : reports) {
            if (r.depth == 9) {
                nines.push_back(r);
            }
        }
        STELLO_CHECK(!nines.empty());
        STELLO_CHECK(nines.size() < static_cast<size_t>(std::popcount(board.legal_moves(player))));
        STELLO_CHECK(outcome.result.mv.square == nines.back().best_move);
    }

    // real clock time_per_move
    {
        search::SearchEngine engine(16);
        (void)eval::EvalWeights::built_in();
        for (const int64_t limit : {int64_t{30}, int64_t{200}}) {
            engine.clear_hash();
            const auto t0 = std::chrono::steady_clock::now();
            const SearchResult res = engine.search_simple(Board::initial(), Player::Black, SearchLimits::time_per_move_ms(limit));
            const auto elapsed = std::chrono::steady_clock::now() - t0;
            STELLO_CHECK(elapsed < std::chrono::milliseconds(limit + 30));
            STELLO_CHECK(res.elapsed <= elapsed);
            STELLO_CHECK(res.kind == ScoreKind::Heuristic);
            STELLO_CHECK(res.depth >= 1);
            STELLO_CHECK(res.mv.square.has_value());
            STELLO_CHECK((Board::initial().legal_moves(Player::Black) & res.mv.square->bit()) != 0);
        }
    }

    // cancel & move_now from another thread on midgame
    {
        const auto [board, player] = find_bench_pos("midgame.txt", "g03e48");
        {
            search::SearchSignals signals;
            const auto t0 = std::chrono::steady_clock::now();
            std::thread setter([&]() {
                std::this_thread::sleep_for(std::chrono::milliseconds(100));
                signals.cancel();
            });
            search::SearchEngine engine(16);
            const auto outcome = engine.search(board, player, SearchLimits::fixed_depth(40), {}, signals);
            const auto elapsed = std::chrono::steady_clock::now() - t0;
            setter.join();
            STELLO_CHECK(!outcome.ok);
            STELLO_CHECK(outcome.error == search::SearchError::Cancelled);
            STELLO_CHECK(elapsed >= std::chrono::milliseconds(90) && elapsed < std::chrono::seconds(5));

            search::SearchSignals pre;
            pre.cancel();
            search::SearchEngine small_e(10);
            const auto pre_out = small_e.search(Board::initial(), Player::Black, SearchLimits::fixed_depth(4), {}, pre);
            STELLO_CHECK(!pre_out.ok);
            STELLO_CHECK(pre_out.error == search::SearchError::Cancelled);
            pre.reset();
            STELLO_CHECK(small_e.search(Board::initial(), Player::Black, SearchLimits::fixed_depth(4), {}, pre).ok);
        }

        {
            search::SearchSignals signals;
            const auto t0 = std::chrono::steady_clock::now();
            std::thread setter([&]() {
                std::this_thread::sleep_for(std::chrono::milliseconds(100));
                signals.move_now();
            });
            search::SearchEngine engine(16);
            const auto outcome = engine.search(board, player, SearchLimits::fixed_depth(40), {}, signals);
            const auto elapsed = std::chrono::steady_clock::now() - t0;
            setter.join();
            STELLO_CHECK(outcome.ok);
            STELLO_CHECK(elapsed >= std::chrono::milliseconds(90) && elapsed < std::chrono::seconds(5));
            STELLO_CHECK(outcome.result.kind == ScoreKind::Heuristic);
            STELLO_CHECK(outcome.result.depth >= 2 && outcome.result.depth < 40);
            STELLO_CHECK(outcome.result.mv.square.has_value());
            STELLO_CHECK((board.legal_moves(player) & outcome.result.mv.square->bit()) != 0);
        }
    }
}

STELLO_TEST(selective_endgame_progress_and_time_per_game_tests) {
    // Selective endgame stages in TimePerMove report Heuristic scores scaled by PATTERN_UNITS_PER_DISC (100).
    {
        const auto [board, player] = find_bench_pos("ffo-40-59.txt", "40");
        const int32_t empties = static_cast<int32_t>(board.empty_count());
        for (const uint32_t threads : {uint32_t{1}, uint32_t{4}}) {
            search::SearchEngine engine(16);
            std::vector<SearchInfo> end_reports;
            const auto limits = *SearchLimits::time_per_move_ms(2000).with_threads(threads);
            const auto outcome = engine.search(board, player, limits, [&](const SearchInfo& info) {
                if (info.depth == empties && info.kind == ScoreKind::Heuristic) {
                    end_reports.push_back(info);
                }
            });
            STELLO_CHECK(outcome.ok);
            STELLO_CHECK(!end_reports.empty());
            bool saw_nonzero_scaled = false;
            for (const auto& info : end_reports) {
                STELLO_CHECK_EQ(info.score % eval::PATTERN_UNITS_PER_DISC, 0);
                STELLO_CHECK(info.score >= -64 * eval::PATTERN_UNITS_PER_DISC && info.score <= 64 * eval::PATTERN_UNITS_PER_DISC);
                if (info.score != 0) {
                    saw_nonzero_scaled = true;
                    STELLO_CHECK(std::abs(info.score) >= eval::PATTERN_UNITS_PER_DISC);
                }
            }
            STELLO_CHECK(saw_nonzero_scaled);
        }
    }

    // One move never takes more than 64 % of the clock: at most 27 % for the midgame search, then at most half of the rest for the
    // solver. (Before 2026-12-30 this checked that a move with 2 minutes left took less than 20 s. The solver's own limit follows the
    // midgame limit, which is now higher, so half of the rest is what usually stops it.)
    {
        const auto [board, player] = find_bench_pos("midgame.txt", "g01e30");
        search::SearchEngine engine(16);
        const auto outcome = engine.search(board, player, SearchLimits::time_per_game_ms(10'000));
        STELLO_CHECK(outcome.ok);
        STELLO_CHECK(outcome.result.elapsed < std::chrono::milliseconds(6'900));
        STELLO_CHECK(outcome.result.mv.square.has_value());
        STELLO_CHECK((board.legal_moves(player) & outcome.result.mv.square->bit()) != 0);
    }

    // Speed-independent g46e28 affordable-win entry under both native and forced portable dispatch.
    {
        const auto [board, player] = find_bench_pos("midgame-exact.txt", "g46e28");
        for (const auto tier : {std::optional<cpu::CpuTier>{std::nullopt}, std::optional<cpu::CpuTier>{cpu::CpuTier::Portable}}) {
            ForcedCpuTierGuard tier_guard(tier);
            g_manual_ms.store(0, std::memory_order_relaxed);
            search::SearchEngine engine(19);
            engine.set_clock(&manual_clock);
            bool saw_wld = false;
            bool saw_exact = false;
            const auto outcome = engine.search(
                board, player, SearchLimits::time_per_game_ms(15'000),
                [&](const SearchInfo& info) {
                    if (info.kind == ScoreKind::WinLossDraw) {
                        saw_wld = true;
                        // Above 5,000 ms soft limit and below 7,500 ms hard cap so WLD completes cleanly without Exact.
                        g_manual_ms.store(6'000, std::memory_order_relaxed);
                    } else if (info.kind == ScoreKind::Exact) {
                        saw_exact = true;
                    }
                });
            STELLO_CHECK(outcome.ok);
            STELLO_CHECK(saw_wld);
            STELLO_CHECK(!saw_exact);
            STELLO_CHECK(outcome.result.mv.square.has_value());
            STELLO_CHECK((board.legal_moves(player) & outcome.result.mv.square->bit()) != 0);
            STELLO_CHECK(outcome.result.kind == ScoreKind::WinLossDraw);
            STELLO_CHECK(outcome.result.score > 0);
        }
    }

    // Soft percentage applies to capped solver allowance (g21e24: 10,000 ms, soft_time_percent = 10 -> 500 ms soft).
    {
        const auto [board, player] = find_bench_pos("midgame-exact.txt", "g21e24");
        const auto base_limits = SearchLimits::time_per_game_ms(10'000);
        SearchOptions opts;
        opts.soft_time_percent = 10;

        // 600 ms arm: exceeds capped 500 ms soft limit so WLD completes and Exact is suppressed.
        {
            g_manual_ms.store(0, std::memory_order_relaxed);
            search::SearchEngine engine(16, opts);
            engine.set_clock(&manual_clock);
            bool saw_wld = false;
            bool saw_exact = false;
            const auto outcome = engine.search(
                board, player, base_limits,
                [&](const SearchInfo& info) {
                    if (info.kind == ScoreKind::WinLossDraw) {
                        saw_wld = true;
                        g_manual_ms.store(600, std::memory_order_relaxed);
                    } else if (info.kind == ScoreKind::Exact) {
                        saw_exact = true;
                    }
                });
            STELLO_CHECK(outcome.ok);
            STELLO_CHECK(saw_wld);
            STELLO_CHECK(!saw_exact);
            STELLO_CHECK(outcome.result.mv.square.has_value());
            STELLO_CHECK((board.legal_moves(player) & outcome.result.mv.square->bit()) != 0);
            STELLO_CHECK(outcome.result.kind == ScoreKind::WinLossDraw);
            STELLO_CHECK(outcome.result.score < 0);
        }

        // 100 ms positive control: stays below 500 ms soft limit so Exact proceeds and returns -4.
        {
            g_manual_ms.store(0, std::memory_order_relaxed);
            search::SearchEngine engine(16, opts);
            engine.set_clock(&manual_clock);
            bool saw_wld = false;
            bool saw_exact = false;
            const auto outcome = engine.search(
                board, player, base_limits,
                [&](const SearchInfo& info) {
                    if (info.kind == ScoreKind::WinLossDraw) {
                        saw_wld = true;
                        g_manual_ms.store(100, std::memory_order_relaxed);
                    } else if (info.kind == ScoreKind::Exact) {
                        saw_exact = true;
                    }
                });
            STELLO_CHECK(outcome.ok);
            STELLO_CHECK(saw_wld);
            STELLO_CHECK(saw_exact);
            STELLO_CHECK(outcome.result.mv.square.has_value());
            STELLO_CHECK((board.legal_moves(player) & outcome.result.mv.square->bit()) != 0);
            STELLO_CHECK(outcome.result.kind == ScoreKind::Exact);
            STELLO_CHECK_EQ(outcome.result.score, -4);
        }
    }

    // Deterministic controlled-clock TimePerGame tests: budget exhaustion & WLD abort preserve valid Heuristic fallback.
    {
        const auto [board, player] = find_bench_pos("midgame-exact.txt", "g21e24");
        // Case A: budget expires during selective endgame -> skips WLD/Exact and returns valid Heuristic move.
        {
            g_manual_ms.store(0, std::memory_order_relaxed);
            search::SearchEngine engine(16);
            engine.set_clock(&manual_clock);
            bool saw_wld = false;
            bool saw_exact = false;
            const auto outcome = engine.search(
                board, player, SearchLimits::time_per_game_ms(10'000),
                [&](const SearchInfo& info) {
                    if (info.depth == 24 && info.kind == ScoreKind::Heuristic) {
                        g_manual_ms.store(12'000, std::memory_order_relaxed);
                    } else if (info.kind == ScoreKind::WinLossDraw) {
                        saw_wld = true;
                    } else if (info.kind == ScoreKind::Exact) {
                        saw_exact = true;
                    }
                });
            STELLO_CHECK(outcome.ok);
            STELLO_CHECK(!saw_wld);
            STELLO_CHECK(!saw_exact);
            STELLO_CHECK(outcome.result.kind == ScoreKind::Heuristic);
            STELLO_CHECK(outcome.result.mv.square.has_value());
            STELLO_CHECK((board.legal_moves(player) & outcome.result.mv.square->bit()) != 0);
        }

        // Case B: stage 4 completes quickly (WLD admitted), then clock jumps during WLD -> cleanly aborts WLD,
        // preserves stage-4 Heuristic move, and never escalates to Exact.
        {
            g_manual_ms.store(0, std::memory_order_relaxed);
            search::SearchEngine engine(16);
            engine.set_clock(&manual_clock);
            bool saw_wld = false;
            bool saw_exact = false;
            const auto outcome = engine.search(
                board, player, SearchLimits::time_per_game_ms(10'000),
                [&](const SearchInfo& info) {
                    if (info.kind == ScoreKind::WinLossDraw) {
                        saw_wld = true;
                        g_manual_ms.store(12'000, std::memory_order_relaxed);
                    } else if (info.kind == ScoreKind::Exact) {
                        saw_exact = true;
                    }
                });
            STELLO_CHECK(outcome.ok);
            STELLO_CHECK(saw_wld);
            STELLO_CHECK(!saw_exact);
            STELLO_CHECK(outcome.result.kind == ScoreKind::Heuristic);
            STELLO_CHECK(outcome.result.mv.square.has_value());
            STELLO_CHECK((board.legal_moves(player) & outcome.result.mv.square->bit()) != 0);
        }

        // Case C: selective-endgame handover uses original soft (1,800 ms) and original hard (2,700 ms)
        // deadlines on g21e24 even when ordinary midgame extended s.hard_limit_ms.
        STELLO_CHECK(time::for_midgame(SearchLimits::time_per_game_ms(10'000), 24) == (time::TimeBudget{1800, 2700}));
        {
            // Arm 1: 1,801 ms at completion of ordinary depth 16 prevents stage 1 from starting.
            g_manual_ms.store(0, std::memory_order_relaxed);
            search::SearchEngine engine(16);
            engine.set_clock(&manual_clock);
            bool saw_stage1 = false;
            bool saw_wld = false;
            bool saw_exact = false;
            engine.set_iteration_done([&](int32_t depth, int32_t) {
                if (depth == 16) {
                    g_manual_ms.store(1'801, std::memory_order_relaxed);
                }
            });
            const auto outcome = engine.search(
                board, player, SearchLimits::time_per_game_ms(10'000),
                [&](const SearchInfo& info) {
                    if (info.depth == 24 && info.kind == ScoreKind::Heuristic) {
                        saw_stage1 = true;
                    } else if (info.kind == ScoreKind::WinLossDraw) {
                        saw_wld = true;
                    } else if (info.kind == ScoreKind::Exact) {
                        saw_exact = true;
                    }
                });
            STELLO_CHECK(outcome.ok);
            STELLO_CHECK(!saw_stage1);
            STELLO_CHECK(!saw_wld);
            STELLO_CHECK(!saw_exact);
            STELLO_CHECK(outcome.result.kind == ScoreKind::Heuristic);
            STELLO_CHECK_EQ(outcome.result.depth, 16);
            STELLO_CHECK(outcome.result.mv.square.has_value());
            STELLO_CHECK((board.legal_moves(player) & outcome.result.mv.square->bit()) != 0);
        }
        {
            // Arm 2: clock jumps to 2,701 ms on first stage-1 progress report -> aborts stage 1 and returns depth-16 fallback.
            g_manual_ms.store(0, std::memory_order_relaxed);
            search::SearchEngine engine(16);
            engine.set_clock(&manual_clock);
            bool saw_stage1 = false;
            bool saw_wld = false;
            bool saw_exact = false;
            const auto outcome = engine.search(
                board, player, SearchLimits::time_per_game_ms(10'000),
                [&](const SearchInfo& info) {
                    if (info.depth == 24 && info.kind == ScoreKind::Heuristic) {
                        saw_stage1 = true;
                        g_manual_ms.store(2'701, std::memory_order_relaxed);
                    } else if (info.kind == ScoreKind::WinLossDraw) {
                        saw_wld = true;
                    } else if (info.kind == ScoreKind::Exact) {
                        saw_exact = true;
                    }
                });
            STELLO_CHECK(outcome.ok);
            STELLO_CHECK(saw_stage1);
            STELLO_CHECK(!saw_wld);
            STELLO_CHECK(!saw_exact);
            STELLO_CHECK(outcome.result.kind == ScoreKind::Heuristic);
            STELLO_CHECK_EQ(outcome.result.depth, 16);
            STELLO_CHECK(outcome.result.mv.square.has_value());
            STELLO_CHECK((board.legal_moves(player) & outcome.result.mv.square->bit()) != 0);
        }
    }
}

STELLO_TEST(microbench_portable_and_v3_parity_tests) {
    search::MicrobenchOptions opts{};
    opts.warmup = 8;
    opts.repeats = 64;
    opts.verbose = true;

    const auto expected_names = search::microbench_names();
    const auto portable = search::run_microbench(opts, cpu::CpuTier::Portable);
    STELLO_CHECK_EQ(portable.size(), expected_names.size());
    for (size_t i = 0; i < portable.size(); ++i) {
        const auto& s = portable[i];
        STELLO_CHECK_EQ(s.name, expected_names[i]);
        STELLO_CHECK(std::isfinite(s.min_cycles) && s.min_cycles >= 0.0);
        STELLO_CHECK(std::isfinite(s.mean_cycles) && s.mean_cycles >= s.min_cycles);
        STELLO_CHECK(std::isfinite(s.stddev_cycles) && s.stddev_cycles >= 0.0);
        STELLO_CHECK(std::isfinite(s.max_cycles) && s.max_cycles >= s.mean_cycles);
        STELLO_CHECK_EQ(s.per_sample.size(), size_t{64});
    }

    auto check_tier = [&](cpu::CpuTier tier) {
        const auto res = search::run_microbench(opts, tier);
        STELLO_CHECK_EQ(res.size(), portable.size());
        for (size_t i = 0; i < res.size(); ++i) {
            STELLO_CHECK_EQ(res[i].name, portable[i].name);
            if (res[i].name != "hash_board") {
                STELLO_CHECK_EQ_MSG(res[i].checksum, portable[i].checksum, std::string(res[i].name));
            }
            STELLO_CHECK(std::isfinite(res[i].mean_cycles) && res[i].mean_cycles >= 0.0);
        }
    };

    if (cpu::has_avx2_bmi2()) {
        check_tier(cpu::CpuTier::V3);
    }
    if (cpu::has_avx512_v4()) {
        check_tier(cpu::CpuTier::V4);
    }
}

STELLO_TEST(phase1_c2_c3_c5_search_and_time_regression_tests) {
    // C2: ybwc=false multi-threaded solve helpers inherit end_mpc_stage & hash heights cleanly on losing/winning FFOs.
    {
        SearchOptions opts;
        opts.ybwc = false;
        search::SearchEngine engine(18, opts);
        for (const char* id : {"40", "41", "43"}) {
            const auto [board, player] = find_bench_pos("ffo-40-59.txt", id);
            engine.clear_hash();
            const auto res = engine.search_simple(board, player, *SearchLimits::solve().with_threads(4));
            STELLO_CHECK(res.kind == ScoreKind::Exact);
            STELLO_CHECK(res.mv.square.has_value());
            STELLO_CHECK((board.legal_moves(player) & res.mv.square->bit()) != 0ULL);
        }
    }

    // C3: Losing endgame (FFO #43 = -12, WLD < 0) keeps heuristic move order / exact solve on 1t and 4t.
    {
        const auto [board, player] = find_bench_pos("ffo-40-59.txt", "43");
        for (const uint32_t threads : {uint32_t{1}, uint32_t{4}}) {
            search::SearchEngine engine(18);
            const auto res = engine.search_simple(board, player, *SearchLimits::solve().with_threads(threads));
            STELLO_CHECK_EQ(res.score, -12);
            STELLO_CHECK(res.kind == ScoreKind::Exact);
            STELLO_CHECK(res.mv.square.has_value());
            STELLO_CHECK((board.legal_moves(player) & res.mv.square->bit()) != 0ULL);
        }
    }

    // C5: Huge and negative time bounds never trigger signed overflow or out-of-order soft/hard budgets.
    {
        constexpr int64_t huge = (std::numeric_limits<int64_t>::max)();
        const time::TimeBudget g_huge = time::for_game(huge, 60, 1);
        STELLO_CHECK(g_huge.hard_ms > 0 && g_huge.hard_ms <= time::MAX_TIME_MS);
        STELLO_CHECK(g_huge.soft_ms >= 0 && g_huge.soft_ms <= g_huge.hard_ms);

        const time::TimeBudget g_neg = time::for_game(-5000, 20, 1);
        STELLO_CHECK(g_neg.hard_ms >= 0 && g_neg.soft_ms >= 0 && g_neg.soft_ms <= g_neg.hard_ms);
        STELLO_CHECK(time::for_game(-5000, 6, 1).hard_ms > 0);

        const auto half_max_limits = SearchLimits::time_per_move_ms(huge / 2);
        const time::TimeBudget m_huge = time::for_midgame(half_max_limits, 60);
        STELLO_CHECK(m_huge.hard_ms > 0 && m_huge.hard_ms <= time::MAX_TIME_MS);
        STELLO_CHECK(m_huge.soft_ms >= 0 && m_huge.soft_ms <= m_huge.hard_ms);

        const auto overtime_limits = SearchLimits::time_per_game_ms(100);
        const time::TimeBudget e_overtime = time::for_endgame(overtime_limits, m_huge, huge / 2);
        STELLO_CHECK(e_overtime.soft_ms >= 0 && e_overtime.soft_ms <= e_overtime.hard_ms);
        STELLO_CHECK(e_overtime.hard_ms <= time::MAX_TIME_MS);

        const time::TimeBudget soft_clamped =
            time::TimeBudget{50, 1000}.with_soft_percent(std::optional<int32_t>{150}, 200);
        STELLO_CHECK_EQ(soft_clamped.soft_ms, 1000);
        STELLO_CHECK_EQ(soft_clamped.hard_ms, 1000);
    }
}

STELLO_TEST(phase4_1d_leaf_wipeout_recognition) {
    const cpu::CpuTier saved_tier = cpu::active_tier();
    struct RestoreTier {
        cpu::CpuTier tier;
        ~RestoreTier() { (void)cpu::set_forced_tier(tier); }
    } restore_tier{saved_tier};

    std::vector<cpu::CpuTier> tiers = {cpu::CpuTier::Portable};
    if (cpu::has_avx2_bmi2()) {
        tiers.push_back(cpu::CpuTier::V3);
    }
    if (cpu::has_avx512_v4()) {
        tiers.push_back(cpu::CpuTier::V4);
    }

    Board before_c5 = Board::initial();
    Player side = Player::Black;
    for (const char* mv : {"f5", "f6", "d3", "e3", "f3", "f4", "f7"}) {
        const auto sq = Square::parse(mv);
        STELLO_CHECK(sq.has_value());
        before_c5 = before_c5.play_unchecked(side, sq->index());
        side = opponent(side);
    }
    STELLO_CHECK(side == Player::White);
    const auto c5 = Square::parse("c5");
    const auto b5 = Square::parse("b5");
    STELLO_CHECK(c5.has_value() && b5.has_value());
    const Board wipe_board = before_c5.play_unchecked(Player::White, c5->index());
    STELLO_CHECK_EQ(wipe_board.discs(Player::Black), uint64_t{0x0020202038380000ULL});
    STELLO_CHECK_EQ(wipe_board.discs(Player::White), uint64_t{0x0000001c00000000ULL});

    const Board swapped(wipe_board.discs(Player::White), wipe_board.discs(Player::Black));
    // Black: c1 (2), White: b1 (1) | d1 (3) | h8 (63).
    // Playing a1 (0) flips b1 only: White survives at d1 & h8 with 0 legal moves, while Black can still play e1 (4).
    const Board pass_board(uint64_t{1} << 2, (uint64_t{1} << 1) | (uint64_t{1} << 3) | (uint64_t{1} << 63));
    const Square sq_a1(0);
    const Square sq_e1(4);

    for (const cpu::CpuTier tier : tiers) {
        STELLO_CHECK(cpu::set_forced_tier(tier));
        for (const bool selective : {false, true}) {
            SearchOptions opts;
            opts.selective = selective;
            search::SearchEngine engine(14, opts);

            // 1. Root look == 0 wipeout (f5 f6 d3 e3 f3 f4 f7 c5 -> b5).
            engine.clear_hash();
            const SearchResult r1 = engine.search_simple(wipe_board, Player::Black, SearchLimits::fixed_depth(1));
            STELLO_CHECK(r1.mv == Move(*b5));
            STELLO_CHECK_EQ(r1.score, search::WIN_SCORE + 64);
            STELLO_CHECK(r1.kind == ScoreKind::Heuristic);
            STELLO_CHECK_EQ(r1.depth, 1);

            // 2. Color-swapped equivalent (White to move).
            engine.clear_hash();
            const SearchResult r2 = engine.search_simple(swapped, Player::White, SearchLimits::fixed_depth(1));
            STELLO_CHECK(r2.mv == Move(*b5));
            STELLO_CHECK_EQ(r2.score, search::WIN_SCORE + 64);
            STELLO_CHECK(r2.kind == ScoreKind::Heuristic);
            STELLO_CHECK_EQ(r2.depth, 1);

            // 3. only_moves excluding b5 keeps legal move set & non-win heuristic score.
            const uint64_t all_moves = wipe_board.legal_moves(Player::Black);
            const uint64_t without_b5 = all_moves & ~b5->bit();
            STELLO_CHECK(without_b5 != 0ULL);
            engine.clear_hash();
            const auto r3 = engine.search(
                wipe_board, Player::Black, SearchLimits::fixed_depth(1), {}, search::no_stop(), without_b5);
            STELLO_CHECK(r3.ok);
            STELLO_CHECK(r3.result.mv != Move(*b5));
            STELLO_CHECK((without_b5 & r3.result.mv.square->bit()) != 0ULL);
            STELLO_CHECK(r3.result.score < search::WIN_SCORE);

            // 4. Interior search_inc look == 0 wipeout (playing c5 from before_c5 at depth 2).
            engine.clear_hash();
            const auto r4 = engine.search(
                before_c5, Player::White, SearchLimits::fixed_depth(2), {}, search::no_stop(), c5->bit());
            STELLO_CHECK(r4.ok);
            STELLO_CHECK(r4.result.mv == Move(*c5));
            STELLO_CHECK_EQ(r4.result.score, -(search::WIN_SCORE + 64));

            // 5. Non-wipeout pass at depth 1 (only_moves = a1 bypasses the 1-move shortcut and evaluates the depth-1 leaf).
            const Board after_a1 = pass_board.play_unchecked(Player::Black, sq_a1.index());
            STELLO_CHECK(after_a1.discs(Player::White) != 0ULL);
            STELLO_CHECK_EQ(after_a1.legal_moves(Player::White), uint64_t{0});
            STELLO_CHECK_EQ(after_a1.legal_moves(Player::Black), sq_e1.bit());
            engine.clear_hash();
            const auto r5 = engine.search(
                pass_board, Player::Black, SearchLimits::fixed_depth(1), {}, search::no_stop(), sq_a1.bit());
            STELLO_CHECK(r5.ok);
            STELLO_CHECK(r5.result.mv == Move(sq_a1));
            STELLO_CHECK(r5.result.kind == ScoreKind::Heuristic);
            STELLO_CHECK_EQ(r5.result.depth, 1);
            STELLO_CHECK(r5.result.nodes >= uint64_t{1});
            STELLO_CHECK(r5.result.score > -search::WIN_SCORE && r5.result.score < search::WIN_SCORE);
        }
    }
}

STELLO_TEST(phase4_3a1_nws_kernels_parity) {
    const cpu::CpuTier saved_tier = cpu::active_tier();
    struct RestoreTier {
        cpu::CpuTier tier;
        ~RestoreTier() { (void)cpu::set_forced_tier(tier); }
    } restore_tier{saved_tier};

    std::vector<cpu::CpuTier> tiers = {cpu::CpuTier::Portable};
    if (cpu::has_avx2_bmi2()) {
        tiers.push_back(cpu::CpuTier::V3);
    }
    if (cpu::has_avx512_v4()) {
        tiers.push_back(cpu::CpuTier::V4);
    }

    const auto [mid_board, mid_player] = find_bench_pos("midgame.txt", "g01e48");
    const auto c4_sq = Square::parse("c4");
    const auto h3_sq = Square::parse("h3");
    STELLO_CHECK(c4_sq.has_value() && h3_sq.has_value());
    const int32_t c4_idx = static_cast<int32_t>(c4_sq->index());
    const int32_t h3_idx = static_cast<int32_t>(h3_sq->index());

    // Pass position: Black c1, White b1 | d1 | h8 -> play a1 leaves White with 0 legal moves and Black with e1 only.
    const Board pass_board(uint64_t{1} << 2, (uint64_t{1} << 1) | (uint64_t{1} << 3) | (uint64_t{1} << 63));
    const Board after_a1 = pass_board.play_unchecked(Player::Black, 0U);
    STELLO_CHECK_EQ(after_a1.legal_moves(Player::White), uint64_t{0});
    STELLO_CHECK_EQ(after_a1.legal_moves(Player::Black), uint64_t{1} << 4);

    // Double-pass (game over) position: 62 Black discs, 0 White discs -> 0 legal moves on both sides.
    const Board terminal_board(0xFFFF'FFFF'FFFF'FFFCULL, 0ULL);
    STELLO_CHECK_EQ(terminal_board.legal_moves(Player::Black), uint64_t{0});
    STELLO_CHECK_EQ(terminal_board.legal_moves(Player::White), uint64_t{0});

    // Wipeout position (f5 f6 d3 e3 f3 f4 f7 c5 -> b5).
    Board before_c5 = Board::initial();
    Player side = Player::Black;
    for (const char* mv : {"f5", "f6", "d3", "e3", "f3", "f4", "f7"}) {
        const auto sq = Square::parse(mv);
        STELLO_CHECK(sq.has_value());
        before_c5 = before_c5.play_unchecked(side, sq->index());
        side = opponent(side);
    }
    const auto c5 = Square::parse("c5");
    const auto b5 = Square::parse("b5");
    STELLO_CHECK(c5.has_value() && b5.has_value());
    const Board wipe_board = before_c5.play_unchecked(Player::White, c5->index());

    auto unwrap = [](search::AbortResult<search::ScoreMove> r) -> search::ScoreMove {
#if STELLO_ABORT_EXCEPTIONS
        return r;
#else
        STELLO_CHECK(r.is_ok());
        return r.value;
#endif
    };

    SearchOptions opts;
    opts.selective = false;

    for (const cpu::CpuTier tier : tiers) {
        STELLO_CHECK(cpu::set_forced_tier(tier));
        search::TranspositionTable table(12);
        search::ThreadState thread;

        auto make_ctx = [&](const Board& b) {
            return search::SearchContext::create(
                opts, nullptr, nullptr, table, table, search::system_clock, b.empty_count());
        };
        auto score_move_at_horizon = [&](const search::SearchContext& ctx, const Board& b, Player p, int32_t look, int32_t mv) -> int32_t {
            const Player opp = opponent(p);
            const uint64_t own = b.discs(p);
            const uint64_t other = b.discs(opp);
            const uint64_t f = endgame::bits::flips(own, other, static_cast<uint32_t>(mv));
            const Board child = b.play_flips(p, static_cast<uint32_t>(mv), f);
            if (look == 0 && std::popcount(b.legal_moves(p)) > 1) {
                if (f == other) {
                    return search::WIN_SCORE + 64;
                }
                return -eval::pattern_score(eval::EvalWeights::built_in(), child.discs(opp), child.discs(p));
            }
            search::Searcher s_chk(ctx, thread, search::no_stop());
            s_chk.hash_get_height = 0;
            s_chk.hash_put_height = 0;
            return -unwrap(s_chk.search(child, opp, (look == 0 ? 0 : look - 1), 2, mv, -32665, 32665)).score;
        };
        auto ref_full_window = [&](const search::SearchContext& ctx, const Board& b, Player p, int32_t look) -> int32_t {
            search::Searcher s_ref(ctx, thread, search::no_stop());
            s_ref.hash_get_height = 0;
            s_ref.hash_put_height = 0;
            return unwrap(s_ref.search(b, p, look, 1, -1, -32665, 32665)).score;
        };
        auto check_scout = [&](const search::SearchContext& ctx, const Board& b, Player p, int32_t look,
                               int32_t hash_get_h, int32_t hash_put_h, int32_t alpha, int32_t v, bool expect_descend) {
            search::Searcher s(ctx, thread, search::no_stop());
            s.hash_get_height = hash_get_h;
            s.hash_put_height = hash_put_h;
            const search::ScoreMove nws = unwrap(s.search(b, p, look, 1, -1, alpha, alpha + 1));
            const uint64_t legal = b.legal_moves(p);
            if (v > alpha) {
                STELLO_CHECK(nws.score > alpha && nws.score <= v);
                if (legal != 0ULL) {
                    STELLO_CHECK(nws.mv >= 0 && nws.mv < 64 && (legal & (uint64_t{1} << nws.mv)) != 0ULL);
                    STELLO_CHECK(score_move_at_horizon(ctx, b, p, look, nws.mv) >= nws.score);
                }
            } else {
                STELLO_CHECK(nws.score >= v && nws.score <= alpha);
            }
            if (expect_descend) {
                STELLO_CHECK(s.nodes > uint64_t{1});
                STELLO_CHECK(s.evaluations > uint64_t{0});
            }
            return std::pair<search::ScoreMove, search::Searcher*>{nws, nullptr};
        };

        const auto ctx_mid = make_ctx(mid_board);
        const auto ctx_a1 = make_ctx(after_a1);
        const auto ctx_term = make_ctx(terminal_board);
        const auto ctx_wipe = make_ctx(wipe_board);
        const auto ctx_bc5 = make_ctx(before_c5);

        const uint64_t mid_own = mid_board.discs(mid_player);
        const uint64_t mid_opp = mid_board.discs(opponent(mid_player));
        const int32_t mid_tag = static_cast<int32_t>(player_index(mid_player));
        const uint32_t mid_empties = mid_board.empty_count();

        for (const int32_t look : {0, 1, 2}) {
            // 1. Standard midgame: full-window reference computed with TT reads and writes disabled.
            const int32_t v_mid = ref_full_window(ctx_mid, mid_board, mid_player, look);

            // 1a. Cold empty table: scouts must actually descend and satisfy strict fail-soft bounds & move soundness.
            for (const int32_t alpha : {v_mid - 200, v_mid - 1, v_mid, v_mid + 1, v_mid + 200}) {
                table.clear();
                (void)check_scout(ctx_mid, mid_board, mid_player, look, 4, 4, alpha, v_mid, true);
            }

            // 1b. Compatible one-sided TT bounds that cannot cut: must descend rather than returning seeded value.
            table.clear();
            table.store_at_root(
                mid_own, mid_opp, mid_tag, look, search::Bound::Upper, v_mid + 20, h3_idx, mid_empties, 0, search::SEL_EXACT);
            (void)check_scout(ctx_mid, mid_board, mid_player, look, 4, 4, v_mid - 1, v_mid, true);

            table.clear();
            table.store_at_root(
                mid_own, mid_opp, mid_tag, look, search::Bound::Lower, v_mid - 20, h3_idx, mid_empties, 0, search::SEL_EXACT);
            (void)check_scout(ctx_mid, mid_board, mid_player, look, 4, 4, v_mid, v_mid, true);

            // 1c. Legal move hint whose exact score cannot cut (insufficient depth for look=1,2; insufficient sel for look=0).
            table.clear();
            if (look == 0) {
                table.store_at_root(
                    mid_own, mid_opp, mid_tag, 0, search::Bound::Exact, v_mid + 500, h3_idx, mid_empties, 0,
                    search::SEL_MIDGAME_MPC);
            } else {
                table.store_at_root(
                    mid_own, mid_opp, mid_tag, look - 1, search::Bound::Exact, v_mid + 500, h3_idx, mid_empties, 0,
                    search::SEL_EXACT);
            }
            (void)check_scout(ctx_mid, mid_board, mid_player, look, 4, 4, v_mid, v_mid, true);

            // 1d. Separate 1-node exact TT hit test.
            for (const int32_t alpha : {v_mid - 1, v_mid}) {
                table.clear();
                table.store_at_root(
                    mid_own, mid_opp, mid_tag, look, search::Bound::Exact, v_mid, c4_idx, mid_empties, 0, search::SEL_EXACT);
                search::Searcher s_hit(ctx_mid, thread, search::no_stop());
                s_hit.hash_get_height = 4;
                s_hit.hash_put_height = 4;
                const search::ScoreMove hit = unwrap(s_hit.search(mid_board, mid_player, look, 1, -1, alpha, alpha + 1));
                STELLO_CHECK_EQ(s_hit.nodes, uint64_t{1});
                STELLO_CHECK_EQ(s_hit.evaluations, uint64_t{0});
                STELLO_CHECK_EQ(hit.score, v_mid);
                STELLO_CHECK_EQ(hit.mv, c4_idx);
            }

            // 2. Pass position (White passes to Black e1 only).
            const int32_t v_pass = ref_full_window(ctx_a1, after_a1, Player::White, look);
            for (const int32_t alpha : {v_pass - 1, v_pass}) {
                table.clear();
                (void)check_scout(ctx_a1, after_a1, Player::White, look, 4, 4, alpha, v_pass, false);
            }

            // 3. Double-pass / game-over terminal score.
            const int32_t v_term = ref_full_window(ctx_term, terminal_board, Player::Black, look);
            STELLO_CHECK(v_term > 0);
            for (const int32_t alpha : {v_term - 1, v_term}) {
                table.clear();
                (void)check_scout(ctx_term, terminal_board, Player::Black, look, 4, 4, alpha, v_term, false);
            }

            // 4. Forced 1-move extension at look == 0 (after_a1, Black e1 only).
            const int32_t v_1mv = ref_full_window(ctx_a1, after_a1, Player::Black, look);
            for (const int32_t alpha : {v_1mv - 1, v_1mv}) {
                table.clear();
                (void)check_scout(ctx_a1, after_a1, Player::Black, look, 4, 4, alpha, v_1mv, false);
            }
        }

        // Concrete g01e48 look=0 ply=1 regression: c4=-43; seed Upper(-23, hint=h3) and scout [-44, -43].
        {
            const int32_t v0 = ref_full_window(ctx_mid, mid_board, mid_player, 0);
            STELLO_CHECK_EQ(v0, -43);
            table.clear();
            table.store_at_root(
                mid_own, mid_opp, mid_tag, 0, search::Bound::Upper, -23, h3_idx, mid_empties, 0, search::SEL_EXACT);
            search::Searcher s_reg(ctx_mid, thread, search::no_stop());
            s_reg.hash_get_height = 4;
            s_reg.hash_put_height = 4;
            const search::ScoreMove reg = unwrap(s_reg.search(mid_board, mid_player, 0, 1, -1, -44, -43));
            STELLO_CHECK(s_reg.nodes > uint64_t{1});
            STELLO_CHECK(s_reg.evaluations > uint64_t{0});
            STELLO_CHECK_EQ(reg.score, -43);
            const uint64_t legal = mid_board.legal_moves(mid_player);
            STELLO_CHECK(reg.mv >= 0 && reg.mv < 64 && (legal & (uint64_t{1} << reg.mv)) != 0ULL);
            STELLO_CHECK(score_move_at_horizon(ctx_mid, mid_board, mid_player, 0, reg.mv) >= -43);
        }

        // 5. Wipeout recognition in eval1_nws (look == 0) and propagation in eval2_nws / search_inc (look == 1, 2).
        table.clear();
        search::Searcher s_wipe(ctx_wipe, thread, search::no_stop());
        s_wipe.hash_get_height = 4;
        s_wipe.hash_put_height = 4;
        const search::ScoreMove w0 = unwrap(s_wipe.search(wipe_board, Player::Black, 0, 1, -1, search::WIN_SCORE, search::WIN_SCORE + 1));
        STELLO_CHECK_EQ(w0.score, search::WIN_SCORE + 64);
        STELLO_CHECK_EQ(w0.mv, static_cast<int32_t>(b5->index()));

        for (const int32_t look : {1, 2}) {
            const int32_t v_wb = ref_full_window(ctx_bc5, before_c5, Player::White, look);
            for (const int32_t alpha : {v_wb - 1, v_wb}) {
                table.clear();
                (void)check_scout(ctx_bc5, before_c5, Player::White, look, 4, 4, alpha, v_wb, false);
            }
        }
    }
}

STELLO_TEST(etc_cutoff_stores_parent_tt_entry_with_zero_cost) {
    const auto [board, player] = find_bench_pos("midgame.txt", "g01e48");
    const Player opp = opponent(player);
    const uint64_t own = board.discs(player);
    const uint64_t other = board.discs(opp);
    const uint32_t empties = board.empty_count();
    const int32_t tag = static_cast<int32_t>(player_index(player));
    const int32_t opp_tag = static_cast<int32_t>(player_index(opp));
    const int32_t mv = static_cast<int32_t>(std::countr_zero(board.legal_moves(player)));
    const Board child = board.play_unchecked(player, static_cast<uint32_t>(mv));
    const int32_t child_mv = static_cast<int32_t>(std::countr_zero(child.legal_moves(opp)));

    auto unwrap = [](search::AbortResult<search::ScoreMove> r) -> search::ScoreMove {
#if STELLO_ABORT_EXCEPTIONS
        return r;
#else
        STELLO_CHECK(r.is_ok());
        return r.value;
#endif
    };

    SearchOptions opts;
    opts.selective = false;
    search::TranspositionTable table(12);
    search::ThreadState thread;
    const auto ctx = search::SearchContext::create(opts, nullptr, nullptr, table, table, search::system_clock, empties);

    table.clear();
    table.store_at_root(
        child.discs(opp), child.discs(player), opp_tag, 3, search::Bound::Upper, -300, child_mv, empties, 0,
        search::SEL_EXACT);
    {
        search::Searcher s(ctx, thread, search::no_stop());
        s.hash_get_height = 4;
        s.hash_put_height = 4;
        const search::ScoreMove res = unwrap(s.search(board, player, 4, 1, -1, 100, 300));
        STELLO_CHECK_EQ(s.nodes, uint64_t{1});
        STELLO_CHECK_EQ(s.evaluations, uint64_t{0});
        STELLO_CHECK_EQ(res.score, 300);
        STELLO_CHECK_EQ(res.mv, mv);

        const auto parent = table.get_at_root(own, other, tag, empties);
        STELLO_CHECK(parent.has_value());
        STELLO_CHECK_EQ(static_cast<int32_t>(parent->depth), 4);
        STELLO_CHECK_EQ(static_cast<int32_t>(parent->lower), 300);
        STELLO_CHECK_EQ(static_cast<int32_t>(parent->upper), search::TT_SCORE_MAX);
        STELLO_CHECK_EQ(static_cast<int32_t>(parent->mv), mv);
        STELLO_CHECK_EQ(static_cast<int32_t>(parent->cost), 0);
    }

    table.clear();
    table.store_at_root(
        child.discs(opp), child.discs(player), opp_tag, 3, search::Bound::Upper, -300, child_mv, empties, 0,
        search::SEL_EXACT);
    {
        search::Searcher s(ctx, thread, search::no_stop());
        s.hash_get_height = 4;
        s.hash_put_height = 0;
        const search::ScoreMove res = unwrap(s.search(board, player, 4, 1, -1, 100, 300));
        STELLO_CHECK_EQ(s.nodes, uint64_t{1});
        STELLO_CHECK_EQ(res.score, 300);
        STELLO_CHECK_EQ(res.mv, mv);
        STELLO_CHECK(!table.get_at_root(own, other, tag, empties).has_value());
    }
}

STELLO_TEST(probcut_recursion_guard_limit_and_endgame_isolation) {
    uint8_t lvl = 0;
    {
        search::ProbCutGuard g1(lvl);
        STELLO_CHECK_EQ(lvl, uint8_t{1});
        {
            search::ProbCutGuard g2(lvl);
            STELLO_CHECK_EQ(lvl, uint8_t{2});
        }
        STELLO_CHECK_EQ(lvl, uint8_t{1});
    }
    STELLO_CHECK_EQ(lvl, uint8_t{0});

    const auto [board, player] = find_bench_pos("midgame.txt", "g01e48");
    const auto probcut = search::detail::make_probcut_errors(1.0);
    const auto end_probcut = search::detail::make_end_probcut_errors();
    SearchOptions opts;
    opts.selective = true;

    auto unwrap_sm = [](search::AbortResult<search::ScoreMove> r) -> search::ScoreMove {
#if STELLO_ABORT_EXCEPTIONS
        return r;
#else
        STELLO_CHECK(r.is_ok());
        return r.value;
#endif
    };

    auto run_with_level = [&](uint8_t start_level) -> uint64_t {
        search::TranspositionTable table(16);
        search::ThreadState thread;
        const auto ctx = search::SearchContext::create(
            opts, probcut.get(), end_probcut.get(), table, table, search::system_clock, board.empty_count());
        search::Searcher s(ctx, thread, search::no_stop());
        s.probcut_level = start_level;
        s.hash_get_height = 7;
        s.hash_put_height = 7;
        const auto res = unwrap_sm(s.search(board, player, 7, 0, -1, -32664, 32664));
        STELLO_CHECK_EQ(s.probcut_level, start_level);
        STELLO_CHECK(res.mv >= 0);
        return s.nodes;
    };

    const uint64_t n_rec2 = run_with_level(0);
    const uint64_t n_rec1 = run_with_level(1);
    const uint64_t n_off = run_with_level(2);
    STELLO_CHECK(n_rec2 < n_rec1);
    STELLO_CHECK(n_rec1 < n_off);

    // Outer endgame MPC entry (end_window / end_deep) is gated on probcut_level == 0 (non-recursive).
    // Inside try_end_probcut, probcut_level intentionally enters search_inc at 1 (< PROBCUT_MAX_LEVEL = 2)
    // and restores start_level on every exit; exact solve (end_mpc_stage == 0) ignores end_probcut_errors.
    {
        const auto handover = load_bench_file("midgame-handover.txt");
        const auto it = std::find_if(handover.begin(), handover.end(), [](const auto& p) {
            return p.board.empty_count() == 18U;
        });
        STELLO_CHECK(it != handover.end());
        auto run_end = [&](int32_t mpc_stage, uint8_t start_level) -> uint64_t {
            search::TranspositionTable table(14);
            search::ThreadState thread;
            const auto ctx = search::SearchContext::create(
                opts, probcut.get(), end_probcut.get(), table, table, search::system_clock, it->board.empty_count());
            search::Searcher s(ctx, thread, search::no_stop());
            s.end_mpc_stage = mpc_stage;
            s.probcut_level = start_level;
#if STELLO_ABORT_EXCEPTIONS
            (void)s.end_window(
                it->board.discs(it->player), it->board.discs(opponent(it->player)), -64, 64,
                static_cast<int32_t>(it->board.empty_count()), false);
#else
            STELLO_CHECK(s.end_window(
                             it->board.discs(it->player), it->board.discs(opponent(it->player)), -64, 64,
                             static_cast<int32_t>(it->board.empty_count()), false)
                             .is_ok());
#endif
            STELLO_CHECK_EQ(s.probcut_level, start_level);
            return s.nodes;
        };
        STELLO_CHECK(run_end(1, 0) <= run_end(1, 1));
        STELLO_CHECK_EQ(run_end(0, 0), run_end(0, 1));
    }

    // Pin the intentional inner verifier policy on g29e24 (exact +18) stage 2 window [18, 19]:
    // starting level 0 runs inner midgame ProbCut at level 1 and returns a correct fail-low 18;
    // starting level 1 suppresses inner midgame ProbCut (level 2) and returns no cutoff.
    {
        ForcedCpuTierGuard tier_guard(cpu::CpuTier::Portable);
        const auto [g29_board, g29_player] = find_bench_pos("midgame-exact.txt", "g29e24");
        search::SearchEngine eng(19);
        auto run_verifier = [&](uint8_t start_level) -> std::optional<int32_t> {
            eng.clear_hash();
            search::ThreadState thread;
            search::Searcher base = eng.searcher({}, search::no_stop(), 24U);
            const search::SearchContext ctx = search::SearchContext::create(
                eng.options(), base.probcut_errors, base.end_probcut_errors,
                eng.midgame_table(), eng.endgame_table(), &search::system_clock, 24U);
            search::Searcher s(ctx, thread, search::no_stop());
            s.end_mpc_stage = 2;
            s.probcut_level = start_level;
            s.hash_get_height = 64;
            s.hash_put_height = 64;
            const Player g29_opp = opponent(g29_player);
#if STELLO_ABORT_EXCEPTIONS
            const auto res = s.try_end_probcut(g29_board.discs(g29_player), g29_board.discs(g29_opp), 18, 19, 24);
#else
            const auto box = s.try_end_probcut(g29_board.discs(g29_player), g29_board.discs(g29_opp), 18, 19, 24);
            STELLO_CHECK(box.is_ok());
            const auto res = box.value;
#endif
            STELLO_CHECK_EQ(s.probcut_level, start_level);
            return res;
        };

        const auto mixed_cut = run_verifier(0);
        const auto isolated_cut = run_verifier(1);
        STELLO_CHECK(mixed_cut.has_value());
        STELLO_CHECK_EQ(*mixed_cut, 18);
        STELLO_CHECK(!isolated_cut.has_value());
    }

    // 8-thread recursive ProbCut propagation safety.
    {
        search::SearchEngine engine(16);
        for (const char* id : {"g01e48", "g02e48"}) {
            const auto [b, p] = find_bench_pos("midgame.txt", id);
            engine.clear_hash();
            const SearchResult res = engine.search_simple(
                b, p, *SearchLimits::fixed_depth(10).with_threads(8));
            STELLO_CHECK(res.mv.square.has_value());
            STELLO_CHECK((b.legal_moves(p) & res.mv.square->bit()) != 0ULL);
            STELLO_CHECK(res.kind == ScoreKind::Heuristic);
            STELLO_CHECK_EQ(res.depth, 10);
            STELLO_CHECK(res.nodes > 0ULL);
        }
    }
}

STELLO_TEST(tpg_dynamic_time_and_verified_early_exit_tests) {
    // 1. TpgMoveState::extend invariants: ceiling scaling, soft_ms recalculation, and max_hard_ms clamp.
    {
        search::SearchEngine engine(14);
        search::ThreadState thread;
        const search::SearchContext ctx = search::SearchContext::create(
            engine.options(), nullptr, nullptr, engine.midgame_table(), engine.endgame_table(),
            &manual_clock, 40U);
        search::Searcher s(ctx, thread, search::no_stop());
        time::TimeBudget budget{400, 600};
        s.hard_limit_ms = budget.hard_ms;

        search::Searcher::TpgMoveState tm{false, 0, 900, &budget, &s, std::nullopt};
        tm.extend(13, 10);
        STELLO_CHECK_EQ(budget.hard_ms, int64_t{780});
        STELLO_CHECK_EQ(budget.soft_ms, int64_t{520});
        STELLO_CHECK_EQ(s.hard_limit_ms, int64_t{780});

        tm.extend(14, 10);
        STELLO_CHECK_EQ(budget.hard_ms, int64_t{900});
        STELLO_CHECK_EQ(budget.soft_ms, int64_t{600});
        STELLO_CHECK_EQ(s.hard_limit_ms, int64_t{900});

        tm.extend(14, 10);
        STELLO_CHECK_EQ(budget.hard_ms, int64_t{900});

        budget = {300, 600};
        s.hard_limit_ms = 600;
        search::Searcher::TpgMoveState tm_pct{false, 0, 900, &budget, &s, 50};
        tm_pct.extend(13, 10);
        STELLO_CHECK_EQ(budget.hard_ms, int64_t{780});
        STELLO_CHECK_EQ(budget.soft_ms, int64_t{390});
        STELLO_CHECK_EQ(s.hard_limit_ms, int64_t{780});
    }

    // 2. Shipped 79d5f0f TimePerGame score-drop extensions vs TimePerMove invariance.
    {
        // 2a. Completed-iteration drop currently applies at shallow depths too (g21e28: G6 stays best while score
        //     drops from -300 at depth 1 to -681 at depth 2; base soft/hard 644 / 966 ms at
        //     5,000 ms/game, extended to 833 / 1,250 ms). At 60,000 ms/game the base is already above a quarter of the clock,
        //     where moves are no longer extended.
        const auto [g21_b, g21_p] = find_bench_pos("midgame-exact.txt", "g21e28");
        const auto g21_budget = time::for_midgame(SearchLimits::time_per_game_ms(5'000), 28);
        STELLO_CHECK(g21_budget == (time::TimeBudget{644, 966}));
        {
            g_manual_ms.store(0, std::memory_order_relaxed);
            search::SearchEngine eng(16);
            eng.set_clock(&manual_clock);
            int32_t d1_score = 0;
            int32_t d2_score = 0;
            eng.set_iteration_done([&](int32_t depth, int32_t score) {
                if (depth == 1) {
                    d1_score = score;
                } else if (depth == 2) {
                    d2_score = score;
                    g_manual_ms.store(700, std::memory_order_relaxed);
                } else if (depth >= 3) {
                    g_manual_ms.store(10'000, std::memory_order_relaxed);
                }
            });
            const auto out = eng.search(g21_b, g21_p, SearchLimits::time_per_game_ms(5'000));
            STELLO_CHECK(out.ok);
            STELLO_CHECK_EQ(d1_score, -300);
            STELLO_CHECK_EQ(d2_score, -681);
            STELLO_CHECK_EQ(out.result.depth, 3);
        }
        {
            g_manual_ms.store(0, std::memory_order_relaxed);
            search::SearchEngine eng(16);
            eng.set_clock(&manual_clock);
            eng.set_iteration_done([&](int32_t depth, int32_t) {
                if (depth >= 2) {
                    g_manual_ms.store(700, std::memory_order_relaxed);
                }
            });
            const auto out = eng.search(g21_b, g21_p, SearchLimits::time_per_move_ms(g21_budget.hard_ms));
            STELLO_CHECK(out.ok);
            STELLO_CHECK_EQ(out.result.depth, 2);
        }

        // 2b. Depth-8 score drop (g01e48, C4 stays best from depth 7 score 231 to depth 8 score -12; base 1,668 / 2,503 ms)
        //     currently triggers both the move-0 extension (2,503 -> 3,504 ms, soft 2,336 ms) and iteration-end
        //     extension (3,504 -> 3,754 ms, soft 2,502 ms), so clock 2,400 ms at depth-8 completion admits depth 9.
        const auto [g01_b, g01_p] = find_bench_pos("midgame.txt", "g01e48");
        const auto g01_budget = time::for_midgame(SearchLimits::time_per_game_ms(60'000), 48);
        STELLO_CHECK(g01_budget == (time::TimeBudget{1668, 2503}));
        {
            g_manual_ms.store(0, std::memory_order_relaxed);
            search::SearchEngine eng(16);
            eng.set_clock(&manual_clock);
            int32_t d7_score = 0;
            int32_t d8_score = 0;
            eng.set_iteration_done([&](int32_t depth, int32_t score) {
                if (depth == 7) {
                    d7_score = score;
                } else if (depth == 8) {
                    d8_score = score;
                    g_manual_ms.store(2400, std::memory_order_relaxed);
                } else if (depth >= 9) {
                    g_manual_ms.store(10'000, std::memory_order_relaxed);
                }
            });
            const auto out = eng.search(g01_b, g01_p, SearchLimits::time_per_game_ms(60'000));
            STELLO_CHECK(out.ok);
            STELLO_CHECK_EQ(d7_score, 231);
            STELLO_CHECK_EQ(d8_score, -12);
            STELLO_CHECK_EQ(out.result.depth, 9);
        }
        {
            g_manual_ms.store(0, std::memory_order_relaxed);
            search::SearchEngine eng(16);
            eng.set_clock(&manual_clock);
            eng.set_iteration_done([&](int32_t depth, int32_t) {
                if (depth >= 8) {
                    g_manual_ms.store(2400, std::memory_order_relaxed);
                }
            });
            const auto out = eng.search(g01_b, g01_p, SearchLimits::time_per_move_ms(g01_budget.hard_ms));
            STELLO_CHECK(out.ok);
            STELLO_CHECK_EQ(out.result.depth, 8);
        }
    }

    // 3. Heuristic early-exit fixtures:
    //    - Accept (g23e28): F2 scores 1,475 at depth 12, verifier checks alternatives and finds none clearing 1,175,
    //      exiting before depth 13 starts; TimePerMove under the same budget continues to depth 13.
    //    - Reject (g59e28): C7 is stable across 3+ iterations, verifier checks alternatives before depth 13, fails
    //      dominance, and depth 13 starts.
    {
        const auto [dom_b, dom_p] = find_bench_pos("midgame-exact.txt", "g23e28");
        const auto dom_budget = time::for_midgame(SearchLimits::time_per_game_ms(60'000), 28);
        const uint64_t trigger_ms = static_cast<uint64_t>(dom_budget.soft_ms * 9 / 10);
        const auto f2 = Square::parse("F2");
        STELLO_CHECK(f2.has_value());

        auto count_streak_through_12 = [&](const std::array<std::optional<Square>, 16>& best_by_depth) {
            int32_t streak = 1;
            for (int32_t d = 2; d <= 12; ++d) {
                if (best_by_depth[d].has_value() && best_by_depth[d] == best_by_depth[d - 1]) {
                    ++streak;
                } else {
                    streak = 1;
                }
            }
            return streak;
        };

        // Positive case: TimePerGame on g23e28 checks alternatives at depth 12 and exits before depth 13.
        {
            g_manual_ms.store(0, std::memory_order_relaxed);
            search::SearchEngine eng(16);
            eng.set_clock(&manual_clock);
            std::array<std::optional<Square>, 16> best_by_depth{};
            int32_t d12_score = 0;
            uint64_t d12_nodes = 0;
            int32_t max_reported_depth = 0;
            eng.set_iteration_done([&](int32_t depth, int32_t score) {
                if (depth == 12) {
                    d12_score = score;
                    g_manual_ms.store(trigger_ms, std::memory_order_relaxed);
                } else if (depth >= 13) {
                    g_manual_ms.store(static_cast<uint64_t>(dom_budget.hard_ms * 2), std::memory_order_relaxed);
                }
            });
            const auto out = eng.search(
                dom_b, dom_p, SearchLimits::time_per_game_ms(60'000),
                [&](const SearchInfo& info) {
                    max_reported_depth = (std::max)(max_reported_depth, info.depth);
                    if (info.depth >= 1 && info.depth <= 12 && info.best_move.has_value()) {
                        best_by_depth[info.depth] = info.best_move;
                    }
                    if (info.depth == 12) {
                        d12_nodes = info.nodes;
                    }
                });
            STELLO_CHECK(out.ok);
            STELLO_CHECK(count_streak_through_12(best_by_depth) >= 3);
            STELLO_CHECK_EQ(d12_score, 1475);
            STELLO_CHECK_EQ(out.result.depth, 12);
            STELLO_CHECK_EQ(max_reported_depth, 12);
            STELLO_CHECK(out.result.mv.square == f2);
            STELLO_CHECK(out.result.nodes > d12_nodes);
        }

        // Control: TimePerMove on g23e28 with the exact same soft/hard budget does NOT early-exit at depth 12.
        {
            g_manual_ms.store(0, std::memory_order_relaxed);
            search::SearchEngine eng(16);
            eng.set_clock(&manual_clock);
            int32_t max_reported_depth = 0;
            eng.set_iteration_done([&](int32_t depth, int32_t) {
                if (depth == 12) {
                    g_manual_ms.store(trigger_ms, std::memory_order_relaxed);
                } else if (depth >= 13) {
                    g_manual_ms.store(static_cast<uint64_t>(dom_budget.hard_ms * 2), std::memory_order_relaxed);
                }
            });
            const auto out = eng.search(
                dom_b, dom_p, SearchLimits::time_per_move_ms(dom_budget.hard_ms),
                [&](const SearchInfo& info) { max_reported_depth = (std::max)(max_reported_depth, info.depth); });
            STELLO_CHECK(out.ok);
            STELLO_CHECK_EQ(out.result.depth, 13);
            STELLO_CHECK_EQ(max_reported_depth, 13);
        }

        // Negative case: g59e28 has C7 stable through depth 12, runs the verifier (extra nodes before first d13 report),
        // rejects early exit, and continues to depth 13.
        {
            const auto [tie_b, tie_p] = find_bench_pos("midgame-exact.txt", "g59e28");
            const auto c7 = Square::parse("C7");
            STELLO_CHECK(c7.has_value());
            auto run_g59 = [&](const SearchLimits& lim) {
                g_manual_ms.store(0, std::memory_order_relaxed);
                search::SearchEngine eng(16);
                eng.set_clock(&manual_clock);
                std::array<std::optional<Square>, 16> best_by_depth{};
                uint64_t d12_nodes = 0;
                std::optional<uint64_t> first_d13_nodes;
                int32_t max_reported_depth = 0;
                eng.set_iteration_done([&](int32_t depth, int32_t) {
                    if (depth == 12) {
                        g_manual_ms.store(trigger_ms, std::memory_order_relaxed);
                    } else if (depth >= 13) {
                        g_manual_ms.store(static_cast<uint64_t>(dom_budget.hard_ms * 2), std::memory_order_relaxed);
                    }
                });
                const auto out = eng.search(
                    tie_b, tie_p, lim,
                    [&](const SearchInfo& info) {
                        max_reported_depth = (std::max)(max_reported_depth, info.depth);
                        if (info.depth >= 1 && info.depth <= 12 && info.best_move.has_value()) {
                            best_by_depth[info.depth] = info.best_move;
                        }
                        if (info.depth == 12) {
                            d12_nodes = info.nodes;
                        } else if (info.depth == 13 && !first_d13_nodes.has_value()) {
                            first_d13_nodes = info.nodes;
                        }
                    });
                STELLO_CHECK(out.ok);
                STELLO_CHECK_EQ(out.result.depth, 13);
                STELLO_CHECK_EQ(max_reported_depth, 13);
                STELLO_CHECK(first_d13_nodes.has_value());
                STELLO_CHECK(count_streak_through_12(best_by_depth) >= 3);
                STELLO_CHECK(best_by_depth[12] == c7);
                return *first_d13_nodes - d12_nodes;
            };

            const uint64_t tpg_transition_nodes = run_g59(SearchLimits::time_per_game_ms(60'000));
            const uint64_t tpm_transition_nodes = run_g59(SearchLimits::time_per_move_ms(dom_budget.hard_ms));
            STELLO_CHECK(tpg_transition_nodes > tpm_transition_nodes);
        }
    }
}

STELLO_TEST(root_move_bounds_and_exact_short_circuit) {
    // 1. RootMoveBounds::update unit checks.
    {
        search::RootMoveBounds b{};
        STELLO_CHECK_EQ(b.lo, -64);
        STELLO_CHECK_EQ(b.hi, 64);
        STELLO_CHECK(!b.has_witness);

        // Fail low at [-1, 1] lowers hi without setting a witness.
        b.update(-1, 1, -2);
        STELLO_CHECK_EQ(b.lo, -64);
        STELLO_CHECK_EQ(b.hi, -2);
        STELLO_CHECK(!b.has_witness);

        // Fail high at [-1, 1] raises lo and marks has_witness.
        search::RootMoveBounds w{};
        w.update(-1, 1, 6);
        STELLO_CHECK_EQ(w.lo, 6);
        STELLO_CHECK_EQ(w.hi, 64);
        STELLO_CHECK(w.has_witness);

        // Exact hit inside (-64, 64) closes the bracket with witness.
        w.update(5, 64, 10);
        STELLO_CHECK_EQ(w.lo, 10);
        STELLO_CHECK_EQ(w.hi, 10);
        STELLO_CHECK(w.has_witness);
    }

    // 2. Parity against exact minimax on small <= 6-empty positions (including -2 loss, +2 win, draw).
    {
        const auto all = load_bench_file("endgame-random-low.txt");
        search::SearchEngine exact_eng(12);
        SearchOptions non_sel_opts;
        non_sel_opts.selective = false;
        search::SearchEngine non_sel_eng(12, non_sel_opts);

        size_t checked = 0;
        bool saw_neg2 = false;
        bool saw_pos2 = false;
        for (const auto& pos : all) {
            if (pos.board.empty_count() > 6 || pos.board.legal_moves(pos.player) == 0) {
                continue;
            }
            const int32_t truth = exact_minimax(pos.board, pos.player, false);
            const auto res_sel = exact_eng.search_simple(pos.board, pos.player, SearchLimits::solve());
            const auto res_ns = non_sel_eng.search_simple(pos.board, pos.player, SearchLimits::solve());
            STELLO_CHECK(res_sel.kind == ScoreKind::Exact);
            STELLO_CHECK(res_ns.kind == ScoreKind::Exact);
            STELLO_CHECK_EQ(res_sel.score, truth);
            STELLO_CHECK_EQ(res_ns.score, truth);
            if (truth == -2) {
                saw_neg2 = true;
            } else if (truth == 2) {
                saw_pos2 = true;
            }
            if (++checked >= 150 && saw_neg2 && saw_pos2) {
                break;
            }
        }
        STELLO_CHECK(checked >= 50);
        STELLO_CHECK(saw_neg2);
        STELLO_CHECK(saw_pos2);
    }

    // 3. Synthetic +64 wipeout root and restricted only_moves exactness.
    {
        // One empty at h8 flips b8..g8 so Black has all 64 discs (+64 wipeout).
        const auto wipe = Board::parse(
            "XXXXXXXX"
            "XXXXXXXX"
            "XXXXXXXX"
            "XXXXXXXX"
            "XXXXXXXX"
            "XXXXXXXX"
            "XXXXXXXX"
            "XOOOOOO-");
        STELLO_CHECK(wipe.has_value());
        search::SearchEngine eng(12);
        const auto out = eng.search_simple(*wipe, Player::Black, SearchLimits::solve());
        STELLO_CHECK(out.kind == ScoreKind::Exact);
        STELLO_CHECK_EQ(out.score, 64);
        STELLO_CHECK_EQ(exact_minimax(*wipe, Player::Black, false), 64);

        // Two-move root with only_moves restricted to a single move returns its exact minimax score.
        const auto all = load_bench_file("endgame-random-low.txt");
        bool checked_only = false;
        for (const auto& pos : all) {
            const uint64_t leg = pos.board.legal_moves(pos.player);
            if (pos.board.empty_count() <= 6 && std::popcount(leg) >= 2) {
                const uint64_t second_bit = leg & (leg - 1);
                const uint64_t one_mv = leg ^ second_bit;
                const Square sq(static_cast<uint8_t>(std::countr_zero(one_mv)));
                const int32_t mv_truth = -exact_minimax(pos.board.play_unchecked(pos.player, sq.index()), opponent(pos.player), false);
                const auto res = eng.search(pos.board, pos.player, SearchLimits::solve(), {}, search::no_stop(), one_mv);
                STELLO_CHECK(res.ok);
                STELLO_CHECK(res.result.kind == ScoreKind::Exact);
                STELLO_CHECK_EQ(res.result.score, mv_truth);
                STELLO_CHECK(res.result.mv.square == sq);
                checked_only = true;
                break;
            }
        }
        STELLO_CHECK(checked_only);
    }
}

STELLO_TEST(edax_fast_local_ordering_cross_tier_parity) {
    const auto all = load_bench_file("endgame-random-pass.txt");
    const cpu::CpuTier saved_tier = cpu::active_tier();
    struct RestoreTier {
        cpu::CpuTier tier;
        ~RestoreTier() { (void)cpu::set_forced_tier(tier); }
    } restore_tier{saved_tier};

    std::vector<cpu::CpuTier> tiers = {cpu::CpuTier::Portable};
    if (cpu::has_avx2_bmi2()) {
        tiers.push_back(cpu::CpuTier::V3);
    }
    if (cpu::has_avx512_v4()) {
        tiers.push_back(cpu::CpuTier::V4);
    }

    size_t checked = 0;
    for (const auto& pos : all) {
        const uint32_t e = pos.board.empty_count();
        if (e < 7U || e > 13U || pos.board.legal_moves(pos.player) == 0) {
            continue;
        }
        std::optional<int32_t> ref_score;
        for (const cpu::CpuTier tier : tiers) {
            STELLO_CHECK(cpu::set_forced_tier(tier));
            search::SearchEngine eng(12);
            const auto res = eng.search_simple(pos.board, pos.player, SearchLimits::solve());
            STELLO_CHECK(res.kind == ScoreKind::Exact);
            if (!ref_score.has_value()) {
                ref_score = res.score;
                if (e <= 10U) {
                    STELLO_CHECK_EQ(res.score, exact_minimax(pos.board, pos.player, false));
                }
            } else {
                STELLO_CHECK_EQ(res.score, *ref_score);
            }
            if (pos.score.has_value()) {
                STELLO_CHECK_EQ(res.score, *pos.score);
            }
        }
        if (++checked >= 30) {
            break;
        }
    }
    STELLO_CHECK_EQ(checked, size_t{30});
}

STELLO_TEST(solve_selective_presearch_and_aspiration_safety) {
    // 1. MoveNow during Solve selective pre-search or aspiration must never certify ScoreKind::Exact.
    const auto [ffo40_b, ffo40_p] = find_bench_pos("ffo-40-59.txt", "40");
    const auto [ffo41_b, ffo41_p] = find_bench_pos("ffo-40-59.txt", "41");
    {
        search::SearchEngine eng(14);
        search::SearchSignals sig;
        bool aborted_during_sel = false;
        const auto out = eng.search(
            ffo40_b, ffo40_p, SearchLimits::solve(),
            [&](const SearchInfo& info) {
                if (info.depth == 20 && info.kind == ScoreKind::Heuristic) {
                    aborted_during_sel = true;
                    sig.move_now();
                }
            },
            sig);
        STELLO_CHECK(out.ok);
        STELLO_CHECK(aborted_during_sel);
        STELLO_CHECK(out.result.kind != ScoreKind::Exact);
    }
    {
        search::SearchEngine eng(14);
        search::SearchSignals sig;
        const auto out = eng.search(
            ffo41_b, ffo41_p, SearchLimits::solve(),
            [&](const SearchInfo& info) {
                if (info.nodes >= 1'500'000ULL) {
                    sig.move_now();
                }
            },
            sig);
        STELLO_CHECK(out.ok);
        STELLO_CHECK(out.result.kind != ScoreKind::Exact);
    }

    // 2. Non-selective Solve fallback and selective Solve both prove exact draw and win scores, including only_moves.
    {
        SearchOptions ns_opts;
        ns_opts.selective = false;
        search::SearchEngine ns_eng(14, ns_opts);
        search::SearchEngine sel_eng(14);

        const auto ns40 = ns_eng.search_simple(ffo40_b, ffo40_p, SearchLimits::solve());
        const auto sel40 = sel_eng.search_simple(ffo40_b, ffo40_p, SearchLimits::solve());
        STELLO_CHECK(ns40.kind == ScoreKind::Exact);
        STELLO_CHECK(sel40.kind == ScoreKind::Exact);
        STELLO_CHECK_EQ(ns40.score, 38);
        STELLO_CHECK_EQ(sel40.score, 38);
        STELLO_CHECK(sel40.mv.square == *Square::parse("a2"));

        const auto ns41 = ns_eng.search_simple(ffo41_b, ffo41_p, SearchLimits::solve());
        const auto sel41 = sel_eng.search_simple(ffo41_b, ffo41_p, SearchLimits::solve());
        STELLO_CHECK(ns41.kind == ScoreKind::Exact);
        STELLO_CHECK(sel41.kind == ScoreKind::Exact);
        STELLO_CHECK_EQ(ns41.score, 0);
        STELLO_CHECK_EQ(sel41.score, 0);
        STELLO_CHECK(sel41.mv.square == *Square::parse("h4"));

        const uint64_t only_a2 = uint64_t{1} << Square::parse("a2")->index();
        const auto only40 = sel_eng.search(ffo40_b, ffo40_p, SearchLimits::solve(), {}, search::no_stop(), only_a2);
        STELLO_CHECK(only40.ok);
        STELLO_CHECK(only40.result.kind == ScoreKind::Exact);
        STELLO_CHECK_EQ(only40.result.score, 38);
    }

    // 3. Losing positions with strict negative stability bound (root_stab_hi <= -1) must match exact minimax.
    {
        const auto all = load_bench_file("endgame-random-low.txt");
        search::SearchEngine eng(12);
        size_t tested = 0;
        for (const auto& pos : all) {
            const uint64_t own = pos.board.discs(pos.player);
            const uint64_t opp = pos.board.discs(opponent(pos.player));
            const uint64_t leg = pos.board.legal_moves(pos.player);
            if (pos.board.empty_count() <= 10U && std::popcount(leg) >= 2
                && std::popcount(endgame::stable::of(opp, own)) >= 33)
            {
                const int32_t truth = exact_minimax(pos.board, pos.player, false);
                const auto res = eng.search_simple(pos.board, pos.player, SearchLimits::solve());
                STELLO_CHECK(res.kind == ScoreKind::Exact);
                STELLO_CHECK_EQ(res.score, truth);
                if (++tested >= 10) {
                    break;
                }
            }
        }
        STELLO_CHECK(tested >= 1);
    }
}

STELLO_TEST(incremental_endgame_ordering_cross_tier_parity) {
    const auto all = load_bench_file("endgame-random-pass.txt");
    const cpu::CpuTier saved_tier = cpu::active_tier();
    struct RestoreTier {
        cpu::CpuTier tier;
        ~RestoreTier() { (void)cpu::set_forced_tier(tier); }
    } restore_tier{saved_tier};

    std::vector<cpu::CpuTier> tiers = {cpu::CpuTier::Portable};
    if (cpu::has_avx2_bmi2()) {
        tiers.push_back(cpu::CpuTier::V3);
    }
    if (cpu::has_avx512_v4()) {
        tiers.push_back(cpu::CpuTier::V4);
    }

    size_t checked = 0;
    for (const auto& pos : all) {
        const uint32_t e = pos.board.empty_count();
        if (e < 14U || e > 19U || pos.board.legal_moves(pos.player) == 0) {
            continue;
        }
        std::optional<int32_t> ref_score;
        for (const cpu::CpuTier tier : tiers) {
            STELLO_CHECK(cpu::set_forced_tier(tier));
            search::SearchEngine eng(12);
            const auto res = eng.search_simple(pos.board, pos.player, SearchLimits::solve());
            STELLO_CHECK(res.kind == ScoreKind::Exact);
            if (!ref_score.has_value()) {
                ref_score = res.score;
            } else {
                STELLO_CHECK_EQ(res.score, *ref_score);
            }
            if (pos.score.has_value()) {
                STELLO_CHECK_EQ(res.score, *pos.score);
            }
        }
        if (++checked >= 15) {
            break;
        }
    }
    STELLO_CHECK(checked >= 10);
}

STELLO_TEST(leaf_solver_close_score_cross_tier_parity) {
    const auto all = load_bench_file("endgame-random-low.txt");
    const cpu::CpuTier saved_tier = cpu::active_tier();
    struct RestoreTier {
        cpu::CpuTier tier;
        ~RestoreTier() { (void)cpu::set_forced_tier(tier); }
    } restore_tier{saved_tier};

    std::vector<cpu::CpuTier> tiers = {cpu::CpuTier::Portable};
    if (cpu::has_avx2_bmi2()) {
        tiers.push_back(cpu::CpuTier::V3);
    }
    if (cpu::has_avx512_v4()) {
        tiers.push_back(cpu::CpuTier::V4);
    }

    size_t checked_close = 0;
    size_t checked_pass = 0;
    auto verify_pos = [&](const Board& b, Player pl, int32_t truth) {
        for (const cpu::CpuTier tier : tiers) {
            STELLO_CHECK(cpu::set_forced_tier(tier));
            search::SearchEngine eng(12);
            const auto res = eng.search_simple(b, pl, SearchLimits::solve());
            STELLO_CHECK(res.kind == ScoreKind::Exact);
            STELLO_CHECK_EQ(res.score, truth);
        }
    };
    for (const auto& pos : all) {
        const uint32_t e = pos.board.empty_count();
        if (e == 0 || e > 6U) {
            continue;
        }
        uint64_t leg = pos.board.legal_moves(pos.player);
        if (leg == 0) {
            continue;
        }
        bool has_child_pass = false;
        while (leg != 0) {
            const uint32_t sq = static_cast<uint32_t>(std::countr_zero(leg));
            leg &= (leg - 1ULL);
            if (const auto child = pos.board.play(pos.player, Square(static_cast<uint8_t>(sq)))) {
                if (child->legal_moves(opponent(pos.player)) == 0) {
                    has_child_pass = true;
                    break;
                }
            }
        }
        const int32_t truth = exact_minimax(pos.board, pos.player, false);
        const bool is_close = (truth >= -2 && truth <= 2);
        if ((!is_close || checked_close >= 20) && (!has_child_pass || checked_pass >= 10)) {
            continue;
        }
        verify_pos(pos.board, pos.player, truth);
        if (is_close && checked_close < 20) {
            ++checked_close;
        }
        if (has_child_pass && checked_pass < 10) {
            ++checked_pass;
        }
        if (checked_close >= 20 && checked_pass >= 10) {
            break;
        }
    }
    STELLO_CHECK(checked_close >= 10);
    STELLO_CHECK(checked_pass >= 3);
}

STELLO_TEST(phase7_p3_item6_root_scout_witness_preserved_on_wide_abort_1t) {
    struct NodeBudgetStop final : search::StopSignal {
        const search::Searcher* searcher{nullptr};
        uint64_t limit{0};
        bool cancel{false};

        NodeBudgetStop(const search::Searcher* s, uint64_t l, bool c) noexcept
            : searcher(s), limit(l), cancel(c) {}

        bool is_cancelled() const noexcept override {
            return cancel && searcher != nullptr && searcher->nodes >= limit;
        }
        bool is_move_now() const noexcept override {
            return !cancel && searcher != nullptr && searcher->nodes >= limit;
        }
    };

    auto run_solve_root_ok = [](search::Searcher& s, const Board& board, Player pl, int32_t a, int32_t b,
                                ScoreKind k, std::span<int32_t> rm, search::Best& best) -> search::ScoreMove {
#if STELLO_ABORT_EXCEPTIONS
        return s.solve_root(board, pl, a, b, k, rm, best);
#else
        const auto r = s.solve_root(board, pl, a, b, k, rm, best);
        STELLO_CHECK(r.is_ok());
        return r.value;
#endif
    };
    auto run_solve_child_ok = [](search::Searcher& s, uint64_t own, uint64_t opp,
                                 int32_t a, int32_t b, int32_t e) -> int32_t {
#if STELLO_ABORT_EXCEPTIONS
        return s.solve_child(own, opp, a, b, e);
#else
        const auto r = s.solve_child(own, opp, a, b, e);
        STELLO_CHECK(r.is_ok());
        return r.value;
#endif
    };

    const auto midgame = load_bench_file("midgame.txt");
    STELLO_CHECK(!midgame.empty());

    // 1. Midgame search_root: find two moves (weak, strong) at look = 6 where strong beats weak on scout and enters wide re-search.
    {
        const Board b = midgame[0].board;
        const Player p = midgame[0].player;
        const uint64_t leg = b.legal_moves(p);
        std::vector<std::pair<int32_t, int32_t>> mv_scores;
        search::SearchEngine probe(16);
        for (uint64_t m = leg; m != 0; m &= (m - 1ULL)) {
            const int32_t sq = static_cast<int32_t>(std::countr_zero(m));
            probe.clear_hash();
            const auto out = probe.search(
                b, p, SearchLimits::fixed_depth(7), {}, search::no_stop(), uint64_t{1} << sq);
            STELLO_CHECK(out.ok);
            mv_scores.push_back({out.result.score, sq});
        }
        std::sort(mv_scores.begin(), mv_scores.end());
        STELLO_CHECK(mv_scores.size() >= 2);
        const int32_t weak_mv = mv_scores.front().second;
        const int32_t strong_mv = mv_scores.back().second;
        STELLO_CHECK(mv_scores.back().first > mv_scores.front().first + 200);

        // Measure exact node counts of move 0 and move 1 scout vs move 1 full wide search.
        auto run_root_ok = [](search::Searcher& s, const Board& board, Player pl, int32_t look,
                              std::span<int32_t> rm, search::Best& best) {
#if STELLO_ABORT_EXCEPTIONS
            s.search_root(board, pl, look, rm, best);
#else
            STELLO_CHECK(s.search_root(board, pl, look, rm, best).is_ok());
#endif
        };
        auto run_search_ok = [](search::Searcher& s, const Board& board, Player pl, int32_t look,
                                int32_t ply, int32_t prev, int32_t a, int32_t b) -> search::ScoreMove {
#if STELLO_ABORT_EXCEPTIONS
            return s.search(board, pl, look, ply, prev, a, b);
#else
            const auto r = s.search(board, pl, look, ply, prev, a, b);
            STELLO_CHECK(r.is_ok());
            return r.value;
#endif
        };

        uint64_t nodes_after_mv0 = 0;
        uint64_t nodes_after_scout = 0;
        uint64_t nodes_total = 0;
        {
            search::SearchEngine eng(16);
            std::array<int32_t, 2> rm = {weak_mv, strong_mv};
            search::Best best{weak_mv, 0, ScoreKind::None, 0};
            auto s = eng.searcher([&](const SearchInfo& info) {
                if (info.current_move.index() == static_cast<uint8_t>(weak_mv)) {
                    nodes_after_mv0 = info.nodes;
                }
            }, search::no_stop(), b.empty_count());
            s.hash_get_height = 5;
            s.hash_put_height = 6;
            run_root_ok(s, b, p, 6, rm, best);
            STELLO_CHECK_EQ(best.mv, strong_mv);
            nodes_total = s.nodes;
        }
        {
            search::SearchEngine eng(16);
            std::array<int32_t, 1> rm0 = {weak_mv};
            search::Best best0{weak_mv, 0, ScoreKind::None, 0};
            auto s = eng.searcher({}, search::no_stop(), b.empty_count());
            s.hash_get_height = 5;
            s.hash_put_height = 6;
            run_root_ok(s, b, p, 6, rm0, best0);
            const int32_t alpha0 = best0.score;
            const uint64_t f = bits::flips(b.discs(p), b.discs(opponent(p)), static_cast<uint32_t>(strong_mv));
            const Board child = b.play_flips(p, static_cast<uint32_t>(strong_mv), f);
            const auto sc = run_search_ok(s, child, opponent(p), 5, 1, strong_mv, -alpha0 - 1, -alpha0);
            STELLO_CHECK(-sc.score > alpha0);
            nodes_after_scout = s.nodes;
        }
        STELLO_CHECK(nodes_after_scout > nodes_after_mv0);
        STELLO_CHECK(nodes_total > nodes_after_scout + 2048);
        const uint64_t mid_wide_limit = nodes_after_scout + (nodes_total - nodes_after_scout) / 2;

        // 1a. Abort::Stop inside confirming wide re-search preserves strong_mv as Heuristic witness.
        {
            search::SearchEngine eng(16);
            std::array<int32_t, 2> rm = {weak_mv, strong_mv};
            search::Best best{weak_mv, 0, ScoreKind::None, 0};
            NodeBudgetStop stop{nullptr, mid_wide_limit, false};
            auto s = eng.searcher({}, stop, b.empty_count());
            stop.searcher = &s;
            s.hash_get_height = 5;
            s.hash_put_height = 6;
            bool got_stop = false;
#if STELLO_ABORT_EXCEPTIONS
            try {
                s.search_root(b, p, 6, rm, best);
            } catch (search::Abort a) {
                got_stop = (a == search::Abort::Stop);
            }
#else
            const auto st = s.search_root(b, p, 6, rm, best);
            got_stop = st.is_err() && st.abort_reason() == search::Abort::Stop;
#endif
            STELLO_CHECK(got_stop);
            STELLO_CHECK_EQ(best.mv, strong_mv);
            STELLO_CHECK(best.kind == ScoreKind::Heuristic);
            STELLO_CHECK_EQ(best.depth, 7);
            STELLO_CHECK(best.score > mv_scores.front().first);
        }

        // 1b. Abort::Cancelled inside confirming wide re-search does NOT overwrite best.mv.
        {
            search::SearchEngine eng(16);
            std::array<int32_t, 2> rm = {weak_mv, strong_mv};
            search::Best best{weak_mv, 0, ScoreKind::None, 0};
            NodeBudgetStop stop{nullptr, mid_wide_limit, true};
            auto s = eng.searcher({}, stop, b.empty_count());
            stop.searcher = &s;
            s.hash_get_height = 5;
            s.hash_put_height = 6;
            bool got_cancel = false;
#if STELLO_ABORT_EXCEPTIONS
            try {
                s.search_root(b, p, 6, rm, best);
            } catch (search::Abort a) {
                got_cancel = (a == search::Abort::Cancelled);
            }
#else
            const auto st = s.search_root(b, p, 6, rm, best);
            got_cancel = st.is_err() && st.abort_reason() == search::Abort::Cancelled;
#endif
            STELLO_CHECK(got_cancel);
            STELLO_CHECK_EQ(best.mv, weak_mv);
        }
    }

    // 2. Post-WLD Exact & selective mpc-end solve_root: find a 20-24-empty FFO/midgame position with two winning moves of different margins.
    {
        const auto ffo = load_bench_file("ffo-40-59.txt");
        Board target_b{};
        Player target_p = Player::Black;
        int32_t weak_win = -1;
        int32_t strong_win = -1;
        bool found = false;
        search::SearchEngine probe(16);
        for (const auto& pos : ffo) {
            if (pos.board.empty_count() < 20 || pos.board.empty_count() > 23) {
                continue;
            }
            const uint64_t leg = pos.board.legal_moves(pos.player);
            int32_t best_m = -1, best_s = -64, sec_m = -1, sec_s = 64;
            for (uint64_t m = leg; m != 0; m &= (m - 1ULL)) {
                const int32_t sq = static_cast<int32_t>(std::countr_zero(m));
                probe.clear_hash();
                const auto out = probe.search(
                    pos.board, pos.player, SearchLimits::solve(), {}, search::no_stop(), uint64_t{1} << sq);
                STELLO_CHECK(out.ok);
                const int32_t sc = out.result.score;
                if (sc > best_s) {
                    best_s = sc;
                    best_m = sq;
                }
                if (sc > 0 && sc < sec_s) {
                    sec_s = sc;
                    sec_m = sq;
                }
            }
            if (best_m >= 0 && sec_m >= 0 && best_m != sec_m && best_s >= sec_s + 4) {
                target_b = pos.board;
                target_p = pos.player;
                weak_win = sec_m;
                strong_win = best_m;
                found = true;
                break;
            }
        }
        STELLO_CHECK(found);

        const int32_t empties = static_cast<int32_t>(target_b.empty_count());
        search::SearchEngine eng(17);

        // 2a. Nonselective post-WLD Exact: abort inside strong_win's wide re-search keeps ScoreKind::WinLossDraw with best.mv = strong_win.
        uint64_t ex_after_scout = 0;
        uint64_t ex_total = 0;
        {
            eng.clear_hash();
            std::array<int32_t, 2> rm = {weak_win, strong_win};
            search::Best best{weak_win, 2, ScoreKind::WinLossDraw, empties};
            auto s = eng.searcher({}, search::no_stop(), target_b.empty_count());
            s.end_mpc_stage = 0;
            const auto res = run_solve_root_ok(s, target_b, target_p, 1, 65, ScoreKind::Exact, rm, best);
            STELLO_CHECK_EQ(res.mv, strong_win);
            ex_total = s.nodes;
        }
        {
            eng.clear_hash();
            std::array<int32_t, 1> rm0 = {weak_win};
            search::Best best0{weak_win, 2, ScoreKind::WinLossDraw, empties};
            auto s = eng.searcher({}, search::no_stop(), target_b.empty_count());
            s.end_mpc_stage = 0;
            const auto r0 = run_solve_root_ok(s, target_b, target_p, 1, 65, ScoreKind::Exact, rm0, best0);
            const int32_t alpha0 = r0.score;
            const uint64_t own = target_b.discs(target_p);
            const uint64_t opp = target_b.discs(opponent(target_p));
            const uint64_t f = bits::flips(own, opp, static_cast<uint32_t>(strong_win));
            const int32_t sn = run_solve_child_ok(s, opp & ~f, own | f | (uint64_t{1} << strong_win), -alpha0 - 1, -alpha0, empties - 1);
            STELLO_CHECK(-sn > alpha0);
            ex_after_scout = s.nodes;
        }
        STELLO_CHECK(ex_total > ex_after_scout + 1024);
        {
            const uint64_t ex_limit = ex_after_scout + (ex_total - ex_after_scout) / 2;
            eng.clear_hash();
            std::array<int32_t, 2> rm = {weak_win, strong_win};
            search::Best best{weak_win, 2, ScoreKind::WinLossDraw, empties};
            NodeBudgetStop stop{nullptr, ex_limit, false};
            auto s = eng.searcher({}, stop, target_b.empty_count());
            stop.searcher = &s;
            s.end_mpc_stage = 0;
            bool got_stop = false;
#if STELLO_ABORT_EXCEPTIONS
            try {
                (void)s.solve_root(target_b, target_p, 1, 65, ScoreKind::Exact, rm, best);
            } catch (search::Abort a) {
                got_stop = (a == search::Abort::Stop);
            }
#else
            const auto st = s.solve_root(target_b, target_p, 1, 65, ScoreKind::Exact, rm, best);
            got_stop = st.is_err() && st.abort_reason() == search::Abort::Stop;
#endif
            STELLO_CHECK(got_stop);
            STELLO_CHECK_EQ(best.mv, strong_win);
            STELLO_CHECK(best.kind == ScoreKind::WinLossDraw);
            STELLO_CHECK_EQ(best.depth, empties);
        }

        // 2b. Selective mpc-end (end_mpc_stage = 4): abort inside wide re-search commits Heuristic witness on Stop, not on Cancel.
        uint64_t mpc_after_scout = 0;
        uint64_t mpc_total = 0;
        {
            eng.clear_hash();
            std::array<int32_t, 2> rm = {weak_win, strong_win};
            search::Best best{weak_win, 0, ScoreKind::Heuristic, empties - 8};
            auto s = eng.searcher({}, search::no_stop(), target_b.empty_count());
            s.end_mpc_stage = 4;
            (void)run_solve_root_ok(s, target_b, target_p, -64, 64, ScoreKind::Heuristic, rm, best);
            mpc_total = s.nodes;
        }
        {
            eng.clear_hash();
            std::array<int32_t, 1> rm0 = {weak_win};
            search::Best best0{weak_win, 0, ScoreKind::Heuristic, empties - 8};
            auto s = eng.searcher({}, search::no_stop(), target_b.empty_count());
            s.end_mpc_stage = 4;
            const auto r0 = run_solve_root_ok(s, target_b, target_p, -64, 64, ScoreKind::Heuristic, rm0, best0);
            const int32_t alpha0 = r0.score;
            const uint64_t own = target_b.discs(target_p);
            const uint64_t opp = target_b.discs(opponent(target_p));
            const uint64_t f = bits::flips(own, opp, static_cast<uint32_t>(strong_win));
            const int32_t sn = run_solve_child_ok(s, opp & ~f, own | f | (uint64_t{1} << strong_win), -alpha0 - 1, -alpha0, empties - 1);
            if (-sn > alpha0) {
                mpc_after_scout = s.nodes;
            }
        }
        STELLO_CHECK(mpc_after_scout > 0 && mpc_total > mpc_after_scout + 1024);
        {
            const uint64_t mpc_limit = mpc_after_scout + (mpc_total - mpc_after_scout) / 2;
            for (const bool cancel : {false, true}) {
                eng.clear_hash();
                std::array<int32_t, 2> rm = {weak_win, strong_win};
                search::Best best{weak_win, 100, ScoreKind::Heuristic, empties - 8};
                NodeBudgetStop stop{nullptr, mpc_limit, cancel};
                auto s = eng.searcher({}, stop, target_b.empty_count());
                stop.searcher = &s;
                s.end_mpc_stage = 4;
                bool matched_reason = false;
#if STELLO_ABORT_EXCEPTIONS
                try {
                    (void)s.solve_root(target_b, target_p, -64, 64, ScoreKind::Heuristic, rm, best);
                } catch (search::Abort a) {
                    matched_reason = (a == (cancel ? search::Abort::Cancelled : search::Abort::Stop));
                }
#else
                const auto st = s.solve_root(target_b, target_p, -64, 64, ScoreKind::Heuristic, rm, best);
                matched_reason = st.is_err() && st.abort_reason() == (cancel ? search::Abort::Cancelled : search::Abort::Stop);
#endif
                STELLO_CHECK(matched_reason);
                if (!cancel) {
                    STELLO_CHECK_EQ(best.mv, strong_win);
                    STELLO_CHECK(best.kind == ScoreKind::Heuristic);
                    STELLO_CHECK_EQ(best.depth, empties);
                } else {
                    STELLO_CHECK_EQ(best.mv, weak_win);
                }
            }
        }
    }
}

STELLO_TEST(phase7_p4_item1b_below_14e_requires_sel_exact_and_publishes_sel_exact) {
    // Build a deterministic 14-empty position from initial play.
    Board b14 = Board::initial();
    Player p14 = Player::Black;
    uint64_t rng = 0x7041'BEEF'1234'5678ULL;
    while (b14.empty_count() > 14) {
        uint64_t lm = b14.legal_moves(p14);
        if (lm == 0) {
            p14 = opponent(p14);
            lm = b14.legal_moves(p14);
            STELLO_CHECK(lm != 0);
        }
        rng ^= rng << 13;
        rng ^= rng >> 7;
        rng ^= rng << 17;
        const uint32_t k = static_cast<uint32_t>(rng % static_cast<uint64_t>(std::popcount(lm)));
        for (uint32_t i = 0; i < k; ++i) {
            lm &= (lm - 1ULL);
        }
        b14 = b14.play_unchecked(p14, static_cast<uint32_t>(std::countr_zero(lm)));
        p14 = opponent(p14);
    }
    if (b14.legal_moves(p14) == 0) {
        p14 = opponent(p14);
    }
    const uint64_t lm14 = b14.legal_moves(p14);
    STELLO_CHECK(lm14 != 0);
    const uint32_t mv0 = static_cast<uint32_t>(std::countr_zero(lm14));
    const Board b13 = b14.play_unchecked(p14, mv0);
    const Player p13 = opponent(p14);
    STELLO_CHECK_EQ(b13.empty_count(), uint32_t{13});

    const int32_t truth13 = search::SearchEngine(16).search_simple(b13, p13, SearchLimits::solve()).score;
    const int32_t truth14 = search::SearchEngine(16).search_simple(b14, p14, SearchLimits::solve()).score;
    const int32_t bogus13 = (truth13 > 0) ? -60 : 60;

    // 1. Preload bogus selective (< SEL_EXACT) entry at 13e: both exact and selective callers (< 14e) must ignore it
    //    and selective callers must publish completed < 14e exits as SEL_EXACT.
    for (const int32_t stage : {0, 1}) {
        search::SearchEngine eng(16);
        auto s = eng.searcher({}, search::no_stop(), 13);
        s.end_mpc_stage = stage;
        const uint64_t own = b13.discs(p13);
        const uint64_t opp = b13.discs(opponent(p13));
        s.endgame_table->store_bounds_at_root(
            own, opp, search::ENDGAME_TT_TAG, 13, /*selectivity=*/1, -64, 64, bogus13,
            static_cast<int32_t>(std::countr_zero(b13.legal_moves(p13))), 13);
#if STELLO_ABORT_EXCEPTIONS
        const int32_t sc = s.end_window(own, opp, -64, 64, 13, false);
#else
        const auto boxed = s.end_window(own, opp, -64, 64, 13, false);
        STELLO_CHECK(boxed.is_ok());
        const int32_t sc = boxed.value;
#endif
        STELLO_CHECK_EQ(sc, truth13);
        const auto stored = s.endgame_table->get_at_root(own, opp, search::ENDGAME_TT_TAG, 13);
        STELLO_CHECK(stored.has_value());
        STELLO_CHECK_EQ(stored->selectivity, search::SEL_EXACT);
        STELLO_CHECK_EQ(static_cast<int32_t>(stored->lower), truth13);
        STELLO_CHECK_EQ(static_cast<int32_t>(stored->upper), truth13);
    }

    // 2. Preload bogus selective (< SEL_EXACT) entry for a 13e child under a 14e parent: ETC must ignore it.
    {
        search::SearchEngine eng(16);
        auto s = eng.searcher({}, search::no_stop(), 14);
        s.end_mpc_stage = 1;
        const uint64_t own14 = b14.discs(p14);
        const uint64_t opp14 = b14.discs(opponent(p14));
        const uint64_t own13 = b13.discs(p13);
        const uint64_t opp13 = b13.discs(opponent(p13));
        // Store bogus child upper = -64 via explicit Bound::Upper (assert readback!), and include a positive control first.
        s.endgame_table->store_at_root(
            own13, opp13, search::ENDGAME_TT_TAG, 13, search::Bound::Upper, -64, -1, 14, /*cost=*/0, search::SEL_EXACT);
        const auto pos_rb = s.endgame_table->get_at_root(own13, opp13, search::ENDGAME_TT_TAG, 14);
        STELLO_CHECK(pos_rb.has_value());
        STELLO_CHECK_EQ(pos_rb->upper, int16_t{-64});
        STELLO_CHECK_EQ(pos_rb->lower, search::TT_SCORE_MIN);
        const int32_t probe_alpha = truth14;
#if STELLO_ABORT_EXCEPTIONS
        const int32_t pos_cut = s.end_deep(own14, opp14, probe_alpha, 14, false, lm14);
#else
        const auto pos_boxed = s.end_deep(own14, opp14, probe_alpha, 14, false, lm14);
        STELLO_CHECK(pos_boxed.is_ok());
        const int32_t pos_cut = pos_boxed.value;
#endif
        STELLO_CHECK_EQ(pos_cut, 64);

        // Now vary ONLY selectivity (SEL_EXACT -> 2) on a fresh table, assert readback, and verify ETC ignores it.
        eng.clear_hash();
        s.endgame_table->store_at_root(
            own13, opp13, search::ENDGAME_TT_TAG, 13, search::Bound::Upper, -64, -1, 14, /*cost=*/0, /*selectivity=*/2);
        const auto sel_rb = s.endgame_table->get_at_root(own13, opp13, search::ENDGAME_TT_TAG, 14);
        STELLO_CHECK(sel_rb.has_value());
        STELLO_CHECK_EQ(sel_rb->upper, int16_t{-64});
        STELLO_CHECK_EQ(sel_rb->selectivity, uint8_t{2});
#if STELLO_ABORT_EXCEPTIONS
        const int32_t sc = s.end_deep(own14, opp14, probe_alpha, 14, false, lm14);
#else
        const auto boxed = s.end_deep(own14, opp14, probe_alpha, 14, false, lm14);
        STELLO_CHECK(boxed.is_ok());
        const int32_t sc = boxed.value;
#endif
        STELLO_CHECK(sc <= probe_alpha);
    }
}

STELLO_TEST(phase7_p4_item4_two_entry_root_certificate_and_guards) {
    // 1. Real 16e position: Solve populates root + child SEL_EXACT entries; re-query hits in 1 node.
    Board b16 = Board::initial();
    Player p16 = Player::Black;
    uint64_t rng = 0x7044'CAFE'5678'1234ULL;
    while (b16.empty_count() > 16) {
        uint64_t lm = b16.legal_moves(p16);
        if (lm == 0) {
            p16 = opponent(p16);
            lm = b16.legal_moves(p16);
        }
        rng ^= rng << 13;
        rng ^= rng >> 7;
        rng ^= rng << 17;
        const uint32_t k = static_cast<uint32_t>(rng % static_cast<uint64_t>(std::popcount(lm)));
        for (uint32_t i = 0; i < k; ++i) {
            lm &= (lm - 1ULL);
        }
        b16 = b16.play_unchecked(p16, static_cast<uint32_t>(std::countr_zero(lm)));
        p16 = opponent(p16);
    }
    if (b16.legal_moves(p16) == 0) {
        p16 = opponent(p16);
    }
    STELLO_CHECK(std::popcount(b16.legal_moves(p16)) >= 2);

    search::SearchEngine eng(16);
    const SearchResult cold = eng.search_simple(b16, p16, SearchLimits::solve());
    STELLO_CHECK(cold.kind == ScoreKind::Exact);
    STELLO_CHECK(cold.nodes > 1);
    STELLO_CHECK(cold.mv.square.has_value());

    // Re-query in Solve and TimePerMove modes -> 1-node exact certificate hit.
    const SearchResult warm_solve = eng.search_simple(b16, p16, SearchLimits::solve());
    STELLO_CHECK_EQ(warm_solve.nodes, uint64_t{1});
    STELLO_CHECK(warm_solve.kind == ScoreKind::Exact);
    STELLO_CHECK_EQ(warm_solve.score, cold.score);
    STELLO_CHECK(warm_solve.mv == cold.mv);

    const SearchResult warm_timed = eng.search_simple(b16, p16, SearchLimits::time_per_move_ms(500));
    STELLO_CHECK_EQ(warm_timed.nodes, uint64_t{1});
    STELLO_CHECK(warm_timed.kind == ScoreKind::Exact);
    STELLO_CHECK_EQ(warm_timed.score, cold.score);
    STELLO_CHECK(warm_timed.mv == cold.mv);

    // FixedDepth must bypass the certificate shortcut.
    const SearchResult fd = eng.search_simple(b16, p16, SearchLimits::fixed_depth(4));
    STELLO_CHECK(fd.nodes > 1);
    STELLO_CHECK(fd.kind == ScoreKind::Heuristic);
    STELLO_CHECK_EQ(fd.depth, 4);

    // only_moves (restricted root) must bypass the certificate shortcut.
    const uint64_t other_legal = b16.legal_moves(p16) & ~cold.mv.square->bit();
    STELLO_CHECK(other_legal != 0);
    const uint64_t only_other = uint64_t{1} << std::countr_zero(other_legal);
    const auto restricted = eng.search(b16, p16, SearchLimits::solve(), {}, search::no_stop(), only_other);
    STELLO_CHECK(restricted.ok);
    STELLO_CHECK(restricted.result.mv.square.has_value());
    STELLO_CHECK_EQ(restricted.result.mv.square->bit(), only_other);
    STELLO_CHECK(restricted.result.nodes > 1);

    // Pre-cancelled StopSignal must return Cancelled even with a warm certificate.
    search::SearchSignals cancel_sig;
    cancel_sig.cancel();
    const auto cancelled = eng.search(b16, p16, SearchLimits::solve(), {}, cancel_sig);
    STELLO_CHECK(!cancelled.ok);
    STELLO_CHECK(cancelled.error == search::SearchError::Cancelled);

    // 2. Conflicting child upper != -U or selective child must NOT trigger 1-node shortcut.
    {
        search::SearchEngine eng2(16);
        auto s = eng2.searcher({}, search::no_stop(), 16);
        const uint64_t own = b16.discs(p16);
        const uint64_t opp = b16.discs(opponent(p16));
        const int32_t m = static_cast<int32_t>(cold.mv.square->index());
        const uint64_t f = bits::flips(own, opp, static_cast<uint32_t>(m));
        const uint64_t co = opp ^ f;
        const uint64_t cp = own ^ f ^ (uint64_t{1} << m);
        // Root claims upper = cold.score, child claims upper = -cold.score + 2 (looser mismatch), via explicit Bound::Upper + readback.
        const int32_t child_looser = (cold.score == -64) ? -62 : (-cold.score + 2);
        s.endgame_table->store_at_root(own, opp, search::ENDGAME_TT_TAG, 16, search::Bound::Upper, cold.score, m, 16, 0, search::SEL_EXACT);
        s.endgame_table->store_at_root(co, cp, search::ENDGAME_TT_TAG, 15, search::Bound::Upper, child_looser, -1, 16, 0, search::SEL_EXACT);
        const auto rb_root = s.endgame_table->get_at_root(own, opp, search::ENDGAME_TT_TAG, 16);
        const auto rb_child = s.endgame_table->get_at_root(co, cp, search::ENDGAME_TT_TAG, 16);
        STELLO_CHECK(rb_root.has_value() && rb_root->upper == static_cast<int16_t>(cold.score));
        STELLO_CHECK(rb_child.has_value() && rb_child->upper == static_cast<int16_t>(child_looser));
        const SearchResult res = eng2.search_simple(b16, p16, SearchLimits::solve());
        STELLO_CHECK(res.nodes > 1);
        STELLO_CHECK_EQ(res.score, cold.score);
    }

    // 3. Pass-child board (opponent has no legal moves after m): must NOT trigger 1-node shortcut.
    {
        const auto pass_positions = load_bench_file("endgame-random-pass.txt");
        Board pass_b = Board::initial();
        Player pass_p = Player::Black;
        int32_t pass_mv = -1;
        for (const auto& bp : pass_positions) {
            if (bp.board.empty_count() > 14) {
                continue;
            }
            uint64_t lm = bp.board.legal_moves(bp.player);
            if (std::popcount(lm) < 2) {
                continue;
            }
            while (lm != 0) {
                const uint32_t sq = static_cast<uint32_t>(std::countr_zero(lm));
                lm &= (lm - 1ULL);
                const Board ch = bp.board.play_unchecked(bp.player, sq);
                if (ch.legal_moves(opponent(bp.player)) == 0 && ch.legal_moves(bp.player) != 0) {
                    pass_b = bp.board;
                    pass_p = bp.player;
                    pass_mv = static_cast<int32_t>(sq);
                    break;
                }
            }
            if (pass_mv >= 0) {
                break;
            }
        }
        STELLO_CHECK(pass_mv >= 0);
        const uint32_t emp = pass_b.empty_count();
        const int32_t truth = search::SearchEngine(16).search_simple(pass_b, pass_p, SearchLimits::solve()).score;
        const int32_t bogus = (truth > 0) ? -40 : 40;
        search::SearchEngine eng3(16);
        auto s = eng3.searcher({}, search::no_stop(), emp);
        const uint64_t own = pass_b.discs(pass_p);
        const uint64_t opp = pass_b.discs(opponent(pass_p));
        const uint64_t f = bits::flips(own, opp, static_cast<uint32_t>(pass_mv));
        const uint64_t co = opp ^ f;
        const uint64_t cp = own ^ f ^ (uint64_t{1} << pass_mv);
        STELLO_CHECK_EQ(bits::legal_moves(co, cp), uint64_t{0});
        s.endgame_table->store_at_root(own, opp, search::ENDGAME_TT_TAG, static_cast<int32_t>(emp), search::Bound::Upper, bogus, pass_mv, emp, 0, search::SEL_EXACT);
        s.endgame_table->store_at_root(co, cp, search::ENDGAME_TT_TAG, static_cast<int32_t>(emp - 1), search::Bound::Upper, -bogus, -1, emp, 0, search::SEL_EXACT);
        const auto rb_pr = s.endgame_table->get_at_root(own, opp, search::ENDGAME_TT_TAG, emp);
        const auto rb_pc = s.endgame_table->get_at_root(co, cp, search::ENDGAME_TT_TAG, emp);
        STELLO_CHECK(rb_pr.has_value() && rb_pr->upper == static_cast<int16_t>(bogus));
        STELLO_CHECK(rb_pc.has_value() && rb_pc->upper == static_cast<int16_t>(-bogus));
        const SearchResult res = eng3.search_simple(pass_b, pass_p, SearchLimits::solve());
        STELLO_CHECK(res.nodes > 1);
        STELLO_CHECK_EQ(res.score, truth);
    }
}

STELLO_TEST(phase7_p4_item7ab_fail_low_preserves_wld_witness_and_boundary_64) {
    // 1. End-to-end interrupted Pass-2 Exact fail-low: move 0 fails low (<= alpha = 60), abort fires on move 1 ->
    //    existing WinLossDraw witness best.mv is preserved AND root_moves order is not scrambled.
    {
        const auto [board, player] = find_bench_pos("ffo-40-59.txt", "40");
        const int32_t empties = static_cast<int32_t>(board.empty_count());
        uint64_t lm = board.legal_moves(player);
        std::array<int32_t, 2> rm{};
        rm[0] = static_cast<int32_t>(std::countr_zero(lm));
        lm &= (lm - 1ULL);
        rm[1] = static_cast<int32_t>(std::countr_zero(lm));

        search::SearchEngine eng(16);
        uint64_t after_mv0 = 0;
        {
            std::array<int32_t, 1> rm0 = {rm[0]};
            search::Best b0{rm[1], 2, ScoreKind::WinLossDraw, empties};
            auto s = eng.searcher({}, search::no_stop(), board.empty_count());
            s.end_mpc_stage = 0;
#if STELLO_ABORT_EXCEPTIONS
            const auto r0 = s.solve_root(board, player, 40, 44, ScoreKind::Exact, rm0, b0);
#else
            const auto boxed = s.solve_root(board, player, 40, 44, ScoreKind::Exact, rm0, b0);
            STELLO_CHECK(boxed.is_ok());
            const auto r0 = boxed.value;
#endif
            STELLO_CHECK(r0.score <= 40);
            STELLO_CHECK_EQ(b0.mv, rm[1]);
            STELLO_CHECK_EQ(b0.score, 2);
            STELLO_CHECK(b0.kind == ScoreKind::WinLossDraw);
            after_mv0 = s.nodes;
        }
        STELLO_CHECK(after_mv0 > 0);
        {
            eng.clear_hash();
            std::array<int32_t, 2> rm_copy = rm;
            search::Best best{rm[1], 2, ScoreKind::WinLossDraw, empties};
            struct BudgetStop final : public search::StopSignal {
                const search::Searcher* searcher{nullptr};
                uint64_t limit{0};
                BudgetStop(const search::Searcher* s, uint64_t lim) noexcept : searcher(s), limit(lim) {}
                bool is_cancelled() const noexcept override { return false; }
                bool is_move_now() const noexcept override {
                    return searcher != nullptr && searcher->nodes >= limit;
                }
            } stop(nullptr, after_mv0 + 2048);
            auto s = eng.searcher({}, stop, board.empty_count());
            stop.searcher = &s;
            s.end_mpc_stage = 0;
            bool stopped = false;
#if STELLO_ABORT_EXCEPTIONS
            try {
                (void)s.solve_root(board, player, 40, 44, ScoreKind::Exact, rm_copy, best);
            } catch (search::Abort a) {
                stopped = (a == search::Abort::Stop);
            }
#else
            const auto st = s.solve_root(board, player, 40, 44, ScoreKind::Exact, rm_copy, best);
            stopped = st.is_err() && st.abort_reason() == search::Abort::Stop;
#endif
            STELLO_CHECK(stopped);
            STELLO_CHECK_EQ(best.mv, rm[1]);
            STELLO_CHECK(best.kind == ScoreKind::WinLossDraw);
            STELLO_CHECK_EQ(rm_copy[0], rm[0]);
            STELLO_CHECK_EQ(rm_copy[1], rm[1]);
        }
    }

    // 3. +64 boundary wipeout exact solve across WLD + Pass-2 Exact (beta = min(65, root_hi + 1)).
    {
        // Construct a 6-empty board where Black can wipe out White cleanly (+64) or play another move.
        const auto wipe = Board::parse(
            "XXXXXXXX"
            "XXXXXXXX"
            "XXXXXXXX"
            "XXXXXXXX"
            "XXXXXXXX"
            "XXXXXXXX"
            "XXXXXXOO"
            "XX------");
        STELLO_CHECK(wipe.has_value());
        STELLO_CHECK_EQ(exact_minimax(*wipe, Player::Black, false), 64);
        search::SearchEngine eng(14);
        const SearchResult res_solve = eng.search_simple(*wipe, Player::Black, SearchLimits::solve());
        STELLO_CHECK(res_solve.kind == ScoreKind::Exact);
        STELLO_CHECK_EQ(res_solve.score, 64);
        eng.clear_hash();
        const SearchResult res_timed = eng.search_simple(*wipe, Player::Black, SearchLimits::time_per_move_ms(500));
        STELLO_CHECK(res_timed.kind == ScoreKind::Exact);
        STELLO_CHECK_EQ(res_timed.score, 64);
    }

    // 4. Low-empty (<= 9e) cross-tier differential check vs exact_minimax (including last4/last3 true empties3).
    {
        const cpu::CpuTier saved = cpu::active_tier();
        struct RestoreTier {
            cpu::CpuTier t;
            ~RestoreTier() { (void)cpu::set_forced_tier(t); }
        } restore{saved};

        std::vector<cpu::CpuTier> tiers = {cpu::CpuTier::Portable};
        if (cpu::has_avx2_bmi2()) { tiers.push_back(cpu::CpuTier::V3); }
        if (cpu::has_avx512_v4()) { tiers.push_back(cpu::CpuTier::V4); }

        const auto low_positions = load_bench_file("endgame-random-low.txt");
        STELLO_CHECK(low_positions.size() >= 40);
        for (size_t i = 0; i < 40; ++i) {
            const auto& bp = low_positions[i];
            if (bp.board.empty_count() > 9) {
                continue;
            }
            const int32_t truth = exact_minimax(bp.board, bp.player, false);
            uint64_t ref_nodes = 0;
            for (const cpu::CpuTier tier : tiers) {
                STELLO_CHECK(cpu::set_forced_tier(tier));
                search::SearchEngine eng(12);
                const SearchResult res = eng.search_simple(bp.board, bp.player, SearchLimits::solve());
                STELLO_CHECK(res.kind == ScoreKind::Exact);
                STELLO_CHECK_EQ(res.score, truth);
                if (ref_nodes == 0) {
                    ref_nodes = res.nodes;
                } else {
                    STELLO_CHECK_EQ(res.nodes, ref_nodes);
                }
            }
        }
    }
}

STELLO_TEST(phase7_sp04_gate_eg7_fixture_reachability_and_bound_guards) {
    // 1. Prove why alpha == beta == score on a fresh slot sets NEITHER bound, whereas store_at_root sets explicit bounds.
    {
        search::TranspositionTable tt(10);
        const Board b = Board::initial();
        const uint32_t init_emp = b.empty_count();
        const uint64_t own = b.discs(Player::Black);
        const uint64_t opp = b.discs(Player::White);
        tt.store_bounds_at_root(own, opp, search::ENDGAME_TT_TAG, 16, search::SEL_EXACT, 12, 12, 12, 19, init_emp);
        const auto noop = tt.get_at_root(own, opp, search::ENDGAME_TT_TAG, init_emp);
        STELLO_CHECK(noop.has_value());
        STELLO_CHECK_EQ(noop->lower, search::TT_SCORE_MIN);
        STELLO_CHECK_EQ(noop->upper, search::TT_SCORE_MAX);

        tt.clear();
        tt.store_at_root(own, opp, search::ENDGAME_TT_TAG, 16, search::Bound::Upper, -8, 19, init_emp, 0, search::SEL_EXACT);
        const auto up = tt.get_at_root(own, opp, search::ENDGAME_TT_TAG, init_emp);
        STELLO_CHECK(up.has_value());
        STELLO_CHECK_EQ(up->lower, search::TT_SCORE_MIN);
        STELLO_CHECK_EQ(up->upper, int16_t{-8});

        tt.clear();
        tt.store_at_root(own, opp, search::ENDGAME_TT_TAG, 16, search::Bound::Lower, 14, 19, init_emp, 0, search::SEL_EXACT);
        const auto lo = tt.get_at_root(own, opp, search::ENDGAME_TT_TAG, init_emp);
        STELLO_CHECK(lo.has_value());
        STELLO_CHECK_EQ(lo->lower, int16_t{14});
        STELLO_CHECK_EQ(lo->upper, search::TT_SCORE_MAX);
    }

    // Select a deterministic 15e multi-move position with truth15 >= 24 and a non-pass move so all three
    // signs claimed_u in {+18, 0, -18} satisfy claimed_u < truth15 - 4 (making -claimed_u +/- 2 a true upper bound on the optimal child).
    SearchOptions non_sel{};
    non_sel.selective = false;
    Board b15 = Board::initial();
    Player p15 = Player::Black;
    int32_t nonpass_mv = -1;
    int32_t truth15 = 0;
    for (uint64_t seed = 1; seed < 500 && nonpass_mv < 0; ++seed) {
        Board cand = Board::initial();
        Player cp = Player::Black;
        uint64_t rng = 0x5350'3034'E670'0000ULL + seed;
        while (cand.empty_count() > 15) {
            uint64_t lm = cand.legal_moves(cp);
            if (lm == 0) {
                cp = opponent(cp);
                lm = cand.legal_moves(cp);
                if (lm == 0) break;
            }
            rng ^= rng << 13;
            rng ^= rng >> 7;
            rng ^= rng << 17;
            const uint32_t k = static_cast<uint32_t>(rng % static_cast<uint64_t>(std::popcount(lm)));
            for (uint32_t i = 0; i < k; ++i) {
                lm &= (lm - 1ULL);
            }
            cand = cand.play_unchecked(cp, static_cast<uint32_t>(std::countr_zero(lm)));
            cp = opponent(cp);
        }
        if (cand.empty_count() != 15) continue;
        if (cand.legal_moves(cp) == 0) cp = opponent(cp);
        const uint64_t clm = cand.legal_moves(cp);
        if (std::popcount(clm) < 2 || std::popcount(~(cand.discs(cp) | cand.discs(opponent(cp))) & ~clm) == 0) continue;
        const int32_t t = search::SearchEngine(14, non_sel).search_simple(cand, cp, SearchLimits::solve()).score;
        if (t < 24) continue;
        for (uint64_t m = clm; m != 0; m &= (m - 1ULL)) {
            const uint32_t sq = static_cast<uint32_t>(std::countr_zero(m));
            const Board ch = cand.play_unchecked(cp, sq);
            if (ch.legal_moves(opponent(cp)) != 0) {
                const int32_t tch = search::SearchEngine(14, non_sel).search_simple(ch, opponent(cp), SearchLimits::solve()).score;
                // Pick a suboptimal non-pass move (-tch <= -22) so +/-18 bounds on this child never alter truth15 (>= +24)!
                if (-tch <= -22) {
                    b15 = cand;
                    p15 = cp;
                    truth15 = t;
                    nonpass_mv = static_cast<int32_t>(sq);
                    break;
                }
            }
        }
    }
    STELLO_CHECK(nonpass_mv >= 0 && truth15 >= 24);
    const uint64_t lm15 = b15.legal_moves(p15);
    const uint64_t own15 = b15.discs(p15);
    const uint64_t opp15 = b15.discs(opponent(p15));
    const uint64_t f15 = bits::flips(own15, opp15, static_cast<uint32_t>(nonpass_mv));
    const uint64_t c_own14 = opp15 ^ f15;
    const uint64_t c_opp14 = own15 ^ f15 ^ (uint64_t{1} << nonpass_mv);
    const uint64_t empty_illegal_mask = ~(own15 | opp15) & ~lm15;
    STELLO_CHECK(empty_illegal_mask != 0ULL);
    const int32_t illegal_mv = static_cast<int32_t>(std::countr_zero(empty_illegal_mask));

    // 2. Two-entry root witness reuse: positive control for BOTH signs & zero (+18, 0, -18), then vary ONE guard at a time.
    for (const int32_t claimed_u : {18, 0, -18}) {
        // Positive control: explicit Bound::Upper on root (U) and non-pass child (-U) -> 1-node Exact hit.
        {
            search::SearchEngine eng(12);
            eng.table().store_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15, search::Bound::Upper, claimed_u, nonpass_mv, 15, 0, search::SEL_EXACT);
            eng.table().store_at_root(c_own14, c_opp14, search::ENDGAME_TT_TAG, 14, search::Bound::Upper, -claimed_u, -1, 15, 0, search::SEL_EXACT);
            const auto r_rb = eng.table().get_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15);
            const auto c_rb = eng.table().get_at_root(c_own14, c_opp14, search::ENDGAME_TT_TAG, 15);
            STELLO_CHECK(r_rb.has_value() && r_rb->upper == static_cast<int16_t>(claimed_u) && r_rb->lower == search::TT_SCORE_MIN);
            STELLO_CHECK(c_rb.has_value() && c_rb->upper == static_cast<int16_t>(-claimed_u) && c_rb->lower == search::TT_SCORE_MIN);
            const SearchResult hit = eng.search_simple(b15, p15, SearchLimits::solve());
            STELLO_CHECK_EQ(hit.nodes, uint64_t{1});
            STELLO_CHECK(hit.kind == ScoreKind::Exact);
            STELLO_CHECK_EQ(hit.score, claimed_u);
            STELLO_CHECK_EQ(static_cast<int32_t>(hit.mv.square->index()), nonpass_mv);
        }

        // Single-guard variations against the positive control (only when claimed_u != truth15 so rejection is observable by score too).
        if (claimed_u == truth15) {
            continue;
        }
        auto check_rejected = [&](bool /*unused*/, auto setup_fn) {
            search::SearchEngine eng(10);
            setup_fn(eng.table(), eng);
            const SearchResult res = eng.search_simple(b15, p15, SearchLimits::solve());
            STELLO_CHECK(res.nodes > 1);
            STELLO_CHECK(res.kind == ScoreKind::Exact);
            STELLO_CHECK_EQ(res.score, truth15);
        };

        // (a) Looser child upper (-U + 2 > -U)
        check_rejected(true, [&](const search::TranspositionTable& tt, search::SearchEngine&) {
            tt.store_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15, search::Bound::Upper, claimed_u, nonpass_mv, 15, 0, search::SEL_EXACT);
            tt.store_at_root(c_own14, c_opp14, search::ENDGAME_TT_TAG, 14, search::Bound::Upper, -claimed_u + 2, -1, 15, 0, search::SEL_EXACT);
            STELLO_CHECK_EQ(tt.get_at_root(c_own14, c_opp14, search::ENDGAME_TT_TAG, 15)->upper, static_cast<int16_t>(-claimed_u + 2));
        });
        // (b) Contradictory tighter child upper (-U - 2 < -U)
        check_rejected(true, [&](const search::TranspositionTable& tt, search::SearchEngine&) {
            tt.store_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15, search::Bound::Upper, claimed_u, nonpass_mv, 15, 0, search::SEL_EXACT);
            tt.store_at_root(c_own14, c_opp14, search::ENDGAME_TT_TAG, 14, search::Bound::Upper, -claimed_u - 2, -1, 15, 0, search::SEL_EXACT);
            STELLO_CHECK_EQ(tt.get_at_root(c_own14, c_opp14, search::ENDGAME_TT_TAG, 15)->upper, static_cast<int16_t>(-claimed_u - 2));
        });
        // (c) Root has Bound::Lower instead of Bound::Upper
        check_rejected(true, [&](const search::TranspositionTable& tt, search::SearchEngine&) {
            tt.store_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15, search::Bound::Lower, claimed_u, nonpass_mv, 15, 0, search::SEL_EXACT);
            tt.store_at_root(c_own14, c_opp14, search::ENDGAME_TT_TAG, 14, search::Bound::Upper, -claimed_u, -1, 15, 0, search::SEL_EXACT);
            STELLO_CHECK_EQ(tt.get_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15)->lower, static_cast<int16_t>(claimed_u));
        });
        // (d) Child has Bound::Lower instead of Bound::Upper
        check_rejected(true, [&](const search::TranspositionTable& tt, search::SearchEngine&) {
            tt.store_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15, search::Bound::Upper, claimed_u, nonpass_mv, 15, 0, search::SEL_EXACT);
            tt.store_at_root(c_own14, c_opp14, search::ENDGAME_TT_TAG, 14, search::Bound::Lower, -claimed_u, -1, 15, 0, search::SEL_EXACT);
            STELLO_CHECK_EQ(tt.get_at_root(c_own14, c_opp14, search::ENDGAME_TT_TAG, 15)->lower, static_cast<int16_t>(-claimed_u));
        });
        // (e) Selective root (selectivity = 4 < SEL_EXACT)
        check_rejected(true, [&](const search::TranspositionTable& tt, search::SearchEngine&) {
            tt.store_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15, search::Bound::Upper, claimed_u, nonpass_mv, 15, 0, 4);
            tt.store_at_root(c_own14, c_opp14, search::ENDGAME_TT_TAG, 14, search::Bound::Upper, -claimed_u, -1, 15, 0, search::SEL_EXACT);
            STELLO_CHECK_EQ(tt.get_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15)->selectivity, uint8_t{4});
        });
        // (f) Selective child (selectivity = 4 < SEL_EXACT)
        check_rejected(false, [&](const search::TranspositionTable& tt, search::SearchEngine&) {
            tt.store_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15, search::Bound::Upper, claimed_u, nonpass_mv, 15, 0, search::SEL_EXACT);
            tt.store_at_root(c_own14, c_opp14, search::ENDGAME_TT_TAG, 14, search::Bound::Upper, -claimed_u, -1, 15, 0, 4);
            STELLO_CHECK_EQ(tt.get_at_root(c_own14, c_opp14, search::ENDGAME_TT_TAG, 15)->selectivity, uint8_t{4});
        });
        // (g) Shallow root / shallow child
        check_rejected(true, [&](const search::TranspositionTable& tt, search::SearchEngine&) {
            tt.store_at_root(own15, opp15, search::ENDGAME_TT_TAG, 14, search::Bound::Upper, claimed_u, nonpass_mv, 15, 0, search::SEL_EXACT);
            tt.store_at_root(c_own14, c_opp14, search::ENDGAME_TT_TAG, 14, search::Bound::Upper, -claimed_u, -1, 15, 0, search::SEL_EXACT);
            STELLO_CHECK_EQ(tt.get_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15)->depth, uint8_t{14});
        });
        check_rejected(false, [&](const search::TranspositionTable& tt, search::SearchEngine&) {
            tt.store_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15, search::Bound::Upper, claimed_u, nonpass_mv, 15, 0, search::SEL_EXACT);
            tt.store_at_root(c_own14, c_opp14, search::ENDGAME_TT_TAG, 13, search::Bound::Upper, -claimed_u, -1, 15, 0, search::SEL_EXACT);
            STELLO_CHECK_EQ(tt.get_at_root(c_own14, c_opp14, search::ENDGAME_TT_TAG, 15)->depth, uint8_t{13});
        });
        // (h) Missing hint (mv = -1) and illegal hint (empty non-legal square)
        check_rejected(true, [&](const search::TranspositionTable& tt, search::SearchEngine&) {
            tt.store_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15, search::Bound::Upper, claimed_u, -1, 15, 0, search::SEL_EXACT);
            tt.store_at_root(c_own14, c_opp14, search::ENDGAME_TT_TAG, 14, search::Bound::Upper, -claimed_u, -1, 15, 0, search::SEL_EXACT);
            STELLO_CHECK_EQ(tt.get_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15)->mv, int8_t{-1});
        });
        check_rejected(true, [&](const search::TranspositionTable& tt, search::SearchEngine&) {
            tt.store_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15, search::Bound::Upper, claimed_u, illegal_mv, 15, 0, search::SEL_EXACT);
            tt.store_at_root(c_own14, c_opp14, search::ENDGAME_TT_TAG, 14, search::Bound::Upper, -claimed_u, -1, 15, 0, search::SEL_EXACT);
            STELLO_CHECK_EQ(tt.get_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15)->mv, static_cast<int8_t>(illegal_mv));
        });
        // (i) Stale generation via clear()
        check_rejected(false, [&](const search::TranspositionTable& tt, search::SearchEngine& eng_ref) {
            tt.store_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15, search::Bound::Upper, claimed_u, nonpass_mv, 15, 0, search::SEL_EXACT);
            tt.store_at_root(c_own14, c_opp14, search::ENDGAME_TT_TAG, 14, search::Bound::Upper, -claimed_u, -1, 15, 0, search::SEL_EXACT);
            eng_ref.clear_hash();
            STELLO_CHECK(!tt.get_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15).has_value());
        });
        // (j) 4-way slot eviction of child entry while root entry stays live
        check_rejected(false, [&](const search::TranspositionTable& tt, search::SearchEngine&) {
            tt.store_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15, search::Bound::Upper, claimed_u, nonpass_mv, 15, 1, search::SEL_EXACT);
            tt.store_at_root(c_own14, c_opp14, search::ENDGAME_TT_TAG, 14, search::Bound::Upper, -claimed_u, -1, 15, 1, search::SEL_EXACT);
            const size_t target_slot = tt.slot_index(c_own14, c_opp14, search::ENDGAME_TT_TAG);
            const size_t root_slot = tt.slot_index(own15, opp15, search::ENDGAME_TT_TAG);
            STELLO_CHECK(target_slot != root_slot);
            size_t evicted = 0;
            const uint64_t occ50 = c_own14 | c_opp14;
            uint64_t mix = 0x9E37'79B9'7F4A'7C15ULL;
            for (uint64_t salt = 1; evicted < 4 && salt < 100000; ++salt) {
                mix += 0x9E37'79B9'7F4A'7C15ULL;
                uint64_t z = (mix ^ (mix >> 30)) * 0xBF58'476D'1CE4'E5B9ULL;
                z = (z ^ (z >> 27)) * 0x94D0'49BB'1331'11EBULL;
                const uint64_t syn_own = (z ^ (z >> 31)) & occ50;
                const uint64_t syn_opp = occ50 ^ syn_own;
                if (tt.slot_index(syn_own, syn_opp, search::ENDGAME_TT_TAG) == target_slot
                    && tt.verify_key(syn_own, syn_opp, search::ENDGAME_TT_TAG) != tt.verify_key(c_own14, c_opp14, search::ENDGAME_TT_TAG))
                {
                    tt.store_at_root(syn_own, syn_opp, search::ENDGAME_TT_TAG, 20, search::Bound::Exact, 0, 0, 20, 31, search::SEL_EXACT);
                    ++evicted;
                }
            }
            STELLO_CHECK_EQ(evicted, size_t{4});
            STELLO_CHECK(tt.get_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15).has_value());
            STELLO_CHECK(!tt.get_at_root(c_own14, c_opp14, search::ENDGAME_TT_TAG, 15).has_value());
        });
    }

    // Also check mathematically sound U == truth15 with true looser child upper (-truth_child + 2):
    // rejects 1-node shortcut AND solves to exact truth15!
    {
        const Board ch14 = b15.play_unchecked(p15, static_cast<uint32_t>(nonpass_mv));
        const int32_t t_ch14 = search::SearchEngine(16, non_sel).search_simple(ch14, opponent(p15), SearchLimits::solve()).score;
        if (t_ch14 <= 62) {
            search::SearchEngine eng(12);
            eng.table().store_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15, search::Bound::Upper, truth15, nonpass_mv, 15, 0, search::SEL_EXACT);
            eng.table().store_at_root(c_own14, c_opp14, search::ENDGAME_TT_TAG, 14, search::Bound::Upper, (std::max)(-truth15 + 2, t_ch14 + 2), -1, 15, 0, search::SEL_EXACT);
            const SearchResult res = eng.search_simple(b15, p15, SearchLimits::solve());
            STELLO_CHECK(res.nodes > 1);
            STELLO_CHECK_EQ(res.score, truth15);
        }
    }

    // 3. Pass vs post-pass & double-pass root reuse guards with explicit Bound::Upper/Lower readback.
    {
        const auto pass_positions = load_bench_file("endgame-random-pass.txt");
        Board pass_b = Board::initial();
        Player pass_p = Player::Black;
        int32_t pass_mv = -1;
        for (const auto& bp : pass_positions) {
            if (bp.board.empty_count() < 10 || bp.board.empty_count() > 14) {
                continue;
            }
            uint64_t lm = bp.board.legal_moves(bp.player);
            if (std::popcount(lm) < 2) {
                continue;
            }
            for (uint64_t m = lm; m != 0; m &= (m - 1ULL)) {
                const uint32_t sq = static_cast<uint32_t>(std::countr_zero(m));
                const Board ch = bp.board.play_unchecked(bp.player, sq);
                if (ch.legal_moves(opponent(bp.player)) == 0 && ch.legal_moves(bp.player) != 0) {
                    pass_b = bp.board;
                    pass_p = bp.player;
                    pass_mv = static_cast<int32_t>(sq);
                    break;
                }
            }
            if (pass_mv >= 0) {
                break;
            }
        }
        STELLO_CHECK(pass_mv >= 0);
        const uint32_t emp = pass_b.empty_count();
        const int32_t truth = search::SearchEngine(16, non_sel).search_simple(pass_b, pass_p, SearchLimits::solve()).score;
        const int32_t bogus = (truth > 0) ? -36 : 36;
        const uint64_t own = pass_b.discs(pass_p);
        const uint64_t opp = pass_b.discs(opponent(pass_p));
        const uint64_t f = bits::flips(own, opp, static_cast<uint32_t>(pass_mv));
        const uint64_t pre_own = opp ^ f;
        const uint64_t pre_opp = own ^ f ^ (uint64_t{1} << pass_mv);
        STELLO_CHECK_EQ(bits::legal_moves(pre_own, pre_opp), uint64_t{0});
        STELLO_CHECK(bits::legal_moves(pre_opp, pre_own) != uint64_t{0});

        // Pre-pass Bound::Upper = -bogus AND post-pass Bound::Upper = bogus (wrong bound direction!) must NOT certify bogus.
        search::SearchEngine eng(12);
        eng.table().store_at_root(own, opp, search::ENDGAME_TT_TAG, static_cast<int32_t>(emp), search::Bound::Upper, bogus, pass_mv, emp, 0, search::SEL_EXACT);
        eng.table().store_at_root(pre_own, pre_opp, search::ENDGAME_TT_TAG, static_cast<int32_t>(emp - 1), search::Bound::Upper, -bogus, -1, emp, 0, search::SEL_EXACT);
        eng.table().store_at_root(pre_opp, pre_own, search::ENDGAME_TT_TAG, static_cast<int32_t>(emp - 1), search::Bound::Upper, bogus, -1, emp, 0, search::SEL_EXACT);
        STELLO_CHECK(eng.table().get_at_root(pre_own, pre_opp, search::ENDGAME_TT_TAG, emp).has_value());
        STELLO_CHECK(eng.table().get_at_root(pre_opp, pre_own, search::ENDGAME_TT_TAG, emp).has_value());
        const SearchResult res = eng.search_simple(pass_b, pass_p, SearchLimits::solve());
        STELLO_CHECK(res.nodes > 1);
        STELLO_CHECK_EQ(res.score, truth);

        // Double-pass terminal child (mover ALSO cannot move after m) must NOT use post-pass lower reuse.
        const auto dbl = Board::parse(
            "XXXXXXXX"
            "XXXXXXXX"
            "XXXXXXXX"
            "XXXXXXXX"
            "XXXXXXXX"
            "XXXXXXXX"
            "XXXXXXXO"
            "-------O");
        // Find any legal move on dbl or construct an 8e double-pass-after-move board:
        // Row 7: XOOOOOO- (playing h8 wipes out O -> double pass terminal +64, while another move leaves play).
        const auto dbl8 = Board::parse(
            "XXXXXXXX"
            "XXXXXXXX"
            "XXXXXXXX"
            "XXXXXXXX"
            "XXXXXXXX"
            "XXXXXXXX"
            "-------X"
            "XOOOOOO-");
        (void)dbl;
        STELLO_CHECK(dbl8.has_value());
        const uint32_t e8 = dbl8->empty_count();
        STELLO_CHECK_EQ(e8, uint32_t{8});
        const uint64_t lm8 = dbl8->legal_moves(Player::Black);
        STELLO_CHECK((lm8 & (uint64_t{1} << 63)) != 0ULL); // h8 wipes out row 8 O's -> 0 moves for both sides!
        const Board ch_h8 = dbl8->play_unchecked(Player::Black, 63);
        STELLO_CHECK_EQ(ch_h8.legal_moves(Player::White), uint64_t{0});
        STELLO_CHECK_EQ(ch_h8.legal_moves(Player::Black), uint64_t{0});
        search::SearchEngine eng_dbl(12);
        const uint64_t o8 = dbl8->discs(Player::Black);
        const uint64_t p8 = dbl8->discs(Player::White);
        eng_dbl.table().store_at_root(o8, p8, search::ENDGAME_TT_TAG, 8, search::Bound::Upper, -20, 63, 8, 0, search::SEL_EXACT);
        eng_dbl.table().store_at_root(ch_h8.discs(Player::Black), ch_h8.discs(Player::White), search::ENDGAME_TT_TAG, 7, search::Bound::Lower, -20, -1, 8, 0, search::SEL_EXACT);
        STELLO_CHECK(eng_dbl.table().get_at_root(ch_h8.discs(Player::Black), ch_h8.discs(Player::White), search::ENDGAME_TT_TAG, 8).has_value());
        const SearchResult res_dbl = eng_dbl.search_simple(*dbl8, Player::Black, SearchLimits::solve());
        STELLO_CHECK_EQ(res_dbl.score, 64);
    }

    // 4. 14e vs 15e selective path contrast: declined MPC vs taken MPC cut, selective TT cut, pass, abort, 15e ancestor.
    {
        const Board b14 = b15.play_unchecked(p15, static_cast<uint32_t>(nonpass_mv));
        const Player p14 = opponent(p15);
        STELLO_CHECK_EQ(b14.empty_count(), uint32_t{14});
        const uint64_t own14 = b14.discs(p14);
        const uint64_t opp14 = b14.discs(opponent(p14));
        const uint64_t lm14 = b14.legal_moves(p14);
        STELLO_CHECK(lm14 != 0ULL);
        const int32_t truth14 = search::SearchEngine(16, non_sel).search_simple(b14, p14, SearchLimits::solve()).score;

        // (a) Taken MPC cut at 14e (alpha = -62 -> beta = -61, static0 >> pc_beta): returns before TT store!
        {
            search::SearchEngine eng(14);
            auto s = eng.searcher({}, search::no_stop(), 14);
            s.end_mpc_stage = 1;
#if STELLO_ABORT_EXCEPTIONS
            const int32_t cut_sc = s.end_deep(own14, opp14, -62, 14, false, lm14);
#else
            const auto boxed = s.end_deep(own14, opp14, -62, 14, false, lm14);
            STELLO_CHECK(boxed.is_ok());
            const int32_t cut_sc = boxed.value;
#endif
            if (s.nodes < 200) {
                // MPC cut fired -> must NOT have stored a 14e TT entry!
                STELLO_CHECK_EQ(cut_sc, -61);
                STELLO_CHECK(!s.endgame_table->get_at_root(own14, opp14, search::ENDGAME_TT_TAG, 14).has_value());
            }
        }

        // (b) Declined MPC at 14e (alpha = truth14): completes 13e children, writes sound bound containing truth14,
        //     and every stored 13e child entry has SEL_EXACT and brackets that child's exact truth.
        for (const int32_t probe_a : {truth14 - 2, truth14}) {
            search::SearchEngine eng(14);
            auto s = eng.searcher({}, search::no_stop(), 14);
            s.end_mpc_stage = 1;
#if STELLO_ABORT_EXCEPTIONS
            const int32_t sc = s.end_deep(own14, opp14, probe_a, 14, false, lm14);
#else
            const auto boxed = s.end_deep(own14, opp14, probe_a, 14, false, lm14);
            STELLO_CHECK(boxed.is_ok());
            const int32_t sc = boxed.value;
#endif
            if (probe_a < truth14) {
                STELLO_CHECK(sc > probe_a);
            } else {
                STELLO_CHECK(sc <= probe_a);
            }
            const auto e14 = s.endgame_table->get_at_root(own14, opp14, search::ENDGAME_TT_TAG, 14);
            if (e14.has_value()) {
                STELLO_CHECK(static_cast<int32_t>(e14->lower) <= truth14);
                STELLO_CHECK(truth14 <= static_cast<int32_t>(e14->upper));
            }
            for (uint64_t m = lm14; m != 0; m &= (m - 1ULL)) {
                const uint32_t sq = static_cast<uint32_t>(std::countr_zero(m));
                const Board c13 = b14.play_unchecked(p14, sq);
                const Player p13 = opponent(p14);
                const auto e13 = s.endgame_table->get_at_root(c13.discs(p13), c13.discs(p14), search::ENDGAME_TT_TAG, 14);
                if (e13.has_value()) {
                    STELLO_CHECK_EQ(e13->selectivity, search::SEL_EXACT);
                    const int32_t t13 = search::SearchEngine(14, non_sel).search_simple(c13, p13, SearchLimits::solve()).score;
                    STELLO_CHECK(static_cast<int32_t>(e13->lower) <= t13);
                    STELLO_CHECK(t13 <= static_cast<int32_t>(e13->upper));
                }
            }
        }

        // (c) Selective TT cutoff at 14e: returns in 1 node and never upgrades selectivity.
        {
            search::SearchEngine eng(14);
            auto s = eng.searcher({}, search::no_stop(), 14);
            s.end_mpc_stage = 2;
            s.endgame_table->store_at_root(own14, opp14, search::ENDGAME_TT_TAG, 14, search::Bound::Lower, truth14 + 4, 0, 14, 0, /*selectivity=*/2);
            STELLO_CHECK_EQ(s.endgame_table->get_at_root(own14, opp14, search::ENDGAME_TT_TAG, 14)->selectivity, uint8_t{2});
#if STELLO_ABORT_EXCEPTIONS
            const int32_t sc = s.end_deep(own14, opp14, truth14, 14, false, lm14);
#else
            const auto boxed = s.end_deep(own14, opp14, truth14, 14, false, lm14);
            STELLO_CHECK(boxed.is_ok());
            const int32_t sc = boxed.value;
#endif
            STELLO_CHECK_EQ(s.nodes, uint64_t{1});
            STELLO_CHECK_EQ(sc, truth14 + 4);
            STELLO_CHECK_EQ(s.endgame_table->get_at_root(own14, opp14, search::ENDGAME_TT_TAG, 14)->selectivity, uint8_t{2});
        }

        // (d) Pass at 14e: outer pass node does not store; inner passed==true recursion keeps stage selectivity (< SEL_EXACT).
        {
            const auto pass_positions = load_bench_file("endgame-random-pass.txt");
            for (const auto& bp : pass_positions) {
                if (bp.board.empty_count() != 15) {
                    continue;
                }
                uint64_t lm = bp.board.legal_moves(bp.player);
                int32_t pmv = -1;
                for (uint64_t m = lm; m != 0; m &= (m - 1ULL)) {
                    const uint32_t sq = static_cast<uint32_t>(std::countr_zero(m));
                    const Board ch = bp.board.play_unchecked(bp.player, sq);
                    if (ch.legal_moves(opponent(bp.player)) == 0 && ch.legal_moves(bp.player) != 0) {
                        pmv = static_cast<int32_t>(sq);
                        break;
                    }
                }
                if (pmv >= 0) {
                    const Board p14_b = bp.board.play_unchecked(bp.player, static_cast<uint32_t>(pmv));
                    const Player p14_side = opponent(bp.player);
                    STELLO_CHECK_EQ(p14_b.legal_moves(p14_side), uint64_t{0});
                    search::SearchEngine eng(14);
                    auto s = eng.searcher({}, search::no_stop(), 14);
                    s.end_mpc_stage = 1;
                    const uint64_t po = p14_b.discs(p14_side);
                    const uint64_t pp = p14_b.discs(opponent(p14_side));
#if STELLO_ABORT_EXCEPTIONS
                    (void)s.end_deep(po, pp, 0, 14, false, 0);
#else
                    STELLO_CHECK(s.end_deep(po, pp, 0, 14, false, 0).is_ok());
#endif
                    STELLO_CHECK(!s.endgame_table->get_at_root(po, pp, search::ENDGAME_TT_TAG, 14).has_value());
                    if (const auto post = s.endgame_table->get_at_root(pp, po, search::ENDGAME_TT_TAG, 14)) {
                        STELLO_CHECK_EQ(post->selectivity, uint8_t{1});
                    }
                    break;
                }
            }
        }

        // (e) Abort mid-search at 14e: must NOT store incomplete 14e entry.
        {
            struct NodeStop final : search::StopSignal {
                const search::Searcher* s{nullptr};
                bool is_cancelled() const noexcept override { return false; }
                bool is_move_now() const noexcept override { return s != nullptr && s->nodes >= 1024; }
            } nstop;
            search::SearchEngine eng(14);
            auto s = eng.searcher({}, nstop, 14);
            nstop.s = &s;
            s.end_mpc_stage = 1;
            bool aborted = false;
#if STELLO_ABORT_EXCEPTIONS
            try {
                (void)s.end_deep(own14, opp14, truth14, 14, false, lm14);
            } catch (search::Abort a) {
                aborted = (a == search::Abort::Stop);
            }
#else
            const auto st = s.end_deep(own14, opp14, truth14, 14, false, lm14);
            aborted = st.is_err() && st.abort_reason() == search::Abort::Stop;
#endif
            if (aborted) {
                STELLO_CHECK(!s.endgame_table->get_at_root(own14, opp14, search::ENDGAME_TT_TAG, 14).has_value());
            }
        }

        // (f) 15e selective ancestor: normal completed exit must remain stage-tagged (never SEL_EXACT).
        {
            search::SearchEngine eng(14);
            auto s = eng.searcher({}, search::no_stop(), 15);
            s.end_mpc_stage = 1;
#if STELLO_ABORT_EXCEPTIONS
            (void)s.end_deep(own15, opp15, truth15, 15, false, lm15);
#else
            STELLO_CHECK(s.end_deep(own15, opp15, truth15, 15, false, lm15).is_ok());
#endif
            if (const auto e15 = s.endgame_table->get_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15)) {
                STELLO_CHECK_EQ(e15->selectivity, uint8_t{1});
            }
        }
    }

    // 5. Independently verify EVERY claimed RootMoveBounds interval across aspiration retries against exact child truth.
    {
        std::array<int32_t, search::MAX_MOVES> rm_arr{};
        size_t cnt = 0;
        for (uint64_t m = lm15; m != 0; m &= (m - 1ULL)) {
            rm_arr[cnt++] = static_cast<int32_t>(std::countr_zero(m));
        }
        std::span<int32_t> rm(rm_arr.data(), cnt);

        std::array<int32_t, search::MAX_MOVES> child_truth{};
        for (size_t i = 0; i < cnt; ++i) {
            const int32_t sq = rm[i];
            const Board ch = b15.play_unchecked(p15, static_cast<uint32_t>(sq));
            const auto out = search::SearchEngine(16, non_sel).search(b15, p15, SearchLimits::solve(), {}, search::no_stop(), uint64_t{1} << sq);
            STELLO_CHECK(out.ok);
            child_truth[static_cast<size_t>(sq)] = out.result.score;
            (void)ch;
        }

        for (const int32_t seed_a : {-40, truth15 - 6, truth15 - 2, truth15 + 4, 40}) {
            search::SearchEngine eng(16);
            auto s = eng.searcher({}, search::no_stop(), 15);
            s.end_mpc_stage = 0;
            std::array<search::RootMoveBounds, search::MAX_MOVES> bounds{};
            std::vector<int32_t> rm_local(rm.begin(), rm.end());
            search::Best best{rm_local[0], 0, ScoreKind::None, 0};
#if STELLO_ABORT_EXCEPTIONS
            const auto r = s.solve_root(b15, p15, seed_a, seed_a + 4, ScoreKind::Exact, rm_local, best, &bounds);
#else
            const auto boxed = s.solve_root(b15, p15, seed_a, seed_a + 4, ScoreKind::Exact, rm_local, best, &bounds);
            STELLO_CHECK(boxed.is_ok());
            const auto r = boxed.value;
#endif
            if (r.score > seed_a && r.score < seed_a + 4) {
                STELLO_CHECK_EQ(r.score, truth15);
            } else if (r.score <= seed_a) {
                STELLO_CHECK(truth15 <= seed_a);
            } else {
                STELLO_CHECK(truth15 >= seed_a + 4);
            }
            for (const int32_t sq : rm) {
                const auto& iv = bounds[static_cast<size_t>(sq)];
                const int32_t tv = child_truth[static_cast<size_t>(sq)];
                STELLO_CHECK(iv.lo <= tv);
                STELLO_CHECK(tv <= iv.hi);
                if (iv.has_witness) {
                    STELLO_CHECK(iv.lo > -64 || tv == -64);
                }
            }
            if (const auto re = s.endgame_table->get_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15)) {
                STELLO_CHECK_EQ(re->selectivity, search::SEL_EXACT);
                STELLO_CHECK(static_cast<int32_t>(re->lower) <= truth15);
                STELLO_CHECK(truth15 <= static_cast<int32_t>(re->upper));
            }
        }
    }

    // 6. TT higher-level replacement non-import invariant (table.cpp:136) + SP04 Item 3 deferred reply scoring
    //    soundness and cross-tier (Portable/V3/V4) parity across 16-17e cut-at-0, all-fail-low rescan, and pass children.
    {
        // (a) Higher-level SEL_EXACT write replacing a pre-existing selective stage-2 bound never imports the weaker side.
        {
            search::TranspositionTable tt_rep(10);
            tt_rep.store_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15, search::Bound::Lower, 40, 0, 15, 0, /*selectivity=*/2);
            STELLO_CHECK_EQ(tt_rep.get_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15)->selectivity, uint8_t{2});
            tt_rep.store_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15, search::Bound::Upper, truth15, nonpass_mv, 15, 0, search::SEL_EXACT);
            const auto rep = tt_rep.get_at_root(own15, opp15, search::ENDGAME_TT_TAG, 15);
            STELLO_CHECK(rep.has_value());
            STELLO_CHECK_EQ(rep->selectivity, search::SEL_EXACT);
            STELLO_CHECK_EQ(rep->lower, search::TT_SCORE_MIN);
            STELLO_CHECK_EQ(static_cast<int32_t>(rep->upper), truth15);
        }

        // (b) SP04 Item 3 deferred reply scoring at 16-17e: verify exact child-by-child truth, TT bound & legal witness,
        //     and 3-tier (Portable/V3/V4) node-for-node parity across cut-at-0, fail-after-rescan, and all-fail-low windows.
        const auto rpos = load_bench_file("endgame-random.txt");
        size_t checked16 = 0;
        for (const auto& bp : rpos) {
            const uint32_t emp = bp.board.empty_count();
            if (emp < 16 || emp > 17) {
                continue;
            }
            const uint64_t lm = bp.board.legal_moves(bp.player);
            if (std::popcount(lm) < 4) {
                continue;
            }
            const uint64_t own = bp.board.discs(bp.player);
            const uint64_t opp = bp.board.discs(opponent(bp.player));

            // Independent child-by-child 15-16e nonselective truth
            int32_t indep_truth = -64;
            for (uint64_t m = lm; m != 0; m &= (m - 1ULL)) {
                const uint32_t sq = static_cast<uint32_t>(std::countr_zero(m));
                const Board ch = bp.board.play_unchecked(bp.player, sq);
                const int32_t ct = search::SearchEngine(16, non_sel).search_simple(ch, opponent(bp.player), SearchLimits::solve()).score;
                indep_truth = (std::max)(indep_truth, -ct);
            }

            for (const int32_t probe_a : {indep_truth - 4, indep_truth - 2, indep_truth, indep_truth + 4}) {
                search::SearchEngine eng(16, non_sel);
                auto s = eng.searcher({}, search::no_stop(), emp);
                s.end_mpc_stage = 0;
#if STELLO_ABORT_EXCEPTIONS
                const int32_t sc = s.end_deep(own, opp, probe_a, static_cast<int32_t>(emp), false, lm);
#else
                const auto bx = s.end_deep(own, opp, probe_a, static_cast<int32_t>(emp), false, lm);
                STELLO_CHECK(bx.is_ok());
                const int32_t sc = bx.value;
#endif
                if (probe_a < indep_truth) {
                    STELLO_CHECK(sc > probe_a);
                    STELLO_CHECK(sc <= indep_truth);
                } else {
                    STELLO_CHECK(sc <= probe_a);
                    STELLO_CHECK(indep_truth <= sc);
                }
                const auto tte = eng.table().get_at_root(own, opp, search::ENDGAME_TT_TAG, emp);
                STELLO_CHECK(tte.has_value());
                STELLO_CHECK_EQ(tte->selectivity, search::SEL_EXACT);
                STELLO_CHECK(static_cast<int32_t>(tte->lower) <= indep_truth);
                STELLO_CHECK(indep_truth <= static_cast<int32_t>(tte->upper));
            }

            // Cross-tier (Portable / V3 / V4) exact 7-field parity on Solve
            struct ResetTier {
                ~ResetTier() { cpu::set_forced_tier(std::nullopt); }
            } reset_tier;
            SearchResult ref_res{};
            bool have_ref = false;
            for (const cpu::CpuTier tier : {cpu::CpuTier::Portable, cpu::CpuTier::V3, cpu::CpuTier::V4}) {
                if (!cpu::set_forced_tier(tier)) {
                    continue;
                }
                const auto r = search::SearchEngine(16).search_simple(bp.board, bp.player, SearchLimits::solve());
                STELLO_CHECK_EQ(r.score, indep_truth);
                STELLO_CHECK(r.kind == ScoreKind::Exact);
                if (!have_ref) {
                    ref_res = r;
                    have_ref = true;
                } else {
                    STELLO_CHECK(r.mv == ref_res.mv);
                    STELLO_CHECK_EQ(r.nodes, ref_res.nodes);
                    STELLO_CHECK_EQ(r.evaluations, ref_res.evaluations);
                }
            }
            if (++checked16 >= 4) {
                break;
            }
        }
        STELLO_CHECK_EQ(checked16, size_t{4});
    }
}

STELLO_TEST(phase7_sp04_gate_eg7_interruptions_only_moves_and_retry_invariants) {
    SearchOptions non_sel{};
    non_sel.selective = false;

    // 1. Restricted only_moves, empty intersection, forced single-move root, and FixedDepth reuse bypass.
    {
        const auto rpos = load_bench_file("endgame-random.txt");
        Board b = Board::initial();
        Player p = Player::Black;
        for (const auto& bp : rpos) {
            if (bp.board.empty_count() == 16 && std::popcount(bp.board.legal_moves(bp.player)) >= 4) {
                b = bp.board;
                p = bp.player;
                break;
            }
        }
        const uint64_t lm = b.legal_moves(p);
        STELLO_CHECK(std::popcount(lm) >= 4);

        // Compute exact truth of every legal move independently
        int32_t best_all = -64;
        int32_t best_sq = -1;
        std::array<int32_t, 64> mv_val{};
        mv_val.fill(-128);
        for (uint64_t m = lm; m != 0; m &= (m - 1ULL)) {
            const uint32_t sq = static_cast<uint32_t>(std::countr_zero(m));
            const Board ch = b.play_unchecked(p, sq);
            const int32_t v = -search::SearchEngine(16, non_sel).search_simple(ch, opponent(p), SearchLimits::solve()).score;
            mv_val[sq] = v;
            if (v > best_all) {
                best_all = v;
                best_sq = static_cast<int32_t>(sq);
            }
        }

        // Empty intersection returns NoLegalOnlyMove
        {
            search::SearchEngine eng(14);
            const uint64_t occupied = b.discs(Player::Black) | b.discs(Player::White);
            const auto out = eng.search(b, p, SearchLimits::solve(), {}, search::no_stop(), occupied);
            STELLO_CHECK(!out.ok);
            STELLO_CHECK(out.error == search::SearchError::NoLegalOnlyMove);
        }

        // Warm engine solved unrestricted first -> now restricted only_moves excluding ALL moves achieving best_all
        // must bypass warm 2-entry root reuse, find the true restricted optimum, AND NOT corrupt the unrestricted root upper!
        uint64_t sub_mask = 0;
        int32_t best_sub = -64;
        for (uint64_t m = lm; m != 0; m &= (m - 1ULL)) {
            const uint32_t sq = static_cast<uint32_t>(std::countr_zero(m));
            if (mv_val[sq] < best_all) {
                sub_mask |= (uint64_t{1} << sq);
                best_sub = (std::max)(best_sub, mv_val[sq]);
            }
        }
        if (sub_mask != 0) {
            search::SearchEngine eng(16);
            const auto full1 = eng.search_simple(b, p, SearchLimits::solve());
            STELLO_CHECK_EQ(full1.score, best_all);
            // Warm unrestricted repeat hits 1-node reuse
            const auto full2 = eng.search_simple(b, p, SearchLimits::solve());
            STELLO_CHECK_EQ(full2.nodes, uint64_t{1});
            STELLO_CHECK_EQ(full2.score, best_all);

            // FixedDepth on the warm table MUST bypass 1-node root reuse
            const auto fd = eng.search_simple(b, p, SearchLimits::fixed_depth(4));
            STELLO_CHECK(fd.nodes > 1);
            STELLO_CHECK(fd.kind == ScoreKind::Heuristic);

            // Restricted only_moves on the warm table MUST bypass 1-node reuse and return best_sub
            const auto sub_out = eng.search(b, p, SearchLimits::solve(), {}, search::no_stop(), sub_mask);
            STELLO_CHECK(sub_out.ok);
            STELLO_CHECK(sub_out.result.nodes > 1);
            STELLO_CHECK_EQ(sub_out.result.score, best_sub);
            STELLO_CHECK(((uint64_t{1} << sub_out.result.mv.square->index()) & sub_mask) != 0ULL);
            STELLO_CHECK_EQ(mv_val[sub_out.result.mv.square->index()], best_sub);

            // Even a single allowed move via only_moves in TimePerMove must search (not return 0-node forced shortcut!)
            const uint32_t one_sq = static_cast<uint32_t>(std::countr_zero(sub_mask));
            const auto one_out = eng.search(b, p, SearchLimits::time_per_move_ms(200), {}, search::no_stop(), uint64_t{1} << one_sq);
            STELLO_CHECK(one_out.ok);
            STELLO_CHECK(one_out.result.nodes > 0);
            STELLO_CHECK_EQ(one_out.result.mv.square->index(), one_sq);
        }
        (void)best_sq;
    }

    // 2. Deterministic interruptions (Move Now, deadline, Cancel, throwing callback) across 1t and 4t endgame
    //    preparation, WLD, Exact, and retries: Cancel returns no move; throwing callback propagates cleanly and leaves
    //    engine reusable; stopped Exact preserves WLD and restores end_mpc_stage == 0 & probcut_level == 0.
    {
        const auto ffo = load_bench_file("ffo-40-59.txt");
        STELLO_CHECK(!ffo.empty());
        const Board b20 = ffo[0].board; // FFO #40 (20e)
        const Player p20 = ffo[0].player;
        const int32_t truth20 = search::SearchEngine(16, non_sel).search_simple(b20, p20, SearchLimits::solve()).score;

        for (const uint32_t th : {uint32_t{1}, uint32_t{4}}) {
            const SearchLimits lim_solve = *SearchLimits::solve().with_threads(th);

            // (a) Cancel mid-search returns !ok && SearchError::Cancelled (never a partial move)
            {
                search::SearchEngine eng(16);
                search::SearchSignals sig;
                size_t cb_cnt = 0;
                const auto out = eng.search(
                    b20, p20, lim_solve,
                    [&](const SearchInfo&) {
                        if (++cb_cnt == 2) {
                            sig.cancel();
                        }
                    },
                    sig);
                STELLO_CHECK(!out.ok);
                STELLO_CHECK(out.error == search::SearchError::Cancelled);

                // Engine remains clean and exact on immediate retained follow-up search!
                sig.reset();
                const auto clean = eng.search(b20, p20, lim_solve, {}, sig);
                STELLO_CHECK(clean.ok);
                STELLO_CHECK(clean.result.kind == ScoreKind::Exact);
                STELLO_CHECK_EQ(clean.result.score, truth20);
            }

            // (b) Move Now during selective preparation vs post-WLD Exact: never promotes selective/incomplete to Exact!
            for (const size_t trigger_cb : {size_t{1}, size_t{3}, size_t{5}}) {
                search::SearchEngine eng(16);
                search::SearchSignals sig;
                size_t cb_cnt = 0;
                bool saw_wld = false;
                const auto out = eng.search(
                    b20, p20, *SearchLimits::time_per_move_ms(60000).with_threads(th),
                    [&](const SearchInfo& info) {
                        if (info.kind == ScoreKind::WinLossDraw) {
                            saw_wld = true;
                        }
                        if (++cb_cnt == trigger_cb) {
                            sig.move_now();
                        }
                    },
                    sig);
                STELLO_CHECK(out.ok);
                STELLO_CHECK(out.result.mv.square.has_value());
                STELLO_CHECK((b20.legal_moves(p20) & (uint64_t{1} << out.result.mv.square->index())) != 0ULL);
                if (out.result.kind == ScoreKind::Exact) {
                    STELLO_CHECK_EQ(out.result.score, truth20);
                } else if (out.result.kind == ScoreKind::WinLossDraw) {
                    STELLO_CHECK((truth20 > 0 && out.result.score > 0)
                              || (truth20 == 0 && out.result.score == 0)
                              || (truth20 < 0 && out.result.score < 0));
                } else if (saw_wld && truth20 != 0) {
                    // Once WLD win/loss was independently reported, stopped Exact must preserve WinLossDraw!
                    STELLO_CHECK(out.result.kind == ScoreKind::WinLossDraw);
                }

                // Verify stage & probcut_level state on main searcher is clean (0)
                auto s_check = eng.searcher({}, search::no_stop(), b20.empty_count());
                STELLO_CHECK_EQ(s_check.end_mpc_stage, 0);
                STELLO_CHECK_EQ(s_check.probcut_level, uint8_t{0});
            }

            // (c) Throwing progress callback unwinds cleanly without std::terminate and leaves engine reusable
            {
                search::SearchEngine eng(16);
                bool caught = false;
                size_t cb_cnt = 0;
                try {
                    (void)eng.search(
                        b20, p20, lim_solve,
                        [&](const SearchInfo&) {
                            if (++cb_cnt == 3) {
                                throw std::runtime_error("sp04_callback_boom");
                            }
                        },
                        search::no_stop());
                } catch (const std::runtime_error& ex) {
                    caught = (std::string_view(ex.what()) == "sp04_callback_boom");
                }
                STELLO_CHECK(caught);
                const auto after = eng.search_simple(b20, p20, lim_solve);
                STELLO_CHECK(after.kind == ScoreKind::Exact);
                STELLO_CHECK_EQ(after.score, truth20);
            }
        }
    }
}

STELLO_TEST(ctl01_capture_sha256_and_validation) {
    // NIST FIPS 180-4 test vectors for SHA-256.
    {
        const std::string_view empty = "";
        STELLO_CHECK_EQ(
            cli::sha256_hex(std::span<const uint8_t>(reinterpret_cast<const uint8_t*>(empty.data()), empty.size())),
            std::string("E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855"));
        const std::string_view abc = "abc";
        STELLO_CHECK_EQ(
            cli::sha256_hex(std::span<const uint8_t>(reinterpret_cast<const uint8_t*>(abc.data()), abc.size())),
            std::string("BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD"));
    }

    // Fail-closed argument validation (none of these mutate forced CPU tier).
    std::string err;
    {
        const std::array<std::string_view, 4> missing_cpu = {"--eval-mode", "embedded", "--out", "x.json"};
        STELLO_CHECK(cli::cmd_capture(missing_cpu, err) != 0);
        STELLO_CHECK(!err.empty());
    }
    {
        const std::array<std::string_view, 6> auto_cpu = {"--cpu", "auto", "--eval-mode", "embedded", "--out", "x.json"};
        STELLO_CHECK(cli::cmd_capture(auto_cpu, err) != 0);
        STELLO_CHECK(!err.empty());
    }
    {
        const std::array<std::string_view, 8> eval_default = {
            "--cpu", "portable", "--eval-mode", "file", "--eval", "default", "--out", "x.json"
        };
        STELLO_CHECK(cli::cmd_capture(eval_default, err) != 0);
        STELLO_CHECK(err.find("default") != std::string::npos);
    }
    {
        const std::array<std::string_view, 6> missing_eval = {
            "--cpu", "portable", "--eval-mode", "file", "--out", "x.json"
        };
        STELLO_CHECK(cli::cmd_capture(missing_eval, err) != 0);
    }
    {
        const std::array<std::string_view, 8> forbidden_eval = {
            "--cpu", "portable", "--eval-mode", "embedded", "--eval", "foo.bin", "--out", "x.json"
        };
        STELLO_CHECK(cli::cmd_capture(forbidden_eval, err) != 0);
    }
}

} // namespace stello::tests
