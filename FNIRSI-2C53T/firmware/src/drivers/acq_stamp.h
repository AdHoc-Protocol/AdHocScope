/*
 * What a committed capture was taken with. The settings move under the acquisition: a range or a time base chosen
 * after a capture was read is not the one its samples were taken with. So the acquisition notes them with each
 * capture it commits, and marks a capture whose samples may reach back across a change of the input circuits or of
 * the time base: part of it is of the old setting, and no one value labels it.
 *
 * No hardware and no RTOS here: the virtual instrument ( remote_sim ) uses the same.
 */
#ifndef ACQ_STAMP_H
#define ACQ_STAMP_H

#include <stdbool.h>
#include <stdint.h>

#include "scope_state.h"

typedef struct {
    uint8_t range[2];              /* vdiv_idx */
    uint8_t coupling[2];           /* coupling_t */
    uint8_t on[2];
    uint8_t rate_idx;
    uint8_t mode, edge, source;    /* the trigger */
    bool    mixed;                 /* no settings label it */
    bool    triggered;             /* these two: of the driver, which finds the trigger point */
    int32_t trigger_q4, trigger_index;
} acq_stamp_t;

/* The input circuits or the time base have just changed. */
void acq_stamp_changed(uint32_t now_ms);

/* The settings of the capture being committed. since_ms: the read before the one that brought it - a capture the
 * FPGA had whole by then would have been brought by that read. */
void acq_stamp_take(acq_stamp_t *s, const scope_state_t *ss, uint8_t rate_idx, int32_t trigger_q4, uint32_t since_ms);

#endif /* ACQ_STAMP_H */
