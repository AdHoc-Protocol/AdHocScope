#include "logger.h"

ring_pick_t logger_pick(uint32_t completed, uint32_t *consumed, uint32_t n) {
    ring_pick_t r = {-1, 0};
    uint32_t pending = completed - *consumed;          /* wrap-safe */
    if (pending == 0) return r;
    r.first = (int)((completed - 1) % 2);              /* newest completed half */
    r.lost = (pending - 1) * (n / 2);                  /* all older completions were overwritten */
    *consumed = completed;
    return r;
}
