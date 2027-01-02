#pragma once
// The shared scratch of the foreground: one text-or-bytes buffer and one theme, off the stack.
#include "openosc/settings/theme.hpp"
#include <cstddef>
#include <new>

namespace openosc {
class ScratchWorkspace {
public:
    // The companion's bus buffer and the upload check take their room from here.
    static constexpr size_t TextCapacity = 10241;
    class Text {
    public:
        Text() : data_(acquireText()) {}
        ~Text() { if (data_) releaseText(); }
        Text(const Text &) = delete;
        Text &operator=(const Text &) = delete;
        explicit operator bool() const { return data_ != nullptr; }
        char *data() const { return data_; }
        static constexpr size_t capacity() { return TextCapacity; }
    private:
        char *data_;
    };
    class ThemeLease {
    public:
        ThemeLease() : storage_(acquireTheme()) {}
        ~ThemeLease() {
            if (!storage_) return;
            destroy();
            releaseTheme();
        }
        ThemeLease(const ThemeLease &) = delete;
        ThemeLease &operator=(const ThemeLease &) = delete;
        explicit operator bool() const { return storage_ != nullptr; }
        template <class Make> Theme &make(Make make) {
            destroy();
            theme_ = new (storage_) Theme(make());
            return *theme_;
        }
    private:
        void destroy() { if (theme_) { theme_->~Theme(); theme_ = nullptr; } }
        void *storage_;
        Theme *theme_ = nullptr;
    };
    static bool idle();
    static bool textHeld();
    static char *borrowText(void (*reclaim)());
    static void returnText();
private:
    static char *acquireText();
    static void releaseText();
    static void *acquireTheme();
    static void releaseTheme();
};
} // namespace openosc
