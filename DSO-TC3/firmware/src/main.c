// Entry points of the extension. The hooks are placed into the stock image by the packer of the original project
// ( firmware_ext/tools/build_custom_fw.py, table HOOKS ): the symbol names are kept, so its table applies.
#include "ext.h"

uint32_t g_ext_magic;

#ifdef __arm__
extern uint32_t _sbss[], _ebss[], _sdata[], _edata[], _sidata[];
#endif

void ext_init_slow(void)
{
  uint32_t pm = irq_save();

  if (g_ext_magic != EXT_MAGIC) // an ISR may have finished the init meanwhile
  {
#ifdef __arm__
    for (uint32_t *p = _sbss; p < _ebss; p++)
      *(volatile uint32_t *)p = 0;
    const uint32_t *src = _sidata;
    for (uint32_t *p = _sdata; p < _edata; p++)
      *(volatile uint32_t *)p = *src++;
#endif
    g_ext_magic = EXT_MAGIC;
  }

  irq_restore(pm);
}

// Placed at 0x0805E000: the stock USB handler calls it for every packet of the serial port.
__attribute__((section(".text.entry"), used))
void extension_dispatch(uint8_t *req, uint32_t len)
{
  ext_init();

  if (req == 0 || len == 0 || !remote_packet(req, len))
    stock_console_dispatch(req, len);
}

// Replaces the call of the key consumer: once per pass of the main loop.
uint32_t extension_ui_hook(uint32_t *arg)
{
  ext_init();
  remote_task();
  screen_follow(remote_listening());
  if (!ui_take_injected()) // the client's press does what it says, the screen stays as it is
    screen_key();
  return stock_key_consumer(arg);
}

// Replaces the watchdog call inside the stock waits for a burst: the line does not stand while the converters work.
void extension_wait_poll(void)
{
  ext_init();
  remote_pump();
  stock_watchdog();
}
