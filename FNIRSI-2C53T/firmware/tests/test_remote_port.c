/*
 * Host test of the session's way out through the port ( src/remote/remote_port.c ): the serializer and the endpoint
 * are fakes. Every byte leaves once and in order, a burst ends with a short or an empty packet, a host that does not
 * read is told of once a second.
 *
 *   make test-remote-port
 */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "FreeRTOS.h"
#include "task.h"

#include "../src/remote/remote_port.c"

static int failed, checks;
#define CHECK(c) do { checks++; if (!(c)) { failed++; printf("line %d: %s\n", __LINE__, #c); } } while (0)

/* ─── the serializer: a numbered stream, handed out in pieces of any size ─── */

static uint32_t made, pending;          /* bytes handed out; bytes the current burst still has */

uint32_t remote_transmit(uint8_t *buf, uint32_t room)
{
    CHECK(room > USB_CDC_PACKET - 1u);
    uint32_t n = pending < room ? pending : room;
    if (n && rand() % 4 == 0) n = 1u + (uint32_t)rand() % n;    /* a value that did not fit any more */
    for (uint32_t i = 0; i < n; i++) buf[i] = (uint8_t)((made + i) * 7u);
    made += n;
    pending -= n;
    return n;
}

/* ─── the endpoint and the task ─── */

static uint32_t got, packets, last_length;
static int busy, deaf, refuse;
static TickType_t tick;

bool usb_cdc_tx_ready(void) { return !busy; }

bool usb_cdc_send(const uint8_t *from, uint16_t n)
{
    if (busy || refuse) return false;
    CHECK(n <= USB_CDC_PACKET);
    for (uint16_t i = 0; i < n; i++) CHECK(from[i] == (uint8_t)((got + i) * 7u));
    got += n;
    packets++;
    last_length = n;
    busy = 1;
    return true;
}

TickType_t xTaskGetTickCount(void) { return tick; }

uint32_t ulTaskNotifyTake(BaseType_t clear, TickType_t n)
{
    (void)clear;
    if (deaf) tick += n;                /* nobody reads: the sleep runs out */
    else busy = 0;                      /* the packet left, the interrupt woke the task */
    return 1;
}

static void drain(void)
{
    remote_port_t r;
    while ((r = remote_port_pump()) == REMOTE_PORT_SENT) { }
    CHECK(r == REMOTE_PORT_IDLE);
}

int main(void)
{
    remote_port_reset();
    CHECK(remote_port_pump() == REMOTE_PORT_IDLE);
    CHECK(packets == 0);

    for (int k = 0; k < 20000; k++) {
        /* lengths around the edges of packets and of the buffer, and long ones */
        uint32_t len = k % 3 ? (uint32_t)rand() % 6000u : 64u * (uint32_t)(rand() % 6) + (uint32_t)(rand() % 3) - 1u;
        if (len > 100000u) len = 0;
        pending = len;
        const uint32_t before = got;
        drain();
        CHECK(pending == 0);
        CHECK(got - before == len);
        CHECK(got == made);
        if (len) CHECK(last_length < USB_CDC_PACKET);   /* the host's read is complete */
    }

    /* a burst of exactly whole packets ends with an empty one */
    remote_port_reset();
    busy = 0;
    pending = 0;
    for (int tries = 0; tries < 50; tries++) {
        const uint32_t p0 = packets;
        pending = 128;
        drain();
        CHECK(packets - p0 >= 3);
        CHECK(last_length < USB_CDC_PACKET);
    }

    /* a host that stops reading: waiting, then stalled once a second; nothing is lost */
    pending = 1000;
    busy = 0;
    deaf = 1;
    CHECK(remote_port_pump() == REMOTE_PORT_SENT);      /* the endpoint was free for one packet */
    const TickType_t since = tick;
    int stalled = 0;
    while (tick - since < 3100u) {
        remote_port_t r = remote_port_pump();
        CHECK(r == REMOTE_PORT_WAITING || r == REMOTE_PORT_STALLED);
        stalled += r == REMOTE_PORT_STALLED;
    }
    CHECK(stalled >= 2 && stalled <= 3);
    deaf = 0;
    busy = 0;
    drain();
    CHECK(got == made && pending == 0);

    /* the driver refuses: told, and the bytes stay */
    pending = 500;
    refuse = 1;
    CHECK(remote_port_pump() == REMOTE_PORT_REFUSED);
    refuse = 0;
    drain();
    CHECK(got == made && pending == 0);

    printf("remote_port: %d checks, %d failed, %u packets\n", checks, failed, (unsigned)packets);
    return failed != 0;
}
