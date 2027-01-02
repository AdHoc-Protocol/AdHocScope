#include "logic_enc.h"
#include <string.h>

#define RECORD ((uint32_t)sizeof(logic_head_t) + LOGIC_DATA + 4u)

/* The two feeding loops run from the CCM SRAM: no wait states, and a bus of their own beside the data's. */
#ifdef __arm__
#define FAST __attribute__((section(".ramfunc"), noinline))
#else
#define FAST
#endif

/* Two instants read as one word, at any instant. */
typedef uint32_t __attribute__((__may_alias__, __aligned__(2))) pair_t;

static inline uint32_t log2_of(uint32_t v) { return 31u - (uint32_t)__builtin_clz(v); }

/* The order of the gap codes for records of `changes` changes in `instants`. */
static uint8_t order_for(uint32_t instants, uint32_t changes) {
    const uint32_t mean = instants / (changes + 1u);
    const uint32_t order = mean < 4u ? 0 : log2_of(mean) - 1u;
    return (uint8_t)(order > 15u ? 15u : order);
}

void logic_start(logic_enc_t *e, uint16_t mask, uint8_t *store, uint32_t size) {
    memset(e, 0, sizeof *e);
    e->mask = mask;
    e->store = store;
    e->size = e->wrap = size;
    e->code = LOGIC_EDGES;
    e->order = 4;
    for (uint32_t pin = 0; pin < 16u; pin++) {
        if (!(mask >> pin & 1u)) continue;
        const uint8_t down = (uint8_t)(pin - e->lines);
        if (!e->runs || e->run[e->runs - 1u].down != down) e->run[e->runs++].down = down;
        e->run[e->runs - 1u].take |= (uint16_t)(1u << e->lines);
        e->index[pin] = e->lines++;
    }
    e->line_bits = (uint8_t)(e->lines > 1u ? log2_of(e->lines - 1u) + 1u : 0);
}

/* ---------------------------------------------------------------- the store */

static uint32_t rounded(uint32_t bytes) { return ((uint32_t)sizeof(logic_head_t) + bytes + 3u) & ~3u; }

/* Room for a whole record at `write`, 0 - none. */
static logic_head_t *reserve(logic_enc_t *e) {
    if (!e->count) {                                        /* empty: from the beginning */
        e->write = e->next = e->read = 0;
        e->wrap = e->size;
    }
    if (e->write >= e->read && e->wrap == e->size) {        /* not round yet */
        if (e->size - e->write >= RECORD) return (logic_head_t *)(e->store + e->write);
        if (e->read <= RECORD) return 0;
        e->wrap = e->write;
        e->write = 0;
    }
    return e->read - e->write > RECORD ? (logic_head_t *)(e->store + e->write) : 0;
}

const logic_head_t *logic_next(logic_enc_t *e) {
    if (!e->pending) return 0;
    if (e->next >= e->wrap) e->next = 0;
    const logic_head_t *h = (const logic_head_t *)(e->store + e->next);
    e->next += rounded(h->bytes);
    e->pending--;
    return h;
}

void logic_sent(logic_enc_t *e) {
    if (e->count <= e->pending) return;
    if (e->read >= e->wrap) {
        e->read = 0;
        e->wrap = e->size;
    }
    const logic_head_t *h = (const logic_head_t *)(e->store + e->read);
    e->read += rounded(h->bytes);
    e->count--;
}

/* ---------------------------------------------------------------- records */


static int open_record(logic_enc_t *e, uint16_t first, uint32_t first_index, uint32_t *lost) {
    logic_head_t *h = reserve(e);
    if (!h) return 0;
    memset(h, 0, sizeof *h);
    h->first_index = first_index;
    h->lost = *lost;
    *lost = 0;
    h->first = e->state = (uint16_t)(first & e->mask);
    h->code = e->code;
    h->order = e->code == LOGIC_EDGES ? e->order : 0;
    e->head = h;
    e->out = (uint8_t *)(h + 1);
    e->end = e->out + LOGIC_DATA;
    e->acc = e->fill = e->last = e->changes = 0;
    return 1;
}

void logic_close(logic_enc_t *e) {
    logic_head_t *h = e->head;
    if (!h) return;
    if (e->fill) *e->out++ = (uint8_t)e->acc;
    h->bytes = (uint16_t)(e->out - (uint8_t *)(h + 1));
    /* how the next one is made: whichever would have been shorter for this one */
    const uint32_t plain = (uint32_t)h->instants * e->lines;
    if (h->code == LOGIC_EDGES) {
        e->code = 8u * h->bytes > plain ? LOGIC_PACKED : LOGIC_EDGES;
        e->order = order_for(h->instants, h->edges);
    } else if (e->changes * (e->line_bits + 5u) * 4u < plain * 3u) {
        e->code = LOGIC_EDGES;
        e->order = order_for(h->instants, e->changes);
    }
    e->write += rounded(h->bytes);
    e->count++;
    e->pending++;
    e->head = 0;
}

/* Up to 16 bits, the lowest first, into an accumulator that holds fewer than 16: the feeding loops keep it and the
   pointer in registers, one store per halfword. */
#define PUSH(value, bits) do {                          \
        acc |= (uint32_t)(value) << fill;               \
        fill += (bits);                                 \
        if (fill >= 16u) {                              \
            const uint16_t half = (uint16_t)acc;        \
            __builtin_memcpy(out, &half, 2);            \
            out += 2;                                   \
            acc >>= 16;                                 \
            fill -= 16u;                                \
        }                                               \
    } while (0)

/* What is left of a feeding goes to whole bytes: fewer than 8 bits stay. */
#define SETTLE() do {                                   \
        if (fill >= 8u) {                               \
            *out++ = (uint8_t)acc;                      \
            acc >>= 8;                                  \
            fill -= 8u;                                 \
        }                                               \
        e->acc = acc;                                   \
        e->fill = fill;                                 \
        e->out = out;                                   \
    } while (0)

/* The instants of s[0 .. n) as what toggles; gives back how many went in, fewer - the record is full. `one` is a
   constant at both calls: a loop of its own for one line and one for several, each with the registers to itself. */
static inline __attribute__((always_inline)) uint32_t edges_of(logic_enc_t *e, const uint16_t *s, uint32_t n, int one) {
    logic_head_t *h = e->head;
    const uint32_t mask = e->mask, mask2 = mask * 0x10001u, order = h->order, line_bits = e->line_bits;
    const uint32_t low = (1u << order) - 1u, at = h->instants;
    const uint8_t *const index = e->index, *const stop = e->end - LOGIC_MARGIN;
    uint32_t state = e->state, state2 = state * 0x10001u, edges = h->edges, i = 0;
    uint32_t last = e->last - at;                           /* counted as i is; wraps below zero */
    uint32_t acc = e->acc, fill = e->fill;
    uint8_t *out = e->out;
    while (i < n) {
        /* On to the next instant at which a line differs: eight at a time, four words. */
        while (i + 8u <= n) {
            const pair_t *p = (const pair_t *)(s + i);
            uint32_t a = (p[0] ^ state2) & mask2;
            const uint32_t b = (p[1] ^ state2) & mask2, c = (p[2] ^ state2) & mask2, d = (p[3] ^ state2) & mask2;
            if (a | b | c | d) {                            /* it is here: the word, then the half of it */
                if (!a) {
                    i += 2u;
                    a = b;
                    if (!a) {
                        i += 2u;
                        a = c;
                        if (!a) {
                            i += 2u;
                            a = d;
                        }
                    }
                }
                if (!(a & 0xFFFFu)) i++;
                goto change;
            }
            i += 8u;
        }
        while (i < n && !((s[i] ^ state) & mask)) i++;
        if (i == n) break;
change:;
        if (out > stop) break;                              /* the record is full */
        uint32_t x = (s[i] ^ state) & mask;
        state ^= x;
        state2 = state * 0x10001u;
        uint32_t gap = i - last;
        last = i;
        i++;
        if (one) {                                          /* an edge says only when */
            const uint32_t v = (gap >> order) + 1u, size = log2_of(v), bits = 2u * size + 1u + order;
            const uint32_t rest = v ^ 1u << size;
            if (bits <= 16u) {
                PUSH(1u << size | rest << (size + 1u) | (gap & low) << (2u * size + 1u), bits);
            } else {
                PUSH(1u << size, size + 1u);
                PUSH(rest, size);
                PUSH(gap & low, order);
            }
            edges++;
            continue;
        }
        do {
            const uint32_t line = index[__builtin_ctz(x)], v = (gap >> order) + 1u, size = log2_of(v);
            const uint32_t head = line_bits + size + 1u, bits = head + size + order;
            const uint32_t rest = v ^ 1u << size;
            if (bits <= 16u) {                              /* the usual edge: all of it at once */
                PUSH(line | 1u << (head - 1u) | rest << head | (gap & low) << (head + size), bits);
            } else {                                        /* a long gap: piece by piece, 16 bits each at the most */
                PUSH(line, line_bits);
                PUSH(1u << size, size + 1u);
                PUSH(rest, size);
                PUSH(gap & low, order);
            }
            edges++;
            gap = 0;
            x &= x - 1u;
        } while (x);
    }
    SETTLE();
    e->state = (uint16_t)state;
    e->last = last + at;
    h->edges = (uint16_t)edges;
    h->instants = (uint16_t)(at + i);
    return i;
}

static FAST uint32_t feed_one(logic_enc_t *e, const uint16_t *s, uint32_t n) { return edges_of(e, s, n, 1); }
static FAST uint32_t feed_edges(logic_enc_t *e, const uint16_t *s, uint32_t n) { return edges_of(e, s, n, 0); }

/* The instants of s[0 .. n) as the bits of the lines; n fits the record. */
static FAST void feed_packed(logic_enc_t *e, const uint16_t *s, uint32_t n) {
    const uint32_t mask = e->mask, lines = e->lines, runs = e->runs, down = e->run[0].down, take = e->run[0].take;
    uint32_t state = e->state, changes = 0, acc = e->acc, fill = e->fill;
    uint8_t *out = e->out;
    for (uint32_t i = 0; i < n; i++) {
        const uint32_t x = s[i] & mask;
        changes += x != state;
        state = x;
        uint32_t v = x >> down & take;
        for (uint32_t r = 1; r < runs; r++) v |= x >> e->run[r].down & e->run[r].take;
        PUSH(v, lines);
    }
    SETTLE();
    e->state = (uint16_t)state;
    e->changes += changes;
    e->head->instants = (uint16_t)(e->head->instants + n);
}

uint32_t logic_feed(logic_enc_t *e, const uint16_t *s, uint32_t n, uint32_t first_index, uint32_t *lost) {
    uint32_t taken = 0;
    while (taken < n) {
        const int fresh = !e->head;
        if (fresh && !open_record(e, s[taken], first_index + taken, lost)) break;
        logic_head_t *h = e->head;
        uint32_t some = n - taken, done;
        if (h->code == LOGIC_EDGES) {
            const uint32_t room = LOGIC_INSTANTS - h->instants;
            if (some > room) some = room;
            if (some > 1024u) some = 1024u;                 /* looks now and then whether packed would be shorter */
            if (fresh) {                                    /* the first instant is the state the record begins with */
                h->instants = 1;
                taken++;
                some--;
            }
            done = e->lines == 1u ? feed_one(e, s + taken, some) : feed_edges(e, s + taken, some);
            taken += done;
            const uint32_t bits = 8u * (uint32_t)(e->out - (uint8_t *)(h + 1));
            if (done < some || h->instants == LOGIC_INSTANTS || bits > (uint32_t)h->instants * e->lines + 1024u)
                logic_close(e);
        } else {
            uint32_t most = LOGIC_DATA * 8u / e->lines;
            if (most > LOGIC_INSTANTS) most = LOGIC_INSTANTS;
            if (some > most - h->instants) some = most - h->instants;
            feed_packed(e, s + taken, some);
            taken += some;
            if (h->instants == most) logic_close(e);
        }
    }
    return taken;
}
