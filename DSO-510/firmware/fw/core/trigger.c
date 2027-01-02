#include "trigger.h"
#include "samples.h"

int trigger_hysteresis(const uint8_t *buf, int n) {
    int mn, mx;
    samples_range(buf, n > 0 ? (uint32_t)n : 0, &mn, &mx);
    /* an eighth of the swing, against the noise; and at least a quarter of it, but no more than 4 codes are asked for
       that way: a signal of a few codes must still be able to arm */
    int swing = mx - mn, h = swing / 8, least = swing / 4;
    least = least < 1 ? 1 : least > 4 ? 4 : least;
    return h > least ? h : least;
}

int trigger_find_last(const uint8_t *buf, int from, int to, int level, int hyst, edge_t edge) {
    int last = -1, t;
    while ((t = trigger_find(buf, from, to, level, hyst, edge)) >= 0) { last = t; from = t + 1; }
    return last;
}

int trigger_find(const uint8_t *buf, int from, int to, int level, int hyst, edge_t edge) {
    int armed = 0;
    for (int i = from < 0 ? 0 : from; i < to; i++) {
        int v = buf[i];
        if (edge == EDGE_RISING) {
            if (v <= level - hyst) armed = 1;
            else if (armed && v >= level) return i;
        } else {
            if (v >= level + hyst) armed = 1;
            else if (armed && v <= level) return i;
        }
    }
    return -1;
}
