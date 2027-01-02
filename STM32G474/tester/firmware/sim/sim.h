/* The simulator: the firmware on a computer, its bytes on stdin and stdout the way usb-pipe carries them. */
#pragma once

/* A part on the probes, probes are 1, 2, 3:
     R:1:2:4700            resistor
     C:1:2:1e-6[:esr]      capacitor
     L:1:2:1e-3[:ohms]     coil
     D:1:2  LED:1:2  SCHOTTKY:1:2                        anode, cathode
     NPN:b:c:e[:gain]  PNP:b:c:e[:gain]
     NMOS:g:d:s[:threshold]  PMOS:g:d:s[:threshold]
     NJFET:g:d:s[:pinch[:idss]]  PJFET:...
     SCR:g:anode:cathode   TRIAC:g:t2:t1
     F:hertz[:duty]        a signal on the counter input                                                            */
void sim_part(const char *text);

extern int sim_busy;            /* the hardware was used since the loop last looked */
extern int sim_pressed;         /* the button: set by a press, cleared when the firmware sees it */
