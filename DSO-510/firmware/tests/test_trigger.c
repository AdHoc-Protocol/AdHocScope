#include "test.h"
#include "trigger.h"
#include <stdint.h>

void test_trigger(void) {
    uint8_t sq[400];
    for (int i = 0; i < 400; i++) sq[i] = (i % 100) < 50 ? 200 : 50;   /* high first */
    CHECK_EQ(trigger_find(sq, 0, 400, 125, 10, EDGE_RISING), 100);
    CHECK_EQ(trigger_find(sq, 0, 400, 125, 10, EDGE_FALLING), 50);
    CHECK_EQ(trigger_find(sq, 101, 400, 125, 10, EDGE_RISING), 200);
    CHECK_EQ(trigger_find(sq, 0, 100, 125, 10, EDGE_RISING), -1);       /* window too short */
    CHECK_EQ(trigger_find_last(sq, 0, 400, 125, 10, EDGE_RISING), 300);
    CHECK_EQ(trigger_find_last(sq, 0, 300, 125, 10, EDGE_RISING), 200);
    CHECK_EQ(trigger_find_last(sq, 0, 100, 125, 10, EDGE_RISING), -1);

    /* noise near the level on a falling slope must not fire a rising trigger */
    uint8_t ns[8] = {200, 150, 128, 124, 127, 120, 60, 130};
    CHECK_EQ(trigger_find(ns, 0, 8, 125, 10, EDGE_RISING), 7);

    uint8_t flat[50];
    memset(flat, 128, sizeof flat);
    CHECK_EQ(trigger_find(flat, 0, 50, 128, 4, EDGE_RISING), -1);
    CHECK_EQ(trigger_hysteresis(flat, 50), 1);
    CHECK_EQ(trigger_hysteresis(sq, 400), 18);   /* (200-50)/8 */
    /* 2 mV of mains hum at 10 mV a division, as seen on the instrument: 5 codes, the level in their lower half */
    static const uint8_t hum[12] = {127, 129, 128, 127, 126, 125, 124, 125, 126, 127, 128, 129};
    CHECK_EQ(trigger_hysteresis(hum, 12), 1);
    CHECK_EQ(trigger_find(hum, 0, 12, 126, trigger_hysteresis(hum, 12), EDGE_RISING), 8);
}
