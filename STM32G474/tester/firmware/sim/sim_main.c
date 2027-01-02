/* What app.c needs of the board: the clocks, the restarts, the calibration and the USB - here stdin and stdout. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#ifdef _WIN32
#include <fcntl.h>
#include <io.h>
#include <windows.h>
#else
#include <poll.h>
#include <time.h>
#include <unistd.h>
#endif
#include "clock.h"
#include "usb.h"
#include "store.h"
#include "sim.h"
#undef main                             /* the build renames the main of the firmware, not this one */

uint32_t core_hz = 170000000u, hse_hz = 8000000u;
volatile uint32_t ticks_ms;

int firmware_main(void);

int main(int argc, char **argv) {
    for (int i = 1; i < argc; i++) sim_part(argv[i]);
    return firmware_main();
}

void clock_init(void) {
#ifdef _WIN32
    _setmode(_fileno(stdin), _O_BINARY);
    _setmode(_fileno(stdout), _O_BINARY);
#endif
}

void delay_us(uint32_t us) { (void)us; }

__attribute__((noreturn)) void restart(void) { exit(0); }
__attribute__((noreturn)) void bootloader_restart(void) { exit(0); }

/* ---------------------------------------------------------------- the calibration: in a file, when one is named */

store_cal_t cal;

void store_load(void) {
    const char *name = getenv("TESTER_SIM_CAL");
    FILE *f = name ? fopen(name, "rb") : NULL;
    if (!f) return;
    if (fread(&cal, 1, sizeof cal, f) != sizeof cal) memset(&cal, 0, sizeof cal);
    fclose(f);
}

int store_save(void) {
    const char *name = getenv("TESTER_SIM_CAL");
    if (!name) return 1;
    FILE *f = fopen(name, "wb");
    if (!f) return 0;
    const int ok = fwrite(&cal, 1, sizeof cal, f) == sizeof cal;
    fclose(f);
    return ok;
}

/* ---------------------------------------------------------------- the USB */

static uint8_t record[0x10000 + 2];
static uint32_t have, at, size;         /* bytes of the record read; of it handed to the firmware; its length */
static uint8_t packet[64];
static uint32_t session = 1;

/* A record is a length of 16 bits and that many bytes from the program. Two lengths are not bytes but what happens to
   the board: */
#define NEW_SESSION 0u          /* the program closes the port and opens it again, the instrument running on */
#define PRESS 0xFFFFu           /* the button is pressed */

void usb_init(void) { }
int usb_open(void) { return 1; }
uint32_t usb_session(void) { return session; }
int usb_wants_bootloader(void) { return 0; }

/* Bytes of stdin that wait, -1: it is closed. */
static int waiting(void) {
#ifdef _WIN32
    DWORD n = 0;
    return PeekNamedPipe(GetStdHandle(STD_INPUT_HANDLE), NULL, 0, NULL, &n, NULL) ? (int)n : -1;
#else
    struct pollfd p = {0, POLLIN, 0};
    return poll(&p, 1, 0) > 0 ? 1 : 0;
#endif
}

static void take(uint8_t *to, uint32_t n) {
    for (uint32_t got = 0; got < n; ) {
#ifdef _WIN32
        const int r = _read(0, to + got, n - got);
#else
        const int r = (int)read(0, to + got, n - got);
#endif
        if (r <= 0) exit(0);
        got += (uint32_t)r;
    }
}

uint32_t usb_read(const uint8_t **bytes) {
    if (at >= size) {
        const int n = waiting();
        if (n < 0) exit(0);
        if (n == 0) {
            if (!sim_busy) {
#ifdef _WIN32
                Sleep(1);
#else
                usleep(1000);
#endif
            }
            sim_busy = 0;
            ticks_ms++;
            return 0;
        }
        uint8_t head[2];
        take(head, 2);
        size = head[0] | (uint32_t)head[1] << 8;
        at = 0;
        if (size == NEW_SESSION) session++;
        else if (size == PRESS) { size = 0; sim_pressed = 1; }
        else take(record, size);
    }
    const uint32_t n = size - at < 64 ? size - at : 64;
    *bytes = record + at;
    have = n;
    return n;
}

void usb_read_done(void) { at += have; }

uint8_t *usb_tx_room(void) { return packet; }

void usb_send(uint32_t n) {
    if (!n) return;
    if (fwrite(packet, 1, n, stdout) != n) exit(0);
    fflush(stdout);
}
