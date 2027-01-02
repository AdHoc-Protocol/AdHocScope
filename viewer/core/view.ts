// A window of a recording, as the program behind the gateway gives it ( common/tool/RecordIndex.cs ) and the page draws
// it ( page/session.ts ). A series is an analog input or a digital line: input n is series n, the line PBn is series
// LINE0 + n.

import { bitsOf, INPUTS } from "./panel.ts";

export const LINE0 = INPUTS;

/** The series of the masks, in their order: the inputs, then the lines. */
export const seriesOf = (inputs: number, lines: number): number[] => [...bitsOf(inputs), ...bitsOf(lines).map(n => LINE0 + n)];

/** A window of a recording as lines to draw ( NaN - nothing there ) and what their samples amount to. */
export interface View {
    from: number; to: number; seconds: number; startMs: number;
    inputs: number; lines: number;
    /** Of the points, the same for every series. */
    time: Float64Array;
    /** Series after series, each as long as `time`: volts, or 0 and 1 of a line. */
    value: Float32Array;
    /** By place of the series. */
    min: Float32Array; max: Float32Array; mean: Float32Array; rms: Float32Array;
    samples: number; lost: number; rate: number;
}

/** The bytes of a window ( RecordIndex.View ), little endian as every computer a browser runs on is. */
export function viewOf(bytes: ArrayBuffer): View {
    const [from, to, seconds, startMs, samples, lost, rate] = new Float64Array(bytes, 0, 7);
    const [inputs, lines, n, s] = new Uint32Array(bytes, 64, 4);
    const after = 80 + 8 * n, of = (k: number) => new Float32Array(bytes, after + 4 * s * (n + k), s);
    return {
        from, to, seconds, startMs, samples, lost, rate, inputs, lines,
        time: new Float64Array(bytes, 80, n),
        value: new Float32Array(bytes, after, s * n),
        min: of(0), max: of(1), mean: of(2), rms: of(3),
    };
}
