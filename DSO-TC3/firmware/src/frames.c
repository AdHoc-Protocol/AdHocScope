/*
 * Burst frames ( from dso-tc3-custom frames.c ). The stock DMA1_CH1 transfer-complete ISR ( 0x08005980 ) only
 * clears the TC flag and sets g_ScopeState+0xa0 = 1; its vector is redirected here. This ISR does the same two
 * writes; the finished 600-sample burst is copied only into a free slot while a client listens, so nothing is copied
 * that is not sent. Two slots: one goes to the line straight from it while the next burst is taken into the other, so
 * the line does not stand. A burst that finds both taken is counted as skipped; it is still in the stock buffer, and
 * when the acquisition is stopped ( single shot ) it is taken from there.
 *
 * T/div 0..2 ( 1, 2, 5 us ): the stock path runs ADC1+ADC2 interleaved with a polled DMA transfer and no interrupt.
 * extension_wait_hook replaces the renderer's call of the stock wait/copy routine, runs it and takes the trace if
 * it changed.
 */
#include <stddef.h>
#include "ext.h"

#define DMA1_IFCR        (*(volatile uint32_t *)0x40020004u)
#define DMA1_IFCR_CTCIF1 2u
#define TRACE_WORDS      (FRAME_SAMPLES / 2)

#define SLOTS 2u

static struct
{
  uint32_t bursts;                 // numbers the frames
  volatile uint32_t skipped;       // bursts no slot was free for
  const volatile uint32_t *missed; // the buffer of the newest burst not copied, NULL - none
  volatile uint32_t full;          // slots filled and not yet sent
  uint32_t first;                  // the oldest of them: it is being sent
  bool listening;
  Frame slot[SLOTS];
} s_frame;

// In the DMA ISR, or in the main loop with the interrupts off.
static void take(const volatile uint32_t *src)
{
  Frame *sl = &s_frame.slot[(s_frame.first + s_frame.full) % SLOTS];

  for (int i = 0; i < TRACE_WORDS; i++) // two samples per load
    sl->words[i] = src[i];
  sl->sample_rate = SS_U32(SS_SAMPLE_RATE);
  sl->gain  = (uint16_t)STOCK_GAIN;
  sl->vdiv  = (uint8_t)scope_get_vdiv();
  sl->tdiv  = (uint8_t)scope_get_tdiv();
  sl->probe = (uint8_t)scope_get_probe();
  sl->sequence = s_frame.bursts;
  mem_barrier();
  s_frame.missed = NULL;
  s_frame.full++;
}

static void arrived(const volatile uint32_t *src)
{
  s_frame.bursts++;

  if (s_frame.listening && s_frame.full < SLOTS)
    take(src);
  else
  {
    s_frame.missed = src;
    if (s_frame.listening)
      s_frame.skipped++;
  }
}

static const volatile uint32_t *stock_buffer(void)
{
  return scope_get_tdiv() < 3 ? (const volatile uint32_t *)(g_ScopeState + SS_TRACE)
                              : (const volatile uint32_t *)g_AdcRawBuffer;
}

const Frame *frame_ready(void)
{
  uint32_t pm = irq_save();

  if (s_frame.full == 0 && s_frame.missed && scope_get_run_stop()) // stopped: no further burst comes, the newest goes
  {
    if (s_frame.listening && s_frame.skipped)
      s_frame.skipped--; // it was counted, and it is sent after all
    take(s_frame.missed);
  }

  s_frame.listening = true;
  irq_restore(pm);
  return s_frame.full ? &s_frame.slot[s_frame.first] : NULL;
}

void frame_done(void)
{
  uint32_t pm = irq_save();
  if (s_frame.full)
  {
    s_frame.first = (s_frame.first + 1) % SLOTS;
    s_frame.full--;
  }
  irq_restore(pm);
}

void frames_reset(void)
{
  uint32_t pm = irq_save();
  s_frame.listening = false;
  s_frame.first = s_frame.full = 0;
  s_frame.missed = s_frame.bursts ? stock_buffer() : NULL; // a stopped scope shows its picture to a new listener
  irq_restore(pm);
}

void frames_stop(void) { s_frame.listening = false; }

uint32_t frames_skipped(void) { return s_frame.skipped; }

void extension_dma_isr(void)
{
  ext_init();
  DMA1_IFCR = DMA1_IFCR_CTCIF1; // clear CH1 transfer-complete
  SS_U8(SS_BURST_DONE) = 1;     // stock burst handshake
  arrived((const volatile uint32_t *)g_AdcRawBuffer);
}

static uint32_t trace_hash(void)
{
  const volatile uint32_t *t = (const volatile uint32_t *)(g_ScopeState + SS_TRACE);
  uint32_t h = 2166136261u;

  for (int i = 0; i < TRACE_WORDS; i++)
    h = (h ^ t[i]) * 16777619u;

  return h;
}

void extension_wait_hook(void)
{
  ext_init();

  // The DMA ISR path, or nobody waits for this trace: the hashes are not paid for.
  if (scope_get_tdiv() >= 3 || (!s_frame.listening && SS_I32(SS_TRIGMODE) != 2))
  {
    stock_single_wait();
    return;
  }

  const uint32_t before = trace_hash();
  stock_single_wait();

  if (trace_hash() != before)
  {
    uint32_t pm = irq_save();
    arrived((const volatile uint32_t *)(g_ScopeState + SS_TRACE));
    irq_restore(pm);
  }
}
