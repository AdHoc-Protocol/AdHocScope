/*
 * Host test of the USB serial port's data path ( src/sys/usb_cdc.c ): packets to and from the packet memory, at
 * every length and alignment of the caller's buffer. The registers' toggle bits are not modelled: enumeration and
 * the endpoint handshake are not tested here.
 *
 *   make test-usb-cdc
 */
#include <stdio.h>
#include <string.h>

#include "../src/sys/usb_cdc.c"

fake_usb_t fake_usb;
fake_crm_t fake_crm;
fake_acc_t fake_acc;
uint32_t fake_pma[256];
uint32_t system_core_clock = 1000000;

void usb_cdc_dtr(bool open) { (void)open; }
void usb_cdc_event(void) { }

static int failed, checks;
#define CHECK(c) do { checks++; if (!(c)) { failed++; printf("line %d: %s\n", __LINE__, #c); } } while (0)

/* Byte `i` of the packet memory buffer at `at`: 16-bit words at a 32-bit stride. */
static uint8_t pma_byte(uint32_t at, uint32_t i) { return (uint8_t)(fake_pma[at / 2u + i / 2u] >> (8u * (i & 1u))); }

int main(void)
{
    static uint8_t out[4 + USB_CDC_PACKET + 4], in[4 + USB_CDC_PACKET + 4];

    bus_reset();
    configured = 1;
    for (uint32_t shift = 0; shift < 4; shift++) {
        for (uint32_t n = 0; n <= USB_CDC_PACKET; n++) {
            for (uint32_t i = 0; i < sizeof out; i++) out[i] = (uint8_t)(i * 13u + n + shift);
            memset(&fake_pma[EP1_TX / 2u], 0xEE, 32u * sizeof fake_pma[0]);
            tx_busy = 0;
            CHECK(usb_cdc_send(out + shift, (uint16_t)n));
            CHECK(!usb_cdc_tx_ready());
            CHECK(PMA(10) == n);
            for (uint32_t i = 0; i < n; i++) CHECK(pma_byte(EP1_TX, i) == out[shift + i]);
            for (uint32_t w = 0; w < (n + 1u) / 2u; w++) CHECK(fake_pma[EP1_TX / 2u + w] <= 0xFFFFu);
            for (uint32_t w = (n + 1u) / 2u; w < 32u; w++) CHECK(fake_pma[EP1_TX / 2u + w] == 0xEEEEEEEEu);

            /* and back: the same bytes, nothing beyond them */
            for (uint32_t i = 0; i < 32u; i++) fake_pma[EP1_RX / 2u + i] = 0xABCD0000u;   /* the upper halves: not ours */
            for (uint32_t i = 0; i < n; i++) fake_pma[EP1_RX / 2u + i / 2u] |= (uint32_t)out[shift + i] << (8u * (i & 1u));
            PMA(14) = RX64 | n;
            rx_full = 1;
            memset(in, 0x5A, sizeof in);
            CHECK(usb_cdc_rx_ready());
            CHECK(usb_cdc_receive(in + shift) == n);
            CHECK(memcmp(in + shift, out + shift, n) == 0);
            for (uint32_t i = shift + n; i < sizeof in; i++) CHECK(in[i] == 0x5A);
            CHECK(!usb_cdc_rx_ready());
        }
    }
    CHECK(usb_cdc_receive(in) == 0);

    printf("usb_cdc: %d checks, %d failed\n", checks, failed);
    return failed != 0;
}
