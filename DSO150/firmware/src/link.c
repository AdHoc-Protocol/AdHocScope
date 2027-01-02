/* LINK_NO_USB, LINK_NO_UART leave a link out of the build. */
#include "link.h"
#include "chip.h"
#if defined(BOARD_FNIRSI) && !defined(LINK_NO_USB)
#define LINK_NO_USB                  /* the pins of the USB are buttons */
#endif
#ifndef LINK_NO_USB
#include "usb.h"
/* The bytes are gathered here and handed to the endpoint a packet at a time, so that packets go full. */
#define USB_STAGE 192u
static uint8_t usb_stage[USB_STAGE + 1];  /* + 1: the endpoint memory is written in pairs */
static uint32_t usb_from, usb_to;    /* the bytes of the stage still to be sent */
static uint8_t last_full;            /* the last packet was full: an empty one ends the transfer */

/* all: also a packet that is not full. */
static void usb_push(int all) {
    while (usb_to - usb_from >= 64u || (all && usb_to > usb_from)) {
        const uint32_t n = usb_to - usb_from > 64u ? 64u : usb_to - usb_from;
        if (!usb_tx_free()) return;
        usb_send(usb_stage + usb_from, n);
        usb_from += n;
        last_full = n == 64u;
    }
}

static uint8_t *usb_room(uint32_t *size) {
    usb_push(0);
    if (usb_from && usb_to - usb_from < 64u) {          /* what is left of a packet moves to the front */
        uint32_t n = 0;
        while (usb_from < usb_to) usb_stage[n++] = usb_stage[usb_from++];
        usb_from = 0;
        usb_to = n;
    }
    *size = USB_STAGE - usb_to;
    return *size ? usb_stage + usb_to : 0;
}
#endif

#ifndef LINK_NO_UART

/* UART on PA9, PA10 ( J5 of the board ), 8N1, both directions by DMA. A break from the host says: a new console; its
   session begins when the break ends. */
#define RX_BYTES 256u
#define TX_BYTES 256u

static uint8_t rx_ring[RX_BYTES];
static uint8_t tx_buf[2][TX_BYTES];
static uint32_t rx_tail, rx_given;
static uint32_t rx_taken;                    /* bytes taken out of the ring ( or thrown away ) since the start */
static volatile uint32_t rx_wraps;           /* times the DMA went round the ring */
static volatile uint32_t tx_filled;
static uint8_t tx_fill;
static volatile uint32_t speed_want;
static volatile uint8_t break_on;            /* a break was seen, its end not yet */
static volatile uint8_t tx_mute;             /* a break was seen: nothing of the old session leaves any more */
static uint32_t breaks, spent;               /* breaks that ended; those that ask for no session any more */

static uint32_t divider(uint32_t baud) { return (CPU_HZ + baud / 2u) / baud; }

void USART1_IRQHandler(void) {
    if (USART_SR & (1u << 8)) {
        USART_SR = ~(1u << 8);                        /* LBD */
        break_on = 1;
        tx_mute = 1;                                  /* whatever the loop is doing, the old session is over */
        DMA_CCR(4) = 0;
        DMA_CNDTR(4) = 0;
        tx_filled = 0;
        speed_want = 0;
        USART_BRR = divider(UART_BAUD);              /* a new console begins at the known speed */
    }
}

/* The filled buffer starts. Called with the line's DMA idle. */
static void tx_start(void) {
    DMA_CCR(4) = 0;
    DMA_CMAR(4) = (uint32_t)tx_buf[tx_fill];
    DMA_CNDTR(4) = tx_filled;
    DMA_CCR(4) = DMA_MINC | DMA_DIR_OUT | 2u | DMA_EN;          /* 2: transfer complete */
    tx_fill ^= 1;
    tx_filled = 0;
}

/* A full buffer goes on the heels of the one before it, whatever the loop is doing. */
void DMA1_Channel4_IRQHandler(void) {
    DMA1_IFCR = 0xFu << 12;
    if (!tx_mute && tx_filled == TX_BYTES && !DMA_CNDTR(4)) tx_start();
}

void DMA1_Channel5_IRQHandler(void) {
    DMA1_IFCR = 0xFu << 16;
    rx_wraps++;
}

static void uart_init(void) {
    RCC_APB2ENR |= (1u << 2) | (1u << 14);           /* GPIOA, USART1 */
    RCC_AHBENR |= 1u;                                /* DMA1 */
    pin_mode(GPIOA, 9, PIN_AF);
    pin_mode(GPIOA, 10, PIN_PULLED); pin_set(GPIOA, 10, 1);
    USART_BRR = divider(UART_BAUD);
    USART_CR2 = (1u << 14) | (1u << 6);              /* LINEN: a break is seen; LBDIE */
    USART_CR3 = (1u << 7) | (1u << 6);               /* DMAT, DMAR */
    USART_CR1 = (1u << 13) | (1u << 3) | (1u << 2);  /* UE, TE, RE */
    DMA_CPAR(5) = USART1 + 0x04u;
    DMA_CMAR(5) = (uint32_t)rx_ring;
    DMA_CNDTR(5) = RX_BYTES;
    DMA_CCR(5) = DMA_MINC | DMA_CIRC | 2u | DMA_EN;              /* 2: transfer complete, a round of the ring */
    DMA_CPAR(4) = USART1 + 0x04u;
    NVIC_IPR(37) = 0x80;
    NVIC_ISER(1) = 1u << (37 - 32);
    NVIC_IPR(14) = 0x80;                             /* DMA1 channel 4 */
    NVIC_ISER(0) = 1u << 14;
    NVIC_IPR(15) = 0x80;                             /* DMA1 channel 5 */
    NVIC_ISER(0) = 1u << 15;
}

/* Bytes the DMA has put into the ring since the start. */
static uint32_t rx_total(void) {
    irq_off();
    uint32_t wraps = rx_wraps, left = DMA_CNDTR(5);
    if (DMA1_ISR & (1u << 17)) {                     /* a round is done and not counted yet */
        wraps++;
        left = DMA_CNDTR(5);
    }
    irq_on();
    return wraps * RX_BYTES + (RX_BYTES - left) % RX_BYTES;
}

static uint32_t uart_read(const uint8_t **bytes) {
    uint32_t head = RX_BYTES - DMA_CNDTR(5);
    if (head >= RX_BYTES) head = 0;
    *bytes = rx_ring + rx_tail;
    return rx_given = head >= rx_tail ? head - rx_tail : RX_BYTES - rx_tail;
}

static void uart_read_done(void) {
    rx_tail = (rx_tail + rx_given) % RX_BYTES;
    rx_taken += rx_given;
    rx_given = 0;
}

/* A full ring looks empty: what was in it is gone. */
static int uart_overflow(void) { return rx_total() - rx_taken >= RX_BYTES; }

/* What is queued, what goes out now and what came and was not read: all of it is forgotten. */
static void uart_drop(void) {
    irq_off();
    DMA_CCR(4) = 0;
    DMA_CNDTR(4) = 0;
    DMA1_IFCR = 0xFu << 12;
    tx_filled = 0;
    speed_want = 0;
    tx_mute = 0;
    irq_on();
    rx_taken = rx_total();
    rx_tail = rx_taken % RX_BYTES;
    rx_given = 0;
}

/* The end of a break is what asks for a session: the line is high again. */
static void uart_poll_break(void) {
    irq_off();
    if (break_on && pin_read(GPIOA, 10)) {
        break_on = 0;
        breaks++;
    }
    irq_on();
}

/* One buffer is filled while the other one goes out. */
static void uart_kick(void) {
    irq_off();
    if (!tx_mute && tx_filled && !DMA_CNDTR(4)) tx_start();      /* the filled one can start now */
    irq_on();
}
static uint8_t *uart_room(uint32_t *size) {
    uart_kick();
    if (tx_mute) return 0;
    if (speed_want) {                                /* nothing new until the old speed has carried all */
        if (tx_filled || DMA_CNDTR(4) || !(USART_SR & (1u << 6))) return 0;          /* TC */
        USART_BRR = divider(speed_want);
        speed_want = 0;
    }
    *size = TX_BYTES - tx_filled;
    return *size ? tx_buf[tx_fill] + tx_filled : 0;
}

#endif

/* ---------------------------------------------------------------- */

static int now = LINK_NONE;

void link_init(void) {
#ifndef LINK_NO_UART
    uart_init();
#endif
#ifndef LINK_NO_USB
    usb_init();
#endif
}

int link_now(uint32_t *session) {
#ifndef LINK_NO_UART
    uart_poll_break();
#endif
#ifndef LINK_NO_USB
    if (usb_open()) {
#ifndef LINK_NO_UART
        spent = breaks;                              /* a break of the time of the USB asks for nothing later */
#endif
        *session = usb_session();
        return now = LINK_USB;
    }
#endif
#ifndef LINK_NO_UART
    if (!break_on && breaks != spent) {
        *session = breaks;
        return now = LINK_UART;
    }
#endif
    *session = 0;
    return now = LINK_NONE;
}

void link_drop(void) {
#ifndef LINK_NO_USB
    usb_from = usb_to = 0;
    last_full = 0;
    usb_flush();
    {
        const uint8_t *unread;
        if (usb_read(&unread)) usb_read_done();
    }
#endif
#ifndef LINK_NO_UART
    uart_drop();
#endif
}

int link_lost(void) {
#ifndef LINK_NO_USB
    if (now == LINK_USB) return usb_lost();
#endif
#ifndef LINK_NO_UART
    if (now == LINK_UART) return uart_overflow();
#endif
    return 0;
}

uint32_t link_read(const uint8_t **bytes) {
#ifndef LINK_NO_USB
    if (now == LINK_USB) return usb_read(bytes);
    /* a port that is not open is emptied: what waits in it is for nobody */
    if (usb_read(bytes)) usb_read_done();
#endif
#ifndef LINK_NO_UART
    if (now == LINK_UART) return uart_read(bytes);
#endif
    return 0;
}

void link_read_done(void) {
#ifndef LINK_NO_USB
    if (now == LINK_USB) { usb_read_done(); return; }
#endif
#ifndef LINK_NO_UART
    uart_read_done();
#endif
}

uint8_t *link_room(uint32_t *size) {
#ifndef LINK_NO_USB
    if (now == LINK_USB) {
        return usb_room(size);
    }
#endif
#ifndef LINK_NO_UART
    if (now == LINK_UART) return uart_room(size);
#endif
    *size = 0;
    return 0;
}

void link_speed(uint32_t baud) {
#ifndef LINK_NO_UART
    if (now == LINK_UART) speed_want = baud;
#else
    (void)baud;
#endif
}

void link_send(uint32_t n) {
#ifndef LINK_NO_USB
    if (now == LINK_USB) {
        usb_to += n;
        usb_push(!n);                                /* nothing more came: the rest goes too */
        if (!n && usb_from == usb_to && last_full && usb_tx_free()) {
            usb_send(usb_stage, 0);
            last_full = 0;
        }
        return;
    }
#endif
#ifndef LINK_NO_UART
    tx_filled += n;
    uart_kick();                                     /* starts it if the line is free */
#endif
}
