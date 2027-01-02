#include "store.h"
#include "packs.h"
#include "lib/adhoc/connection/receiver/rx_framing.h"
#include "lib/adhoc/connection/transmitter/tx_framing.h"
#include "lib/adhoc/connection/transmitter/transmitter.h"

/* A file is written and read by a connection of its own with nothing on the other side: its bytes are pulled
   from the transmitter or pushed into the receiver here. */
static void ext_retain(void *ctx) { (void)ctx; }
static void ext_release(void *ctx) { (void)ctx; }
static adhoc·Connection·External·Weak ext_downgrade(void *ctx);
static adhoc·Connection·External ext_upgrade(void *ctx);
static bool ext_is_open(void *ctx) { (void)ctx; return true; }
static void ext_wake(void *ctx) { (void)ctx; }
static int32_t ext_timeout(void *ctx) { (void)ctx; return 0; }
static void ext_set_timeout(void *ctx, int32_t ms) { (void)ctx; (void)ms; }
static void ext_abort(void *ctx) { (void)ctx; }
static void ext_pulse(void *ctx, int64_t ms) { (void)ctx; (void)ms; }

static const adhoc·Connection·External·Vtbl ext_vtbl = {
    .retain = ext_retain, .release = ext_release, .downgrade = ext_downgrade, .upgrade = ext_upgrade,
    .weak_release = ext_release, .is_open = ext_is_open, .wake_transmit = ext_wake,
    .receive_timeout = ext_timeout, .set_receive_timeout = ext_set_timeout,
    .transmit_timeout = ext_timeout, .set_transmit_timeout = ext_set_timeout, .abort = ext_abort,
    .pulse = ext_pulse,
};
static adhoc·Connection·External·Weak ext_downgrade(void *ctx) { return (adhoc·Connection·External·Weak){&ext_vtbl, ctx}; }
static adhoc·Connection·External ext_upgrade(void *ctx) { return (adhoc·Connection·External){&ext_vtbl, ctx}; }

/* ---------------------------------------------------------------- the settings file */

static gen·DSO510SettingsFile·Connection *settings_link(void) {
    gen·DSO510SettingsFile·Connection *c = gen·DSO510SettingsFile·Connection·new(1U);           /* [SendQueue(2)] */
    adhoc·Connection·External before = gen·DSO510SettingsFile·Connection·set_ext_connection(c, (adhoc·Connection·External){&ext_vtbl, c});
    adhoc·Connection·External·release(&before);
    gen·DSO510SettingsFile·Connection·on_open(c);
    return c;
}

static void settings_unlink(gen·DSO510SettingsFile·Connection *c) {
    gen·DSO510SettingsFile·Connection·on_close(c);
    adhoc·Connection·External before = gen·DSO510SettingsFile·Connection·set_ext_connection(c, adhoc·Connection·External·none());
    adhoc·Connection·External·release(&before);
    gen·DSO510SettingsFile·Connection·release(c);
}

/* What waits to be sent goes behind out[0..len). */
static uint32_t drain(adhoc·BytesSrc src, uint8_t *out, uint32_t len) {
    ptrdiff_t n;
    while (len < SETTINGS_ROOM && (n = adhoc·BytesSrc·read(src, out + len, SETTINGS_ROOM - len)) > 0) len += (uint32_t)n;
    return len;
}

uint32_t store_settings_pack(uint8_t out[SETTINGS_ROOM], const scope_state_t *s, const cal_t *cal, int zeroed) {
    gen·DSO510SettingsFile·Connection *c = settings_link();
    adhoc·connection·transmitter·framing·Framing tx =
        adhoc·connection·transmitter·framing·Framing·new(gen·DSO510SettingsFile·Connection·as_txhost(c));
    adhoc·BytesSrc src = adhoc·connection·transmitter·framing·Framing·as_bytes_src(&tx);
    uint32_t len = 0;

    gen·__·DSO510_Memory memory;                  /* the largest pack first: it has the whole room */
    gen·__·DSO510_Memory·init(&memory);
    gen·__·DSO510_Memory·set_wheel(&memory, (gen·__·DSO510_Memory_Wheel)s->ctl);
    gen·__·DSO510_Memory·set_generator_fine_step(&memory, s->gen.fine != 0);
    if (zeroed) {
        gen·__·DSO510_Memory·set_zero_low(&memory, &cal->lo[0][0]);
        gen·__·DSO510_Memory·set_zero_high(&memory, &cal->hi[0][0]);
    }
    gen·DSO510SettingsFile·Actor0·Start·send_DSO510_Memory(&memory, c);
    len = drain(src, out, len);
    gen·DSO510SettingsFile·Actor0·Start·send_DSO510_Horizontal(pack_horizontal(s), c);
    len = drain(src, out, len);
    gen·DSO510SettingsFile·Actor0·Start·send_DSO510_Vertical(pack_vertical(s), c);
    len = drain(src, out, len);
    gen·__·DSO510_Trigger trigger = pack_trigger(s);
    gen·__·DSO510_Trigger·running_to_null(&trigger);    /* Run/Stop is not a stored setting */
    gen·DSO510SettingsFile·Actor0·Start·send_DSO510_Trigger(trigger, c);
    len = drain(src, out, len);
    gen·__·DSO510_Generator generator;                    /* read by the transmitter while drained */
    pack_generator(&s->gen, &generator);
    gen·DSO510SettingsFile·Actor0·Start·send_DSO510_Generator(&generator, 0, c);   /* header ActualFrequency32: not a setting */
    len = drain(src, out, len);
    gen·DSO510SettingsFile·Actor0·Start·send_DSO510_Panel(pack_panel(s), c);
    len = drain(src, out, len);
    gen·DSO510SettingsFile·Actor0·Start·send_DSO510_Logic(pack_logic(s), c);
    len = drain(src, out, len);

    adhoc·BytesSrc·drop(&src);
    settings_unlink(c);
    return len;
}

/* A file written by a firmware of the instrument's former protocol, a description of its own, keeps the same
   packs under other ids: they are read under today's, so an update loses no setting and no auto zero. Its writer
   put Memory first, and its id of then is no pack's now: that tells the file. */
static const adhoc·connection·receiver·RxHost·Vtbl *file_host;    /* the receiver's own */
static uint8_t file_old;

static bool on_file_id(void *ctx, adhoc·connection·receiver·Rx *src, uint32_t id) {
    static const struct { uint8_t was, is; } ids[] = {
        {0, gen·__·DSO510_Horizontal·ID}, {1, gen·__·DSO510_Vertical·ID}, {2, gen·__·DSO510_Trigger·ID},
        {3, gen·__·DSO510_Generator·ID},  {4, gen·__·DSO510_Panel·ID},    {5, gen·__·DSO510_Memory·ID},
        {35, gen·__·DSO510_Logic·ID}};
    if (id == 5u) file_old = 1;
    if (file_old)
        for (uint32_t i = 0; i < sizeof ids / sizeof ids[0]; i++)
            if (ids[i].was == id) { id = ids[i].is; break; }
    return file_host->on_receiving(ctx, src, id);
}

/* Where the packs of the file being read go. */
static struct { scope_state_t *s; cal_t *cal; int *zeroed; int packs; } load;

#define ON_FILE(name) static void on_##name
ON_FILE(horizontal)(gen·__·DSO510_Horizontal p, gen·DSO510SettingsFile·Connection *c, gen·DSO510SettingsFile·Actor0 *a) {
    (void)c; (void)a; apply_horizontal(load.s, p); load.packs++;
}
ON_FILE(vertical)(gen·__·DSO510_Vertical p, gen·DSO510SettingsFile·Connection *c, gen·DSO510SettingsFile·Actor0 *a) {
    (void)c; (void)a; apply_vertical(load.s, p); load.packs++;
}
ON_FILE(trigger)(gen·__·DSO510_Trigger p, gen·DSO510SettingsFile·Connection *c, gen·DSO510SettingsFile·Actor0 *a) {
    (void)c; (void)a; apply_trigger(load.s, p); load.packs++;
}
ON_FILE(generator)(gen·__·DSO510_Generator *p, const gen·DSO510SettingsFile·ActualFrequency32 *h, gen·DSO510SettingsFile·Connection *c, gen·DSO510SettingsFile·Actor0 *a) {
    (void)h; (void)c; (void)a; apply_generator(&load.s->gen, p); load.packs++;
}
ON_FILE(panel)(gen·__·DSO510_Panel p, gen·DSO510SettingsFile·Connection *c, gen·DSO510SettingsFile·Actor0 *a) {
    (void)c; (void)a; apply_panel(load.s, p); load.packs++;
}
ON_FILE(logic)(gen·__·DSO510_Logic p, gen·DSO510SettingsFile·Connection *c, gen·DSO510SettingsFile·Actor0 *a) {
    (void)c; (void)a; apply_logic(load.s, p); load.packs++;
}
ON_FILE(memory)(gen·__·DSO510_Memory *p, gen·DSO510SettingsFile·Connection *c, gen·DSO510SettingsFile·Actor0 *a) {
    (void)c; (void)a;
    load.packs++;
    load.s->ctl = (uint8_t)gen·__·DSO510_Memory·wheel(p);      /* two bits: CTL_NUM values */
    load.s->gen.fine = gen·__·DSO510_Memory·generator_fine_step(p);
    if (!p->zero_low_some || !p->zero_high_some) return;
    for (int i = 0; i < CAL_NSETS * CAL_NRANGES; i++)
        if (p->zero_low[i] > CAL_PWM_MAX || p->zero_high[i] > CAL_PWM_MAX || p->zero_low[i] >= p->zero_high[i]) return;
    for (int k = 0; k < CAL_NSETS; k++)
        for (int r = 0; r < CAL_NRANGES; r++) {
            load.cal->lo[k][r] = p->zero_low[k * CAL_NRANGES + r];
            load.cal->hi[k][r] = p->zero_high[k * CAL_NRANGES + r];
        }
    *load.zeroed = 1;
}

int store_settings_unpack(const uint8_t *in, uint32_t len, scope_state_t *s, cal_t *cal, int *zeroed) {
    static uint8_t listening;
    if (!listening) {
        listening = 1;
#define ON(name, f) gen·DSO510SettingsFile·Actor0·Start·on_receive_d·##name##·add(f)
        ON(DSO510_Horizontal, on_horizontal);
        ON(DSO510_Vertical, on_vertical);
        ON(DSO510_Trigger, on_trigger);
        ON(DSO510_Generator, on_generator);
        ON(DSO510_Panel, on_panel);
        ON(DSO510_Logic, on_logic);
        ON(DSO510_Memory, on_memory);
#undef ON
    }
    load.s = s;
    load.cal = cal;
    load.zeroed = zeroed;
    load.packs = 0;

    gen·DSO510SettingsFile·Connection *c = settings_link();
    gen·DSO510SettingsFile·Receiver receiver;
    gen·DSO510SettingsFile·Receiver·init(&receiver, c);
    adhoc·connection·receiver·RxHost host = gen·DSO510SettingsFile·Receiver·as_rxhost(&receiver);
    static adhoc·connection·receiver·RxHost·Vtbl by_id;
    file_host = host.vtbl;
    file_old = 0;
    by_id = *host.vtbl;
    by_id.on_receiving = on_file_id;
    adhoc·connection·receiver·framing·Framing rx = adhoc·connection·receiver·framing·Framing·new(
        (adhoc·connection·receiver·framing·Framing·Host){host.ctx, &by_id, NULL}, gen·DSO510SettingsFile·Receiver·ID_BYTES);
    adhoc·connection·receiver·framing·Framing·on_bytes(&rx, in, len);
    adhoc·connection·receiver·framing·Framing·drop(&rx);
    gen·DSO510SettingsFile·Receiver·drop(&receiver);
    settings_unlink(c);
    return load.packs;
}

/* ---------------------------------------------------------------- capture files */

typedef struct {
    adhoc·BytesSrc src;
    gen·DSO510Link·Connection *c;
    gen·__·DSO510_Frame *frame;                   /* to be queued once Info is out; NULL: queued */
} capture_job_t;

static uint32_t capture_source(void *ctx, uint8_t *dst, uint32_t cap) {
    capture_job_t *job = ctx;
    ptrdiff_t n = adhoc·BytesSrc·read(job->src, dst, cap);
    if (n <= 0 && job->frame != NULL) {
        gen·DSO510Link·Actor0·Start·send_DSO510_Frame(job->frame, job->c);
        job->frame = NULL;
        n = adhoc·BytesSrc·read(job->src, dst, cap);
    }
    return n > 0 ? (uint32_t)n : 0;
}

cap_res_t store_capture(const uint8_t *rec, int n, const capmeta_t *m, int factory_cal, int auto_zeroed, uint8_t *room,
                        int *num_out, const scope_state_t *s) {
    gen·__·DSO510_Frame frame;
    gen·__·DSO510_Frame·init(&frame);
    pack_frame(&frame, rec, n, m);

    gen·DSO510Link·Connection *c = gen·DSO510Link·Connection·new(1U);
    adhoc·Connection·External before = gen·DSO510Link·Connection·set_ext_connection(c, (adhoc·Connection·External){&ext_vtbl, c});
    adhoc·Connection·External·release(&before);
    gen·DSO510Link·Connection·on_open(c);
    adhoc·connection·transmitter·Transmitter tx;
    adhoc·connection·transmitter·Transmitter·init(&tx, gen·DSO510Link·Connection·as_txhost(c));
    adhoc·connection·transmitter·Transmitter·set_keys(&tx, NULL);
    capture_job_t job = {adhoc·connection·transmitter·Transmitter·as_bytes_src(&tx), c, &frame};

    gen·DSO510Link·Actor0·Start·send_DSO510_Info(pack_info(factory_cal, auto_zeroed), c);
    if (s->inputs != IN_ANALOG) gen·DSO510Link·Actor0·Start·send_DSO510_Logic(pack_logic(s), c);   /* queued behind Info */
    cap_res_t res = capsave_write(capture_source, &job, room, num_out);

    adhoc·BytesSrc·drop(&job.src);
    gen·DSO510Link·Connection·on_close(c);
    before = gen·DSO510Link·Connection·set_ext_connection(c, adhoc·Connection·External·none());
    adhoc·Connection·External·release(&before);
    gen·DSO510Link·Connection·release(c);
    return res;
}
