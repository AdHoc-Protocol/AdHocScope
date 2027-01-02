#include "save.h"
#include "usbd.h"
#include "board.h"

#define IDLE_WAIT_MS 5000u
#define UNPLUG_MS    500u          /* D+ off long enough for every host to register the unplug */

static void tick(void (*poll)(void)) { WDT_CMD = 0xAAAA; if (poll) poll(); }

static uint8_t taken, unplugged, shown;

void drive_show(msc_t *msc, int on) {
    on = on != 0;
    if (on == shown || taken) return;                   /* drive_give() hands back what was shown */
    if (!on && usbd_host() && usbd_configured() && msc_busy(msc, millis())) return;
    shown = (uint8_t)on;
    msc_set_present(msc, on);
}

int drive_take(msc_t *msc, void (*poll)(void)) {
    if (!shown) { unplugged = 0; taken = 1; return 0; } /* no host has it: nothing to wait for, nothing to unplug */
    int host = usbd_host();                             /* configured, also while suspended */
    if (host) {
        uint32_t t0 = millis();
        while (msc_busy(msc, millis()) && usbd_configured()) {   /* let the host finish; stop if it left */
            usbd_poll();
            tick(poll);
            if (millis() - t0 > IDLE_WAIT_MS) return DRIVE_BUSY;
        }
    }
    msc_set_present(msc, 0);                            /* any late command fails with 02/3A/00 */
    unplugged = (uint8_t)(host && !usbd_cdc_open());
    if (unplugged) {                                    /* soft unplug: the host drops its mount and cache */
        usbd_detach();
        for (uint32_t t0 = millis(); millis() - t0 < UNPLUG_MS; ) tick(poll);
    }
    taken = 1;
    return 0;
}

void drive_give(msc_t *msc) {
    if (!taken) return;
    taken = 0;
    msc_set_present(msc, shown);                        /* shown again: unit attention, the medium changed */
    if (unplugged) usbd_attach();                       /* re-plug: fresh enumeration and mount */
}

int drive_write(msc_t *msc, void (*poll)(void), int (*op)(void *ctx), void *ctx) {
    if (drive_take(msc, poll)) return DRIVE_BUSY;
    int r = op(ctx);
    drive_give(msc);
    return r;
}
