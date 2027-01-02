// The extension of the stock DSO-TC3 firmware. Derived from dso-tc3-custom ( firmware_ext, GPL-3.0 ); its own
// command protocol is replaced by AdHoc.
#ifndef EXT_H
#define EXT_H

#include <stdint.h>
#include <stdbool.h>
#include "stock_symbols.h"

/*
 * Nothing prepares RAM_EXT for us, and a warm reset keeps its old contents. The first entry into the extension, from
 * any entry point ( USB, hooks, ISRs ), fills .data and clears .bss. Every entry point calls ext_init() first.
 */
#define EXT_MAGIC 0x45585432u
extern uint32_t g_ext_magic;
void ext_init_slow(void);
static inline void ext_init(void)
{
  if (__builtin_expect(g_ext_magic != EXT_MAGIC, 0))
    ext_init_slow();
}

#ifdef __arm__
static inline uint32_t irq_save(void)
{
  uint32_t pm;
  __asm__ volatile("mrs %0, primask\n\tcpsid i" : "=r"(pm) :: "memory");
  return pm;
}
static inline void irq_restore(uint32_t pm) { __asm__ volatile("msr primask, %0" :: "r"(pm) : "memory"); }
static inline void mem_barrier(void) { __asm__ volatile("dmb" ::: "memory"); }
// The cycle counter of the core ( DWT ), started on the first use.
static inline uint32_t cycles_now(void)
{
  *(volatile uint32_t *)0xE000EDFCu |= 1u << 24; // DEMCR.TRCENA
  *(volatile uint32_t *)0xE0001000u |= 1u;       // DWT_CTRL.CYCCNTENA
  return *(volatile uint32_t *)0xE0001004u;
}
#else // the virtual instrument on a computer: one thread
static inline uint32_t irq_save(void) { return 0; }
static inline void irq_restore(uint32_t pm) { (void)pm; }
static inline void mem_barrier(void) { __asm__ volatile("" ::: "memory"); }
uint32_t cycles_now(void); // the virtual instrument gives it
#endif

// ---------------------------------------------------------------- usb.c

#define USB_PACKET 64
bool usb_tx_idle(void);                     // the former packet has been taken by the computer
void usb_send(const uint8_t *buf, int len); // one short packet, len < USB_PACKET
void usb_cancel(void);                      // takes back a packet of ours the computer has not taken

// ---------------------------------------------------------------- remote.c

// A packet of the USB handler ( interrupt context ): false - it is not ours, the stock console gets it.
bool remote_packet(const uint8_t *data, uint32_t len);
void remote_task(void); // main loop
void remote_pump(void); // the main loop inside a stock wait: moves bytes to the line, never waits
bool remote_listening(void); // a session with a subscription

// ---------------------------------------------------------------- screen.c : REMOTE CONTROL on the panel while a client listens

void screen_session(void);            // a session begins or ends
void screen_follow(bool listening);   // puts the screen aside, or brings it back
void screen_key(void);                // takes the buttons a person presses at the words
void extension_wait_hook(void);       // frames.c: the renderer's wait for the burst

// ---------------------------------------------------------------- frames.c : the burst frame

#define FRAME_SAMPLES    600
#define LOGIC_HYSTERESIS 32 // ADC codes around the threshold of a logic line

typedef struct
{
  uint32_t sequence;    // of the burst
  uint32_t sample_rate; // float bits of g_ScopeState+0xb0
  uint16_t gain;        // STOCK_GAIN at capture time
  uint8_t  vdiv, tdiv, probe;
  union
  {
    uint16_t samples[FRAME_SAMPLES];
    uint32_t words[FRAME_SAMPLES / 2]; // the same, for the word-wide copy
  };
} Frame;

const Frame *frame_ready(void); // the oldest frame, unchanged until frame_done; NULL - none yet, bursts are taken
void frame_done(void);
void frames_reset(void);        // a new listener: nothing is in flight
void frames_stop(void);         // nobody listens: no more bursts are copied
uint32_t frames_skipped(void);  // bursts that came while both slots were taken, since power on

// ---------------------------------------------------------------- roll.c : the ring of roll samples

#define ROLL_RING 1024u // a power of two

typedef struct
{
  volatile uint32_t count; // absolute index of the next sample to be written
  volatile uint32_t base;  // first index recorded under the present T/div
  volatile uint32_t epoch; // bumps whenever T/div changes
  uint32_t last_tdiv;
  uint16_t ring[ROLL_RING]; // raw12 | vdiv << 12
} Roll;

extern Roll g_roll;

// ---------------------------------------------------------------- ui.c : what a person does with the buttons

// Fields of the stock menu cursor ( g_UiState[1] ).
enum UiField
{
  UI_POSITION = 1,
  UI_VDIV     = 2,
  UI_PROBE    = 3,
  UI_TDIV     = 4,
  UI_COUPLING = 5,
  UI_TRIGGER  = 6,
  UI_EDGE     = 7,
  UI_TRIGMODE = 8,
};

enum UiResult { UI_OK, UI_NOT_SCOPE, UI_RANGE, UI_BUSY };

bool ui_in_scope(void); // the scope is on the screen
int ui_set_field(int field, int value);
int ui_set_runstop(bool stop);
int ui_press(int button); // org.unirail Button of the protocol
bool ui_take_injected(void); // the mailbox holds a press of the client, not of a person

#define TESTER_PAIRS 6
void tester_write(const uint32_t stray[TESTER_PAIRS], uint32_t scale, bool save); // float bits
void tester_read(uint32_t stray[TESTER_PAIRS], uint32_t *scale);

// ---------------------------------------------------------------- gen.c : the signal generator

typedef struct
{
  uint32_t wave, freq, duty;
  uint32_t amp; // float bits, volts
} GenSetting;

void gen_get(GenSetting *out);
void gen_set(const GenSetting *in);

#endif // EXT_H
