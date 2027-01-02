//----------------------------------------------------------------------------------------------------------------------------------
// virt_hal.c - the virtual instrument: the firmware's own session and AdHoc code ( pc_cmds.c, adhoc/remote.c and the
// generated protocol ) on a computer, over TCP 127.0.0.1:5540 in place of the USB serial port.
//
//   dso1013-virtual [port [screen]]     screen - ms between the screen's captures while it runs, 200 by default;
//                                       0 - flat out, for measuring: a capture each pass, no sleep while bytes move
//
// The hardware is the upstream host tests' model ( test/mock_hal.c, compiled with the few functions below renamed )
// with live signals: a 1 kHz sine on CH1, the instrument's own generator ( or a 1 kHz square ) on CH2, records made as
// the FPGA stores them, a long capture that takes as long as its record, and a screen that captures while it is on RUN.
// With the environment variable VIRT_I2C set, the two inputs are an I2C bus instead, for the logic inputs: SCL on CH1,
// SDA on CH2, 100 kHz, a message every 2 ms from the trigger. Windows and Linux. NOTHING HERE HAS BEEN ON A REAL INSTRUMENT.
//----------------------------------------------------------------------------------------------------------------------------------

//The firmware headers first: windows.h defines words they use as names ( far, small )
#include "mock_hal.h"
#include "heap.h"
#include "remote.h"
#include "pc_logring.h"
#include "pc_cmds.h"
#include "pc_decim.h"
#include "pc_seq.h"

#ifdef _WIN32
#define WIN32_LEAN_AND_MEAN
#include <winsock2.h>
#include <ws2tcpip.h>
#include <windows.h>
#include <mmsystem.h>
#else
#include <arpa/inet.h>
#include <errno.h>
#include <fcntl.h>
#include <netinet/in.h>
#include <netinet/tcp.h>
#include <sys/socket.h>
#include <time.h>
#include <unistd.h>
#endif
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>


#define PI            3.14159265358979323846
#define CH1_HZ        1000.0
#define CH1_CODES     80.0
#define CH2_CODES     60.0
#define SCREEN_MS     200                    //a capture of the screen while it runs
#define TX_STAGE      (PC_TX_BYTES + 3)

//---------------------------------------------------------------- the computer

#ifdef _WIN32

//Windows lets a second program bind a taken port unless the first one forbids it
#define BIND_OPTION SO_EXCLUSIVEADDRUSE
#define SEND_FLAGS  0

static uint64_t os_ms(void)          { return GetTickCount64(); }
static void os_sleep(uint32_t ms)    { Sleep(ms); }
static int  would_block(void)        { return WSAGetLastError() == WSAEWOULDBLOCK; }
static void nonblocking(SOCKET s)    { u_long nb = 1; ioctlsocket(s, FIONBIO, &nb); }

static void os_init(void)
{
  WSADATA w;

  timeBeginPeriod(1);
  WSAStartup(MAKEWORD(2, 2), &w);
}

#else

typedef int SOCKET;
#define INVALID_SOCKET (-1)

//Linux keeps the port of a program that has ended for a while: an instrument that comes back takes it again
#define BIND_OPTION SO_REUSEADDR
#define SEND_FLAGS  MSG_NOSIGNAL              //a client that is gone ends the send, not the program

static uint64_t os_ms(void)
{
  struct timespec t;

  clock_gettime(CLOCK_MONOTONIC, &t);
  return (uint64_t)t.tv_sec * 1000u + (uint64_t)t.tv_nsec / 1000000u;
}

static void os_sleep(uint32_t ms)
{
  struct timespec t = { (time_t)(ms / 1000u), (long)(ms % 1000u) * 1000000L };

  nanosleep(&t, 0);
}

static int  would_block(void)        { return errno == EAGAIN || errno == EWOULDBLOCK || errno == EINTR; }
static void nonblocking(SOCKET s)    { fcntl(s, F_SETFL, fcntl(s, F_GETFL, 0) | O_NONBLOCK); }
static void closesocket(SOCKET s)    { close(s); }
static void os_init(void)            {}

#endif

//---------------------------------------------------------------- time

static uint64_t t0;

uint32_t pc_hal_ms(void)
{
  uint32_t ms = (uint32_t)(os_ms() - t0) + 5000;    //the firmware starts its clocks a while after reset

  mock.now = ms;
  return ms;
}

void pc_hal_delay_ms(uint32_t ms) { os_sleep(ms); (void)pc_hal_ms(); }

//The AdHoc library's aligned blocks come out of the instrument's heap too ( build.mjs renames them to these )
void *fw_aligned_alloc(size_t align, size_t n);
void *fw_calloc(size_t count, size_t size);
void *fw_aligned_recalloc(void *p, size_t count, size_t size, size_t align) { (void)align; return p ? NULL : fw_calloc(count, size); }
void *fw_aligned_malloc(size_t n, size_t align) { return fw_aligned_alloc(align, n); }

//---------------------------------------------------------------- the link

static SOCKET listener = INVALID_SOCKET, client = INVALID_SOCKET;
static uint32_t link_events;
static uint8_t rx_ring[1 << 16];
static uint32_t rx_head, rx_tail, rx_lent;
static uint8_t tx_stage[TX_STAGE];
static uint32_t tx_len, tx_at, tx_moved_ms;
static uint64_t moved;                       //bytes through the link, both ways

static void drop_client(const char *why)
{
  if(client == INVALID_SOCKET)
    return;

  closesocket(client);
  client = INVALID_SOCKET;
  link_events |= PC_LINK_DTR_DOWN;
  rx_head = rx_tail = rx_lent = 0;
  tx_len = tx_at = 0;
  printf("client gone ( %s ), heap peak %u of %u\n", why, heap_peak(), HEAP_BYTES);
  fflush(stdout);
}

//Called between the passes of the session only: a new client must not get what was being sent to the one before
static void port_accept(void)
{
  SOCKET s = accept(listener, 0, 0);

  if(s != INVALID_SOCKET)
  {
    int one = 1;

    drop_client("another one came");
    nonblocking(s);
    setsockopt(s, IPPROTO_TCP, TCP_NODELAY, (const char *)&one, sizeof one);
    client = s;
    link_events |= PC_LINK_DTR_UP;
    puts("client connected");
    fflush(stdout);
  }
}

static void port_poll(void)
{
  while(client != INVALID_SOCKET)
  {
    uint32_t used = rx_head - rx_tail, at = rx_head & 0xFFFF, room = sizeof rx_ring - used;
    int n;

    if(room > sizeof rx_ring - at)
      room = sizeof rx_ring - at;

    if(!room)
      break;

    n = recv(client, (char *)rx_ring + at, (int)room, 0);

    if(n > 0)
    {
      rx_head += (uint32_t)n;
      moved   += (uint32_t)n;
    }
    else
    {
      if(n == 0 || !would_block())
        drop_client("closed");

      break;
    }
  }
}

#ifdef PC_RX_COPIES      //an older tree, whose HAL hands the received bytes over by copy ( build.mjs tells )

uint32_t pc_hal_rx_read(uint8_t *dst, uint32_t max)
{
  uint32_t n = 0;

  port_poll();

  while(n < max && rx_tail != rx_head)
    dst[n++] = rx_ring[(rx_tail++) & 0xFFFF];

  return n;
}

#else

uint32_t pc_hal_rx_lend(const uint8_t **data, uint32_t max)
{
  uint32_t at, n;

  rx_tail += rx_lent;
  rx_lent  = 0;
  port_poll();
  at = rx_tail & 0xFFFF;
  n  = rx_head - rx_tail;

  if(n > max)
    n = max;

  if(n > sizeof rx_ring - at)
    n = sizeof rx_ring - at;

  if(n)
    *data = rx_ring + at;

  rx_lent = n;
  return n;
}

#endif

uint32_t pc_hal_rx_pending(void) { return rx_head - rx_tail - rx_lent; }

uint8_t *pc_hal_tx_buffer(uint32_t *capacity)
{
  *capacity = sizeof tx_stage;
  return tx_stage;
}

static void tx_push(void)
{
  while(client != INVALID_SOCKET && tx_at < tx_len)
  {
    int n = send(client, (const char *)tx_stage + tx_at, (int)(tx_len - tx_at), SEND_FLAGS);

    if(n <= 0)
    {
      if(!would_block())
        drop_client("send failed");

      break;
    }

    moved += (uint32_t)n;
    tx_at += (uint32_t)n;
    tx_moved_ms = pc_hal_ms();
  }

  if(tx_at >= tx_len)
    tx_len = tx_at = 0;
}

void pc_hal_tx_submit(uint32_t len)
{
  //Nobody listens: as the port with DTR down. An event not yet taken: as the port, the bytes are of the session before
  tx_len      = (client == INVALID_SOCKET || link_events) ? 0 : len;
  tx_at       = 0;
  tx_moved_ms = pc_hal_ms();
  tx_push();
}

int      pc_hal_tx_busy(void)    { tx_push(); return tx_len != 0; }
int      pc_hal_tx_pump(void)    { tx_push(); return tx_len != 0; }
uint32_t pc_hal_tx_idle_ms(void) { return tx_len ? pc_hal_ms() - tx_moved_ms : 0; }
void     pc_hal_tx_abort(void)   { tx_len = tx_at = 0; drop_client("no progress"); }
int      pc_hal_dtr(void)        { return client != INVALID_SOCKET; }

uint32_t pc_hal_link_take_events(void)
{
  uint32_t e = link_events;

  link_events = 0;
  return e;
}

//---------------------------------------------------------------- the signals

static double generator_hz(void)
{
  if(mock.gen_p16 && mock.gen_hw_en)
    return 200e6 * 65536.0 / (double)mock.gen_p16;

  return 1000.0;
}

static int i2c_bus;                                   //VIRT_I2C

//The level of SCL ( line 0 ) or SDA ( line 1 ) at time t: start, 3C written, 00 AF, stop, then the bus rests high.
//A bit is four quarters: SDA turns while SCL is low, SCL is high in the middle two
static int i2c_at(int line, double t)
{
  static const uint8_t bytes[] = { 0x78, 0x00, 0xAF };
  double q = fmod(t, 0.002);
  int bit, quarter, k;

  if(q < 0)
    q += 0.002;

  k = (int)(q / 2.5e-6);

  if(k < 2)
    return line == 0 || k < 1;                        //start: SDA falls while SCL is high

  k -= 2;
  bit     = k / 4;
  quarter = k % 4;

  if(bit >= 9 * (int)sizeof bytes)                    //stop: SDA rises while SCL is high
  {
    k -= 36 * (int)sizeof bytes;
    return k >= 3 || (line == 0 && k >= 1);
  }

  if(line == 0)
    return quarter == 1 || quarter == 2;

  return bit % 9 == 8 ? 0 : (bytes[bit / 9] >> (7 - bit % 9)) & 1;
}

//The 8-bit code of channel ch at time t, seconds from the trigger
static double code_at(int ch, double t)
{
  double v;

  if(i2c_bus)
    return i2c_at(ch, t) ? 128.0 + CH2_CODES : 128.0 - CH2_CODES;

  if(ch == 0)
    v = 128.0 + CH1_CODES * sin(2 * PI * CH1_HZ * t);
  else
  {
    double phase = t * generator_hz();
    double duty  = (mock.gen_p16 && mock.gen_hw_en) ? (double)mock.gen_h16 / (double)mock.gen_p16 : 0.5;

    phase -= floor(phase);
    v = 128.0 + (phase < duty ? CH2_CODES : -CH2_CODES);
  }

  return v < 0 ? 0 : v > 255 ? 255 : v;
}

//The two bytes of a 16-bit stored sample that reads back as code
static void stored16(double code, const pc_decim_cfg *dc, uint8_t *lo, uint8_t *hi)
{
  uint32_t v;

  if(dc->peak)
  {
    *lo = *hi = (uint8_t)code;
    return;
  }

  v = dc->scale_q24 ? (uint32_t)(code * 16777216.0 / dc->scale_q24 + 0.5) : (uint32_t)code;

  if(v > 0xFFFF)
    v = 0xFFFF;

  *lo = (uint8_t)v;
  *hi = (uint8_t)(v >> 8);
}

//The captures repeat one record, and making it anew each time ( sin of every sample ) would outweigh the firmware's
//own work in a measurement. So a record of the whole ring is kept: asked for again, it is there already, or, after an
//arm ( the mock writes over the ring ), is copied back
static struct record_key { uint32_t base, size, pre, divider, k, n, scale, peak, p16, h16, gen; } kept;
static uint8_t kept_ring[4][MOCK_RING_MAX];
static int ring_holds_kept;

//Words [ base, base + size ) of the ring hold a record whose trigger is word base + pre
static void fill_record(uint32_t base, uint32_t size, uint32_t pre, const pc_decim_cfg *dc)
{
  int wide = dc && dc->k;
  double word = wide ? dc->n * 5e-9 : (mock.fpga_divider + 1) * 2 * 5e-9;
  struct record_key key = { base, size, pre, mock.fpga_divider, wide ? dc->k : 0u, wide ? dc->n : 0u,
                            wide ? dc->scale_q24 : 0u, wide ? dc->peak : 0u, mock.gen_p16, mock.gen_h16, mock.gen_hw_en };
  uint32_t i;
  int ch;

  if(!memcmp(&key, &kept, sizeof key))
  {
    if(!ring_holds_kept)
      memcpy(mock.ring, kept_ring, sizeof kept_ring);

    ring_holds_kept = 1;
    return;
  }

  for(i=0;i<size;i++)
  {
    uint32_t at = (base + i) % MOCK_RING_MAX;
    double t = ((double)i - (double)pre) * word;

    for(ch=0;ch<2;ch++)
    {
      uint8_t *a = &mock.ring[2 * ch][at], *b = &mock.ring[2 * ch + 1][at];

      if(wide)
        stored16(code_at(ch, t), dc, a, b);
      else
      {
        *b = (uint8_t)code_at(ch, t);                            //B samples first
        *a = (uint8_t)code_at(ch, t + word / 2);
      }
    }
  }

  ring_holds_kept = 0;                                             //a part of it, or all of it anew

  if(size == MOCK_RING_MAX)
  {
    kept = key;
    memcpy(kept_ring, mock.ring, sizeof kept_ring);
    ring_holds_kept = 1;
  }
}

//---------------------------------------------------------------- the screen

uint16_t mock_screen_pixel(uint32_t row, uint32_t x);

//The display's buffer, so that reading it costs what a copy costs on the instrument: the mock computes every pixel
//anew, which would outweigh the firmware's own work in a measurement. Its pixels are the mock's
static const uint8_t *screen(void)
{
  static uint16_t image[PC_SCREEN_HEIGHT][PC_SCREEN_WIDTH];
  static int made;
  uint32_t row, x;

  for(row=0; !made && row<PC_SCREEN_HEIGHT; row++)
    for(x=0;x<PC_SCREEN_WIDTH;x++)
      image[row][x] = mock_screen_pixel(row, x);

  made = 1;
  return (const uint8_t *)image;
}

//The present HAL reads bytes, an older tree's whole rows
void pc_hal_screen_bytes(uint32_t at, uint8_t *dst, uint32_t n) { memcpy(dst, screen() + at, n); }

void pc_hal_screen_rows(uint32_t row, uint32_t nrows, uint8_t *dst)
{
  memcpy(dst, screen() + row * PC_SCREEN_WIDTH * 2, nrows * PC_SCREEN_WIDTH * 2);
}

//---------------------------------------------------------------- an arm

int mock_hal_arm(uint16_t pre_words, uint16_t total_words, uint32_t auto_timeout, int normal,
                 const pc_decim_cfg *dc, const pc_seq_cfg *sq);

//The record of an armed capture is full only after the time its words take
static uint32_t armed_ms, record_ms;

void mock_hal_acq_poll(int *done, int *triggered);
void mock_hal_force(void);

void pc_hal_acq_poll(int *done, int *triggered)
{
  mock_hal_acq_poll(done, triggered);

  if(pc_hal_ms() - armed_ms < record_ms)
    *done = 0;
}

void pc_hal_force(void)
{
  mock_hal_force();
  record_ms = 0;
}

int pc_hal_arm(uint16_t pre_words, uint16_t total_words, uint32_t auto_timeout, int normal,
               const pc_decim_cfg *dc, const pc_seq_cfg *sq)
{
  int r = mock_hal_arm(pre_words, total_words, auto_timeout, normal, dc, sq);
  uint32_t trigger = mock.trigger_addr;
  uint32_t word_ns = (dc && dc->k) ? dc->n * 5u : (mock.fpga_divider + 1) * 10u;

  ring_holds_kept = 0;                                          //the mock has written over the ring

  if(r)
    return r;

  armed_ms  = pc_hal_ms();
  record_ms = (uint32_t)((uint64_t)total_words * word_ns / 1000000u);

  if(record_ms < 100)                        //a short record is there at the next polls, as the mock has it
    record_ms = 0;

  if(sq && sq->mode == PC_SEQ_SEGMENTS)
  {
    uint32_t size = 1u << sq->m, slots = pc_seq_slots(sq), s;

    for(s=0;s<slots;s++)
    {
      pc_seq_entry e;

      fill_record(s << sq->m, size, pre_words, dc);
      e.timestamp = (uint64_t)s * 200000u;                       //a segment each millisecond
      e.offset    = pre_words;
      e.triggered = 1;
      e.valid     = 1;
      mock.acc[s] = pc_seq_entry_encode(&e);
    }
  }
  else
    fill_record((trigger + MOCK_RING_MAX - pre_words) % MOCK_RING_MAX, MOCK_RING_MAX, pre_words, dc);

  if(sq && sq->mode)
  {
    uint32_t done = sq->mode == PC_SEQ_AVERAGE ? sq->n : pc_seq_slots(sq);

    memset(mock.seq_status, 0, sizeof mock.seq_status);
    mock.seq_status[0] = (uint8_t)(PC_SEQ_ST_DONE | sq->mode | (mock.seq_fmt16 ? PC_SEQ_ST_FMT16 : 0));
    mock.seq_status[1] = (uint8_t)(done >> 16);
    mock.seq_status[2] = (uint8_t)(done >> 8);
    mock.seq_status[3] = (uint8_t)done;
  }

  //Averaging: the sums of n equal records, position by position
  if(sq && sq->mode == PC_SEQ_AVERAGE)
  {
    uint32_t p, i, n = sq->n ? sq->n : 1;

    for(p=0;p<sq->count;p++)
      for(i=0;i<total_words;i++)
      {
        uint32_t at = (trigger + MOCK_RING_MAX - pre_words + i) % MOCK_RING_MAX;
        uint64_t w = 0;
        int ch;

        for(ch=0;ch<2;ch++)
        {
          uint32_t a = mock.ring[2 * ch][at], b = mock.ring[2 * ch + 1][at];

          if(mock.seq_fmt16)
            w |= (uint64_t)((a | (b << 8)) * n) << (32 * ch);
          else
            w |= (uint64_t)((a * n) & 0xFFFF) << (32 * ch) | (uint64_t)((b * n) & 0xFFFF) << (32 * ch + 16);
        }

        mock.acc[p * total_words + i] = w;
      }
  }

  return 0;
}

//---------------------------------------------------------------- what the AdHoc layer needs beyond the old protocol

static void set_defaults(void)
{
  int i;

  for(i=0;i<2;i++)
  {
    mock.ch[i].enable   = 1;
    mock.ch[i].range    = 3;
    mock.ch[i].coupling = 0;
    mock.ch[i].invert   = 0;
    mock.ch[i].probe    = 0;
    mock.ch[i].dcoffset = 0;
  }

  mock.tb.timeperdiv = 20;                                      //200 us/div, the rate of the mock's own table
  pc_hal_timebase_lookup(20, &mock.tb.samplerate, &mock.tb.divider);
  mock.fpga_divider  = mock.tb.divider;
  mock.ui_run        = 1;
  pc_hal_panel_set(60, 25);
}

void pc_hal_settings_reset(void) { set_defaults(); puts("settings reset"); }

static void restart(const char *what)
{
  puts(what);
  fflush(stdout);
  pc_hal_tx_pump();
  os_sleep(50);
  drop_client(what);
  link_events |= PC_LINK_RESET;
}

void pc_hal_reboot(void)     { restart("restart"); }
void pc_hal_enter_fel(void)  { restart("FEL"); }

#ifdef PC_DARK_SCREEN
void pc_hal_screen(int on)   { puts(on ? "screen on" : "screen off"); }
#endif

//---------------------------------------------------------------- the main loop

static pc_session session;

//The FPGA's side of the logger: words arrive at the rate the stream was started with
static void log_feed(uint32_t now)
{
  static uint32_t started, begun_ms;
  uint32_t clocks, room;
  uint64_t due;

  mock.now = now;

  if(mock_log.state != FPGA_LOG_RUNNING)
    return;

  if(started != mock_log.starts)
  {
    started  = mock_log.starts;
    begun_ms = now;
    mock_log.ms0 = now;
  }

  //5 ns clocks a word: two samples a word in the 8-bit layout, one on the 16-bit path
  clocks = mock_log.dc.k ? mock_log.dc.n : 2 * (mock_log.divider + 1);
  due    = (uint64_t)(now - begun_ms) * 200000u / clocks;

  if(mock_log.limit && due > mock_log.limit)
    due = mock_log.limit;

  while(mock_log.next < due)
  {
    uint64_t n = due - mock_log.next;

    pc_logring_wptr(&mock_log.ring, mock_log.next, 0, &room);

    if(!room)                                                    //the link is too slow: these words are lost
    {
      mock_log_feed(0, n, 0);
      break;
    }

    mock_log_feed((uint32_t)(n < room ? n : room), 0, 0);
  }

  if(mock_log.limit && mock_log.next >= mock_log.limit)
    pc_hal_log_stop(FPGA_LOG_ENDED);
}

//The FPGA's side of the live picture's stream: the words the signals make at the stream's rate, laid as the logger
//lays them. The time of word 0 is the computer's clock at the start, so the picture moves as the signal does
static void live_feed(uint32_t now)
{
  static uint32_t started, begun_ms;
  static uint8_t words[4096 * 4];
  int wide = mock_live.dc.k;
  uint32_t clocks, n, i;
  uint64_t due;
  double word, t;
  int ch;

  if(!mock_live.running)
    return;

  if(started != mock_live.starts)
  {
    started  = mock_live.starts;
    begun_ms = now;
  }

  clocks = wide ? mock_live.dc.n : 2 * (mock_live.divider + 1);
  word   = clocks * 5e-9;
  due    = (uint64_t)(now - begun_ms) * 200000u / clocks;

  while(mock_live.running && mock_live.next < due)
  {
    uint8_t *p = words;

    n = due - mock_live.next < 4096 ? (uint32_t)(due - mock_live.next) : 4096;

    for(i=0;i<n;i++)
    {
      t = begun_ms * 1e-3 + (double)(mock_live.next + i) * word;

      for(ch=0;ch<2;ch++)
      {
        if(!(mock_live.ch_mask & (1 << ch)))
          continue;

        if(wide)
          stored16(code_at(ch, t), &mock_live.dc, p, p + 1);
        else
        {
          p[0] = (uint8_t)code_at(ch, t);                        //B samples first
          p[1] = (uint8_t)code_at(ch, t + word / 2);
        }

        p += 2;
      }
    }

    mock_live_feed(words, n, 0);
  }
}

//The screen's side of a capture while it runs, as the firmware's loop drives the hooks
static void screen_pass(void)
{
  pc_hw_trigger t;
  uint32_t pre;

#ifdef PC_DARK_SCREEN
  if(remote_screen_off() && !remote_wants_captures())     //a dark screen takes captures for a client that asked
    return;
#endif

  if(!mock.ui_run || mock_live.running || !pc_ui_arm_allowed(&session) || session.acq_state == PC_ACQ_ARMED ||
     session.acq_state == PC_ACQ_TRIGGERED || session.acq_state == PC_ACQ_LOGGING)
    return;

  //The screen arms with the filter as it is set now
  pc_decim_config(mock.decim_setting & 3, mock.decim_setting & (PC_DECIM_SET_FIR | PC_DECIM_SET_PEAK), mock.fpga_divider, 2,
                  pc_decim_has(), &mock.decim_cur);
  mock.decim_written = 1;
  pc_hal_trigger_read(&t);
  pre = mock.decim_cur.k ? t.pretrigger : t.pretrigger / 2;      //one sample a word with a filter, two without
  pc_ui_capture_start(&session);
  fill_record((mock.trigger_addr + MOCK_RING_MAX - pre) % MOCK_RING_MAX, MOCK_RING_MAX, pre, &mock.decim_cur);
  pc_ui_capture_addr(&session, mock.trigger_addr);
  session.ui_trig = 1;
  pc_ui_capture_done(&session);
}

int main(int argc, char **argv)
{
  int port = argc > 1 ? atoi(argv[1]) : 5540;
  uint32_t period = argc > 2 ? (uint32_t)atoi(argv[2]) : SCREEN_MS;
  struct sockaddr_in a;
  uint32_t screen_ms = 0, count_ms = 0;
  uint64_t seen;
  int one = 1;

  setvbuf(stdout, 0, _IONBF, 0);
  i2c_bus = getenv("VIRT_I2C") != 0;
  os_init();
  listener = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
  setsockopt(listener, SOL_SOCKET, BIND_OPTION, (const char *)&one, sizeof one);
  memset(&a, 0, sizeof a);
  a.sin_family      = AF_INET;
  a.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
  a.sin_port        = htons((u_short)port);

  if(bind(listener, (struct sockaddr *)&a, sizeof a) || listen(listener, 1))
  {
    printf("port %d is taken\n", port);
    return 1;
  }

  nonblocking(listener);
  t0 = os_ms();
  mock_reset(0x153F);
  mock.sd_sectors = MOCK_SD_MAX_SECTORS;
  set_defaults();
  mock_live.allowed = 1;
  (void)pc_hal_ms();
  pc_session_init(&session);
  printf("virtual FNIRSI 1013D on 127.0.0.1:%d\n", port);

  for(;;)
  {
    uint32_t now = pc_hal_ms();

    seen = moved;
    port_accept();
    port_poll();
    log_feed(now);
    live_feed(now);
    pc_poll(&session, PC_CTX_MAIN);

    if(now - screen_ms >= period)
    {
      screen_ms = now;
      screen_pass();
    }

    if(now - count_ms >= SCREEN_MS)
    {
      count_ms = now;
      mock.cnt.seq++;
      mock.cnt.held = mock.cnt.current = mock.cnt.has_period = 1;
      mock.cnt.res_gate = mock.cnt.gate;
      //as the FPGA counts: e whole periods of the gate and, in t, the time of all of them, 5 ns a tick
      static const double gate_s[4] = { 0.1, 0.01, 0.1, 1.0 };
      double hz = generator_hz();
      mock.cnt.e = (uint32_t)(gate_s[mock.cnt.gate & 3] * hz);
      if(!mock.cnt.e) mock.cnt.e = 1;
      mock.cnt.t = (uint32_t)(mock.cnt.e * 200e6 / hz + 0.5);
      mock.cnt.w = mock.cnt.t / 2;
      mock.cnt.min = 68;
      mock.cnt.max = 188;
    }

    if(period || moved == seen)
      os_sleep(1);
  }
}
