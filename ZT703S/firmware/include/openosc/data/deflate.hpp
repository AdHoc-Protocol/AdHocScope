#pragma once
#include <cstddef>
#include <cstdint>

// DEFLATE (RFC 1951) in the firmware's own few hundred lines, instead of zlib: the waveform gzip exports and the
// PNG screenshots, both inside the 16 KiB of AcquisitionArena::Trial. No heap, no globals but the fixed tables.
namespace openosc {

// Compressor: LZ77 over a 2 KiB window with a two-way hash, a dynamic, fixed or stored block per 2 KiB of input.
// The caller fills next_in/avail_in and next_out/avail_out as much as it has and calls run() until it returns Done.
class Deflater {
public:
    static constexpr unsigned WindowBytes = 2048, BlockBytes = 2048, HashBuckets = 512, HashWays = 2;
    enum class Status : uint8_t { More, Done }; // More: it took all the input or filled all the output.
    const uint8_t *next_in = nullptr;
    size_t avail_in = 0;
    uint8_t *next_out = nullptr;
    size_t avail_out = 0;
    void begin(bool zlibWrapper); // zlibWrapper: the two-byte header and the Adler-32 of RFC 1950 (PNG).
    Status run(bool finish);      // finish: no input follows what next_in holds now.

private:
    static constexpr unsigned Literals = 286, Distances = 30, Staged = 384;
    enum class Phase : uint8_t { Gather, Stage, Tokens, Trailer, Done };
    void compressBlock(bool last);
    void match();
    void build(bool last);
    void put(uint32_t value, unsigned bits); // Into stage_.
    void codes(const uint8_t *lengths, unsigned count, uint16_t *out) const;
    bool drain(); // stage_ to the output; false: no room left.

    uint8_t data_[WindowBytes + BlockBytes];
    uint16_t head_[HashBuckets][HashWays]; // Position in data_ plus one; 0: none.
    uint16_t tokens_[BlockBytes];          // Literal: the byte. Match: 0x8000 | length - 3, then the distance.
    uint16_t literalCode_[288], distanceCode_[Distances];
    uint8_t literalBits_[288], distanceBits_[Distances];
    uint8_t stage_[Staged];
    uint32_t adlerA_, adlerB_, bits_;
    uint16_t history_, filled_, tokenCount_, tokenAt_, staged_, sent_;
    uint8_t bitCount_;
    Phase phase_;
    bool wrapper_, last_, stored_;
};

// Decompressor of a zlib stream (RFC 1950) with a window of at most 2 KiB, pulled a piece at a time: read() makes
// exactly `bytes` of output, asking `source` for input as it needs it.
class Inflater {
public:
    static constexpr unsigned WindowBytes = 2048;
    // Sets next/end to the next piece of the compressed stream; false: there is none.
    using Source = bool (*)(void *context, const uint8_t *&next, const uint8_t *&end);
    void begin(Source source, void *context);
    bool read(uint8_t *out, size_t bytes); // False: broken or short stream.
    // After the last byte of output: the end of the data and its checksum, nothing decoded beyond.
    bool finish();
    bool exhausted() const { return next_ == end_; } // Of the piece the source gave last.

private:
    static constexpr unsigned FastBits = 9;
    struct Code {
        uint16_t fast[1U << FastBits]; // symbol << 4 | length; 0: longer than FastBits, or no code.
        uint16_t count[16], symbol[288];
    };
    bool byte(uint32_t &value);
    bool need(unsigned bits);
    bool take(unsigned bits, uint32_t &value);
    static bool make(Code &code, const uint8_t *lengths, unsigned count);
    int decode(const Code &code);
    bool blockHeader();
    bool tables();

    Source source_;
    void *context_;
    const uint8_t *next_, *end_;
    uint32_t bitBuffer_, adlerA_, adlerB_, written_;
    unsigned bitCount_;
    uint16_t length_, distance_, stored_;
    bool started_, inBlock_, lastBlock_, storedBlock_, ended_;
    Code literal_, distanceCode_;
    uint8_t window_[WindowBytes];
};

} // namespace openosc
