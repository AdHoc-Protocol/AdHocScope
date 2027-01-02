#include "test.h"
#include "logger.h"

void test_logger(void) {
    /* ring picker: completion counter. consumed starts at 0; completion k fills half k % 2 */
    uint32_t c = 0;
    ring_pick_t r = logger_pick(0, &c, 1000);            /* nothing completed */
    CHECK_EQ(r.first, -1); CHECK_EQ(r.lost, 0); CHECK_EQ(c, 0);
    r = logger_pick(1, &c, 1000);                         /* first half done */
    CHECK_EQ(r.first, 0); CHECK_EQ(r.lost, 0); CHECK_EQ(c, 1);
    r = logger_pick(2, &c, 1000);                         /* second half done */
    CHECK_EQ(r.first, 1); CHECK_EQ(r.lost, 0); CHECK_EQ(c, 2);
    r = logger_pick(4, &c, 1000);                         /* two more completions: newest is half 1, one older lost */
    CHECK_EQ(r.first, 1); CHECK_EQ(r.lost, 500); CHECK_EQ(c, 4);
    r = logger_pick(9, &c, 1000);                         /* five more: newest half 0, four older lost */
    CHECK_EQ(r.first, 0); CHECK_EQ(r.lost, 2000); CHECK_EQ(c, 9);
    uint32_t w = 0xFFFFFFFFu;                             /* counter wrap: 0xFFFFFFFF -> 0 is one completion */
    r = logger_pick(0, &w, 1000);
    CHECK_EQ(r.first, 1); CHECK_EQ(r.lost, 0); CHECK_EQ(w, 0);
}
