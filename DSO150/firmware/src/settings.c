/* The part of front.h that is arithmetic: the nominal scale of each range and the defaults. Shared with the PC build. */
#include "front.h"

settings_t settings;

/* Feedback network of the input amplifiers: two input dividers, then a selector of six gains. */
float front_uv_nominal(uint32_t range) {
    static const uint8_t g3[6] = {1, 2, 4, 10, 20, 40};
    if (!range || range >= FRONT_RANGES) range = 1;
    const float g1 = range <= 6 ? 10.f / 11.f : 10.f / 1100.f;
    const float g2 = 2.f, g4 = 1.f + 1000.f / 130.f;
    return (float)g3[(range - 1u) % 6u] / (g1 * g2 * g4) * (3300000.f / 4095.f);
}

void settings_defaults(void) {
    for (uint32_t i = 0; i < FRONT_RANGES; i++) settings.zero_dc[i] = settings.zero_ac[i] = 2048;
    settings.gain = 1.f;
    settings.encoder_reversed = 0;
}
