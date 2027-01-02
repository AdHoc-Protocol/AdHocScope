#include "logic.h"

logic_level_t logic_level(const uint8_t *buf, int n, int threshold, int zero_code) {
    int lo = 255, hi = 0;
    for (int i = 0; i < n; i++) {
        if (buf[i] < lo) lo = buf[i];
        if (buf[i] > hi) hi = buf[i];
    }
    int swing = hi > lo ? hi - lo : 0;
    int level = threshold ? threshold : swing >= 8 ? (lo + hi) / 2 : zero_code + 12;
    int width = swing / 8 < 3 ? 3 : swing / 8;
    logic_level_t l = {level + width / 2, level + width / 2 - width};
    return l;
}

void logic_spans(const uint8_t *buf, int n, int start, uint32_t spc_q8, logic_level_t level, int low, int high,
                 span_t *out, int ncols) {
    int next = 0, state = n > 0 && buf[0] > (level.up + level.down) / 2;    /* the first sample not yet read */
    for (int x = 0; x < ncols; x++) {
        span_t s = {-1, -1};
        int a = start + (int)(((uint32_t)x * spc_q8) >> 8);
        int b = start + (int)(((uint32_t)(x + 1) * spc_q8) >> 8);
        if (b <= a) b = a + 1;
        if (a >= 0 && a < n) {
            if (b > n) b = n;
            for (; next < a; next++) state = state ? buf[next] >= level.down : buf[next] > level.up;
            int was_low = !state, was_high = state;                          /* the column joins the one before it */
            for (; next < b; next++) {
                state = state ? buf[next] >= level.down : buf[next] > level.up;
                if (state) was_high = 1; else was_low = 1;
            }
            s.lo = (int16_t)(was_low ? low : high);
            s.hi = (int16_t)(was_high ? high : low);
        }
        out[x] = s;
    }
}
