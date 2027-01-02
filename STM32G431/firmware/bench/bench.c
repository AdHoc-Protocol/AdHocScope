/* What this chip on this board really does: the clocks, the converters ( rates, resolutions, interleaving, noise ),
   the reading of the pins by DMA and the USB. The report goes to the computer as text: node test/bench.mjs.
   No wires are needed: the voltage comes from the converters to voltage inside ( DAC1 on PA4, which it drives, and
   DAC3 through the amplifier 1 ). Nothing may be connected to PA4.

   The host sends one byte: 'r' - the report, 's' - 4 MB as fast as they go. */
#include <stddef.h>
#include "chip.h"
#include "board.h"
#include "clock.h"
#include "usb.h"

extern __attribute__((noreturn)) void bootloader_restart(void);
extern uint16_t capture_memory[];
#define SAMPLES 8192u                       /* the 16 KB of the capture memory */

/* ---------------------------------------------------------------- the report */

static char report[6144];
static uint32_t length;

static void say(const char *s) { while (*s && length < sizeof report) report[length++] = *s++; }

/* v / 10^decimals */
static void say_number(uint32_t v, int decimals) {
    char d[12];
    int n = 0;
    do { d[n++] = (char)('0' + v % 10u); v /= 10u; } while (v || n <= decimals);
    char out[14];
    int k = 0;
    while (n) { if (n == decimals) out[k++] = '.'; out[k++] = d[--n]; }
    out[k] = 0;
    say(out);
}

static uint32_t root(uint64_t v) {
    uint64_t r = 0, bit = 1ull << 62;
    while (bit > v) bit >>= 2;
    while (bit) {
        if (v >= r + bit) { v -= r + bit; r = (r >> 1) + bit; } else r >>= 1;
        bit >>= 2;
    }
    return (uint32_t)r;
}

/* The mean and the standard deviation of samples, both times 100. */
static void say_noise(const uint16_t *s, uint32_t n) {
    uint64_t sum = 0, square = 0;
    for (uint32_t i = 0; i < n; i++) { sum += s[i]; square += (uint32_t)s[i] * s[i]; }
    const uint64_t variance_e4 = (square * n - sum * sum) * 10000u / n / n;
    say("mean "); say_number((uint32_t)(sum * 100u / n), 2);
    say(", noise "); say_number(root(variance_e4), 2); say(" steps RMS");
}

/* ---------------------------------------------------------------- the converters */

static void adc_off(uint32_t a) {
    if (ADC_CR(a) & ADC_CR_ADSTART) { ADC_CR(a) |= ADC_CR_ADSTP; while (ADC_CR(a) & ADC_CR_ADSTP) { } }
    if (ADC_CR(a) & ADC_CR_ADEN) { ADC_CR(a) |= ADC_CR_ADDIS; while (ADC_CR(a) & ADC_CR_ADEN) { } }
}

static void adc_on(uint32_t a) {
    ADC_CR(a) &= ~ADC_CR_DEEPPWD;
    ADC_CR(a) |= ADC_CR_ADVREGEN;
    delay_us(30);
    ADC_CR(a) |= ADC_CR_ADCAL;                              /* single ended */
    while (ADC_CR(a) & ADC_CR_ADCAL) { }
    delay_us(2);
    ADC_ISR(a) = ADC_ISR_ADRDY;
    ADC_CR(a) |= ADC_CR_ADEN;
    while (!(ADC_ISR(a) & ADC_ISR_ADRDY)) { }
}

/* mode: 1..3 - HCLK / 1, 2, 4; 0 - the output P of the PLL, VCO / p */
static void adc_clock(uint32_t mode, uint32_t p, uint32_t common) {
    adc_off(ADC1);
    adc_off(ADC2);
    if (!mode) {                                            /* P can be changed with the PLL off only */
        irq_off();
        RCC_CFGR = (RCC_CFGR & ~3u) | 1u;
        while ((RCC_CFGR & 0xCu) != 0x4u) { }
        RCC_CR &= ~(1u << 24);
        while (RCC_CR & (1u << 25)) { }
        RCC_PLLCFGR = (RCC_PLLCFGR & ~(0x1Fu << 27)) | p << 27;
        RCC_CR |= 1u << 24;
        while (!(RCC_CR & (1u << 25))) { }
        RCC_CFGR |= 3u;
        while ((RCC_CFGR & 0xCu) != 0xCu) { }
        irq_on();
    }
    RCC_CCIPR = (RCC_CCIPR & ~(3u << 28)) | 1u << 28;       /* ADC12: "P" when CKMODE is 0 */
    ADC12_CCR = ADC_CCR_CKMODE(mode) | common;
    adc_on(ADC1);
    adc_on(ADC2);
}

static void dma_to_memory(uint32_t channel, uint32_t request, uint32_t from, uint32_t count, uint32_t size_bits) {
    DMA_CCR(DMA1, channel) = 0;
    DMA_IFCR(DMA1) = 0xFu << (4u * (channel - 1u));
    DMAMUX_CCR(DMAMUX_OF_DMA1(channel)) = request;
    DMA_CPAR(DMA1, channel) = from;
    DMA_CMAR(DMA1, channel) = (uint32_t)capture_memory;
    DMA_CNDTR(DMA1, channel) = count;
    DMA_CCR(DMA1, channel) = DMA_PL_TOP | DMA_MINC | size_bits | DMA_EN;
}

#define DMA_DONE(channel) (DMA_ISR(DMA1) & (2u << (4u * ((channel) - 1u))))

/* SAMPLES conversions of one input, one after another: the core clocks they took, 0 - a result was lost. */
static uint32_t convert_at(uint32_t a, uint32_t input, uint32_t resolution, uint32_t sampling) {
    const uint32_t channel = a == ADC1 ? 1u : 2u, request = a == ADC1 ? DMAREQ_ADC1 : DMAREQ_ADC2;
    ADC_SQR1(a) = input << 6;
    ADC_SMPR1(a) = input < 10u ? sampling << (3u * input) : 0;
    ADC_SMPR2(a) = input < 10u ? 0 : sampling << (3u * (input - 10u));
    ADC_CFGR(a) = ADC_CFGR_RES(resolution) | ADC_CFGR_CONT | ADC_CFGR_DMAEN | ADC_CFGR_OVRMOD | 1u << 31;
    ADC_ISR(a) = 0x7FFu;
    dma_to_memory(channel, request, a + 0x40u, SAMPLES, DMA_PSIZE_16 | DMA_MSIZE_16);
    irq_off();
    const uint32_t from = DWT_CYCCNT;
    ADC_CR(a) |= ADC_CR_ADSTART;
    while (!DMA_DONE(channel) && DWT_CYCCNT - from < 200000000u) { }
    const uint32_t cycles = DWT_CYCCNT - from, lost = ADC_ISR(a) & ADC_ISR_OVR;
    irq_on();
    ADC_CR(a) |= ADC_CR_ADSTP;
    while (ADC_CR(a) & ADC_CR_ADSTP) { }
    DMA_CCR(DMA1, channel) = 0;
    ADC_CFGR(a) = 0;
    return lost || !DMA_DONE(channel) ? 0 : cycles;
}

/* 2.5 cycles of sampling, the shortest */
static uint32_t convert(uint32_t a, uint32_t input, uint32_t resolution) { return convert_at(a, input, resolution, 0); }

static void say_rate(uint32_t samples, uint32_t cycles) {
    if (!cycles) { say("results lost"); return; }
    say_number((uint32_t)((uint64_t)samples * (core_hz / 1000u) / cycles), 3);
    say(" Msps");
}

/* Both converters on PA1, each started by its own compare channel of TIM1, half a period apart ( period 0: both
   free running, ADC2 started half a conversion after ADC1 ). Each fills a half of the memory. */
static uint32_t two_converters(uint32_t period, uint32_t half) {
    const uint32_t a[2] = {ADC1, ADC2};
    for (uint32_t i = 0; i < 2; i++) {
        ADC_SQR1(a[i]) = 2u << 6;                           /* PA1 is the input 2 of both */
        ADC_SMPR1(a[i]) = 0;
        ADC_SMPR2(a[i]) = 0;
        ADC_CFGR(a[i]) = ADC_CFGR_EXTSEL(i ? EXT_TIM1_CC2 : EXT_TIM1_CC1) | ADC_CFGR_RISING | ADC_CFGR_DMAEN
                       | ADC_CFGR_OVRMOD | (period ? 0 : ADC_CFGR_CONT) | 1u << 31;
        ADC_ISR(a[i]) = 0x7FFu;
        dma_to_memory(i + 1u, i ? DMAREQ_ADC2 : DMAREQ_ADC1, a[i] + 0x40u, SAMPLES / 2u, DMA_PSIZE_16 | DMA_MSIZE_16);
        DMA_CCR(DMA1, i + 1u) = 0;
        DMA_CMAR(DMA1, i + 1u) = (uint32_t)(capture_memory + i * SAMPLES / 2u);
        DMA_CCR(DMA1, i + 1u) = DMA_PL_TOP | DMA_MINC | DMA_PSIZE_16 | DMA_MSIZE_16 | DMA_EN;
    }
    RCC_APB2ENR |= 1u << 11;                                /* TIM1 */
    (void)RCC_APB2ENR;
    TIM_CR1(TIM1) = 0;
    TIM_ARR(TIM1) = period ? period - 1u : 0xFFFFu;
    TIM_CNT(TIM1) = 0;
    TIM_CCMR1(TIM1) = 7u << 4 | 7u << 12;                   /* the output rises at its compare */
    TIM_CCR1(TIM1) = 8u;
    TIM_CCR2(TIM1) = 8u + half;
    TIM_CCER(TIM1) = 1u | 1u << 4;
    TIM_BDTR(TIM1) = 1u << 15;                              /* outputs on inside; no pin is given to them */
    irq_off();
    ADC_CR(ADC1) |= ADC_CR_ADSTART;
    ADC_CR(ADC2) |= ADC_CR_ADSTART;
    const uint32_t from = DWT_CYCCNT;
    TIM_CR1(TIM1) = 1u;
    while (!(DMA_DONE(1) && DMA_DONE(2)) && DWT_CYCCNT - from < 200000000u) { }
    const uint32_t cycles = DWT_CYCCNT - from, lost = (ADC_ISR(ADC1) | ADC_ISR(ADC2)) & ADC_ISR_OVR;
    const uint32_t done = DMA_DONE(1) && DMA_DONE(2);
    irq_on();
    TIM_CR1(TIM1) = 0;
    for (uint32_t i = 0; i < 2; i++) {
        ADC_CR(a[i]) |= ADC_CR_ADSTP;
        while (ADC_CR(a[i]) & ADC_CR_ADSTP) { }
        DMA_CCR(DMA1, i + 1u) = 0;
        ADC_CFGR(a[i]) = 0;
    }
    return lost || !done ? 0 : cycles;
}

/* The voltages the converters are tried on: DAC1 on PA4 ( ADC2 input 17 ), DAC3 behind the amplifier 1 ( ADC1
   input 13 ). */
static void voltages(uint32_t code) {
    RCC_AHB2ENR |= 1u << 16 | 1u << 18;                     /* DAC1, DAC3 */
    RCC_APB2ENR |= 1u;                                      /* SYSCFG: the amplifiers */
    (void)RCC_APB2ENR;
    pin_mode(GPIOA, 4, PIN_ANALOG);
    DAC_MCR(DAC1) = 2u << 14;                               /* the pin, buffered; a bus above 160 MHz */
    DAC_MCR(DAC3) = 2u << 14 | 3u;                          /* inside only */
    DAC_CR(DAC1) = 1u;
    DAC_CR(DAC3) = 1u;
    delay_us(20);
    DAC_DHR1(DAC1) = code;
    DAC_DHR1(DAC3) = code;
    OPAMP_CSR(1) = OPAMP_EN | OPAMP_VP_DAC | OPAMP_VM_FOLLOW | OPAMP_FAST | OPAMP_INTERNAL;
    delay_us(100);
}

typedef struct { const char *name; uint8_t mode, p, above; } converter_clock_t;

static const converter_clock_t clocks[] = {
    {"HCLK/4     42.50 MHz          ", 3, 7, 0},
    {"PLL P /7   48.57 MHz          ", 0, 7, 0},
    {"PLL P /6   56.67 MHz ( 1 ADC )", 0, 6, 0},
    {"HCLK/2     85.00 MHz OVERCLOCK", 2, 7, 1},
};

static void converters(void) {
    RCC_AHB1ENR |= 1u | 1u << 2;                            /* DMA1, DMAMUX */
    RCC_AHB2ENR |= 1u << 13;                                /* ADC1, ADC2 */
    (void)RCC_AHB2ENR;
    pin_mode(GPIOA, 1, PIN_ANALOG);
    voltages(2048);
    for (uint32_t i = 0; i < sizeof clocks / sizeof *clocks; i++) {
        adc_clock(clocks[i].mode, clocks[i].p, 0);
        say("\nADC clock "); say(clocks[i].name); say("\n");
        static const uint8_t bits[] = {12, 10, 8, 6};
        for (uint32_t r = 0; r < 4; r++) {
            say("  "); say_number(bits[r], 0); say(" bits: ");
            const uint32_t took = convert(ADC2, 17, r);
            say_rate(SAMPLES, took);
            if (took) { say(", "); say_noise(capture_memory, SAMPLES); }
            say("\n");
        }
        say("  12 bits, ADC1 through the amplifier: ");
        if (convert(ADC1, 13, 0)) say_noise(capture_memory, SAMPLES); else say("results lost");
        say("\n");
    }

    say("\nBoth ADC on PA1, 8192 samples into two halves of the memory\n");
    static const struct { uint8_t mode, period, half; const char *name; } pairs[] = {
        {3, 64, 32, "  HCLK/4, 16 ADC clocks a period, half a period apart: "},
        {3,  0, 30, "  HCLK/4, free running ( 15 clocks a conversion ):    "},
        {2, 32, 16, "  HCLK/2, 16 ADC clocks a period ( overclock ):       "},
        {2,  0, 15, "  HCLK/2, free running ( overclock ):                 "},
    };
    for (uint32_t i = 0; i < sizeof pairs / sizeof *pairs; i++) {
        adc_clock(pairs[i].mode, 7, 0);
        say(pairs[i].name);
        say_rate(SAMPLES, two_converters(pairs[i].period, pairs[i].half));
        say("\n");
    }

    say("\nDAC1 at 2048 ( PA4 ), ADC2: the sampling time decides what a source that is not fast enough reads\n");
    voltages(2048);
    static const uint8_t times[] = {0, 1, 2, 3, 4, 6};
    static const char *const names[] = {"2.5", "6.5", "12.5", "24.5", "47.5", "247.5"};
    for (uint32_t i = 0; i < sizeof times; i++) {
        adc_clock(3, 7, 0);
        say("  "); say(names[i]); say(" cycles: ");
        if (convert_at(ADC2, 17, 0, times[i])) say_noise(capture_memory, SAMPLES); else say("results lost");
        say("\n");
    }

    say("\nLevels of DAC1 read by ADC2 ( 42.5 MHz ): the code set - the mean read\n");
    adc_clock(3, 7, 0);
    for (uint32_t code = 100; code <= 3996; code += 974) {
        voltages(code);
        say("  "); say_number(code, 0); say(": ");
        if (convert(ADC2, 17, 0)) say_noise(capture_memory, SAMPLES); else say("results lost");
        say("\n");
    }

    ADC12_CCR |= ADC_CCR_VREFEN;                            /* the reference inside: VDDA */
    delay_us(20);
    ADC_SMPR2(ADC1) = 0;
    ADC_SQR1(ADC1) = 18u << 6;
    ADC_SMPR2(ADC1) = 7u << 24;                             /* 640.5 cycles for it */
    ADC_CFGR(ADC1) = 1u << 31;
    ADC_ISR(ADC1) = 0x7FFu;
    ADC_CR(ADC1) |= ADC_CR_ADSTART;
    while (!(ADC_ISR(ADC1) & ADC_ISR_EOC)) { }
    say("VDDA "); say_number(3000u * VREFINT_CAL / ADC_DR(ADC1), 3); say(" V ( by the reference inside )\n");
}

/* ---------------------------------------------------------------- the pins read by DMA ( a logic analyzer ) */

/* A part of the time the samples should take is waited with nothing touching the bus, then what has come is counted. */
static void pins_on(uint32_t dma, uint32_t channel, uint32_t mux, uint32_t p) {
    TIM_CR1(TIM8) = 0;
    TIM_ARR(TIM8) = p - 1u;
    TIM_CNT(TIM8) = 0;
    TIM_DIER(TIM8) = 0;
    TIM_EGR(TIM8) = 1u;
    DMA_CCR(dma, channel) = 0;
    DMAMUX_CCR(mux) = DMAREQ_TIM8_UP;
    DMA_CPAR(dma, channel) = GPIOB + 0x10u;
    DMA_CMAR(dma, channel) = (uint32_t)capture_memory;
    DMA_CNDTR(dma, channel) = SAMPLES;
    DMA_CCR(dma, channel) = DMA_PL_TOP | DMA_MINC | DMA_PSIZE_16 | DMA_MSIZE_16 | DMA_EN;
    TIM_DIER(TIM8) = 1u << 8;                               /* a request at the update */
    const uint32_t window = SAMPLES * p / 2u;
    irq_off();
    const uint32_t from = DWT_CYCCNT;
    TIM_CR1(TIM8) = 1u;
    while (DWT_CYCCNT - from < window) { }
    const uint32_t left = DMA_CNDTR(dma, channel), cycles = DWT_CYCCNT - from;
    irq_on();
    TIM_CR1(TIM8) = 0;
    TIM_DIER(TIM8) = 0;
    DMA_CCR(dma, channel) = 0;
    DMAMUX_CCR(mux) = 0;
    say_rate(SAMPLES - left, cycles);
}

static void pins(void) {
    say("\nGPIOB read by DMA on each period of TIM8 ( 16 bits a sample ): DMA1, DMA2\n");
    RCC_APB2ENR |= 1u << 13;                                /* TIM8 */
    RCC_AHB1ENR |= 1u << 1;                                 /* DMA2 */
    (void)RCC_AHB1ENR;
    DMAMUX_CCR(0) = DMAMUX_CCR(1) = DMAMUX_CCR(2) = 0;
    static const uint8_t periods[] = {4, 5, 6, 7, 8, 9, 10};
    for (uint32_t i = 0; i < sizeof periods; i++) {
        const uint32_t p = periods[i];
        say("  every "); say_number(p, 0); say(" clocks, asked ");
        say_number(core_hz / (p * 10000u), 2); say(" Msps: got ");
        pins_on(DMA1, 3, DMAMUX_OF_DMA1(3), p);
        say(", ");
        pins_on(DMA2, 1, DMAMUX_OF_DMA2(1), p);
        say("\n");
    }
    /* which channel of the multiplexer serves DMA2 channel 1 here */
    static const uint8_t candidates[] = {6, 8};
    for (uint32_t i = 0; i < 2; i++) {
        say("  DMA2 channel 1 through the multiplexer channel "); say_number(candidates[i], 0); say(", every 10 clocks: ");
        pins_on(DMA2, 1, candidates[i], 10);
        say("\n");
    }
    /* no timer: the DMA reads as fast as it can */
    DMA_CCR(DMA1, 3) = 0;
    DMA_CPAR(DMA1, 3) = GPIOB + 0x10u;
    DMA_CMAR(DMA1, 3) = (uint32_t)capture_memory;
    DMA_CNDTR(DMA1, 3) = SAMPLES;
    DMA_IFCR(DMA1) = 0xFu << 8;
    irq_off();
    const uint32_t from = DWT_CYCCNT;
    DMA_CCR(DMA1, 3) = 1u << 14 | DMA_PL_TOP | DMA_MINC | DMA_PSIZE_16 | DMA_MSIZE_16 | DMA_EN;
    while (!DMA_DONE(3)) { }
    const uint32_t cycles = DWT_CYCCNT - from;
    irq_on();
    DMA_CCR(DMA1, 3) = 0;
    say("  without a timer, one read after another: "); say_rate(SAMPLES, cycles); say("\n");
}

/* ---------------------------------------------------------------- the report and the stream */

static void clocks_of_the_board(void) {
    say("STM32G431 bench\ncore "); say_number(core_hz / 1000000u, 0);
    say(" MHz, the crystal "); say(hse_hz ? "8 MHz runs" : "does NOT run");
    RCC_APB1ENR1 |= 1u << 28;
    PWR_CR1 |= 1u << 8;                                     /* the backup domain may be written */
    RCC_BDCR |= 1u;                                         /* LSEON */
    const uint32_t from = millis();
    while (!(RCC_BDCR & 2u) && millis() - from < 3000u) { }
    say(", 32768 Hz "); say(RCC_BDCR & 2u ? "runs\n" : "does NOT run\n");
}

static void make_report(void) {
    length = 0;
    led(1);
    clocks_of_the_board();
    converters();
    pins();
    say("END\n");
    led(0);
}

/* The next packets of `n` bytes of `from` ( 0 - a pattern ) to the host; returns when the last one is queued. */
static void send(const char *from, uint32_t n) {
    uint32_t done = 0;
    while (done < n && usb_open()) {
        uint32_t room;
        uint8_t *p = usb_tx_room(&room);
        if (!p) continue;
        if (room > n - done) room = n - done;
        for (uint32_t i = 0; i < room; i++) p[i] = from ? (uint8_t)from[done + i] : (uint8_t)(done + i);
        usb_send(room);
        done += room;
    }
}

int main(void) {
    clock_init();
    RCC_AHB2ENR |= 1u << 0 | 1u << 1 | 1u << 2;
    (void)RCC_AHB2ENR;
    led(0);
    pin_mode(LED_PORT, LED_PIN, PIN_OUTPUT);
    pin_mode(KEY_PORT, KEY_PIN, PIN_INPUT);
    GPIO_PUPDR(KEY_PORT) = (GPIO_PUPDR(KEY_PORT) & ~(3u << (2 * KEY_PIN))) | 1u << (2 * KEY_PIN);
    usb_init();

    for (;;) {
        if (usb_wants_bootloader() || (millis() > 500u && !(GPIO_IDR(KEY_PORT) >> KEY_PIN & 1u))) {
            const uint32_t from = millis();
            while (millis() - from < 50u) { }
            bootloader_restart();
        }
        const uint8_t *rx;
        if (!usb_read(usb_session(), &rx)) continue;
        const uint8_t command = rx[0];
        usb_read_done();
        if (command == 'r') {
            make_report();
            send(report, length);
        } else if (command == 's') {
            send(0, 4u << 20);
        }
    }
}
