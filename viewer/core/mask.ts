// The limits of a mask test made from a capture: in each column across the screen the lowest and the highest code the
// signal took there and in the columns around it, moved apart by a margin. No DOM.

import type { Limits } from "./device.ts";

/** Columns of the limits of a mask across the screen ( VDS3102.MASK_COLUMNS ). */
export const MASK_COLUMNS = 500;

/** `codes` - the samples of the screen ( of pairs both values ), signed codes of the converter; `vertical` - the margin in
    codes, `across` - in columns. */
export function maskOf(codes: ArrayLike<number>, vertical: number, across: number): Limits {
    const n = codes.length, low = new Float64Array(MASK_COLUMNS), high = new Float64Array(MASK_COLUMNS);
    for (let c = 0; c < MASK_COLUMNS; c++) {
        // a column takes two samples at the least: of pairs both, and a step between two samples falls in one column
        const from = Math.min(n - 1, Math.floor(c * n / MASK_COLUMNS)), to = Math.min(n, Math.max(Math.floor((c + 1) * n / MASK_COLUMNS), from + 2));
        let lo = 127, hi = -128;
        for (let i = from; i < to; i++) { lo = Math.min(lo, codes[i]); hi = Math.max(hi, codes[i]); }
        low[c] = lo;
        high[c] = hi;
    }
    const out: Limits = { low: new Int8Array(MASK_COLUMNS), high: new Int8Array(MASK_COLUMNS) };
    for (let c = 0; c < MASK_COLUMNS; c++) {
        let lo = 127, hi = -128;
        for (let k = Math.max(0, c - across); k <= Math.min(MASK_COLUMNS - 1, c + across); k++) { lo = Math.min(lo, low[k]); hi = Math.max(hi, high[k]); }
        out.low[c] = Math.max(-128, Math.floor(lo - vertical));
        out.high[c] = Math.min(127, Math.ceil(hi + vertical));
    }
    return out;
}
