#include "openosc/scpi/engine.hpp"
#include <cstring>

namespace openosc::scpi {
namespace {
// `text` is `word` in full or in its short form, the capitals of it, in any case.
bool word(const char *&text, const char *full) {
    const auto lower = [](char c) { return c >= 'A' && c <= 'Z' ? char(c + 32) : c; };
    size_t capitals = 0, size = 0;
    while (full[size]) { if (full[size] >= 'A' && full[size] <= 'Z') capitals = size + 1; ++size; }
    size_t n = 0;
    while (n < size && text[n] && lower(text[n]) == lower(full[n])) ++n;
    if (n != size && n != capitals) return false;
    text += n;
    return true;
}
} // namespace

size_t Engine::feed(const uint8_t *data, size_t size, uint32_t now) {
    if (tunneled_) return tunnel_->feed(data, size);
    return size && feed(data[0], now) ? 1 : 0;
}
bool Engine::feed(uint8_t byte, uint32_t) {
    if (tunneled_) return tunnel_->feed(&byte, 1) != 0;
    if (byte == '\n') { line(); length_ = 0; }
    else if (byte != '\r' && length_ < sizeof line_) line_[length_++] = char(byte); // A longer line is none of ours.
    return true;
}
// "SYSTem:ADHoc" hands the stream to the tunnel and answers "ADHOC 1"; "SYSTem:ADHoc?" answers 1. Nothing else is said.
void Engine::line() {
    if (length_ >= sizeof line_) return;
    line_[length_] = 0;
    const char *text = line_;
    while (*text == ' ' || *text == ':') ++text;
    if (!word(text, "SYSTem") || *text++ != ':' || !word(text, "ADHoc") || !tunnel_) return;
    const bool query = *text == '?';
    if (query) ++text;
    while (*text == ' ') ++text;
    if (*text) return;
    if (!query && !tunnel_->open(backend_)) return; // Another stream holds the session.
    const char *reply = query ? "1\n" : "ADHOC 1\n";
    replySize_ = uint8_t(std::strlen(reply));
    std::memcpy(reply_, reply, replySize_);
    replyAt_ = 0;
    tunneled_ = !query;
}
void Engine::poll(uint32_t now) {
    if (tunneled_) tunnel_->poll(now);
}
size_t Engine::read(uint8_t *output, size_t capacity) {
    if (!output) return 0;
    if (replyAt_ < replySize_) {
        size_t n = 0;
        while (n < capacity && replyAt_ < replySize_) output[n++] = uint8_t(reply_[replyAt_++]);
        return n;
    }
    return tunneled_ ? tunnel_->read(output, capacity) : 0;
}
size_t Engine::available() const {
    return size_t(replySize_ - replyAt_) + unsigned(tunneled_ && tunnel_->pending());
}
void Engine::reset() {
    if (tunneled_) { tunnel_->close(); tunneled_ = false; }
    length_ = replyAt_ = replySize_ = 0;
    backend_.endSession();
}
} // namespace openosc::scpi
