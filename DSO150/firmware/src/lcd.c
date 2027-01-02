/* The data lines share port B with the buttons: this file writes the port only through BSRR, and the key scan puts
   the lines back as it found them. */
#include "lcd.h"
#include "chip.h"

#define RD_PIN  6           /* PA */
#define CS_PIN  13          /* PC */
#define RS_PIN  14          /* PC: 0 - command, 1 - data */
#define WR_PIN  15          /* PC: data is taken on the rising edge */
#define RST_PIN 9           /* PB */

static inline void put(uint32_t byte) {
    GPIO_BSRR(GPIOB) = byte | (~byte & 0xFFu) << 16;
    GPIO_BSRR(GPIOC) = 1u << (WR_PIN + 16);
    __asm volatile("nop");
    GPIO_BSRR(GPIOC) = 1u << WR_PIN;
}

static void command(uint8_t c) {
    pin_set(GPIOC, RS_PIN, 0);
    put(c);
    pin_set(GPIOC, RS_PIN, 1);
}

/* A command and its parameters: the first byte is their count. */
static void send(uint8_t c, const uint8_t *p) {
    command(c);
    for (uint32_t i = 1; i <= p[0]; i++) put(p[i]);
}

static void wait_ms(uint32_t ms) { for (const uint32_t t = millis(); millis() - t < ms + 1u; ) { } }

/* The 16 low bits of the reply to `c`: 9341 from register D3h, 8552 from 04h. */
static uint32_t read_id(uint8_t c) {
    uint32_t v = 0;
    irq_off();                                           /* the key scan would take the bus */
    command(c);
    GPIO_CRL(GPIOB) = 0x88888888u;                       /* D0..D7 in, pulled down */
    GPIO_BSRR(GPIOB) = 0x00FF0000u;
    for (int i = 0; i < 4; i++) {
        pin_set(GPIOA, RD_PIN, 0);
        delay_us(3);
        v = v << 8 | (GPIO_IDR(GPIOB) & 0xFFu);
        pin_set(GPIOA, RD_PIN, 1);
        delay_us(3);
    }
    GPIO_CRL(GPIOB) = 0x33333333u;
    irq_on();
    return v & 0xFFFFu;
}

int lcd_init(void) {
    RCC_APB2ENR |= (1u << 2) | (1u << 3) | (1u << 4);    /* GPIOA, GPIOB, GPIOC */
    pin_set(GPIOA, RD_PIN, 1);
    pin_mode(GPIOA, RD_PIN, PIN_OUT);
    pin_set(GPIOC, CS_PIN, 1); pin_set(GPIOC, WR_PIN, 1); pin_set(GPIOC, RS_PIN, 1);
    pin_mode(GPIOC, CS_PIN, PIN_OUT); pin_mode(GPIOC, RS_PIN, PIN_OUT); pin_mode(GPIOC, WR_PIN, PIN_OUT);
    for (int i = 0; i < 8; i++) pin_mode(GPIOB, i, PIN_OUT);
    pin_mode(GPIOB, RST_PIN, PIN_OUT);
    pin_set(GPIOB, RST_PIN, 0);
    wait_ms(10);
    pin_set(GPIOB, RST_PIN, 1);
    wait_ms(50);
    pin_set(GPIOC, CS_PIN, 0);                           /* the only device of the bus: stays selected */

    const int panel = read_id(0xD3) == 0x9341u ? PANEL_ILI9341 : read_id(0x04) == 0x8552u ? PANEL_ST7789 : PANEL_UNKNOWN;

    command(0x01);                                       /* software reset */
    wait_ms(120);
    command(0x11);                                       /* out of sleep */
    wait_ms(120);
    static const uint8_t format[] = {1, 0x55};           /* 16 bits a pixel */
    send(0x3A, format);
    if (panel == PANEL_ST7789) {
        static const uint8_t turn[] = {1, 0xA0};         /* MY, MV, RGB */
        send(0x36, turn);
    } else {                                             /* an unknown panel is taken for the commonest one */
        static const uint8_t turn[] = {1, 0xE8};         /* MX, MY, MV, BGR */
        static const uint8_t power1[] = {1, 0x23}, power2[] = {1, 0x10}, vcom1[] = {2, 0x3E, 0x28}, vcom2[] = {1, 0x86};
        static const uint8_t frame[] = {2, 0x00, 0x18}, function[] = {3, 0x08, 0x82, 0x27};
        send(0xC0, power1);
        send(0xC1, power2);
        send(0xC5, vcom1);
        send(0xC7, vcom2);
        send(0x36, turn);
        send(0xB1, frame);
        send(0xB6, function);
    }
    command(0x29);                                       /* display on */
    return panel;
}

void lcd_window(uint32_t x, uint32_t y, uint32_t w, uint32_t h) {
    const uint32_t x1 = x + w - 1u, y1 = y + h - 1u;
    command(0x2A);
    put(x >> 8); put(x & 0xFFu); put(x1 >> 8); put(x1 & 0xFFu);
    command(0x2B);
    put(y >> 8); put(y & 0xFFu); put(y1 >> 8); put(y1 & 0xFFu);
    command(0x2C);
}

void lcd_color(uint16_t color, uint32_t n) {
    const uint32_t hi = color >> 8, lo = color & 0xFFu;
    if (hi == lo && n) {                                 /* the lines stay: only the strobe is needed */
        put(hi); put(lo);
        for (n--; n; n--) {
            GPIO_BSRR(GPIOC) = 1u << (WR_PIN + 16); __asm volatile("nop"); GPIO_BSRR(GPIOC) = 1u << WR_PIN;
            __asm volatile("nop");
            GPIO_BSRR(GPIOC) = 1u << (WR_PIN + 16); __asm volatile("nop"); GPIO_BSRR(GPIOC) = 1u << WR_PIN;
        }
        return;
    }
    while (n--) { put(hi); put(lo); }
}
