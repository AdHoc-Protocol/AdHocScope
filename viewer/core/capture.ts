// The common data packs out of what a driver holds: a Viewer.Capture of codes on a grid, a StreamStart. A data file
// keeps them, the other viewers are shown them.

import Viewer from "../../common/typescript/protocol/Viewer/gen/Viewer";
import { bitsOf } from "./panel.ts";

/** One input of a capture: `codes` in units of 1 / `divisor` of a code, `peak` of them an instant ( 1, or 2: the
    lowest and the highest ). */
export interface Coded {
    channel: number; codes: ArrayLike<number>;
    nv_per_code: number; zero_q8: number; probe_tenths: number;
    /** The first instant, ticks from the trigger, and ticks from one to the next. */
    first: number; period: number;
}

export function slot(channel: number, kind: Viewer.SlotKind, nv: number, zero_q8: number, probe_tenths: number, delay = 0): Viewer.Slot {
    const s = new Viewer.Slot();
    s.channel = channel;
    s.kind = kind;
    s.nv_per_code = Math.round(nv);
    s.zero_q8 = Math.round(zero_q8);
    s.probe_tenths = probe_tenths;
    s.delay = delay;
    return s;
}

/** Instants of a window of at most `most` around the trigger, of `length` of them: where it begins. */
const around = (length: number, trigger: number, most: number): number =>
    Math.min(Math.max(0, trigger - (most >> 1)), Math.max(0, length - most));

export function block(tick_hz: number, one: Coded, peak: number, format: Viewer.SampleFormat.U8 | Viewer.SampleFormat.U16, divisor: number): Viewer.Block {
    const b = new Viewer.Block(), bytes = format === Viewer.SampleFormat.U8 ? 1 : 2;
    const groups = Math.floor(one.codes.length / peak), most = Math.floor(Viewer.MAX_BLOCK_BYTES / bytes / peak);
    const from = around(groups, Math.round(-one.first / one.period), most), n = Math.min(groups, most);
    b.tick_hz = tick_hz;
    b.period = one.period;
    b.start = one.first + from * one.period;
    b.format = format;
    b.divisor = divisor;
    const slots = b.slots_new(peak);
    for (let k = 0; k < peak; k++)
        slots[k] = slot(one.channel, peak === 1 ? Viewer.SlotKind.Value : k ? Viewer.SlotKind.Max : Viewer.SlotKind.Min, one.nv_per_code, one.zero_q8, one.probe_tenths);
    const out = b.codes_new(n * peak * bytes).array();
    for (let i = 0, at = from * peak; i < n * peak; i++, at++) {
        const v = one.codes[at];
        if (bytes === 1) out[i] = v;
        else { out[2 * i] = v; out[2 * i + 1] = v >> 8; }
    }
    return b;
}

const widthOf = (lines: number): number => lines <= 1 ? 1 : lines <= 2 ? 2 : lines <= 4 ? 4 : lines <= 8 ? 8 : 16;

/** The bits of the lines of `pins`, `width` of them a sample, one sample after another, the low bit of a byte first. */
export function packLines(states: ArrayLike<number>, pins: readonly number[], width: number, out: Uint8Array): void {
    for (let i = 0; i < states.length; i++) {
        let v = 0;
        for (let k = 0; k < pins.length; k++) v |= (states[i] >>> pins[k] & 1) << k;
        const at = i * width;
        if (width === 16) { out[at >> 3] = v; out[(at >> 3) + 1] = v >> 8; }
        else out[at >> 3] |= v << (at & 7);
    }
}

/** The logic lines `pins` of `samples` on their instants. */
export function lines(tick_hz: number, pins: number, samples: Uint16Array, first: number, period: number): Viewer.Lines {
    const list = bitsOf(pins), width = widthOf(list.length), most = Math.floor(Viewer.MAX_BLOCK_BYTES * 8 / width);
    const from = around(samples.length, Math.round(-first / period), most), some = samples.subarray(from, from + most);
    const l = new Viewer.Lines();
    l.tick_hz = tick_hz;
    l.period = period;
    l.start = first + from * period;
    l.lines = pins;
    l.width = width;
    l.samples = some.length;
    packLines(some, list, width, l.bits_new(Math.ceil(some.length * width / 8)).array().fill(0));
    return l;
}
