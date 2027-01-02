#pragma once
#include <stdint.h>
#include "control.h"
#include "capmeta.h"
#include "measure.h"

/* The instrument side of the AdHoc protocol on the USB serial port and on the network ( DSO510 of common/protocol/AdHocScope.cs ).
   Commands change the scope state and come back to the main loop as the CHG_/ACT_ mask of control.h, so a
   remote change and a key press take one path. Everything here runs in the main context. */

/* Actions the main loop does that control.h has no bit for. */
#define ACT_REMOTE_SAVECFG 0x10000u
#define ACT_REMOTE_DELETE  0x20000u   /* remote_delete_number() */
#define ACT_REMOTE_UPDATE  0x40000u   /* the image is staged and checked: install it */
#define ACT_REMOTE_REFRAME 0x80000u   /* a client asked: send the capture on screen again ( a stopped scope ) */

typedef struct {
    scope_state_t *st;
    int  (*stream_start)(uint32_t rate_hz); /* 0, or -1 to refuse */
    void (*stream_stop)(void);
    void (*beep)(uint32_t ms);
    void (*info)(uint8_t *factory_cal, uint8_t *auto_zeroed);
    void (*health)(uint16_t *battery_mv, uint8_t *percent);
    int  (*page_begin)(void);        /* a new page is coming in: 0 - the drive is ours, or -1 */
    void (*page_end)(int problem);   /* after a page_begin() of 0: -1 - the page is in place, else a PROB_ code */
} remote_hooks_t;

/* Values of DSO510.Done.Action and DSO510.Problem.Code. */
enum { DONE_AUTOSET, DONE_AUTOZERO, DONE_SAVE_CAPTURE, DONE_SAVE_SETTINGS, DONE_RESET_SETTINGS, DONE_DELETE, DONE_UPDATE, DONE_PAGE };
enum { PROB_NO_CAPTURE, PROB_DRIVE_FULL, PROB_DRIVE_BUSY, PROB_DRIVE_ERROR, PROB_NO_SUCH_FILE, PROB_ZERO_FAILED,
       PROB_ADC_TIMEOUT, PROB_BUSY, PROB_BAD_IMAGE, PROB_USB_ONLY, PROB_CLIENTS_FULL, PROB_NO_NETWORK,
       PROB_TAKEN, PROB_BAD_PAGE };

void remote_init(const remote_hooks_t *h);
/* From inside long waits: keeps the link alive and finishes what is being sent; reads nothing, so no setting
   changes under the feet of the operation that waits. */
void remote_idle(void);
/* Moves bytes both ways, runs the handlers. Returns what the commands changed since the last call. */
uint32_t remote_poll(uint32_t gen_actual_mhz);
int  remote_streaming(void);                 /* the ADC belongs to the sample stream: no captures */
int  remote_connected(void);                 /* 0, 1 - a console on USB, 2 - on the network */
int  remote_updating(void);                  /* a firmware image or a page is coming in: leave the CPU to it */
/* What the client has subscribed to, bits; 0 - nothing, or no client. Anything here and the screen goes dark. */
enum { REMOTE_FRAMES = 1, REMOTE_MEASUREMENTS = 2, REMOTE_SETTINGS = 4, REMOTE_STREAM = 8 };
unsigned remote_subscribed(void);
void remote_drop_upload(void);               /* the volume is needed: a page that was coming in is dropped */
void remote_stop_stream(void);               /* the Run key ended the stream */
int  remote_take_key(kev_t *ev);             /* a key pressed from afar: handle it as one of the panel */
void remote_done(int action, int file_number);
void remote_problem(int code);
uint16_t remote_delete_number(void);
/* A capture was processed. rec stays untouched until remote_holds( rec ) is 0. */
void remote_frame(const uint8_t *rec, int n, const capmeta_t *m, const meas_t *meas, float volts_per_code);
int  remote_holds(const uint8_t *buf);
int  remote_frame_busy(void);                /* a frame is on its way: its record and finer part stay in use */

/* The sample stream. */
void remote_stream_scale(uint32_t rate_hz, int vdiv, int probe_x10, int coupling_dc, int zero_code);
/* Sends up to one pack of s[0..n) if none is on its way; returns the samples taken. fine: their finer part
   ( smooth.h ), 8-byte aligned, or 0. They stay in use until remote_stream_busy() is 0. */
uint32_t remote_stream_push(const uint8_t *s, const uint8_t *fine, uint32_t n);
int  remote_stream_busy(void);
void remote_stream_lost(uint32_t n);
void remote_stream_stats(uint32_t *sent, uint32_t *dropped);
