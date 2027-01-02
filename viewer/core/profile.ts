// The Profile of an instrument from its constants of the description; a driver changes what the constants do not say.

import type { Instrument } from "../../common/typescript/core/instrument.ts";
import type { GeneratorProfile, Profile } from "./device.ts";

/** Volts a division of the screen where the instrument says its ranges as spans of the converter. */
const VDIV_OF_SPANS = [5, 10, 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000];

export const present = (channels: readonly string[]): number =>
    channels.reduce((mask, name, i) => name ? mask | 1 << i : mask, 0);

export function profileOf(c: Instrument, more: Partial<Profile> = {}): Profile {
    const waveforms = c.WAVEFORMS ?? [];
    const generator: GeneratorProfile | undefined = waveforms.length ? {
        name: "Generator",
        waveforms,
        min_hz: (c.GEN_MIN_MHZ ?? 1000) / 1000,
        max_hz: (c.GEN_MAX_MHZ ?? 1_000_000_000) / 1000,
        min_vpp: (c.GEN_MIN_AMPLITUDE_MV ?? 3300) / 1000,
        max_vpp: (c.GEN_MAX_AMPLITUDE_MV ?? 3300) / 1000,
        offset: false, duty: waveforms.includes("Square"), table: 0,
    } : undefined;
    const vdiv = c.UV_PER_DIV ? [...new Set(c.UV_PER_DIV.filter(u => u).map(u => u / 1000))].sort((a, b) => a - b) : VDIV_OF_SPANS;
    return {
        instrument: c,
        channels: c.CHANNELS,
        available: present(c.CHANNELS),
        lines: c.LINES ?? [],
        linesFromAnalog: !!c.LINES && c.LINES.length <= c.CHANNELS.length,
        vdiv_mv: vdiv,
        tdiv_ns: [...new Set(c.PS_PER_DIV.map(ps => ps / 1000))].sort((a, b) => a - b),
        divisions_x: c.DIVISIONS_X, divisions_y: c.DIVISIONS_Y,
        couplings: c.COUPLINGS ?? ["AC", "DC"],
        probes: c.PROBE_TENTHS.map(t => t / 10),
        acquires: ["Sample", "Average", "Peak"],
        trigger_modes: c.TRIGGER_MODES,
        trigger_types: c.TRIGGER_TYPES,
        slopes: c.SLOPES,
        trigger_inputs: 0,
        generators: generator ? [generator] : [],
        meter_functions: c.METER_FUNCTIONS ?? [],
        counter: c.COUNTER,
        force_trigger: c.FORCE_TRIGGER,
        firmware_update: c.FIRMWARE_UPDATE,
        ...more,
    };
}
