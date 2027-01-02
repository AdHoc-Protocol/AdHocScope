// The instrument's files ( files.h ) through the generated code of connection ZT703SStoredFile: a pack goes out of a
// transmitter into the file, the file goes back through a receiver. The connection lives for one file: it takes
// its room from the arena of heap.c and gives it back.
#include "files.h"
#include "heap.h"
#include "gen/ZT703S.h"
#include "lib/adhoc/connection/receiver/receiver.h"
#include "lib/adhoc/connection/transmitter/transmitter.h"
#include <string.h>

enum {
    SPAN = 256, // the serializer gives nothing into a shorter span than its largest group of fields (204: settings)
    NONE, SETTINGS, QC, THEME, ZERO, GAIN, PWM, INTERLEAVE, MATCH, GUARD,
};

static union { // the pack being sent: the transmitter reads it in place
    gen·__·ZT703S_SavedSettings settings;
    gen·__·ZT703S_SavedQc qc;
    gen·__·ZT703S_SavedTheme theme;
    gen·__·ZT703S_SavedZero zero;
    gen·__·ZT703S_SavedGain gain;
    gen·__·ZT703S_SavedPwm pwm;
    gen·__·ZT703S_SavedInterleave interleave;
    gen·__·ZT703S_SavedMatch match;
} sent ZT_RAM;
// The second pack of a settings or theme file waits in the queue beside the first.
static union {
    gen·__·ZT703S_SavedSettingsMore settings;
    gen·__·ZT703S_SavedThemeMore theme;
} sent_more ZT_RAM;

static int wanted;  // the kind a load is after
static void *into;  // its zt_..._t
static bool taken;  // it arrived whole

// CRC-32 (IEEE 802.3, reflected), four bits a step.
static uint32_t crc32(const uint8_t *p, size_t n) {
    static const uint32_t table[16] = {
        0x00000000, 0x1DB71064, 0x3B6E20C8, 0x26D930AC, 0x76DC4190, 0x6B6B51F4, 0x4DB26158, 0x5005713C,
        0xEDB88320, 0xF00F9344, 0xD6D6A3E8, 0xCB61B38C, 0x9B64C2B0, 0x86D3D2D4, 0xA00AE278, 0xBDBDF21C,
    };
    uint32_t c = ~0u;
    while (n--) {
        c ^= *p++;
        c = (c >> 4) ^ table[c & 15];
        c = (c >> 4) ^ table[c & 15];
    }
    return ~c;
}

// ---------------------------------------------------------------- the arrays of the packs ( optional there, whole here )

#define PUT(p, f, from) (memcpy((p)->f, from, sizeof((p)->f)), (p)->f##_some = true)
#define GET(to, p, f) do { if (!(p)->f##_some) return; memcpy(to, (p)->f, sizeof((p)->f)); } while (0)
#define SAME(p, f, type, member) _Static_assert(sizeof((gen·__·##p *)0)->f == sizeof((type *)0)->member, #p "." #f)

SAME(ZT703S_SavedSettings, readouts, zt_settings_t, readouts);
SAME(ZT703S_SavedSettings, scope_colors, zt_settings_t, scope_colors);
SAME(ZT703S_SavedSettings, lin_lengths, zt_settings_t, lin_lengths);
SAME(ZT703S_SavedSettings, meter_roles, zt_settings_t, meter_roles);
SAME(ZT703S_SavedThemeMore, channel_filters, zt_theme_t, channel_filters);
SAME(ZT703S_SavedQc, values, zt_qc_t, values);
SAME(ZT703S_SavedTheme, colors, zt_theme_t, colors);
SAME(ZT703S_SavedTheme, element_colors, zt_theme_t, element_colors);
SAME(ZT703S_SavedZero, codes, zt_zero_t, codes);
SAME(ZT703S_SavedGain, gain, zt_gain_t, gain);
SAME(ZT703S_SavedPwm, compare, zt_pwm_t, compare);
SAME(ZT703S_SavedMatch, serial, zt_match_t, serial);
SAME(ZT703S_SavedMatch, rates, zt_match_t, rates);
SAME(ZT703S_SavedMatch, taps, zt_match_t, taps);

// A string of a pack over the caller's characters: read in place, owned by nobody else.
static void lend(adhoc·Vec_u8 *to, bool *some, const char *text, size_t capacity) {
    const char *end = memchr(text, 0, capacity);
    const size_t n = end ? (size_t)(end - text) : capacity;
    *to = (adhoc·Vec_u8){(uint8_t *)text, n, n};
    *some = n != 0;
}
static bool copy(char *to, size_t capacity, const adhoc·Vec_u8 *from, bool some) {
    memset(to, 0, capacity);
    if (!some) return true;
    if (from->len >= capacity) return false;
    memcpy(to, from->ptr, from->len);
    return true;
}

// ---------------------------------------------------------------- the value packs: a group of fields each

#define DOT(a, b) a##·##b
#define SETTER(a, name) a##·##set_##name
#define SET_FIELD(G, type, name) SETTER(G, name)(g, m->name);
#define GET_FIELD(G, type, name) m->name = (type)DOT(G, name)(g);
// All the fields of `list` of the structure at `from` into the value pack at `to`, and back.
#define SET_GROUP(G, list, to, from) do { G *g = (to); const __typeof__(*(from)) *m = (from); list(SET_FIELD, G) } while (0)
#define GET_GROUP(G, list, from, to) do { const G *g = (from); __typeof__(*(to)) *m = (to); list(GET_FIELD, G) } while (0)

// ---------------------------------------------------------------- the handlers of the packs received

static void on_settings(gen·__·ZT703S_SavedSettings *p, gen·ZT703SStoredFile·Connection *c, gen·ZT703SStoredFile·Actor0 *a) {
    (void)c; (void)a;
    if (wanted != SETTINGS) return;
    zt_settings_t *s = into;
#define GROUP(member, group, list) GET_GROUP(gen·__·ZT703S_SavedSettings_##group, list, &p->member, &s->member);
    ZT_SETTINGS_GROUPS(GROUP)
#undef GROUP
    const gen·__·ZT703S_SavedSettings_Wires wires = gen·__·ZT703S_SavedSettings·wires(p);
    GET_GROUP(gen·__·ZT703S_SavedSettings_Wires, ZT_WIRES, &wires, &s->wires);
    s->timebase_ns = p->timebase_ns;
    s->generator_millihertz = p->generator_millihertz;
    s->scheme = p->scheme;
    s->spi_manual_start = p->spi_manual_start;
    s->can_difference_mv = p->can_difference_mv;
    GET(s->readouts, p, readouts);
    GET(s->scope_colors, p, scope_colors);
    GET(s->lin_lengths, p, lin_lengths);
    GET(s->meter_roles, p, meter_roles);
    taken = copy(s->awg_file, sizeof s->awg_file, &p->awg_file, p->awg_file_some);
}
static void on_settings_more(gen·__·ZT703S_SavedSettingsMore *p, gen·ZT703SStoredFile·Connection *c, gen·ZT703SStoredFile·Actor0 *a) {
    (void)c; (void)a;
    if (wanted != SETTINGS) return;
    zt_settings_t *s = into;
    zt_settings_more_t *m = &s->extra;
    m->trigger_holdoff_us = p->trigger_holdoff_us;
    m->dbm_custom = p->dbm_custom;
    m->beeper_pitch = p->beeper_pitch;
    m->beeper_duty = p->beeper_duty;
    m->lead_centi_ohm = p->lead_centi_ohm;
    m->offset_deci_c = p->offset_deci_c;
    m->probe_kinds = gen·__·ZT703S_SavedSettingsMore·probe_kinds(p);
    m->meter_tube = gen·__·ZT703S_SavedSettingsMore·meter_tube(p);
    m->clamp = gen·__·ZT703S_SavedSettingsMore·clamp(p);
    m->dbm_preset = gen·__·ZT703S_SavedSettingsMore·dbm_preset(p);
    m->temperature_sensor = gen·__·ZT703S_SavedSettingsMore·temperature_sensor(p);
    s->more = true;
}
static void on_theme_more(gen·__·ZT703S_SavedThemeMore *p, gen·ZT703SStoredFile·Connection *c, gen·ZT703SStoredFile·Actor0 *a) {
    (void)c; (void)a;
    if (wanted != THEME) return;
    zt_theme_t *s = into;
    GET(s->channel_filters, p, channel_filters);
    s->more = true;
}
static void on_qc(gen·__·ZT703S_SavedQc *p, gen·ZT703SStoredFile·Connection *c, gen·ZT703SStoredFile·Actor0 *a) {
    (void)c; (void)a;
    if (wanted != QC || !p->checks_some) return;
    zt_qc_t *s = into;
    for (int i = 0; i < ZT_CHECKS; ++i) GET_GROUP(gen·__·ZT703S_SavedQc_Check, ZT_CHECK, &p->checks[i], &s->checks[i]);
    GET(s->values, p, values);
    taken = true;
}
static void on_theme(gen·__·ZT703S_SavedTheme *p, gen·ZT703SStoredFile·Connection *c, gen·ZT703SStoredFile·Actor0 *a) {
    (void)c; (void)a;
    if (wanted != THEME || !p->elements_some) return;
    zt_theme_t *s = into;
    s->layout = gen·__·ZT703S_SavedTheme·layout(p);
    for (int i = 0; i < ZT_ELEMENTS; ++i) GET_GROUP(gen·__·ZT703S_SavedTheme_Element, ZT_ELEMENT, &p->elements[i], &s->elements[i]);
#define GROUP(member, group, list) GET_GROUP(gen·__·ZT703S_SavedTheme_##group, list, &p->member, &s->member);
    ZT_THEME_GROUPS(GROUP)
#undef GROUP
    GET(s->colors, p, colors);
    GET(s->element_colors, p, element_colors);
    taken = copy(s->icons[0], ZT_ICON, &p->scope_icon, p->scope_icon_some) &&
            copy(s->icons[1], ZT_ICON, &p->meter_icon, p->meter_icon_some) &&
            copy(s->icons[2], ZT_ICON, &p->generator_icon, p->generator_icon_some);
}
static void on_zero(gen·__·ZT703S_SavedZero *p, gen·ZT703SStoredFile·Connection *c, gen·ZT703SStoredFile·Actor0 *a) {
    (void)c; (void)a;
    if (wanted != ZERO) return;
    zt_zero_t *s = into;
    s->factory_crc = p->factory_crc;
    s->enabled = gen·__·ZT703S_SavedZero·enabled(p);
    GET(s->codes, p, codes);
    taken = true;
}
static void on_gain(gen·__·ZT703S_SavedGain *p, gen·ZT703SStoredFile·Connection *c, gen·ZT703SStoredFile·Actor0 *a) {
    (void)c; (void)a;
    if (wanted != GAIN) return;
    zt_gain_t *s = into;
    s->factory_crc = p->factory_crc;
    s->enabled = gen·__·ZT703S_SavedGain·enabled(p);
    GET(s->gain, p, gain);
    taken = true;
}
static void on_pwm(gen·__·ZT703S_SavedPwm *p, gen·ZT703SStoredFile·Connection *c, gen·ZT703SStoredFile·Actor0 *a) {
    (void)c; (void)a;
    if (wanted != PWM) return;
    zt_pwm_t *s = into;
    s->factory_crc = p->factory_crc;
    s->enabled = gen·__·ZT703S_SavedPwm·enabled(p);
    GET(s->compare, p, compare);
    taken = true;
}
static void on_interleave(gen·__·ZT703S_SavedInterleave *p, gen·ZT703SStoredFile·Connection *c, gen·ZT703SStoredFile·Actor0 *a) {
    (void)c; (void)a;
    if (wanted != INTERLEAVE || !p->clocks_some || p->count > ZT_CLOCKS) return;
    zt_interleave_t *s = into;
    s->factory_crc = p->factory_crc;
    s->enabled = gen·__·ZT703S_SavedInterleave·enabled(p);
    s->offset = p->offset;
    s->count = p->count;
    for (int i = 0; i < ZT_CLOCKS; ++i) {
        const gen·__·ZT703S_SavedInterleave_Clock *g = &p->clocks[i];
        s->clocks[i].core_mhz = gen·__·ZT703S_SavedInterleave_Clock·core_mhz(g);
        s->clocks[i].adc_divider = gen·__·ZT703S_SavedInterleave_Clock·adc_divider(g);
        s->clocks[i].offset = gen·__·ZT703S_SavedInterleave_Clock·offset(g);
    }
    taken = true;
}
static void on_match(gen·__·ZT703S_SavedMatch *p, gen·ZT703SStoredFile·Connection *c, gen·ZT703SStoredFile·Actor0 *a) {
    (void)c; (void)a;
    if (wanted != MATCH || !p->fronts_some || p->count > ZT_FRONTS) return;
    zt_match_t *s = into;
    s->factory_crc = p->factory_crc;
    s->count = p->count;
    for (int i = 0; i < ZT_FRONTS; ++i) {
        const gen·__·ZT703S_SavedMatch_Front *g = &p->fronts[i];
        s->fronts[i].clock_mhz = gen·__·ZT703S_SavedMatch_Front·clock_mhz(g);
        s->fronts[i].range_mv = gen·__·ZT703S_SavedMatch_Front·range_mv(g);
        s->fronts[i].position = gen·__·ZT703S_SavedMatch_Front·position(g);
        s->fronts[i].ac = gen·__·ZT703S_SavedMatch_Front·ac(g);
    }
    GET(s->serial, p, serial);
    GET(s->rates, p, rates);
    GET(s->taps, p, taps);
    taken = true;
}
static void on_guard(gen·__·ZT703S_SavedGuard p, gen·ZT703SStoredFile·Connection *c, gen·ZT703SStoredFile·Actor0 *a) {
    (void)c; (void)a;
    if (wanted != GUARD) return;
    zt_guard_t *s = into;
    s->profile = gen·__·ZT703S_SavedGuard·profile(&p);
    s->state = gen·__·ZT703S_SavedGuard·state(&p);
    taken = true;
}

// ---------------------------------------------------------------- the connection of one file

static void release_host(void *ctx) { gen·ZT703SStoredFile·Connection·release((gen·ZT703SStoredFile·Connection *)ctx); }

static void prepare(void) { // once: the handler lists of the generated code
    static bool ready;
    if (ready) return;
    ready = true;
#define ON(name, f) gen·ZT703SStoredFile·Actor0·Start·on_receive_d·##name##·add(f)
    ON(ZT703S_SavedSettings, on_settings);
    ON(ZT703S_SavedSettingsMore, on_settings_more);
    ON(ZT703S_SavedThemeMore, on_theme_more);
    ON(ZT703S_SavedQc, on_qc);
    ON(ZT703S_SavedTheme, on_theme);
    ON(ZT703S_SavedZero, on_zero);
    ON(ZT703S_SavedGain, on_gain);
    ON(ZT703S_SavedPwm, on_pwm);
    ON(ZT703S_SavedInterleave, on_interleave);
    ON(ZT703S_SavedMatch, on_match);
    ON(ZT703S_SavedGuard, on_guard);
#undef ON
}

// The connection sees the file as its External: always open, nothing to wake and no clock.
static void ext_keep(void *ctx) { (void)ctx; }
static adhoc·Connection·External·Weak ext_downgrade(void *ctx);
static adhoc·Connection·External ext_upgrade(void *ctx);
static bool ext_is_open(void *ctx) { (void)ctx; return true; }
static int32_t ext_timeout(void *ctx) { (void)ctx; return 0; }
static void ext_set_timeout(void *ctx, int32_t ms) { (void)ctx; (void)ms; }
static void ext_pulse(void *ctx, int64_t ms) { (void)ctx; (void)ms; }
static const adhoc·Connection·External·Vtbl ext_vtbl = {
    .retain = ext_keep, .release = ext_keep, .downgrade = ext_downgrade, .upgrade = ext_upgrade,
    .weak_release = ext_keep, .is_open = ext_is_open, .wake_transmit = ext_keep,
    .receive_timeout = ext_timeout, .set_receive_timeout = ext_set_timeout,
    .transmit_timeout = ext_timeout, .set_transmit_timeout = ext_set_timeout, .abort = ext_keep,
    .pulse = ext_pulse,
};
static adhoc·Connection·External·Weak ext_downgrade(void *ctx) { return (adhoc·Connection·External·Weak){&ext_vtbl, ctx}; }
static adhoc·Connection·External ext_upgrade(void *ctx) { return (adhoc·Connection·External){&ext_vtbl, ctx}; }

static gen·ZT703SStoredFile·Connection *open_file(void) {
    prepare();
    gen·ZT703SStoredFile·Connection *c = gen·ZT703SStoredFile·Connection·new(1U); // [SendQueue(2)]
    static int session;
    adhoc·Connection·External before = gen·ZT703SStoredFile·Connection·set_ext_connection(c, (adhoc·Connection·External){&ext_vtbl, &session});
    adhoc·Connection·External·release(&before);
    gen·ZT703SStoredFile·Connection·on_open(c);
    return c;
}
static void close_file(gen·ZT703SStoredFile·Connection *c) {
    adhoc·Connection·External before = gen·ZT703SStoredFile·Connection·set_ext_connection(c, adhoc·Connection·External·none());
    adhoc·Connection·External·release(&before);
    gen·ZT703SStoredFile·Connection·release(c);
}
// The pack queued by `send` as a file: its bytes and their CRC-32. 0 - it does not fit in `capacity`.
static size_t write_file(gen·ZT703SStoredFile·Connection *c, bool queued, uint8_t *out, size_t capacity) {
    size_t n = 0;
    bool fits = queued && capacity > 4;
    adhoc·connection·transmitter·Transmitter *transmitter =
        adhoc·connection·transmitter·Transmitter·boxed(gen·ZT703SStoredFile·Connection·as_txhost(gen·ZT703SStoredFile·Connection·retain(c)));
    adhoc·connection·transmitter·Transmitter·set_keys(transmitter, NULL);
    adhoc·BytesSrc source = gen·ZT703SStoredFile·Connection·chain_source(adhoc·connection·transmitter·Transmitter·into_box(transmitter, release_host));
    uint8_t span[SPAN];
    while (fits) {
        const ptrdiff_t got = adhoc·BytesSrc·read(source, span, sizeof span);
        if (got <= 0) break;
        fits = n + (size_t)got <= capacity - 4;
        if (fits) {
            memcpy(out + n, span, (size_t)got);
            n += (size_t)got;
        }
    }
    gen·ZT703SStoredFile·Connection·on_close(c);
    adhoc·BytesSrc·drop(&source);
    close_file(c);
    if (!fits || !n) return 0;
    const uint32_t crc = crc32(out, n);
    for (int i = 0; i < 4; ++i) out[n++] = (uint8_t)(crc >> (8 * i));
    return n;
}
static bool read_file(int kind, const uint8_t *in, size_t size, void *out) {
    if (size <= 4) return false;
    size -= 4;
    const uint32_t crc = (uint32_t)in[size] | (uint32_t)in[size + 1] << 8 | (uint32_t)in[size + 2] << 16 | (uint32_t)in[size + 3] << 24;
    if (crc != crc32(in, size)) return false;
    gen·ZT703SStoredFile·Connection *c = open_file();
    void *room;
    adhoc·connection·receiver·Receiver *receiver = adhoc·connection·receiver·Receiver·boxed_room(sizeof(gen·ZT703SStoredFile·Receiver), &room);
    adhoc·connection·receiver·Receiver·init(receiver, gen·ZT703SStoredFile·Receiver·init_host((gen·ZT703SStoredFile·Receiver *)room, c),
                                            gen·ZT703SStoredFile·Receiver·ID_BYTES, NULL);
    adhoc·connection·receiver·Receiver·set_keys(receiver, NULL);
    adhoc·BytesDst sink = gen·ZT703SStoredFile·Connection·chain_sink(adhoc·connection·receiver·Receiver·into_box(receiver));
    wanted = kind;
    into = out;
    taken = false;
    const bool whole = adhoc·BytesDst·on_bytes(sink, in, size);
    gen·ZT703SStoredFile·Connection·on_close(c);
    adhoc·BytesDst·drop(&sink);
    close_file(c);
    wanted = NONE;
    return whole && taken;
}

// ---------------------------------------------------------------- files.h

size_t zt_save_settings(const zt_settings_t *s, uint8_t *out, size_t capacity) {
    gen·__·ZT703S_SavedSettings *p = &sent.settings;
    gen·__·ZT703S_SavedSettings·init(p);
#define GROUP(member, group, list) SET_GROUP(gen·__·ZT703S_SavedSettings_##group, list, &p->member, &s->member);
    ZT_SETTINGS_GROUPS(GROUP)
#undef GROUP
    gen·__·ZT703S_SavedSettings_Wires wires = gen·__·ZT703S_SavedSettings_Wires·from_u64(0);
    SET_GROUP(gen·__·ZT703S_SavedSettings_Wires, ZT_WIRES, &wires, &s->wires);
    gen·__·ZT703S_SavedSettings·set_wires(p, wires);
    p->timebase_ns = s->timebase_ns;
    p->generator_millihertz = s->generator_millihertz;
    p->scheme = s->scheme;
    p->spi_manual_start = s->spi_manual_start;
    p->can_difference_mv = s->can_difference_mv;
    PUT(p, readouts, s->readouts);
    PUT(p, scope_colors, s->scope_colors);
    PUT(p, lin_lengths, s->lin_lengths);
    PUT(p, meter_roles, s->meter_roles);
    lend(&p->awg_file, &p->awg_file_some, s->awg_file, sizeof s->awg_file);
    gen·__·ZT703S_SavedSettingsMore *q = &sent_more.settings;
    gen·__·ZT703S_SavedSettingsMore·init(q);
    const zt_settings_more_t *m = &s->extra;
    q->trigger_holdoff_us = m->trigger_holdoff_us;
    q->dbm_custom = m->dbm_custom;
    q->beeper_pitch = m->beeper_pitch;
    q->beeper_duty = m->beeper_duty;
    q->lead_centi_ohm = m->lead_centi_ohm;
    q->offset_deci_c = m->offset_deci_c;
    gen·__·ZT703S_SavedSettingsMore·set_probe_kinds(q, m->probe_kinds);
    gen·__·ZT703S_SavedSettingsMore·set_meter_tube(q, m->meter_tube);
    gen·__·ZT703S_SavedSettingsMore·set_clamp(q, m->clamp);
    gen·__·ZT703S_SavedSettingsMore·set_dbm_preset(q, m->dbm_preset);
    gen·__·ZT703S_SavedSettingsMore·set_temperature_sensor(q, m->temperature_sensor);
    gen·ZT703SStoredFile·Connection *c = open_file();
    const bool queued = gen·ZT703SStoredFile·Actor0·Start·send_ZT703S_SavedSettings(p, c) &&
                        gen·ZT703SStoredFile·Actor0·Start·send_ZT703S_SavedSettingsMore(q, c);
    return write_file(c, queued, out, capacity);
}
size_t zt_save_qc(const zt_qc_t *s, uint8_t *out, size_t capacity) {
    gen·__·ZT703S_SavedQc *p = &sent.qc;
    gen·__·ZT703S_SavedQc·init(p);
    for (int i = 0; i < ZT_CHECKS; ++i) SET_GROUP(gen·__·ZT703S_SavedQc_Check, ZT_CHECK, &p->checks[i], &s->checks[i]);
    p->checks_some = true;
    PUT(p, values, s->values);
    gen·ZT703SStoredFile·Connection *c = open_file();
    return write_file(c, gen·ZT703SStoredFile·Actor0·Start·send_ZT703S_SavedQc(p, c), out, capacity);
}
size_t zt_save_theme(const zt_theme_t *s, uint8_t *out, size_t capacity) {
    gen·__·ZT703S_SavedTheme *p = &sent.theme;
    gen·__·ZT703S_SavedTheme·init(p);
    gen·__·ZT703S_SavedTheme·set_layout(p, s->layout);
    for (int i = 0; i < ZT_ELEMENTS; ++i) SET_GROUP(gen·__·ZT703S_SavedTheme_Element, ZT_ELEMENT, &p->elements[i], &s->elements[i]);
    p->elements_some = true;
#define GROUP(member, group, list) SET_GROUP(gen·__·ZT703S_SavedTheme_##group, list, &p->member, &s->member);
    ZT_THEME_GROUPS(GROUP)
#undef GROUP
    PUT(p, colors, s->colors);
    PUT(p, element_colors, s->element_colors);
    lend(&p->scope_icon, &p->scope_icon_some, s->icons[0], ZT_ICON);
    lend(&p->meter_icon, &p->meter_icon_some, s->icons[1], ZT_ICON);
    lend(&p->generator_icon, &p->generator_icon_some, s->icons[2], ZT_ICON);
    gen·__·ZT703S_SavedThemeMore *q = &sent_more.theme;
    gen·__·ZT703S_SavedThemeMore·init(q);
    PUT(q, channel_filters, s->channel_filters);
    gen·ZT703SStoredFile·Connection *c = open_file();
    const bool queued = gen·ZT703SStoredFile·Actor0·Start·send_ZT703S_SavedTheme(p, c) &&
                        gen·ZT703SStoredFile·Actor0·Start·send_ZT703S_SavedThemeMore(q, c);
    return write_file(c, queued, out, capacity);
}
size_t zt_save_zero(const zt_zero_t *s, uint8_t *out, size_t capacity) {
    gen·__·ZT703S_SavedZero *p = &sent.zero;
    gen·__·ZT703S_SavedZero·init(p);
    p->factory_crc = s->factory_crc;
    gen·__·ZT703S_SavedZero·set_enabled(p, s->enabled);
    PUT(p, codes, s->codes);
    gen·ZT703SStoredFile·Connection *c = open_file();
    return write_file(c, gen·ZT703SStoredFile·Actor0·Start·send_ZT703S_SavedZero(p, c), out, capacity);
}
size_t zt_save_gain(const zt_gain_t *s, uint8_t *out, size_t capacity) {
    gen·__·ZT703S_SavedGain *p = &sent.gain;
    gen·__·ZT703S_SavedGain·init(p);
    p->factory_crc = s->factory_crc;
    gen·__·ZT703S_SavedGain·set_enabled(p, s->enabled);
    PUT(p, gain, s->gain);
    gen·ZT703SStoredFile·Connection *c = open_file();
    return write_file(c, gen·ZT703SStoredFile·Actor0·Start·send_ZT703S_SavedGain(p, c), out, capacity);
}
size_t zt_save_pwm(const zt_pwm_t *s, uint8_t *out, size_t capacity) {
    gen·__·ZT703S_SavedPwm *p = &sent.pwm;
    gen·__·ZT703S_SavedPwm·init(p);
    p->factory_crc = s->factory_crc;
    gen·__·ZT703S_SavedPwm·set_enabled(p, s->enabled);
    PUT(p, compare, s->compare);
    gen·ZT703SStoredFile·Connection *c = open_file();
    return write_file(c, gen·ZT703SStoredFile·Actor0·Start·send_ZT703S_SavedPwm(p, c), out, capacity);
}
size_t zt_save_interleave(const zt_interleave_t *s, uint8_t *out, size_t capacity) {
    gen·__·ZT703S_SavedInterleave *p = &sent.interleave;
    gen·__·ZT703S_SavedInterleave·init(p);
    p->factory_crc = s->factory_crc;
    gen·__·ZT703S_SavedInterleave·set_enabled(p, s->enabled);
    p->offset = s->offset;
    p->count = s->count;
    for (int i = 0; i < ZT_CLOCKS; ++i) {
        gen·__·ZT703S_SavedInterleave_Clock *g = &p->clocks[i];
        gen·__·ZT703S_SavedInterleave_Clock·set_core_mhz(g, s->clocks[i].core_mhz);
        gen·__·ZT703S_SavedInterleave_Clock·set_adc_divider(g, s->clocks[i].adc_divider);
        gen·__·ZT703S_SavedInterleave_Clock·set_offset(g, s->clocks[i].offset);
    }
    p->clocks_some = true;
    gen·ZT703SStoredFile·Connection *c = open_file();
    return write_file(c, gen·ZT703SStoredFile·Actor0·Start·send_ZT703S_SavedInterleave(p, c), out, capacity);
}
size_t zt_save_match(const zt_match_t *s, uint8_t *out, size_t capacity) {
    gen·__·ZT703S_SavedMatch *p = &sent.match;
    gen·__·ZT703S_SavedMatch·init(p);
    p->factory_crc = s->factory_crc;
    p->count = s->count;
    for (int i = 0; i < ZT_FRONTS; ++i) {
        gen·__·ZT703S_SavedMatch_Front *g = &p->fronts[i];
        gen·__·ZT703S_SavedMatch_Front·set_clock_mhz(g, s->fronts[i].clock_mhz);
        gen·__·ZT703S_SavedMatch_Front·set_range_mv(g, s->fronts[i].range_mv);
        gen·__·ZT703S_SavedMatch_Front·set_position(g, s->fronts[i].position);
        gen·__·ZT703S_SavedMatch_Front·set_ac(g, s->fronts[i].ac);
    }
    p->fronts_some = true;
    PUT(p, serial, s->serial);
    PUT(p, rates, s->rates);
    PUT(p, taps, s->taps);
    gen·ZT703SStoredFile·Connection *c = open_file();
    return write_file(c, gen·ZT703SStoredFile·Actor0·Start·send_ZT703S_SavedMatch(p, c), out, capacity);
}
size_t zt_save_guard(const zt_guard_t *s, uint8_t *out, size_t capacity) {
    gen·__·ZT703S_SavedGuard p = gen·__·ZT703S_SavedGuard·from_u64(0);
    gen·__·ZT703S_SavedGuard·set_profile(&p, s->profile);
    gen·__·ZT703S_SavedGuard·set_state(&p, s->state);
    gen·ZT703SStoredFile·Connection *c = open_file();
    return write_file(c, gen·ZT703SStoredFile·Actor0·Start·send_ZT703S_SavedGuard(p, c), out, capacity);
}

#define LOAD(name, kind) \
    bool zt_load_##name(const uint8_t *in, size_t size, zt_##name##_t *out) { \
        memset(out, 0, sizeof *out); \
        return read_file(kind, in, size, out); \
    }
LOAD(settings, SETTINGS)
LOAD(qc, QC)
LOAD(theme, THEME)
LOAD(zero, ZERO)
LOAD(gain, GAIN)
LOAD(pwm, PWM)
LOAD(interleave, INTERLEAVE)
LOAD(match, MATCH)
LOAD(guard, GUARD)
