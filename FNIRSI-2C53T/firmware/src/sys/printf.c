/*
 * snprintf for the instrument's screen and shell: flags - + 0 space #, width and precision ( * too ), lengths h hh l
 * ll z, conversions d i u x X o c s p f %. %f is done in single precision, as the values it shows are.
 */
#include <stdarg.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

typedef struct { char *to; size_t room, length; } sink_t;

static inline void put(sink_t *s, char c)
{
    if (s->length + 1 < s->room) s->to[s->length] = c;
    s->length++;
}

static void pad(sink_t *s, char c, int n) { while (n-- > 0) put(s, c); }

#define LEFT  1u
#define PLUS  2u
#define ZERO  4u
#define SPACE 8u
#define ALT   16u

/* `prefix` ( sign, 0x ), then `zeros` zeros, then the text, in a field of `width`. */
static void field(sink_t *s, unsigned flags, int width, const char *prefix, int zeros, const char *text, int n)
{
    int head = (int)strlen(prefix), used = head + zeros + n;
    if (!(flags & (LEFT | ZERO))) pad(s, ' ', width - used);
    while (*prefix) put(s, *prefix++);
    if ((flags & ZERO) && !(flags & LEFT)) pad(s, '0', width - used);
    pad(s, '0', zeros);
    for (int i = 0; i < n; i++) put(s, text[i]);
    if (flags & LEFT) pad(s, ' ', width - used);
}

/* The digits of `v`, ending at `end`; returns where they begin. */
static char *digits(char *end, unsigned long long v, unsigned base, const char *set)
{
    if (v <= 0xFFFFFFFFull) {                   /* the usual case: no 64-bit division */
        uint32_t w = (uint32_t)v;
        do { *--end = set[w % base]; w /= base; } while (w);
    } else {
        do { *--end = set[v % base]; v /= base; } while (v);
    }
    return end;
}

int vsnprintf(char *to, size_t room, const char *format, va_list ap)
{
    sink_t s = { to, room, 0 };
    for (const char *f = format; *f; f++) {
        if (*f != '%') { put(&s, *f); continue; }
        unsigned flags = 0;
        for (;;) {
            char c = *++f;
            if (c == '-') flags |= LEFT;
            else if (c == '+') flags |= PLUS;
            else if (c == '0') flags |= ZERO;
            else if (c == ' ') flags |= SPACE;
            else if (c == '#') flags |= ALT;
            else break;
        }
        int width = 0, precision = -1, longs = 0;
        if (*f == '*') { width = va_arg(ap, int); f++; if (width < 0) { flags |= LEFT; width = -width; } }
        else while (*f >= '0' && *f <= '9') width = width * 10 + (*f++ - '0');
        if (*f == '.') {
            f++;
            precision = 0;
            if (*f == '*') { precision = va_arg(ap, int); f++; }
            else while (*f >= '0' && *f <= '9') precision = precision * 10 + (*f++ - '0');
        }
        for (;; f++) {
            if (*f == 'l') longs++;
            else if (*f == 'z' || *f == 't' || *f == 'j') longs = *f == 'j' ? 2 : 1;
            else if (*f != 'h') break;
        }
        char buffer[32], *end = buffer + sizeof(buffer), *begin;
        const char *set = "0123456789abcdef", *prefix = "";
        unsigned long long v;
        unsigned base = 10;
        switch (*f) {
        case 'd':
        case 'i': {
            long long n = longs > 1 ? va_arg(ap, long long) : longs ? va_arg(ap, long) : va_arg(ap, int);
            v = n < 0 ? 0ull - (unsigned long long)n : (unsigned long long)n;
            prefix = n < 0 ? "-" : flags & PLUS ? "+" : flags & SPACE ? " " : "";
            goto number;
        }
        case 'X': set = "0123456789ABCDEF"; base = 16; goto unsigned_number;
        case 'x': base = 16; goto unsigned_number;
        case 'o': base = 8; goto unsigned_number;
        case 'u':
        unsigned_number:
            v = longs > 1 ? va_arg(ap, unsigned long long) : longs ? va_arg(ap, unsigned long) : va_arg(ap, unsigned);
            if ((flags & ALT) && v) prefix = base == 16 ? (*f == 'X' ? "0X" : "0x") : base == 8 ? "0" : "";
            goto number;
        case 'p':
            v = (uintptr_t)va_arg(ap, void *);
            base = 16;
            prefix = "0x";
        number:
            begin = precision == 0 && !v ? end : digits(end, v, base, set);
            if (precision >= 0) flags &= ~ZERO;
            field(&s, flags, width, prefix, precision > (int)(end - begin) ? precision - (int)(end - begin) : 0, begin, (int)(end - begin));
            break;
        case 'f':
        case 'F': {
            float x = (float)va_arg(ap, double);
            int places = precision < 0 ? 6 : precision > 7 ? 7 : precision;
            if (__builtin_signbitf(x)) { prefix = "-"; x = -x; }
            else if (flags & PLUS) prefix = "+";
            else if (flags & SPACE) prefix = " ";
            if (__builtin_isnan(x)) { field(&s, flags & LEFT, width, "", 0, "nan", 3); break; }
            if (!(x < 4.0e9f)) { field(&s, flags & LEFT, width, prefix, 0, "inf", 3); break; }
            uint32_t scale = 1;
            for (int i = 0; i < places; i++) scale *= 10u;
            uint32_t whole = (uint32_t)x, part = (uint32_t)((x - (float)whole) * (float)scale + 0.5f);
            if (part >= scale) { part -= scale; whole++; }
            begin = end;
            if (places) {
                for (int i = 0; i < places; i++) { *--begin = (char)('0' + part % 10u); part /= 10u; }
                *--begin = '.';
            }
            begin = digits(begin, whole, 10, set);
            field(&s, flags, width, prefix, 0, begin, (int)(end - begin));
            break;
        }
        case 'c':
            buffer[0] = (char)va_arg(ap, int);
            field(&s, flags & LEFT, width, "", 0, buffer, 1);
            break;
        case 's': {
            const char *t = va_arg(ap, const char *);
            if (!t) t = "(null)";
            int n = 0;
            while ((precision < 0 || n < precision) && t[n]) n++;
            field(&s, flags & LEFT, width, "", 0, t, n);
            break;
        }
        case 0: f--; break;
        default: put(&s, *f); break;            /* %% and what is not known */
        }
    }
    if (room) to[s.length < room ? s.length : room - 1] = 0;
    return (int)s.length;
}

int snprintf(char *to, size_t room, const char *format, ...)
{
    va_list ap;
    va_start(ap, format);
    int n = vsnprintf(to, room, format, ap);
    va_end(ap);
    return n;
}
