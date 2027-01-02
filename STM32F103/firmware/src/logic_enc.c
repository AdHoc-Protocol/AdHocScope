/* The coder of the stream of the logic inputs, after that of AdHocG474 ( logic_enc.c there ): here the lines are eight
   and always all taken, an instant is a byte, and a quiet line is passed sixteen instants at a time. On a Cortex-M3 at
   72 MHz a quiet instant takes 2 cycles, a change 100 to 150. */
#include "logic_enc.h"

/* Four instants read as one word, at any instant. */
typedef uint32_t __attribute__((__may_alias__, __aligned__(1))) quad_t;

static inline uint32_t log2_of(uint32_t v) { return 31u - (uint32_t)__builtin_clz(v); }

/* The order of the gap codes for records of `changes` changes in `instants`. */
static uint8_t order_for(uint32_t instants, uint32_t changes) {
    const uint32_t mean = instants / (changes + 1u);
    const uint32_t order = mean < 4u ? 0 : log2_of(mean) - 1u;
    return (uint8_t)(order > 15u ? 15u : order);
}

void logic_reset(logic_enc_t *e) {
    e->open = 0;
    e->code = LOGIC_EDGES;
    e->order = 4;
}

void logic_open(logic_enc_t *e, logic_record_t *r, uint8_t first, uint32_t first_index, uint32_t lost) {
    r->first_index = first_index;
    r->lost = lost;
    r->instants = 1;                        /* the first instant is the state the record begins with */
    r->edges = r->bytes = 0;
    r->first = r->data[0] = first;
    r->code = e->code;
    r->order = e->code == LOGIC_EDGES ? e->order : 0;
    e->open = r;
    e->out = r->data;
    e->acc = e->fill = e->last = e->changes = 0;
    e->state = first;
}

void logic_close(logic_enc_t *e) {
    logic_record_t *r = e->open;
    if (!r) return;
    /* how the next one is made: edges are shorter and still quick enough while few instants change */
    if (r->code == LOGIC_EDGES) {
        if (e->fill) *e->out++ = (uint8_t)e->acc;
        r->bytes = (uint16_t)(e->out - r->data);
        e->code = 2u * r->edges > r->instants ? LOGIC_PACKED : LOGIC_EDGES;
        e->order = order_for(r->instants, r->edges);
    } else {
        r->bytes = r->instants;
        if (3u * e->changes < r->instants) {
            e->code = LOGIC_EDGES;
            e->order = order_for(r->instants, e->changes);
        }
    }
    e->open = 0;
}

/* Up to 16 bits, the lowest first, into an accumulator that holds fewer than 16. */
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

__attribute__((optimize("O2")))
static uint32_t feed_edges(logic_enc_t *e, const uint8_t *s, uint32_t n) {
    logic_record_t *const r = e->open;
    const uint32_t at = r->instants, order = r->order, low = (1u << order) - 1u;
    const uint8_t *const stop = r->data + LOGIC_DATA - LOGIC_MARGIN;
    uint32_t state = e->state, state4 = state * 0x01010101u, edges = r->edges, i = 0;
    uint32_t last = e->last - at;                       /* counted as i is; wraps below zero */
    uint32_t acc = e->acc, fill = e->fill;
    uint8_t *out = e->out;
    while (i < n) {
        /* On to the next instant at which a line differs: sixteen at a time, four words. */
        while (i + 16u <= n) {
            const quad_t *p = (const quad_t *)(s + i);
            uint32_t a = p[0] ^ state4;
            const uint32_t b = p[1] ^ state4, c = p[2] ^ state4, d = p[3] ^ state4;
            if (a | b | c | d) {                        /* it is here: the word, then the byte of it */
                if (!a) {
                    i += 4u;
                    a = b;
                    if (!a) {
                        i += 4u;
                        a = c;
                        if (!a) {
                            i += 4u;
                            a = d;
                        }
                    }
                }
                i += (uint32_t)__builtin_ctz(a) >> 3;
                goto change;
            }
            i += 16u;
        }
        while (i < n && s[i] == state) i++;
        if (i == n) break;
change:;
        if (out > stop) break;                          /* the record is full */
        uint32_t x = s[i] ^ state;
        state ^= x;
        state4 = state * 0x01010101u;
        uint32_t gap = i - last;
        last = i;
        i++;
        do {
            const uint32_t line = (uint32_t)__builtin_ctz(x), v = (gap >> order) + 1u, size = log2_of(v);
            const uint32_t head = 3u + size + 1u, bits = head + size + order;
            const uint32_t rest = v ^ 1u << size;
            if (bits <= 16u) {                          /* the usual edge: all of it at once */
                PUSH(line | 1u << (head - 1u) | rest << head | (gap & low) << (head + size), bits);
            } else {                                    /* a long gap: piece by piece */
                PUSH(line, 3u);
                PUSH(1u << size, size + 1u);
                PUSH(rest, size);
                PUSH(gap & low, order);
            }
            edges++;
            gap = 0;
            x &= x - 1u;
        } while (x);
    }
    /* what is left of a feeding goes to whole bytes: fewer than 8 bits stay */
    if (fill >= 8u) {
        *out++ = (uint8_t)acc;
        acc >>= 8;
        fill -= 8u;
    }
    e->acc = acc;
    e->fill = fill;
    e->out = out;
    e->state = (uint8_t)state;
    e->last = last + at;
    r->edges = (uint16_t)edges;
    r->instants = (uint16_t)(at + i);
    return i;
}

uint32_t logic_feed(logic_enc_t *e, const uint8_t *s, uint32_t n) {
    logic_record_t *const r = e->open;
    const uint32_t room = (r->code == LOGIC_EDGES ? LOGIC_INSTANTS : LOGIC_DATA) - r->instants;
    if (n > room) n = room;
    if (r->code == LOGIC_EDGES) return feed_edges(e, s, n);
    uint8_t *const data = r->data + r->instants;
    uint32_t state = e->state, changes = 0;
    for (uint32_t i = 0; i < n; i++) {
        const uint32_t x = s[i];
        data[i] = (uint8_t)x;
        changes += x != state;
        state = x;
    }
    e->state = (uint8_t)state;
    e->changes += changes;
    r->instants = (uint16_t)(r->instants + n);
    return n;
}
