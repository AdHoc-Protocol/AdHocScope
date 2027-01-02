// Forced into lib/network/failure.c: its console handler prints even with ADHOC_STDIO 0. The firmware prints
// nothing and links no stdio.
#include <stdio.h>
#define printf(...) ((int)0)
#define fflush(stream) ((int)0)
