/* The stream of the eight logic inputs alone, made small: either what toggles and when ( edges ), or every instant as
   it is ( packed ) - each record chooses by what the lines did in the one before. The data is that of the pack Logic.
   No hardware here. */
#pragma once
#include <stdint.h>

#define LOGIC_DATA      512u        /* data of a record at the most: Logic.data of the description */
#define LOGIC_INSTANTS  32768u      /* instants of a record at the most */
#define LOGIC_MARGIN    48u         /* room for eight edges of one instant at the most */

enum { LOGIC_PACKED, LOGIC_EDGES };         /* LogicCode of the description */

typedef struct {
    uint32_t first_index;           /* the number of its first instant */
    uint32_t lost;                  /* instants not sent right before it */
    uint16_t instants, edges, bytes;
    uint8_t first, order, code, spare[3];   /* first: the lines at the first instant */
    uint8_t data[LOGIC_DATA];
} logic_record_t;

typedef struct {
    logic_record_t *open;           /* the record being filled, 0 - none */
    uint8_t *out;
    uint32_t acc, fill;             /* edges: bits not stored yet */
    uint32_t last;                  /* edges: the instant of the change before */
    uint32_t changes;               /* packed: instants that differ from the one before */
    uint8_t state, code, order;     /* code and order: of the next record */
} logic_enc_t;

void logic_reset(logic_enc_t *e);
/* Begins `r` with the instant `first`, the number of which is `first_index`; `lost` instants are missing before it. */
void logic_open(logic_enc_t *e, logic_record_t *r, uint8_t first, uint32_t first_index, uint32_t lost);
/* Takes up to n instants that follow, gives back how many: fewer - the record is full. */
uint32_t logic_feed(logic_enc_t *e, const uint8_t *s, uint32_t n);
/* Ends the open record. */
void logic_close(logic_enc_t *e);
