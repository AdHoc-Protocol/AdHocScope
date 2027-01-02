/*
 * Roll mode, T/div 15..21 ( from dso-tc3-custom roll.c ). There is no DMA burst on this path: the ADC
 * end-of-conversion interrupt, redirected here, runs the stock handler and appends the raw sample to our ring with
 * the V/div index in the top 4 bits.
 */
#include "ext.h"

#define ADC1_DAT (*(volatile uint32_t *)0x4002084cu)

Roll g_roll;

void extension_adc_isr(void)
{
  ext_init();
  const uint32_t raw = ADC1_DAT & 0xFFFu;
  stock_adc_isr();

  const uint32_t tdiv = scope_get_tdiv();
  const uint32_t n = g_roll.count;

  if (n == 0 && g_roll.epoch == 0) // first sample since init
  {
    g_roll.last_tdiv = tdiv;
  }
  else if (tdiv != g_roll.last_tdiv)
  {
    g_roll.last_tdiv = tdiv;
    g_roll.base = n;
    g_roll.epoch++;
  }

  g_roll.ring[n % ROLL_RING] = (uint16_t)(raw | ((scope_get_vdiv() & 0xFu) << 12));
  mem_barrier();
  g_roll.count = n + 1;
}
