// What the expressions of a source ( source.ts ) need of a trace: its ends and where it crosses a level
// ( common/csharp/Search.cs, Measure.cs ). The samples are of single precision, and so is the arithmetic on them: the
// numbers come out as the tool's. Pure.

export function range(v: Float32Array, from = 0, to = v.length): [number, number] {
    let min = 3.4028234663852886e38, max = -3.4028234663852886e38;
    for (let i = from; i < to; i++) {
        const x = v[i];
        if (x < min) min = x;
        if (x > max) max = x;
    }
    return [min, max];
}

/** Volts of one step the histogram of levels counts in: one code of a 12-bit converter over 3.3 V. */
const STEP = 3.3 / 4095;

export const hysteresis = (pp: number): number => Math.max(pp / 8, Math.min(4 * STEP, Math.max(STEP, pp / 4)));

/** Rising ( dir 1 ) or falling ( dir -1 ) crossings of a level, armed `hyst` beyond it, interpolated. */
export function crossings(v: Float32Array, level: number, hyst: number, dir = 1): number[] {
    const found: number[] = [];
    let armed = false;
    for (let i = 0; i < v.length; i++) {
        const x = (v[i] - level) * dir;
        if (x <= -hyst) armed = true;
        else if (armed && x >= 0) {
            armed = false;
            const before = i > 0 ? (v[i - 1] - level) * dir : x;
            found.push(i > 0 && x !== before ? i - 1 - before / (x - before) : i);
        }
    }
    return found;
}
