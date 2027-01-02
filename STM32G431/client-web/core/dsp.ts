// What the instrument does not do and the host does: codes into volts, smoothing, the measurements. Pure.

import { perDiv, LOGIC_HIGH, type ChannelSettings } from "./panel.ts";

/** One input of a capture, volts at the tip of the probe. */
export interface Trace {
    /** As read. */
    volts: Float32Array;
    /** Smoothed and coupled: what the screen draws and the measurements take. */
    shown: Float32Array;
    /** The window of the input at these settings: a sample at either end is off it. */
    low: number; high: number;
    /** Volts of one code of the converter. */
    step: number;
}

export interface Frame {
    /** Samples of the arrays a second: with Peak every instant holds two, the lowest and the highest. */
    rate: number;
    triggerIndex: number;
    triggered: boolean;
    triggerMode: number;
    peak: boolean;
    /** By input: undefined where the input is not taken. */
    traces: (Trace | undefined)[];
    /** PB0 .. PB15 on the instants of the traces; the bits of `lines` mean something. */
    logic?: Uint16Array;
    lines: number;
}

/** A line the tools of the page read: one input of a capture, or one line of the logic inputs. */
export interface Capture {
    samples: Float32Array; sampleRateHz: number; triggerIndex: number; triggerMode: number; triggered: boolean;
    low: number; high: number; step: number; ac: boolean;
    /** A digital line: its two levels are not volts and are not told. */
    logic?: boolean;
}

/** How to turn the codes of one input into volts at the tip: v = ( code - zero ) * step. */
export interface Ladder { zero: number; step: number }

export const ladderOf = (uv: number, zero: number, c: ChannelSettings): Ladder =>
    ({ zero, step: uv / 1e6 * (c.probe === 1 ? 10 : 1) });

/** An array that is filled again instead of made anew, grown to the largest length asked of it: whoever keeps what is
    in it copies it. The functions below take one to write into and give a new array without it. */
export class Reused {
    private held = new Float32Array(0);
    private view = this.held;
    of(n: number): Float32Array {
        if (this.held.length < n) this.view = this.held = new Float32Array(n);
        if (this.view.length !== n) this.view = this.held.subarray(0, n);
        return this.view;
    }
}
const made = (into: Reused | undefined, n: number) => into ? into.of(n) : new Float32Array(n);

/** Codes in sixteenths ( as the instrument sends them ) into volts. */
export function voltsOf(sixteenths: ArrayLike<number>, l: Ladder, stride = 1, from = 0, into?: Reused): Float32Array {
    const n = Math.floor((sixteenths.length - from + stride - 1) / stride), out = made(into, n);
    const step = l.step / 16, zero = l.zero * 16;
    for (let i = 0, k = from; i < n; i++, k += stride) out[i] = (sixteenths[k] - zero) * step;
    return out;
}

/** Upper bytes of the codes ( an 8-bit stream ) into volts. */
export function voltsOfHigh(high: ArrayLike<number>, l: Ladder, stride = 1, from = 0, into?: Reused): Float32Array {
    const n = Math.floor((high.length - from + stride - 1) / stride), out = made(into, n);
    for (let i = 0, k = from; i < n; i++, k += stride) out[i] = (high[k] * 16 + 8 - l.zero) * l.step;
    return out;
}

// ------------------------------------------------------------------------------------------------ smoothing

/* As the DSO-510 does it ( its firmware, core/smooth.c ). High resolution: an instant is the mean of several readings,
   free while the converter has speed to spare - here the instrument does that, as Acquire.Average. Enhanced
   resolution: what it could not add is done by a linear-phase FIR with a bell-shaped weighting, the filter lengths of
   the ERES of LeCroy - 0.5, 1 and 2 bits are 3, 5 and 25 taps. No overshoot, no ringing; the bandwidth goes down,
   -3 dB at about 0.13 / sigma of the sample rate. Levels aim at 1, 2 and 3 bits more. */

/** Half kernels, the centre first; the whole kernel sums to 1 << shift: [1 2 1], the binomial of 5 taps, Gaussians of
    sigma 2.26 and 4.51. */
const KERNELS: readonly { w: readonly number[]; shift: number }[] = [
    { w: [1], shift: 0 }, { w: [2, 1], shift: 2 }, { w: [6, 4, 1], shift: 4 },
    { w: [46, 42, 31, 19, 9, 4], shift: 8 }, { w: [90, 89, 83, 73, 61, 49, 38, 27, 19, 12, 8, 5, 3], shift: 10 },
];

/** The kernel ( 0: none ) a level still asks for when every instant already is the mean of `boxcar` readings. */
export function smoothKernel(level: number, boxcar: number): number {
    if (level <= 0) return 0;
    let got = 0; // half bits from the averaging: log2
    while ((2 << got) <= boxcar) got++;
    let half = 2 * level - got; // what the filter has to add
    // with no averaging every half bit is paid in bandwidth: the lighter levels stop earlier
    if (boxcar <= 1 && level < 3) half = level;
    return Math.min(4, Math.max(0, half));
}

/** The kernel over a whole record; the ends of the record repeat their value. */
export function smooth(v: Float32Array, kernel: number, into?: Reused): Float32Array {
    const n = v.length;
    if (kernel <= 0 || kernel >= KERNELS.length || !n) return v;
    const { w, shift } = KERNELS[kernel], r = w.length - 1, out = made(into, n), unit = 1 / (1 << shift);
    for (let i = 0; i < n; i++) {
        let acc = w[0] * v[i];
        for (let k = 1; k <= r; k++) acc += w[k] * (v[i < k ? 0 : i - k] + v[i + k < n ? i + k : n - 1]);
        out[i] = acc * unit;
    }
    return out;
}

/** The trace without its mean: a coupled input, on the host's side. `into` may give `v` itself. */
export function decoupled(v: Float32Array, into?: Reused): Float32Array {
    let sum = 0;
    for (let i = 0; i < v.length; i++) sum += v[i];
    const mean = sum / (v.length || 1), out = made(into, v.length);
    for (let i = 0; i < v.length; i++) out[i] = v[i] - mean;
    return out;
}

/** Taps of each kernel to either side of the centre. */
const HALF_WIDTH = [0, 1, 2, 5, 12];

/** Where `shown` stands more than `reach` off the measured `volts` there is an edge: the measured ones stay there and
 *  `half` points to either side, whose filtered values have the edge in them. */
export function keepEdges(shown: Float32Array, volts: Float32Array, reach: number, half: number): void {
    for (let i = 0, done = 0, ahead = 0; i < volts.length; i++) {
        if (shown[i] - volts[i] > reach || volts[i] - shown[i] > reach) {
            for (let j = Math.max(done, i - half); j < i; j++) shown[j] = volts[j];
            ahead = half + 1;
        }
        if (ahead > 0) { shown[i] = volts[i]; done = i + 1; ahead--; }
    }
}

/** `kernel` - of smoothKernel(). */
export function trace(volts: Float32Array, l: Ladder, c: ChannelSettings, kernel: number, into?: Reused): Trace {
    let shown = smooth(volts, kernel, into);
    // where the filter would move a point a fifth of a division off the measured one there is an edge, not noise
    if (shown !== volts) keepEdges(shown, volts, perDiv(c) / 5, HALF_WIDTH[kernel]);
    if (c.coupling === 0) shown = decoupled(shown, into);
    return { volts, shown, low: -l.zero * l.step, high: (4095 - l.zero) * l.step, step: l.step };
}

/** The line `bit` of the logic inputs as volts. */
export function lineOf(bytes: ArrayLike<number>, bit: number, into?: Reused): Float32Array {
    const out = made(into, bytes.length);
    for (let i = 0; i < out.length; i++) out[i] = bytes[i] >> bit & 1 ? LOGIC_HIGH : 0;
    return out;
}

/** The line of a capture the tools read: analog input `input`, or with `digital` the line `bit`. */
export function captureOf(f: Frame, digital: boolean, input: number, bit: number, ac: boolean, into?: Reused): Capture | undefined {
    const base = { sampleRateHz: f.rate, triggerIndex: f.triggerIndex, triggerMode: f.triggerMode, triggered: f.triggered };
    if (digital) return f.logic && { ...base, samples: lineOf(f.logic, bit, into), low: -1, high: LOGIC_HIGH + 1, step: LOGIC_HIGH / 4095, ac: false, logic: true };
    const t = f.traces[input];
    return t && { ...base, samples: f.peak ? inTurn(t.volts, into) : t.volts, low: t.low, high: t.high, step: t.step, ac };
}

/** Peak gives each instant its lowest and then its highest value. Read as samples one after another, a falling edge
    would cross the middle three times: the two are put in the order the signal was going. */
export function inTurn(volts: Float32Array, into?: Reused): Float32Array {
    const out = made(into, volts.length);
    out.set(volts);
    for (let i = 2; i + 1 < out.length; i += 2) {
        const before = out[i - 1], low = out[i], high = out[i + 1];
        if (Math.abs(before - high) < Math.abs(before - low)) { out[i] = high; out[i + 1] = low; }
    }
    return out;
}

// ------------------------------------------------------------------------------------------------ measurements

// The definitions of the DSO-510 ( its firmware, core/measure.c ). Its thresholds are counted in codes of an 8-bit
// converter, here `code`: a 256th of the scale, 16 codes of this one.

export const MEASUREMENTS = ["Frequency", "Period", "Duty +", "Duty −", "Width +", "Width −", "Max", "Min", "Peak to peak", "Amplitude", "RMS", "Average"] as const;
export const MEASUREMENT_UNITS = ["Hz", "s", "%", "%", "s", "s", "V", "V", "V", "V", "V", "V"] as const;

export interface Periodic {
    min: number; max: number; mean: number; rms: number; base: number; top: number;
    /** Seconds; undefined while fewer than two rising edges are seen. */
    period: number | undefined;
    /** The share of the periods at or above the middle. */
    duty: number | undefined;
}

/** Where a rising edge is at or after `from`: the first sample at or above `level` after one at or below `level - hyst`. */
function rising(v: ArrayLike<number>, from: number, level: number, hyst: number): number {
    let armed = false;
    for (let i = from; i < v.length; i++) {
        if (v[i] <= level - hyst) armed = true;
        else if (armed && v[i] >= level) return i;
    }
    return -1;
}

// the values the signal is at, counted: for every capture anew, in the same arrays
const BINS = 4096, count = new Uint32Array(BINS), total = new Float64Array(BINS);

/** `code` - a 256th of the scale in the units of `v`. Over whole periods where there are some. */
export function analyse(v: ArrayLike<number>, rate: number, code: number): Periodic {
    const n = v.length;
    let min = Infinity, max = -Infinity;
    for (let i = 0; i < n; i++) { const x = v[i]; if (x < min) min = x; if (x > max) max = x; }
    if (!n) return { min: 0, max: 0, mean: 0, rms: 0, base: 0, top: 0, period: undefined, duty: undefined };
    const span = max - min, level = (min + max) / 2;
    let from = 0, to = n, period: number | undefined, duty: number | undefined;
    if (span >= 8 * code) {
        const hyst = Math.max(span / 8, 4 * code);
        const first = rising(v, 0, level, hyst);
        if (first >= 0) {
            let last = first, periods = 0;
            for (let j; (j = rising(v, last + 1, level, hyst)) >= 0; last = j) periods++;
            if (periods) {
                let high = 0;
                for (let i = first; i < last; i++) if (v[i] >= level) high++;
                period = (last - first) / periods / rate;
                duty = high / (last - first);
                from = first;
                to = last;
            }
        }
    }
    let sum = 0, squares = 0;
    for (let i = from; i < to; i++) { sum += v[i]; squares += v[i] * v[i]; }
    const mean = sum / (to - from), rms = Math.sqrt(squares / (to - from));
    // top and base: the values the signal is at most often, above the middle and below it
    let top = mean, base = mean;
    if (span >= 8 * code) {
        const bins = Math.min(BINS, Math.floor(span / code) + 1), k = (bins - 1) / span;
        count.fill(0, 0, bins);
        total.fill(0, 0, bins);
        for (let i = from; i < to; i++) {
            const b = Math.round((v[i] - min) * k);
            count[b]++;
            total[b] += v[i];
        }
        const half = Math.floor((bins - 1) / 2);
        let high = -1, low = -1;
        for (let b = half; b < bins; b++) if (count[b] && (high < 0 || count[b] >= count[high])) high = b;
        for (let b = half - 1; b >= 0; b--) if (count[b] && (low < 0 || count[b] >= count[low])) low = b;
        top = high < 0 ? max : total[high] / count[high];
        base = low < 0 ? min : total[low] / count[low];
    }
    return { min, max, mean, rms, base, top, period, duty };
}

/** In the order of MEASUREMENTS. */
/** `logic` - a digital line: its times are measured, its voltages ( "V" of MEASUREMENT_UNITS ) are left empty. */
export function measure(v: ArrayLike<number>, rate: number, code: number, logic = false): (number | undefined)[] {
    const a = analyse(v, rate, code), p = a.period, d = a.duty;
    return [
        p && 1 / p, p,
        d === undefined ? undefined : d * 100, d === undefined ? undefined : (1 - d) * 100,
        p && d !== undefined ? p * d : undefined, p && d !== undefined ? p * (1 - d) : undefined,
        ...(logic ? [] : [a.max, a.min, a.max - a.min, a.top - a.base, a.rms, a.mean]),
    ];
}
