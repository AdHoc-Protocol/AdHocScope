// Forced into lib/network/failure.c: its console handler prints even with ADHOC_STDIO 0, and the two calls drag
// newlib's stdio tables into the firmware. The firmware prints nothing: what it has to tell goes as packs.
#include <stdio.h>
#define printf(...) ((int)0)
#define fflush(stream) ((int)0)
