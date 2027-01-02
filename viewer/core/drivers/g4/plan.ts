// The sampling a time base asks of the STM32G474 family: the clocks and the converters are chosen by the chip facts.

import { bitsOf } from "../../panel.ts";
import { COLUMNS, type Settings } from "../../device.ts";
import type { Chip } from "./chip.ts";
import type { Horizontal } from "./scope.ts";

/** What the panel asks of the sampling; the clocks and the converters are chosen elsewhere. */
export type Plan = Omit<Horizontal, "overclock">;

/** Samples one screen takes where the converters are fast enough, screens in a record, and the longest record asked. */
const PER_SCREEN = 2000, SCREENS = 4, LONGEST = 32768;
/** A repeating signal is put together out of captures up to this many times finer than they are taken: ets.ts. */
const EQUIVALENT = 16;
/** Instants a second of one converter at its rated clock. */
const ONE_CONVERTER = 2833333;

/** What of the instrument the sampling depends on: the gains that are on and the wires of the assembly. */
export interface Limits { gained: number; joined: readonly number[] }

/** `tdiv_ns` - the time a division of the panel; `overclock` - of the chip's converters and core. */
export function plan(chip: Chip, s: Settings, tdiv_ns: number, acquireName: string, limits: Limits): Plan {
    const screen = 10 * tdiv_ns * 1e-9;
    const analog = bitsOf(s.inputs).length;
    const wanted = (analog ? PER_SCREEN : 2 * PER_SCREEN) / screen;
    // beyond the rated clocks the instrument is overclocked; beyond that a repeating signal is put together by ets.ts
    const top = chip.topRate(s.inputs, limits.gained, analog ? 3 : 2, limits.joined);
    const rate = Math.max(1, Math.round(Math.min(wanted, top)));
    const asked = analog && !s.lines ? Math.max(1, Math.round(Math.min(wanted, top * EQUIVALENT))) : rate;
    const most = Math.min(LONGEST, Math.floor(chip.MEMORY / Math.max(1, analog + (s.lines ? 1 : 0))));
    const across = rate * screen; // samples on the screen
    // a slow screen is not waited for four times over
    const screens = screen >= 0.2 ? 1.25 : SCREENS;
    const length = Math.min(most, Math.max(64, Math.round(across * screens)));
    const pretrigger = Math.min(1000, Math.max(0, Math.round(s.position / COLUMNS * across / length * 1000)));
    return { inputs: s.inputs, logic: s.lines, rate_hz: asked, length, pretrigger_permille: pretrigger, acquire: acquisition(s, acquireName) };
}

/** The acquisition the instrument is told ( 0 Sample, 1 Average, 2 Peak ). While a trace is smoothed, its spare speed
    goes into averaging - where it has none, it takes single readings, as with Sample. */
export function acquisition(s: Pick<Settings, "inputs" | "channel">, acquireName: string): number {
    if (!s.inputs) return 0;
    if (acquireName === "Peak") return 2;
    if (acquireName === "Average") return 1;
    return bitsOf(s.inputs).some(i => s.channel[i].smoothing > 0) ? 1 : 0;
}

/** Readings behind each instant of a capture taken with Average at `rate`: the converter of the chip adds a power of two
    of them by itself, up to 256. */
export function boxcarOf(acquire: number, inputs: number, rate: number): number {
    return acquire === 1 && inputs && rate < ONE_CONVERTER ? Math.min(256, 1 << Math.floor(Math.log2(ONE_CONVERTER / rate))) : 1;
}

/** The trigger hysteresis, codes, after the DSO-510: an eighth of the swing - but no less than a quarter of it, held
    between 16 and 64 codes, so that a signal of a few dozen codes still triggers and the noise of an idle input not. */
export const hysteresisOf = (swingCodes: number): number =>
    Math.min(4095, Math.round(Math.max(swingCodes / 8, Math.min(64, Math.max(16, swingCodes / 4)))));
