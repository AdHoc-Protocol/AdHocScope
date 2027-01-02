// Forced into protocol/lib/network/failure.c: its console handler prints even with ADHOC_STDIO 0, and the two
// calls would drag newlib's stdio into the firmware. The firmware prints nothing.
#include <stdio.h>
#define printf(...) ((int)0)
#define fflush(stream) ((int)0)
