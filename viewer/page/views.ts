// The sample stream ( a ring of millions of samples, panned and zoomed by hand ) and the spectrum of the trace.

import uPlot from "../vendor/uplot/adhoc-uplot.es.js";
import Viewer from "../../common/typescript/protocol/Viewer/gen/Viewer";
import { bitsOf, profile } from "../core/panel.ts";
import type { Piece, Stream } from "../core/device.ts";
import type { Saved } from "../core/files.ts";
import { css, laneAt, lanesOf, lineColor, LINE0, Trace, type Lanes } from "./screen";
import { si } from "./ui";

const HY = profile.divisions_y / 2; // divisions above the middle
const RECORD_LIMIT = 30_000_000; // values of one recording

/* The plot paints a frame after it is given the data, and the stream writes on in the meantime: the oldest quarter of a
   full ring is not kept, so what is written then does not fall on what is painted. */
const kept = (capacity: number): number => capacity - (capacity >> 2);

export function axes(x: (v: number) => string, y: (v: number) => string): uPlot.Axis[] {
    const grid = { stroke: () => css("--grid"), width: 1 };
    return [
        { stroke: () => css("--scale"), grid, ticks: grid, values: (_u, splits) => (splits as number[]).map(x) },
        { stroke: () => css("--scale"), grid, ticks: grid, size: 64, values: (_u, splits) => (splits as number[]).map(y) },
    ];
}

export function fit(plot: uPlot, host: HTMLElement): void {
    if (host.clientWidth > 50 && host.clientHeight > 50) plot.setSize({ width: host.clientWidth, height: host.clientHeight });
}

/** The holes of a stream worth breaking the line for: at a rate the link does not carry there is one every few
    milliseconds, and cut at each the line would be gone. Zoomed in, they are wide and show. */
const seen: uPlot.Series.GapsRefiner = (_u, _series, _from, _to, gaps) => gaps.filter(g => g[1] - g[0] > 4);

/** How the stream view is told what the panel says: the volts an input spans from the bottom of the plot to its top,
    and the label of a height, divisions from the middle. */
export interface Look { window(input: number): [number, number]; label(div: number): string }

export class StreamView {
    /* The plot reads the ring in place and is told which samples are new, so that a frame does not read again all that
       is kept. `ring.x` is the time. */
    private ring = new uPlot.Ring(2);
    /** By place: the analog inputs of the stream in volts, or the digital lines on their lanes. */
    private ys: Float32Array[] = [];
    /** What the places are, as the screen numbers them. */
    private series: number[] = [];
    private lanes: Lanes = lanesOf(0, 0);
    private base = 0; // positions of the streams before this one
    private next = 0; // the position the running stream goes on at
    private scale: Stream | undefined;
    private pack: (() => Viewer.StreamStart) | undefined; // of the scale, as a data file says it
    private following = true;
    private asked = false; // a frame of the browser is asked for, to draw what changed
    private plot: uPlot | undefined;
    private readonly host: HTMLElement;
    private parts: Saved[] = [];
    /** Seconds shown while following, 0: all that is kept. */
    window = 5;
    private taking = false;
    lostCount = 0;
    recordedCount = 0;
    private readonly look: Look;

    constructor(host: HTMLElement, look: Look) {
        this.host = host;
        this.look = look;
        new ResizeObserver(() => this.resize()).observe(host);
    }

    /** Draws at the next frame of the browser; while nothing changes, nothing runs. */
    private changed(): void {
        if (this.asked) return;
        this.asked = true;
        requestAnimationFrame(this.frame);
    }
    private readonly frame = () => {
        this.asked = false;
        if (!this.host.hidden) this.draw(); // hidden: the resize that shows it again draws
    };

    /** What the places of the stream are: its analog inputs, or with none its digital lines. A ring that is shaped anew
        starts empty. */
    private shape(series: number[]): void {
        if (this.plot && series.length === this.series.length && series.every((s, i) => s === this.series[i])) return;
        this.plot?.destroy();
        this.series = series;
        const analog = series.filter(s => s < LINE0), lines = series.filter(s => s >= LINE0);
        this.lanes = lanesOf(analog.reduce((mask, s) => mask | 1 << s, 0), lines.reduce((mask, s) => mask | 1 << (s - LINE0), 0));
        const lanePlaces = lines.map((_, k) => laneAt(this.lanes, k));
        const inLanes = (v: number) => !!lines.length && (!analog.length || v < this.lanes.top);
        const ring = this.ring = new uPlot.Ring(series.length > 8 ? 1 << 18 : series.length > 2 ? 1 << 19 : 1 << 21);
        this.ys = series.map(() => ring.column(Float32Array));
        const scales: Record<string, uPlot.Scale> = { x: { time: false }, y: { range: () => [-HY, HY] } };
        for (const s of series) if (s < LINE0) scales[`v${s}`] = { range: () => this.look.window(s) };
        const [across, up] = axes(v => si(v, "s", 6), v => inLanes(v) ? profile.lines[lines[Math.floor((this.lanes.top - v) / this.lanes.height)]! - LINE0] : this.look.label(v));
        this.plot = new uPlot({
            width: 600, height: 400, legend: { show: false }, padding: [12, 14, 0, 0], scales,
            axes: [across, { ...up, scale: "y", splits: () => [...lanePlaces, ...(analog.length ? Array.from({ length: 2 * HY - 1 }, (_, i) => i + 1 - HY).filter(v => !inLanes(v)) : [])] }],
            // auto: false - the y ranges are set, millions of samples need no search for theirs
            series: [{}, ...series.map(s => ({ stroke: () => lineColor(s), scale: s < LINE0 ? `v${s}` : "y", width: 1, points: { show: false }, gaps: seen, auto: false }))],
        }, [ring.x, ...this.ys], this.host);
        const byHand = () => this.following = false; // pan and zoom are the library's own
        this.plot.over.addEventListener("pointerdown", byHand);
        this.plot.over.addEventListener("wheel", byHand, { passive: true });
        this.plot.over.addEventListener("dblclick", () => this.live());
        this.resize();
    }

    resize(): void { if (this.plot) fit(this.plot, this.host); this.changed(); }
    live(): void { this.following = true; this.changed(); }
    /** The volts a division or the positions changed. */
    rescale(): void { this.changed(); }

    clear(): void {
        this.ring.clear();
        this.base = this.next = this.lostCount = this.recordedCount = 0;
        this.parts = [];
        this.following = true;
        this.changed();
    }

    get recording(): boolean { return this.taking; }
    set recording(on: boolean) {
        this.taking = on;
        if (on && this.pack) this.parts.push({ start: this.pack() }); // the scale the next samples have
    }

    /** The scale of the samples that follow. */
    start(scale: Stream, pack: () => Viewer.StreamStart): void {
        if (this.scale && scale.rate_hz !== this.scale.rate_hz) { this.ring.clear(); this.base = this.next = 0; } // another rate: the positions start anew
        this.shape([...scale.inputs, ...bitsOf(scale.logic).map(b => LINE0 + b)]);
        this.scale = scale;
        this.pack = pack;
        if (this.taking) this.parts.push({ start: pack() });
    }

    /** `volts` - of each analog input of the stream, or `logic` - its pins; `raw` is what a recording keeps. */
    add(first: number, volts: Float32Array[], logic: Uint16Array | undefined, raw?: Piece): void {
        const rate = this.scale?.rate_hz, places = this.ys.length;
        if (!rate || !places) return;
        const analog = this.series.filter(s => s < LINE0).length; // they come first
        if (analog ? volts.length !== analog : !logic) return;
        this.rejoin(first, rate);
        const ring = this.ring, n = analog ? volts[0].length : logic!.length, from = this.base + first;
        const swing = 0.35 * this.lanes.height;
        let shown = 0;                                  // the pins on the lanes
        for (let k = analog; k < places; k++) shown |= 1 << (this.series[k] - LINE0);
        this.next = first + n;
        for (let i = 0; i < n; i++) {
            /* a lane between two changes is straight: of the digital pins only the instants around a change are kept */
            if (!analog && i && i < n - 1) {
                const v = logic![i] & shown;
                if (v === (logic![i - 1] & shown) && v === (logic![i + 1] & shown)) continue;
            }
            const at = ring.next;
            for (let k = 0; k < analog; k++) this.ys[k][at] = volts[k][i];
            for (let k = analog; k < places; k++) this.ys[k][at] = logic ? laneAt(this.lanes, k - analog) + (logic[i] >> (this.series[k] - LINE0) & 1 ? swing : -swing) : NaN;
            this.publish((from + i) / rate);
        }
        if (this.taking && raw && this.recordedCount < RECORD_LIMIT) {
            // the arrays of a piece are filled again by the next one
            this.parts.push({ first, codes: raw.codes?.slice(), logic: raw.logic?.slice() });
            this.recordedCount += n * (analog || 1); // values
        }
        this.changed();
    }

    lost(first: number, count: number): void {
        const rate = this.scale?.rate_hz;
        this.lostCount += count;
        if (this.taking) this.parts.push({ first, lost: count });
        if (!rate || !this.plot) return;
        this.rejoin(first, rate);
        this.gap((this.base + first) / rate);
        this.next = first + count;
        this.changed();
    }

    /** A position below the one expected: the stream was started anew ( a setting changed ), or its number went round
        32 bits. Its times are put after the ones there are. */
    private rejoin(first: number, rate: number): void {
        if (first >= this.next) return;
        this.base += this.next;
        this.next = 0;
        this.gap(this.base / rate);
    }

    /** A break in the lines at time `t`. */
    private gap(t: number): void {
        const at = this.ring.next;
        for (const l of this.ys) l[at] = NaN;
        this.publish(t);
    }

    /** The point written into the slot `ring.next` joins the ring, at time `t`. */
    private publish(t: number): void {
        const ring = this.ring;
        ring.append(t);
        if (ring.count > kept(ring.capacity)) { ring.head = (ring.head + 1) & ring.mask; ring.count--; }
    }

    private draw(): void {
        const ring = this.ring;
        if (!ring.count || !this.plot) return;
        this.plot.setData([ring.x, ...this.ys], { ring, fit: this.following }); // a view set by hand stays
        this.plot.setScale("y", { min: -HY, max: HY });
        if (!this.following) return;
        const last = ring.x[(ring.head + ring.count - 1) & ring.mask], first = ring.x[ring.head];
        // a ring that has dropped samples may hold less than the window: what it holds fills the screen then
        const from = !this.window ? first : ring.count === kept(ring.capacity) ? Math.max(last - this.window, first) : last - this.window;
        this.plot.setScale("x", { min: from, max: Math.max(last, from + 1e-6) });
    }

    /** The recording, or undefined while it holds no samples. */
    data(): readonly Saved[] | undefined { return this.recordedCount ? this.parts : undefined; }
}

/** Magnitude spectrum, Hann window, in dB of 1 V amplitude. */
export class Spectrum {
    private readonly plot: uPlot;
    private held = false; // the frequency span was set by hand
    // what one length of transform needs, made once and filled by every capture of that length
    private re = new Float64Array(0);
    private im = this.re;
    private hann = this.re;
    private f = this.re;
    private db = this.re;
    private step = 0; // of the frequencies in `f`
    private pen = "--reference"; // of what the spectrum is of

    constructor(host: HTMLElement) {
        this.plot = new uPlot({
            width: 600, height: 200, legend: { show: false }, padding: [12, 14, 0, 0],
            scales: { x: { time: false }, y: { range: [-80, 20] } },
            axes: axes(v => si(v, "Hz", 4), v => `${v} dB`),
            series: [{}, { stroke: () => css(this.pen), width: 1, points: { show: false } }],
        }, [[0], [0]], host);
        const byHand = () => this.held = true;
        this.plot.over.addEventListener("pointerdown", byHand);
        this.plot.over.addEventListener("wheel", byHand, { passive: true });
        this.plot.over.addEventListener("dblclick", () => this.held = false);
        new ResizeObserver(() => fit(this.plot, host)).observe(host);
        fit(this.plot, host);
    }

    /** `pen` - the colour of what the trace is of. */
    show(trace: Trace, pen: string): void {
        this.pen = pen;
        let n = 1;
        while (n * 2 <= trace.count) n *= 2;
        if (n < 16) return;
        const half = n / 2;
        if (this.re.length !== n) {
            this.re = new Float64Array(n);
            this.im = new Float64Array(n);
            this.hann = Float64Array.from(this.re, (_, i) => 0.5 - 0.5 * Math.cos(2 * Math.PI * i / (n - 1)));
            this.f = new Float64Array(half);
            this.db = new Float64Array(half);
            this.step = 0;
        }
        const { re, im, hann, f, db } = this;
        if (this.step !== trace.step) {
            this.step = trace.step;
            for (let i = 0; i < half; i++) f[i] = i / (n * trace.step);
        }
        let mean = 0;
        for (let i = 0; i < n; i++) mean += trace.values[i] / n;
        for (let i = 0; i < n; i++) re[i] = (trace.values[i] - mean) * hann[i];
        im.fill(0);
        fft(re, im);
        // 4/n: one side, Hann. Math.hypot would take a list of its arguments for every bin
        for (let i = 0; i < half; i++) db[i] = Math.max(-80, 20 * Math.log10(Math.sqrt(re[i] * re[i] + im[i] * im[i]) * 4 / n + 1e-9));
        this.plot.setData([f, db], { fit: !this.held });
    }
}

function fft(re: Float64Array, im: Float64Array): void {
    const n = re.length;
    for (let i = 1, j = 0; i < n; i++) {
        let bit = n >> 1;
        for (; j & bit; bit >>= 1) j ^= bit;
        j |= bit;
        if (i < j) {
            const a = re[i]; re[i] = re[j]; re[j] = a;
        }
    }
    for (let size = 2; size <= n; size *= 2) {
        const angle = -2 * Math.PI / size, wr = Math.cos(angle), wi = Math.sin(angle);
        for (let start = 0; start < n; start += size) {
            let cr = 1, ci = 0;
            for (let k = 0; k < size / 2; k++) {
                const a = start + k, b = a + size / 2;
                const tr = re[b] * cr - im[b] * ci, ti = re[b] * ci + im[b] * cr;
                re[b] = re[a] - tr; im[b] = im[a] - ti;
                re[a] += tr; im[a] += ti;
                const next = cr * wr - ci * wi;
                ci = cr * wi + ci * wr;
                cr = next;
            }
        }
    }
}
