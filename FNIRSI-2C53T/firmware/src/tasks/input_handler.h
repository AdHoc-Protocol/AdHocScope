/*
 * OpenScope 2C53T - Input Handler
 *
 * Processes debounced button presses and dispatches actions
 * based on current device mode. Extracted from main.c to keep
 * the input task thin and the button logic testable.
 */

#ifndef INPUT_HANDLER_H
#define INPUT_HANDLER_H

#include "ui.h"
#include "FreeRTOS.h"
#include "queue.h"

/*
 * Handle a debounced button press.
 *
 * Reads the current device mode, scope state, and settings state
 * to determine the appropriate action. Sends display commands
 * via the provided queue.
 *
 * Returns the display command sent (or 0 if none).
 */
uint8_t input_handle_button(button_id_t button, QueueHandle_t display_queue);

/*
 * Handle OK press in settings menu (top-level and sub-menus).
 * Called internally by input_handle_button, but exposed for testing.
 */
void input_handle_settings_ok(void);

/* Auto power-off (util/auto_off.h), input task only.
 * input_auto_off_activity(): call for everything taken off the input queue.
 * Restarts the idle timer; returns true if a countdown was on screen and this
 * cancelled it, in which case the key is swallowed rather than acted on.
 * input_auto_off_service(): call every pass of the input loop. Shows the
 * countdown for the last 30 s and powers off at the end. Paused while USB is
 * enumerated by a host. */
bool input_auto_off_activity(QueueHandle_t display_queue);
void input_auto_off_service(QueueHandle_t display_queue);

/* What a key does, for code that asks for the result instead of the next step
 * ( remote/remote_device.c ). Input task only, as the keys. */
void input_set_mode(device_mode_t mode);              /* MENU: goes to `mode` */
bool input_trigger_source_set(uint8_t src);           /* false: the FPGA did not take it */
void input_trigger_source_follow(void);               /* after a channel was switched */
void input_set_persistence(bool on);
#ifdef FEATURE_FFT
void input_set_scope_view(scope_view_t view);
#endif
void input_power_off(void) __attribute__((noreturn)); /* orderly: stores the settings first */

#endif /* INPUT_HANDLER_H */
