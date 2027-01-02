/* See remote_port.h. Tested on the PC by tests/test_remote_port.c. */
#include <stdbool.h>
#include <stdint.h>
#include <string.h>

#include "FreeRTOS.h"
#include "task.h"

#include "remote.h"
#include "remote_port.h"
#include "usb_cdc.h"

#define PACKETS_PER_PASS  64u                   /* 4 KB, then the loop takes what has come in */
#define WAIT_MS           10u                   /* for the endpoint, within one pass */
#define STALL_MS          1000u

/* The serializer writes here, the packets leave from here: some packets a read, nothing moved in between. */
static uint8_t tx[8u * USB_CDC_PACKET] __attribute__((aligned(4)));
static uint32_t head, fill;                     /* tx[head, fill) is still to go */
static bool open_burst;                         /* the last packet was a full one: the host waits for more */
static TickType_t moved;                        /* when the endpoint last took a packet */

void remote_port_reset(void)
{
    head = fill = 0;
    open_burst = false;
    moved = xTaskGetTickCount();
}

/* Less than a packet is left: the rest goes to the front, the serializer adds what it has. */
static void top_up(void)
{
    if (head) {
        if (fill > head) memmove(tx, tx + head, fill - head);
        fill -= head;
        head = 0;
    }
    while (fill < USB_CDC_PACKET) {             /* a whole packet, while the serializer has bytes */
        uint32_t n = remote_transmit(tx + fill, sizeof(tx) - fill);
        if (n == 0) break;
        fill += n;
    }
}

/* false: the previous packet is still there. Its leaving, and a packet coming in, end the sleep. */
static bool endpoint_free(void)
{
    const TickType_t since = xTaskGetTickCount();
    while (!usb_cdc_tx_ready()) {
        const TickType_t waited = xTaskGetTickCount() - since;
        if (waited >= pdMS_TO_TICKS(WAIT_MS)) return false;
        (void)ulTaskNotifyTake(pdTRUE, pdMS_TO_TICKS(WAIT_MS) - waited);
    }
    return true;
}

remote_port_t remote_port_pump(void)
{
    remote_port_t result = REMOTE_PORT_IDLE;

    for (uint32_t packets = 0; packets < PACKETS_PER_PASS; packets++) {
        if (fill - head < USB_CDC_PACKET) top_up();
        uint32_t n = fill - head;
        if (n == 0 && !open_burst) {
            moved = xTaskGetTickCount();
            break;
        }
        if (n > USB_CDC_PACKET) n = USB_CDC_PACKET;

        if (!endpoint_free()) {
            if (xTaskGetTickCount() - moved > pdMS_TO_TICKS(STALL_MS)) {
                moved = xTaskGetTickCount();
                return REMOTE_PORT_STALLED;
            }
            return result == REMOTE_PORT_SENT ? result : REMOTE_PORT_WAITING;
        }
        /* n == 0: the empty packet that ends a burst of full ones, so the host's read completes. */
        if (!usb_cdc_send(tx + head, (uint16_t)n)) return REMOTE_PORT_REFUSED;
        head += n;
        open_burst = n == USB_CDC_PACKET;
        moved = xTaskGetTickCount();
        result = REMOTE_PORT_SENT;
    }
    return result;
}
