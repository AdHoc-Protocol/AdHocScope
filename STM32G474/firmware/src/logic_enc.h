/* The stream of the digital lines, made small: either what toggles and when ( edges ), or every instant as the bits of
   the lines taken ( packed ) - the records choose by what the signal did just before. Records wait in a store of bytes
   until the link takes them, so a burst faster than the link is not lost while the store has room. No hardware here:
   the same code runs in the checks on a PC. */
#pragma once
#include <stdint.h>

#define LOGIC_DATA      1536u                   /* data of a record at the most: Logic.data of the description */
#define LOGIC_INSTANTS  32768u                  /* instants of a record at the most */
#define LOGIC_MARGIN    128u                    /* room for the edges of one instant at the most */

enum { LOGIC_PACKED, LOGIC_EDGES };             /* LogicCode of the description */

typedef struct {                                /* the data follows it */
    uint32_t first_index;                       /* the number of its first instant */
    uint32_t lost;                              /* instants not sent right before it */
    uint16_t instants, first, edges, bytes;     /* first - the lines at the first instant */
    uint8_t code, order, spare[2];
} logic_head_t;

typedef struct {
    uint16_t mask;                              /* the lines taken: bit n - PBn */
    uint8_t lines, line_bits, runs;
    uint8_t index[16];                          /* by PB: its number among the taken ones */
    struct { uint16_t take; uint8_t down; } run[8]; /* packed: the taken lines brought together */
    uint8_t code, order;                        /* of the next record */

    logic_head_t *head;                         /* the open record, 0 - none */
    uint8_t *out, *end;
    uint32_t acc, fill;                         /* bits not stored yet */
    uint32_t last;                              /* edges: the instant of the change before */
    uint32_t changes;                           /* packed: instants that differ from the one before */
    uint16_t state;

    uint8_t *store;                             /* records one after another, a ring */
    uint32_t size, write, next, read, wrap, count, pending;
} logic_enc_t;

/* `mask` - the lines, not 0; `store` aligned to 4, at least two records long. */
void logic_start(logic_enc_t *e, uint16_t mask, uint8_t *store, uint32_t size);

/* Takes up to n instants ( port states ) that follow the ones taken before, gives back how many: 0 - the store is full.
   `first_index` is the number of s[0]; *lost - instants missing before it, noted in the record it begins and cleared. */
uint32_t logic_feed(logic_enc_t *e, const uint16_t *s, uint32_t n, uint32_t first_index, uint32_t *lost);

/* Ends the open record, if there is one: before a gap, or for it to go out. */
void logic_close(logic_enc_t *e);

/* The next record to send, 0 - none; it stays where it is until logic_sent. */
const logic_head_t *logic_next(logic_enc_t *e);

/* The oldest record given by logic_next is gone: its room is free. */
void logic_sent(logic_enc_t *e);
