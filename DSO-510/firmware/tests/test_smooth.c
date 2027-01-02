#include <string.h>
#include "test.h"
#include "smooth.h"

static uint8_t codes[4800], fine[2400], raw[4800 * 4];

/* every sample of a record stays within what its two parts can say */
static int value(int i) { return smooth_value(codes, fine, (uint32_t)i); }

void test_smooth(void) {
    /* the two halves of a byte, the first sample low */
    memset(fine, 0, sizeof fine);
    smooth_put(codes, fine, 0, 128 * 16 + 7);
    smooth_put(codes, fine, 1, 128 * 16 - 8);
    CHECK_EQ(codes[0], 128);
    CHECK_EQ(codes[1], 128);
    CHECK_EQ(fine[0], 0x0F);
    CHECK_EQ(value(0), 128 * 16 + 7);
    CHECK_EQ(value(1), 128 * 16 - 8);
    smooth_put(codes, fine, 2, 255 * 16);
    CHECK_EQ(codes[2], 255);
    CHECK_EQ(value(2), 255 * 16);
    smooth_put(codes, fine, 3, 0);
    CHECK_EQ(value(3), 0);

    /* plans: averaging while there is speed to spare, the filter where there is none */
    smooth_t p = smooth_plan(SMOOTH_OFF, 400);
    CHECK_EQ(p.boxcar, 1); CHECK_EQ(p.fir, 0);
    p = smooth_plan(SMOOTH_MEDIUM, 400);                  /* 200 us/div */
    CHECK_EQ(p.boxcar, 16); CHECK_EQ(p.fir, 0);
    p = smooth_plan(SMOOTH_HIGH, 400);
    CHECK_EQ(p.boxcar, 20); CHECK_EQ(p.fir, 2);
    p = smooth_plan(SMOOTH_HIGH, 2000);                   /* 1 ms/div */
    CHECK_EQ(p.boxcar, 50); CHECK_EQ(p.fir, 1);
    p = smooth_plan(SMOOTH_MEDIUM, 40);                   /* 20 us/div */
    CHECK_EQ(p.boxcar, 2); CHECK_EQ(p.fir, 3);
    p = smooth_plan(SMOOTH_LOW, 20);                      /* 10 us/div: nothing to spare */
    CHECK_EQ(p.boxcar, 1); CHECK_EQ(p.fir, 1);
    p = smooth_plan(SMOOTH_MEDIUM, 0);                    /* interleaved */
    CHECK_EQ(p.boxcar, 1); CHECK_EQ(p.fir, 2);
    p = smooth_plan(SMOOTH_HIGH, 0);
    CHECK_EQ(p.boxcar, 1); CHECK_EQ(p.fir, 4);
    p = smooth_plan(SMOOTH_MEDIUM, 100000);               /* 50 ms/div: the timer takes the raw period */
    CHECK_EQ(p.boxcar, 16); CHECK_EQ(100000 % p.boxcar, 0);
    CHECK_EQ(smooth_plan(99, 400).boxcar, 1);
    for (uint32_t ticks = 20; ticks <= 100000; ticks += 20)
        for (int level = 0; level < SMOOTH_NUM; level++) {
            p = smooth_plan(level, ticks);
            CHECK(ticks % p.boxcar == 0 && ticks / p.boxcar >= SMOOTH_MIN_TICKS);
        }

    /* averaging in pieces of any size gives the means */
    for (int i = 0; i < 4800; i++) raw[i] = (uint8_t)(100 + i % 4);           /* mean of 4: 101.5 */
    boxcar_t b;
    boxcar_begin(&b, 4);
    uint32_t at = 0;
    for (uint32_t done = 0, piece = 1; done < 4800; done += piece, piece = piece % 13 + 1) {
        uint32_t n = done + piece <= 4800 ? piece : 4800 - done;
        at = boxcar_run(&b, raw + done, n, codes, fine, at, 4800);
    }
    CHECK_EQ(at, 1200);
    CHECK_EQ(value(0), 101 * 16 + 8);
    CHECK_EQ(value(1199), 101 * 16 + 8);
    boxcar_begin(&b, 1);
    CHECK_EQ(boxcar_run(&b, raw, 10, codes, fine, 0, 6), 6);                  /* no more than there is room for */

    /* a flat record stays flat through every kernel, a ramp keeps its slope */
    for (int kernel = 1; kernel <= 4; kernel++) {
        memset(codes, 200, sizeof codes);
        smooth_fir(codes, fine, 100, kernel, 0);
        for (int i = 0; i < 100; i++) CHECK_EQ(value(i), 200 * 16);
        for (int i = 0; i < 200; i++) codes[i] = (uint8_t)i;
        smooth_fir(codes, fine, 200, kernel, 0);
        for (int i = 12; i < 188; i++) CHECK_EQ(value(i), i * 16);
    }
    /* noise goes down, a step neither overshoots nor moves */
    for (int i = 0; i < 1000; i++) codes[i] = (uint8_t)(128 + (i & 1 ? 1 : -1));
    smooth_fir(codes, fine, 1000, 2, 0);
    for (int i = 2; i < 998; i++) CHECK_EQ(value(i), 128 * 16);
    for (int i = 0; i < 400; i++) codes[i] = i < 200 ? 50 : 150;
    smooth_fir(codes, fine, 400, 4, 0);
    for (int i = 1; i < 400; i++) CHECK(value(i) >= value(i - 1) && value(i) >= 50 * 16 && value(i) <= 150 * 16);
    CHECK(value(199) < 100 * 16 && value(200) > 100 * 16);
    CHECK_EQ(value(199) - 50 * 16, 150 * 16 - value(200));
    /* a fast square wave is no noise: every kernel leaves it as measured */
    for (int kernel = 1; kernel <= 4; kernel++) {
        for (int i = 0; i < 300; i++) codes[i] = (uint8_t)(i % 6 < 3 ? 60 : 140);
        memset(fine, 0x88, sizeof fine);
        smooth_fir(codes, fine, 300, kernel, 0);
        for (int i = 0; i < 300; i++) CHECK_EQ(value(i), (i % 6 < 3 ? 60 : 140) * 16);
    }
    /* a record shorter than the kernel */
    codes[0] = 10; codes[1] = 20; codes[2] = 30;
    smooth_fir(codes, fine, 3, 4, 0);
    CHECK(value(0) >= 10 * 16 && value(2) <= 30 * 16 && value(0) <= value(1) && value(1) <= value(2));
    /* the fine part of an average goes into the filter */
    memset(fine, 0, sizeof fine);
    for (int i = 0; i < 50; i++) smooth_put(codes, fine, (uint32_t)i, 100 * 16 + 5);
    smooth_fir(codes, fine, 50, 3, 1);
    CHECK_EQ(value(25), 100 * 16 + 5);
}
