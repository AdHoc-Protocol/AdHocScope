// What the instrument does not do and the host does: codes into volts, smoothing, the measurements. Pure.

import { perDiv, isAC, LOGIC_HIGH, type ChannelSettings } from "./panel.ts";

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
    /** Device.Frame.packed. */
    packed?: boolean;
    /** Device.Frame.recordNo. */
    recordNo?: number;
    /** By input: undefined where the input is not taken. */
    traces: (Trace | undefined)[];
    /** The logic lines on the instants of the traces; the bits of `lines` mean something. */
    logic?: Uint16Array;
    lines: number;
}

/** A line the tools of the page read: one input of a capture, or one line of the logic inputs. */
export interface Capture {
    samples: Float32Array; sampleRateHz: number; triggerIndex: number; triggerMode: number; triggered: boolean;
    low: number; high: number; step: number; ac: boolean;
    /** A digital line: its two levels are not volts and are not told. */
    logic?: boolean;
    /** The shortest period, in samples, worth telling of it: PAIR_BEAT of pairs, else 0. */
    least?: number;
}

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

/** Volts at the input into volts at the tip of the probe, in an array of its own or in `into`. */
export function tipOf(volts: Float32Array, factor: number, into?: Reused): Float32Array {
    const out = made(into, volts.length);
    if (factor === 1) out.set(volts);
    else for (let i = 0; i < out.length; i++) out[i] = volts[i] * factor;
    return out;
}

// ------------------------------------------------------------------------------------------------ smoothing

/* High resolution: an instant is the mean of several readings, free while the converter has speed to spare - the
   instrument does that, as Acquire.Average. What it could not add is done here, as the DSO-510 does it in its firmware
   ( core/smooth.c ), by a bell-shaped weighting of the neighbours. Unlike the DSO-510, the neighbours count the less
   the further their value is from the sample's own, and not at all further than `reach`, which is taken from the noise
   of the record ( a "bilateral" filter ). The two neighbours at the same distance on either side are asked together
   first: on a slope their mean is at the sample's value though neither of them is, so a slope is smoothed like a flat.
   So:
    - a flat part is averaged, an edge is not: nothing of one level leaks into the other, and every value is a weighted
      mean of measured ones, so there is no overshoot and no ringing;
    - there is no switch between "smoothed" and "as measured". A fixed threshold, with the measured points put back
      around an edge ( what was here ), left patches of noise and ticks next to the edges, and did nothing at all once
      the noise was larger than the threshold;
    - a pulse of one sample that stands out of the noise finds no neighbour like it and stays.
   A level must look different from the next one: each takes about 0.6 of the noise the one before has left ( measured
   on white noise: 0.6, 0.4 and 0.3 of its rms remain ). The filters of 3, 5 and 25 taps that were here left 0.6, 0.5
   and 0.25: the first two levels could not be told apart. */

/** The sigma, in samples, of each kernel; 0: none. */
const SIGMA = [0, 1, 2.8, 4.5, 6];
/** Half kernels, the centre first, cut at two sigma. */
const KERNELS = SIGMA.map(s => Float64Array.from({ length: Math.ceil(2 * s) + 1 }, (_, k) => s ? Math.exp(-k * k / (2 * s * s)) : 1));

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

/** The kernel over a whole record. A value `reach` or more off a sample's own does not count for it; NaN never counts,
    and stays NaN. At the ends of the record the kernel is cut. */
export function smooth(v: Float32Array, kernel: number, into?: Reused, reach = Infinity): Float32Array {
    const n = v.length;
    if (kernel <= 0 || kernel >= KERNELS.length || !n) return v;
    // Two neighbours that a step lies between have their mean in the middle of it, half the step off: two together are
    // held to a narrower reach than one. 1.25: a step a little over the reach is softened by a code or two; narrower
    // than that and noise is left that one neighbour alone would have taken.
    const w = KERNELS[kernel], r = w.length - 1, out = made(into, n), per = 1 / reach, both = 1.25 * per;
    for (let i = 0; i < n; i++) {
        const own = v[i];
        let sum = own, weight = 1;
        for (let k = 1; k <= r; k++) {
            const a = i >= k ? v[i - k] : NaN, b = i + k < n ? v[i + k] : NaN;
            // the weight of a value is ( 1 - d² )²: full for a like one, down to nothing at `reach` without a jump
            let far = ((a + b) / 2 - own) * both, near = 1 - far * far;
            if (near > 0) { // the two together
                const share = w[k] * near * near;
                sum += share * (a + b);
                weight += 2 * share;
                continue;
            }
            far = (a - own) * per; near = 1 - far * far; // or the one that is like the sample
            if (near > 0) { const share = w[k] * near * near; sum += share * a; weight += share; }
            far = (b - own) * per; near = 1 - far * far;
            if (near > 0) { const share = w[k] * near * near; sum += share * b; weight += share; }
        }
        out[i] = sum / weight;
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

/** As many values as are looked at to tell what is usual in a record. */
const LOOKED = 2048;
const looked = new Float32Array(LOOKED);

/** The median of `of(i)` for i from 0 to n - 1, over evenly spread ones of them; NaN ones are left out. */
function usual(n: number, of: (i: number) => number): number {
    const every = Math.max(1, Math.ceil(n / LOOKED));
    let count = 0;
    for (let i = 0; i < n; i += every) { const x = of(i); if (x === x) looked[count++] = x; }
    return count ? looked.subarray(0, count).sort()[count >> 1] : 0;
}

/** The rms of the noise of a record, from its fourth differences - a level, a slope and a bend cancel in them - by their
    median, which the few at the edges do not move. 5.64: that median of white noise of rms 1. */
const noiseOf = (v: Float32Array): number =>
    usual(v.length - 4, i => Math.abs(v[i] - 4 * v[i + 1] + 6 * v[i + 2] - 4 * v[i + 3] + v[i + 4])) / 5.64;

/** How far off values are still averaged together, volts: 6 times the noise, which takes in nearly all of it. At least
    0.15 of a division or 4 codes, for noise that is slower than the samples shows in no difference of neighbours; at
    most 0.6 of a division, for a signal of few samples a period must not pass for noise. */
function reachOf(v: Float32Array, perDiv: number, step: number): number {
    const least = Math.max(0.15 * perDiv, 4 * step);
    return Math.max(least, Math.min(0.6 * perDiv, 6 * noiseOf(v)));
}

// ------------------------------------------------------------------------------------------------ packed pairs

/* An instrument that packs its record into (lowest, highest) pairs gives noise as a band as wide as its peaks. ( The
   VDS3102 does so on every record denser than its screen, and its envelope of many records, which is on unless switched
   off, is pairs on every time base. So this, not the filter above, is what its screen shows. )

   Taking the middle of every pair removes most of the noise at once, and every filter after that differs from the next
   by less than a pixel: the levels looked alike. So a level first says how much of the band is left around the line -
   all of it ( Off ), a half, a quarter, none - and filters the line besides.

   What is not noise is told by the neighbours. A pair much wider than the usual is
    - an edge, where what it holds lies within what the pairs beside it hold: it is drawn as the way from the level
      before to the level after. Drawn as measured, as the envelope did, its far end is the peak of the noise of the
      level it leaves: a stroke past the flat line, above the top of a falling edge and under the foot;
    - something that happened, where it reaches past them: that side stays as measured, at every level;
    - a signal faster than the pairs, where it stays wide over several of them: a band, as it is. */

/** Pairs in a row that make a wide place a band and not an edge. */
const BAND = 3;
/** What is left of the noise band around the line, by kernel. */
const LEFT = [1, 0.5, 0.25, 0.12, 0];
/** Noise pairs on each side that tell what a wide place may hold. */
const BESIDE = 3;

interface Pairs {
    /** The middle of each noise pair; NaN where the pair is wide: the filter passes over it. */
    middle: Float32Array;
    /** Volts: a pair wider than this is not noise. */
    wide: number;
    /** Volts: a wide place reaching this far past what the pairs beside it hold is not their noise: something happened. */
    margin: number;
}

function pairsOf(v: Float32Array, perDiv: number, step: number): Pairs {
    const n = v.length >> 1, middle = new Float32Array(n);
    // two and a half times the usual width, between 0.15 of a division and a half: a wider band is a signal
    const typical = usual(n, i => v[2 * i + 1] - v[2 * i]);
    const wide = Math.min(perDiv / 2, Math.max(2.5 * typical, 0.15 * perDiv, 4 * step));
    for (let i = 0; i < n; i++) middle[i] = v[2 * i + 1] - v[2 * i] > wide ? NaN : (v[2 * i] + v[2 * i + 1]) / 2;
    return { middle, wide, margin: Math.max(typical, 0.1 * perDiv, 2 * step) };
}

/** Two samples of each pair again, at the same places: `line` through the noise pairs ( NaN at the wide ones ), with
    `left` of the band around it; the wide places as told above. Two levels `reach` apart get no point half way: the step
    between them stays upright. */
function spread(v: Float32Array, line: Float32Array, p: Pairs, left: number, reach: number, out: Float32Array): Float32Array {
    const n = line.length, { wide, margin } = p;
    const half = (i: number) => left * (v[2 * i + 1] - v[2 * i]) / 2;
    for (let i = 0; i < n;) {
        const c = line[i];
        if (c === c) {
            const next = i + 1 < n ? line[i + 1] : NaN, to = Math.abs(next - c) < reach ? (c + next) / 2 : c;
            out[2 * i] = c - half(i);
            out[2 * i + 1] = to + half(i);
            i++;
            continue;
        }
        // a wide place: pairs i .. end - 1
        let end = i, low = Infinity, high = -Infinity;
        for (; end < n && line[end] !== line[end]; end++) { low = Math.min(low, v[2 * end]); high = Math.max(high, v[2 * end + 1]); }
        let floor = Infinity, roof = -Infinity; // what the pairs beside it hold
        for (let k = 1; k <= BESIDE; k++)
            for (const j of [i - k, end - 1 + k])
                if (j >= 0 && j < n && line[j] === line[j]) { floor = Math.min(floor, v[2 * j]); roof = Math.max(roof, v[2 * j + 1]); }
        const long = end - i >= BAND, under = low < floor - margin, over = high > roof + margin;
        // the levels before and after; at an end of the record there is only one
        const before = i > 0 ? line[i - 1] : end < n ? line[end] : NaN, after = end < n ? line[end] : before;
        const around = Math.max(i > 0 ? half(i - 1) : 0, end < n ? half(end) : 0);
        const bottom = Math.min(before, after) - around, top = Math.max(before, after) + around;
        if (before !== before || long && (under || over || Math.abs(after - before) <= wide)) {
            out.set(v.subarray(2 * i, 2 * end), 2 * i); // a band
        } else if (!under && !over && !long) { // an edge
            for (let k = 2 * i, points = 2 * (end - i) + 1; k < 2 * end; k++)
                out[k] = before + (after - before) * (k - 2 * i + 1) / points;
        } else { // what happened, or an edge spread by the trigger's jitter over records: nothing past the two levels but that
            for (let j = i; j < end; j++) {
                out[2 * j] = under ? v[2 * j] : Math.max(v[2 * j], bottom);
                out[2 * j + 1] = over ? v[2 * j + 1] : Math.min(v[2 * j + 1], top);
            }
        }
        i = end;
    }
    return out;
}

/** Packed pairs as samples one after another, for whoever measures or decodes. `half` - volts of half a division. */
export function middles(v: Float32Array, half: number, into?: Reused): Float32Array {
    const p = pairsOf(v, 2 * half, 0);
    // two levels further apart than a wide pair are two levels: no point half way between them
    return inTurn(spread(v, p.middle, p, 0, p.wide, made(into, v.length)), into);
}

/** Half a division of an input of this span: its codes reach about ten divisions. */
export const halfDivision = (t: { low: number; high: number }): number => (t.high - t.low) / 20;

/** `volts` at the tip; `low`, `high`, `step` - of the input at the tip; `kernel` - of smoothKernel(). */
export function trace(volts: Float32Array, low: number, high: number, step: number, c: ChannelSettings, kernel: number, into?: Reused,
    packed = false): Trace {
    let shown = volts;
    const div = perDiv(c);
    if (packed && kernel > 0) {
        const p = pairsOf(volts, div, step), reach = reachOf(p.middle, div, step);
        shown = spread(volts, smooth(p.middle, kernel, undefined, reach), p, LEFT[kernel], reach, made(into, volts.length));
    } else if (kernel > 0) {
        shown = smooth(volts, kernel, into, reachOf(volts, div, step));
    }
    if (isAC(c)) shown = decoupled(shown, into);
    return { volts, shown, low, high, step };
}

/** The line `bit` of the logic inputs as volts. */
export function lineOf(bytes: ArrayLike<number>, bit: number, into?: Reused): Float32Array {
    const out = made(into, bytes.length);
    for (let i = 0; i < out.length; i++) out[i] = bytes[i] >> bit & 1 ? LOGIC_HIGH : 0;
    return out;
}

/** The shortest period, in samples, that (lowest, highest) pairs can tell: four pairs. A signal faster than the pairs
    is a band, and read one sample after another the band beats at the rate of the pairs, which is not the signal's. */
export const PAIR_BEAT = 8;

/** The line of a capture the tools read: analog input `input`, or with `digital` the line `bit`. */
export function captureOf(f: Frame, digital: boolean, input: number, bit: number, ac: boolean, into?: Reused): Capture | undefined {
    const base = { sampleRateHz: f.rate, triggerIndex: f.triggerIndex, triggerMode: f.triggerMode, triggered: f.triggered };
    if (digital) return f.logic && { ...base, samples: lineOf(f.logic, bit, into), low: -1, high: LOGIC_HIGH + 1, step: LOGIC_HIGH / 4095, ac: false, logic: true };
    const t = f.traces[input];
    return t && { ...base, samples: !f.peak ? t.volts : f.packed ? middles(t.volts, halfDivision(t), into) : inTurn(t.volts, into),
        low: t.low, high: t.high, step: t.step, ac, least: f.peak ? PAIR_BEAT : 0 };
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
// converter, here `code`: a 256th of the scale, 16 codes of this one. Edges, overshoot and delay are those of the
// program ( common/csharp/Measure.cs ) and of a bench oscilloscope: 10 to 90 % of the way from base to top.

// new ones go at the end: the places of the three under the screen are kept in the settings by number
export const MEASUREMENTS = ["Frequency", "Period", "Duty +", "Duty −", "Width +", "Width −", "Max", "Min", "Peak to peak", "Amplitude", "RMS", "Average",
    "Rise time", "Fall time", "Overshoot", "Preshoot", "Top", "Base", "Delay ↑", "Delay ↓"] as const;
export const MEASUREMENT_UNITS = ["Hz", "s", "%", "%", "s", "s", "V", "V", "V", "V", "V", "V", "s", "s", "%", "%", "V", "V", "s", "s"] as const;
/** Whether a measurement is of the voltage: a logic line has none of these. */
export const OF_VOLTS: readonly boolean[] = MEASUREMENTS.map(name =>
    ["Max", "Min", "Peak to peak", "Amplitude", "RMS", "Average", "Overshoot", "Preshoot", "Top", "Base"].includes(name));
/** The places of the delays, which take two inputs: see delayBetween(). */
export const DELAY_UP = MEASUREMENTS.indexOf("Delay ↑"), DELAY_DOWN = MEASUREMENTS.indexOf("Delay ↓");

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
export function analyse(v: ArrayLike<number>, rate: number, code: number, least = 0): Periodic {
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
            if (periods && (last - first) / periods >= least) {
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

/** The most edges of a capture that are looked at. */
const MOST_EDGES = 64;

/** Where `v` crosses `level` going `way` ( 1 up, -1 down ), armed `hyst` before it; places between samples. */
function crossings(v: ArrayLike<number>, level: number, hyst: number, way: 1 | -1): number[] {
    const found: number[] = [];
    let armed = false;
    for (let i = 0; i < v.length && found.length < MOST_EDGES; i++) {
        const x = (v[i] - level) * way;
        if (x <= -hyst) armed = true;
        else if (armed && x >= 0) {
            armed = false;
            const before = (v[i - 1] - level) * way;
            found.push(x !== before ? i - 1 - before / (x - before) : i);
        }
    }
    return found;
}

/** The median time in samples the edges at `at` take from `from` volts to `to`; undefined: no whole edge, or one
    quicker than the samples tell. */
function edgeTime(v: ArrayLike<number>, at: readonly number[], from: number, to: number, way: 1 | -1): number | undefined {
    const cross = (i: number, level: number) => v[i + 1] === v[i] ? i : i + (level - v[i]) / (v[i + 1] - v[i]);
    const times: number[] = [];
    for (const c of at) {
        let a = Math.floor(c), b = a + 1;
        while (a > 0 && (v[a] - from) * way > 0) a--;
        while (b < v.length - 1 && (v[b] - to) * way < 0) b++;
        if (b >= v.length || (v[a] - from) * way > 0 || (v[b] - to) * way < 0) continue;
        times.push(cross(b - 1, to) - cross(a, from));
    }
    times.sort((x, y) => x - y);
    const median = times[times.length >> 1];
    return median > 1.5 ? median : undefined;
}

/** The places in samples where a trace crosses its middle, for delayBetween(). */
export interface Edges { rises: number[]; falls: number[]; period: number | undefined }

/** Seconds from each edge at `a` to the nearest one at `b`, their median: positive when `b` is the later one. With a
    period only edges within half of it are a pair. */
export function delayBetween(a: readonly number[], b: readonly number[], rate: number, period: number | undefined): number | undefined {
    const reach = period === undefined ? Infinity : period * rate / 2;
    const found: number[] = [];
    for (let i = 0, j = 0; i < a.length && b.length; i++) {
        while (j + 1 < b.length && Math.abs(b[j + 1] - a[i]) <= Math.abs(b[j] - a[i])) j++;
        if (Math.abs(b[j] - a[i]) <= reach) found.push(b[j] - a[i]);
    }
    found.sort((x, y) => x - y);
    return found.length ? found[found.length >> 1] / rate : undefined;
}

/** In the order of MEASUREMENTS. `logic` - a digital line: its times are measured, its voltages ( OF_VOLTS ) are left
    empty. The delays are empty here, they take two inputs; `edges` is given what delayBetween() takes of this one. */
export function measure(v: ArrayLike<number>, rate: number, code: number, logic = false, least = 0, edges?: Edges): (number | undefined)[] {
    const a = analyse(v, rate, code, least), p = a.period, d = a.duty, span = a.max - a.min, swing = a.top - a.base;
    let rises: number[] = [], falls: number[] = [], rise: number | undefined, fall: number | undefined;
    // a swing under 8 codes is noise: it has no edges, and a band of it beating at the rate of the pairs none either
    const moving = span >= 8 * code && swing > 0;
    if (moving && (!least || p !== undefined)) {
        const middle = (a.min + a.max) / 2, hyst = Math.max(span / 8, 4 * code), low = a.base + swing * 0.1, high = a.base + swing * 0.9;
        rises = crossings(v, middle, hyst, 1);
        falls = crossings(v, middle, hyst, -1);
        const up = edgeTime(v, rises, low, high, 1), down = edgeTime(v, falls, high, low, -1);
        rise = up === undefined ? undefined : up / rate;
        fall = down === undefined ? undefined : down / rate;
    }
    if (edges) Object.assign(edges, { rises, falls, period: p });
    const out: (number | undefined)[] = [
        p && 1 / p, p,
        d === undefined ? undefined : d * 100, d === undefined ? undefined : (1 - d) * 100,
        p && d !== undefined ? p * d : undefined, p && d !== undefined ? p * (1 - d) : undefined,
        a.max, a.min, span, swing, a.rms, a.mean,
        rise, fall,
        moving ? (a.max - a.top) / swing * 100 : undefined, moving ? (a.base - a.min) / swing * 100 : undefined,
        a.top, a.base,
        undefined, undefined,
    ];
    return logic ? out.map((x, i) => OF_VOLTS[i] ? undefined : x) : out;
}
