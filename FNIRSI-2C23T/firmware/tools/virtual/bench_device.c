// The virtual instrument of the tree being measured ( device.c, found in -I tools/virtual ), and the one thing the
// measurement needs from inside ui.c. Built by virtual.mk in place of device.c.
#include "device.c"

// The session sends a Frame of every capture: a new number makes the record at hand one to send, nothing is drawn.
void vdev_new_capture(void) { ++scope_frame_id; }
