/* See acq_stamp.h. */
#include "acq_stamp.h"

#include "scope_timebase.h"

#define RECORD_SAMPLES  1024            /* of one channel in a capture */
#define SETTLE_MS       20              /* the relays of an input settle */
#define FORGET_MS       3600000         /* long past any capture: before the millisecond count wraps */

static volatile uint32_t changed_ms;
static volatile bool changed;

void acq_stamp_changed(uint32_t now_ms)
{
    changed_ms = now_ms;
    changed = true;
}

void acq_stamp_take(acq_stamp_t *s, const scope_state_t *ss, uint8_t rate_idx, int32_t trigger_q4, uint32_t since_ms)
{
    for (int k = 0; k < 2; k++) {
        const channel_state_t *c = k ? &ss->ch2 : &ss->ch1;
        s->range[k] = c->vdiv_idx;
        s->coupling[k] = (uint8_t)c->coupling;
        s->on[k] = c->enabled;
    }
    s->rate_idx = rate_idx;
    s->mode = (uint8_t)ss->trigger.mode;
    s->edge = (uint8_t)ss->trigger.edge;
    s->source = (uint8_t)ss->trigger.source;
    s->trigger_q4 = trigger_q4;
    s->triggered = false;
    s->trigger_index = 0;

    /* The record may begin its own length before the moment it was complete, which is after `since_ms`. */
    const float rate = scope_timebase_sample_rate(rate_idx);
    const int32_t span = (rate > 0.0f ? (int32_t)(RECORD_SAMPLES * 1000.0f / rate) : 0) + SETTLE_MS;
    const int32_t after = (int32_t)(since_ms - changed_ms);
    s->mixed = changed && after < span;
    if (changed && after >= FORGET_MS) changed = false;
}
