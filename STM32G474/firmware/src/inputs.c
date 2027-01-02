/* Which pin reaches which converter ( datasheet, table of pins; RM0440 figures 84 .. 88 and table 200 ), and the
   sharing of the converters. No register is touched here. */
#include <string.h>
#include "inputs.h"

/* channels of ADC1 .. ADC5; comparator, INPSEL */
const input_t inputs[INPUTS] = {
    [IN_A0]  = {0, 0,  {1, 1, 0, 0, 0},   3, 0},
    [IN_A1]  = {0, 1,  {2, 2, 0, 0, 0},   1, 0},
    [IN_A2]  = {0, 2,  {3, 0, 0, 0, 0},   0, 0},
    [IN_A3]  = {0, 3,  {4, 0, 0, 0, 0},   2, 1},
    [IN_A4]  = {0, 4,  {0, 17, 0, 0, 0},  0, 0},
    [IN_A5]  = {0, 5,  {0, 13, 0, 0, 0},  0, 0},
    [IN_A6]  = {0, 6,  {0, 3, 0, 0, 0},   0, 0},
    [IN_A7]  = {0, 7,  {0, 4, 0, 0, 0},   2, 0},
    [IN_A8]  = {0, 8,  {0, 0, 0, 0, 1},   0, 0},
    [IN_A9]  = {0, 9,  {0, 0, 0, 0, 2},   0, 0},
    [IN_B0]  = {1, 0,  {15, 0, 12, 0, 0}, 4, 0},
    [IN_B1]  = {1, 1,  {12, 0, 1, 0, 0},  1, 1},
    [IN_B2]  = {1, 2,  {0, 12, 0, 0, 0},  0, 0},
    [IN_B11] = {1, 11, {14, 14, 0, 0, 0}, 6, 0},
    [IN_B12] = {1, 12, {11, 0, 0, 3, 0},  0, 0},
    [IN_B13] = {1, 13, {0, 0, 5, 0, 0},   5, 0},
    [IN_B14] = {1, 14, {5, 0, 0, 4, 0},   7, 0},
    [IN_B15] = {1, 15, {0, 15, 0, 5, 0},  0, 0},
    [IN_C4]  = {2, 4,  {0, 5, 0, 0, 0},   0, 0},
};

/* Amplifier 4 makes the output of the generator. */
static const struct { uint8_t amp, input, sel; } amp_in[] = {
    {1, IN_A1, 0},  {3, IN_A1, 2},  {1, IN_A3, 1},  {1, IN_A7, 2},  {2, IN_A7, 0},  {3, IN_B0, 0},
    {2, IN_B0, 2},  {6, IN_B12, 0}, {3, IN_B13, 1}, {5, IN_B14, 0}, {2, IN_B14, 1},
};
/* the channel inside the chip that reads amplifier n on ADC1 .. ADC5: its output pin stays free */
static const uint8_t amp_out[7][CONVERTERS] = {
    {0},
    {13, 0, 0, 0, 0},
    {0, 16, 0, 0, 0},
    {0, 18, 13, 0, 0},
    {0},
    {0, 0, 0, 0, 3},
    {0, 0, 0, 17, 0},
};

int amp_sel(uint32_t amp, uint32_t input) {
    for (uint32_t i = 0; i < sizeof amp_in / sizeof amp_in[0]; i++)
        if (amp_in[i].amp == amp && amp_in[i].input == input) return amp_in[i].sel;
    return -1;
}

/* What the converters can do for one input: the channel on each, and whether 2.5 cycles of sampling are enough. */
typedef struct { uint8_t ch[CONVERTERS], smp[CONVERTERS], n; } reach_t;

typedef struct {
    reach_t reach[INPUTS];
    uint8_t at[INPUTS];                 /* the converter of each input that is on */
    uint8_t load[CONVERTERS];
    uint8_t limit;
} match_t;

/* A converter for input i: one with room, else one freed by moving another of its inputs. */
static int place(match_t *m, uint32_t mask, uint32_t i, uint32_t *seen) {
    for (uint32_t turn = 0; turn < 2; turn++)               /* the fast channels first */
        for (uint32_t a = 0; a < CONVERTERS; a++) {
            if (!m->reach[i].ch[a] || m->reach[i].smp[a] != turn || *seen & 1u << a) continue;
            if (m->load[a] < m->limit) {
                m->load[a]++;
                m->at[i] = (uint8_t)a;
                return 1;
            }
        }
    for (uint32_t a = 0; a < CONVERTERS; a++) {
        if (!m->reach[i].ch[a] || *seen & 1u << a) continue;
        *seen |= 1u << a;
        for (uint32_t j = 0; j < INPUTS; j++) {
            if (j == i || !(mask & 1u << j) || m->at[j] != a) continue;
            m->at[j] = 0xFF;
            if (place(m, mask, j, seen)) { m->at[i] = (uint8_t)a; return 1; }
            m->at[j] = (uint8_t)a;
        }
    }
    return 0;
}

void layout_make(uint32_t mask, const uint8_t gain[INPUTS], const uint32_t joined[CONVERTERS], uint32_t want,
                 layout_t *l) {
    match_t m;
    memset(&m, 0, sizeof m);
    memset(l, 0, sizeof *l);
    mask &= (1u << INPUTS) - 1u;
    if (!mask) return;

    uint32_t amps_taken = 1u << 4;
    for (uint32_t i = 0; i < INPUTS; i++) {
        if (!(mask & 1u << i)) continue;
        reach_t *r = &m.reach[i];
        if (gain[i]) {                                      /* through an amplifier: inside the chip, 6.5 cycles */
            for (uint32_t k = 0; k < sizeof amp_in / sizeof amp_in[0]; k++) {
                const uint32_t n = amp_in[k].amp;
                if (amp_in[k].input != i || amps_taken & 1u << n) continue;
                amps_taken |= 1u << n;
                l->amp[i] = (uint8_t)n;
                for (uint32_t a = 0; a < CONVERTERS; a++) { r->ch[a] = amp_out[n][a]; r->smp[a] = 1; }
                break;
            }
        }
        if (!l->amp[i]) {                                   /* every pin wired to this one carries the signal */
            uint32_t pins = 1u << i;
            for (uint32_t g = 0; g < CONVERTERS; g++) if (joined[g] & 1u << i) pins |= joined[g];
            for (uint32_t p = 0; p < INPUTS; p++) {
                if (!(pins & 1u << p)) continue;
                for (uint32_t a = 0; a < CONVERTERS; a++) {
                    const uint8_t ch = inputs[p].ch[a];
                    const uint8_t smp = ch > 5;             /* channels 1 .. 5 of a converter are its fast ones */
                    if (ch && (!r->ch[a] || smp < r->smp[a])) { r->ch[a] = ch; r->smp[a] = smp; }
                }
            }
        }
        for (uint32_t a = 0; a < CONVERTERS; a++) r->n += r->ch[a] != 0;
    }

    /* every input a converter, the longest sequence as short as it can be: inputs with less choice first */
    uint32_t n = 0;
    for (uint32_t i = 0; i < INPUTS; i++) n += (mask >> i) & 1u;
    for (m.limit = (uint8_t)((n + CONVERTERS - 1u) / CONVERTERS); ; m.limit++) {
        memset(m.load, 0, sizeof m.load);
        memset(m.at, 0xFF, sizeof m.at);
        int all = 1;
        for (uint32_t choice = 1; choice <= CONVERTERS && all; choice++)
            for (uint32_t i = 0; i < INPUTS && all; i++) {
                if (!(mask & 1u << i) || m.reach[i].n != choice) continue;
                uint32_t seen = 0;
                all = place(&m, mask, i, &seen);
            }
        if (all || m.limit >= SEQ_MOST) break;
    }

    /* the converters left over take an input in turn with its own one */
    uint8_t extra[CONVERTERS];
    memset(extra, 0xFF, sizeof extra);
    for (uint32_t i = 0; i < INPUTS; i++) if (mask & 1u << i && m.at[i] < CONVERTERS) l->ways[i] = 1;
    if (m.limit == 1)
        for (uint32_t a = 0; a < CONVERTERS; a++) {
            if (m.load[a]) continue;
            uint32_t best = INPUTS, fewest = want;
            for (uint32_t i = 0; i < INPUTS; i++)
                if (l->ways[i] && m.reach[i].ch[a] && l->ways[i] < fewest) { best = i; fewest = l->ways[i]; }
            if (best < INPUTS) { extra[a] = (uint8_t)best; l->ways[best]++; }
        }

    for (uint32_t a = 0; a < CONVERTERS; a++) {
        const uint32_t b = l->blocks;
        for (uint32_t i = 0; i < INPUTS; i++) {
            if (!(mask & 1u << i) || (m.at[i] != a && extra[a] != i)) continue;
            const uint32_t k = l->len[b]++;
            l->seq[b][k] = (uint8_t)i;
            l->ch[b][k] = m.reach[i].ch[a];
            l->smp[b][k] = l->ways[i] > 1 ? 0 : m.reach[i].smp[a];  /* in turn: all alike, and short */
        }
        if (l->len[b]) { l->adc[b] = (uint8_t)a; l->blocks++; }
    }
}
