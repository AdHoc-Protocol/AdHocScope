// What the drivers of the instruments with one analog input share: the logic line read from it above a threshold, and
// the common Capture of a record. Such an instrument has no digital input of its own.

import Viewer from "../../../common/typescript/protocol/Viewer/gen/Viewer";
import { block, lines as packedLines } from "../capture.ts";

/** The middle of the first `n` codes and their swing, where they swing at least by `least`; else undefined. */
export function middle(codes: ArrayLike<number>, n: number, least: number): { at: number; swing: number } | undefined {
    if (n <= 0) return undefined;
    let low = codes[0], high = low;
    for (let i = 1; i < n; i++) {
        const c = codes[i];
        if (c < low) low = c;
        else if (c > high) high = c;
    }
    return high - low >= least ? { at: (low + high) >> 1, swing: high - low } : undefined;
}

export class AnalogLine {
    private high: boolean | undefined;

    /** A new record: its first sample says the level by itself. */
    begin(): void { this.high = undefined; }

    /** out[i] - the line at codes[i], i < n: it rises at `up` or above and falls below `down`; a record begins high at
        `start` or above. */
    read(codes: ArrayLike<number>, n: number, up: number, down: number, start: number, out: Uint16Array): void {
        if (n <= 0) return;
        let high = this.high ?? codes[0] >= start;
        for (let i = 0; i < n; i++) {
            const c = codes[i];
            high = high ? c >= down : c >= up;
            out[i] = high ? 1 : 0;
        }
        this.high = high;
    }
}

/** The one input of a record: codes in units of 1 / `divisor` of a code; `peak` 2 - the lowest and the highest of each
    instant in turn. */
export interface Trace {
    codes: ArrayLike<number>; format: Viewer.SampleFormat.U8 | Viewer.SampleFormat.U16; divisor: number;
    nv_per_code: number; zero_q8: number; probe_tenths: number;
    peak?: 1 | 2;
}

/** A record of the input and of its line, either of which may be left out, on one grid: `first` and `period` in ticks
    from the trigger. */
export function captureOf(record: number, triggered: boolean, tick_hz: number, first: number, period: number,
    trace: Trace | undefined, line: Uint16Array | undefined): Viewer.Capture {
    const c = new Viewer.Capture();
    c.record = record >>> 0;
    c.triggered = triggered;
    const blocks = c.blocks_new(trace ? 1 : 0);
    if (trace)
        blocks[0] = block(tick_hz, {
            channel: 0, codes: trace.codes, nv_per_code: trace.nv_per_code, zero_q8: trace.zero_q8, probe_tenths: trace.probe_tenths,
            first, period,
        }, trace.peak ?? 1, trace.format, trace.divisor);
    if (line) c.lines = packedLines(tick_hz, 1, line, first, period);
    return c;
}
