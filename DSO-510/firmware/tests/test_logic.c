#include "test.h"
#include "logic.h"

/* The same records and answers as client-web/test/logic.test.mjs: the screen of the instrument and the page make one
   line of one signal. */
void test_logic(void) {
    static const uint8_t wave[] = {28, 28, 100, 139, 141, 228, 228, 130, 117, 115, 28};
    logic_level_t l = logic_level(wave, 11, 0, 128);       /* the middle 128, an eighth of 200 codes around it */
    CHECK_EQ(l.up, 140); CHECK_EQ(l.down, 115);
    span_t s[11];
    logic_spans(wave, 11, 0, 256, l, 36, 64, s, 11);
    static const int high[] = {0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 0};
    for (int x = 0; x < 11; x++) {
        int edge = x == 4 || x == 10;                      /* the column of a change joins the two levels */
        CHECK_EQ(s[x].lo, edge || !high[x] ? 36 : 64);
        CHECK_EQ(s[x].hi, edge || high[x] ? 64 : 36);
    }
    logic_spans(wave, 11, 5, 256, l, 36, 64, s, 7);        /* from within a high piece: no edge, and beyond n empty */
    CHECK_EQ(s[0].lo, 64); CHECK_EQ(s[0].hi, 64);
    CHECK_EQ(s[6].lo, -1);
    logic_spans(wave, 11, 0, 1408, l, 36, 64, s, 2);       /* many samples in a column: every change shows */
    CHECK_EQ(s[0].lo, 36); CHECK_EQ(s[0].hi, 64);
    CHECK_EQ(s[1].lo, 36); CHECK_EQ(s[1].hi, 64);

    l = logic_level(wave, 11, 200, 128);                   /* a threshold set by hand */
    CHECK_EQ(l.up, 212); CHECK_EQ(l.down, 187);

    static const uint8_t flat[] = {160, 161, 160};         /* stands still: read against half a division above 0 V */
    l = logic_level(flat, 3, 0, 128);
    CHECK_EQ(l.up, 141); CHECK_EQ(l.down, 138);
    logic_spans(flat, 3, 0, 256, l, 36, 64, s, 3);
    CHECK_EQ(s[0].lo, 64); CHECK_EQ(s[2].hi, 64);
}
