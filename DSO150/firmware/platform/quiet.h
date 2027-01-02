/* lib/network/failure.c words its reports with printf; a microcontroller has no console: they are left out. */
#include <stdio.h>
#define printf(...) ((int)0)
#define fflush(s)   ((int)0)
