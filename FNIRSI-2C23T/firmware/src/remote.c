// The protocol session on the instrument side ( common/protocol/AdHocScope.cs, connection FNIRSI2C23TLink ), see
// remote.h.
//
// One client at a time, over the CDC port, while the host holds it open ( DTR ). The port carries a plain stream: a
// session starts when the host raises DTR; LEAD_MS later the instrument sends one byte, the id of the link, and from
// then on packs follow back to back, both ways, with nothing around them. The host cannot resynchronize, so input the
// parser rejects ends the session: nothing more is sent and what arrives is ignored until the host drops DTR. Commands
// are applied as they arrive; what changed is found by comparing with what the client was last told, whoever changed
// it. A pack sent by reference is not touched until it has left ( the sent_ handlers ).
//
// The drive ( capture files ) and a new firmware go through usb_msc.c. The drive is taken in the handlers of the
// packs and in remote_work, where the USB interrupt is on, never in remote_poll.
#include "remote.h"

#include <string.h>

#include "board.h"
#include "gen/FNIRSI2C23TLink/Actor0.h"
#include "gen/FNIRSI2C23TLink/Connection.h"
#include "lib/adhoc/connection/receiver/receiver.h"
#include "lib/adhoc/connection/transmitter/transmitter.h"
#include "lib/adhoc/connection/transmitter/tx_stream.h"
#include "remote_ui.h"
#include "usb_msc.h"

enum {
    CHECK_MS = 20,          // how often the settings are compared with what the client has
    FRAME_HOLD_MS = 100,    // the longest a capture waits for a Frame to leave: a stalled host does not freeze the screen
    APPLY_AFTER_MS = 300,   // from Done of a new firmware to its installation: the answer leaves meanwhile
    FILE_CHUNK = 512,       // of a capture file read ahead of the transmitter
    LEAD_MS = 50,           // from DTR to the id of the link: the host empties its buffers meanwhile
};

// ---------------------------------------------------------------- the connection

static gen·FNIRSI2C23TLink·Connection *conn;
static adhoc·BytesDst sink;     // received bytes go here
static adhoc·BytesSrc source;   // bytes to send come from here
static gen·FNIRSI2C23TLink·Receiver rx_host;
static adhoc·connection·receiver·Receiver rx_stream;
static adhoc·connection·transmitter·Transmitter tx_stream;
static bool broken;             // the session is over, the port stays silent until DTR drops
static bool lead;               // the session still owes its first byte, the id of the link
static uint32_t opened_ms;      // when the session opened: the id follows LEAD_MS later
// The bytes are taken from the serializer here, some packets at once, so that a packet is short only when nothing more
// is to be sent.
static uint8_t stage[512];
static uint16_t stage_at, stage_len;
static uint8_t registered;
static uint32_t pulse_ms;       // a line silent for so long carries Pulse_
static volatile uint32_t sent_ms;

// The connection sees the port as its External. It is static: no reference counts, and nothing to wake - the USB
// interrupt pulls.
static void ext_retain(void *ctx) { (void)ctx; }
static void ext_release(void *ctx) { (void)ctx; }
static adhoc·Connection·External·Weak ext_downgrade(void *ctx);
static adhoc·Connection·External ext_upgrade(void *ctx);
static bool ext_is_open(void *ctx) { (void)ctx; return conn != 0 && !broken; }
static void ext_wake(void *ctx) { (void)ctx; }
static int32_t ext_timeout(void *ctx) { (void)ctx; return 0; }
static void ext_set_timeout(void *ctx, int32_t ms) { (void)ctx; if (ms < 0) broken = true; }
static void ext_abort(void *ctx) { (void)ctx; broken = true; }
static void ext_pulse(void *ctx, int64_t ms) { (void)ctx; pulse_ms = (uint32_t)ms; }

static const adhoc·Connection·External·Vtbl ext_vtbl = {
    .retain = ext_retain, .release = ext_release, .downgrade = ext_downgrade, .upgrade = ext_upgrade,
    .weak_release = ext_release, .is_open = ext_is_open, .wake_transmit = ext_wake,
    .receive_timeout = ext_timeout, .set_receive_timeout = ext_set_timeout,
    .transmit_timeout = ext_timeout, .set_transmit_timeout = ext_set_timeout, .abort = ext_abort,
    .pulse = ext_pulse,
};
static adhoc·Connection·External·Weak ext_downgrade(void *ctx) { return (adhoc·Connection·External·Weak){&ext_vtbl, ctx}; }
static adhoc·Connection·External ext_upgrade(void *ctx) { return (adhoc·Connection·External){&ext_vtbl, ctx}; }

// The connection a capture file is written with: it talks to no one and leaves the session alone.
static void file_nothing(void *ctx) { (void)ctx; }
static bool file_is_open(void *ctx) { (void)ctx; return true; }
static void file_set_timeout(void *ctx, int32_t ms) { (void)ctx; (void)ms; }
static void file_pulse(void *ctx, int64_t ms) { (void)ctx; (void)ms; }
static adhoc·Connection·External·Weak file_downgrade(void *ctx);
static adhoc·Connection·External file_upgrade(void *ctx);

static const adhoc·Connection·External·Vtbl file_vtbl = {
    .retain = file_nothing, .release = file_nothing, .downgrade = file_downgrade, .upgrade = file_upgrade,
    .weak_release = file_nothing, .is_open = file_is_open, .wake_transmit = file_nothing,
    .receive_timeout = ext_timeout, .set_receive_timeout = file_set_timeout,
    .transmit_timeout = ext_timeout, .set_transmit_timeout = file_set_timeout, .abort = file_nothing,
    .pulse = file_pulse,
};
static adhoc·Connection·External·Weak file_downgrade(void *ctx) { return (adhoc·Connection·External·Weak){&file_vtbl, ctx}; }
static adhoc·Connection·External file_upgrade(void *ctx) { return (adhoc·Connection·External){&file_vtbl, ctx}; }

// ---------------------------------------------------------------- what is owed to the client

enum {
    W_INFO = 1u << 0, W_HEALTH = 1u << 1, W_HORIZONTAL = 1u << 2, W_CH1 = 1u << 3, W_CH2 = 1u << 4,
    W_TRIGGER = 1u << 5, W_GENERATOR = 1u << 6, W_METER = 1u << 7, W_PANEL = 1u << 8, W_UPDATE = 1u << 9,
    W_SUBSCRIPTION = 1u << 10, W_CAPTURES = 1u << 11,
    W_SETTINGS = W_HORIZONTAL | W_CH1 | W_CH2 | W_TRIGGER | W_GENERATOR | W_METER | W_PANEL,
    W_STATE = W_INFO | W_HEALTH | W_SETTINGS | W_UPDATE | W_SUBSCRIPTION,
};
static uint32_t want;

// ScreenshotSaved ( 0 ), Problem ( its Code + 1 ), Done ( REPLY_DONE + its Action ) and ZeroDone, in the order they
// happened.
enum { REPLIES = 8, REPLY_DONE = 0xE0, REPLY_ZERO_FAILED = 0xFE, REPLY_ZERO_DONE = 0xFF };
static struct {
    uint8_t code;
    uint16_t number; // of the capture file of a Done
} replies[REPLIES];
static uint8_t reply_head, reply_count;

static struct {
    bool frames, meter, settings, health;
} sub;

// What the client has.
static struct {
    gen·__·FNIRSI2C23T_Horizontal horizontal;
    gen·__·FNIRSI2C23T_Vertical vertical[2];
    gen·__·FNIRSI2C23T_Trigger trigger;
    gen·__·FNIRSI2C23T_Generator generator;
    gen·__·FNIRSI2C23T_Meter meter;
    gen·__·FNIRSI2C23T_Panel panel;
    gen·__·FNIRSI2C23T_Health health;
    uint8_t update_state, update_error;
    uint32_t frame, roll, reading;
} have;

// The packs sent in place.
static gen·__·FNIRSI2C23T_Info info_pack;
static gen·__·FNIRSI2C23T_Frame frame_pack;
static gen·__·FNIRSI2C23T_Roll roll_pack;
static gen·__·FNIRSI2C23T_Generator generator_pack;
static gen·__·FNIRSI2C23T_ScreenshotSaved saved_pack;
static bool info_flying, frame_flying, roll_flying, generator_flying;
static uint32_t frame_ms, checked_ms;

// The capture files.
static gen·__·Captures captures_pack;
static uint32_t captures_entries[gen·__·Captures·files·ARRAY_LEN_MAX]; // gen·__·CaptureEntry, the newest first
static gen·__·CaptureData data_pack;
static gen·__·FNIRSI2C23T_Frame file_frame;
static gen·__·FNIRSI2C23T_Info file_info;
static uint16_t captures_below, data_number;
static bool captures_listed, captures_flying, data_due, data_flying;

// A file being sent: remote_work reads it ahead, the serializer ( in the USB interrupt ) takes it.
static uint8_t file_chunk[FILE_CHUNK];
static volatile uint16_t chunk_at, chunk_length;
static uint32_t data_size, data_read;

// A new firmware coming.
static bool updating, apply_due;
static drive_result_t update_result; // of usb_msc_update_begin
static uint32_t apply_ms;

// The handlers hear the capture files being written too: only the session's own connection frees a pack.
static void sent_info(const gen·__·FNIRSI2C23T_Info *p, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) { (void)p; (void)a; if (c == conn) info_flying = false; }
static void sent_frame(const gen·__·FNIRSI2C23T_Frame *p, const gen·FNIRSI2C23TLink·CaptureNumber *h, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) { (void)p; (void)h; (void)a; if (c == conn) frame_flying = false; }
static void sent_roll(const gen·__·FNIRSI2C23T_Roll *p, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) { (void)p; (void)c; (void)a; roll_flying = false; }
static void sent_generator(const gen·__·FNIRSI2C23T_Generator *p, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) { (void)p; (void)c; (void)a; generator_flying = false; }
static void sent_captures(const gen·__·Captures *p, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) { (void)p; (void)c; (void)a; captures_flying = false; }
static void sent_data(const gen·__·CaptureData *p, const gen·FNIRSI2C23TLink·FileNumber *h, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) { (void)p; (void)h; (void)c; (void)a; data_flying = false; }

static void reply_about(uint8_t code, uint16_t number) {
    if (reply_count < REPLIES) {
        uint8_t at = (uint8_t)((reply_head + reply_count++) % REPLIES);
        replies[at].code = code;
        replies[at].number = number;
    }
}

static void reply(uint8_t code) { reply_about(code, 0); }

bool remote_holds(const uint8_t *samples) {
    return frame_flying && frame_pack.samples.values == samples && board_millis() - frame_ms < FRAME_HOLD_MS;
}

bool remote_watches(void) { return conn && !broken && (sub.frames || sub.meter || sub.settings); }

bool remote_takes_frames(void) { return conn && !broken && sub.frames; }

void remote_note_info(void) { want |= W_INFO; }

void remote_note_screenshot(uint8_t result) {
    if (conn) reply(result); // screenshot_save_t: OK is 0, the others are Problem.Code + 1
}

void remote_note_zero(bool ok) {
    if (conn) reply(ok ? REPLY_ZERO_DONE : REPLY_ZERO_FAILED);
}

// ---------------------------------------------------------------- commands

static void on_get_state(gen·__·GetState *p, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) {
    (void)p; (void)c; (void)a;
    want |= W_STATE;
}

// Only the fields present change; subscribing sends the present values.
static void on_subscription(gen·__·MeterSubscription p, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) {
    (void)c; (void)a;
    want |= W_SUBSCRIPTION;
    if (gen·__·MeterSubscription·frames_hasValue(&p)) {
        sub.frames = gen·__·MeterSubscription·frames(&p);
        have.frame = UINT32_MAX; // the capture on screen too
        have.roll = 0;
    }
    if (gen·__·MeterSubscription·meter_hasValue(&p)) {
        sub.meter = gen·__·MeterSubscription·meter(&p);
        have.reading = 0;
    }
    if (gen·__·MeterSubscription·settings_hasValue(&p)) {
        sub.settings = gen·__·MeterSubscription·settings(&p);
        if (sub.settings) want |= W_SETTINGS;
    }
    if (gen·__·MeterSubscription·health_hasValue(&p)) {
        sub.health = gen·__·MeterSubscription·health(&p);
        if (sub.health) want |= W_HEALTH;
    }
}

static void on_horizontal(gen·__·FNIRSI2C23T_Horizontal p, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) {
    (void)c; (void)a;
    ui_remote_set_horizontal(p);
    want |= W_HORIZONTAL;
}

static void on_vertical(gen·__·FNIRSI2C23T_Vertical p, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) {
    (void)c; (void)a;
    ui_remote_set_vertical(p);
    want |= gen·__·FNIRSI2C23T_Vertical·channel(&p) == gen·__·TwoChannels·CH1 ? W_CH1 : W_CH2;
    if (gen·__·FNIRSI2C23T_Vertical·logic_hasValue(&p) || gen·__·FNIRSI2C23T_Vertical·threshold_mv_hasValue(&p))
        have.frame = UINT32_MAX; // the capture on screen again, read the new way
}

static void command_result(uint8_t problem) {
    if (problem) reply(problem);
}

static void on_trigger(gen·__·FNIRSI2C23T_Trigger p, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) {
    (void)c; (void)a;
    command_result(ui_remote_set_trigger(p));
    want |= W_TRIGGER;
}

static void on_generator(gen·__·FNIRSI2C23T_Generator *p, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) {
    (void)c; (void)a;
    ui_remote_set_generator(p);
    want |= W_GENERATOR;
}

static void on_meter(gen·__·FNIRSI2C23T_Meter p, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) {
    (void)c; (void)a;
    command_result(ui_remote_set_meter(p));
    want |= W_METER;
}

static void on_panel(gen·__·FNIRSI2C23T_Panel p, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) {
    (void)c; (void)a;
    ui_remote_set_panel(p);
    want |= W_PANEL;
}

static void on_press_key(gen·__·FNIRSI2C23T_PressKey p, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) {
    (void)c; (void)a;
    ui_remote_press_key((uint8_t)gen·__·FNIRSI2C23T_PressKey·key(&p), gen·__·FNIRSI2C23T_PressKey·held(&p));
}

static void on_auto_set(gen·__·AutoSet *p, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) {
    (void)p; (void)c; (void)a;
    command_result(ui_remote_auto_set());
}

static void on_screenshot(gen·__·FNIRSI2C23T_Screenshot *p, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) {
    (void)p; (void)c; (void)a;
    ui_remote_screenshot();
}

static void on_beep(gen·__·Beep p, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) {
    (void)c; (void)a;
    ui_remote_beep(gen·__·Beep·duration_ms(&p));
}

static void on_power_off(gen·__·PowerOff *p, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) {
    (void)p; (void)c; (void)a;
    ui_remote_power_off();
}

static void on_save_settings(gen·__·SaveSettings *p, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) {
    (void)p; (void)c; (void)a;
    ui_remote_save_settings();
}

static void on_auto_zero(gen·__·AutoZero *p, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) {
    (void)p; (void)c; (void)a;
    command_result(ui_remote_auto_zero());
}

// ---------------------------------------------------------------- capture files

/* The capture on screen as a data file: the packs Info and Frame, one after another, without the frames of the link. */
typedef struct {
    adhoc·BytesSrc source;
} capture_job_t;

static uint32_t capture_bytes(void *ctx, uint8_t *dst, uint32_t room) {
    capture_job_t *job = ctx;
    ptrdiff_t n = adhoc·BytesSrc·read(job->source, dst, room);
    return n > 0 ? (uint32_t)n : 0;
}

static void on_save_capture(gen·__·SaveCapture *p, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) {
    (void)p; (void)c; (void)a;
    uint32_t seen = UINT32_MAX;
    if (!ui_remote_frame(&file_frame, &seen)) {
        reply(gen·__·FNIRSI2C23T_Problem_Code·NoCapture + 1u);
        return;
    }
    ui_remote_info(&file_info);

    gen·FNIRSI2C23TLink·Connection *file = gen·FNIRSI2C23TLink·Connection·new(1U); // a queue of 2 packs
    adhoc·Connection·External before = gen·FNIRSI2C23TLink·Connection·set_ext_connection(file, (adhoc·Connection·External){&file_vtbl, 0});
    adhoc·Connection·External·release(&before);
    gen·FNIRSI2C23TLink·Connection·on_open(file);
    adhoc·connection·transmitter·Transmitter transmitter;
    adhoc·connection·transmitter·Transmitter·init(&transmitter, gen·FNIRSI2C23TLink·Connection·as_txhost(file));
    adhoc·connection·transmitter·Transmitter·set_keys(&transmitter, 0);
    capture_job_t job = {adhoc·connection·transmitter·Transmitter·as_bytes_src(&transmitter)};
    (void)gen·FNIRSI2C23TLink·Actor0·Start·send_FNIRSI2C23T_Info(&file_info, file);
    (void)gen·FNIRSI2C23TLink·Actor0·Start·send_FNIRSI2C23T_Frame(&file_frame, seen, file);

    uint16_t number = 0;
    drive_result_t result = usb_msc_save_capture(capture_bytes, &job, &number);

    adhoc·BytesSrc·drop(&job.source);
    gen·FNIRSI2C23TLink·Connection·on_close(file);
    before = gen·FNIRSI2C23TLink·Connection·set_ext_connection(file, adhoc·Connection·External·none());
    adhoc·Connection·External·release(&before);
    gen·FNIRSI2C23TLink·Connection·release(file);
    if (result) reply((uint8_t)result);
    else reply_about(REPLY_DONE + gen·__·FNIRSI2C23T_Done_Action·SaveCapture, number);
}

static uint16_t entry_number(uint32_t value) {
    gen·__·CaptureEntry e = gen·__·CaptureEntry·new(value);
    return gen·__·CaptureEntry·file_number(&e);
}

// One file of the drive, in any order: the pack keeps the newest ones, the highest number first, and counts the older
// ones that did not fit.
static void add_capture(uint16_t number, uint32_t size, void *ctx) {
    (void)ctx;
    if (captures_below && number >= captures_below) return;
    int32_t n = captures_pack.files.size, i = n;
    while (i && number > entry_number(captures_entries[i - 1])) i--;
    if (n == gen·__·Captures·files·ARRAY_LEN_MAX) {
        captures_pack.older++;
        if (i == n) return;
        n--; // the oldest one gives its place
    }
    for (int32_t j = n; j > i; j--) captures_entries[j] = captures_entries[j - 1];
    gen·__·CaptureEntry e = gen·__·CaptureEntry·new(0);
    gen·__·CaptureEntry·set_file_number(&e, number);
    gen·__·CaptureEntry·set_bytes(&e, (uint16_t)size);
    captures_entries[i] = (uint32_t)gen·__·CaptureEntry·to_u64(e);
    captures_pack.files.size = n + 1;
}

static void list_captures(void) {
    uint32_t free_kb = 0, total_kb = 0;
    captures_pack.files.values = captures_entries;
    captures_pack.files.length = gen·__·Captures·files·ARRAY_LEN_MAX;
    captures_pack.files.size = 0;
    captures_pack.older = 0;
    drive_result_t result = usb_msc_list_captures(add_capture, 0);
    if (!result && !usb_msc_storage_free_kb(&free_kb, &total_kb)) result = DRIVE_BUSY;
    if (result) {
        want &= ~(uint32_t)W_CAPTURES;
        reply((uint8_t)result);
        return;
    }
    captures_pack.free_bytes = free_kb * 1024u;
    captures_pack.files_some = true;
    captures_listed = true;
}

/* The file a command means, from its header; 0 - none: there is no file 0. */
static uint16_t selected(const gen·FNIRSI2C23TLink·FileNumber *h) { return h ? gen·FNIRSI2C23TLink·FileNumber·file_number(*h) : 0; }

static void on_list_captures(gen·__·ListCaptures *p, const gen·FNIRSI2C23TLink·FileNumber *h, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) {
    (void)p; (void)c; (void)a;
    captures_below = selected(h);
    captures_listed = false;
    want |= W_CAPTURES;
}

// The next piece of the file being sent, once the serializer has taken the one before.
static void read_ahead(void) {
    if (!data_flying && !data_due) return;
    if (chunk_at < chunk_length || data_read >= data_size) return;
    uint32_t n = data_size - data_read < FILE_CHUNK ? data_size - data_read : FILE_CHUNK;
    chunk_length = 0; // the serializer takes nothing while the piece is replaced
    chunk_at = 0;
    drive_result_t result = usb_msc_read_capture(data_read, file_chunk, n);
    if (result == DRIVE_BUSY) return; // the computer has the drive: later
    // the length is promised before the bytes: a read error is made up with zeros, not broken off
    if (result) memset(file_chunk, 0, n);
    data_read += n;
    __asm__ volatile("" ::: "memory"); // the bytes first, then that they are there
    chunk_length = (uint16_t)n;
}

static void on_read_capture(gen·__·ReadCapture *p, const gen·FNIRSI2C23TLink·FileNumber *h, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) {
    (void)p; (void)c; (void)a;
    if (data_flying || data_due) {
        reply(gen·__·FNIRSI2C23T_Problem_Code·Busy + 1u);
        return;
    }
    uint32_t size = 0;
    uint16_t number = selected(h);
    drive_result_t result = usb_msc_open_capture(number, &size);
    if (result) {
        reply((uint8_t)result);
        return;
    }
    data_number = number;
    data_size = size;
    data_read = 0;
    chunk_at = chunk_length = 0;
    data_due = true;
}

static void on_delete_capture(gen·__·DeleteCapture *p, const gen·FNIRSI2C23TLink·FileNumber *h, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) {
    (void)p; (void)c; (void)a;
    uint16_t number = selected(h);
    // a file being sent keeps its clusters until it has left
    drive_result_t result = data_due || data_flying ? DRIVE_BUSY : usb_msc_delete_capture(number);
    if (result) reply((uint8_t)result);
    else reply_about(REPLY_DONE + gen·__·FNIRSI2C23T_Done_Action·DeleteCapture, number);
}

/* ---------------------------------------------------------------- the two files ( alloc/gen/FNIRSI2C23T/_allocator ) */

// -1: nothing read yet, the pack waits.
static ptrdiff_t file_read(void *ctx, uint8_t *dst, size_t len) {
    (void)ctx;
    uint32_t at = chunk_at, length = chunk_length;
    if (at >= length) return -1;
    if (len > length - at) len = length - at;
    memcpy(dst, file_chunk + at, len);
    chunk_at = (uint16_t)(at + len);
    return (ptrdiff_t)len;
}

void remote_data_src(adhoc·connection·transmitter·chunked·TxRead *out, uint64_t *len) {
    static const adhoc·connection·transmitter·chunked·TxRead·Vtbl vtbl = {file_read, 0};
    out->vtbl = &vtbl;
    out->ctx = 0;
    *len = data_size;
}

static const char *image_write(void *ctx, const uint8_t *bytes, size_t len) {
    (void)ctx;
    usb_msc_update_write(bytes, (uint32_t)len); // a failure is remembered: usb_msc_update_end refuses
    return 0;
}

adhoc·connection·receiver·chunked·Sink remote_image_dst(uint64_t len) {
    static const adhoc·connection·receiver·chunked·Sink·Vtbl vtbl = {image_write, 0, 0};
    update_result = apply_due ? DRIVE_BUSY : usb_msc_update_begin(len > UINT32_MAX ? UINT32_MAX : (uint32_t)len);
    updating = true;
    want |= W_UPDATE;
    return (adhoc·connection·receiver·chunked·Sink){&vtbl, 0};
}

// The whole image is in: check it, answer, install.
static void on_update_firmware(gen·__·FNIRSI2C23T_UpdateFirmware *p, const gen·FNIRSI2C23TLink·ImageCrc *h, gen·FNIRSI2C23TLink·Connection *c, gen·FNIRSI2C23TLink·Actor0 *a) {
    (void)p; (void)c; (void)a;
    const bool came = updating;
    updating = false;
    want |= W_UPDATE;
    if (came && update_result == DRIVE_BUSY) {
        reply(gen·__·FNIRSI2C23T_Problem_Code·Busy + 1u);
    } else if (!came || update_result || !h || !usb_msc_update_end(gen·FNIRSI2C23TLink·ImageCrc·crc32(*h))) {
        usb_msc_update_abort();
        reply(gen·__·FNIRSI2C23T_Problem_Code·UpdateFailed + 1u);
    } else {
        reply(REPLY_DONE + gen·__·FNIRSI2C23T_Done_Action·UpdateFirmware);
        apply_due = true;
        apply_ms = board_millis();
    }
}

// The handler lists are the protocol's, not a connection's: once.
static void set_up(void) {
    registered = 1;
    gen·__·FNIRSI2C23T_Info·init(&info_pack);
    gen·__·FNIRSI2C23T_Frame·init(&frame_pack);
    gen·__·FNIRSI2C23T_Roll·init(&roll_pack);
    gen·__·FNIRSI2C23T_ScreenshotSaved·init(&saved_pack);
    gen·__·Captures·init(&captures_pack);
    gen·__·CaptureData·init(&data_pack);
    gen·__·FNIRSI2C23T_Frame·init(&file_frame);
    gen·__·FNIRSI2C23T_Info·init(&file_info);
#define ON(name, f) gen·FNIRSI2C23TLink·Actor0·Start·on_receive_d·##name##·add(f)
    ON(GetState, on_get_state);
    ON(MeterSubscription, on_subscription);
    ON(FNIRSI2C23T_Horizontal, on_horizontal);
    ON(FNIRSI2C23T_Vertical, on_vertical);
    ON(FNIRSI2C23T_Trigger, on_trigger);
    ON(FNIRSI2C23T_Generator, on_generator);
    ON(FNIRSI2C23T_Meter, on_meter);
    ON(FNIRSI2C23T_Panel, on_panel);
    ON(FNIRSI2C23T_PressKey, on_press_key);
    ON(AutoSet, on_auto_set);
    ON(FNIRSI2C23T_Screenshot, on_screenshot);
    ON(Beep, on_beep);
    ON(PowerOff, on_power_off);
    ON(SaveSettings, on_save_settings);
    ON(AutoZero, on_auto_zero);
    ON(SaveCapture, on_save_capture);
    ON(ListCaptures, on_list_captures);
    ON(ReadCapture, on_read_capture);
    ON(DeleteCapture, on_delete_capture);
    ON(FNIRSI2C23T_UpdateFirmware, on_update_firmware);
#undef ON
#define SENT(name, f) gen·FNIRSI2C23TLink·Actor0·Start·on_serialize_d·##name##·add(f)
    SENT(FNIRSI2C23T_Info, sent_info);
    SENT(FNIRSI2C23T_Frame, sent_frame);
    SENT(FNIRSI2C23T_Roll, sent_roll);
    SENT(FNIRSI2C23T_Generator, sent_generator);
    SENT(Captures, sent_captures);
    SENT(CaptureData, sent_data);
#undef SENT
}

// ---------------------------------------------------------------- the session

static void forget(void) {
    memset(&sub, 0, sizeof sub); // the next client subscribes anew
    memset(&have, 0, sizeof have);
    want = 0;
    reply_count = 0;
    info_flying = frame_flying = roll_flying = generator_flying = false;
    captures_listed = captures_flying = data_due = data_flying = false;
    captures_below = 0;
    chunk_at = chunk_length = 0;
    updating = false; // apply_due stays: a checked image is installed, client or not
    pulse_ms = 0;
}

static void open_session(void) {
    if (!registered) set_up();
    forget();
    broken = false;
    conn = gen·FNIRSI2C23TLink·Connection·new(3U); // [SendQueue(8)]
    adhoc·Connection·External before = gen·FNIRSI2C23TLink·Connection·set_ext_connection(conn, (adhoc·Connection·External){&ext_vtbl, 0});
    adhoc·Connection·External·release(&before);
    adhoc·connection·receiver·Receiver·init(&rx_stream,
        gen·FNIRSI2C23TLink·Receiver·init_host(&rx_host, conn), gen·FNIRSI2C23TLink·Receiver·ID_BYTES, 0);
    adhoc·connection·transmitter·Transmitter·init(&tx_stream, gen·FNIRSI2C23TLink·Connection·as_txhost(conn));
    // what a file is sent with is made now: the heap belongs to the main loop, the serializer runs in the interrupt
    (void)adhoc·connection·transmitter·TxStreams·of(&tx_stream.tx);
    sink = gen·FNIRSI2C23TLink·Connection·chain_sink(adhoc·connection·receiver·Receiver·as_bytes_dst(&rx_stream));
    source = gen·FNIRSI2C23TLink·Connection·chain_source(adhoc·connection·transmitter·Transmitter·as_bytes_src(&tx_stream));
    lead = true;
    stage_at = stage_len = 0;
    sent_ms = opened_ms = board_millis();
    gen·FNIRSI2C23TLink·Connection·on_open(conn);
}

static void close_session(void) {
    gen·FNIRSI2C23TLink·Connection *c = conn;
    conn = 0;
    gen·FNIRSI2C23TLink·Connection·on_close(c);
    adhoc·BytesDst·drop(&sink); // rx_host goes with it, and its hold on the connection
    adhoc·BytesSrc·drop(&source);
    adhoc·Connection·External before = gen·FNIRSI2C23TLink·Connection·set_ext_connection(c, adhoc·Connection·External·none());
    adhoc·Connection·External·release(&before);
    gen·FNIRSI2C23TLink·Connection·release(c);
    usb_msc_update_abort(); // a firmware broken off changes nothing
    forget();
    ui_remote_left();
}

// ---------------------------------------------------------------- sending

#define CHANGED(bit, now, then) if ((now).Value != (then).Value) want |= (bit)

static void find_changes(void) {
    if (sub.health) {
        gen·__·FNIRSI2C23T_Health h = ui_remote_health();
        int32_t mv = gen·__·FNIRSI2C23T_Health·battery(&h) - gen·__·FNIRSI2C23T_Health·battery(&have.health);
        if (mv > 20 || mv < -20 || gen·__·FNIRSI2C23T_Health·battery_percent(&h) != gen·__·FNIRSI2C23T_Health·battery_percent(&have.health) ||
            gen·__·FNIRSI2C23T_Health·charging(&h) != gen·__·FNIRSI2C23T_Health·charging(&have.health))
            want |= W_HEALTH;
    }
    if (!sub.settings) return;
    CHANGED(W_HORIZONTAL, ui_remote_horizontal(), have.horizontal);
    CHANGED(W_CH1, ui_remote_vertical(0), have.vertical[0]);
    CHANGED(W_CH2, ui_remote_vertical(1), have.vertical[1]);
    CHANGED(W_TRIGGER, ui_remote_trigger(), have.trigger);
    CHANGED(W_METER, ui_remote_meter(), have.meter);
    CHANGED(W_PANEL, ui_remote_panel(), have.panel);
    gen·__·FNIRSI2C23T_Generator g;
    gen·__·FNIRSI2C23T_Generator·init(&g);
    ui_remote_generator(&g);
    if (!gen·__·FNIRSI2C23T_Generator·eq(&g, &have.generator)) want |= W_GENERATOR;
    gen·__·FNIRSI2C23T_UpdateStatus u = ui_remote_update();
    if ((uint8_t)gen·__·FNIRSI2C23T_UpdateStatus·state(&u) != have.update_state ||
        (uint8_t)gen·__·FNIRSI2C23T_UpdateStatus·error(&u) != have.update_error)
        want |= W_UPDATE;
}

// A group the queue has no room for stays marked and goes later, with the values of that moment.
#define SEND_VALUE(bit, send, value, keep)                       \
    if (want & (bit)) {                                          \
        const __typeof__(keep) p = value;                        \
        if (send(p, conn)) { keep = p; want &= ~(uint32_t)(bit); } \
    }

static void send_due(void) {
    if ((want & W_INFO) && !info_flying) {
        ui_remote_info(&info_pack);
        if (gen·FNIRSI2C23TLink·Actor0·Start·send_FNIRSI2C23T_Info(&info_pack, conn)) { info_flying = true; want &= ~(uint32_t)W_INFO; }
    }
    SEND_VALUE(W_HEALTH, gen·FNIRSI2C23TLink·Actor0·Start·send_FNIRSI2C23T_Health, ui_remote_health(), have.health)
    SEND_VALUE(W_HORIZONTAL, gen·FNIRSI2C23TLink·Actor0·Start·send_FNIRSI2C23T_Horizontal, ui_remote_horizontal(), have.horizontal)
    SEND_VALUE(W_CH1, gen·FNIRSI2C23TLink·Actor0·Start·send_FNIRSI2C23T_Vertical, ui_remote_vertical(0), have.vertical[0])
    SEND_VALUE(W_CH2, gen·FNIRSI2C23TLink·Actor0·Start·send_FNIRSI2C23T_Vertical, ui_remote_vertical(1), have.vertical[1])
    SEND_VALUE(W_TRIGGER, gen·FNIRSI2C23TLink·Actor0·Start·send_FNIRSI2C23T_Trigger, ui_remote_trigger(), have.trigger)
    SEND_VALUE(W_METER, gen·FNIRSI2C23TLink·Actor0·Start·send_FNIRSI2C23T_Meter, ui_remote_meter(), have.meter)
    SEND_VALUE(W_PANEL, gen·FNIRSI2C23TLink·Actor0·Start·send_FNIRSI2C23T_Panel, ui_remote_panel(), have.panel)
    if ((want & W_GENERATOR) && !generator_flying) {
        gen·__·FNIRSI2C23T_Generator·init(&generator_pack);
        ui_remote_generator(&generator_pack);
        have.generator = generator_pack;
        if (gen·FNIRSI2C23TLink·Actor0·Start·send_FNIRSI2C23T_Generator(&generator_pack, conn)) { generator_flying = true; want &= ~(uint32_t)W_GENERATOR; }
    }
    if (want & W_UPDATE) {
        const gen·__·FNIRSI2C23T_UpdateStatus u = ui_remote_update();
        if (gen·FNIRSI2C23TLink·Actor0·Start·send_FNIRSI2C23T_UpdateStatus(u, conn)) {
            have.update_state = (uint8_t)gen·__·FNIRSI2C23T_UpdateStatus·state(&u);
            have.update_error = (uint8_t)gen·__·FNIRSI2C23T_UpdateStatus·error(&u);
            want &= ~(uint32_t)W_UPDATE;
        }
    }
    if (want & W_SUBSCRIPTION) { // the last: with it the answer is whole
        gen·__·MeterSubscription p = gen·__·MeterSubscription·from_u64(gen·__·MeterSubscription·DEFAULT);
        gen·__·MeterSubscription·set_frames(&p, sub.frames);
        gen·__·MeterSubscription·set_meter(&p, sub.meter);
        gen·__·MeterSubscription·set_settings(&p, sub.settings);
        gen·__·MeterSubscription·set_health(&p, sub.health);
        if (gen·FNIRSI2C23TLink·Actor0·Start·send_MeterSubscription(p, conn)) want &= ~(uint32_t)W_SUBSCRIPTION;
    }
    if ((want & W_CAPTURES) && captures_listed && !captures_flying &&
        gen·FNIRSI2C23TLink·Actor0·Start·send_Captures(&captures_pack, conn)) {
        captures_flying = true;
        captures_listed = false;
        want &= ~(uint32_t)W_CAPTURES;
    }
    if (data_due && gen·FNIRSI2C23TLink·Actor0·Start·send_CaptureData(&data_pack, data_number, conn)) {
        data_flying = true;
        data_due = false;
    }
    while (reply_count && !(want & W_STATE)) { // after the state they speak of
        uint8_t code = replies[reply_head].code;
        if (code >= REPLY_ZERO_FAILED) {
            if (!gen·FNIRSI2C23TLink·Actor0·Start·send_FNIRSI2C23T_ZeroDone(gen·__·FNIRSI2C23T_ZeroDone·new(code == REPLY_ZERO_DONE), conn)) break;
        } else if (code >= REPLY_DONE) {
            gen·__·FNIRSI2C23T_Done p = gen·__·FNIRSI2C23T_Done·new((gen·__·FNIRSI2C23T_Done_Action)(code - REPLY_DONE));
            if (!gen·FNIRSI2C23TLink·Actor0·Start·send_FNIRSI2C23T_Done(p, replies[reply_head].number, conn)) break;
        } else if (code) {
            gen·__·FNIRSI2C23T_Problem p = gen·__·FNIRSI2C23T_Problem·new((gen·__·FNIRSI2C23T_Problem_Code)(code - 1u));
            if (!gen·FNIRSI2C23TLink·Actor0·Start·send_FNIRSI2C23T_Problem(p, conn)) break;
        } else if (!gen·FNIRSI2C23TLink·Actor0·Start·send_FNIRSI2C23T_ScreenshotSaved(&saved_pack, conn)) {
            break;
        }
        reply_head = (uint8_t)((reply_head + 1u) % REPLIES);
        reply_count--;
    }
    if (sub.frames) {
        if (!frame_flying && ui_remote_frame(&frame_pack, &have.frame)) {
            // have.frame is the number of the capture now
            frame_flying = gen·FNIRSI2C23TLink·Actor0·Start·send_FNIRSI2C23T_Frame(&frame_pack, have.frame, conn);
            frame_ms = board_millis();
            if (!frame_flying) have.frame = UINT32_MAX;
        }
        if (!roll_flying) {
            uint32_t seen = have.roll;
            if (ui_remote_roll(&roll_pack, &seen) && gen·FNIRSI2C23TLink·Actor0·Start·send_FNIRSI2C23T_Roll(&roll_pack, conn)) {
                roll_flying = true;
                have.roll = seen;
            }
        }
    }
    uint32_t reading = ui_remote_reading_count();
    if (sub.meter && reading && reading != have.reading) { // 0: the meter is not on screen
        if (gen·FNIRSI2C23TLink·Actor0·Start·send_FNIRSI2C23T_MeterReading(ui_remote_reading(), conn)) have.reading = reading;
    }
}

void remote_open(bool host_open) {
    if (conn && !host_open) close_session();
    else if (!conn && host_open) open_session();
}

void remote_poll(bool host_open) {
    remote_open(host_open);
    if (!conn || broken) return;
    uint32_t now = board_millis();
    if (now - checked_ms >= CHECK_MS) {
        checked_ms = now;
        find_changes();
    }
    send_due();
    if (pulse_ms && now - sent_ms >= pulse_ms) {
        sent_ms = now;
        conn->transmitter.pulse = true;
    }
}

void remote_work(void) {
    if (apply_due && board_millis() - apply_ms >= APPLY_AFTER_MS) {
        apply_due = false;
        usb_msc_update_apply();
        want |= W_UPDATE;
    }
    if (!conn || broken) return;
    // not while the pack is on its way: the serializer reads it
    if ((want & W_CAPTURES) && !captures_listed && !captures_flying) list_captures();
    read_ahead();
}

void remote_receive(const uint8_t *data, uint32_t len) {
    if (conn && !broken && !adhoc·BytesDst·on_bytes(sink, data, len)) broken = true;
}

uint32_t remote_transmit(uint8_t *out, uint32_t room) {
    if (!conn || broken || !room) return 0;
    if (lead) { // the first byte of a session names the link: the viewer takes its connection by it
        if (board_millis() - opened_ms < LEAD_MS) return 0; // the main loop comes back until it is time
        lead = false;
        out[0] = gen·FNIRSI2C23TLink·Connection·MUX_ID;
        sent_ms = board_millis();
        return 1;
    }
    uint32_t n = stage_len - stage_at;
    if (n < room) { // the next bytes go behind what is left: a packet is short only when nothing more is to be sent
        memmove(stage, stage + stage_at, n);
        while (n < sizeof stage) {
            ptrdiff_t got = adhoc·BytesSrc·read(source, stage + n, sizeof stage - n);
            if (got <= 0) break;
            n += (uint32_t)got;
        }
        stage_at = 0;
        stage_len = (uint16_t)n;
    }
    if (n > room) n = room;
    memcpy(out, stage + stage_at, n);
    stage_at += (uint16_t)n;
    if (n) sent_ms = board_millis();
    return n;
}
