/* A live capture of acq.c itself, on a PC: fake registers ( host/chip.h ), a fake DMA that writes a ramp whose value tells
   which instant it is, and every window that is handed out is checked to be one unbroken stretch of it, with its
   trigger where it is said to be, and to stay as it is until the next one.
   acq.c takes the chip.h beside it, so it is compiled in a folder of its own:
     mkdir acqtest
     cp firmware/src/acq.c firmware/src/acq.h firmware/src/samples.h firmware/src/live.h firmware/tests/acq_test.c firmware/tests/host/chip.h acqtest
     clang -std=gnu17 -O2 -w acqtest/acq_test.c -o acq_test.exe; ./acq_test.exe */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "acq.c"

static uint32_t ms;
uint32_t millis(void) { return ms; }
static uint64_t raw_now;          /* raw instants the converters have made */
static uint32_t at;               /* place in the DMA ring, transfers */
static int fails, frames, trig_frames, sweeps;
#define CHECK(c, ...) do { if (!(c)) { if (fails++ < 12) { printf("FAIL %s:%d ", #c, __LINE__); printf(__VA_ARGS__); printf("\n"); } } } while (0)

/* A ramp in instants given out: its value tells where a sample came from. */
#define PERIOD 4093u
static uint16_t sig(uint64_t out) { return (uint16_t)(out % PERIOD); }

static void irq(uint32_t bit) { if (DMA_CCR(1) & bit) { DMA1_ISR = bit; DMA1_Channel1_IRQHandler(); DMA1_ISR = 0; } }

static void feed(uint32_t raws) {
    const uint32_t units = a.raw ? a.units : RAW_WORDS * 2u;
    uint16_t *to = a.raw ? MEM16 : (uint16_t *)a.small;
    for (uint32_t i = 0; i < raws; i++) {
        to[at] = sig(raw_now++ / a.plan.k);
        at++;
        if (!a.raw && at == units / 2) irq(1u << 2);
        if (at == units) { at = 0; DMA_CNDTR(1) = units; irq(1u << 1); }
        else DMA_CNDTR(1) = units - at;
    }
}

static int borrow;
static void run_case(const char *name, int acquire, uint32_t rate, uint32_t len, int mode, int gaps) {
    const acq_horizontal_t h = {(uint8_t)acquire, rate, (uint16_t)len, 500, 1};
    const acq_trigger_t t = {(uint8_t)mode, EDGE_RISING, 2000, 8};
    ms = 1000; raw_now = 0; at = 0; frames = trig_frames = sweeps = 0;
    const int before = fails;
    acq_start(&h, &t);
    if (mode == TRIG_NORMAL) { CHECK(s.state == S_SEARCH && !a.window, "%s: NORMAL waits for its trigger", name); acq_stop(); return; }
    CHECK(s.state == S_LIVE, "%s: not live", name);
    const uint32_t L = s.length, per = a.per, ring = a.cap;
    CHECK((a.raw ? MEM_WORDS * 2u : (MEM_WORDS - RAW_WORDS) * 2u) >= (ring + L) * per, "%s: copy runs over: ring %u L %u per %u", name, ring, L, per);
    int64_t last_trig = -1; uint32_t first_ms = 0, last_ms = 0;
    uint16_t held[ACQ_MAX_LENGTH * 2]; const uint16_t *held_at = 0; uint32_t held_n = 0;
    double owed = 0;
    for (int step = 0; step < 30000; step++) {
        uint32_t dt = 1 + (uint32_t)(rand() % 7);
        if (gaps && rand() % 200 == 0) dt = 100 + (uint32_t)(rand() % 900);    /* a frame in the air: nobody looks */
        ms += dt;
        owed += (double)rate * a.plan.k * dt / 1000.0;
        uint32_t raws = (uint32_t)owed; owed -= raws;
        while (raws) {                                /* while nobody looks only the interrupts work */
            const uint32_t c = raws > 64 ? 64 : raws;
            feed(c); raws -= c;
        }
        /* what was handed out stays as it is until the next one */
        if (held_at) CHECK(!memcmp(held, held_at, held_n * 2), "%s: the handed out window changed", name);
        if (borrow && step % 50 == 0) {                        /* the switch of the input is read now and then */
            CHECK(acq_adc2_take(), "%s: no second converter", name);
            acq_adc2_return();
            if (a.plan.interleaved) at = 0;          /* the converters begin their small ring anew */
            CHECK(a.running, "%s: stopped", name);
        }
        acq_frame_t f;
        if (!acq_poll(&f)) continue;
        frames++;
        if (!first_ms) first_ms = ms - 1000;
        CHECK(f.live == 1, "live flag");
        CHECK(f.instants <= L && f.values == f.instants * per, "%s: n %u L %u", name, f.instants, L);
        CHECK(!(f.instants & 1), "odd");
        const uint16_t v0 = (uint16_t)((f.codes[0] + 8u) >> 4);
        for (uint32_t i = 0; i < f.instants; i++)
            for (uint32_t p = 0; p < per; p++) {
                const uint32_t got = f.codes[i * per + p] + 8u;       /* the reducer rounds down by a sixteenth */
                int bad = (got >> 4) != (uint32_t)sig(v0 + i);
                if (borrow && i) {                   /* the moment of the other converter: a sample or two missing */
                    const int step_ = (int)(got >> 4) - (int)((f.codes[(i - 1) * per + p] + 8u) >> 4);
                    bad = (step_ < 0 || step_ > 4) && step_ > -(int)PERIOD + 8;
                } else if (borrow) bad = 0;
                if (bad) { CHECK(0, "%s: frame %d instant %u of %u: %u after %u", name, frames, i, f.instants, got >> 4, i ? f.codes[(i - 1) * per + p] >> 4 : 0); i = f.instants - 1; break; }
            }
        if (f.triggered) {
            trig_frames++;
            CHECK(f.instants == L, "%s: a short triggered one", name);
            CHECK(((f.codes[f.trigger_index * per + per - 1] + 8u) >> 4) >= 2000u && ((f.codes[f.trigger_index * per] + 8u) >> 4) <= (borrow ? 2004u : acquire == ACQ_AVERAGE ? 2001u : 2000u), "%s: trigger at %u", name, f.codes[f.trigger_index * per] >> 4);
            CHECK(s.live.hit > (uint64_t)last_trig || last_trig < 0, "%s: a trigger twice", name);
            last_trig = s.live.hit;
        } else if (f.instants < L) sweeps++;
        if (mode == TRIG_NORMAL) CHECK(f.triggered, "%s: NORMAL without a trigger", name);
        if (last_ms && !f.triggered) CHECK(ms - last_ms >= LIVE_EVERY_MS, "%s: untriggered ones %u ms apart", name, ms - last_ms);
        last_ms = ms;
        held_at = f.codes; held_n = f.values; memcpy(held, f.codes, held_n * 2);
    }
    printf("%-34s L %4u ring %4u per %u k %4u: %5d frames, %5d triggered, %3d filling, first after %4u ms%s\n",
           name, L, ring, per, a.plan.k, frames, trig_frames, sweeps, first_ms, fails > before ? "  <-- FAIL" : "");
    const double crossings = (double)raw_now / a.plan.k / PERIOD;
    CHECK(frames > 20, "%s: few frames", name);
    if (mode != TRIG_FREE && !gaps) CHECK(trig_frames >= crossings * 0.9 - 2, "%s: %d triggered of %.0f crossings", name, trig_frames, crossings);
    acq_stop();
}

int main(void) {
    setvbuf(stdout, 0, _IONBF, 0);
    for (int gaps = 0; gaps < 2; gaps++) {
        printf(gaps ? "-- with times nobody looks\n" : "-- looked at all the time\n");
        if (!gaps) {                                 /* the converters restart while the other one is read */
            borrow = 1;
            run_case("average, ADC2 lent", ACQ_AVERAGE, 5000, 2000, TRIG_AUTO, 0);
            run_case("peak, ADC2 lent", ACQ_PEAK, 5000, 2000, TRIG_AUTO, 0);
            borrow = 0;
        }
        run_case("sample 3200/s screen auto", ACQ_SAMPLE, 3000, 324, TRIG_AUTO, gaps);
        run_case("sample 5000/s console auto", ACQ_SAMPLE, 5000, 2000, TRIG_AUTO, gaps);
        run_case("sample 5000/s console normal", ACQ_SAMPLE, 5000, 2000, TRIG_NORMAL, gaps);
        run_case("sample 20000/s console auto", ACQ_SAMPLE, 19000, 2000, TRIG_AUTO, gaps);
        run_case("sample 5000/s free", ACQ_SAMPLE, 5000, 2000, TRIG_FREE, gaps);
        run_case("sample 5000/s 4400 auto", ACQ_SAMPLE, 5000, 4400, TRIG_AUTO, gaps);
        run_case("average 5000/s console auto", ACQ_AVERAGE, 5000, 2000, TRIG_AUTO, gaps);
        run_case("peak 5000/s console auto", ACQ_PEAK, 5000, 2000, TRIG_AUTO, gaps);
        run_case("peak 2000/s screen normal", ACQ_PEAK, 2000, 324, TRIG_NORMAL, gaps);
    }
    printf(fails ? "%d FAILED\n" : "0 failed\n", fails);
    return fails != 0;
}
