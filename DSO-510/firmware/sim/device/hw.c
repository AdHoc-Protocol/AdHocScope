/* The virtual instrument: the hardware under the firmware, for the PC.

   The signal on the input is the generator's own output ( a cable from BNC to BNC ), sampled in real time through
   the range, coupling and offset the firmware sets. The serial port is a TCP port on the loopback interface: a
   client that connects has opened the port, one that leaves has closed it. The user volume is in memory;
   DSO_FLASH=file keeps the flash there between runs ( written when the instrument powers off or restarts ).
   DSO_PAGE=file  is copied to the volume as DSO510.WEB at the start, as onto the drive over USB.

   dso-device            port 5510, DSO_PORT=n for another.  DSO_SCREEN=file.ppm writes the screen there twice a second.
   SIGUSR1 presses the Run key ( not on Windows ). */
#include "pc.h"
#include <signal.h>
#include <stdio.h>
#include <string.h>
#include <math.h>
#include "board.h"
#include "adc.h"
#include "frontend.h"
#include "gendac.h"
#include "testsig.h"
#include "panel.h"
#include "spiflash.h"
#include "fake_spiflash.h"
#include "update.h"
#include "crc32.h"
#include "usbd.h"
#include "cal.h"
#include "units.h"
#include "heap.h"
#include "ff.h"
#include "webfile.h"
#include "keys.h"

int sim_net_busy(void);                               /* w5500_sim.c */
volatile uint32_t host_wdt;
const uint32_t host_cal_page[CAL_PAGE_WORDS] = {0};
extern uint16_t sim_fb[240][320];

/* ---------------------------------------------------------------- time */

static uint64_t t_start;
static double seconds(void) { return (double)(pc_microseconds() - t_start) / 1e6; }
uint32_t millis(void) { return (uint32_t)(seconds() * 1000.0); }
void delay_ms(uint32_t ms) {
    for (uint32_t t0 = millis(); millis() - t0 < ms; ) { board_idle(); pc_sleep_ms(1); }
}

/* ---------------------------------------------------------------- the generator and the input */

static const uint16_t *dac_tab;
static uint16_t dac_n;
static double dac_rate;

void gendac_init(void) {}
void gendac_load(const uint16_t *tab, uint16_t n, uint16_t psc, uint16_t arr) {
    dac_tab = tab;
    dac_n = n;
    dac_rate = 240e6 / ((double)(psc + 1) * (double)(arr + 1));
}
void gendac_hold(void) { dac_n = 0; }
void gendac_off(void) { dac_n = 0; }

static int fe_range = 3, fe_dc = 1;
static uint16_t fe_pwm;
void fe_init(void) {}
void fe_set_range(int r) { fe_range = r; }
void fe_set_coupling_dc(int dc) { fe_dc = dc; }
void fe_set_offset_pwm(uint16_t pwm) { fe_pwm = pwm; }

static double input_volts(double t) {
    if (!dac_n) return 0.0;
    uint32_t i = (uint32_t)fmod(t * dac_rate, (double)dac_n);
    return (double)dac_tab[i] * 3.1 / 4095.0;
}

/* The code of 0 V for the offset PWM in use: the default calibration, inverted. */
static double zero_code(void) {
    cal_t c;
    cal_defaults(&c);
    int lo = c.lo[0][fe_range], hi = c.hi[0][fe_range];
    if (hi == lo) return 128.0;
    return 128.0 + (((double)fe_pwm - lo) * 200.0 / (hi - lo) - 100.0);
}

static void sample(uint8_t *out, uint32_t n, double t0, double rate) {
    static uint32_t noise = 0x12345678u;
    double vpc = (double)vdiv_mv[fe_range] / 1000.0 / 25.0, zero = zero_code(), mean = 0.0;
    if (!fe_dc && dac_n) {
        for (int i = 0; i < dac_n; i++) mean += dac_tab[i];
        mean = mean / dac_n * 3.1 / 4095.0;
    }
    for (uint32_t i = 0; i < n; i++) {
        noise ^= noise << 13; noise ^= noise >> 17; noise ^= noise << 5;
        double code = zero + (input_volts(t0 + i / rate) - mean) / vpc + ((int)(noise % 3u) - 1) * 0.4;
        out[i] = code < 0 ? 0 : code > 255 ? 255 : (uint8_t)(code + 0.5);
    }
}

/* ---------------------------------------------------------------- the converter */

static double rate_hz = 1e6, armed_t;
static uint8_t *cap_buf;
static uint32_t cap_n;
static uint8_t *ring_buf;
static uint32_t ring_len, ring_done;
static double ring_t0;
static void (*ring_hook)(const uint8_t *half, uint32_t n);
void adc_ring_hook(void (*hook)(const uint8_t *half, uint32_t n)) { ring_hook = hook; }

void adc_init(void) {}
void adc_set_rate(uint16_t psc, uint16_t arr) { rate_hz = 240e6 / ((double)(psc + 1) * (double)(arr + 1)); }
void adc_start(uint8_t *buf, uint16_t n) { cap_buf = buf; cap_n = n; armed_t = seconds(); }
int adc_done(void) {
    if (!cap_buf) return 1;
    if (seconds() - armed_t < cap_n / rate_hz) return 0;
    sample(cap_buf, cap_n, armed_t, rate_hz);
    cap_buf = 0;
    return 1;
}
void adc_abort(void) { cap_buf = 0; ring_buf = 0; }

void adc_ring_hold(int hold) { (void)hold; }     /* the readings are made when asked, never under a copy */
void adc_ring_start(uint8_t *buf, uint16_t n) { ring_buf = buf; ring_len = n; ring_done = 0; ring_t0 = seconds(); }
uint32_t adc_ring_completed(void) {
    if (!ring_buf) return ring_done;
    uint32_t half = ring_len / 2;
    double per = half / rate_hz;
    uint32_t due = (uint32_t)((seconds() - ring_t0) / per);
    /* what a stalled loop lost stays lost; a hook takes every half, as the interrupt of the instrument does */
    if (due - ring_done > 2u && !ring_hook) ring_done = due - 2u;
    if (due - ring_done > 64u) ring_done = due - 64u;
    while (ring_done < due && ring_buf) {
        uint8_t *p = ring_buf + (ring_done % 2u) * half;
        sample(p, half, ring_t0 + ring_done * per, rate_hz);
        ring_done++;
        if (ring_hook) ring_hook(p, half);
    }
    return ring_done;
}

static uint8_t ilv_keep[4][1300];
static int ilv_streams;
void adc_ilv_enter(void) {}
void adc_ilv_start(uint8_t *raw, uint16_t per, int streams) {
    static uint8_t all[4 * 1300];
    (void)raw;
    ilv_streams = streams;
    sample(all, (uint32_t)per * streams, seconds(), 12e6 * streams);
    for (int k = 0; k < streams; k++)
        for (int j = 0; j < per; j++) ilv_keep[k][j] = all[j * streams + k];
}
int adc_ilv_done(void) { return 1; }
const uint8_t *adc_ilv_stream(int k) { return ilv_keep[k]; }

/* ---------------------------------------------------------------- board and panel */

void cal_out_init(void) {}
void dac2_bias_init(void) {}
void gen_sine_init(uint16_t arr) { (void)arr; }
void gen_set_arr(uint16_t arr) { (void)arr; }
#ifdef _WIN32
void keys_init(void) {}
uint32_t keys_read(void) { return 0; }
#else
static volatile sig_atomic_t run_pressed;
static void press_run(int signal_number) { (void)signal_number; run_pressed = 1; }
void keys_init(void) { signal(SIGUSR1, press_run); }
uint32_t keys_read(void) {                             /* held for 100 ms: past the debounce, short of a long press */
    static uint32_t until;
    if (run_pressed) { run_pressed = 0; until = millis() + 100; }
    return (int32_t)(until - millis()) > 0 ? KEY_BIT(KEY_RUN) : 0;
}
#endif
void batt_adc_init(void) {}
uint16_t batt_adc_read(void) { return 2420; }                    /* 3.90 V */
void backlight(int on) { printf("backlight %s\n", on ? "on" : "off"); }
void backlight_level(int percent) {
    static int last = -1;
    if (percent != last) printf("backlight %d %%\n", last = percent);
}
void beep(uint32_t ms) { printf("beep %u ms\n", (unsigned)ms); }
void beep_tick(void) {}
static void flash_keep(void);
void power_off(void) { puts("power off"); flash_keep(); exit(0); }


/* ---------------------------------------------------------------- firmware update */

static uint8_t image[UPDATE_MAX];
static uint32_t image_len;
static int image_bad;

int update_begin(void) { image_len = 0; image_bad = 0; return 0; }
int update_write(const uint8_t *p, uint32_t n) {
    if (image_bad || n > UPDATE_MAX - image_len) { image_bad = 1; return -1; }
    memcpy(image + image_len, p, n);
    image_len += n;
    return 0;
}
int update_finish(uint32_t crc) {
    if (image_bad || image_len < 8 || crc32_add(0, image, image_len) != crc) return -1;
    uint32_t sp, reset;
    memcpy(&sp, image, 4);
    memcpy(&reset, image + 4, 4);
    if ((sp & 0xFFF00000u) != 0x20000000u) return -1;
    if (reset < UPDATE_APP_ADDR || reset >= UPDATE_APP_ADDR + image_len) return -1;
    return 0;
}
void update_apply(void) { printf("update installed: %u bytes, restarting\n", (unsigned)image_len); flash_keep(); exit(0); }

/* ---------------------------------------------------------------- the serial port as a TCP port */

static SOCKET listener = INVALID_SOCKET, client = INVALID_SOCKET;
static uint8_t tx_mem[4096], in_mem[2048];          /* the FIFOs of the port */
static bytefifo_t tx, in;
static uint8_t out[4096];
static int out_len, out_at;
static uint32_t session;

static void drop_client(void) {
    if (client == INVALID_SOCKET) return;
    closesocket(client);
    client = INVALID_SOCKET;
    session++;
    out_len = out_at = 0;
    puts("client left");
}

static void port_poll(void) {
    if (client == INVALID_SOCKET) {
        client = accept(listener, 0, 0);
        if (client == INVALID_SOCKET) return;
        pc_nonblocking(client);
        bf_clear(&tx);
        bf_clear(&in);
        session++;
        puts("client connected");
    }
    for (;;) {
        if (out_at == out_len) {
            out_len = (int)bf_read(&tx, out, sizeof out);
            out_at = 0;
            if (!out_len) return;
        }
        int n = send(client, (const char *)out + out_at, out_len - out_at, PC_NOSIGNAL);
        if (n <= 0) {
            if (n < 0 && pc_would_block()) return;
            drop_client();
            return;
        }
        out_at += n;
    }
}

int usbd_cdc_open(void) { return client != INVALID_SOCKET; }
bytefifo_t *usbd_cdc_txfifo(void) { return &tx; }
uint32_t usbd_cdc_read(uint8_t *p, uint32_t max) {
    if (client == INVALID_SOCKET) return 0;
    int n = recv(client, (char *)p, (int)max, 0);
    if (n > 0) return (uint32_t)n;
    if (n == 0 || !pc_would_block()) drop_client();
    return 0;
}
const uint8_t *usbd_cdc_rx_peek(uint32_t *n) {
    uint32_t room;
    uint8_t *at = bf_reserve(&in, &room);
    if (room) bf_commit(&in, usbd_cdc_read(at, room));
    return bf_peek(&in, n);
}
void usbd_cdc_rx_consume(uint32_t n) { bf_consume(&in, n); }
uint32_t usbd_cdc_session(void) { return session; }
void usbd_cdc_rx_skip(void) {}
void usbd_cdc_tx_drop(void) { bf_clear(&tx); out_len = out_at = 0; }
void usbd_cdc_kick(void) { if (client != INVALID_SOCKET) port_poll(); }

void usbd_init(msc_t *m) { (void)m; }
void usbd_poll(void) {
    static uint32_t drawn;
    static const char *screen;
    static int asked;
    port_poll();
    if (out_at == out_len && !bf_used(&tx) && !sim_net_busy()) pc_sleep_ms(1);   /* the firmware never sleeps: give the PC its processor */
    fflush(stdout);
    if (!asked) { asked = 1; screen = getenv("DSO_SCREEN"); }
    if (screen && millis() - drawn >= 500) {
        drawn = millis();
        FILE *f = fopen(screen, "wb");
        if (f) {
            fputs("P6\n320 240\n255\n", f);
            for (int y = 0; y < 240; y++)
                for (int x = 0; x < 320; x++) {
                    uint16_t c = sim_fb[y][x];
                    fputc((c >> 11) << 3, f); fputc((c >> 5 & 63) << 2, f); fputc((c & 31) << 3, f);
                }
            fclose(f);
        }
    }
}
void usbd_detach(void) {}
void usbd_attach(void) {}
int usbd_host(void) { return 0; }
int usbd_configured(void) { return 1; }

/* ---------------------------------------------------------------- memory of the protocol */

extern void *sim_malloc(size_t n);
static size_t least = (size_t)-1;

static void watch(void) {
    size_t f = heap_free_bytes();
    if (f < least) { least = f; printf("heap: %u bytes free at the least\n", (unsigned)f); }
}
void *sim_malloc(size_t n) {
    void *p = heap_alloc(n);
    if (!p) printf("heap: no room for %u bytes\n", (unsigned)n);
    watch();
    return p;
}
void sim_free(void *p) { heap_free(p); }
void *sim_calloc(size_t count, size_t size) {
    void *p = sim_malloc(count * size);
    if (p) memset(p, 0, count * size);
    return p;
}
void *sim_recalloc(void *p, size_t count, size_t size) {
    if (!p) return sim_calloc(count, size);
    size_t have = heap_size_of(p), want = count * size;
    void *q = sim_calloc(1, want);
    if (q) { memcpy(q, p, have < want ? have : want); heap_free(p); }
    return q;
}

/* keyring.c tells the TCP transport how to open keys; the instrument has no TCP transport. */
void adhoc·network·TCP·external_connection·keyring_doors(const void *doors) { (void)doors; }

/* ---------------------------------------------------------------- start */

static int tcp_port = 5510;

static void format_volume(void) {
    static uint8_t work[4096];
    static FATFS fs;
    fake_flash_reset(0xFF);
    MKFS_PARM opt = {FM_FAT, 2, 0, 512, 4096};
    if (f_mkfs("", &opt, work, sizeof work) != FR_OK) puts("the volume could not be formatted");
    (void)fs;
}

#define FLASH_BYTES (8u * 1024 * 1024)

static void flash_keep(void) {
    const char *path = getenv("DSO_FLASH");
    FILE *f = path ? fopen(path, "wb") : NULL;
    if (!f) return;
    fwrite(fake_flash_mem(), 1, FLASH_BYTES, f);
    fclose(f);
}

/* The flash of the last run, or a freshly formatted volume. */
static void flash_start(void) {
    const char *path = getenv("DSO_FLASH");
    FILE *f = path ? fopen(path, "rb") : NULL;
    if (f) {
        size_t n = fread(fake_flash_mem(), 1, FLASH_BYTES, f);
        fclose(f);
        if (n == FLASH_BYTES) return;
    }
    format_volume();
}

/* The page of the network port, copied to the drive as a user does over USB. */
static void page_copy(void) {
    const char *path = getenv("DSO_PAGE");
    if (!path) return;
    static FATFS fs;
    static FIL out;
    static uint8_t piece[4096];
    FILE *in = fopen(path, "rb");
    int ok = in && f_mount(&fs, "", 1) == FR_OK && f_open(&out, WEBFILE_NAME, FA_WRITE | FA_CREATE_ALWAYS) == FR_OK;
    for (size_t n; ok && (n = fread(piece, 1, sizeof piece, in)) > 0; ) {
        UINT done = 0;
        ok = f_write(&out, piece, (UINT)n, &done) == FR_OK && done == n;
    }
    if (ok) ok = f_close(&out) == FR_OK;
    f_mount(0, "", 0);
    if (in) fclose(in);
    printf("%s %s\n", path, ok ? "is on the drive" : "could not be copied to the drive");
}

void board_init(void) {
    t_start = pc_microseconds();
    flash_start();
    page_copy();
    bf_init(&tx, tx_mem, sizeof tx_mem);
    bf_init(&in, in_mem, sizeof in_mem);
    pc_net_start();
    listener = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
    pc_reusable(listener);
    struct sockaddr_in a = {0};
    a.sin_family = AF_INET;
    a.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
    const char *p = getenv("DSO_PORT");
    if (p) tcp_port = atoi(p);
    a.sin_port = htons((uint16_t)tcp_port);
    if (bind(listener, (struct sockaddr *)&a, sizeof a) || listen(listener, 1)) {
        printf("port %d is busy\n", tcp_port);
        exit(1);
    }
    pc_nonblocking(listener);
    printf("virtual DSO-510 on 127.0.0.1:%d\n", tcp_port);
    fflush(stdout);
}
