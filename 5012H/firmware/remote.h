// The AdHoc session of the instrument: connection Usb of protocol/AdHocDSO5012H.cs between the serial port
// ( usb.h ) and the instrument ( scope.h, capture.h ). One client at a time, everything in the main loop.
#ifndef _REMOTE_H_
#define _REMOTE_H_

#include <stdbool.h>

void remote_init(void);
void remote_task(void); // after usb_task, every pass of the main loop
bool remote_key(int buttons); // keys as buttons_handler gets them; true - they only returned the dark screen

#endif // _REMOTE_H_
