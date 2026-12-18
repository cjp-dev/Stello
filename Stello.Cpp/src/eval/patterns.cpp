#include "eval/patterns.hpp"

#include "core/compiler.hpp"
#include "core/cpu.hpp"
#include "core/square.hpp"
#include "eval/symmetry.hpp"

#include <algorithm>
#include <bit>
#include <cassert>
#include <map>
#include <unordered_set>

#ifdef __wasm_simd128__
#include <wasm_simd128.h>
#endif

namespace stello::eval {
namespace {

constexpr uint64_t kDiagonalMultiplier = 0x0101'0101'0101'0101ULL;

constexpr uint32_t row_of(uint32_t s) noexcept { return s >> 3; }
constexpr uint32_t column_of(uint32_t s) noexcept { return s & 7U; }

constexpr int32_t center_dist2(uint32_t s) noexcept {
    const int32_t dr = 2 * static_cast<int32_t>(row_of(s)) - 7;
    const int32_t dc = 2 * static_cast<int32_t>(column_of(s)) - 7;
    return dr * dr + dc * dc;
}

constexpr uint32_t pow3(uint32_t exp) noexcept {
    uint32_t p = 1;
    for (uint32_t i = 0; i < exp; ++i) p *= 3U;
    return p;
}

std::vector<PatternShape::Part> make_parts(std::span<const uint32_t> squares) {
    const uint32_t first = squares[0];
    bool same_row = true;
    bool anti_diag = true;
    bool diag = true;
    for (uint32_t s : squares) {
        if (row_of(s) != row_of(first)) same_row = false;
        if (column_of(s) + row_of(s) != column_of(first) + row_of(first)) anti_diag = false;
        if (static_cast<int32_t>(column_of(s)) - static_cast<int32_t>(row_of(s)) !=
            static_cast<int32_t>(column_of(first)) - static_cast<int32_t>(row_of(first))) {
            diag = false;
        }
    }

    std::vector<std::vector<uint32_t>> groups;
    if (!same_row && (anti_diag || diag)) {
        groups.emplace_back(squares.begin(), squares.end());
    } else {
        for (uint32_t sq : squares) {
            auto it = std::find_if(groups.begin(), groups.end(), [&](const auto& g) {
                return row_of(g[0]) == row_of(sq);
            });
            if (it != groups.end()) {
                it->push_back(sq);
            } else {
                groups.push_back({sq});
            }
        }
    }

    std::vector<PatternShape::Part> parts;
    parts.reserve(groups.size());
    for (const auto& group : groups) {
        const bool is_row = std::all_of(group.begin(), group.end(), [&](uint32_t s) {
            return row_of(s) == row_of(group[0]);
        });
        uint64_t mask = 0;
        for (uint32_t s : group) mask |= (uint64_t{1} << s);

        PatternShape::Part part{};
        part.mask = mask;
        part.multiplier = is_row ? 1ULL : kDiagonalMultiplier;
        part.shift = is_row ? (8U * row_of(group[0])) : 56U;

#ifndef NDEBUG
        std::vector<uint32_t> bit_of;
        std::unordered_set<uint32_t> distinct_bits;
        bit_of.reserve(group.size());
        for (uint32_t sq : group) {
            const size_t value = part.extract(uint64_t{1} << sq);
            assert(std::popcount(value) == 1);
            const uint32_t bit = static_cast<uint32_t>(std::countr_zero(value));
            bit_of.push_back(bit);
            distinct_bits.insert(bit);
        }
        assert(distinct_bits.size() == bit_of.size());
#endif

        const uint32_t limit = uint32_t{1} << group.size();
        for (uint32_t subset = 0; subset < limit; ++subset) {
            uint64_t discs = 0;
#ifndef NDEBUG
            size_t expected = 0;
#endif
            uint32_t digits = 0;
            for (size_t i = 0; i < group.size(); ++i) {
                if ((subset & (uint32_t{1} << i)) != 0) {
                    const uint32_t sq = group[i];
                    discs |= uint64_t{1} << sq;
#ifndef NDEBUG
                    expected |= size_t{1} << bit_of[i];
#endif
                    const auto pos_it = std::find(squares.begin(), squares.end(), sq);
                    const uint32_t position = static_cast<uint32_t>(pos_it - squares.begin());
                    digits += pow3(position);
                }
            }
            const size_t extracted = part.extract(discs);
            assert(extracted == expected);
            part.digits[extracted] = static_cast<uint16_t>(digits);
        }
        parts.push_back(part);
    }

    return parts;
}

std::vector<size_t> find_placements(std::span<const uint32_t> squares) {
    std::unordered_set<uint64_t> seen;
    std::vector<size_t> placements;
    for (size_t sym = 0; sym < symmetry::COUNT; ++sym) {
        uint64_t covered = 0;
        for (uint32_t sq = 0; sq < 64; ++sq) {
            const uint32_t mapped = symmetry::map_square(sq, sym);
            if (std::find(squares.begin(), squares.end(), mapped) != squares.end()) {
                covered |= uint64_t{1} << sq;
            }
        }
        if (seen.insert(covered).second) {
            placements.push_back(sym);
        }
    }
    return placements;
}

void make_fold(
    std::span<const uint32_t> squares,
    size_t size,
    std::vector<uint32_t>& fold_out,
    std::vector<uint32_t>& reps_out
) {
    std::vector<std::vector<size_t>> permutations;
    for (size_t sym = 1; sym < symmetry::COUNT; ++sym) {
        std::vector<size_t> mapped;
        bool valid = true;
        for (uint32_t sq : squares) {
            const uint32_t target = symmetry::map_square(sq, sym);
            const auto it = std::find(squares.begin(), squares.end(), target);
            if (it == squares.end()) {
                valid = false;
                break;
            }
            mapped.push_back(static_cast<size_t>(it - squares.begin()));
        }
        if (valid) {
            permutations.push_back(std::move(mapped));
        }
    }

    fold_out.resize(size);
    std::vector<size_t> digits(squares.size());
    for (size_t index = 0; index < size; ++index) {
        size_t rest = index;
        for (size_t i = 0; i < squares.size(); ++i) {
            digits[i] = rest % 3U;
            rest /= 3U;
        }

        size_t smallest = index;
        for (const auto& perm : permutations) {
            size_t other = 0;
            size_t power = 1;
            for (size_t i = 0; i < squares.size(); ++i) {
                const auto from_it = std::find(perm.begin(), perm.end(), i);
                const size_t from = static_cast<size_t>(from_it - perm.begin());
                other += digits[from] * power;
                power *= 3U;
            }
            if (other < smallest) {
                smallest = other;
            }
        }
        fold_out[index] = static_cast<uint32_t>(smallest);
    }

    reps_out.clear();
    for (size_t i = 0; i < size; ++i) {
        if (fold_out[i] == i) {
            reps_out.push_back(static_cast<uint32_t>(i));
        }
    }
}

std::vector<std::vector<uint32_t>> direct_groups(std::span<const uint32_t> original) {
    std::vector<std::vector<uint32_t>> across;
    for (uint32_t sq : original) {
        auto it = std::find_if(across.begin(), across.end(), [&](const auto& g) {
            return std::all_of(g.begin(), g.end(), [&](uint32_t s) { return column_of(s) != column_of(sq); });
        });
        if (it != across.end()) {
            it->push_back(sq);
        } else {
            across.push_back({sq});
        }
    }

    std::vector<std::vector<uint32_t>> columns;
    for (uint32_t sq : original) {
        auto it = std::find_if(columns.begin(), columns.end(), [&](const auto& g) {
            return column_of(g[0]) == column_of(sq);
        });
        if (it != columns.end()) {
            it->push_back(sq);
        } else {
            columns.push_back({sq});
        }
    }

    return columns.size() < across.size() ? columns : across;
}

void line_extraction(std::span<const uint32_t> group, uint64_t& mask_out, uint64_t& mult_out, uint32_t& shift_out) {
    uint64_t mask = 0;
    for (uint32_t sq : group) mask |= (uint64_t{1} << sq);

    const uint32_t first = group[0];
    const bool same_col = group.size() > 1 && std::all_of(group.begin(), group.end(), [&](uint32_t s) {
        return column_of(s) == column_of(first);
    });
    const bool same_row = std::all_of(group.begin(), group.end(), [&](uint32_t s) {
        return row_of(s) == row_of(first);
    });

    uint64_t mult = kDiagonalMultiplier;
    uint32_t shift = 56;
    if (same_col) {
        const uint32_t c = column_of(first);
        mult = 0;
        for (uint32_t r = 0; r < 8; ++r) {
            mult |= uint64_t{1} << (56U - c - 7U * r);
        }
        shift = 56;
    } else if (same_row) {
        mult = 1;
        shift = 8U * row_of(first);
    }

#ifndef NDEBUG
    const auto extract = [&](uint64_t discs) noexcept {
        return (((discs & mask) * mult) >> shift) & 0xFFULL;
    };

    std::vector<uint64_t> bits;
    bits.reserve(group.size());
    for (uint32_t sq : group) {
        const uint64_t b = extract(uint64_t{1} << sq);
        assert(std::popcount(b) == 1);
        bits.push_back(b);
    }

    const uint32_t subsets = uint32_t{1} << group.size();
    for (uint32_t subset = 0; subset < subsets; ++subset) {
        uint64_t discs = 0;
        uint64_t expected = 0;
        for (size_t i = 0; i < group.size(); ++i) {
            if ((subset & (uint32_t{1} << i)) != 0) {
                discs |= uint64_t{1} << group[i];
                expected |= bits[i];
            }
        }
        assert(extract(discs) == expected);
    }
#endif

    mask_out = mask;
    mult_out = mult;
    shift_out = shift;
}

PatternShape shape_from_text(std::string name, std::string_view text) {
    std::vector<uint32_t> squares;
    size_t pos = 0;
    while (pos < text.size()) {
        while (pos < text.size() && text[pos] == ' ') ++pos;
        if (pos >= text.size()) break;
        size_t end = pos;
        while (end < text.size() && text[end] != ' ') ++end;
        const auto sq = Square::parse(text.substr(pos, end - pos));
        assert(sq.has_value());
        squares.push_back(sq->index());
        pos = end;
    }
    return PatternShape(std::move(name), squares);
}

std::vector<PatternShape> classic11_shapes() {
    std::vector<PatternShape> shapes;
    shapes.push_back(PatternShape("row2", std::array<uint32_t, 8>{8, 9, 10, 11, 12, 13, 14, 15}));
    shapes.push_back(PatternShape("row3", std::array<uint32_t, 8>{16, 17, 18, 19, 20, 21, 22, 23}));
    shapes.push_back(PatternShape("row4", std::array<uint32_t, 8>{24, 25, 26, 27, 28, 29, 30, 31}));
    shapes.push_back(PatternShape("diagonal4", std::array<uint32_t, 4>{3, 10, 17, 24}));
    shapes.push_back(PatternShape("diagonal5", std::array<uint32_t, 5>{4, 11, 18, 25, 32}));
    shapes.push_back(PatternShape("diagonal6", std::array<uint32_t, 6>{5, 12, 19, 26, 33, 40}));
    shapes.push_back(PatternShape("diagonal7", std::array<uint32_t, 7>{6, 13, 20, 27, 34, 41, 48}));
    shapes.push_back(PatternShape("diagonal8", std::array<uint32_t, 8>{7, 14, 21, 28, 35, 42, 49, 56}));
    shapes.push_back(PatternShape("edge+2x", std::array<uint32_t, 10>{0, 1, 2, 3, 4, 5, 6, 7, 9, 14}));
    shapes.push_back(PatternShape("corner2x5", std::array<uint32_t, 10>{0, 1, 2, 3, 4, 8, 9, 10, 11, 12}));
    shapes.push_back(PatternShape("corner3x3", std::array<uint32_t, 9>{0, 1, 2, 8, 9, 10, 16, 17, 18}));
    return shapes;
}

} // namespace

PatternShape::PatternShape(std::string name, std::span<const uint32_t> squares)
    : name_(std::move(name)), squares_(squares.begin(), squares.end()) {
    assert(squares_.size() <= 10);
    std::unordered_set<uint32_t> distinct(squares_.begin(), squares_.end());
    assert(distinct.size() == squares_.size());
    assert(std::all_of(squares_.begin(), squares_.end(), [](uint32_t s) { return s < 64U; }));

    size_ = pow3(static_cast<uint32_t>(squares_.size()));
    make_fold(squares_, size_, fold_, representatives_);
    swap12_.resize(size_);
    for (size_t index = 0; index < size_; ++index) {
        size_t rest = index;
        uint32_t swapped = 0;
        uint32_t power = 1U;
        for (size_t i = 0; i < squares_.size(); ++i) {
            const size_t d = rest % 3U;
            rest /= 3U;
            if (d != 0) {
                swapped += static_cast<uint32_t>((3U - d) * power);
            }
            power *= 3U;
        }
        swap12_[index] = swapped;
    }
    parts_ = make_parts(squares_);
    placements_ = find_placements(squares_);

    perm_squares_ = squares_;
    std::stable_sort(perm_squares_.begin(), perm_squares_.end(), [](uint32_t a, uint32_t b) {
        return center_dist2(a) < center_dist2(b);
    });
    std::vector<uint32_t> perm_pow(squares_.size(), 0);
    for (size_t i = 0; i < squares_.size(); ++i) {
        const auto it = std::find(perm_squares_.begin(), perm_squares_.end(), squares_[i]);
        assert(it != perm_squares_.end());
        perm_pow[i] = pow3(static_cast<uint32_t>(it - perm_squares_.begin()));
    }
    perm_raw_to_packed_.resize(size_);
    for (size_t index = 0; index < size_; ++index) {
        size_t rest = index;
        uint32_t packed = 0;
        for (size_t i = 0; i < squares_.size(); ++i) {
            const uint32_t d = static_cast<uint32_t>(rest % 3U);
            rest /= 3U;
            packed += d * perm_pow[i];
        }
        perm_raw_to_packed_[index] = packed;
    }
}

uint32_t PatternShape::index(uint64_t own, uint64_t opponent) const noexcept {
    uint32_t sum = 0;
    for (const auto& part : parts_) {
        sum += part.index(own, opponent);
    }
    return sum;
}

uint32_t PatternShape::slow_index(uint64_t own, uint64_t opponent) const noexcept {
    uint32_t idx = 0;
    uint32_t power = 1;
    for (uint32_t sq : squares_) {
        const uint64_t bit = uint64_t{1} << sq;
        if ((own & bit) != 0) {
            idx += power;
        } else if ((opponent & bit) != 0) {
            idx += 2U * power;
        }
        power *= 3U;
    }
    return idx;
}

namespace detail {

Direct Direct::build(
    std::span<const PatternShape> shapes,
    std::span<const Feature> features,
    bool use_permuted
) {
    Direct direct;
    std::map<std::vector<uint16_t>, uint32_t> digit_tables;
    std::map<std::vector<uint16_t>, uint32_t> pext_tables;

    const auto share = [](std::vector<uint16_t>& pool,
                          std::map<std::vector<uint16_t>, uint32_t>& tables,
                          std::vector<uint16_t> table) -> uint32_t {
        auto it = tables.find(table);
        if (it != tables.end()) {
            return it->second;
        }
        const uint32_t start = static_cast<uint32_t>(pool.size());
        pool.insert(pool.end(), table.begin(), table.end());
        tables.emplace(std::move(table), start);
        return start;
    };

    for (const auto& feature : features) {
        const auto& shape = shapes[feature.shape];
        const auto shape_squares = use_permuted ? shape.perm_squares() : shape.squares();

        std::vector<uint32_t> original;
        original.reserve(shape_squares.size());
        for (uint32_t target : shape_squares) {
            uint32_t found = 64;
            for (uint32_t q = 0; q < 64; ++q) {
                if (symmetry::map_square(q, feature.symmetry) == target) {
                    found = q;
                    break;
                }
            }
            assert(found < 64);
            original.push_back(found);
        }

        const auto power_of = [&](uint32_t sq) -> uint16_t {
            const auto it = std::find(original.begin(), original.end(), sq);
            return static_cast<uint16_t>(pow3(static_cast<uint32_t>(it - original.begin())));
        };

        auto groups = direct_groups(original);
        size_t at = direct.groups_.size();
        for (size_t i = 0; i < direct.groups_.size(); ++i) {
            if (direct.groups_[i].count == groups.size()) {
                at = i;
                break;
            }
        }
        if (at == direct.groups_.size()) {
            direct.groups_.push_back(PartGroup{groups.size(), {}, {}});
        }
        direct.groups_[at].offsets.push_back(feature.offset);

        for (const auto& group : groups) {
            uint64_t mask = 0, multiplier = 0;
            uint32_t shift = 0;
            line_extraction(group, mask, multiplier, shift);

            std::vector<uint16_t> table(256, 0);
            const uint32_t subsets = uint32_t{1} << group.size();
            for (uint32_t subset = 0; subset < subsets; ++subset) {
                uint64_t discs = 0;
                uint16_t digits = 0;
                for (size_t i = 0; i < group.size(); ++i) {
                    if ((subset & (uint32_t{1} << i)) != 0) {
                        const uint32_t sq = group[i];
                        discs |= uint64_t{1} << sq;
                        digits = static_cast<uint16_t>(digits + power_of(sq));
                    }
                }
                const size_t extracted = static_cast<size_t>((((discs & mask) * multiplier) >> shift) & 0xFFULL);
                table[extracted] = digits;
            }

            const uint32_t table_offset = share(direct.digits_, digit_tables, std::move(table));
            direct.groups_[at].parts.push_back(DirectPart{mask, multiplier, shift, table_offset});
        }

        // BMI2 pext table: bit k of the extracted mask is the k-th lowest square.
        uint64_t pext_mask = 0;
        for (uint32_t q : original) pext_mask |= (uint64_t{1} << q);
        std::vector<uint32_t> sorted = original;
        std::sort(sorted.begin(), sorted.end());
        const size_t table_len = size_t{1} << sorted.size();
        std::vector<uint16_t> ptable(table_len, 0);
        for (size_t bits = 0; bits < table_len; ++bits) {
            uint16_t sum = 0;
            for (size_t k = 0; k < sorted.size(); ++k) {
                if ((bits & (size_t{1} << k)) != 0) {
                    sum = static_cast<uint16_t>(sum + power_of(sorted[k]));
                }
            }
            ptable[bits] = sum;
        }
        const uint32_t pext_table_offset = share(direct.pext_tables_, pext_tables, std::move(ptable));
        direct.pext_.push_back(PextFeature{pext_mask, pext_table_offset, feature.offset});
    }

    return direct;
}

STELLO_FORCEINLINE uint32_t Direct::part_digits(const DirectPart& part, uint64_t own, uint64_t opponent) const noexcept {
    const uint64_t own_byte = (((own & part.mask) * part.multiplier) >> part.shift) & 0xFFULL;
    const uint64_t opp_byte = (((opponent & part.mask) * part.multiplier) >> part.shift) & 0xFFULL;
    const uint16_t* tbl = digits_.data() + part.table;
    return static_cast<uint32_t>(tbl[own_byte]) + 2U * static_cast<uint32_t>(tbl[opp_byte]);
}

template <size_t N>
STELLO_FORCEINLINE int32_t Direct::sum_group(
    const PartGroup& group,
    uint64_t own,
    uint64_t opponent,
    const int16_t* weights
) const noexcept {
    int32_t sum = 0;
    const size_t n_features = group.offsets.size();
    const DirectPart* p = group.parts.data();
    const uint32_t* offsets = group.offsets.data();
    for (size_t f = 0; f < n_features; ++f) {
        uint32_t idx = offsets[f];
        for (size_t k = 0; k < N; ++k) {
            idx += part_digits(p[k], own, opponent);
        }
        p += N;
        sum += weights[idx];
    }
    return sum;
}

STELLO_NOINLINE int32_t Direct::sum_any(
    const PartGroup& group,
    uint64_t own,
    uint64_t opponent,
    const int16_t* weights
) const noexcept {
    int32_t sum = 0;
    const size_t n_features = group.offsets.size();
    const size_t cnt = group.count;
    for (size_t f = 0; f < n_features; ++f) {
        uint32_t idx = group.offsets[f];
        const size_t base = f * cnt;
        for (size_t k = 0; k < cnt; ++k) {
            idx += part_digits(group.parts[base + k], own, opponent);
        }
        sum += weights[idx];
    }
    return sum;
}

int32_t Direct::sum_portable(uint64_t own, uint64_t opponent, std::span<const int16_t> weights) const noexcept {
    return sum_portable(own, opponent, weights.data());
}

int32_t Direct::sum_portable(uint64_t own, uint64_t opponent, const int16_t* weights) const noexcept {
    int32_t sum = 0;
    for (const auto& group : groups_) {
        switch (group.count) {
            case 1: sum += sum_group<1>(group, own, opponent, weights); break;
            case 2: sum += sum_group<2>(group, own, opponent, weights); break;
            case 3: sum += sum_group<3>(group, own, opponent, weights); break;
            case 4: sum += sum_group<4>(group, own, opponent, weights); break;
            default: sum += sum_any(group, own, opponent, weights); break;
        }
    }
    return sum;
}

int32_t Direct::sum_portable_pair(
    uint64_t own,
    uint64_t opponent,
    const int32_t* pair_weights,
    bool odd_slot
) const noexcept {
    int32_t sum = 0;
    const auto add_part_group = [&](const PartGroup& group) noexcept {
        const size_t n_features = group.offsets.size();
        const size_t cnt = group.count;
        for (size_t f = 0; f < n_features; ++f) {
            uint32_t idx = group.offsets[f];
            const size_t base = f * cnt;
            for (size_t k = 0; k < cnt; ++k) {
                idx += part_digits(group.parts[base + k], own, opponent);
            }
            const int32_t packed = pair_weights[idx];
            sum += odd_slot ? static_cast<int16_t>(packed >> 16) : static_cast<int16_t>(static_cast<uint16_t>(packed));
        }
    };
    for (const auto& group : groups_) {
        add_part_group(group);
    }
    return sum;
}

} // namespace detail

PatternSet::PatternSet(std::string name, std::vector<PatternShape> shapes, bool permute_packed)
    : name_(std::move(name)), permute_packed_(permute_packed), shapes_(std::move(shapes)) {
    assert(!shapes_.empty());
    offsets_.assign(shapes_.size(), 0);
    for (size_t i = 1; i < shapes_.size(); ++i) {
        offsets_[i] = offsets_[i - 1] + shapes_[i - 1].size();
    }
    raw_size_ = offsets_.back() + shapes_.back().size();

    for (size_t i = 0; i < shapes_.size(); ++i) {
        const auto& shape = shapes_[i];
        const auto shape_parts = shape.parts();
        for (size_t sym : shape.placements()) {
            const size_t start = parts_.size();
            parts_.insert(parts_.end(), shape_parts.begin(), shape_parts.end());
            features_.push_back(detail::Feature{
                i,
                sym,
                static_cast<uint32_t>(offsets_[i]),
                start,
                parts_.size(),
            });
        }
    }

    for (const auto& f : features_) {
        symmetries_.push_back(f.symmetry);
    }
    std::sort(symmetries_.begin(), symmetries_.end());
    symmetries_.erase(std::unique(symmetries_.begin(), symmetries_.end()), symmetries_.end());

    direct_ = detail::Direct::build(shapes_, features_);

    assert(features_.size() <= MAX_PATTERN_FEATURES);
    pack_shape_order_.resize(shapes_.size());
    for (size_t s = 0; s < shapes_.size(); ++s) {
        pack_shape_order_[s] = s;
    }
    std::stable_sort(pack_shape_order_.begin(), pack_shape_order_.end(), [&](size_t a, size_t b) {
        return shapes_[a].size() < shapes_[b].size();
    });

    pack_shape_offsets_.assign(shapes_.size(), 0);
    std::vector<uint16_t> shape_sub_offset(shapes_.size(), 0);
    std::vector<detail::Feature> packed_features;
    packed_features.reserve(features_.size());

    uint32_t base_offset = 0;
    uint32_t bucket_span = 0;
    uint8_t slot_begin = 0;
    uint8_t slot_cursor = 0;
    for (size_t s : pack_shape_order_) {
        const size_t sz = shapes_[s].size();
        if (slot_cursor > slot_begin && bucket_span + sz > 65535U) {
            eval_buckets_.push_back(EvalBucket{slot_begin, static_cast<uint8_t>(slot_cursor - slot_begin), base_offset});
            base_offset += bucket_span;
            bucket_span = 0;
            slot_begin = slot_cursor;
        }
        pack_shape_offsets_[s] = base_offset + bucket_span;
        shape_sub_offset[s] = static_cast<uint16_t>(bucket_span);
        bucket_span += static_cast<uint32_t>(sz);

        for (const auto& feat : features_) {
            if (feat.shape == s) {
                detail::Feature pf = feat;
                pf.offset = static_cast<uint32_t>(pack_shape_offsets_[s]);
                packed_features.push_back(pf);
                slot_feature_offsets_[slot_cursor] = base_offset;
                ++slot_cursor;
            }
        }
    }
    if (slot_cursor > slot_begin) {
        eval_buckets_.push_back(EvalBucket{slot_begin, static_cast<uint8_t>(slot_cursor - slot_begin), base_offset});
    }
    assert(slot_cursor == features_.size());
    has_fixed_stello16_layout_ =
        (features_.size() == MAX_PATTERN_FEATURES) &&
        (slot_feature_offsets_ == FIXED_STELLO16_SLOT_OFFSETS);
    packed_direct_ = detail::Direct::build(shapes_, packed_features, permute_packed_);

    for (size_t slot = 0; slot < packed_features.size(); ++slot) {
        const auto& feat = packed_features[slot];
        const uint16_t sub = shape_sub_offset[feat.shape];
        const size_t sz = shapes_[feat.shape].size();
        initial_state_.features[slot] = sub;
        all_1_state_.features[slot] = static_cast<uint16_t>(sub + (sz - 1U) / 2U);
        all_2_state_.features[slot] = static_cast<uint16_t>(sub + (sz - 1U));

        const auto shape_squares = permute_packed_ ? shapes_[feat.shape].perm_squares() : shapes_[feat.shape].squares();
        uint32_t power = 1U;
        for (size_t pos = 0; pos < shape_squares.size(); ++pos) {
            const uint32_t target = shape_squares[pos];
            uint32_t original_sq = 64U;
            for (uint32_t q = 0; q < 64U; ++q) {
                if (symmetry::map_square(q, feat.symmetry) == target) {
                    original_sq = q;
                    break;
                }
            }
            assert(original_sq < 64U);
            assert(slot_deltas_[original_sq][slot] == 0);
            slot_deltas_[original_sq][slot] = static_cast<uint16_t>(power);
            power *= 3U;
        }
    }

    assert(packed_features.size() <= MAX_PATTERN_FEATURES);
    uint16_t sparse_pos = 0;
    for (uint32_t sq = 0; sq < 64U; ++sq) {
        slot_sparse_offsets_[sq] = sparse_pos;
        uint64_t mask = 0;
        for (size_t slot = 0; slot < packed_features.size(); ++slot) {
            const uint16_t d = slot_deltas_[sq][slot];
            if (d != 0) {
                slot_sparse_deltas_.push_back(SquareFeatureDelta{static_cast<uint16_t>(slot), d});
                mask |= (uint64_t{1} << slot);
                ++sparse_pos;
            }
        }
        slot_square_masks_[sq] = mask;
    }
    slot_sparse_offsets_[64] = sparse_pos;
}

const PatternSet& PatternSet::classic11() {
    static const PatternSet kSet("classic11", classic11_shapes());
    return kSet;
}

const PatternSet& PatternSet::plus15() {
    static const PatternSet kSet = [] {
        auto shapes = classic11_shapes();
        shapes.push_back(shape_from_text("triangle", "a1 b1 c1 d1 a2 b2 c2 a3 b3 a4"));
        shapes.push_back(shape_from_text("corner+block", "a1 c1 d1 e1 f1 h1 c2 d2 e2 f2"));
        shapes.push_back(shape_from_text("cross", "a1 b2 c3 d4 b1 c2 d3 a2 b3 c4"));
        shapes.push_back(shape_from_text("edge+y", "c2 a1 b1 c1 d1 e1 f1 g1 h1 f2"));
        return PatternSet("plus15", std::move(shapes));
    }();
    return kSet;
}

const PatternSet& PatternSet::egaroucid16() {
    static const PatternSet kSet = [] {
        std::vector<PatternShape> shapes;
        shapes.push_back(shape_from_text("hv2", "a2 b2 c2 d2 e2 f2 g2 h2"));
        shapes.push_back(shape_from_text("d6+2c+x", "b1 c1 d2 e3 g2 f4 g5 h6 h7"));
        shapes.push_back(shape_from_text("hv3", "a3 b3 c3 d3 e3 f3 g3 h3"));
        shapes.push_back(shape_from_text("d7+2corner", "a1 b1 c2 d3 e4 f5 g6 h7 h8"));
        shapes.push_back(shape_from_text("hv4", "a4 b4 c4 d4 e4 f4 g4 h4"));
        shapes.push_back(shape_from_text("corner9", "a1 b1 c1 a2 b2 c2 a3 b3 c3"));
        shapes.push_back(shape_from_text("d5+2x", "b2 d1 e2 f3 g4 h5 g7"));
        shapes.push_back(shape_from_text("d8+2c", "a1 b2 c3 d4 e5 f6 g7 h8 a2 b1"));
        shapes.push_back(shape_from_text("edge+2x", "b2 a1 b1 c1 d1 e1 f1 g1 h1 g2"));
        shapes.push_back(shape_from_text("triangle", "a1 b1 c1 d1 a2 b2 c2 a3 b3 a4"));
        shapes.push_back(shape_from_text("corner+block", "a1 c1 d1 e1 f1 h1 c2 d2 e2 f2"));
        shapes.push_back(shape_from_text("cross", "a1 b2 c3 d4 b1 c2 d3 a2 b3 c4"));
        shapes.push_back(shape_from_text("edge+y", "c2 a1 b1 c1 d1 e1 f1 g1 h1 f2"));
        shapes.push_back(shape_from_text("narrow-triangle", "a1 b1 c1 d1 e1 a2 b2 a3 a4 a5"));
        shapes.push_back(shape_from_text("fish", "a1 b1 a2 b2 c2 d2 b3 c3 b4 d4"));
        shapes.push_back(shape_from_text("anvil", "c6 d6 d7 d8 c8 f8 e8 e7 e6 f6"));
        return PatternSet("egaroucid16", std::move(shapes));
    }();
    return kSet;
}

const PatternSet& PatternSet::stello16() {
    static const PatternSet kSet = [] {
        std::vector<PatternShape> shapes;
        shapes.push_back(shape_from_text("hv2", "a2 b2 c2 d2 e2 f2 g2 h2"));
        shapes.push_back(shape_from_text("d6+2c+x", "b1 c1 d2 e3 g2 f4 g5 h6 h7"));
        shapes.push_back(shape_from_text("hv3", "a3 b3 c3 d3 e3 f3 g3 h3"));
        shapes.push_back(shape_from_text("d7+2corner", "a1 b1 c2 d3 e4 f5 g6 h7 h8"));
        shapes.push_back(shape_from_text("hv4", "a4 b4 c4 d4 e4 f4 g4 h4"));
        shapes.push_back(shape_from_text("corner9", "a1 b1 c1 a2 b2 c2 a3 b3 c3"));
        shapes.push_back(shape_from_text("d5+2x", "b2 d1 e2 f3 g4 h5 g7"));
        shapes.push_back(shape_from_text("d8+2c", "a1 b2 c3 d4 e5 f6 g7 h8 a2 b1"));
        shapes.push_back(shape_from_text("edge+2x", "b2 a1 b1 c1 d1 e1 f1 g1 h1 g2"));
        shapes.push_back(shape_from_text("triangle", "a1 b1 c1 d1 a2 b2 c2 a3 b3 a4"));
        shapes.push_back(shape_from_text("corner+block", "a1 c1 d1 e1 f1 h1 c2 d2 e2 f2"));
        shapes.push_back(shape_from_text("cross", "a1 b2 c3 d4 b1 c2 d3 a2 b3 c4"));
        shapes.push_back(shape_from_text("edge+y", "c2 a1 b1 c1 d1 e1 f1 g1 h1 f2"));
        shapes.push_back(shape_from_text("center10", "c2 d2 e2 f2 c3 d3 e3 f3 d4 e4"));
        shapes.push_back(shape_from_text("fish", "a1 b1 a2 b2 c2 d2 b3 c3 b4 d4"));
        shapes.push_back(shape_from_text("anvil", "c6 d6 d7 d8 c8 f8 e8 e7 e6 f6"));
        return PatternSet("stello16", std::move(shapes));
    }();
    return kSet;
}

const PatternSet& PatternSet::stello17() {
    static const PatternSet kSet = [] {
        std::vector<PatternShape> shapes;
        shapes.push_back(shape_from_text("hv2", "a2 b2 c2 d2 e2 f2 g2 h2"));
        shapes.push_back(shape_from_text("d6+2c+x", "b1 c1 d2 e3 g2 f4 g5 h6 h7"));
        shapes.push_back(shape_from_text("hv3", "a3 b3 c3 d3 e3 f3 g3 h3"));
        shapes.push_back(shape_from_text("d7+2corner", "a1 b1 c2 d3 e4 f5 g6 h7 h8"));
        shapes.push_back(shape_from_text("hv4", "a4 b4 c4 d4 e4 f4 g4 h4"));
        shapes.push_back(shape_from_text("corner9", "a1 b1 c1 a2 b2 c2 a3 b3 c3"));
        shapes.push_back(shape_from_text("corner_core10", "b2 c2 d2 b3 c3 d3 b4 c4 d4 e5"));
        shapes.push_back(shape_from_text("d8+2c", "a1 b2 c3 d4 e5 f6 g7 h8 a2 b1"));
        shapes.push_back(shape_from_text("edge+2x", "b2 a1 b1 c1 d1 e1 f1 g1 h1 g2"));
        shapes.push_back(shape_from_text("triangle", "a1 b1 c1 d1 a2 b2 c2 a3 b3 a4"));
        shapes.push_back(shape_from_text("corner+block", "a1 c1 d1 e1 f1 h1 c2 d2 e2 f2"));
        shapes.push_back(shape_from_text("core_wings10", "c3 d3 e3 f3 c4 d4 e4 f4 c5 f5"));
        shapes.push_back(shape_from_text("edge+y", "c2 a1 b1 c1 d1 e1 f1 g1 h1 f2"));
        shapes.push_back(shape_from_text("center10", "c2 d2 e2 f2 c3 d3 e3 f3 d4 e4"));
        shapes.push_back(shape_from_text("fish", "a1 b1 a2 b2 c2 d2 b3 c3 b4 d4"));
        shapes.push_back(shape_from_text("anvil", "c6 d6 d7 d8 c8 f8 e8 e7 e6 f6"));
        return PatternSet("stello17", std::move(shapes));
    }();
    return kSet;
}

const PatternSet* PatternSet::by_name(std::string_view name, bool permute_packed) noexcept {
    if (permute_packed) {
        if (name == "classic11") return &classic11();
        if (name == "plus15") return &plus15();
        if (name == "egaroucid16") return &egaroucid16();
        if (name == "stello16") return &stello16();
        if (name == "stello17") return &stello17();
        return nullptr;
    }
    if (name == "classic11") {
        static const PatternSet kSet("classic11", classic11_shapes(), false);
        return &kSet;
    }
    if (name == "plus15") {
        static const PatternSet kSet = [] {
            const auto& base = plus15();
            return PatternSet("plus15", std::vector<PatternShape>(base.shapes().begin(), base.shapes().end()), false);
        }();
        return &kSet;
    }
    if (name == "egaroucid16") {
        static const PatternSet kSet = [] {
            const auto& base = egaroucid16();
            return PatternSet("egaroucid16", std::vector<PatternShape>(base.shapes().begin(), base.shapes().end()), false);
        }();
        return &kSet;
    }
    if (name == "stello16") {
        static const PatternSet kSet = [] {
            const auto& base = stello16();
            return PatternSet("stello16", std::vector<PatternShape>(base.shapes().begin(), base.shapes().end()), false);
        }();
        return &kSet;
    }
    if (name == "stello17") {
        static const PatternSet kSet = [] {
            const auto& base = stello17();
            return PatternSet("stello17", std::vector<PatternShape>(base.shapes().begin(), base.shapes().end()), false);
        }();
        return &kSet;
    }
    return nullptr;
}

void PatternSet::indices(uint64_t own, uint64_t opponent, std::span<uint32_t> out) const noexcept {
    assert(out.size() >= features_.size());
    std::array<uint64_t, symmetry::COUNT> turned_own{};
    std::array<uint64_t, symmetry::COUNT> turned_opp{};
    for (size_t s : symmetries_) {
        turned_own[s] = symmetry::apply(own, s);
        turned_opp[s] = symmetry::apply(opponent, s);
    }

    for (size_t f = 0; f < features_.size(); ++f) {
        const auto& feat = features_[f];
        const uint64_t o = turned_own[feat.symmetry];
        const uint64_t p = turned_opp[feat.symmetry];
        uint32_t sum = feat.offset;
        for (size_t i = feat.part_begin; i < feat.part_end; ++i) {
            sum += parts_[i].index(o, p);
        }
        out[f] = sum;
    }
}

PatternState PatternSet::state_of(uint64_t digit1, uint64_t digit2) const noexcept {
    const uint64_t empty = ~(digit1 | digit2);
    const uint32_t c0 = static_cast<uint32_t>(std::popcount(empty));
    const uint32_t c1 = static_cast<uint32_t>(std::popcount(digit1));
    const uint32_t c2 = static_cast<uint32_t>(std::popcount(digit2));

#ifdef __wasm_simd128__
    PatternState out{};
    auto accum_mask = [&](uint64_t mask, v128_t& a0, v128_t& a1, v128_t& a2, v128_t& a3,
                          v128_t& a4, v128_t& a5, v128_t& a6, v128_t& a7) noexcept {
        while (mask != 0) {
            const uint32_t bit = static_cast<uint32_t>(std::countr_zero(mask));
            mask &= mask - 1U;
            const uint16_t* const d = slot_deltas_[bit].data();
            a0 = wasm_i16x8_add(a0, wasm_v128_load(d + 0));
            a1 = wasm_i16x8_add(a1, wasm_v128_load(d + 8));
            a2 = wasm_i16x8_add(a2, wasm_v128_load(d + 16));
            a3 = wasm_i16x8_add(a3, wasm_v128_load(d + 24));
            a4 = wasm_i16x8_add(a4, wasm_v128_load(d + 32));
            a5 = wasm_i16x8_add(a5, wasm_v128_load(d + 40));
            a6 = wasm_i16x8_add(a6, wasm_v128_load(d + 48));
            a7 = wasm_i16x8_add(a7, wasm_v128_load(d + 56));
        }
    };
    v128_t a0 = wasm_i16x8_splat(0), a1 = wasm_i16x8_splat(0), a2 = wasm_i16x8_splat(0), a3 = wasm_i16x8_splat(0);
    v128_t a4 = wasm_i16x8_splat(0), a5 = wasm_i16x8_splat(0), a6 = wasm_i16x8_splat(0), a7 = wasm_i16x8_splat(0);
    v128_t b0 = wasm_i16x8_splat(0), b1 = wasm_i16x8_splat(0), b2 = wasm_i16x8_splat(0), b3 = wasm_i16x8_splat(0);
    v128_t b4 = wasm_i16x8_splat(0), b5 = wasm_i16x8_splat(0), b6 = wasm_i16x8_splat(0), b7 = wasm_i16x8_splat(0);

    if (c0 >= c1 && c0 >= c2) {
        accum_mask(digit1, a0, a1, a2, a3, a4, a5, a6, a7);
        accum_mask(digit2, b0, b1, b2, b3, b4, b5, b6, b7);
        const uint16_t* const base = initial_state_.features.data();
        auto store0 = [&](size_t off, v128_t va, v128_t vb) noexcept {
            wasm_v128_store(out.features.data() + off,
                wasm_i16x8_add(wasm_v128_load(base + off), wasm_i16x8_add(va, wasm_i16x8_add(vb, vb))));
        };
        store0(0, a0, b0); store0(8, a1, b1); store0(16, a2, b2); store0(24, a3, b3);
        store0(32, a4, b4); store0(40, a5, b5); store0(48, a6, b6); store0(56, a7, b7);
    } else if (c1 >= c2) {
        accum_mask(digit2, a0, a1, a2, a3, a4, a5, a6, a7);
        accum_mask(empty, b0, b1, b2, b3, b4, b5, b6, b7);
        const uint16_t* const base = all_1_state_.features.data();
        auto store1 = [&](size_t off, v128_t va, v128_t vb) noexcept {
            wasm_v128_store(out.features.data() + off,
                wasm_i16x8_sub(wasm_i16x8_add(wasm_v128_load(base + off), va), vb));
        };
        store1(0, a0, b0); store1(8, a1, b1); store1(16, a2, b2); store1(24, a3, b3);
        store1(32, a4, b4); store1(40, a5, b5); store1(48, a6, b6); store1(56, a7, b7);
    } else {
        accum_mask(digit1, a0, a1, a2, a3, a4, a5, a6, a7);
        accum_mask(empty, b0, b1, b2, b3, b4, b5, b6, b7);
        const uint16_t* const base = all_2_state_.features.data();
        auto store2 = [&](size_t off, v128_t va, v128_t vb) noexcept {
            wasm_v128_store(out.features.data() + off,
                wasm_i16x8_sub(wasm_v128_load(base + off), wasm_i16x8_add(va, wasm_i16x8_add(vb, vb))));
        };
        store2(0, a0, b0); store2(8, a1, b1); store2(16, a2, b2); store2(24, a3, b3);
        store2(32, a4, b4); store2(40, a5, b5); store2(48, a6, b6); store2(56, a7, b7);
    }
    return out;
#else
    PatternState out{};
    if (c0 >= c1 && c0 >= c2) {
        out = initial_state_;
        uint64_t rem = digit1;
        while (rem != 0) {
            const uint32_t bit = static_cast<uint32_t>(std::countr_zero(rem));
            rem &= rem - 1U;
            for (const auto& entry : square_sparse_deltas(bit)) {
                out.features[entry.feature] = static_cast<uint16_t>(out.features[entry.feature] + entry.delta);
            }
        }
        rem = digit2;
        while (rem != 0) {
            const uint32_t bit = static_cast<uint32_t>(std::countr_zero(rem));
            rem &= rem - 1U;
            for (const auto& entry : square_sparse_deltas(bit)) {
                out.features[entry.feature] = static_cast<uint16_t>(out.features[entry.feature] + 2U * entry.delta);
            }
        }
    } else if (c1 >= c2) {
        out = all_1_state_;
        uint64_t rem = digit2;
        while (rem != 0) {
            const uint32_t bit = static_cast<uint32_t>(std::countr_zero(rem));
            rem &= rem - 1U;
            for (const auto& entry : square_sparse_deltas(bit)) {
                out.features[entry.feature] = static_cast<uint16_t>(out.features[entry.feature] + entry.delta);
            }
        }
        rem = empty;
        while (rem != 0) {
            const uint32_t bit = static_cast<uint32_t>(std::countr_zero(rem));
            rem &= rem - 1U;
            for (const auto& entry : square_sparse_deltas(bit)) {
                out.features[entry.feature] = static_cast<uint16_t>(out.features[entry.feature] - entry.delta);
            }
        }
    } else {
        out = all_2_state_;
        uint64_t rem = digit1;
        while (rem != 0) {
            const uint32_t bit = static_cast<uint32_t>(std::countr_zero(rem));
            rem &= rem - 1U;
            for (const auto& entry : square_sparse_deltas(bit)) {
                out.features[entry.feature] = static_cast<uint16_t>(out.features[entry.feature] - entry.delta);
            }
        }
        rem = empty;
        while (rem != 0) {
            const uint32_t bit = static_cast<uint32_t>(std::countr_zero(rem));
            rem &= rem - 1U;
            for (const auto& entry : square_sparse_deltas(bit)) {
                out.features[entry.feature] = static_cast<uint16_t>(out.features[entry.feature] - 2U * entry.delta);
            }
        }
    }
    return out;
#endif
}

#ifdef __wasm_simd128__
namespace {

STELLO_FORCEINLINE void advance_lanes_wasm(
    const uint16_t* in,
    const std::array<std::array<uint16_t, MAX_PATTERN_FEATURES>, 64>& deltas,
    bool mover_is_even_disc,
    uint32_t square,
    uint64_t flips,
    v128_t& l0, v128_t& l1, v128_t& l2, v128_t& l3,
    v128_t& l4, v128_t& l5, v128_t& l6, v128_t& l7
) noexcept {
    const uint16_t* const sq = deltas[square].data();
    if (mover_is_even_disc) {
        l0 = wasm_i16x8_add(wasm_v128_load(in + 0), wasm_v128_load(sq + 0));
        l1 = wasm_i16x8_add(wasm_v128_load(in + 8), wasm_v128_load(sq + 8));
        l2 = wasm_i16x8_add(wasm_v128_load(in + 16), wasm_v128_load(sq + 16));
        l3 = wasm_i16x8_add(wasm_v128_load(in + 24), wasm_v128_load(sq + 24));
        l4 = wasm_i16x8_add(wasm_v128_load(in + 32), wasm_v128_load(sq + 32));
        l5 = wasm_i16x8_add(wasm_v128_load(in + 40), wasm_v128_load(sq + 40));
        l6 = wasm_i16x8_add(wasm_v128_load(in + 48), wasm_v128_load(sq + 48));
        l7 = wasm_i16x8_add(wasm_v128_load(in + 56), wasm_v128_load(sq + 56));
        uint64_t rem = flips;
        while (rem != 0) {
            const uint32_t bit = static_cast<uint32_t>(std::countr_zero(rem));
            rem &= rem - 1U;
            const uint16_t* const d = deltas[bit].data();
            l0 = wasm_i16x8_sub(l0, wasm_v128_load(d + 0));
            l1 = wasm_i16x8_sub(l1, wasm_v128_load(d + 8));
            l2 = wasm_i16x8_sub(l2, wasm_v128_load(d + 16));
            l3 = wasm_i16x8_sub(l3, wasm_v128_load(d + 24));
            l4 = wasm_i16x8_sub(l4, wasm_v128_load(d + 32));
            l5 = wasm_i16x8_sub(l5, wasm_v128_load(d + 40));
            l6 = wasm_i16x8_sub(l6, wasm_v128_load(d + 48));
            l7 = wasm_i16x8_sub(l7, wasm_v128_load(d + 56));
        }
    } else {
        auto init2 = [&](size_t off) noexcept {
            const v128_t s = wasm_v128_load(sq + off);
            return wasm_i16x8_add(wasm_v128_load(in + off), wasm_i16x8_add(s, s));
        };
        l0 = init2(0);
        l1 = init2(8);
        l2 = init2(16);
        l3 = init2(24);
        l4 = init2(32);
        l5 = init2(40);
        l6 = init2(48);
        l7 = init2(56);
        uint64_t rem = flips;
        while (rem != 0) {
            const uint32_t bit = static_cast<uint32_t>(std::countr_zero(rem));
            rem &= rem - 1U;
            const uint16_t* const d = deltas[bit].data();
            l0 = wasm_i16x8_add(l0, wasm_v128_load(d + 0));
            l1 = wasm_i16x8_add(l1, wasm_v128_load(d + 8));
            l2 = wasm_i16x8_add(l2, wasm_v128_load(d + 16));
            l3 = wasm_i16x8_add(l3, wasm_v128_load(d + 24));
            l4 = wasm_i16x8_add(l4, wasm_v128_load(d + 32));
            l5 = wasm_i16x8_add(l5, wasm_v128_load(d + 40));
            l6 = wasm_i16x8_add(l6, wasm_v128_load(d + 48));
            l7 = wasm_i16x8_add(l7, wasm_v128_load(d + 56));
        }
    }
}

} // namespace
#endif

void PatternSet::advance_state(
    PatternState& next,
    const PatternState& cur,
    bool mover_is_even_disc,
    uint32_t square,
    uint64_t flips
) const noexcept {
#ifdef __wasm_simd128__
    v128_t l0{}, l1{}, l2{}, l3{}, l4{}, l5{}, l6{}, l7{};
    advance_lanes_wasm(
        cur.features.data(), slot_deltas_, mover_is_even_disc, square, flips,
        l0, l1, l2, l3, l4, l5, l6, l7);
    uint16_t* const out = next.features.data();
    wasm_v128_store(out + 0, l0);  wasm_v128_store(out + 8, l1);
    wasm_v128_store(out + 16, l2); wasm_v128_store(out + 24, l3);
    wasm_v128_store(out + 32, l4); wasm_v128_store(out + 40, l5);
    wasm_v128_store(out + 48, l6); wasm_v128_store(out + 56, l7);
#else
    next = cur;
    uint16_t* const out = next.features.data();
    if (mover_is_even_disc) {
        for (const auto& entry : square_sparse_deltas(square)) {
            out[entry.feature] = static_cast<uint16_t>(out[entry.feature] + entry.delta);
        }
        uint64_t rem = flips;
        while (rem != 0) {
            const uint32_t bit = static_cast<uint32_t>(std::countr_zero(rem));
            rem &= rem - 1U;
            for (const auto& entry : square_sparse_deltas(bit)) {
                out[entry.feature] = static_cast<uint16_t>(out[entry.feature] - entry.delta);
            }
        }
    } else {
        for (const auto& entry : square_sparse_deltas(square)) {
            out[entry.feature] = static_cast<uint16_t>(out[entry.feature] + 2U * entry.delta);
        }
        uint64_t rem = flips;
        while (rem != 0) {
            const uint32_t bit = static_cast<uint32_t>(std::countr_zero(rem));
            rem &= rem - 1U;
            for (const auto& entry : square_sparse_deltas(bit)) {
                out[entry.feature] = static_cast<uint16_t>(out[entry.feature] + entry.delta);
            }
        }
    }
#endif
}

namespace {

template <bool OddSlot>
STELLO_FORCEINLINE int32_t unpack_packed_weight(int32_t packed) noexcept {
    if constexpr (OddSlot) {
        return static_cast<int16_t>(packed >> 16);
    } else {
        return static_cast<int16_t>(static_cast<uint16_t>(packed));
    }
}

template <bool OddSlot>
STELLO_FORCEINLINE int32_t sum_flat_scalar(
    size_t n_features,
    const uint32_t* offsets,
    const uint16_t* loc,
    const int32_t* w
) noexcept {
    int32_t s0 = 0;
    int32_t s1 = 0;
    int32_t s2 = 0;
    int32_t s3 = 0;
    size_t k = 0;
    for (; k + 4U <= n_features; k += 4U) {
        s0 += unpack_packed_weight<OddSlot>(w[offsets[k] + loc[k]]);
        s1 += unpack_packed_weight<OddSlot>(w[offsets[k + 1U] + loc[k + 1U]]);
        s2 += unpack_packed_weight<OddSlot>(w[offsets[k + 2U] + loc[k + 2U]]);
        s3 += unpack_packed_weight<OddSlot>(w[offsets[k + 3U] + loc[k + 3U]]);
    }
    for (; k < n_features; ++k) {
        s0 += unpack_packed_weight<OddSlot>(w[offsets[k] + loc[k]]);
    }
    return s0 + s1 + s2 + s3;
}

#ifdef __wasm_simd128__
template <bool OddSlot>
STELLO_FORCEINLINE int32_t sum_local_wasm(
    size_t n_features,
    const uint32_t* offsets,
    v128_t l0, v128_t l1, v128_t l2, v128_t l3,
    v128_t l4, v128_t l5, v128_t l6, v128_t l7,
    const int32_t* w
) noexcept {
    alignas(16) uint32_t indices[MAX_PATTERN_FEATURES];
    auto add_chunk = [&](size_t base, v128_t vec) noexcept {
        wasm_v128_store(indices + base, wasm_i32x4_add(wasm_v128_load(offsets + base), wasm_u32x4_extend_low_u16x8(vec)));
        wasm_v128_store(indices + base + 4U, wasm_i32x4_add(wasm_v128_load(offsets + base + 4U), wasm_u32x4_extend_high_u16x8(vec)));
    };
    add_chunk(0, l0);
    add_chunk(8, l1);
    add_chunk(16, l2);
    add_chunk(24, l3);
    add_chunk(32, l4);
    add_chunk(40, l5);
    add_chunk(48, l6);
    add_chunk(56, l7);

    int32_t s0 = 0;
    int32_t s1 = 0;
    int32_t s2 = 0;
    int32_t s3 = 0;
    size_t f = 0;
    for (; f + 4U <= n_features; f += 4U) {
        s0 += unpack_packed_weight<OddSlot>(w[indices[f]]);
        s1 += unpack_packed_weight<OddSlot>(w[indices[f + 1U]]);
        s2 += unpack_packed_weight<OddSlot>(w[indices[f + 2U]]);
        s3 += unpack_packed_weight<OddSlot>(w[indices[f + 3U]]);
    }
    for (; f < n_features; ++f) {
        s0 += unpack_packed_weight<OddSlot>(w[indices[f]]);
    }
    return s0 + s1 + s2 + s3;
}
#endif

} // namespace

int32_t PatternSet::sum_weights_from_state(
    const PatternState& state,
    const int32_t* packed_pair_weights,
    bool odd_slot
) const noexcept {
    const size_t n = features_.size();
    const uint32_t* const off = slot_feature_offsets_.data();
    const uint16_t* const loc = state.features.data();
    return odd_slot
        ? sum_flat_scalar<true>(n, off, loc, packed_pair_weights)
        : sum_flat_scalar<false>(n, off, loc, packed_pair_weights);
}

int32_t PatternSet::sum_weights_after_move(
    const PatternState& cur,
    bool mover_is_even_disc,
    uint32_t square,
    uint64_t flips,
    const int32_t* packed_child_pair_weights,
    bool child_odd_slot
) const noexcept {
#ifdef __wasm_simd128__
    v128_t l0{}, l1{}, l2{}, l3{}, l4{}, l5{}, l6{}, l7{};
    advance_lanes_wasm(
        cur.features.data(), slot_deltas_, mover_is_even_disc, square, flips,
        l0, l1, l2, l3, l4, l5, l6, l7);
    const size_t n = features_.size();
    const uint32_t* const off = slot_feature_offsets_.data();
    return child_odd_slot
        ? sum_local_wasm<true>(n, off, l0, l1, l2, l3, l4, l5, l6, l7, packed_child_pair_weights)
        : sum_local_wasm<false>(n, off, l0, l1, l2, l3, l4, l5, l6, l7, packed_child_pair_weights);
#else
    PatternState local;
    advance_state(local, cur, mover_is_even_disc, square, flips);
    const size_t n = features_.size();
    const uint32_t* const off = slot_feature_offsets_.data();
    const uint16_t* const loc = local.features.data();
    return child_odd_slot
        ? sum_flat_scalar<true>(n, off, loc, packed_child_pair_weights)
        : sum_flat_scalar<false>(n, off, loc, packed_child_pair_weights);
#endif
}

int32_t PatternSet::sum_weights_packed(
    uint64_t digit1,
    uint64_t digit2,
    const int32_t* packed_pair_weights,
    bool odd_slot
) const noexcept {
#if (defined(__x86_64__) || defined(_M_X64)) && !defined(__EMSCRIPTEN__)
    if (cpu::fast_pext()) {
        return packed_direct_.sum_pext_pair(digit1, digit2, packed_pair_weights, odd_slot);
    }
#endif
    return packed_direct_.sum_portable_pair(digit1, digit2, packed_pair_weights, odd_slot);
}

int32_t PatternSet::sum_weights(uint64_t own, uint64_t opponent, std::span<const int16_t> weights) const noexcept {
    assert(weights.size() == raw_size_);
#if (defined(__x86_64__) || defined(_M_X64)) && !defined(__EMSCRIPTEN__)
    if (cpu::fast_pext()) {
        return direct_.sum_pext(own, opponent, weights.data());
    }
#endif
    return direct_.sum_portable(own, opponent, weights);
}

int32_t PatternSet::sum_weights_portable(uint64_t own, uint64_t opponent, std::span<const int16_t> weights) const noexcept {
    assert(weights.size() == raw_size_);
    return direct_.sum_portable(own, opponent, weights);
}

int32_t PatternSet::sum_weights_pext(uint64_t own, uint64_t opponent, std::span<const int16_t> weights) const noexcept {
    assert(weights.size() == raw_size_);
    return direct_.sum_pext(own, opponent, weights.data());
}

} // namespace stello::eval
