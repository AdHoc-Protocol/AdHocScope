// Persistence with density grading, the afterglow of a phosphor screen: of the captures of a while it counts how many
// passed every point of a grid over the screen, and makes a picture in which a point is the brighter the larger their
// share is. A glitch seen once in thousands of captures stays faint but there.
//
// It starts afresh with every change of what the screen shows or of the trigger - old traces would lie -, gathers only
// while the instrument runs, and stands as it is while it is stopped. Of the inputs only: not of the logic lines, not
// of the math trace. No DOM: page/persist.ts draws it.
//
// A capture costs a pass over its samples and two writes a column, whatever the height of the signal: the counts of a
// column are kept as their steps from row to row ( a trace adds 1 where it begins and takes it off below where it
// ends ), and summed only when the picture is made.
//
// A finite persistence keeps the captures in SLICES parts of time and drops the oldest part as a whole: a capture stays
// at least its time, at most a quarter longer, and a trace that no longer comes fades in steps.

import { INPUTS, UNITS_PER_DIV, profile, perDiv, tenfold, type Settings } from "./panel.ts";
import type { Frame } from "./dsp.ts";
import { MOST_ZONES, type Zone } from "./zones.ts";

/** The name the choice is kept under, as a KeptXY pack of "the instrument" `<name>:screen` - the field has the meaning
    wanted, and no released pack changes. */
export const screenOf = (instrument: string): string => `${instrument}:screen`;

const SLICES = 5;
/** Captures of one slice at most: its counts are 16 bit. */
const FULL = 32000;
/** The opacity of a point passed by hardly any capture, and of one passed by all. */
const FAINT = 0.25, BRIGHT = 0.9;
const ALPHA = Uint8Array.from({ length: 256 }, (_, i) => Math.round(255 * (FAINT + (BRIGHT - FAINT) * Math.sqrt(i / 255))));

interface Layer {
    /** Rows 0 ... height of steps: the count of a point is the sum of its column down to it. */
    total: Int32Array;
    slices: Int16Array[];
    /** The rows that hold a step: from `top` to `bottom`, none while top > bottom. */
    top: number; bottom: number;
}

export class Density {
    width = 0;
    height = 0;
    /** Captures that are in the counts. */
    captures = 0;
    private readonly layers: (Layer | undefined)[] = [];
    private readonly counts = new Int32Array(SLICES);
    private current = 0;
    private sliceMs = 0; // 0: for good
    private since = 0;   // of the current slice, ms
    private low = new Float32Array(0);  // of the trace at hand: its lowest and highest row in every column
    private high = new Float32Array(0);
    private sum = new Int32Array(0);

    /** How long a capture stays, seconds; Infinity - for good. Starts afresh. */
    lasting(seconds: number): void {
        this.sliceMs = Number.isFinite(seconds) ? seconds * 1000 / (SLICES - 1) : 0;
        this.release();
    }

    /** Time from one step of the fading to the next, ms; 0: nothing fades. */
    get step(): number { return this.sliceMs; }

    /** Another grid. Starts afresh. */
    resize(width: number, height: number): void {
        this.width = width;
        this.height = height;
        this.low = new Float32Array(width).fill(Infinity);
        this.high = new Float32Array(width).fill(-Infinity);
        this.sum = new Int32Array(width);
        this.release();
    }

    /** Lets the counts go, and their memory. */
    release(): void {
        this.layers.length = 0;
        this.counts.fill(0);
        this.captures = this.current = this.since = 0;
    }

    /** Starts afresh, in the memory it has. */
    clear(): void {
        for (const layer of this.layers) {
            if (!layer) continue;
            layer.total.fill(0);
            for (const slice of layer.slices) slice.fill(0);
            layer.top = this.height;
            layer.bottom = 0;
        }
        this.counts.fill(0);
        this.captures = this.current = this.since = 0;
    }

    /** Another capture: its traces follow, one a layer. */
    capture(): void {
        if (this.sliceMs && this.counts[this.current] >= FULL) this.rotate();
        this.counts[this.current]++;
        this.captures++;
    }

    /** `ms` of running time went by; true when captures dropped out. */
    advance(ms: number): boolean {
        if (!this.sliceMs || !this.captures) { this.since = 0; return false; }
        const before = this.captures;
        this.since += ms;
        if (this.since >= SLICES * this.sliceMs) this.clear();
        else for (; this.since >= this.sliceMs; this.since -= this.sliceMs) this.rotate();
        return this.captures !== before;
    }

    private rotate(): void {
        this.current = (this.current + 1) % SLICES;
        const gone = this.counts[this.current];
        if (!gone) return;
        this.captures -= gone;
        this.counts[this.current] = 0;
        for (const layer of this.layers) {
            if (!layer || layer.top > layer.bottom) continue;
            const slice = layer.slices[this.current], total = layer.total;
            for (let i = layer.top * this.width, end = (layer.bottom + 1) * this.width; i < end; i++)
                if (slice[i]) { total[i] -= slice[i]; slice[i] = 0; }
        }
    }

    private layer(n: number): Layer {
        return this.layers[n] ??= {
            total: new Int32Array(this.width * (this.height + 1)),
            slices: this.sliceMs ? Array.from({ length: SLICES }, () => new Int16Array(this.width * (this.height + 1))) : [],
            top: this.height, bottom: 0,
        };
    }

    /** The trace of layer `n` of the capture. Sample i of `v` stands at column x0 + i * kx, row y0 + v[i] * ky, row 0 at
        the top; what is off the grid is left out. `pairs`: the samples are the lowest and the highest of instants in turn,
        and the band between them is the trace. */
    trace(n: number, v: ArrayLike<number>, x0: number, kx: number, y0: number, ky: number, pairs: boolean): void {
        const { width, height, low, high } = this;
        if (!width || !(kx > 0)) return;
        // the samples that reach the grid, and one beyond each edge: the line to it crosses the edge
        let from = Math.max(0, Math.floor(-x0 / kx) - 1);
        const to = Math.min(v.length, Math.ceil((width - x0) / kx) + 2);
        if (pairs) {
            from &= ~1;
            for (let i = from, above = NaN, below = NaN; i + 1 < to; i += 2) {
                const a = y0 + v[i] * ky, b = y0 + v[i + 1] * ky;
                let top = Math.min(a, b), bottom = Math.max(a, b);
                // joined to the pair before: a steep edge leaves no gap
                if (bottom < above) bottom = above;
                else if (top > below) top = below;
                above = Math.min(a, b);
                below = Math.max(a, b);
                const c = Math.floor(x0 + i * kx), next = Math.max(c + 1, Math.floor(x0 + (i + 2) * kx));
                for (let x = Math.max(0, c), end = Math.min(width, next); x < end; x++) {
                    if (top < low[x]) low[x] = top;
                    if (bottom > high[x]) high[x] = bottom;
                }
            }
        } else if (kx < 0.5) {
            // many samples a column: the lowest and the highest of each, with the first of the next one, so that a step
            // between two columns is not lost. Most captures are of this kind, and this costs a third of the lines below
            for (let i = from, x = Math.floor(x0 + from * kx); x < width && i < to; x++) {
                const end = Math.min(to, Math.ceil((x + 1 - x0) / kx));
                if (end <= i) continue;
                let min = v[i], max = min;
                for (let j = i + 1, last = Math.min(to - 1, end); j <= last; j++) {
                    const s = v[j];
                    if (s < min) min = s;
                    else if (s > max) max = s;
                }
                i = end;
                if (x < 0) continue;
                const a = y0 + min * ky, b = y0 + max * ky;
                low[x] = Math.min(a, b);
                high[x] = Math.max(a, b);
            }
        } else if (from < to) {
            let px = x0 + from * kx, py = y0 + v[from] * ky, pc = Math.floor(px);
            if (pc >= 0 && pc < width) { if (py < low[pc]) low[pc] = py; if (py > high[pc]) high[pc] = py; }
            for (let i = from + 1; i < to; i++) {
                const x = x0 + i * kx, y = y0 + v[i] * ky, c = Math.floor(x);
                if (c !== pc) {
                    // the line from the sample before, cut where it leaves each column
                    const slope = (y - py) / (x - px);
                    for (let b = Math.max(1, pc + 1), end = Math.min(width, c); b <= end; b++) {
                        const at = py + (b - px) * slope;
                        if (at < low[b - 1]) low[b - 1] = at;
                        if (at > high[b - 1]) high[b - 1] = at;
                        if (b < width) { if (at < low[b]) low[b] = at; if (at > high[b]) high[b] = at; }
                    }
                }
                if (c >= 0 && c < width) { if (y < low[c]) low[c] = y; if (y > high[c]) high[c] = y; }
                px = x; py = y; pc = c;
            }
        }
        const layer = this.layer(n), total = layer.total, slice = layer.slices[this.current];
        let upper = layer.top, lower = layer.bottom;
        for (let x = 0; x < width; x++) {
            const a = low[x], b = high[x];
            if (!(a <= b)) continue; // the trace does not pass this column
            low[x] = Infinity;
            high[x] = -Infinity;
            // two rows at least: a flat line is as heavy as the pen
            const first = Math.max(0, Math.floor(a - 0.5)), last = Math.min(height - 1, Math.floor(b + 0.5));
            if (first > last) continue; // above or below the screen
            const begin = first * width + x, end = (last + 1) * width + x;
            total[begin]++;
            total[end]--;
            if (slice) { slice[begin]++; slice[end]--; }
            if (first < upper) upper = first;
            if (last + 1 > lower) lower = last + 1;
        }
        layer.top = upper;
        layer.bottom = lower;
    }

    /** The picture, `width` x `height` pixels of a canvas ( 0xAABBGGRR ): of every layer its colour, 0xBBGGRR, the more
        opaque the larger the share of the captures that passed the point. Where two meet the brighter one is seen. */
    render(pixels: Uint32Array, colors: ArrayLike<number>): void {
        const { width, height, sum, captures } = this;
        pixels.fill(0);
        if (!captures) return;
        const scale = 255.000001 / captures; // a point passed by all of them: 255
        for (let n = 0; n < this.layers.length; n++) {
            const layer = this.layers[n];
            if (!layer || layer.top > layer.bottom) continue;
            const total = layer.total, color = colors[n];
            sum.fill(0);
            for (let row = layer.top, end = Math.min(height - 1, layer.bottom); row <= end; row++)
                for (let x = 0, i = row * width; x < width; x++, i++) {
                    const count = sum[x] += total[i];
                    if (count <= 0) continue;
                    const alpha = ALPHA[(count * scale) | 0];
                    if (alpha > pixels[i] >>> 24) pixels[i] = alpha << 24 | color;
                }
        }
    }
}

// ------------------------------------------------------------------------------------------------ of the screen

/** The grid of the counts: the pixels of the screen, up to these. */
const WIDEST = 1024, TALLEST = 512;
/** A plot that changes by less than this keeps its grid, the picture stretched: the strip above the screen comes and goes. */
const STRETCH = 1.5;
/** After a change, captures taken before it may still be on their way, ms. */
export const SETTLE_MS = 300;

export interface PersistenceHost {
    settings(): Settings;
    /** Seconds from the trigger at the left and at the right edge of the screen. */
    window(): [number, number];
    running(): boolean;
    /** The two thresholds of a trigger between two, volts at the input. */
    band(): readonly number[] | undefined;
    /** The zones that a capture has met to be taken; undefined: none are asked of it. */
    zones?(): readonly Zone[] | undefined;
}

/** The persistence of the screen: which captures are counted, and for how long. */
export class Persistence {
    readonly density = new Density();
    /** How long a capture stays, seconds; 0 - off. */
    seconds = 0;
    /** The counts changed since whoever draws them set this false. */
    dirty = false;
    /** A picture made before this was set false shows what no longer holds: it is of before a change. */
    outdated = false;
    /** What the counts are of: the settings and the window, and how many numbers of it there are. */
    private readonly of = new Float64Array(16 + 5 * INPUTS);
    private readonly next = new Float64Array(16 + 5 * INPUTS);
    private told = 0;
    /** The zones the counted captures have met, six numbers each, and how many. */
    private readonly met = new Float64Array(6 * MOST_ZONES);
    private metZones = 0;
    private settled = 0; // captures are taken from this time on
    private clocked = 0; // when the clock of the fading was read last, and whether the instrument ran then
    private ran = false;
    private readonly host: PersistenceHost;
    private readonly now: () => number; // ms

    constructor(host: PersistenceHost, now: () => number = () => performance.now()) {
        this.host = host;
        this.now = now;
    }

    /** Whether something is there to fade, and the instrument ran when the clock was read last. */
    get fading(): boolean { return this.ran && this.density.step > 0 && this.density.captures > 0; }

    lasting(seconds: number): void {
        this.seconds = seconds;
        this.density.lasting(seconds);
        this.told = 0;
        this.dirty = this.outdated = true;
    }

    /** Forgets what was gathered: another signal is on the screen. */
    clear(): void {
        this.density.clear();
        this.dirty = this.outdated = true;
    }

    /** The plot is `width` x `height` pixels of the page. */
    resize(width: number, height: number): void {
        const d = this.density, w = Math.min(WIDEST, Math.round(width)), h = Math.min(TALLEST, Math.round(height));
        if (w < 1 || h < 1 || d.width && w < d.width * STRETCH && d.width < w * STRETCH && h < d.height * STRETCH && d.height < h * STRETCH) return;
        d.resize(w, h);
        this.dirty = true;
    }

    /** Brings the counts to the present: starts them afresh where the settings changed, and lets the old ones go. */
    refresh(): void {
        this.watch();
        this.clock();
    }

    /** A capture that came, drawn or not; true when it was counted. */
    take(frame: Frame): boolean {
        if (!this.seconds || !this.density.width) return false;
        this.refresh();
        if (!this.ran || this.clocked < this.settled) return false;
        this.select();
        const s = this.host.settings(), [from, to] = this.host.window(), { width, height } = this.density;
        const kx = width / (frame.rate * (to - from)), x0 = (-frame.triggerIndex / frame.rate - from) * width / (to - from);
        const divisions = profile.divisions_y;
        this.density.capture();
        for (let i = 0; i < INPUTS; i++) {
            const trace = frame.traces[i];
            if (!trace || !(s.inputs >>> i & 1)) continue;
            const c = s.channel[i], zero = c.offset / UNITS_PER_DIV;
            this.density.trace(i, trace.shown, x0, kx, (divisions / 2 - zero) * height / divisions, -height / (divisions * perDiv(c)), frame.peak);
        }
        return this.dirty = true;
    }

    /** Captures that met other zones are another set: the first of them starts afresh. Until it comes the old picture
        stays, as the trace on the screen does - a rare event seen in it can still be framed by one zone after another. */
    private select(): void {
        const zones = this.host.zones?.(), met = this.met, count = zones?.length ?? 0;
        let same = count === this.metZones;
        for (let i = 0; i < count; i++) {
            const z = zones![i], at = 6 * i, not = z.not ? 1 : 0;
            same = same && met[at] === z.input && met[at + 1] === z.from && met[at + 2] === z.to
                && met[at + 3] === z.low && met[at + 4] === z.high && met[at + 5] === not;
            met[at] = z.input;
            met[at + 1] = z.from;
            met[at + 2] = z.to;
            met[at + 3] = z.low;
            met[at + 4] = z.high;
            met[at + 5] = not;
        }
        this.metZones = count;
        if (!same) this.clear();
    }

    /** Starts afresh when what the counts are of is not what is set now. */
    private watch(): void {
        const s = this.host.settings(), [from, to] = this.host.window(), next = this.next, width = to - from;
        const source = s.channel[s.source];
        // in 1/25 of a division of its input: what an instrument tells back a hair off is the same level
        const level = (volts: number) => source ? Math.round(volts * tenfold(source) / perDiv(source) * UNITS_PER_DIV) : volts;
        const band = this.host.band();
        let n = 0;
        next[n++] = width;
        next[n++] = Math.round(from / width * 1000); // the position of the trigger, and a window moved along the record
        next[n++] = s.inputs;
        next[n++] = s.acquire;
        next[n++] = s.digital ? 1 : 0;
        next[n++] = s.digital ? s.logicBit : s.source;
        next[n++] = s.edge;
        next[n++] = s.triggerType;
        next[n++] = s.digital ? 0 : level(s.level);
        next[n++] = band ? level(band[0]) : 0;
        next[n++] = band ? level(band[1]) : 0;
        for (let i = 0; i < INPUTS; i++) {
            if (!(s.inputs >>> i & 1)) continue;
            const c = s.channel[i];
            next[n++] = c.voltsDiv;
            next[n++] = c.offset;
            next[n++] = c.coupling;
            next[n++] = c.probe;
            next[n++] = c.smoothing;
        }
        let same = n === this.told;
        for (let i = 0; same && i < n; i++) same = next[i] === this.of[i];
        if (same) return;
        if (this.told) this.settled = this.now() + SETTLE_MS;
        this.of.set(next);
        this.told = n;
        this.clear();
    }

    /** The fading goes by the time the instrument runs: stopped, the picture stays. */
    private clock(): void {
        const at = this.now();
        if (this.density.advance(this.ran ? at - this.clocked : 0)) this.dirty = true;
        this.clocked = at;
        this.ran = this.host.running();
    }
}
