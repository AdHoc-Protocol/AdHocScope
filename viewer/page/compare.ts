// A signal against a reference of the same place: not what it says - it may be coded or ciphered - only its pulses,
// their order and widths, and its levels. Pure: samples in, differences out.
//
// The reference is taken on a board that works, from the first change on the probe - say, when it is switched on - and
// the board that does not is taken the same way.

/** volts = ( code - zero ) * step */
export interface Volts { zero: number; step: number }

/** A signal from its first change on. Run i begins at times[i] at the level `first`, turned over with every run; the
    last run has no end of its own, it lasts as long as the record does. No times: the signal never changed. */
export interface Shape {
    first: boolean;        // the level of the first run, true - high
    times: Float64Array;   // seconds of the edges, the first one at 0
    seconds: number;       // the record from the first edge on
    sample: number;        // seconds between two samples: an edge is not timed closer than that
    low: number; high: number; // volts, the two levels; equal when it never changed
    quiet: boolean;        // the line was quiet before: two such records begin at the same place
}

const MIN_SWING = 0.3; // volts; less is noise of a level, not a pulse
const QUIET_S = 0.005;

/**
 * The pulses of a record. `by` - the levels of the reference: the other record is cut at the same voltage, so a pulse
 * that does not reach it is missing, as it is for the chip that reads it.
 */
export function shape(codes: ArrayLike<number>, rate: number, scale: Volts, by?: { low: number; high: number }): Shape {
    const n = codes.length;
    let min = Infinity, max = -Infinity; // of three samples in a row the middle one: a single wild sample is no level
    for (let i = 1; i < n - 1; i++) {
        const a = codes[i - 1], b = codes[i], c = codes[i + 1];
        const m = a > b ? b > c ? b : a > c ? c : a : a > c ? a : b > c ? c : b;
        if (m < min) min = m;
        if (m > max) max = m;
    }
    if (n < 3) min = max = codes[0] ?? scale.zero;
    const volt = (code: number) => (code - scale.zero) * scale.step;
    const flat = (max - min) * scale.step < MIN_SWING;
    const referenced = by !== undefined && by.high - by.low >= MIN_SWING;
    let mid: number, hysteresis: number;
    if (referenced) {
        mid = (by.low + by.high) / 2 / scale.step + scale.zero;
        hysteresis = (by.high - by.low) * 0.15 / scale.step;
    } else {
        mid = (min + max) / 2;
        hysteresis = flat ? Infinity : (max - min) * 0.15;
    }

    const edges: number[] = [];
    let high = codes[0] > mid, first = high, cross = 0, lows = 0, highs = 0, lowSum = 0, highSum = 0;
    for (let i = 0; i < n; i++) {
        const v = codes[i];
        if (i) {
            const p = codes[i - 1];
            if ((p - mid) * (v - mid) <= 0 && p !== v) cross = i - 1 + (mid - p) / (v - p);
        }
        if (high ? v < mid - hysteresis : v > mid + hysteresis) {
            high = !high;
            if (!edges.length) first = high;
            edges.push(cross);
        }
        if (v > mid) { highs++; highSum += v; } else { lows++; lowSum += v; }
    }
    const low = lows ? volt(lowSum / lows) : volt(highSum / highs);
    const top = highs ? volt(highSum / highs) : low;
    const from = edges.length ? edges[0] : 0;
    return {
        first: edges.length ? first : high,
        times: Float64Array.from(edges, at => (at - from) / rate),
        seconds: (n - from) / rate,
        sample: 1 / rate,
        // a line that never changed has one level, whichever side of the threshold it is on
        low: edges.length || !flat ? low : volt((lowSum + highSum) / n),
        high: edges.length || !flat ? top : volt((lowSum + highSum) / n),
        quiet: from >= rate * QUIET_S,
    };
}

// ------------------------------------------------------------------------------------------------ taking a record

/**
 * Takes a record off the sample stream: waits until it has seen the line quiet, then for the first change, and keeps
 * what follows. A line that is never quiet is taken at once.
 */
export class Recorder {
    state: "settling" | "armed" | "recording" | "done" = "settling";
    readonly codes: Float32Array;
    length = 0;
    lost = false;
    private idle = 0;
    private readonly lead: number;   // samples of the quiet kept before the first change
    private readonly settle: number;
    private readonly floor: number;  // codes a change has to leave the quiet level by

    constructor(rate: number, seconds: number, floor: number) {
        this.lead = Math.round(rate * 0.01);
        this.settle = Math.round(rate * 0.1);
        this.floor = floor;
        this.codes = new Float32Array(Math.max(this.settle, this.lead + Math.round(rate * seconds)));
    }

    /** The share of the record that is taken. */
    get part(): number { return this.state === "recording" || this.state === "done" ? this.length / this.codes.length : 0; }

    feed(samples: ArrayLike<number>): void {
        for (let i = 0; i < samples.length && this.state !== "done"; i++) {
            const v = samples[i];
            if (this.state === "armed") {
                if (Math.abs(v - this.idle) > this.floor) { this.state = "recording"; this.keepLead(); }
                else {
                    this.idle += (v - this.idle) / 256;
                    if (this.length === 2 * this.lead) this.keepLead();
                }
            }
            this.codes[this.length++] = v;
            if (this.state === "settling" && this.length === this.settle) this.decide();
            else if (this.state === "recording" && this.length === this.codes.length) this.state = "done";
        }
    }

    /** Samples did not arrive: the last one stands in their place, so that what follows keeps its time. */
    hole(count: number): void {
        if (this.state !== "recording") return; // a quiet line loses nothing
        this.lost = true;
        const to = Math.min(this.codes.length, this.length + count);
        this.codes.fill(this.codes[this.length - 1], this.length, to);
        this.length = to;
        if (to === this.codes.length) this.state = "done";
    }

    private decide(): void {
        let min = Infinity, max = -Infinity, sum = 0;
        for (let i = 0; i < this.length; i++) { const v = this.codes[i]; if (v < min) min = v; if (v > max) max = v; sum += v; }
        if (max - min > this.floor) { this.state = "recording"; return; }
        this.idle = sum / this.length;
        this.state = "armed";
        this.keepLead();
    }

    /** Of the quiet only its end stays. */
    private keepLead(): void {
        this.codes.copyWithin(0, this.length - this.lead, this.length);
        this.length = this.lead;
    }

    /** What was taken: after `done`, or whenever no more is wanted. */
    taken(): Float32Array { return this.codes.subarray(0, this.length); }
}

// ------------------------------------------------------------------------------------------------ comparing

/** A place where the two differ: runs [refFrom, refTo) of the reference stand where [liveFrom, liveTo) stand here. */
export interface Region { refFrom: number; refTo: number; liveFrom: number; liveTo: number }

export interface Diff {
    regions: Region[];
    /** Runs at the end that only one of the two has - the other stopped, or went on. */
    tailRef: number; tailLive: number;
    refStart: number;                // a line that runs all the time: its first run met this run of the reference
    refEnd: number; liveEnd: number; // the runs compared one by one end here
    speed: number;                   // how much longer the pulses are here, +0.03: 3 %
    low: boolean; high: boolean;     // the level differs
    same: boolean;                   // nothing differs
}

const BAND = 250;      // runs one record may be ahead of the other
const MAX_RUNS = 40000;

export function compare(ref: Shape, live: Shape, tolerance: number): Diff {
    const m = Math.min(MAX_RUNS, ref.times.length), n = Math.min(MAX_RUNS, live.times.length);
    const swing = Math.max(ref.high - ref.low, MIN_SWING), near = Math.max(0.25, swing * 0.1);
    const low = Math.abs(live.low - ref.low) > near, high = Math.abs(live.high - ref.high) > near;
    const freeStart = !(ref.quiet && live.quiet); // a line that runs all the time is met anywhere in its round

    const width = (s: Shape, i: number) => s.times[i + 1] - s.times[i];
    const jitter = 2 * Math.max(ref.sample, live.sample); // where an edge is, is not known closer
    const fits = (a: number, b: number) => Math.abs(a - b) <= b * tolerance + jitter;
    /** 0: the same run, 1: another width, Infinity: another level. */
    const cost = (i: number, j: number) => {
        if ((live.first !== !!(i & 1)) !== (ref.first !== !!(j & 1))) return Infinity;
        if (i === n - 1 || j === m - 1) return 0; // an open run: only its level is known
        return fits(width(live, i), width(ref, j)) ? 0 : 1;
    };

    // edit distance in a band around the diagonal; i runs here, j runs of the reference, k = j - i + BAND
    const W = 2 * BAND + 1, FAR = 1e9;
    let before = new Int32Array(W).fill(FAR), now = new Int32Array(W).fill(FAR);
    const back = new Uint8Array((n + 1) * W); // 1: both, 2: only here, 3: only in the reference, 4: the start
    for (let j = 0; j <= Math.min(m, BAND); j++) {
        before[j + BAND] = freeStart ? 0 : j;
        back[j + BAND] = freeStart || !j ? 4 : 3;
    }
    let best = FAR, bestI = 0, bestJ = 0;
    const end = (value: number, i: number, j: number) => { if (value < best || value === best && i + j > bestI + bestJ) { best = value; bestI = i; bestJ = j; } };
    if (m <= BAND) end((freeStart ? 0 : m) + (n ? 1 : 0), 0, m);
    if (!n) end(m ? 1 : 0, 0, 0);
    for (let i = 1; i <= n; i++) {
        now.fill(FAR);
        const from = Math.max(0, i - BAND), to = Math.min(m, i + BAND);
        for (let j = from; j <= to; j++) {
            const k = j - i + BAND;
            let value = FAR, way = 0;
            if (j > 0) { const c = before[k] + cost(i - 1, j - 1); if (c < value) { value = c; way = 1; } }
            if (k + 1 < W && before[k + 1] + 1 < value) { value = before[k + 1] + 1; way = 2; }
            if (k > 0 && now[k - 1] + 1 < value) { value = now[k - 1] + 1; way = 3; }
            now[k] = value;
            back[i * W + k] = way;
            if (i === n) end(value + (j < m ? 1 : 0), i, j);
            else if (j === m) end(value + 1, i, j);
        }
        [before, now] = [now, before];
    }

    // back from the best end: the places that differ, joined when a single run lies between them
    const regions: Region[] = [], ratios: number[] = [];
    let i = bestI, j = bestJ, open: Region | undefined, agreed = 0, drift: number | undefined; // how much later here, at the last run that agrees
    while (i > 0 || j > 0) {
        const way = back[i * W + j - i + BAND];
        if (way === 4 || !way) break;
        const pi = way === 3 ? i : i - 1, pj = way === 2 ? j : j - 1;
        const differs = way !== 1 || cost(pi, pj) !== 0;
        if (differs) {
            if (open && agreed <= 1) { open.refFrom = pj; open.liveFrom = pi; }
            else regions.push(open = { refFrom: pj, refTo: j, liveFrom: pi, liveTo: i });
            agreed = 0;
        } else {
            agreed++;
            drift ??= live.times[pi] - ref.times[pj];
            if (pi < n - 1 && pj < m - 1 && width(ref, pj) > 10 * jitter) ratios.push(width(live, pi) / width(ref, pj));
        }
        i = pi; j = pj;
    }
    regions.reverse();

    // What one record has beyond the other counts only if the other had the time to show it: the two drift apart, and
    // the record's end cuts one of them a pulse earlier
    const slack = 4 * jitter + (m > 1 ? width(ref, m - 2) : 0), later = drift ?? 0;
    const shown = (s: Shape, at: number, shift: number, other: Shape) => s.times[at] + shift < other.seconds - slack;
    while (regions.length) {
        const r = regions[regions.length - 1];
        if (r.refTo < bestJ && r.liveTo < bestI) break;
        if (r.refFrom < r.refTo && shown(ref, r.refFrom, later, live) || r.liveFrom < r.liveTo && shown(live, r.liveFrom, -later, ref)) break;
        regions.pop();
    }
    const tailRef = bestJ < m && shown(ref, bestJ, later, live) ? m - bestJ : 0;
    const tailLive = bestI < n && shown(live, bestI, -later, ref) ? n - bestI : 0;
    ratios.sort((a, b) => a - b);
    const speed = ratios.length >= 8 ? ratios[ratios.length >> 1] - 1 : 0;
    return {
        regions, tailRef, tailLive, refStart: j, refEnd: bestJ, liveEnd: bestI, speed, low, high,
        same: !regions.length && !tailRef && !tailLive && !low && !high,
    };
}
