#include "openosc/screenshot/png.hpp"
#include <algorithm>
#include <cstdlib>
#include <cstring>

namespace openosc::screenshot {
namespace {
constexpr unsigned InputBytes=512;

bool readExact(FIL &file, void *data, UINT size) {
    UINT read=0;
    return f_read(&file,data,size,&read)==FR_OK && read==size;
}

uint8_t paeth(uint8_t left, uint8_t above, uint8_t corner) {
    const int fromLeft=int(above)-corner, fromAbove=int(left)-corner;
    const int dl=std::abs(fromLeft), da=std::abs(fromAbove), dc=std::abs(fromLeft+fromAbove);
    return dl<=da && dl<=dc ? left : da<=dc ? above : corner;
}
}

bool PngReader::start(FIL &file, scope::AcquisitionArena &arena) {
    if (!png::readHeader(file) || !stream_.begin(arena,false)) return false;
    input_=stream_.allocate(InputBytes);
    if (!input_) { cancel(); return false; }
    remaining_=0;
    row_=previewRow_=0;
    seenData_=ended_=complete_=false;
    stream_.inflater().begin(&more,this);
    return true;
}

// The next chunk: the header of an IDAT, whose data follows; an ancillary one skipped; or the end.
PngReader::Chunk PngReader::chunk() {
    using namespace png;
    FIL &file=*file_;
    uint8_t head[8];
    if (!readExact(file,head,sizeof head)) return Chunk::Bad;
    const uint32_t size=readWord(head), type=readWord(head+4);
    const auto left=f_size(&file)-f_tell(&file);
    if (left<4 || size>left-4) return Chunk::Bad;
    if (type==IEND) {
        uint8_t checksum[4];
        return size || left!=4 || !readExact(file,checksum,sizeof checksum) ||
            readWord(checksum)!=Crc32::compute(head+4,4) ? Chunk::Bad : Chunk::End;
    }
    if (type!=IDAT) // Ancillary chunks may precede or follow the image stream.
        return (head[4]&0x20) && (!seenData_ || ended_) && f_lseek(&file,f_tell(&file)+size+4)==FR_OK
            ? Chunk::Other : Chunk::Bad;
    if (ended_ && size) return Chunk::Bad;
    seenData_=true;
    remaining_=size;
    crc_=Crc32{};
    crc_.update(head+4,4);
    if (!size) {
        uint8_t checksum[4];
        if (!readExact(file,checksum,sizeof checksum) || readWord(checksum)!=crc_.value()) return Chunk::Bad;
    }
    return Chunk::Data;
}

bool PngReader::more(void *reader, const uint8_t *&next, const uint8_t *&end) {
    using namespace png;
    auto &self=*static_cast<PngReader *>(reader);
    while (!self.remaining_) { // The stream is not over: the image may not end here.
        const Chunk kind=self.chunk();
        if (kind==Chunk::End || kind==Chunk::Bad) return false;
    }
    FIL &file=*self.file_;
    const unsigned count=std::min<uint32_t>(self.remaining_,InputBytes);
    if (!readExact(file,self.input_,count)) return false;
    self.crc_.update(self.input_,count);
    self.remaining_-=count;
    if (!self.remaining_) {
        uint8_t checksum[4];
        if (!readExact(file,checksum,sizeof checksum) || readWord(checksum)!=self.crc_.value()) return false;
    }
    next=self.input_;
    end=self.input_+count;
    return true;
}

bool PngReader::commitRow(uint8_t *previous, uint16_t *preview, bool fullSize) {
    if (row_==BitmapLayout::Height) return false;
    uint8_t *line=stream_.scanline();
    const unsigned filter=*line++;
    if (filter>4) return false;
    if (filter) {
        for (unsigned i=0; i<png::RowBytes; ++i) {
            const uint8_t left=i>=3 ? line[i-3] : 0;
            const uint8_t above=row_ ? previous[i] : 0;
            const uint8_t corner=row_ && i>=3 ? previous[i-3] : 0;
            unsigned prediction=0;
            switch (filter) {
            case 1: prediction=left; break;
            case 2: prediction=above; break;
            case 3: prediction=(unsigned(left)+above)/2; break;
            case 4: prediction=paeth(left,above,corner); break;
            }
            line[i]=uint8_t(line[i]+prediction);
        }
    }
    const unsigned height=fullSize ? BitmapLayout::Height : BitmapLayout::PreviewHeight;
    if (previewRow_*BitmapLayout::Height/height==row_) {
        const unsigned width=fullSize ? BitmapLayout::Width : BitmapLayout::PreviewWidth;
        auto *target=preview+previewRow_++*width;
        for (unsigned x=0; x<width; ++x) {
            const auto *pixel=line+(x*BitmapLayout::Width/width)*3;
            target[x]=uint16_t((pixel[0]>>3)<<11)|uint16_t((pixel[1]>>2)<<5)|(pixel[2]>>3);
        }
    }
    std::memcpy(previous,line,png::RowBytes);
    ++row_;
    return true;
}

bool PngReader::service(FIL &file, uint8_t *previous, uint16_t *preview, bool fullSize) {
    file_=&file;
    for (unsigned step=0; step<8 && !complete_; ++step) {
        if (row_<BitmapLayout::Height) { // A scanline a step.
            if (!stream_.inflater().read(stream_.scanline(),png::ScanlineBytes) || !commitRow(previous,preview,fullSize))
                return false;
        } else if (!ended_) { // The stream ends with its IDAT.
            if (!stream_.inflater().finish() || !stream_.inflater().exhausted() || remaining_) return false;
            ended_=true;
        } else {
            const Chunk kind=chunk();
            if (kind==Chunk::Bad) return false;
            if (kind==Chunk::End) {
                stream_.end();
                complete_=true;
            }
        }
    }
    return true;
}
}
