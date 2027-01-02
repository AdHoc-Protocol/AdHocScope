// The AdHoc session with a client over the USB CDC port ( common/protocol/AdHocScope.cs, connection FNIRSI2C23TLink ).
// Everything here but remote_transmit runs in the main loop.
#pragma once
#include <stdbool.h>
#include <stdint.h>

// For usb_msc.c. remote_open opens the session while the host holds the port open and closes it otherwise;
// remote_poll does that and queues what is due. The USB interrupt must be off around both.
// remote_work does what takes the drive or waits for its time; the USB interrupt must be on.
// remote_receive takes the bytes of one OUT packet.
// remote_transmit is called by the USB interrupt: the next bytes to send, at most `room`.
void remote_open(bool host_open);
void remote_poll(bool host_open);
void remote_receive(const uint8_t *data, uint32_t len);
void remote_work(void);
uint32_t remote_transmit(uint8_t *out, uint32_t room);

// For ui.c. remote_holds: the Frame on the wire still reads this capture buffer. remote_watches: a client takes captures,
// readings or settings, so the instrument's own screen is not needed; remote_takes_frames: captures are wanted.
bool remote_holds(const uint8_t *samples);
bool remote_watches(void);
bool remote_takes_frames(void);
void remote_note_info(void);                  // the calibration changed
void remote_note_screenshot(uint8_t result);  // a screenshot_save_t
void remote_note_zero(bool ok);               // the auto zero a client started is over
