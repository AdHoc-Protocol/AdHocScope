#include "openosc/data/deflate.hpp"
#include <cstring>

namespace openosc {
namespace {
// RFC 1951 3.2.5: the base value and the extra bits of the length codes 257.. and of the distance codes.
constexpr uint16_t LengthBase[29] = {3,  4,  5,  6,  7,  8,  9,  10,  11,  13,  15,  17,  19,  23, 27,
                                     31, 35, 43, 51, 59, 67, 83, 99,  115, 131, 163, 195, 227, 258};
constexpr uint8_t LengthExtra[29] = {0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0};
constexpr uint16_t DistanceBase[30] = {1,    2,    3,    4,    5,    7,    9,    13,    17,    25,
                                       33,   49,   65,   97,   129,  193,  257,  385,   513,   769,
                                       1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577};
constexpr uint8_t DistanceExtra[30] = {0, 0, 0, 0, 1, 1, 2, 2,  3,  3,  4,  4,  5,  5,  6,
                                       6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13};
constexpr uint8_t LengthOrder[19] = {16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15};

// The codes by arithmetic: four of each length above the first eight, two of each distance above the first four.
unsigned lengthSymbol(unsigned length) {
    const unsigned l = length - 3;
    if (l < 8) return l;
    if (length == 258) return 28;
    const unsigned n = 31U - unsigned(__builtin_clz(l));
    return 4 * (n - 1) + ((l >> (n - 2)) & 3);
}
unsigned distanceSymbol(unsigned distance) {
    const unsigned d = distance - 1;
    if (d < 4) return d;
    const unsigned n = 31U - unsigned(__builtin_clz(d));
    return 2 * n + ((d >> (n - 1)) & 1);
}
void adler(uint32_t &a, uint32_t &b, const uint8_t *data, size_t size) {
    while (size) {
        size_t n = size < 5552 ? size : 5552; // The most before the sums could overflow.
        size -= n;
        while (n--) a += *data++, b += a;
        a %= 65521U;
        b %= 65521U;
    }
}
// Huffman code lengths of `count` symbols, none longer than `limit`: Moffat and Katajainen's in-place method on
// the frequencies in order, then the Kraft sum brought back under the limit.
void lengthsOf(const uint16_t *frequency, unsigned count, unsigned limit, uint8_t *lengths) {
    uint16_t order[288];
    uint32_t work[288];
    unsigned used = 0;
    for (unsigned s = 0; s < count; ++s) {
        lengths[s] = 0;
        if (frequency[s]) order[used++] = uint16_t(s);
    }
    if (used < 2) { // A tree needs two codes: a single symbol, or none, still gets a full one.
        const unsigned s = used ? order[0] : 0;
        lengths[s] = lengths[s ? 0 : 1] = 1;
        return;
    }
    for (unsigned gap = 121; gap; gap /= 3) // Shell sort, ascending.
        for (unsigned i = gap; i < used; ++i) {
            const uint16_t s = order[i];
            unsigned j = i;
            for (; j >= gap && frequency[order[j - gap]] > frequency[s]; j -= gap) order[j] = order[j - gap];
            order[j] = s;
        }
    for (unsigned i = 0; i < used; ++i) work[i] = frequency[order[i]];
    const int n = int(used);
    work[0] += work[1];
    int root = 0, leaf = 2;
    for (int next = 1; next < n - 1; ++next) {
        if (leaf >= n || work[root] < work[leaf]) { work[next] = work[root]; work[root++] = uint32_t(next); }
        else work[next] = work[leaf++];
        if (leaf >= n || (root < next && work[root] < work[leaf])) { work[next] += work[root]; work[root++] = uint32_t(next); }
        else work[next] += work[leaf++];
    }
    work[n - 2] = 0;
    for (int next = n - 3; next >= 0; --next) work[next] = work[work[next]] + 1;
    int available = 1, taken = 0, depth = 0, next = n - 1;
    root = n - 2;
    while (available > 0) {
        while (root >= 0 && int(work[root]) == depth) { ++taken; --root; }
        while (available > taken) { work[next--] = uint32_t(depth); --available; }
        available = 2 * taken;
        ++depth;
        taken = 0;
    }
    unsigned per[33]{};
    for (unsigned i = 0; i < used; ++i) ++per[work[i] > 32 ? 32 : work[i]];
    for (unsigned i = limit + 1; i <= 32; ++i) per[limit] += per[i];
    uint32_t total = 0;
    for (unsigned i = limit; i; --i) total += per[i] << (limit - i);
    for (; total != 1U << limit; --total) {
        --per[limit];
        for (unsigned i = limit - 1; i; --i)
            if (per[i]) { --per[i]; per[i + 1] += 2; break; }
    }
    unsigned at = used; // The most frequent symbols get the shortest codes.
    for (unsigned length = 1; length <= limit; ++length)
        for (unsigned i = per[length]; i; --i) lengths[order[--at]] = uint8_t(length);
}
} // namespace

// Canonical codes (RFC 1951 3.2.2), stored bit-reversed: the stream takes a code from its top bit.
void Deflater::codes(const uint8_t *lengths, unsigned count, uint16_t *out) const {
    uint16_t per[16]{}, next[16];
    for (unsigned s = 0; s < count; ++s) ++per[lengths[s]];
    per[0] = 0;
    unsigned code = 0;
    for (unsigned n = 1; n < 16; ++n) next[n] = uint16_t(code = (code + per[n - 1]) << 1);
    for (unsigned s = 0; s < count; ++s) {
        unsigned value = lengths[s] ? next[lengths[s]]++ : 0, reversed = 0;
        for (unsigned n = 0; n < lengths[s]; ++n, value >>= 1) reversed = reversed << 1 | (value & 1);
        out[s] = uint16_t(reversed);
    }
}

void Deflater::begin(bool zlibWrapper) {
    std::memset(head_, 0, sizeof head_);
    next_in = nullptr;
    next_out = nullptr;
    avail_in = avail_out = 0;
    adlerA_ = 1;
    adlerB_ = 0;
    bits_ = 0;
    bitCount_ = 0;
    history_ = filled_ = tokenCount_ = tokenAt_ = staged_ = sent_ = 0;
    wrapper_ = zlibWrapper;
    last_ = stored_ = false;
    phase_ = Phase::Gather;
    if (wrapper_) { // CM 8, a window of 2 KiB; the check makes the pair a multiple of 31.
        stage_[0] = 0x38;
        stage_[1] = 0x11;
        staged_ = 2;
    }
}

void Deflater::put(uint32_t value, unsigned bits) { // bits <= 16.
    bits_ |= value << bitCount_;
    bitCount_ = uint8_t(bitCount_ + bits);
    while (bitCount_ >= 8) {
        stage_[staged_++] = uint8_t(bits_);
        bits_ >>= 8;
        bitCount_ = uint8_t(bitCount_ - 8);
    }
}

bool Deflater::drain() {
    size_t n = size_t(staged_ - sent_);
    if (n > avail_out) n = avail_out;
    std::memcpy(next_out, stage_ + sent_, n);
    next_out += n;
    avail_out -= n;
    sent_ = uint16_t(sent_ + n);
    if (sent_ != staged_) return false;
    sent_ = staged_ = 0;
    return true;
}

// The block data_[history_, history_ + filled_) into tokens_.
void Deflater::match() {
    const unsigned end = history_ + filled_;
    unsigned at = history_;
    tokenCount_ = 0;
    while (at < end) {
        unsigned best = 0, distance = 0;
        if (at + 3 <= end) {
            const uint32_t three = uint32_t(data_[at]) | uint32_t(data_[at + 1]) << 8 | uint32_t(data_[at + 2]) << 16;
            uint16_t *bucket = head_[(three * 0x9E3779B1U) >> 23];
            const unsigned most = end - at < 258 ? end - at : 258;
            for (unsigned way = 0; way < HashWays; ++way) {
                const unsigned from = bucket[way];
                if (!from || at - (from - 1) > WindowBytes) continue;
                const uint8_t *a = data_ + from - 1, *b = data_ + at;
                unsigned n = 0;
                while (n < most && a[n] == b[n]) ++n;
                if (n > best) best = n, distance = at - (from - 1);
            }
            bucket[1] = bucket[0];
            bucket[0] = uint16_t(at + 1);
        }
        if (best >= 3) {
            tokens_[tokenCount_++] = uint16_t(0x8000U | (best - 3));
            tokens_[tokenCount_++] = uint16_t(distance);
            // Only the ends of a match go into the hash: runs are long, and the next one finds them there.
            const unsigned last = at + best - 1;
            if (last + 3 <= end) {
                const uint32_t three = uint32_t(data_[last]) | uint32_t(data_[last + 1]) << 8 | uint32_t(data_[last + 2]) << 16;
                uint16_t *bucket = head_[(three * 0x9E3779B1U) >> 23];
                bucket[1] = bucket[0];
                bucket[0] = uint16_t(last + 1);
            }
            at += best;
        } else tokens_[tokenCount_++] = data_[at++];
    }
}

// The block header into stage_ and the codes the tokens go out with; stored_ if the bytes are smaller as they are.
void Deflater::build(bool last) {
    uint16_t literals[Literals]{}, distances[Distances]{};
    uint32_t extra = 0;
    for (unsigned i = 0; i < tokenCount_; ++i) {
        const unsigned token = tokens_[i];
        if (token < 0x8000U) { ++literals[token]; continue; }
        const unsigned l = lengthSymbol((token & 0xffU) + 3), d = distanceSymbol(tokens_[++i]);
        ++literals[257 + l];
        ++distances[d];
        extra += LengthExtra[l] + DistanceExtra[d];
    }
    ++literals[256];
    lengthsOf(literals, Literals, 15, literalBits_);
    lengthsOf(distances, Distances, 15, distanceBits_);
    unsigned literalCount = Literals, distanceCount = Distances;
    while (literalCount > 257 && !literalBits_[literalCount - 1]) --literalCount;
    while (distanceCount > 1 && !distanceBits_[distanceCount - 1]) --distanceCount;
    // The code lengths, run-length coded (3.2.7): symbol | extra << 8.
    uint8_t all[Literals + Distances];
    std::memcpy(all, literalBits_, literalCount);
    std::memcpy(all + literalCount, distanceBits_, distanceCount);
    const unsigned total = literalCount + distanceCount;
    uint16_t runs[Literals + Distances], frequency[19]{};
    unsigned runCount = 0;
    for (unsigned i = 0; i < total;) {
        const uint8_t value = all[i];
        unsigned n = 1;
        while (i + n < total && all[i + n] == value) ++n;
        i += n;
        if (!value) {
            while (n >= 11) { const unsigned k = n < 138 ? n : 138; runs[runCount++] = uint16_t(18 | (k - 11) << 8); n -= k; ++frequency[18]; }
            if (n >= 3) { runs[runCount++] = uint16_t(17 | (n - 3) << 8); n = 0; ++frequency[17]; }
        } else {
            runs[runCount++] = value;
            ++frequency[value];
            --n;
            while (n >= 3) { const unsigned k = n < 6 ? n : 6; runs[runCount++] = uint16_t(16 | (k - 3) << 8); n -= k; ++frequency[16]; }
        }
        for (; n; --n) { runs[runCount++] = value; ++frequency[value]; }
    }
    uint8_t lengthBits[19];
    uint16_t lengthCode[19];
    lengthsOf(frequency, 19, 7, lengthBits);
    codes(lengthBits, 19, lengthCode);
    unsigned lengthCount = 19;
    while (lengthCount > 4 && !lengthBits[LengthOrder[lengthCount - 1]]) --lengthCount;

    // Which block is the shortest.
    uint32_t dynamic = 3 + 14 + 3 * lengthCount + extra, fixed = 3 + extra;
    for (unsigned s = 0; s < 19; ++s) dynamic += frequency[s] * lengthBits[s];
    dynamic += 2U * frequency[16] + 3U * frequency[17] + 7U * frequency[18];
    for (unsigned s = 0; s < Literals; ++s) {
        dynamic += uint32_t(literals[s]) * literalBits_[s];
        fixed += uint32_t(literals[s]) * (s < 144 ? 8U : s < 256 ? 9U : s < 280 ? 7U : 8U);
    }
    for (unsigned s = 0; s < Distances; ++s) {
        dynamic += uint32_t(distances[s]) * distanceBits_[s];
        fixed += uint32_t(distances[s]) * 5U;
    }
    const uint32_t stored = 3 + 7 + 32 + 8U * filled_;
    stored_ = stored < dynamic && stored < fixed;
    put(last, 1);
    if (stored_) {
        put(0, 2);
        if (bitCount_) put(0, 8U - bitCount_);
        put(filled_, 16);
        put(uint16_t(~filled_), 16);
    } else if (fixed <= dynamic) {
        put(1, 2);
        for (unsigned s = 0; s < 288; ++s) literalBits_[s] = uint8_t(s < 144 ? 8 : s < 256 ? 9 : s < 280 ? 7 : 8);
        std::memset(distanceBits_, 5, sizeof distanceBits_);
        codes(literalBits_, 288, literalCode_);
        codes(distanceBits_, Distances, distanceCode_);
    } else {
        put(2, 2);
        put(literalCount - 257, 5);
        put(distanceCount - 1, 5);
        put(lengthCount - 4, 4);
        for (unsigned i = 0; i < lengthCount; ++i) put(lengthBits[LengthOrder[i]], 3);
        for (unsigned i = 0; i < runCount; ++i) {
            const unsigned symbol = runs[i] & 0xffU;
            put(lengthCode[symbol], lengthBits[symbol]);
            if (symbol >= 16) put(uint32_t(runs[i] >> 8), symbol == 16 ? 2 : symbol == 17 ? 3 : 7);
        }
        codes(literalBits_, Literals, literalCode_);
        codes(distanceBits_, Distances, distanceCode_);
    }
}

void Deflater::compressBlock(bool last) {
    adler(adlerA_, adlerB_, data_ + history_, filled_);
    match();
    build(last);
    last_ = last;
    tokenAt_ = 0;
    phase_ = Phase::Stage;
}

Deflater::Status Deflater::run(bool finish) {
    for (;;) {
        if (staged_ && phase_ != Phase::Tokens && !drain()) return Status::More;
        switch (phase_) {
        case Phase::Gather: {
            size_t n = BlockBytes - filled_;
            if (n > avail_in) n = avail_in;
            if (n) std::memcpy(data_ + history_ + filled_, next_in, n);
            next_in += n;
            avail_in -= n;
            filled_ = uint16_t(filled_ + n);
            if (filled_ < BlockBytes && !(finish && !avail_in)) return Status::More;
            compressBlock(finish && !avail_in);
            break;
        }
        case Phase::Stage:
            phase_ = Phase::Tokens;
            break;
        case Phase::Tokens: {
            if (staged_ && !drain()) return Status::More;
            if (stored_) { // tokenAt_ counts bytes.
                size_t n = size_t(filled_ - tokenAt_);
                if (n > avail_out) n = avail_out;
                std::memcpy(next_out, data_ + history_ + tokenAt_, n);
                next_out += n;
                avail_out -= n;
                tokenAt_ = uint16_t(tokenAt_ + n);
                if (tokenAt_ != filled_) return Status::More;
            } else {
                while (tokenAt_ < tokenCount_ && staged_ <= Staged - 16) {
                    const unsigned token = tokens_[tokenAt_++];
                    if (token < 0x8000U) { put(literalCode_[token], literalBits_[token]); continue; }
                    const unsigned length = (token & 0xffU) + 3, distance = tokens_[tokenAt_++];
                    const unsigned l = lengthSymbol(length), d = distanceSymbol(distance);
                    put(literalCode_[257 + l], literalBits_[257 + l]);
                    put(length - LengthBase[l], LengthExtra[l]);
                    put(distanceCode_[d], distanceBits_[d]);
                    put(distance - DistanceBase[d], DistanceExtra[d]);
                }
                if (tokenAt_ < tokenCount_) {
                    if (!drain()) return Status::More;
                    break;
                }
                put(literalCode_[256], literalBits_[256]);
            }
            if (last_) {
                if (bitCount_) put(0, 8U - bitCount_);
                if (wrapper_) {
                    const uint32_t sum = adlerB_ << 16 | adlerA_;
                    for (int shift = 24; shift >= 0; shift -= 8) stage_[staged_++] = uint8_t(sum >> shift);
                }
                phase_ = Phase::Trailer;
                break;
            }
            // The window slides: the last WindowBytes stay in front, the positions in the hash move with them.
            const unsigned end = history_ + filled_;
            if (end > WindowBytes) {
                const unsigned shift = end - WindowBytes;
                std::memmove(data_, data_ + shift, WindowBytes);
                for (auto &bucket : head_)
                    for (auto &position : bucket) position = uint16_t(position > shift ? position - shift : 0);
                history_ = WindowBytes;
            } else history_ = uint16_t(end);
            filled_ = 0;
            phase_ = Phase::Gather;
            break;
        }
        case Phase::Trailer:
            phase_ = Phase::Done;
            break;
        case Phase::Done:
            return Status::Done;
        }
    }
}

void Inflater::begin(Source source, void *context) {
    source_ = source;
    context_ = context;
    next_ = end_ = nullptr;
    bitBuffer_ = written_ = 0;
    adlerA_ = 1;
    adlerB_ = 0;
    bitCount_ = 0;
    length_ = distance_ = stored_ = 0;
    started_ = inBlock_ = lastBlock_ = storedBlock_ = ended_ = false;
}

bool Inflater::byte(uint32_t &value) {
    while (next_ == end_)
        if (!source_(context_, next_, end_)) return false;
    value = *next_++;
    return true;
}
bool Inflater::need(unsigned bits) { // bits <= 24.
    while (bitCount_ < bits) {
        uint32_t value;
        if (!byte(value)) return false;
        bitBuffer_ |= value << bitCount_;
        bitCount_ += 8;
    }
    return true;
}
bool Inflater::take(unsigned bits, uint32_t &value) {
    if (!need(bits)) return false;
    value = bitBuffer_ & ((1U << bits) - 1);
    bitBuffer_ >>= bits;
    bitCount_ -= bits;
    return true;
}

bool Inflater::make(Code &code, const uint8_t *lengths, unsigned count) {
    std::memset(code.count, 0, sizeof code.count);
    std::memset(code.fast, 0, sizeof code.fast);
    for (unsigned s = 0; s < count; ++s) ++code.count[lengths[s]];
    code.count[0] = 0;
    int left = 1;
    for (unsigned n = 1; n < 16; ++n) {
        left = (left << 1) - int(code.count[n]);
        if (left < 0) return false; // More codes than the lengths allow.
    }
    uint16_t offset[16], next[16];
    offset[1] = 0;
    for (unsigned n = 1; n < 15; ++n) offset[n + 1] = uint16_t(offset[n] + code.count[n]);
    unsigned value = 0;
    for (unsigned n = 1; n < 16; ++n) next[n] = uint16_t(value = (value + code.count[n - 1]) << 1);
    for (unsigned s = 0; s < count; ++s) {
        const unsigned n = lengths[s];
        if (!n) continue;
        code.symbol[offset[n]++] = uint16_t(s);
        unsigned c = next[n]++, reversed = 0;
        if (n > FastBits) continue;
        for (unsigned i = 0; i < n; ++i, c >>= 1) reversed = reversed << 1 | (c & 1);
        for (unsigned i = reversed; i < 1U << FastBits; i += 1U << n) code.fast[i] = uint16_t(s << 4 | n);
    }
    return true;
}

int Inflater::decode(const Code &code) {
    // The table answers for short codes; the end of the stream may hold fewer bits than it asks about.
    while (bitCount_ < FastBits) {
        uint32_t value;
        if (!byte(value)) break;
        bitBuffer_ |= value << bitCount_;
        bitCount_ += 8;
    }
    const unsigned entry = code.fast[bitBuffer_ & ((1U << FastBits) - 1)];
    if (entry && (entry & 15U) <= bitCount_) {
        bitBuffer_ >>= entry & 15U;
        bitCount_ -= entry & 15U;
        return int(entry >> 4);
    }
    unsigned value = 0, first = 0, index = 0;
    for (unsigned n = 1; n < 16; ++n) {
        uint32_t bit;
        if (!take(1, bit)) return -1;
        value |= bit;
        const unsigned count = code.count[n];
        if (value - first < count) return code.symbol[index + value - first];
        index += count;
        first = (first + count) << 1;
        value <<= 1;
    }
    return -1;
}

bool Inflater::tables() {
    uint32_t literals, distances, lengthCount, value;
    if (!take(5, literals) || !take(5, distances) || !take(4, lengthCount)) return false;
    literals += 257;
    distances += 1;
    if (literals > 286 || distances > 30) return false;
    uint8_t lengths[286 + 30]{};
    for (unsigned i = 0; i < lengthCount + 4; ++i) {
        if (!take(3, value)) return false;
        lengths[LengthOrder[i]] = uint8_t(value);
    }
    if (!make(literal_, lengths, 19)) return false; // The code of the code lengths, for a moment.
    for (unsigned i = 0; i < literals + distances;) {
        const int symbol = decode(literal_);
        if (symbol < 0) return false;
        if (symbol < 16) { lengths[i++] = uint8_t(symbol); continue; }
        uint8_t repeated = 0;
        if (symbol == 16) {
            if (!i || !take(2, value)) return false;
            repeated = lengths[i - 1];
            value += 3;
        } else if (symbol == 17) {
            if (!take(3, value)) return false;
            value += 3;
        } else {
            if (!take(7, value)) return false;
            value += 11;
        }
        if (i + value > literals + distances) return false;
        while (value--) lengths[i++] = repeated;
    }
    return lengths[256] && make(literal_, lengths, literals) && make(distanceCode_, lengths + literals, distances);
}

bool Inflater::blockHeader() {
    uint32_t last, type, value;
    if (!take(1, last) || !take(2, type)) return false;
    lastBlock_ = last;
    storedBlock_ = !type;
    if (!type) {
        bitBuffer_ >>= bitCount_ & 7U; // To the byte boundary.
        bitCount_ &= ~7U;
        uint32_t length, check;
        if (!take(16, length) || !take(16, check) || (length ^ check) != 0xffffU) return false;
        stored_ = uint16_t(length);
    } else if (type == 1) {
        uint8_t lengths[288];
        for (value = 0; value < 288; ++value) lengths[value] = uint8_t(value < 144 ? 8 : value < 256 ? 9 : value < 280 ? 7 : 8);
        if (!make(literal_, lengths, 288)) return false;
        std::memset(lengths, 5, 30);
        if (!make(distanceCode_, lengths, 30)) return false;
    } else if (type != 2 || !tables()) return false;
    inBlock_ = true;
    return true;
}

bool Inflater::read(uint8_t *out, size_t bytes) {
    if (!started_) {
        uint32_t method, flags;
        if (!byte(method) || !byte(flags)) return false;
        // DEFLATE, a window this class holds, no preset dictionary.
        if ((method & 15U) != 8 || (method >> 4) > 3 || (flags & 0x20U) || (method << 8 | flags) % 31) return false;
        started_ = true;
    }
    uint8_t *const from = out;
    const size_t total = bytes;
    while (bytes) {
        uint8_t value;
        if (length_) {
            value = window_[(written_ - distance_) & (WindowBytes - 1)];
            --length_;
        } else {
            if (!inBlock_) {
                if (ended_ || !blockHeader()) return false;
                continue;
            }
            if (storedBlock_) {
                if (!stored_) { inBlock_ = false; ended_ = lastBlock_; continue; }
                uint32_t raw;
                if (!take(8, raw)) return false;
                value = uint8_t(raw);
                --stored_;
            } else {
                const int symbol = decode(literal_);
                if (symbol < 0 || symbol > 285) return false;
                if (symbol == 256) { inBlock_ = false; ended_ = lastBlock_; continue; }
                if (symbol > 256) {
                    uint32_t extra, more;
                    if (!take(LengthExtra[symbol - 257], extra)) return false;
                    const int d = decode(distanceCode_);
                    if (d < 0 || d > 29 || !take(DistanceExtra[d], more)) return false;
                    const uint32_t distance = DistanceBase[d] + more;
                    if (distance > WindowBytes || distance > written_) return false;
                    distance_ = uint16_t(distance);
                    length_ = uint16_t(LengthBase[symbol - 257] + extra);
                    continue;
                }
                value = uint8_t(symbol);
            }
        }
        window_[written_++ & (WindowBytes - 1)] = value;
        *out++ = value;
        --bytes;
    }
    adler(adlerA_, adlerB_, from, total);
    return true;
}

bool Inflater::finish() {
    if (!started_ && !read(nullptr, 0)) return false; // An image of no bytes still has its header.
    while (!ended_) { // What may follow the last byte: the end-of-block mark, empty blocks.
        if (length_) return false;
        if (!inBlock_) {
            if (!blockHeader()) return false;
        } else if (storedBlock_) {
            if (stored_) return false;
            inBlock_ = false;
            ended_ = lastBlock_;
        } else {
            if (decode(literal_) != 256) return false;
            inBlock_ = false;
            ended_ = lastBlock_;
        }
    }
    bitBuffer_ >>= bitCount_ & 7U;
    bitCount_ &= ~7U;
    uint32_t sum = 0, value;
    for (unsigned i = 0; i < 4; ++i) {
        if (!take(8, value)) return false;
        sum = sum << 8 | value;
    }
    // Whole bytes the table lookup took ahead of the stream's end would be data past the checksum.
    return sum == (adlerB_ << 16 | adlerA_) && !bitCount_;
}

} // namespace openosc
