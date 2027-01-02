/* A long capture handed out while the converters go on: which stretch of the ring is the next picture. No register is
   touched here: the firmware and the virtual instrument share it, and tests/live_test.c runs it on a PC.

   The sample memory holds the ring the converters write and, beside it, the copy of the window that is handed out: the
   copy stays as it is until the next one is made, however fast the converters are meanwhile. */
#pragma once
#include <stdint.h>

#define LIVE_FROM_MS  100u       /* a capture longer than this is not waited for */
#define LIVE_EVERY_MS 50u        /* pictures this far apart */
#define LIVE_SLACK    32u        /* instants the converters may run on while a window is looked at and copied */
#define LIVE_SPARE    128u       /* instants the ring is longer than the window at least: room for the search */

typedef struct {
    uint32_t length, pre, ring;          /* instants: of a window, of it before the trigger, of the ring */
    uint32_t deadline;                   /* ms without a trigger after which AUTO shows what there is */
    uint32_t hit, hit_ms, shown_ms;      /* the newest trigger whose window is all in; when the last picture went */
    uint8_t  have, fresh, forced;        /* a trigger was found; it has not been shown; one picture is asked for */
} live_t;

/* The instants of a window: as many as asked and as `total` values of memory hold twice over, `per` of them an
   instant. */
static inline uint32_t live_length(uint32_t asked, uint32_t total, uint32_t per) {
    const uint32_t most = (total / per - LIVE_SPARE) / 2u;
    return (asked < most ? asked : most) & ~1u;
}

/* A trigger at instant `at`, the part of its window after it is in. */
static inline void live_hit(live_t *v, uint32_t at, uint32_t ms) {
    v->hit = at;
    v->hit_ms = ms;
    v->have = v->fresh = 1;
}

/* `now` instants have come, AUTO or FREE. 1: the next picture is *n instants from *first on; *triggered: with a trigger at v->pre. */
static inline int live_next(live_t *v, uint32_t now, uint32_t ms, int free_run,
                            uint32_t *first, uint32_t *n, int *triggered) {
    const int due = ms - v->shown_ms >= LIVE_EVERY_MS;
    const uint32_t keep = v->ring - LIVE_SLACK;
    const uint32_t age = now - (v->hit - v->pre);        /* of the first instant of the trigger's window */
    if (v->fresh && age <= keep && (due || age > (v->length + keep) / 2u)) {   /* or it would be gone by then */
        *first = v->hit - v->pre;
        *n = v->length;
        *triggered = 1;
        v->fresh = 0;
    } else if (due && (v->forced || free_run || !v->have || ms - v->hit_ms > v->deadline)) {   /* AUTO */
        *n = now < v->length ? now & ~1u : v->length;    /* the first filling goes out as it comes */
        if (*n < 32u) return 0;
        *first = now < v->length ? 0 : now - v->length;
        *triggered = 0;
        v->forced = 0;
    } else return 0;
    v->shown_ms = ms;
    return 1;
}
