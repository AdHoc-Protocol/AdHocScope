/* Where the buttons and the knob are. The buttons of the DSO150 share port B with the data lines of the display: for
   two microseconds in each millisecond the lines are turned into inputs pulled up, read and put back. */
#include "keys.h"
#include "chip.h"

void keys_init(void) {
    RCC_APB2ENR |= (1u << 2) | (1u << 3);
    /* the knob of the modified board */
    pin_mode(GPIOB, 14, PIN_PULLED); pin_set(GPIOB, 14, 1);
    pin_mode(GPIOB, 15, PIN_PULLED); pin_set(GPIOB, 15, 1);
#ifdef BOARD_FNIRSI
    pin_mode(GPIOA, 11, PIN_PULLED); pin_set(GPIOA, 11, 1);
    pin_mode(GPIOA, 12, PIN_PULLED); pin_set(GPIOA, 12, 1);
#endif
}

void keys_scan(void) {
    const uint32_t crl = GPIO_CRL(GPIOB), odr = GPIO_ODR(GPIOB) & 0xFFu;
    GPIO_BSRR(GPIOB) = 0xFFu;
    GPIO_CRL(GPIOB) = 0x88888888u;
    delay_us(2);
    const uint32_t in = GPIO_IDR(GPIOB);
    GPIO_CRL(GPIOB) = crl;
    GPIO_BSRR(GPIOB) = odr | (~odr & 0xFFu) << 16;

    const uint32_t low = ~in;
    uint32_t b = 0, phases;
#ifdef BOARD_FNIRSI
    if (low & (1u << 4)) b |= B_VDIV;
    if (low & (1u << 5)) b |= B_SEC;
    if (!pin_read(GPIOA, 12)) b |= B_TRIG;
    if (!pin_read(GPIOA, 11)) b |= B_OK;
    if (low & (1u << 3)) b |= B_KNOB;
    if (low & (1u << 0)) b |= B_UP;
    if (low & (1u << 1)) b |= B_DOWN;
    phases = 3;
#else
    if (low & (1u << 4)) b |= B_VDIV;
    if (low & (1u << 5)) b |= B_SEC;
    if (low & (1u << 6)) b |= B_TRIG;
    if (low & (1u << 7)) b |= B_OK;
    if (low & (1u << 3)) b |= B_KNOB;
    /* the knob of the board as sold ( PB0, PB1 ) or as modified ( PB14, PB15 ): the one not there rests at 1, 1 */
    phases = (in & 3u) & ((in >> 14) & 3u);
#endif
    keys_sample(b, phases);
}
