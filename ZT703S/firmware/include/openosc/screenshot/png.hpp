#pragma once
#include "openosc/data/compression_arena.hpp"
#include "openosc/data/deflate.hpp"
#include "openosc/screenshot/bitmap_layout.hpp"
#include "openosc/update/crc32.hpp"
#include "ff.h"

namespace openosc::screenshot {
namespace png {
constexpr size_t SignatureBytes=8, HeaderBytes=33, ChunkOverhead=12;
constexpr unsigned RowBytes=BitmapLayout::Width*3, ScanlineBytes=RowBytes+1;
constexpr uint32_t IHDR=0x49484452, IDAT=0x49444154, IEND=0x49454e44;
bool signature(const uint8_t *bytes, size_t size);
void header(uint8_t *bytes);
bool readHeader(FIL &file);
uint32_t readWord(const uint8_t *bytes);
void writeWord(uint8_t *bytes, uint32_t word);
// The caller has already placed the payload at chunk+8.
void sealChunk(uint8_t *chunk, uint32_t type, size_t payload);
}

// Screenshot encoding and viewing borrow the same 16 KiB arena as acquisition
// trials (CompressionArena). The foreground claim excludes DMA and any displayed trial frame.
class PngStream {
public:
    bool begin(scope::AcquisitionArena &arena, bool encode);
    void end();
    Deflater &deflater() { return *deflater_; } // While begun to encode.
    Inflater &inflater() { return *inflater_; } // While begun to decode.
    uint8_t *scanline() const { return scanline_; }
    uint8_t *allocate(size_t bytes) { return memory_.allocate(bytes); }

private:
    CompressionArena memory_;
    Deflater *deflater_=nullptr;
    Inflater *inflater_=nullptr;
    uint8_t *scanline_=nullptr;
};

class PngEncoder {
public:
    bool start(scope::AcquisitionArena &arena, const uint16_t *pixels);
    // May return zero bytes while building the next IDAT chunk.
    bool service(uint8_t *out, size_t capacity, size_t &bytes);
    void cancel() { stream_.end(); }
    bool complete() const { return complete_; }
    unsigned rows() const { return row_; }

private:
    void prepareRow();
    PngStream stream_;
    const uint16_t *pixels_=nullptr;
    unsigned row_=0;
    size_t prefix_=0;
    bool first_=true, chunkActive_=false, ended_=false, complete_=false;
};

class PngReader {
public:
    bool start(FIL &file, scope::AcquisitionArena &arena);
    bool service(FIL &file, uint8_t *previous, uint16_t *preview, bool fullSize);
    void cancel() { stream_.end(); }
    bool complete() const { return complete_; }
    unsigned rows() const { return row_; }

private:
    enum class Chunk : uint8_t { Data, Other, End, Bad };
    Chunk chunk();
    static bool more(void *reader, const uint8_t *&next, const uint8_t *&end); // The Inflater's source.
    bool commitRow(uint8_t *previous, uint16_t *preview, bool fullSize);
    PngStream stream_;
    Crc32 crc_;
    FIL *file_=nullptr; // During service().
    uint8_t *input_=nullptr;
    uint32_t remaining_=0;
    unsigned row_=0, previewRow_=0;
    bool seenData_=false, ended_=false, complete_=false;
};
}
