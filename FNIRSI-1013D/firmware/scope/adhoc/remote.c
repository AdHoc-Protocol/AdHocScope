//----------------------------------------------------------------------------------------------------------------------------------
// remote.c - the scope's side of the AdHoc protocol ( common/protocol/AdHocScope.cs, link FNIRSI1013DLink ).
//
// The port carries a plain stream. A session starts when the host raises DTR: LEAD_MS later the scope sends one byte, the
// id of the link, and from then on packs follow back to back, both ways, with nothing around them. The host cannot
// resynchronize, so input the parser rejects, or bytes lost on the way, end the session: nothing more is sent and what
// comes is dropped until the host starts another ( DTR ).
//
// Three rules keep the screen and the client out of each other's way:
//
//   - The bytes of the link are taken in every poll, the timer interrupt included, but a command is only QUEUED there.
//     It is executed in the main loop, where the FPGA and the screen may be touched. A menu open on the screen sees that
//     a command which changes something waits, and closes ( yield_req, as the upstream firmware did for its requests ).
//
//   - Everything that goes to the client is named by a bit or a slot and BUILT when the transmit queue has room for it,
//     so a slow link never piles up copies: a settings group is sent once, as it is at that moment.
//
//   - Samples are sent as the ADC produced them, with the calibration beside them: the client computes.
//
// All hardware access goes through pc_hal.h, so the same file runs on a computer against a model of the instrument
// ( firmware/virtual ).
//----------------------------------------------------------------------------------------------------------------------------------

#include <string.h>

#include "remote.h"
#include "../pc_cmds.h"
#include "../pc_hal.h"
#include "../pc_decim.h"
#include "../pc_seq.h"
#include "../pc_report.h"
#include "../pc_protocol.h"
#include "../pc_logring.h"
#include "../adc_cal.h"
#include "../enc_heal.h"
#include "../pc_ident.h"
#include "../gen_pat.h"
#include "../fpga_log.h"
#include "heap.h"
#include "logic.h"
#include "live.h"

#include "gen/FNIRSI1013D.h"
#include "adhoc/connection/receiver/receiver.h"
#include "adhoc/connection/transmitter/transmitter.h"

typedef gen·FNIRSI1013DLink·Connection Connection;
typedef gen·FNIRSI1013DLink·Actor0     Actor;
#define ON(pack)    gen·FNIRSI1013DLink·Actor0·Start·on_receive_d·##pack##·add
#define SENT(pack)  gen·FNIRSI1013DLink·Actor0·Start·on_serialize_d·##pack##·add
#define SEND(pack)  gen·FNIRSI1013DLink·Actor0·Start·send_##pack

#define COMMANDS        128             //queued commands; a power of two
#define READ_CHUNK      64              //the room the queue must have before bytes are taken: no more commands than bytes
#define FRAME_BYTES     16384           //FNIRSI1013D.MAX_BYTES
#define STREAM_BYTES    32768           //FNIRSI1013D.STREAM_CHUNK
#define FILES_MAX       1024            //FNIRSI1013D.MAX_FILES
#define SEGMENTS_MAX    256             //FNIRSI1013D.MAX_SEGMENTS
#define SCREEN_BYTES    ( (uint32_t)PC_SCREEN_HEIGHT * PC_SCREEN_WIDTH * 2 )
#define PULSE_MS_MIN    100
#define LEAD_MS         50              //from DTR to the id of the link: the host empties its buffers meanwhile

//---------------------------------------------------------------- what waits to be sent

enum
{
  W_INFO       = 1 << 0,
  W_CH1        = 1 << 1,
  W_CH2        = 1 << 2,
  W_HORIZONTAL = 1 << 3,
  W_TRIGGER    = 1 << 4,
  W_SEQUENCE   = 1 << 5,
  W_GENERATOR  = 1 << 6,
  W_COUNTERSET = 1 << 7,
  W_PANEL      = 1 << 8,
  W_SUB        = 1 << 9,
  W_HEALTH     = 1 << 10,
  W_COUNTER    = 1 << 11,
  W_SEGMENTS   = 1 << 12,
  W_STREAM     = 1 << 13,     //the StreamInfo of a running stream again, for a client that asks for the state
  W_SETTINGS   = W_CH1 | W_CH2 | W_HORIZONTAL | W_TRIGGER | W_SEQUENCE | W_GENERATOR | W_COUNTERSET | W_PANEL
};

//The one reply a command owes. The next command waits until it has left
enum { R_NONE, R_DONE, R_PROBLEM, R_FILES, R_FILE, R_SCREEN, R_REPORT, R_STREAM_INFO };

//---------------------------------------------------------------- the queue of commands

enum
{
  C_GET_STATE, C_AUTOSET, C_ARM, C_FORCE, C_STOP, C_READ_SEGMENT, C_STREAM, C_SAVE, C_LIST, C_READ_FILE, C_DELETE,
  C_SCREEN, C_CLOCK, C_SETTINGS_SAVE, C_SETTINGS_RESET, C_REPORT, C_FIRMWARE, C_RESTART, C_FEL,
  C_CHANNEL, C_HORIZONTAL, C_TRIGGER, C_SEQUENCE, C_GENERATOR, C_COUNTERSET, C_PANEL, C_SUBSCRIPTION
};

typedef struct
{
  uint8_t kind;
  union
  {
    gen·__·FNIRSI1013D_Channel              channel;
    gen·__·FNIRSI1013D_Horizontal           horizontal;
    gen·__·FNIRSI1013D_Trigger              trigger;          //no owned memory: copied whole
    gen·__·FNIRSI1013D_Sequence             sequence;
    gen·__·FNIRSI1013D_Generator            generator;
    gen·__·FNIRSI1013D_CounterSetup         counter;
    gen·__·FNIRSI1013D_Panel                panel;
    gen·__·FNIRSI1013D_Subscription         subscription;
    gen·__·FNIRSI1013D_StreamStart  stream;
    gen·__·FNIRSI1013D_SetClock     clock;
    gen·__·FNIRSI1013D_ReadFile     read;
    gen·__·FNIRSI1013D_DeleteFile   remove;
    uint16_t                    number;           //folder, segment
    uint32_t                    crc;
  } u;
} command;

//---------------------------------------------------------------- the state of the link

typedef struct { gen·__·FNIRSI1013D_Frame pack; uint8_t ch1[FRAME_BYTES], ch2[FRAME_BYTES]; uint8_t busy; } frame_buf;
typedef struct { gen·__·FNIRSI1013D_StreamData pack; uint32_t taken; uint8_t busy, held; } stream_buf;   //its samples stay in the log ring, `taken` bytes of it; held: not yet queued

static pc_session       *ss;
static Connection       *conn;
static adhoc·BytesDst    sink;
static adhoc·BytesSrc    source;
static gen·FNIRSI1013DLink·Receiver          rx_host;
static adhoc·connection·receiver·Receiver    rx_stream;
static adhoc·connection·transmitter·Transmitter tx_stream;
static uint32_t          lead_ms;                 //when DTR was seen: the id of the link follows LEAD_MS later
static enum
{
  S_IDLE,                   //no client: one is awaited ( DTR )
  S_LEAD,                   //DTR seen, the id of the link is still owed
  S_RUN,
  S_ENDED                   //the stream broke: silent until the host starts another session
} session;

static command           queue[COMMANDS];
static uint32_t          q_in, q_out;

static uint32_t          want;                    //W_*
static uint8_t           reply;                   //R_*
static uint32_t          reply_value;             //Done, Problem: the value pack
static uint8_t           reply_built;             //the pack of the reply is ready, only the queue was full

static uint8_t           sub_frames, sub_settings, sub_health, sub_counter;
static uint8_t           host_armed;              //the client waits for the capture it armed
static uint8_t           host_frame;              //its Frame is to be sent
static uint16_t          host_segment;            //segment or averaging position of it
static uint8_t           screen_frame;            //a capture of the screen is to be sent
static uint8_t           aborted;                 //tell the client its capture is given up
static uint8_t           restart_wanted;          //R_DONE with a restart or FEL behind it
static uint32_t          dropped_frames;
static uint8_t           counter_sent_seq, counter_sent;
static uint32_t          pulse_ms, sent_ms, watch_ms, health_ms, counter_ms;
static uint8_t           screen_off, screen_kept;  //the screen is the client's; a touch kept it for the user
static uint8_t           input_mode[2];            //gen·__·FNIRSI1013D_InputMode: what the consoles make of an input, kept for them

static uint8_t           stream_on;               //StreamStart is running or its end is owed
static uint8_t           stream_info, stream_end;
static uint8_t           stream_bpw;              //bytes of one word of the stream
static uint8_t           stream_bits;             //every channel of it is a logic line: a bit a sample
static uint8_t           stream_lane[4];          //the channel of each byte of a word
static logic_line        stream_lines[2];
static uint64_t          stream_sent;
static uint8_t           chunk_next;              //the two chunks in turn: they leave in the order of the stream

//Packs sent by pointer: the queue reads them in place until on_serialized
static gen·__·FNIRSI1013D_Info      info_pack, info_last;
static gen·__·FNIRSI1013D_Health    health_pack, health_last;
static gen·__·FNIRSI1013D_Trigger         trigger_pack, trigger_last;
static gen·__·FNIRSI1013D_Sequence        sequence_pack, sequence_last;
static gen·__·FNIRSI1013D_Counter         counter_pack;
static gen·__·FNIRSI1013D_Segments  segments_pack;
static gen·__·FNIRSI1013D_Files     files_pack;
static gen·__·FNIRSI1013D_FileData  file_pack;
static gen·__·FNIRSI1013D_Screen    screen_pack;
static gen·__·FNIRSI1013D_Report    report_pack;
static gen·__·FNIRSI1013D_StreamInfo      stream_info_pack;
static gen·__·FNIRSI1013D_StreamEnd       stream_end_pack;
static uint8_t info_busy, health_busy, trigger_busy, sequence_busy, counter_busy, segments_busy, stream_info_busy,
               stream_end_busy, files_busy, file_busy, screen_busy, report_busy;

static uint32_t          ch_last[2], horizontal_last, counterset_last, panel_last;
static uint64_t          generator_last;

static frame_buf         frames[2];
static stream_buf        chunks[2];
static uint64_t          segment_list[SEGMENTS_MAX];
static uint64_t          file_list[FILES_MAX];
static uint32_t          file_left;
static uint8_t           report_ws[PC_REPORT_WORKSPACE] __attribute__((aligned(4)));
static uint32_t          report_len, report_pos;
static uint32_t          screen_pos;
static uint8_t           screen_half;             //the second byte of a pixel a piece of the picture ended in

static uint8_t          *image;                   //the firmware image as it arrives
static uint32_t          image_cap, image_len;
static uint64_t          image_wanted;

//----------------------------------------------------------------------------------------------------------------------------------
// The connection sees the port as its External. It is static: nothing to count, and nothing to wake - the poll asks

static void ext_retain(void *ctx)                                { (void)ctx; }
static void ext_release(void *ctx)                               { (void)ctx; }
static adhoc·Connection·External·Weak ext_downgrade(void *ctx);
static adhoc·Connection·External ext_upgrade(void *ctx);
static bool ext_is_open(void *ctx)                               { (void)ctx; return true; }
static void ext_wake(void *ctx)                                  { (void)ctx; }
static int32_t ext_timeout(void *ctx)                            { (void)ctx; return 0; }
static void ext_set_timeout(void *ctx, int32_t ms)               { (void)ctx; (void)ms; }
static void ext_abort(void *ctx)                                 { (void)ctx; }
static void ext_pulse(void *ctx, int64_t ms)                     { (void)ctx; pulse_ms = (uint32_t)ms; }

static const adhoc·Connection·External·Vtbl ext_vtbl =
{
  .retain = ext_retain, .release = ext_release, .downgrade = ext_downgrade, .upgrade = ext_upgrade,
  .weak_release = ext_release, .is_open = ext_is_open, .wake_transmit = ext_wake,
  .receive_timeout = ext_timeout, .set_receive_timeout = ext_set_timeout,
  .transmit_timeout = ext_timeout, .set_transmit_timeout = ext_set_timeout,
  .abort = ext_abort, .pulse = ext_pulse,
};

static adhoc·Connection·External·Weak ext_downgrade(void *ctx) { return (adhoc·Connection·External·Weak){ &ext_vtbl, ctx }; }
static adhoc·Connection·External ext_upgrade(void *ctx)        { return (adhoc·Connection·External){ &ext_vtbl, ctx }; }

static void open_session(void)
{
  conn = gen·FNIRSI1013DLink·Connection·new(4U);                               //[SendQueue(16)]

  adhoc·Connection·External before = gen·FNIRSI1013DLink·Connection·set_ext_connection(conn, (adhoc·Connection·External){ &ext_vtbl, 0 });
  adhoc·Connection·External·release(&before);

  adhoc·connection·receiver·Receiver·init(&rx_stream,
    gen·FNIRSI1013DLink·Receiver·init_host(&rx_host, conn), gen·FNIRSI1013DLink·Receiver·ID_BYTES, 0);
  adhoc·connection·transmitter·Transmitter·init(&tx_stream, gen·FNIRSI1013DLink·Connection·as_txhost(conn));

  sink    = gen·FNIRSI1013DLink·Connection·chain_sink(adhoc·connection·receiver·Receiver·as_bytes_dst(&rx_stream));
  source  = gen·FNIRSI1013DLink·Connection·chain_source(adhoc·connection·transmitter·Transmitter·as_bytes_src(&tx_stream));
  sent_ms = pc_hal_ms();
  session = S_IDLE;

  gen·FNIRSI1013DLink·Connection·on_open(conn);
}

static void live_stop(void);

static void stream_stop(uint8_t state)
{
  if(ss->acq_state == PC_ACQ_LOGGING)
  {
    pc_hal_log_stop(state);
    ss->acq_state = PC_ACQ_IDLE;
  }
}

//Everything that belongs to one client goes with it. A capture armed for it stays armed: the screen shows it
static void close_session(void)
{
  Connection *c = conn;
  int i;

  stream_stop(FPGA_LOG_STOPPED);
  live_stop();

  conn = 0;
  gen·FNIRSI1013DLink·Connection·on_close(c);
  adhoc·BytesDst·drop(&sink);                                        //rx_host goes with it, and its hold on c
  adhoc·BytesSrc·drop(&source);
  adhoc·Connection·External before = gen·FNIRSI1013DLink·Connection·set_ext_connection(c, adhoc·Connection·External·none());
  adhoc·Connection·External·release(&before);
  gen·FNIRSI1013DLink·Connection·release(c);

  pc_hal_file_close();

  q_in = q_out = 0;
  want = 0;
  reply = R_NONE;
  reply_built = 0;
  sub_frames = sub_settings = sub_health = sub_counter = 0;
  host_armed = host_frame = screen_frame = aborted = restart_wanted = 0;
  stream_on = stream_info = stream_end = 0;
  info_busy = health_busy = trigger_busy = sequence_busy = counter_busy = segments_busy = 0;
  stream_info_busy = stream_end_busy = files_busy = file_busy = screen_busy = report_busy = 0;

  for(i=0;i<2;i++)
    frames[i].busy = chunks[i].busy = chunks[i].held = 0;

  chunk_next = 0;
}

//A session that cannot go on: nothing more is sent and what comes is dropped, until the host starts another
static void end_session(void)
{
  close_session();
  open_session();
  session = S_ENDED;
}

//----------------------------------------------------------------------------------------------------------------------------------
// Receiving: a handler only queues the command

static command *put(uint8_t kind)
{
  command *c = &queue[q_in & (COMMANDS - 1)];

  if(q_in - q_out == COMMANDS)      //cannot happen: bytes are only taken while the queue has room for what they can hold
    return 0;

  q_in++;
  c->kind = kind;
  ss->frame_seen    = 1;
  ss->last_frame_ms = pc_hal_ms();
  return c;
}

#define BARE(pack, kind) \
  static void on_##pack(gen·__·##pack *p, Connection *c, Actor *a) { (void)p; (void)c; (void)a; put(kind); }

BARE(GetState,      C_GET_STATE)
BARE(AutoSet,       C_AUTOSET)
BARE(FNIRSI1013D_Arm,           C_ARM)
BARE(Force,         C_FORCE)
BARE(Stop,          C_STOP)
BARE(ReadScreen,    C_SCREEN)
BARE(SaveSettings,  C_SETTINGS_SAVE)
BARE(ResetSettings, C_SETTINGS_RESET)
BARE(FNIRSI1013D_GetReport,     C_REPORT)
BARE(Restart,       C_RESTART)
BARE(FNIRSI1013D_EnterFel,      C_FEL)

#define SAVE(pack, folder) \
  static void on_##pack(gen·__·##pack *p, Connection *c, Actor *a) \
  { (void)p; (void)c; (void)a; command *q = put(C_SAVE); if(q) q->u.number = folder; }

SAVE(FNIRSI1013D_SavePicture,  0)
SAVE(FNIRSI1013D_SaveWaveform, 1)

#define VALUE(pack, kind, field) \
  static void on_##pack(gen·__·##pack v, Connection *c, Actor *a) \
  { (void)c; (void)a; command *q = put(kind); if(q) q->u.field = v; }

VALUE(FNIRSI1013D_Channel,             C_CHANNEL,      channel)
VALUE(FNIRSI1013D_Horizontal,          C_HORIZONTAL,   horizontal)
VALUE(FNIRSI1013D_CounterSetup,        C_COUNTERSET,   counter)
VALUE(FNIRSI1013D_Panel,               C_PANEL,        panel)
VALUE(FNIRSI1013D_Subscription,        C_SUBSCRIPTION, subscription)
VALUE(FNIRSI1013D_StreamStart, C_STREAM,       stream)
VALUE(FNIRSI1013D_SetClock,    C_CLOCK,        clock)
VALUE(FNIRSI1013D_ReadFile,    C_READ_FILE,    read)
VALUE(FNIRSI1013D_DeleteFile,  C_DELETE,       remove)

static void on_FNIRSI1013D_ReadSegment(gen·__·FNIRSI1013D_ReadSegment v, Connection *c, Actor *a)
{
  (void)c; (void)a;
  command *q = put(C_READ_SEGMENT);

  if(q)
    q->u.number = gen·__·FNIRSI1013D_ReadSegment·segment(&v);
}

static void on_FNIRSI1013D_ListFiles(gen·__·FNIRSI1013D_ListFiles v, Connection *c, Actor *a)
{
  (void)c; (void)a;
  command *q = put(C_LIST);

  if(q)
    q->u.number = (uint16_t)gen·__·FNIRSI1013D_ListFiles·folder(&v);
}

static void on_FNIRSI1013D_Trigger(gen·__·FNIRSI1013D_Trigger *p, Connection *c, Actor *a)
{
  (void)c; (void)a;
  command *q = put(C_TRIGGER);

  if(q)
    q->u.trigger = *p;
}

static void on_FNIRSI1013D_Sequence(gen·__·FNIRSI1013D_Sequence *p, Connection *c, Actor *a)
{
  (void)c; (void)a;
  command *q = put(C_SEQUENCE);

  if(q)
    q->u.sequence = *p;
}

static void on_FNIRSI1013D_Generator(gen·__·FNIRSI1013D_Generator v, const gen·FNIRSI1013DLink·ActualFrequency *h, Connection *c, Actor *a)
{
  (void)h; (void)c; (void)a;
  command *q = put(C_GENERATOR);

  if(q)
    q->u.generator = v;
}

static void on_UpdateFirmware(gen·__·FNIRSI1013D_UpdateFirmware *p, const gen·FNIRSI1013DLink·ImageCrc *h, Connection *c, Actor *a)
{
  (void)p; (void)c; (void)a;
  command *q = put(C_FIRMWARE);

  if(q)
    q->u.crc = h ? gen·FNIRSI1013DLink·ImageCrc·crc32(*h) : 0;     //no check sum: no image passes it
}

//The image of UpdateFirmware goes straight to memory, called by the generated receiver. What did not fit is counted:
//the image is refused then
static const char *image_write(void *ctx, const uint8_t *bytes, size_t len)
{
  (void)ctx;

  image_wanted += len;

  if(len <= image_cap - image_len)
  {
    memcpy(image + image_len, bytes, len);
    image_len += (uint32_t)len;
  }

  return 0;
}

//----------------------------------------------------------------------------------------------------------------------------------
// Sending: the byte fields of Screen, Report and FileData are read as they leave

static ptrdiff_t screen_read(void *ctx, uint8_t *dst, size_t len)
{
  (void)ctx;

  if(len > SCREEN_BYTES - screen_pos)
    len = SCREEN_BYTES - screen_pos;

  size_t n = 0;

  if(len && (screen_pos & 1))
  {
    dst[n++] = screen_half;
    screen_pos++;
  }

  uint32_t whole = (uint32_t)(len - n) & ~1u;               //from the display buffer into the bytes that leave

  pc_hal_screen_bytes(screen_pos, dst + n, whole);
  screen_pos += whole;
  n          += whole;

  if(n < len)                                               //half a pixel fits: both bytes are read now, as one colour
  {
    uint8_t pixel[2];

    pc_hal_screen_bytes(screen_pos, pixel, 2);
    dst[n++]    = pixel[0];
    screen_half = pixel[1];
    screen_pos++;
  }

  return (ptrdiff_t)n;
}

static ptrdiff_t report_read(void *ctx, uint8_t *dst, size_t len)
{
  (void)ctx;

  if(len > report_len - report_pos)
    len = report_len - report_pos;

  memcpy(dst, report_ws + report_pos, len);
  report_pos += (uint32_t)len;
  return (ptrdiff_t)len;
}

//The length was promised before the bytes: a read error is made up with zeros, not broken off
static ptrdiff_t file_read(void *ctx, uint8_t *dst, size_t len)
{
  (void)ctx;

  if(len > file_left)
    len = file_left;

  int n = pc_hal_file_read(dst, (uint32_t)len);

  if(n <= 0)
  {
    memset(dst, 0, len);
    n = (int)len;
  }

  file_left -= (uint32_t)n;
  return n;
}

static void no_drop(void *ctx)   { (void)ctx; }
static void file_drop(void *ctx) { (void)ctx; pc_hal_file_close(); }

//The generated code takes and gives the stream fields by the file functions of its library, at a path of its own for
//each pack: /user/data/FNIRSI1013D_ and the pack's name. The chip has no file system and the build leaves those
//functions out: these are they, told apart by the first letter of the name
#define PATH_PACK(path) ( (path)[sizeof("/user/data/FNIRSI1013D_") - 1] )

adhoc·connection·transmitter·chunked·TxRead adhoc·connection·transmitter·chunked·TxRead·file(const char *path, uint64_t *len)
{
  static const adhoc·connection·transmitter·chunked·TxRead·Vtbl screen = { screen_read, no_drop };
  static const adhoc·connection·transmitter·chunked·TxRead·Vtbl report = { report_read, no_drop };
  static const adhoc·connection·transmitter·chunked·TxRead·Vtbl file   = { file_read, file_drop };
  adhoc·connection·transmitter·chunked·TxRead out = { &file, 0 };         //FileData: the file open on the card

  if(PATH_PACK(path) == 'S')
  {
    screen_pos = 0;
    out.vtbl   = &screen;
    *len       = SCREEN_BYTES;
  }
  else if(PATH_PACK(path) == 'R')
  {
    report_pos = 0;
    out.vtbl   = &report;
    *len       = report_len;
  }
  else
    *len = file_left;

  return out;
}

//Only UpdateFirmware is received as a stream
adhoc·connection·receiver·chunked·Sink adhoc·connection·receiver·chunked·Sink·file(const char *path)
{
  static const adhoc·connection·receiver·chunked·Sink·Vtbl vtbl = { image_write, 0, 0 };

  (void)path;
  image_wanted = 0;
  image_len    = 0;
  return (adhoc·connection·receiver·chunked·Sink){ &vtbl, 0 };
}

//A pack with a stream field is sent only with its stream ready
bool adhoc·os·file·exists(const char *path) { (void)path; return true; }

//---------------------------------------------------------------- a pack sent by pointer is free again

#define FREED(pack, flag) \
  static void sent_##pack(const gen·__·##pack *p, Connection *c, Actor *a) { (void)p; (void)c; (void)a; flag = 0; }

FREED(FNIRSI1013D_Info,     info_busy)
FREED(FNIRSI1013D_Health,   health_busy)
FREED(FNIRSI1013D_Trigger,        trigger_busy)
FREED(FNIRSI1013D_Sequence,       sequence_busy)
FREED(FNIRSI1013D_Counter,        counter_busy)
FREED(FNIRSI1013D_Segments, segments_busy)
FREED(FNIRSI1013D_Files,    files_busy)
FREED(FNIRSI1013D_FileData, file_busy)
FREED(FNIRSI1013D_Screen,   screen_busy)
FREED(FNIRSI1013D_Report,   report_busy)
FREED(FNIRSI1013D_StreamInfo,     stream_info_busy)
FREED(FNIRSI1013D_StreamEnd,      stream_end_busy)

static void sent_FNIRSI1013D_Frame(const gen·__·FNIRSI1013D_Frame *p, const gen·FNIRSI1013DLink·CaptureNumber *h, Connection *c, Actor *a)
{
  (void)h; (void)c; (void)a;

  if(p == &frames[0].pack) frames[0].busy = 0;
  if(p == &frames[1].pack) frames[1].busy = 0;
}

static void sent_FNIRSI1013D_StreamData(const gen·__·FNIRSI1013D_StreamData *p, Connection *c, Actor *a)
{
  (void)c; (void)a;

  if(p == &chunks[0].pack) { pc_hal_log_give(chunks[0].taken); chunks[0].busy = 0; }
  if(p == &chunks[1].pack) { pc_hal_log_give(chunks[1].taken); chunks[1].busy = 0; }
}

static void wire_handlers(void)
{
  ON(GetState)(on_GetState);
  ON(AutoSet)(on_AutoSet);
  ON(FNIRSI1013D_Arm)(on_FNIRSI1013D_Arm);
  ON(Force)(on_Force);
  ON(Stop)(on_Stop);
  ON(FNIRSI1013D_ReadSegment)(on_FNIRSI1013D_ReadSegment);
  ON(FNIRSI1013D_StreamStart)(on_FNIRSI1013D_StreamStart);
  ON(FNIRSI1013D_SavePicture)(on_FNIRSI1013D_SavePicture);
  ON(FNIRSI1013D_SaveWaveform)(on_FNIRSI1013D_SaveWaveform);
  ON(FNIRSI1013D_ListFiles)(on_FNIRSI1013D_ListFiles);
  ON(FNIRSI1013D_ReadFile)(on_FNIRSI1013D_ReadFile);
  ON(FNIRSI1013D_DeleteFile)(on_FNIRSI1013D_DeleteFile);
  ON(ReadScreen)(on_ReadScreen);
  ON(FNIRSI1013D_SetClock)(on_FNIRSI1013D_SetClock);
  ON(SaveSettings)(on_SaveSettings);
  ON(ResetSettings)(on_ResetSettings);
  ON(FNIRSI1013D_GetReport)(on_FNIRSI1013D_GetReport);
  ON(FNIRSI1013D_UpdateFirmware)(on_UpdateFirmware);
  ON(Restart)(on_Restart);
  ON(FNIRSI1013D_EnterFel)(on_FNIRSI1013D_EnterFel);
  ON(FNIRSI1013D_Channel)(on_FNIRSI1013D_Channel);
  ON(FNIRSI1013D_Horizontal)(on_FNIRSI1013D_Horizontal);
  ON(FNIRSI1013D_Trigger)(on_FNIRSI1013D_Trigger);
  ON(FNIRSI1013D_Sequence)(on_FNIRSI1013D_Sequence);
  ON(FNIRSI1013D_Generator)(on_FNIRSI1013D_Generator);
  ON(FNIRSI1013D_CounterSetup)(on_FNIRSI1013D_CounterSetup);
  ON(FNIRSI1013D_Panel)(on_FNIRSI1013D_Panel);
  ON(FNIRSI1013D_Subscription)(on_FNIRSI1013D_Subscription);

  SENT(FNIRSI1013D_Info)(sent_FNIRSI1013D_Info);
  SENT(FNIRSI1013D_Health)(sent_FNIRSI1013D_Health);
  SENT(FNIRSI1013D_Trigger)(sent_FNIRSI1013D_Trigger);
  SENT(FNIRSI1013D_Sequence)(sent_FNIRSI1013D_Sequence);
  SENT(FNIRSI1013D_Counter)(sent_FNIRSI1013D_Counter);
  SENT(FNIRSI1013D_Segments)(sent_FNIRSI1013D_Segments);
  SENT(FNIRSI1013D_Files)(sent_FNIRSI1013D_Files);
  SENT(FNIRSI1013D_FileData)(sent_FNIRSI1013D_FileData);
  SENT(FNIRSI1013D_Screen)(sent_FNIRSI1013D_Screen);
  SENT(FNIRSI1013D_Report)(sent_FNIRSI1013D_Report);
  SENT(FNIRSI1013D_StreamInfo)(sent_FNIRSI1013D_StreamInfo);
  SENT(FNIRSI1013D_StreamEnd)(sent_FNIRSI1013D_StreamEnd);
  SENT(FNIRSI1013D_Frame)(sent_FNIRSI1013D_Frame);
  SENT(FNIRSI1013D_StreamData)(sent_FNIRSI1013D_StreamData);
}

//----------------------------------------------------------------------------------------------------------------------------------
// Replies

static void done(gen·__·FNIRSI1013D_Done_Action action, uint16_t file)
{
  gen·__·FNIRSI1013D_Done d = gen·__·FNIRSI1013D_Done·new(0);

  gen·__·FNIRSI1013D_Done·set_action(&d, action);
  gen·__·FNIRSI1013D_Done·set_file(&d, file);
  reply_value = gen·__·FNIRSI1013D_Done·to_u64(d);
  reply = R_DONE;
}

static void problem(gen·__·FNIRSI1013D_Problem_Code code)
{
  reply_value = (uint32_t)code;
  reply = R_PROBLEM;
}

#define DONE(action, file)  done(gen·__·FNIRSI1013D_Done_Action·##action, (uint16_t)(file))
#define PROBLEM(code)       problem(gen·__·FNIRSI1013D_Problem_Code·##code)

//----------------------------------------------------------------------------------------------------------------------------------
// The settings groups, as the instrument has them now

static void build_info(gen·__·FNIRSI1013D_Info *p)
{
  const char *v = PC_FW_VERSION;
  uint32_t n[3] = { 0, 0, 0 };
  int i = 0;

  for(; *v && i < 3; v++)
    if(*v >= '0' && *v <= '9')
      n[i] = n[i] * 10 + (uint32_t)(*v - '0');
    else if(*v == '.')
      i++;
    else
      break;

  gen·__·FNIRSI1013D_Info·init(p);
  p->major        = (uint8_t)n[0];
  p->minor        = (uint8_t)n[1];
  p->patch        = (uint8_t)n[2];
  p->fpga         = ss->var.version;
  p->fpga_needed  = PC_FW_FPGA_VERSION;
  p->card_sectors = pc_hal_sd_sectors();
  gen·__·FNIRSI1013D_Info·set_calibrated(p, pc_hal_calibrated() != 0);
}

//The offset of 0 V above the middle of the ADC range, in codes, from the DC shift the firmware drives
static int32_t offset_codes(const pc_hw_channel *c)
{
  int32_t n = -(int32_t)c->dcoffset * 100, d = c->dc_shift_value;
  int32_t v = d ? (n + (n < 0 ? -d : d) / 2) / d : 0;     //to the nearest: an offset that was set reads back as set

  return v > 200 ? 200 : v < -200 ? -200 : v;
}

static gen·__·FNIRSI1013D_Channel build_channel(int ch)
{
  gen·__·FNIRSI1013D_Channel v = gen·__·FNIRSI1013D_Channel·from_u64(gen·__·FNIRSI1013D_Channel·DEFAULT);
  pc_hw_channel c;

  pc_hal_channel_read(ch, &c);
  gen·__·FNIRSI1013D_Channel·set_channel(&v, (gen·__·FNIRSI1013D_ChannelName)ch);
  gen·__·FNIRSI1013D_Channel·set_on(&v, c.enable != 0);
  gen·__·FNIRSI1013D_Channel·set_volts_div(&v, (gen·__·FNIRSI1013D_VoltsDiv)(c.range < 7 ? c.range : 6));
  gen·__·FNIRSI1013D_Channel·set_coupling(&v, (gen·__·CouplingDcAc)(c.coupling != 0));
  gen·__·FNIRSI1013D_Channel·set_invert(&v, c.invert != 0);
  gen·__·FNIRSI1013D_Channel·set_probe(&v, (gen·__·FNIRSI1013D_Probe)(c.probe < 7 ? c.probe : 6));
  gen·__·FNIRSI1013D_Channel·set_offset(&v, (int16_t)offset_codes(&c));
  gen·__·FNIRSI1013D_Channel·set_mode(&v, (gen·__·FNIRSI1013D_InputMode)input_mode[ch]);
  return v;
}

static uint8_t filter_of_setting(uint8_t set) { return (set & PC_DECIM_SET_PEAK) ? 4 : (uint8_t)(set & 3); }

static gen·__·FNIRSI1013D_Horizontal build_horizontal(void)
{
  gen·__·FNIRSI1013D_Horizontal v = gen·__·FNIRSI1013D_Horizontal·from_u64(gen·__·FNIRSI1013D_Horizontal·DEFAULT);
  pc_hw_timebase t;
  uint8_t set = pc_hal_decim_setting();

  pc_hal_timebase_read(&t);

  if(!ss->tb_raw && t.timeperdiv < 35)
    gen·__·FNIRSI1013D_Horizontal·set_time_div(&v, (gen·__·FNIRSI1013D_TimeDiv)t.timeperdiv);

  gen·__·FNIRSI1013D_Horizontal·set_divider(&v, pc_hal_divider_now() & PC_DIVIDER_MAX);
  gen·__·FNIRSI1013D_Horizontal·set_filter(&v, (gen·__·FNIRSI1013D_Filter)filter_of_setting(set));
  gen·__·FNIRSI1013D_Horizontal·set_fir(&v, (set & PC_DECIM_SET_FIR) != 0);
  return v;
}

static void build_trigger(gen·__·FNIRSI1013D_Trigger *p)
{
  pc_hw_trigger t;
  pc_hw_trig_ext x;
  pc_hw_ui u;

  pc_hal_trigger_read(&t);
  pc_hal_trig_ext_read(&x);
  pc_hal_ui_read(&u);

  gen·__·FNIRSI1013D_Trigger·init(p);
  gen·__·FNIRSI1013D_Trigger·set_source(p, (gen·__·FNIRSI1013D_TriggerSource)(t.source < 3 ? t.source : 0));
  gen·__·FNIRSI1013D_Trigger·set_edge(p, (gen·__·Edge)(t.edge != 0));
  gen·__·FNIRSI1013D_Trigger·set_level(p, t.level);
  gen·__·FNIRSI1013D_Trigger·set_mode(p, (gen·__·FNIRSI1013D_TriggerMode)(t.ui_mode < 3 ? t.ui_mode : 0));

  if(t.total >= 80 && t.total <= 16382)
    p->samples = t.total;

  if(t.pretrigger <= 16380)
    p->pretrigger = t.pretrigger;

  gen·__·FNIRSI1013D_Trigger·set_kind(p, (gen·__·FNIRSI1013D_TriggerType)(x.type < 4 ? x.type : 0));
  gen·__·FNIRSI1013D_Trigger·set_longer(p, (x.flags & PC_TRG_F_LONGER) != 0);
  p->count = x.n & PC_TRG_N_MAX;
  p->idle  = x.h & PC_TRG_N_MAX;
  gen·__·FNIRSI1013D_Trigger·set_holdoff(p, x.holdoff);
  gen·__·FNIRSI1013D_Trigger·set_running(p, u.run != 0);
}

static void build_sequence(gen·__·FNIRSI1013D_Sequence *p)
{
  const pc_seq_cfg *c = &ss->seq;

  gen·__·FNIRSI1013D_Sequence·init(p);
  gen·__·FNIRSI1013D_Sequence·set_mode(p, (gen·__·FNIRSI1013D_SequenceMode)c->mode);
  gen·__·FNIRSI1013D_Sequence·set_circular(p, (c->flags & PC_SEQ_F_CIRCULAR) != 0);

  if(c->m >= PC_SEQ_M_MIN && c->m <= PC_SEQ_M_MAX)
    gen·__·FNIRSI1013D_Sequence·set_slot(p, c->m);

  if(c->count && c->count <= 2048)
    p->count = c->count;

  if(c->n && c->n <= PC_SEQ_MAX_N)
    gen·__·FNIRSI1013D_Sequence·set_records(p, c->n);

  gen·__·FNIRSI1013D_Sequence·set_holdoff(p, c->holdoff_ns);
}

//200 MHz in 1/65536 of its period: millihertz = 200e6 * 65536 * 1000 / P16
static uint64_t mhz_of_p16(uint64_t p16) { return p16 ? (13107200000000000ull + p16 / 2) / p16 : 0; }

static gen·__·FNIRSI1013D_Generator build_generator(uint64_t *actual)
{
  gen·__·FNIRSI1013D_Generator v = gen·__·FNIRSI1013D_Generator·from_u64(gen·__·FNIRSI1013D_Generator·DEFAULT);
  uint8_t en;
  uint64_t p16, h16, mhz;

  pc_gen_now(ss, &en, &p16, &h16);
  mhz = mhz_of_p16(p16);
  *actual = mhz;

  gen·__·FNIRSI1013D_Generator·set_on(&v, en != 0);

  if(mhz >= 24 && mhz <= 25000000000ull)
  {
    gen·__·FNIRSI1013D_Generator·set_frequency_mhz(&v, mhz);
    gen·__·FNIRSI1013D_Generator·set_duty(&v, (uint16_t)((h16 * 10000 + p16 / 2) / p16));
  }

  return v;
}

static gen·__·FNIRSI1013D_CounterSetup build_counterset(void)
{
  gen·__·FNIRSI1013D_CounterSetup v = gen·__·FNIRSI1013D_CounterSetup·from_u64(gen·__·FNIRSI1013D_CounterSetup·DEFAULT);
  pc_hw_counter c;

  pc_hal_counter_read(&c);
  gen·__·FNIRSI1013D_CounterSetup·set_gate(&v, (gen·__·FNIRSI1013D_CounterGate)(c.gate & 3));
  gen·__·FNIRSI1013D_CounterSetup·set_source(&v, (gen·__·FNIRSI1013D_CounterSource)(c.source & 3));
  return v;
}

static gen·__·FNIRSI1013D_Panel build_panel(void)
{
  gen·__·FNIRSI1013D_Panel v = gen·__·FNIRSI1013D_Panel·from_u64(gen·__·FNIRSI1013D_Panel·DEFAULT);
  uint8_t brightness, grid;

  pc_hal_panel_get(&brightness, &grid);
  gen·__·FNIRSI1013D_Panel·set_brightness(&v, brightness > 100 ? 100 : brightness);
  gen·__·FNIRSI1013D_Panel·set_grid_brightness(&v, grid > 100 ? 100 : grid);
  return v;
}

static gen·__·FNIRSI1013D_Subscription build_subscription(void)
{
  gen·__·FNIRSI1013D_Subscription v = gen·__·FNIRSI1013D_Subscription·from_u64(gen·__·FNIRSI1013D_Subscription·DEFAULT);

  gen·__·FNIRSI1013D_Subscription·set_frames(&v, sub_frames != 0);
  gen·__·FNIRSI1013D_Subscription·set_settings(&v, sub_settings != 0);
  gen·__·FNIRSI1013D_Subscription·set_health(&v, sub_health != 0);
  gen·__·FNIRSI1013D_Subscription·set_counter(&v, sub_counter != 0);
  return v;
}

static void build_health(gen·__·FNIRSI1013D_Health *p)
{
  uint8_t level, charging, key;
  int temperature = pc_hal_temperature();

  pc_hal_battery(&level, &charging, &key);
  gen·__·FNIRSI1013D_Health·init(p);
  gen·__·FNIRSI1013D_Health·set_battery_percent(p, (uint8_t)(level > 20 ? 100 : level * 5));
  gen·__·FNIRSI1013D_Health·set_charging(p, charging != 0);

  if(temperature >= 0 && temperature < 200)
    gen·__·FNIRSI1013D_Health·set_temperature(p, (uint8_t)temperature);

  p->uptime_s       = pc_hal_ms() / 1000;
  p->dropped_frames = dropped_frames;
}

static void build_counter(gen·__·FNIRSI1013D_Counter *p, const pc_hw_counter *c)
{
  gen·__·FNIRSI1013D_Counter·init(p);
  p->sequence   = c->seq;
  gen·__·FNIRSI1013D_Counter·set_source(p, (gen·__·FNIRSI1013D_CounterSource)(c->res_src == 2 ? 3 : c->res_src == 1 ? 2 : 1));
  gen·__·FNIRSI1013D_Counter·set_gate(p, (gen·__·FNIRSI1013D_CounterGate)(c->res_gate & 3));
  gen·__·FNIRSI1013D_Counter·set_valid(p, c->current && c->has_period && !c->misfit && c->t != 0);
  gen·__·FNIRSI1013D_Counter·set_coarse(p, c->coarse != 0);
  p->events     = c->e;
  p->period     = c->t;
  p->width      = c->w;
  p->min        = c->min;
  p->max        = c->max;
  p->level      = c->level;
  p->hysteresis = c->hyst;
}

//The volts of a channel's codes: probe and range as they were, the calibration of the two cores as the firmware applies it
static void build_scaling(gen·__·FNIRSI1013D_Scaling *p, const pc_capture *cap, int ch, int sums)
{
  const pc_hw_channel *c = &cap->ch[ch];
  int wide = (cap->decim & PC_DECIM_WIDE) != 0 || (sums && cap->seq_fmt16);
  int peak = (cap->decim_shift & PC_DECIM_PEAK_ACT) != 0;
  acal_corr k;
  uint32_t uv;
  int32_t zero;
  gen·__·FNIRSI1013D_AdcCore even = gen·__·FNIRSI1013D_AdcCore·new(0), odd = gen·__·FNIRSI1013D_AdcCore·new(0);

  pc_channel_corr(c, &k);
  pc_channel_scaling(c, &uv, &zero);

  if(!wide)
  {
    //code = ( raw x gain + off ) >> 16, the cores in the order they sample: B first
    gen·__·FNIRSI1013D_AdcCore·set_gain(&even, k.gain_b << 8);
    gen·__·FNIRSI1013D_AdcCore·set_offset(&even, k.off_b);
    gen·__·FNIRSI1013D_AdcCore·set_gain(&odd, k.gain_a << 8);
    gen·__·FNIRSI1013D_AdcCore·set_offset(&odd, k.off_a);
  }
  else
  {
    if(peak)
    {
      gen·__·FNIRSI1013D_AdcCore·set_gain(&even, pc_peak_gain(k.gain_a, k.gain_b) << 8);
      gen·__·FNIRSI1013D_AdcCore·set_offset(&even, pc_peak_off(k.off_a, k.off_b));
    }
    else
    {
      gen·__·FNIRSI1013D_AdcCore·set_gain(&even, acal_scale(cap->decim_scale, k.gain16));
      gen·__·FNIRSI1013D_AdcCore·set_offset(&even, k.corr16 * 4096);          //1/16 code to Q16
    }

    odd = even;
  }

  gen·__·FNIRSI1013D_Scaling·init(p);
  gen·__·FNIRSI1013D_Scaling·set_volts_div(p, (gen·__·FNIRSI1013D_VoltsDiv)(c->range < 7 ? c->range : 6));
  gen·__·FNIRSI1013D_Scaling·set_probe(p, (gen·__·FNIRSI1013D_Probe)(c->probe < 7 ? c->probe : 6));
  gen·__·FNIRSI1013D_Scaling·set_coupling(p, (gen·__·CouplingDcAc)(c->coupling != 0));
  gen·__·FNIRSI1013D_Scaling·set_invert(p, c->invert != 0);
  gen·__·FNIRSI1013D_Scaling·set_clipped(p, c->overload != 0);
  p->uv_per_code_q8 = uv;
  p->zero_q8        = zero;
  p->even           = even;
  p->odd            = odd;
}

static void build_capture(gen·__·FNIRSI1013D_Capture *p, const pc_capture *c)
{
  static const uint8_t ui_mode[3] = { 0, 2, 1 };                  //the capture keeps auto, normal, single
  int wide = (c->decim & PC_DECIM_WIDE) != 0;

  gen·__·FNIRSI1013D_Capture·init(p);
  p->sample_interval = wide ? c->decim_n : c->divider + 1;
  p->samples         = (uint16_t)c->total;
  p->pretrigger      = (uint16_t)c->pretrigger;
  p->level           = c->level;
  gen·__·FNIRSI1013D_Capture·set_records(p, c->seq_mode == PC_SEQ_AVERAGE ? c->seq_n : 1);
  gen·__·FNIRSI1013D_Capture·set_origin(p, (gen·__·FNIRSI1013D_Origin)(c->origin == PC_ORIGIN_HOST));
  gen·__·FNIRSI1013D_Capture·set_filter(p, (gen·__·FNIRSI1013D_Filter)((c->decim_shift & PC_DECIM_PEAK_ACT) ? 4 : (c->decim & 3)));
  gen·__·FNIRSI1013D_Capture·set_fir(p, (c->decim & PC_DECIM_FIR_EN) != 0);
  gen·__·FNIRSI1013D_Capture·set_source(p, (gen·__·FNIRSI1013D_TriggerSource)(c->source < 3 ? c->source : 0));
  gen·__·FNIRSI1013D_Capture·set_kind(p, (gen·__·FNIRSI1013D_TriggerType)(c->trig_type < 4 ? c->trig_type : 0));
  gen·__·FNIRSI1013D_Capture·set_edge(p, (gen·__·Edge)(c->edge != 0));
  gen·__·FNIRSI1013D_Capture·set_mode(p, (gen·__·FNIRSI1013D_TriggerMode)(c->mode < 3 ? ui_mode[c->mode] : 0));
  gen·__·FNIRSI1013D_Capture·set_triggered(p, (c->flags & 0x01) != 0);
}

//----------------------------------------------------------------------------------------------------------------------------------
// Samples

//What the threshold of a channel used as a logic line is told from: its Scaling, raw being the sum of `records` readings
static logic_scale scale_of(const gen·__·FNIRSI1013D_Scaling *p, uint32_t records)
{
  logic_scale s;

  s.uv_q8    = p->uv_per_code_q8;
  s.zero_q8  = p->zero_q8;
  //the two cores are within a few codes of each other: the threshold is told from between them
  s.gain_q24 = (gen·__·FNIRSI1013D_AdcCore·gain(&p->even) >> 1) + (gen·__·FNIRSI1013D_AdcCore·gain(&p->odd) >> 1);
  s.off_q16  = (gen·__·FNIRSI1013D_AdcCore·offset(&p->even) >> 1) + (gen·__·FNIRSI1013D_AdcCore·offset(&p->odd) >> 1);
  s.records  = records;
  s.probe    = (uint8_t)gen·__·FNIRSI1013D_Scaling·probe(p);
  s.invert   = gen·__·FNIRSI1013D_Scaling·invert(p);

  return s;
}

//count words of one core from word start, inside a slot of the ring ( base, size ): wraps in the slot
static void read_lane(uint8_t core, uint32_t base, uint32_t size, uint32_t start, uint32_t count, uint8_t *dst, uint32_t stride)
{
  uint32_t first = size - start;

  if(first > count)
    first = count;

  pc_hal_read_core(core, base + start, first, dst, stride);

  if(count > first)
    pc_hal_read_core(core, base, count - first, dst + first * stride, stride);
}

//One channel of one record into dst; returns the bytes
static uint32_t read_record(int ch, int wide, uint32_t base, uint32_t size, uint32_t start, uint32_t words, uint8_t *dst)
{
  uint8_t a = (uint8_t)(2 * ch), b = (uint8_t)(2 * ch + 1);

  if(words * 2 > FRAME_BYTES)
    words = FRAME_BYTES / 2;

  if(!wide)
  {
    read_lane(b, base, size, start, words, dst, 2);           //two samples a word, B first
    read_lane(a, base, size, start, words, dst + 1, 2);
  }
  else
  {
    read_lane(a, base, size, start, words, dst, 2);           //one sample a word: low, high ( peak: min, max )
    read_lane(b, base, size, start, words, dst + 1, 2);
  }

  return words * 2;
}

//The averaged record of one position: the sums, the two cores in sample order
static uint32_t read_sums(int ch, int wide, uint32_t first, uint32_t words, uint8_t *dst)
{
  uint8_t lane = (uint8_t)(4 * ch);
  int i;

  if(words * 4 > FRAME_BYTES)
    words = FRAME_BYTES / 4;

  if(!wide)
  {
    static const uint8_t order[4] = { 2, 3, 0, 1 };            //core B ( the even samples ) first

    for(i=0;i<4;i++)
      pc_hal_seq_read((uint8_t)(lane + order[i]), first, words, dst + i, 4);
  }
  else
    for(i=0;i<4;i++)
      pc_hal_seq_read((uint8_t)(lane + i), first, words, dst + i, 4);

  return words * 4;
}

static pc_seq_entry segment_entry(uint32_t i)
{
  uint8_t raw[8];
  pc_seq_entry e;
  uint64_t v = 0;
  int b;

  for(b=0;b<8;b++)
    pc_hal_seq_read((uint8_t)b, i, 1, raw + b, 8);

  for(b=7;b>=0;b--)
    v = (v << 8) | raw[b];

  pc_seq_entry_decode(v, &e);
  return e;
}

static uint32_t segment_slots(const pc_capture *c)
{
  pc_seq_cfg sc;

  sc.mode  = PC_SEQ_SEGMENTS;
  sc.flags = c->seq_flags & PC_SEQ_F_CIRCULAR;
  sc.m     = c->seq_m;
  sc.count = c->seq_count;

  uint32_t n = pc_seq_slots(&sc);
  return n > SEGMENTS_MAX ? SEGMENTS_MAX : n;
}

//A channel of a Frame whose n bytes of samples lie in its buffer: the Scaling, and the bits of a logic line
static void frame_channel(frame_buf *f, const pc_capture *c, int ch, uint8_t layout, uint32_t n, int sums, uint8_t *lines)
{
  uint8_t *dst = ch ? f->ch2 : f->ch1;

  build_scaling(ch ? &f->pack.scaling2 : &f->pack.scaling1, c, ch, sums);

  //A logic line ( InputMode above Analog ) goes a bit a sample
  if(input_mode[ch])
  {
    static const uint8_t width[5] = { 1, 2, 2, 2, 4 };          //bytes of a sample by Layout
    logic_scale s = scale_of(ch ? &f->pack.scaling2 : &f->pack.scaling1, sums && c->seq_n ? c->seq_n : 1);
    logic_cut cut;

    logic_cut_start(&cut, input_mode[ch], &s);
    n = logic_pack_record(&cut, dst, n / width[layout], width[layout], layout == 2);
    *lines |= (uint8_t)(1 << ch);

    //what it was cut at, for a console to set the trigger there
    if(ch) gen·__·FNIRSI1013D_Frame·set__level2(&f->pack, logic_cut_code(&cut, &s));
    else   gen·__·FNIRSI1013D_Frame·set__level1(&f->pack, logic_cut_code(&cut, &s));
  }

  if(ch)
  {
    f->pack.scaling2_some = true;
    f->pack.ch2.values = dst;
    f->pack.ch2.length = FRAME_BYTES;
    f->pack.ch2.size   = (int32_t)n;
    f->pack.ch2_some   = true;
  }
  else
  {
    f->pack.scaling1_some = true;
    f->pack.ch1.values = dst;
    f->pack.ch1.length = FRAME_BYTES;
    f->pack.ch1.size   = (int32_t)n;
    f->pack.ch1_some   = true;
  }
}

//Fills and sends a Frame of the latest capture. 0: no buffer or no room in the queue, try again
static int send_frame(uint16_t segment)
{
  const pc_capture *c = &ss->cap;
  frame_buf *f = !frames[0].busy ? &frames[0] : !frames[1].busy ? &frames[1] : 0;
  int wide = (c->decim & PC_DECIM_WIDE) != 0;
  int sums = c->seq_mode == PC_SEQ_AVERAGE;
  uint32_t base = 0, size = PC_FPGA_RING_WORDS, start = c->capture_start;
  uint32_t words = wide ? c->total : c->total / 2;
  uint8_t layout, lines = 0;
  int triggered = -1, ch;

  if(!f)
    return 0;

  if(c->seq_mode == PC_SEQ_SEGMENTS)
  {
    pc_seq_entry e = segment_entry(segment);

    size  = 1u << c->seq_m;
    base  = (uint32_t)segment << c->seq_m;
    start = ((uint32_t)e.offset - c->seq_pre_words) & (size - 1);
    words = c->seq_total_words;
    triggered = e.triggered;
  }

  if(sums)
  {
    wide   = c->seq_fmt16;
    words  = c->seq_total_words;
    layout = wide ? 4 : 3;                                       //Sum32 : Sum16
    pc_hal_seq_view((uint8_t)(PC_SEQ_AVERAGE | (wide ? PC_SEQ_57_RAW : 0)), 0);
  }
  else
    layout = (c->decim_shift & PC_DECIM_PEAK_ACT) ? 2 : wide ? 1 : 0;

  gen·__·FNIRSI1013D_Frame·init(&f->pack);
  build_capture(&f->pack.capture, c);
  f->pack.capture_some = true;

  if(c->seq_mode)
    gen·__·FNIRSI1013D_Capture·set_segment(&f->pack.capture, segment);

  if(triggered >= 0)
    gen·__·FNIRSI1013D_Capture·set_triggered(&f->pack.capture, triggered != 0);

  gen·__·FNIRSI1013D_Frame·set__layout(&f->pack, (gen·__·FNIRSI1013D_Layout)layout);

  for(ch=0;ch<2;ch++)
  {
    uint8_t *dst = ch ? f->ch2 : f->ch1;
    uint32_t n;

    if(!c->ch[ch].enable)
      continue;

    n = sums ? read_sums(ch, wide, (uint32_t)segment * c->seq_total_words, words, dst)
             : read_record(ch, wide, base, size, start, words, dst);

    frame_channel(f, c, ch, layout, n, sums, &lines);
  }

  gen·__·FNIRSI1013D_Frame·set__lines(&f->pack, lines);

  if(!SEND(FNIRSI1013D_Frame)(&f->pack, c->capture_id, conn))
    return 0;

  f->busy = 1;
  return 1;
}

static void build_segments(void)
{
  const pc_capture *c = &ss->cap;
  uint32_t i, n = 0, slots = segment_slots(c);

  gen·__·FNIRSI1013D_Segments·init(&segments_pack);
  segments_pack.capture = c->capture_id;                            //capture_sequence of the run's frames

  for(i=0;i<slots;i++)
  {
    pc_seq_entry e = segment_entry(i);

    if(!e.valid)
      break;

    gen·__·FNIRSI1013D_Segment v = gen·__·FNIRSI1013D_Segment·new(0);

    gen·__·FNIRSI1013D_Segment·set_time(&v, e.timestamp);
    gen·__·FNIRSI1013D_Segment·set_triggered(&v, e.triggered != 0);
    segment_list[n++] = gen·__·FNIRSI1013D_Segment·to_u64(v);
  }

  segments_pack.segments.values = segment_list;
  segments_pack.segments.length = SEGMENTS_MAX;
  segments_pack.segments.size   = (int32_t)n;
  segments_pack.segments_some   = true;
}

//----------------------------------------------------------------------------------------------------------------------------------
// What the capture code tells

void remote_host_capture(void)
{
  if(!conn || !host_armed)
    return;

  host_armed   = 0;
  host_segment = 0;

  if(ss->cap.seq_mode == PC_SEQ_SEGMENTS)
    want |= W_SEGMENTS;
  else
    host_frame = 1;
}

void remote_screen_capture(void)
{
  if(!conn || !sub_frames)
    return;

  if(screen_frame || (frames[0].busy && frames[1].busy))
  {
    dropped_frames++;
    return;
  }

  //Read now: the ring holds this capture only until the screen arms the next one
  if(!send_frame(0))
    dropped_frames++;
}

void remote_host_aborted(void)
{
  if(host_armed)
  {
    host_armed = 0;
    aborted    = 1;
  }
}

//A client that takes captures, settings or the stream has the whole instrument: its screen is dark and nothing is drawn,
//until a touch takes the screen back ( it stays so until the client has left )
static void screen_rule(void)
{
  uint8_t taken = conn && (sub_frames || sub_settings || stream_on), off;

  if(!taken)
    screen_kept = 0;

  off = taken && !screen_kept;

  if(off != screen_off)
  {
    screen_off = off;
    pc_hal_screen(!off);
  }
}

int  remote_screen_off(void)     { return screen_off; }
int  remote_wants_captures(void) { return sub_frames != 0; }
void remote_screen_touched(void) { if(screen_off) screen_kept = 1; }

//----------------------------------------------------------------------------------------------------------------------------------
// Commands

static int mismatch(void)
{
  if(!ss->var.mismatch)
    return 0;

  PROBLEM(FpgaMismatch);
  return 1;
}

static int capture_running(void)
{
  return ss->acq_state == PC_ACQ_ARMED || ss->acq_state == PC_ACQ_TRIGGERED;
}

//A range or coupling change switches relays: the next arm waits for them to settle
static void settle(void)
{
  if(ss->settle_pending)
  {
    int32_t left = (int32_t)(ss->settle_until - pc_hal_ms());

    if(left > 0 && left <= PC_SETTLE_MS)
      pc_hal_delay_ms((uint32_t)left);

    ss->settle_pending = 0;
  }
}

static void stop_screen(void)
{
  pc_hw_ui u;

  pc_hal_ui_read(&u);

  if(u.run)
    pc_hal_ui_set_run(0);
}

static void do_channel(const gen·__·FNIRSI1013D_Channel *v)
{
  pc_hw_channel cur, c;
  uint8_t mask = 0, r;
  int ch = (int)gen·__·FNIRSI1013D_Channel·channel(v);

  if(ch > 1) { PROBLEM(BadArgument); return; }

  pc_hal_channel_read(ch, &cur);
  c = cur;

  if(gen·__·FNIRSI1013D_Channel·on_hasValue(v))        { c.enable   = gen·__·FNIRSI1013D_Channel·on(v);                 mask |= PC_CH_ENABLE; }
  if(gen·__·FNIRSI1013D_Channel·volts_div_hasValue(v)) { c.range    = (uint8_t)gen·__·FNIRSI1013D_Channel·volts_div(v); mask |= PC_CH_RANGE; }
  if(gen·__·FNIRSI1013D_Channel·coupling_hasValue(v))  { c.coupling = (uint8_t)gen·__·FNIRSI1013D_Channel·coupling(v);  mask |= PC_CH_COUPLING; }
  if(gen·__·FNIRSI1013D_Channel·invert_hasValue(v))    { c.invert   = gen·__·FNIRSI1013D_Channel·invert(v);             mask |= PC_CH_INVERT; }
  if(gen·__·FNIRSI1013D_Channel·probe_hasValue(v))     { c.probe    = (uint8_t)gen·__·FNIRSI1013D_Channel·probe(v);     mask |= PC_CH_PROBE; }

  if(c.range > 6 || c.probe > 6 || c.coupling > 1) { PROBLEM(BadArgument); return; }

  if(gen·__·FNIRSI1013D_Channel·mode_hasValue(v))
  {
    if(gen·__·FNIRSI1013D_Channel·mode(v) > gen·__·FNIRSI1013D_InputMode·Logic5V) { PROBLEM(BadArgument); return; }

    input_mode[ch] = gen·__·FNIRSI1013D_Channel·mode(v);             //the sampling is the same whatever it is
  }

  r = c.range;

  if(gen·__·FNIRSI1013D_Channel·offset_hasValue(v))
  {
    c.dcoffset = (int16_t)(-((int32_t)gen·__·FNIRSI1013D_Channel·offset(v) * c.dc_shift_value) / 100);
    mask |= PC_CH_OFFSET;
  }

  //The compare value of the offset PWM stays inside its period of 2000 counts
  if(mask & (PC_CH_OFFSET | PC_CH_RANGE))
  {
    int32_t pwm = (int32_t)c.cal_offset[r] + c.dcoffset;

    if(pwm < 0)    { c.dcoffset = (int16_t)(-(int32_t)c.cal_offset[r]);        mask |= PC_CH_OFFSET; }
    if(pwm > 2000) { c.dcoffset = (int16_t)(2000 - (int32_t)c.cal_offset[r]);  mask |= PC_CH_OFFSET; }
  }

  if(c.range != cur.range || c.coupling != cur.coupling)
  {
    ss->settle_until   = pc_hal_ms() + PC_SETTLE_MS;
    ss->settle_pending = 1;
  }

  pc_hal_channel_write(ch, &c, mask);
  want |= ch ? W_CH2 : W_CH1;
}

//A record of `total` samples under Segments: the slot grows to hold it and the count shrinks with it, as for a slot and a
//count that a Sequence did not name, and the Sequence is told. 0 - no slot holds it: nothing is changed
static int segments_follow(uint32_t total)
{
  pc_seq_cfg c = ss->seq;
  pc_decim_cfg dc;
  uint32_t words;

  if(c.mode != PC_SEQ_SEGMENTS)
    return 1;

  pc_decim_next(ss, total, &dc);
  words = dc.k ? total : total / 2;

  while(c.m < PC_SEQ_M_MAX && words + PC_SEQ_TAIL > (1u << c.m))
    c.m++;

  if(words + PC_SEQ_TAIL > (1u << c.m))
    return 0;

  if(c.count > pc_seq_max_count(&c, words))
    c.count = (uint16_t)pc_seq_max_count(&c, words);

  if(c.m != ss->seq.m || c.count != ss->seq.count)
  {
    ss->seq = c;
    want |= W_SEQUENCE;
  }

  return 1;
}

static void do_horizontal(const gen·__·FNIRSI1013D_Horizontal *v)
{
  pc_hw_timebase t;
  uint8_t set = pc_hal_decim_setting(), next = set;
  pc_hw_trigger trg;

  if(gen·__·FNIRSI1013D_Horizontal·filter_hasValue(v))
  {
    uint8_t f = (uint8_t)gen·__·FNIRSI1013D_Horizontal·filter(v);

    next = f == 4 ? (uint8_t)((set & (PC_DECIM_SET_FIR | 3)) | PC_DECIM_SET_PEAK)
                  : (uint8_t)((set & PC_DECIM_SET_FIR) | f);
  }

  if(gen·__·FNIRSI1013D_Horizontal·fir_hasValue(v))
    next = (uint8_t)((next & ~PC_DECIM_SET_FIR) | (gen·__·FNIRSI1013D_Horizontal·fir(v) ? PC_DECIM_SET_FIR : 0));

  if(next != set)
  {
    pc_hal_trigger_read(&trg);

    //One word holds one sample with a filter: half as many samples fit
    if((next & (3 | PC_DECIM_SET_PEAK)) && trg.total > PC_DECIM_MAX_TOTAL) { PROBLEM(BadArgument); return; }
  }

  pc_hal_timebase_read(&t);

  if(gen·__·FNIRSI1013D_Horizontal·divider_hasValue(v))
  {
    uint32_t d = gen·__·FNIRSI1013D_Horizontal·divider(v);

    if(d > PC_DIVIDER_MAX) { PROBLEM(BadArgument); return; }

    //A divider that is one of the screen's rates becomes the screen's time/div, any other runs as it is
    if(pc_hal_timebase_adopt(d) == 0)
      ss->tb_raw = 0;
    else
    {
      t.divider = d;
      pc_hal_timebase_write(&t, 1);
      ss->tb_raw     = 1;
      ss->tb_raw_tpd = t.timeperdiv;
      ss->tb_raw_sr  = t.samplerate;
      ss->tb_divider = d;
    }
  }
  else if(gen·__·FNIRSI1013D_Horizontal·time_div_hasValue(v))
  {
    uint8_t i = (uint8_t)gen·__·FNIRSI1013D_Horizontal·time_div(v);

    //The roll time bases belong to the screen: they are reported, not set
    if(i <= 10 || i > 34 || pc_hal_timebase_lookup(i, &t.samplerate, &t.divider)) { PROBLEM(BadArgument); return; }

    t.timeperdiv = i;
    pc_hal_timebase_write(&t, 0);
    ss->tb_raw = 0;
  }

  if(next != set)
    pc_hal_decim_set(next);

  //A filter makes a sample take a word: the segments follow. What no slot holds, Arm refuses
  pc_hal_trigger_read(&trg);
  (void)segments_follow(trg.total);

  pc_settings_track(ss);
  want |= W_HORIZONTAL;
}

static void do_trigger(const gen·__·FNIRSI1013D_Trigger *v)
{
  pc_hw_trigger t;
  pc_hw_trig_ext x;
  uint8_t mask = 0, ext = 0;

  pc_hal_trigger_read(&t);
  pc_hal_trig_ext_read(&x);

  if(gen·__·FNIRSI1013D_Trigger·source_hasValue(v)) { t.source  = (uint8_t)gen·__·FNIRSI1013D_Trigger·source(v); mask |= PC_TRG_SOURCE; }
  if(gen·__·FNIRSI1013D_Trigger·edge_hasValue(v))   { t.edge    = (uint8_t)gen·__·FNIRSI1013D_Trigger·edge(v);   mask |= PC_TRG_EDGE; }
  if(gen·__·FNIRSI1013D_Trigger·level_hasValue(v))  { t.level   = gen·__·FNIRSI1013D_Trigger·level(v);           mask |= PC_TRG_LEVEL; }
  if(gen·__·FNIRSI1013D_Trigger·mode_hasValue(v))   { t.ui_mode = (uint8_t)gen·__·FNIRSI1013D_Trigger·mode(v);   mask |= PC_TRG_MODE; }

  if(gen·__·FNIRSI1013D_Trigger·samples_hasValue(v))    { t.total      = v->samples;    mask |= PC_TRG_TOTAL; }
  if(gen·__·FNIRSI1013D_Trigger·pretrigger_hasValue(v)) { t.pretrigger = v->pretrigger; mask |= PC_TRG_PRE; }

  if(t.source > 2 || t.edge > 1 || t.ui_mode > 2) { PROBLEM(BadArgument); return; }

  if(mask & (PC_TRG_PRE | PC_TRG_TOTAL))
  {
    if((t.total & 1) || t.total < 80 || t.total > PC_FPGA_MAX_TOTAL || (t.pretrigger & 1) || t.pretrigger + 2 > t.total ||
       ((pc_hal_decim_setting() & (3 | PC_DECIM_SET_PEAK)) && t.total > PC_DECIM_MAX_TOTAL))
    {
      PROBLEM(BadArgument);
      return;
    }
  }

  if(gen·__·FNIRSI1013D_Trigger·kind_hasValue(v))
  {
    x.type = (uint8_t)gen·__·FNIRSI1013D_Trigger·kind(v);
    ext = 1;

    if(x.type == PC_TRG_T_EDGE) x.n = x.h = 0;
    if(x.type != PC_TRG_T_PULSE) x.flags &= (uint8_t)~PC_TRG_F_LONGER;
    if(x.type == PC_TRG_T_PULSE || x.type == PC_TRG_T_TIMEOUT) x.h = 0;
  }

  if(gen·__·FNIRSI1013D_Trigger·longer_hasValue(v))
  {
    x.flags = gen·__·FNIRSI1013D_Trigger·longer(v) && x.type == PC_TRG_T_PULSE ? PC_TRG_F_LONGER : 0;
    ext = 1;
  }

  if(gen·__·FNIRSI1013D_Trigger·count_hasValue(v))   { x.n = v->count; ext = 1; }
  if(gen·__·FNIRSI1013D_Trigger·idle_hasValue(v))    { x.h = v->idle;  ext = 1; }
  if(gen·__·FNIRSI1013D_Trigger·holdoff_hasValue(v)) { x.holdoff = gen·__·FNIRSI1013D_Trigger·holdoff(v); ext = 1; }

  if(ext)
  {
    int counted = x.type != PC_TRG_T_EDGE;

    if((counted && (x.n == 0 || x.n > (x.type == PC_TRG_T_NTH ? PC_TRG_NTH_MAX : PC_TRG_N_MAX))) || x.h > PC_TRG_N_MAX ||
       (!counted && (x.n || x.h)) || (x.type != PC_TRG_T_NTH && x.h))
    {
      PROBLEM(BadArgument);
      return;
    }
  }

  if((mask & PC_TRG_TOTAL) && !segments_follow(t.total))
  {
    PROBLEM(BadArgument);
    return;
  }

  if(mask)
    pc_hal_trigger_write(&t, mask);

  if(ext)
    pc_hal_trig_ext_write(&x);

  if(gen·__·FNIRSI1013D_Trigger·running_hasValue(v))
  {
    int run = gen·__·FNIRSI1013D_Trigger·running(v);

    pc_host_abort(ss);

    if(run)
    {
      stream_stop(FPGA_LOG_STOPPED);
      (void)pc_hal_ui_leave_bode();
    }

    pc_hal_ui_set_run(run);
  }

  pc_settings_track(ss);
  want |= W_TRIGGER;
}

static void do_sequence(const gen·__·FNIRSI1013D_Sequence *v)
{
  pc_seq_cfg c = ss->seq;
  pc_hw_trigger t;
  pc_decim_cfg dc;
  uint16_t pre_w, tot_w, ext;

  if(gen·__·FNIRSI1013D_Sequence·mode_hasValue(v))     c.mode  = (uint8_t)gen·__·FNIRSI1013D_Sequence·mode(v);
  if(gen·__·FNIRSI1013D_Sequence·circular_hasValue(v)) c.flags = gen·__·FNIRSI1013D_Sequence·circular(v) ? PC_SEQ_F_CIRCULAR : 0;
  if(gen·__·FNIRSI1013D_Sequence·slot_hasValue(v))     c.m     = gen·__·FNIRSI1013D_Sequence·slot(v);
  if(gen·__·FNIRSI1013D_Sequence·count_hasValue(v))    c.count = v->count;
  if(gen·__·FNIRSI1013D_Sequence·records_hasValue(v))  c.n     = gen·__·FNIRSI1013D_Sequence·records(v);
  if(gen·__·FNIRSI1013D_Sequence·holdoff_hasValue(v))  c.holdoff_ns = gen·__·FNIRSI1013D_Sequence·holdoff(v);

  pc_arm_geometry(ss, &t, &dc, &pre_w, &tot_w, &ext);

  if(c.mode == PC_SEQ_SEGMENTS)
  {
    c.n = 0;

    if(!c.m)     c.m = 10;

    //A slot the client did not name grows to hold the record; a count it did not name shrinks with it
    if(!gen·__·FNIRSI1013D_Sequence·slot_hasValue(v))
    {
      while(c.m < PC_SEQ_M_MAX && tot_w + PC_SEQ_TAIL > (1u << c.m))
        c.m++;

      if(!gen·__·FNIRSI1013D_Sequence·count_hasValue(v) && c.count > pc_seq_max_count(&c, tot_w))
        c.count = 0;
    }

    if(!c.count) c.count = (uint16_t)pc_seq_max_count(&c, tot_w);
  }

  if(c.mode == PC_SEQ_AVERAGE)
  {
    c.m = 0;
    c.flags = 0;

    if(!c.n)     c.n = 16;
    if(!c.count) c.count = 1;
  }

  if(c.mode != PC_SEQ_OFF && pc_seq_fit_rec(&c, pre_w, tot_w, dc.k != 0, dc.peak) != PC_SEQ_FIT_OK)
  {
    PROBLEM(BadArgument);
    return;
  }

  ss->seq = c;
  want |= W_SEQUENCE;
}

static void do_generator(const gen·__·FNIRSI1013D_Generator *v)
{
  uint8_t en;
  uint64_t p16, h16;
  uint32_t duty;
  gp_square sq;
  pc_hw_trigger t;

  pc_gen_now(ss, &en, &p16, &h16);

  if(!ss->gen_valid)
  {
    uint32_t hz;
    uint8_t pct, e;

    pc_hal_gen_read_ui(&e, &hz, &pct);
    duty = pct * 100u;

    if(!p16)
      p16 = gp_p16_from_mhz(hz ? (uint64_t)hz * 1000 : 1000);
  }
  else
    duty = ss->gen_duty_raw ? (uint32_t)((h16 * 10000 + p16 / 2) / p16) : ss->gen_duty_bp;

  if(gen·__·FNIRSI1013D_Generator·on_hasValue(v))
  {
    en = gen·__·FNIRSI1013D_Generator·on(v);

    //The EXT trigger input is the generator's pin
    pc_hal_trigger_read(&t);

    if(en && t.source == 2) { PROBLEM(WrongState); return; }
  }

  if(gen·__·FNIRSI1013D_Generator·frequency_mhz_hasValue(v))
    p16 = gp_p16_from_mhz(gen·__·FNIRSI1013D_Generator·frequency_mhz(v));

  if(gen·__·FNIRSI1013D_Generator·duty_hasValue(v))
    duty = gen·__·FNIRSI1013D_Generator·duty(v);

  if(p16 < GP_P16_MIN || p16 >= GP_P16_LIMIT || duty > 10000) { PROBLEM(BadArgument); return; }

  h16 = gp_h16_from_bp(p16, (uint16_t)duty);

  if(gp_split(p16, h16, &sq)) { PROBLEM(BadArgument); return; }

  pc_hal_gen_write(p16, h16, en);
  ss->gen_p16      = p16;
  ss->gen_h16      = h16;
  ss->gen_duty_raw = 0;
  ss->gen_duty_bp  = (uint16_t)duty;
  ss->gen_valid    = 1;
  ss->gen_enable   = en;
  pc_hal_gen_read_ui(&ss->gen_ui_en, &ss->gen_ui_hz, &ss->gen_ui_pct);    //a change on the screen drops these again
  want |= W_GENERATOR;
}

static void do_counterset(const gen·__·FNIRSI1013D_CounterSetup *v)
{
  pc_hw_counter c;
  uint8_t gate, src, level, hyst;

  pc_hal_counter_read(&c);
  gate  = c.gate;
  src   = c.source;
  level = c.level;
  hyst  = c.hyst;

  if(gen·__·FNIRSI1013D_CounterSetup·gate_hasValue(v))       gate  = (uint8_t)gen·__·FNIRSI1013D_CounterSetup·gate(v);
  if(gen·__·FNIRSI1013D_CounterSetup·source_hasValue(v))     src   = (uint8_t)gen·__·FNIRSI1013D_CounterSetup·source(v);
  if(gen·__·FNIRSI1013D_CounterSetup·level_hasValue(v))      level = gen·__·FNIRSI1013D_CounterSetup·level(v);
  if(gen·__·FNIRSI1013D_CounterSetup·hysteresis_hasValue(v)) hyst  = gen·__·FNIRSI1013D_CounterSetup·hysteresis(v);

  if(gate > 3 || src > 3 || (level && hyst > level)) { PROBLEM(BadArgument); return; }

  pc_hal_counter_config(gate, src, level, hyst);
  want |= W_COUNTERSET;
}

static void do_panel(const gen·__·FNIRSI1013D_Panel *v)
{
  int brightness = gen·__·FNIRSI1013D_Panel·brightness_hasValue(v) ? gen·__·FNIRSI1013D_Panel·brightness(v) : -1;
  int grid = gen·__·FNIRSI1013D_Panel·grid_brightness_hasValue(v) ? gen·__·FNIRSI1013D_Panel·grid_brightness(v) : -1;

  pc_hal_panel_set(brightness, grid);
  want |= W_PANEL;
}

static void do_subscription(const gen·__·FNIRSI1013D_Subscription *v)
{
  if(gen·__·FNIRSI1013D_Subscription·settings_hasValue(v))
  {
    uint8_t on = gen·__·FNIRSI1013D_Subscription·settings(v);

    if(on && !sub_settings)
      want |= W_INFO | W_SETTINGS;

    sub_settings = on;
  }

  if(gen·__·FNIRSI1013D_Subscription·health_hasValue(v))
  {
    uint8_t on = gen·__·FNIRSI1013D_Subscription·health(v);

    if(on && !sub_health)
      want |= W_HEALTH;

    sub_health = on;
  }

  if(gen·__·FNIRSI1013D_Subscription·counter_hasValue(v))
  {
    sub_counter  = gen·__·FNIRSI1013D_Subscription·counter(v);
    counter_sent = 0;
  }

  if(gen·__·FNIRSI1013D_Subscription·frames_hasValue(v))
  {
    uint8_t on = gen·__·FNIRSI1013D_Subscription·frames(v);

    //The present capture goes at once; not the one a running instrument with a dark screen last took long ago
    if(on && !sub_frames && ss->ring_valid && ss->capture_id && !ss->cap.seq_mode)
    {
      pc_hw_ui u;

      pc_hal_ui_read(&u);
      screen_frame = !(screen_off && u.run);
    }

    sub_frames = on;
  }

  want |= W_SUB;
}

static void do_arm(void)
{
  pc_hw_trigger t;
  pc_decim_cfg dc;
  uint16_t pre_w, tot_w, ext;
  int seq = ss->seq.mode != PC_SEQ_OFF;
  uint32_t ms;

  if(mismatch()) return;
  if(capture_running() || ss->acq_state == PC_ACQ_LOGGING) { PROBLEM(WrongState); return; }

  if(seq)
  {
    pc_arm_geometry(ss, &t, &dc, &pre_w, &tot_w, &ext);

    if(pc_seq_fit_rec(&ss->seq, pre_w, tot_w, dc.k != 0, dc.peak) != PC_SEQ_FIT_OK) { PROBLEM(WrongState); return; }
  }

  stop_screen();
  settle();

  pc_arm_geometry(ss, &t, &dc, &pre_w, &tot_w, &ext);
  ss->cap_wide      = dc.k != 0;
  ss->cap_ext_shift = ext;

  //A single capture in auto mode arms normal and the firmware's time-out forces it; a sequencer run in auto mode uses
  //the FPGA's own time-out, so its untriggered segments are recorded as such
  ss->ring_valid = 0;
  ss->seq_stop   = 0;
  ss->arm_dc     = dc;
  ss->arm_seq    = ss->seq;
  ss->arm_auto   = pc_hal_auto_timeout_default(t.total);
  ss->arm_normal = (uint8_t)(t.ui_mode != 0 || !seq);
  eh_cap_reset(&ss->enc_cap);
  host_frame = 0;

  if(pc_arm_hw(ss, pre_w, tot_w))
  {
    ss->acq_state = PC_ACQ_ABORTED;
    PROBLEM(FpgaError);
    return;
  }

  pc_capture_latch(ss, &ss->cap_next, PC_ORIGIN_HOST, t.pretrigger, t.total);
  ss->ui_started = 0;

  if(seq)
  {
    pc_capture *c = &ss->cap_next;

    c->seq_mode        = ss->seq.mode;
    c->seq_flags       = ss->seq.flags & PC_SEQ_F_CIRCULAR;
    c->seq_m           = ss->seq.m;
    c->seq_fmt16       = (uint8_t)(dc.k != 0);
    c->seq_count       = ss->seq.count;
    c->seq_n           = ss->seq.n;
    c->seq_holdoff_ns  = ss->seq.holdoff_ns;
    c->seq_pre_words   = pre_w;
    c->seq_total_words = tot_w;
  }

  ms = pc_hal_ms();
  ss->acq_state        = PC_ACQ_ARMED;
  ss->fpga_done        = 0;
  ss->fpga_triggered   = 0;
  ss->auto_timeout_hit = 0;
  ss->armed_once       = 1;
  ss->arm_ms           = ms;
  ss->cap_pre_words    = pre_w;
  ss->cap_total_words  = tot_w;
  ss->cap_divider      = ss->cap_next.divider;
  ss->fw_auto          = (uint8_t)(t.ui_mode == 0 && !seq);
  ss->host_forced      = 0;
  ss->auto_ms          = pc_auto_deadline_ms(t.total, ss->cap_divider);
  host_armed = 1;
}

static void do_stop(void)
{
  //A sequencer run is ended, not given up: it completes with what it holds
  if(capture_running() && ss->cap_next.seq_mode)
  {
    if(!ss->seq_stop)
      pc_hal_seq_stop();

    ss->seq_stop = 1;
    DONE(Stop, 0);
    return;
  }

  if(ss->acq_state == PC_ACQ_LOGGING)
    stream_stop(FPGA_LOG_STOPPED);
  else
  {
    host_armed = 0;

    if(capture_running())
      ss->acq_state = PC_ACQ_ABORTED;

    stop_screen();
  }

  DONE(Stop, 0);
}

static void do_stream(const gen·__·FNIRSI1013D_StreamStart *v)
{
  uint8_t ch = (uint8_t)((gen·__·FNIRSI1013D_StreamStart·ch1(v) ? 1 : 0) | (gen·__·FNIRSI1013D_StreamStart·ch2(v) ? 2 : 0));
  uint8_t fmt = (uint8_t)gen·__·FNIRSI1013D_StreamStart·format(v), set, mode, nch;
  uint32_t div = gen·__·FNIRSI1013D_StreamStart·divider(v), dur = gen·__·FNIRSI1013D_StreamStart·duration_ms(v), wclocks;
  uint64_t limit = 0;
  pc_decim_cfg dc;
  int i;

  if(mismatch()) return;
  if(capture_running() || stream_on || stream_info_busy) { PROBLEM(WrongState); return; }

  mode = pc_hal_display_mode();

  if(mode != 0 && mode != 4) { PROBLEM(WrongState); return; }
  if(!ch || fmt >= FPGA_LOG_F_COUNT || div > PC_DIVIDER_MAX) { PROBLEM(BadArgument); return; }

  set = pc_hal_decim_setting();
  pc_decim_config(set & 3, set & (PC_DECIM_SET_FIR | PC_DECIM_SET_PEAK), div, 2, pc_decim_has(), &dc);

  if((fmt == FPGA_LOG_F_LEGACY && pc_decim_wide(&dc)) ||
     ((fmt == FPGA_LOG_F_HIGH || fmt == FPGA_LOG_F_16) && (!dc.k || dc.peak)) ||
     (fmt == FPGA_LOG_F_PEAK && !dc.peak))
  {
    PROBLEM(BadArgument);
    return;
  }

  //Clocks of 5 ns a word: two samples of D + 1 each in the 8-bit layout, one of N on the 16-bit path. The rate is the
  //client's: what the link does not carry is lost, and counted
  wclocks = pc_decim_wide(&dc) ? dc.n : 2 * (div + 1);
  nch     = (uint8_t)((ch & 1) + (ch >> 1));

  if(dur)
    limit = ((uint64_t)dur * 200000 + wclocks - 1) / wclocks;

  stop_screen();
  settle();
  ss->ring_valid = 0;

  if(pc_hal_log_start(ch, fmt, div, &dc, limit)) { PROBLEM(FpgaError); return; }

  ss->acq_state = PC_ACQ_LOGGING;
  stream_on   = 1;
  stream_end  = 0;
  stream_sent = 0;
  stream_bpw  = (uint8_t)(nch * (fmt == FPGA_LOG_F_HIGH ? 1 : 2));

  gen·__·FNIRSI1013D_StreamInfo·init(&stream_info_pack);
  gen·__·FNIRSI1013D_StreamInfo·set_format(&stream_info_pack, (gen·__·FNIRSI1013D_StreamFormat)fmt);
  gen·__·FNIRSI1013D_StreamInfo·set_filter(&stream_info_pack, (gen·__·FNIRSI1013D_Filter)(dc.peak ? 4 : dc.k));
  gen·__·FNIRSI1013D_StreamInfo·set_fir(&stream_info_pack, (set & PC_DECIM_SET_FIR) != 0);
  stream_info_pack.word_interval = wclocks;

  {
    pc_capture now;

    memset(&now, 0, sizeof(now));
    now.decim       = pc_decim_status(&dc);
    now.decim_shift = pc_decim_shift_byte(&dc);
    now.decim_n     = dc.n;
    now.decim_scale = dc.scale_q24;

    for(i=0;i<2;i++)
    {
      if(!(ch & (1 << i)))
        continue;

      pc_hal_channel_read(i, &now.ch[i]);
      build_scaling(i ? &stream_info_pack.scaling2 : &stream_info_pack.scaling1, &now, i, 0);

      if(i) stream_info_pack.scaling2_some = true;
      else  stream_info_pack.scaling1_some = true;
    }
  }

  //All the channels taken are logic lines and a sample of each is a byte: the stream goes a bit in place of a byte
  stream_bits = (fmt == FPGA_LOG_F_LEGACY || fmt == FPGA_LOG_F_HIGH) && (!(ch & 1) || input_mode[0]) && (!(ch & 2) || input_mode[1]);

  if(stream_bits)
  {
    int k = 0, j;

    for(i=0;i<2;i++)
    {
      int on = (ch >> i) & 1;
      logic_scale s = scale_of(on ? (i ? &stream_info_pack.scaling2 : &stream_info_pack.scaling1)
                                  : (i ? &stream_info_pack.scaling1 : &stream_info_pack.scaling2), 1);

      //a line not taken has no bytes: it is set up all the same, by the other one's scale
      logic_line_start(&stream_lines[i], input_mode[i] ? input_mode[i] : 1, &s, fmt == FPGA_LOG_F_HIGH);

      for(j=0;on && j<(fmt == FPGA_LOG_F_HIGH ? 1 : 2);j++)
        stream_lane[k++] = (uint8_t)i;
    }
  }

  gen·__·FNIRSI1013D_StreamInfo·set_bits(&stream_info_pack, stream_bits);

  stream_info = 1;
  reply = R_STREAM_INFO;
}

//The stream's samples leave from the log ring itself, two chunks queued in turn
static void stream_service(void)
{
  pc_hw_log l;

  if(!stream_on || stream_info)
    return;

  for(;;)
  {
    stream_buf *s = &chunks[chunk_next];
    const uint8_t *data;
    uint64_t word;
    uint8_t flags;
    uint32_t n;

    if(s->busy)
      break;

    if(!s->held)
    {
      n = pc_hal_log_take(&data, STREAM_BYTES, &word, &flags);

      if(!n)
        break;

      gen·__·FNIRSI1013D_StreamData·init(&s->pack);
      s->pack.word        = (uint32_t)word;
      s->pack.data.values = (uint8_t *)data;                    //only read: given back once it has left
      s->pack.data.length = (int32_t)n;
      s->pack.data.size   = (int32_t)n;
      s->pack.data_some   = true;
      s->taken            = n;
      gen·__·FNIRSI1013D_StreamData·set_gap(&s->pack, (flags & (PC_LOG_CF_GAP | PC_LOG_CF_HOST)) != 0);

      //the chunk is packed where it lies: the ring's bytes are the reader's until given back
      if(stream_bits)
      {
        gen·__·FNIRSI1013D_StreamData·set_words(&s->pack, (uint16_t)(n / stream_bpw));
        n = logic_pack_stream(stream_lines, stream_lane, stream_bpw, (uint8_t *)data, n);
        s->pack.data.length = (int32_t)n;
        s->pack.data.size   = (int32_t)n;
      }

      stream_sent += n;
      s->held = 1;
    }

    if(!SEND(FNIRSI1013D_StreamData)(&s->pack, conn))
      return;

    s->held = 0;
    s->busy = 1;
    chunk_next ^= 1;
  }

  pc_hal_log_info(&l);

  if(l.state != FPGA_LOG_RUNNING)
  {
    if(ss->acq_state == PC_ACQ_LOGGING)
      ss->acq_state = PC_ACQ_IDLE;

    if(l.sent == l.produced && !stream_end_busy && !chunks[0].held && !chunks[1].held && !chunks[0].busy && !chunks[1].busy)
    {
      gen·__·FNIRSI1013D_StreamEnd·init(&stream_end_pack);
      stream_end_pack.words       = l.produced / (stream_bpw ? stream_bpw : 1);
      stream_end_pack.sent_bytes  = stream_sent;
      stream_end_pack.gaps        = l.gaps;
      stream_end_pack.duration_ms = l.ms;

      if(SEND(FNIRSI1013D_StreamEnd)(&stream_end_pack, conn))
      {
        stream_end_busy = 1;
        stream_on = 0;
        want &= ~(uint32_t)W_STREAM;                                //its form is not told after its end
      }
    }
  }
}

static void file_entry(uint32_t at, uint16_t number, uint32_t size)
{
  gen·__·FNIRSI1013D_FileEntry e = gen·__·FNIRSI1013D_FileEntry·new(0);

  gen·__·FNIRSI1013D_FileEntry·set_file(&e, number);
  gen·__·FNIRSI1013D_FileEntry·set_bytes(&e, size);
  file_list[at] = gen·__·FNIRSI1013D_FileEntry·to_u64(e);
}

static void do_list(uint16_t folder)
{
  uint32_t free_kb = 0;
  int n;

  if(files_busy) return;

  n = pc_hal_file_list(folder, FILES_MAX, &free_kb, file_entry);

  if(n == PC_FILE_NO_CARD) { PROBLEM(NoCard); return; }
  if(n < 0)                { PROBLEM(CardError); return; }

  gen·__·FNIRSI1013D_Files·init(&files_pack);
  gen·__·FNIRSI1013D_Files·set_folder(&files_pack, (gen·__·FNIRSI1013D_Folder)folder);
  files_pack.free_kb      = free_kb;
  files_pack.files.values = file_list;
  files_pack.files.length = FILES_MAX;
  files_pack.files.size   = n;
  files_pack.files_some   = true;
  reply = R_FILES;
}

static void do_read_file(const gen·__·FNIRSI1013D_ReadFile *v)
{
  uint16_t folder = (uint16_t)gen·__·FNIRSI1013D_ReadFile·folder(v), file = gen·__·FNIRSI1013D_ReadFile·file(v);
  uint32_t size = 0;
  int r = pc_hal_file_open(folder, file, &size);

  if(r == PC_FILE_NO_CARD)   { PROBLEM(NoCard); return; }
  if(r == PC_FILE_NOT_FOUND) { PROBLEM(NoSuchFile); return; }
  if(r)                      { PROBLEM(CardError); return; }

  file_left = size;
  gen·__·FNIRSI1013D_FileData·init(&file_pack);
  gen·__·FNIRSI1013D_FileData·set__folder(&file_pack, (gen·__·FNIRSI1013D_Folder)folder);
  gen·__·FNIRSI1013D_FileData·set__file(&file_pack, file);
  reply = R_FILE;
}

//The image goes to the card only as a whole, verified one: the check sum of the header, the eGON header the boot ROM
//wants, the place in front of the first partition. Every block is read back
static void do_firmware(uint32_t crc)
{
  uint32_t stage_cap, sum = 0, i, sectors, part, end, at;
  uint8_t *stage = pc_hal_sd_stage(&stage_cap);
  uint32_t word;

  if(image_wanted > image_cap || image_wanted != image_len) { PROBLEM(TooLarge); return; }
  if(image_len < 1024 || pc_crc32(image, image_len) != crc) { PROBLEM(BadImage); return; }
  if(memcmp(image + 4, "eGON.BT0", 8) != 0 || (image_len & 511)) { PROBLEM(BadImage); return; }

  for(i=0;i<image_len;i+=4)
  {
    memcpy(&word, image + i, 4);
    sum += i == 12 ? 0x5F0A6C39u : word;
  }

  memcpy(&word, image + 12, 4);

  if(sum != word) { PROBLEM(BadImage); return; }
  if(!pc_hal_sd_sectors()) { PROBLEM(NoCard); return; }

  sectors = image_len / 512;
  part    = pc_sd_part_start(stage);
  end     = pc_sd_write_end(part);

  if(!end || PC_ID_SECTOR + sectors > end) { PROBLEM(CardFull); return; }

  for(at=0;at<sectors;)
  {
    uint32_t n = sectors - at;

    if(n > stage_cap / 512)
      n = stage_cap / 512;

    if(pc_hal_sd_write(PC_ID_SECTOR + at, n, image + at * 512) ||
       pc_hal_sd_read(PC_ID_SECTOR + at, n, stage) ||
       memcmp(stage, image + at * 512, n * 512))
    {
      pc_ident_invalidate();
      PROBLEM(CardError);
      return;
    }

    at += n;
  }

  pc_ident_invalidate();
  DONE(UpdateFirmware, 0);
}

static void do_report(void)
{
  if(report_busy) return;

  report_len = pc_report_build(ss, report_ws, sizeof(report_ws));
  gen·__·FNIRSI1013D_Report·init(&report_pack);
  reply = R_REPORT;
}

static void execute(const command *q)
{
  switch(q->kind)
  {
    case C_GET_STATE:
      want |= W_INFO | W_SETTINGS | W_SUB | W_HEALTH;

      //A client that asks may have joined after the stream started: it can read the chunks only with their form
      if(stream_on)
        want |= W_STREAM;
      break;
    case C_CHANNEL:      do_channel(&q->u.channel); break;
    case C_HORIZONTAL:   do_horizontal(&q->u.horizontal); break;
    case C_TRIGGER:      do_trigger(&q->u.trigger); break;
    case C_SEQUENCE:     do_sequence(&q->u.sequence); break;
    case C_GENERATOR:    do_generator(&q->u.generator); break;
    case C_COUNTERSET:   do_counterset(&q->u.counter); break;
    case C_PANEL:        do_panel(&q->u.panel); break;
    case C_SUBSCRIPTION: do_subscription(&q->u.subscription); break;
    case C_ARM:          do_arm(); break;
    case C_STOP:         do_stop(); break;
    case C_STREAM:       do_stream(&q->u.stream); break;
    case C_LIST:         do_list(q->u.number); break;
    case C_READ_FILE:    do_read_file(&q->u.read); break;
    case C_FIRMWARE:     do_firmware(q->u.crc); break;
    case C_REPORT:       do_report(); break;

    case C_FORCE:
      if(ss->acq_state != PC_ACQ_ARMED || ss->cap_next.seq_mode) { PROBLEM(WrongState); break; }

      pc_hal_force();
      DONE(Force, 0);
      break;

    case C_AUTOSET:
      if(capture_running() || stream_on) { PROBLEM(WrongState); break; }

      {
        int r = pc_hal_ui_autoset();

        //It ran for seconds inside this poll: the watch for an open menu must not count that
        ss->last_main_ms = pc_hal_ms();
        ss->ui_busy = 0;

        if(r) { PROBLEM(WrongState); break; }
      }

      ss->tb_raw = 0;
      DONE(AutoSet, 0);
      break;

    case C_READ_SEGMENT:
      if(!ss->capture_id || !ss->ring_valid || !ss->cap.seq_mode || ss->cap.origin != PC_ORIGIN_HOST || host_frame)
      {
        PROBLEM(WrongState);
        break;
      }

      if(q->u.number >= (ss->cap.seq_mode == PC_SEQ_SEGMENTS ? segment_slots(&ss->cap) : ss->cap.seq_count))
      {
        PROBLEM(BadArgument);
        break;
      }

      host_segment = q->u.number;
      host_frame   = 1;
      break;

    case C_SAVE:
    {
      uint32_t number = 0;
      int r = pc_hal_save(q->u.number, &number);

      if(r == PC_FILE_NO_CARD) { PROBLEM(NoCard); break; }
      if(r == PC_FILE_FULL)    { PROBLEM(CardFull); break; }
      if(r)                    { PROBLEM(CardError); break; }

      if(q->u.number) DONE(SaveWaveform, number);
      else            DONE(SavePicture, number);
      break;
    }

    case C_DELETE:
    {
      uint16_t folder = (uint16_t)gen·__·FNIRSI1013D_DeleteFile·folder(&q->u.remove);
      uint16_t file = gen·__·FNIRSI1013D_DeleteFile·file(&q->u.remove);
      int r = pc_hal_file_delete(folder, file);

      if(r == PC_FILE_NO_CARD)        { PROBLEM(NoCard); break; }
      if(r == PC_FILE_NOT_FOUND)      { PROBLEM(NoSuchFile); break; }
      if(r)                           { PROBLEM(CardError); break; }

      DONE(DeleteFile, file);
      break;
    }

    case C_SCREEN:
      if(screen_busy) break;

      gen·__·FNIRSI1013D_Screen·init(&screen_pack);
      reply = R_SCREEN;
      break;

    case C_CLOCK:
      if(pc_hal_clock_set(gen·__·FNIRSI1013D_SetClock·year(&q->u.clock), gen·__·FNIRSI1013D_SetClock·month(&q->u.clock),
                          gen·__·FNIRSI1013D_SetClock·day(&q->u.clock), gen·__·FNIRSI1013D_SetClock·hour(&q->u.clock),
                          gen·__·FNIRSI1013D_SetClock·minute(&q->u.clock)))
      {
        PROBLEM(BadArgument);
        break;
      }

      DONE(SetClock, 0);
      break;

    case C_SETTINGS_SAVE:
      if(pc_hal_settings_save()) { PROBLEM(CardError); break; }

      DONE(SaveSettings, 0);
      break;

    case C_SETTINGS_RESET:
      if(capture_running() || stream_on) { PROBLEM(WrongState); break; }

      pc_hal_settings_reset();
      ss->tb_raw = 0;
      DONE(ResetSettings, 0);
      break;

    case C_RESTART:
      DONE(Restart, 0);
      restart_wanted = 1;
      break;

    case C_FEL:
      DONE(EnterFel, 0);
      restart_wanted = 2;
      break;
  }
}

//A command that only reads: a menu on the screen may stay open over it
static int reads_only(uint8_t kind) { return kind == C_GET_STATE || kind == C_SCREEN; }

static void execute_queue(int modal)
{
  while(reply == R_NONE && q_in != q_out)
  {
    const command *q = &queue[q_out & (COMMANDS - 1)];

    if(modal && !reads_only(q->kind))
      break;

    //A FileData is read off the card while it leaves, and the card has one file open for the client: another read or a
    //delete waits for it
    if(file_busy && (q->kind == C_READ_FILE || q->kind == C_DELETE))
      break;

    execute(q);
    q_out++;
  }
}

//----------------------------------------------------------------------------------------------------------------------------------
// The live picture of the slow time bases. A capture of the FPGA is sent when its record is whole, seconds after the
// signal at 200 ms/div. While the client watches and a record takes LIVE_FROM_CLOCKS or more, the samples come off the
// stream instead, and every LIVE_EVERY_MS the newest of them go as a Frame. The trigger is then found here ( live.c ):
// the edge alone, so the other trigger types, hold-off, Single, the sequencer and EXT stay with the FPGA's captures.

#define LIVE_FROM_CLOCKS  20000000u          //clocks of 5 ns: 100 ms
#define LIVE_EVERY_MS     50u
#define LIVE_RETRY_MS     1000u

//What the stream is started for: another one of these, and it starts anew
typedef struct { uint32_t divider; uint8_t channels, format, filter, range[2], coupling[2]; int16_t offset[2]; } live_setup;

static struct
{
  live_setup setup;
  uint64_t next;        //the word counter after the last taken
  uint64_t run;         //words taken without a gap before it
  uint64_t shown;       //the sample of the last trigger sent, counted from the stream's start
  uint32_t end;         //where the word `next` lies in the ring
  uint32_t sent_ms, failed_ms;
  uint8_t  on, bpw, failed;
} live;

static void live_stop(void)
{
  if(!live.on)
    return;

  live.on = 0;
  pc_hal_live_stop();
}

//Whether the captures are to be live now, and how
static int live_wanted(live_setup *s, pc_hw_trigger *t, pc_decim_cfg *dc)
{
  pc_hw_trig_ext x;
  pc_hw_channel c;
  pc_hw_ui u;
  uint8_t set;
  int ch;

  //host_frame, screen_frame: a Frame of the last capture is still to be read from the ring the stream would write over
  if(!conn || !sub_frames || !screen_off || stream_on || ss->var.mismatch || capture_running() || host_frame || screen_frame ||
     ss->seq.mode != PC_SEQ_OFF || !pc_hal_live_allowed())
    return 0;

  pc_hal_ui_read(&u);
  pc_hal_trigger_read(t);
  pc_hal_trig_ext_read(&x);

  if(!u.run || u.long_mode || t->ui_mode == 1 || t->source > 1 || x.type != PC_TRG_T_EDGE || x.holdoff)
    return 0;

  memset(s, 0, sizeof(*s));
  s->divider = pc_hal_divider_now();
  set = pc_hal_decim_setting();
  pc_decim_config(set & 3, set & (PC_DECIM_SET_FIR | PC_DECIM_SET_PEAK), s->divider, t->total, pc_decim_has(), dc);

  if((uint64_t)t->total * (pc_decim_wide(dc) ? dc->n : s->divider + 1) < LIVE_FROM_CLOCKS)
    return 0;

  s->format = dc->peak ? FPGA_LOG_F_PEAK : pc_decim_wide(dc) ? FPGA_LOG_F_16 : FPGA_LOG_F_LEGACY;
  s->filter = set;

  for(ch=0;ch<2;ch++)
  {
    pc_hal_channel_read(ch, &c);

    if(c.enable)
      s->channels |= (uint8_t)(1 << ch);

    s->range[ch]    = c.range;
    s->coupling[ch] = c.coupling;
    s->offset[ch]   = c.dcoffset;
  }

  if(!s->channels)
    return 0;

  s->channels |= (uint8_t)(1 << t->source);    //the trigger's channel is taken even when it is not shown
  return 1;
}

static void live_take(void)
{
  const uint8_t *data, *ring;
  uint32_t size, n;
  uint64_t word;
  uint8_t flags;
  int k;

  ring = pc_hal_live_ring(&size);

  for(k=0;k<4 && (n = pc_hal_live_take(&data, &word, &flags));k++)
  {
    if((flags & PC_LOG_CF_GAP) || word != live.next)
      live.run = 0;

    live.run += n / live.bpw;
    live.next = word + n / live.bpw;
    live.end  = (uint32_t)(data - ring) + n;
    pc_hal_live_give(n);
  }
}

//A Frame of the newest samples. 0: nothing to send now
static int live_frame(const pc_hw_trigger *t)
{
  static pc_capture cap;
  static gen·__·FNIRSI1013D_Scaling scaling;
  frame_buf *f = !frames[0].busy ? &frames[0] : !frames[1].busy ? &frames[1] : 0;
  int wide = live.setup.format != FPGA_LOG_F_LEGACY, ch;
  uint32_t spw = wide ? 1 : 2, width = wide ? 2 : 1;          //samples of a word, bytes of a sample
  uint32_t total = t->total, pre = t->pretrigger, post, have, first = 0, n, size, from;
  uint8_t layout = (uint8_t)(!wide ? 0 : live.setup.format == FPGA_LOG_F_PEAK ? 2 : 1), lines = 0;
  uint64_t start, at_sample = 0;
  int triggered = 0;
  live_line line[2];

  if(total > FRAME_BYTES / width)
    total = FRAME_BYTES / width;

  if(pre > total)
    pre = total;

  post = total - pre;

  //The window: up to two records of the newest samples, the older of them for the search of a trigger
  have = (live.run * spw < 2 * total ? (uint32_t)live.run * spw : 2 * total) & ~1u;

  if(!f || have < 80 || (have < total && t->ui_mode != 0))    //normal waits for a whole record
    return 0;

  pc_capture_latch(ss, &cap, PC_ORIGIN_UI_RUN, pre, total);
  start = live.next * spw - have;

  for(ch=0;ch<2;ch++)
  {
    live_line *l = &line[ch];

    build_scaling(&scaling, &cap, ch, 0);
    l->ring = pc_hal_live_ring(&size);
    l->mask = size - 1;
    l->at   = live.end - have / spw * live.bpw;
    l->bpw  = live.bpw;
    l->lane = (uint8_t)(live.setup.channels == 3 ? 2 * ch : 0);
    l->wide = (uint8_t)wide;
    l->peak = layout == 2;
    l->gain_q24[0] = gen·__·FNIRSI1013D_AdcCore·gain(&scaling.even);
    l->off_q16[0]  = gen·__·FNIRSI1013D_AdcCore·offset(&scaling.even);
    l->gain_q24[1] = gen·__·FNIRSI1013D_AdcCore·gain(&scaling.odd);
    l->off_q16[1]  = gen·__·FNIRSI1013D_AdcCore·offset(&scaling.odd);
  }

  if(have >= total)
  {
    int32_t at;

    //A trigger with its whole record behind and before it, no older than a record
    from = have - post > total ? have - post - total : 0;

    if(from < pre)
      from = pre;

    at = live_find(&line[t->source], have - post + 1, from, cap.level, cap.edge != 0);
    n  = total;

    if(at >= 0)
    {
      at_sample = start + (uint32_t)at;

      if(t->ui_mode == 2 && at_sample <= live.shown)           //normal: every event once
        return 0;

      first     = ((uint32_t)at - pre) & ~1u;
      triggered = 1;
    }
    else if(t->ui_mode != 0)
      return 0;
    else
      first = have - total;                                     //auto: the newest samples as they are
  }
  else
  {
    //The record is filling: what there is, the trigger point as far from its right end as it will be
    n   = have;
    pre = have > post ? have - post : 0;
  }

  cap.capture_id = ++ss->capture_id;
  cap.total      = n;
  cap.pretrigger = pre;
  cap.flags      = (uint8_t)triggered;

  gen·__·FNIRSI1013D_Frame·init(&f->pack);
  build_capture(&f->pack.capture, &cap);
  f->pack.capture_some = true;
  gen·__·FNIRSI1013D_Frame·set__layout(&f->pack, (gen·__·FNIRSI1013D_Layout)layout);

  for(ch=0;ch<2;ch++)
  {
    if(!cap.ch[ch].enable || !(live.setup.channels & (1 << ch)))
      continue;

    live_copy(&line[ch], first, n, ch ? f->ch2 : f->ch1);
    cap.ch[ch].overload = (uint8_t)live_clipped(&line[ch], first, n);
    frame_channel(f, &cap, ch, layout, n * width, 0, &lines);
  }

  gen·__·FNIRSI1013D_Frame·set__lines(&f->pack, lines);

  if(!SEND(FNIRSI1013D_Frame)(&f->pack, cap.capture_id, conn))
    return 0;

  f->busy = 1;

  if(triggered)
    live.shown = at_sample;

  return 1;
}

//Every pass of the main loop: the stream started, restarted or stopped, its words taken, a Frame now and then
static void live_service(uint32_t now)
{
  live_setup s;
  pc_hw_trigger t;
  pc_decim_cfg dc;

  if(!live_wanted(&s, &t, &dc))
  {
    live_stop();
    return;
  }

  if(!live.on || !pc_hal_live_running() || memcmp(&s, &live.setup, sizeof(s)))
  {
    live_stop();

    if(live.failed && now - live.failed_ms < LIVE_RETRY_MS)
      return;

    settle();
    live.failed = 0;

    if(pc_hal_live_start(s.channels, s.format, s.divider, &dc))
    {
      live.failed    = 1;
      live.failed_ms = now;
      return;
    }

    live.setup = s;
    live.bpw   = (uint8_t)(2 * ((s.channels & 1) + (s.channels >> 1)));    //two bytes a channel in all three formats
    live.next  = live.run = live.shown = 0;
    live.end   = 0;
    live.on    = 1;
    ss->ring_valid = 0;                        //the stream writes over the last capture
  }

  live_take();

  if(now - live.sent_ms >= LIVE_EVERY_MS && live_frame(&t))
    live.sent_ms = now;
}

//----------------------------------------------------------------------------------------------------------------------------------
// Sending

#define OFFER(bit, busy, build, call)            \
  if((want & (bit)) && !(busy))                  \
  {                                              \
    build;                                       \
    if(!(call)) return;                          \
    want &= ~(uint32_t)(bit);                    \
  }

static void send_reply(void)
{
  switch(reply)
  {
    case R_DONE:
      if(!SEND(FNIRSI1013D_Done)(gen·__·FNIRSI1013D_Done·from_u64(reply_value), conn)) return;
      break;

    case R_PROBLEM:
      if(!SEND(FNIRSI1013D_Problem)(gen·__·FNIRSI1013D_Problem·new((gen·__·FNIRSI1013D_Problem_Code)reply_value), conn)) return;
      break;

    case R_FILES:
      if(!SEND(FNIRSI1013D_Files)(&files_pack, conn)) return;
      files_busy = 1;
      break;

    case R_FILE:
      if(!SEND(FNIRSI1013D_FileData)(&file_pack, conn)) return;
      file_busy = 1;
      break;

    case R_SCREEN:
      if(!SEND(FNIRSI1013D_Screen)(&screen_pack, conn)) return;
      screen_busy = 1;
      break;

    case R_REPORT:
      if(!SEND(FNIRSI1013D_Report)(&report_pack, conn)) return;
      report_busy = 1;
      break;

    case R_STREAM_INFO:
      if(!SEND(FNIRSI1013D_StreamInfo)(&stream_info_pack, conn)) return;
      stream_info_busy = 1;
      stream_info = 0;
      break;

    default:
      return;
  }

  reply = R_NONE;
}

static void send_pending(void)
{
  int i;

  send_reply();

  if(aborted)
  {
    if(!SEND(FNIRSI1013D_Problem)(gen·__·FNIRSI1013D_Problem·new(gen·__·FNIRSI1013D_Problem_Code·Busy), conn))
      return;

    aborted = 0;
  }

  if(host_frame)
  {
    //The screen armed again before the record left: the client is told
    if(!ss->ring_valid)
    {
      host_frame = 0;
      aborted    = 1;
    }
    else if(send_frame(host_segment))
      host_frame = 0;
  }

  if(screen_frame)
  {
    if(!ss->ring_valid || send_frame(0))
      screen_frame = 0;
  }

  OFFER(W_SEGMENTS, segments_busy, build_segments(), SEND(FNIRSI1013D_Segments)(&segments_pack, conn) && (segments_busy = 1))
  OFFER(W_INFO, info_busy, (build_info(&info_pack), info_last = info_pack),
        SEND(FNIRSI1013D_Info)(&info_pack, conn) && (info_busy = 1))

  for(i=0;i<2;i++)
  {
    uint32_t bit = i ? W_CH2 : W_CH1;

    if(want & bit)
    {
      gen·__·FNIRSI1013D_Channel v = build_channel(i);

      if(!SEND(FNIRSI1013D_Channel)(v, conn)) return;

      ch_last[i] = (uint32_t)gen·__·FNIRSI1013D_Channel·to_u64(v);
      want &= ~bit;
    }
  }

  if(want & W_HORIZONTAL)
  {
    gen·__·FNIRSI1013D_Horizontal v = build_horizontal();

    if(!SEND(FNIRSI1013D_Horizontal)(v, conn)) return;

    horizontal_last = (uint32_t)gen·__·FNIRSI1013D_Horizontal·to_u64(v);
    want &= ~(uint32_t)W_HORIZONTAL;
  }

  OFFER(W_TRIGGER, trigger_busy, (build_trigger(&trigger_pack), trigger_last = trigger_pack),
        SEND(FNIRSI1013D_Trigger)(&trigger_pack, conn) && (trigger_busy = 1))
  OFFER(W_SEQUENCE, sequence_busy, (build_sequence(&sequence_pack), sequence_last = sequence_pack),
        SEND(FNIRSI1013D_Sequence)(&sequence_pack, conn) && (sequence_busy = 1))

  if(want & W_GENERATOR)
  {
    uint64_t actual;
    gen·__·FNIRSI1013D_Generator v = build_generator(&actual);

    if(!SEND(FNIRSI1013D_Generator)(v, actual, conn)) return;

    generator_last = gen·__·FNIRSI1013D_Generator·to_u64(v);
    want &= ~(uint32_t)W_GENERATOR;
  }

  if(want & W_COUNTERSET)
  {
    gen·__·FNIRSI1013D_CounterSetup v = build_counterset();

    if(!SEND(FNIRSI1013D_CounterSetup)(v, conn)) return;

    counterset_last = (uint32_t)gen·__·FNIRSI1013D_CounterSetup·to_u64(v);
    want &= ~(uint32_t)W_COUNTERSET;
  }

  if(want & W_PANEL)
  {
    gen·__·FNIRSI1013D_Panel v = build_panel();

    if(!SEND(FNIRSI1013D_Panel)(v, conn)) return;

    panel_last = (uint32_t)gen·__·FNIRSI1013D_Panel·to_u64(v);
    want &= ~(uint32_t)W_PANEL;
  }

  //The same pack as at the start of the stream: its form does not change while it runs. After the Channel groups, so a
  //client that drops a scaling on a channel's change has it again
  OFFER(W_STREAM, stream_info_busy, (void)0,
        SEND(FNIRSI1013D_StreamInfo)(&stream_info_pack, conn) && (stream_info_busy = 1))

  if(want & W_SUB)
  {
    if(!SEND(FNIRSI1013D_Subscription)(build_subscription(), conn)) return;

    want &= ~(uint32_t)W_SUB;
  }

  OFFER(W_HEALTH, health_busy, (build_health(&health_pack), health_last = health_pack),
        SEND(FNIRSI1013D_Health)(&health_pack, conn) && (health_busy = 1))

  if((want & W_COUNTER) && !counter_busy)
  {
    pc_hw_counter c;

    pc_hal_counter_read(&c);
    build_counter(&counter_pack, &c);

    if(!SEND(FNIRSI1013D_Counter)(&counter_pack, conn)) return;

    counter_busy = 1;
    want &= ~(uint32_t)W_COUNTER;
  }
}

//What a subscriber has not been told yet. Each group is compared with what was last sent
static void watch(uint32_t now)
{
  int i;

  if(sub_settings && now - watch_ms >= 50)
  {
    static gen·__·FNIRSI1013D_Info info_now;
    static gen·__·FNIRSI1013D_Trigger trigger_now;
    static gen·__·FNIRSI1013D_Sequence sequence_now;
    uint64_t actual;

    watch_ms = now;

    for(i=0;i<2;i++)
      if((uint32_t)gen·__·FNIRSI1013D_Channel·to_u64(build_channel(i)) != ch_last[i])
        want |= i ? W_CH2 : W_CH1;

    if((uint32_t)gen·__·FNIRSI1013D_Horizontal·to_u64(build_horizontal()) != horizontal_last) want |= W_HORIZONTAL;
    if(gen·__·FNIRSI1013D_Generator·to_u64(build_generator(&actual)) != generator_last)       want |= W_GENERATOR;
    if((uint32_t)gen·__·FNIRSI1013D_CounterSetup·to_u64(build_counterset()) != counterset_last) want |= W_COUNTERSET;
    if((uint32_t)gen·__·FNIRSI1013D_Panel·to_u64(build_panel()) != panel_last)                want |= W_PANEL;

    build_trigger(&trigger_now);
    build_sequence(&sequence_now);
    build_info(&info_now);

    if(memcmp(&trigger_now, &trigger_last, sizeof(trigger_now)))    want |= W_TRIGGER;
    if(memcmp(&sequence_now, &sequence_last, sizeof(sequence_now))) want |= W_SEQUENCE;
    if(memcmp(&info_now, &info_last, sizeof(info_now)))             want |= W_INFO;
  }

  if(sub_health && now - health_ms >= 1000)
  {
    static gen·__·FNIRSI1013D_Health h;

    health_ms = now;
    build_health(&h);
    h.uptime_s = health_last.uptime_s;

    if(memcmp(&h, &health_last, sizeof(h)))
      want |= W_HEALTH;
  }

  if(sub_counter && now - counter_ms >= 20)
  {
    pc_hw_counter c;

    counter_ms = now;
    pc_hal_counter_read(&c);

    if(c.held && (!counter_sent || counter_sent_seq != c.seq))
    {
      counter_sent     = 1;
      counter_sent_seq = c.seq;
      want |= W_COUNTER;
    }
  }
}

//Bytes out: the staging buffer of the transport is filled as soon as it is free. A session starts with the id of the
//link, LEAD_MS after DTR, sent from the main context only ( may_start )
static void pump(int may_start)
{
  uint32_t cap;
  uint8_t *tx;
  int n, at = 0;

  if(session == S_IDLE || session == S_ENDED || pc_hal_tx_busy())
    return;

  if(session == S_LEAD && (!may_start || pc_hal_ms() - lead_ms < LEAD_MS))
    return;

  tx = pc_hal_tx_buffer(&cap);

  if(session == S_LEAD)
  {
    tx[0]   = gen·FNIRSI1013DLink·Connection·MUX_ID;
    at      = 1;
    session = S_RUN;
  }

  n = (int)adhoc·BytesSrc·read(source, tx + at, cap - at);

  if(n < 0)
    n = 0;

  if(at + n > 0)
  {
    pc_hal_tx_submit((uint32_t)(at + n));
    sent_ms = pc_hal_ms();
    ss->responses++;
  }
}

//Bytes in, while the queue has room for every command they can hold. They are parsed where the transport received them
static void receive(void)
{
  const uint8_t *rx;
  uint32_t room;

  while((room = COMMANDS - (q_in - q_out)) >= READ_CHUNK)
  {
    uint32_t n = pc_hal_rx_lend(&rx, room);

    if(!n)
      break;

    if(session == S_IDLE || session == S_ENDED)
      continue;                                                     //no session takes it

    if(!adhoc·BytesDst·on_bytes(sink, rx, n))
    {
      end_session();                                                //the stream is broken
      break;
    }
  }
}

//----------------------------------------------------------------------------------------------------------------------------------
// The session

void pc_session_init(pc_session *s)
{
  memset(s, 0, sizeof(*s));
  ss = s;
  s->sd_stage = pc_hal_sd_stage(&s->sd_stage_cap);
  pc_variant_init(pc_hal_fpga_version(), &s->var);
  pc_variant_core_order(&s->var);
  s->acq_state    = PC_ACQ_IDLE;
  s->last_main_ms = pc_hal_ms();
  s->init_ms      = s->last_main_ms;
  s->settings_fp  = pc_hal_settings_fingerprint();

  image = pc_hal_image_buffer(&image_cap);
  wire_handlers();
  open_session();
}

void pc_poll(pc_session *s, int ctx)
{
  uint32_t now, events;

  //Never nest ( the UI hooks and pc_ui_service hold in_poll too )
  if(s->in_poll)
  {
    if(ctx == PC_CTX_ISR)
      s->isr_skipped++;

    return;
  }

  s->in_poll = 1;
  now = pc_hal_ms();

  //The timer interrupt only keeps the bytes moving and, over an open menu, notices that the client said something. The
  //card is not read from it: the screen may be in the middle of a transfer of its own
  if(ctx == PC_CTX_ISR)
  {
    if(!file_busy)
      pump(0);                                  //a session starts in the main loop only, after the events

    if(now - s->last_main_ms >= PC_MODAL_MS)
    {
      s->ui_busy = 1;
      (void)pc_hal_rx_lend(0, 0);             //takes a packet whose interrupt was lost

      if(pc_hal_rx_pending() && !s->modal_req)
      {
        s->modal_req = 1;
        s->modal_ms  = now;
      }
    }

    s->in_poll = 0;
    return;
  }

  //A transfer that makes no progress ( the client gone, the port closed without a word ) ends the session: what is half
  //sent cannot be continued
  if(pc_hal_tx_pump() && pc_hal_tx_idle_ms() >= PC_TX_STALL_MS)
  {
    pc_hal_tx_abort();
    s->tx_aborts++;
    end_session();
  }

  events = pc_hal_link_take_events();

  if(events & (PC_LINK_RESET | PC_LINK_DTR_DOWN | PC_LINK_DTR_UP))
  {
    close_session();
    open_session();
  }
  else if(events & PC_LINK_LOST)
    end_session();

  //A session starts when the host raises DTR. What came before is not for its parser
  if(session == S_IDLE && pc_hal_dtr())
  {
    const uint8_t *rx;

    while(pc_hal_rx_lend(&rx, UINT32_MAX))
      ;

    session = S_LEAD;
    lead_ms = now;
  }

  if(ctx == PC_CTX_MAIN)
  {
    uint32_t pass = now - s->last_main_ms;
    pc_hw_ui u;

    if(s->main_polls == 0)
    {
      s->first_poll_ms = pass;
      s->first_poll_at = now;
    }
    else if(s->main_polls == 1)
      s->first_pass_ms = pass;

    if(s->main_polls++)
    {
      s->pass_ms = pass > 0xFFFF ? 0xFFFF : (uint16_t)pass;

      if(s->pass_ms > s->pass_max_ms)
        s->pass_max_ms = s->pass_ms;
    }

    s->last_main_ms = now;
    s->ui_busy   = 0;
    s->yield_req = 0;
    s->modal_req = 0;
    pc_settings_track(s);

    //The roll mode's stream writes the capture ring while the screen rolls
    pc_hal_ui_read(&u);

    if(u.long_mode && u.run)
      s->ring_valid = 0;

    if(!s->var.mismatch)
      s->ext_flags = pc_hal_ext_status() & 0x07;

    pc_acq_service(s);
  }
  else if(now - s->last_main_ms >= PC_MODAL_MS)
    s->ui_busy = 1;

  receive();

  if(ctx == PC_CTX_MAIN)
  {
    execute_queue(0);
    watch(now);
    send_pending();
    stream_service();
    live_service(now);
    screen_rule();
  }
  else if(ctx == PC_CTX_MODAL)
  {
    s->modal_req = 0;
    execute_queue(1);
    send_pending();
  }

  //A command that waits while a menu is open: a reading one is answered between the menu's turns, any other closes it
  if(ctx != PC_CTX_MAIN && s->ui_busy && q_in != q_out && !reads_only(queue[q_out & (COMMANDS - 1)].kind))
  {
    if(!s->yield_req)
    {
      s->yield_req = 1;
      s->yield_ms  = now;
      s->yields++;
    }
  }

  //The pulse keeps a client that expects one from taking a silent line for dead
  if(pulse_ms && now - sent_ms >= (pulse_ms > PULSE_MS_MIN ? pulse_ms : PULSE_MS_MIN))
  {
    conn->transmitter.pulse = true;
    sent_ms = now;
  }

  if(!file_busy || ctx != PC_CTX_BUSY)
    pump(1);

  s->in_poll = 0;

  //Restart and FEL wait for their Done to have left
  if(ctx == PC_CTX_MAIN && restart_wanted && reply == R_NONE && !pc_hal_tx_busy())
  {
    uint8_t how = restart_wanted;

    restart_wanted = 0;

    if(how == 1)
      pc_hal_reboot();
    else
      pc_hal_enter_fel();
  }
}
