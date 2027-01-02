#include "keys.h"

#define DEBOUNCE 20u                 /* ms */
#define LONG_MS  800u
#define REPEAT   120u                /* of the Up and Down buttons of the FNIRSI variant */

static volatile uint8_t ring[16], head, tail;

void keys_push(uint8_t key) {
    const uint8_t next = (uint8_t)((head + 1u) & 15u);
    if (next != tail) { ring[head] = key; head = next; }
}

uint8_t keys_get(void) {
    if (tail == head) return KEY_NONE;
    const uint8_t key = ring[tail];
    tail = (uint8_t)((tail + 1u) & 15u);
    return key;
}

void keys_sample(uint32_t buttons, uint32_t phases) {
    static uint32_t state, seen, since[7], held[7];
    static uint8_t told[7];

    for (uint32_t i = 0; i < 7; i++) {
        const uint32_t bit = 1u << i;
        if ((buttons & bit) != (seen & bit)) { seen ^= bit; since[i] = 0; }
        else if (since[i] < DEBOUNCE) since[i]++;
        if (since[i] == DEBOUNCE && (state & bit) != (seen & bit)) {
            state ^= bit;
            if (state & bit) {
                held[i] = 0; told[i] = 0;
                if (bit == B_UP) keys_push(KEY_TURN_UP);
                if (bit == B_DOWN) keys_push(KEY_TURN_DOWN);
            } else if (i < 5 && !told[i]) keys_push((uint8_t)(KEY_VDIV + i));
        } else if (state & bit) {
            held[i]++;
            if (i < 5) {
                if (!told[i] && held[i] == LONG_MS) { told[i] = 1; keys_push((uint8_t)(KEY_VDIV_LONG + i)); }
            } else if (held[i] > LONG_MS && !(held[i] % REPEAT))
                keys_push(bit == B_UP ? KEY_TURN_UP : KEY_TURN_DOWN);
        }
    }

    /* The knob: a step of the quadrature code adds or takes a quarter; a rest is where both phases agree. A bounce
       goes forth and back and leaves nothing. */
    static const int8_t STEP[16] = {0, 1, -1, 0, -1, 0, 0, 1, 1, 0, 0, -1, 0, -1, 1, 0};
    static uint8_t was = 3;
    static int8_t quarters;
    if (phases == was) return;
    quarters = (int8_t)(quarters + STEP[was << 2 | phases]);
    was = (uint8_t)phases;
#ifdef ENCODER_FULL_STEP
    if (phases != 3) return;
#else
    if (phases != 0 && phases != 3) return;
#endif
    if (quarters >= 2) keys_push(KEY_TURN_UP);
    else if (quarters <= -2) keys_push(KEY_TURN_DOWN);
    quarters = 0;
}
