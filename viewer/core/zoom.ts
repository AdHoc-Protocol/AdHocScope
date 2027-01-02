// The zoom windows: parts of the record, each shown larger in a window of its own. The arithmetic of them and the one
// place their samples come from. No DOM; page/zoom.ts draws and takes the pointer.
//
// A part ( span ) is held by its times in seconds from the trigger, so it stays put from capture to capture. What its
// window shows of it is held in shares of the span, so a span that is moved keeps the zoom inside it.

import type { Frame } from "./dsp.ts";

/** As many windows as there are colours to tell them apart. */
export const MOST_ZOOMS = 6;
/** The finest inner zoom: a window shows no less than this share of its span. */
const LEAST_SHARE = 1 / 1000;

/** A window on the page, in shares of the width and height of the page. */
export interface Box { x: number; y: number; width: number; height: number }

export interface ZoomSpan {
    n: number;                  // 1 ... MOST_ZOOMS
    from: number; to: number;   // seconds from the trigger
    a: number; b: number;       // the part of the span the window shows, 0 <= a < b <= 1
    box: Box;
}

/** The lowest number no window has; undefined: all are taken. */
export function freeNumber(taken: readonly number[]): number | undefined {
    for (let n = 1; n <= MOST_ZOOMS; n++) if (!taken.includes(n)) return n;
    return undefined;
}

/** The part a new window takes of the screen [ x0, x1 ]: a tenth of it, each at a place of its own. */
export function newSpan(n: number, x0: number, x1: number): [from: number, to: number] {
    const width = x1 - x0, places = [0.45, 0.2, 0.7, 0.32, 0.57, 0.82], at = x0 + width * places[(n - 1) % places.length];
    return [at - width * 0.05, at + width * 0.05];
}

/** The span moved so that it begins at `from`, its width kept, held within `low` ... `high`. */
export function moved(s: ZoomSpan, from: number, low: number, high: number): [number, number] {
    const width = s.to - s.from, at = Math.min(Math.max(from, low), Math.max(low, high - width));
    return [at, at + width];
}

/** The span with its end at `to`, no narrower than `least` and no wider than `most`. */
export function resized(s: ZoomSpan, to: number, least: number, most: number): [number, number] {
    return [s.from, s.from + Math.min(most, Math.max(least, to - s.from))];
}

/** The part of a span a window shows after it is magnified by `factor` around the point at `at`, a share of the
    window; a factor below 1 shows more of it, the whole of the span at most. */
export function zoomedInside(a: number, b: number, at: number, factor: number): [number, number] {
    const width = Math.min(1, Math.max(LEAST_SHARE, (b - a) / factor)), held = a + at * (b - a);
    const from = Math.min(1 - width, Math.max(0, held - at * width));
    return [from, from + width];
}

/** The same part moved by `by` shares of the window: a drag inside it. */
export function pannedInside(a: number, b: number, by: number): [number, number] {
    const width = b - a, from = Math.min(1 - width, Math.max(0, a + by * width));
    return [from, from + width];
}

/** The seconds a window shows. */
export function seen(s: ZoomSpan): [number, number] {
    const width = s.to - s.from;
    return [s.from + s.a * width, s.from + s.b * width];
}

/** Where a time stands on a screen [ x0, x1 ] of `w` pixels: off it, pinned at the edge it left by ( -1, 1 ). */
export function placeOf(time: number, x0: number, x1: number, w: number): { x: number; side: -1 | 0 | 1 } {
    const x = (time - x0) / (x1 - x0) * w;
    return x < 0 ? { x: 0, side: -1 } : x > w ? { x: w, side: 1 } : { x, side: 0 };
}

// ------------------------------------------------------------------------------------------------ the samples

/** Samples of one series: sample i was taken at start + i * step seconds from the trigger. `pairs`: two values of a
    time, the lowest and the highest ( peak detect, packed records ). */
export interface Samples { values: ArrayLike<number>; start: number; step: number; pairs: boolean }

/** Where a window takes the samples of input `c` from, or of digital line `c - line0` ( `line0` = the number of
    inputs ). The one place of it: of the capture on the screen, or of the part an instrument cut finer for the window,
    made into a frame of its own ( serves ). */
export function samplesFor(f: Frame, c: number, line0: number, room: (n: number) => Float32Array): Samples | undefined {
    const step = 1 / f.rate, start = -f.triggerIndex * step, pairs = !!(f.peak || f.packed);
    if (c < line0) {
        const trace = f.traces[c];
        return trace && { values: trace.shown, start, step, pairs };
    }
    const bit = c - line0;
    if (!f.logic || !(f.lines >>> bit & 1)) return undefined;
    const out = room(f.logic.length), logic = f.logic;
    for (let i = 0; i < logic.length; i++) out[i] = logic[i] >> bit & 1;
    return { values: out, start, step, pairs };
}

/** While the instrument runs, a part cut of another capture than the one on the screen stands in for this long, ms: the
    part of a capture comes after it, and a window would go coarse and fine by turns. */
export const FRESH_MS = 700;

/** Whether `cut` - the samples an instrument sent of a part of a record, finer than the capture `f` - shows what a window
    of `t0` ... `t1` seconds is to show: it is of the same record, or - the instrument running - no older than FRESH_MS
    ( `age`, ms ); it is on the scale of the capture; and it holds all of the window the capture holds. */
export function serves(cut: Frame, age: number, running: boolean, f: Frame, t0: number, t1: number): boolean {
    if (f.recordNo === undefined || cut.recordNo !== f.recordNo && !(running && age < FRESH_MS)) return false;
    if (!f.traces.every((t, i) => !t || cut.traces[i]?.step === t.step)) return false;
    const extent = (of: Frame): [number, number] => {
        const n = of.traces.find(t => t)?.shown.length ?? 0, start = -of.triggerIndex / of.rate;
        return [start, start + n / of.rate];
    };
    const [from, to] = extent(cut), [first, last] = extent(f), slack = 2 / f.rate + 4 / cut.rate;
    return to > from && from <= Math.max(t0, first) + slack && to >= Math.min(t1, last) - slack;
}

/** Records longer than this are looked at through their extremes of blocks where a column takes many of them. */
const LONG = 1 << 17, BLOCKS = 1 << 13;

/** The lowest and the highest of every block of a long record: made once, asked for by every drawing that is wide. */
export class Extremes {
    private of: ArrayLike<number> | undefined;
    private readonly low = new Float32Array(BLOCKS);
    private readonly high = new Float32Array(BLOCKS);
    block = 0;

    take(values: ArrayLike<number>): boolean {
        if (values.length <= LONG) return false;
        if (this.of === values) return true;
        this.of = values;
        const n = values.length, m = this.block = Math.ceil(n / BLOCKS);
        for (let k = 0; k * m < n; k++) {
            let low = Infinity, high = -Infinity;
            for (let i = k * m, end = Math.min(n, i + m); i < end; i++) { const v = values[i]; if (v < low) low = v; if (v > high) high = v; }
            this.low[k] = low;
            this.high[k] = high;
        }
        return true;
    }

    range(from: number, to: number): [number, number] {
        let low = Infinity, high = -Infinity;
        for (let k = Math.floor(from / this.block); k * this.block < to; k++) {
            if (this.low[k] < low) low = this.low[k];
            if (this.high[k] > high) high = this.high[k];
        }
        return [low, high];
    }

    forget(): void { this.of = undefined; }
}

/** The lowest and the highest sample of every one of `count` columns over the seconds `t0` ... `t1`, for a picture
    that has fewer columns than samples. A column the record does not reach is NaN. Each column takes the last sample
    of the one before it too, so the trace has no holes at a step. */
export function columns(s: Samples, t0: number, t1: number, count: number, low: Float32Array, high: Float32Array, long?: Extremes): void {
    const n = s.values.length, per = (t1 - t0) / count / s.step, at = (t0 - s.start) / s.step;
    const blocks = long && per > 4 * (n / BLOCKS) && long.take(s.values) ? long : undefined;
    for (let col = 0; col < count; col++) {
        let from = Math.floor(at + col * per) - 1, to = Math.ceil(at + (col + 1) * per);
        from = Math.max(0, from);
        to = Math.min(n, to);
        if (from >= to) { low[col] = high[col] = NaN; continue; }
        if (blocks) { const [lo, hi] = blocks.range(from, to); low[col] = lo; high[col] = hi; continue; }
        let lo = Infinity, hi = -Infinity;
        for (let i = from; i < to; i++) { const v = s.values[i]; if (v < lo) lo = v; if (v > hi) hi = v; }
        low[col] = lo;
        high[col] = hi;
    }
}

/** How far apart the samples stand in a picture of `width` pixels over `t0` ... `t1`: of pairs, the pairs. */
export const spacingOf = (s: Samples, t0: number, t1: number, width: number): number => s.step * (s.pairs ? 2 : 1) / (t1 - t0) * width;
