// The screen of the oscilloscope: the traces of a capture on a grid of 10 × 8 divisions - the analog inputs that are
// taken and, on lanes below them, the digital lines - markers to drag, cursors, a kept reference and the whole record,
// marks of the highest and the lowest value at the right edge and a crosshair under the mouse.

import uPlot from "../vendor/uplot/adhoc-uplot.es.js";
import { COLUMNS, UNITS_PER_DIV, INPUTS, bitsOf, profile, nearest } from "../core/panel.ts";
import type { Frame } from "../core/dsp.ts";
import type { Limits } from "../core/device.ts";
import { MASK_COLUMNS } from "../core/mask.ts";
import { extremes, sampleAt, voltsWritten, timeWritten, type Written } from "../core/marks.ts";
import { Peaks, type Seen } from "./peaks.ts";
import { Crosshair, type CrossTold } from "./crosshair.ts";
import { h, si, t } from "./ui";
import { Zooms } from "./zoom.ts";
import { beamPen } from "./beams.ts";

/** The part of a record the overview spans while captures come. */
const OVERVIEW_PART = 0.75;
/** Points of a trace the chart takes: over the longest capture of a running instrument, with peaks. A longer record -
    the record memory read out, a long file - is drawn in a window of it, see Screen.takeWindow(). */
const SIZE = 65536;
/** Points of the overview of a record longer than that: over twice the pixels of the widest strip. */
const WHOLE = 8192;
/* The strip under the screen shows only when it says more than the screen: the record reaches beyond the screen - by
   more than STRIP_FROM of its width, and until less than STRIP_TILL of it - or a zoomed part is off the screen. It then
   stays STRIP_KEPT ms, so that the plot does not change its height while captures come. */
const STRIP_FROM = 0.05, STRIP_TILL = 0.02, STRIP_KEPT = 1500;
const LANE_SWING = 0.35;

/* The grid of the instrument: divisions across, up, and those above the middle. */
const DX = profile.divisions_x, DY = profile.divisions_y, HY = DY / 2;
const WHEEL_MOVE = 5; // 1/25 of a division: what a notch of the wheel moves a trace

/* What is drawn is numbered: an analog input by its number, the digital line PBn as LINE0 + n. */
export const LINE0 = INPUTS;
const SERIES = INPUTS + 16;

export const seriesName = (s: number): string => s >= LINE0 ? profile.lines[s - LINE0] : profile.channels[s];
/** The pen: a lasting one for every digital line, and of every analog input the colour of its beam, which the user may
    have chosen ( beams.ts ). */
export const seriesPen = (s: number): string => s >= LINE0 ? `--d${(s - LINE0) % 8}` : beamPen(s);
export const lineColor = (s: number): string => css(seriesPen(s));

/** Where the digital lines stand, divisions from the middle: under the traces of the inputs, or over the whole screen
    where there are none. `lines` - those taken, from the top. */
export interface Lanes { lines: number[]; top: number; height: number }
export function lanesOf(inputs: number, mask: number): Lanes {
    const lines = bitsOf(mask), height = inputs ? Math.min(0.5, HY / (lines.length || 1)) : Math.min(1, DY / (lines.length || 1));
    return { lines, top: inputs ? -HY + height * lines.length : HY, height };
}
export const laneAt = (l: Lanes, k: number): number => l.top - (k + 0.5) * l.height;
/** The line whose lane is at `d` divisions from the middle. */
export function lineAt(l: Lanes, d: number): number | undefined {
    return l.lines[Math.floor((l.top - d) / l.height)];
}

export interface ScreenChannel { perDiv: number; offset: number } // volts a division at the tip; position, 1/25 div

export interface View {
    timeDiv: number; triggerPosition: number;
    /** The analog inputs taken, bit n - input n; the digital lines taken, bit n - PBn. */
    inputs: number; lines: number;
    /** By input. */
    channels: ScreenChannel[];
    /** What the knobs, the scale, the cursors and the tools are of: a series. */
    focus: number;
    /** The trigger level, volts at the tip of input `source`; `digital`: it watches line `logicBit` instead. */
    level: number; source: number; digital: boolean; edge: number;
    /** The trigger watches an input that is not on the screen: there is no level to draw. */
    external?: boolean;
    /** A trigger between two thresholds: both, volts at the tip of input `source`, the upper one first. */
    thresholds?: readonly [number, number];
    /** The trigger has no slope: its mark shows none. */
    noSlope?: boolean;
    logicBit: number;
    running?: boolean;
}

/** A trace worked out of the capture: its values in its own units, where its zero stands ( divisions from the middle ),
    its units a division, and what is written of it. */
export interface MathLine { values: ArrayLike<number>; rate_hz: number; start_s: number; perDiv: number; zero: number; label: string }

export interface ScreenNote { from: number; to: number; text: string; short?: string; bad?: boolean; current?: boolean } // seconds from the trigger

export interface ScreenActions {
    timeDiv(step: number): void;
    voltsDiv(step: number): void;
    /** Volts per division of `input`, the point `at` divisions from the middle staying where it is. */
    scaleTrace(input: number, step: number, at: number): void;
    /** The trace of `input` up ( `units` of 1/25 of a division ) or down. */
    moveTrace(input: number, units: number): void;
    offset(input: number, units: number): void;
    level(volts: number): void;
    /** A threshold of a trigger between two, 0 - the upper one, was dragged to `volts` at the tip. */
    threshold(which: number, volts: number): void;
    position(columns: number): void;
    /** The zero of the math trace was dragged to `zero` divisions from the middle; undefined: a double tap on it. */
    mathMove(zero: number | undefined): void;
    /** A trace or a digital line was tapped: the knobs and the tools are of it from here on. */
    choose(series: number): void;
    /** Double taps on the marks: the trigger to the middle of the screen, the level to 50 %. ( A double tap on the
        traces opens or closes a zoom window. ) */
    centre(): void;
    half(): void;
}

export interface Trace { start: number; step: number; values: Float64Array; count: number } // seconds, volts

export function css(name: string): string { return getComputedStyle(document.documentElement).getPropertyValue(name).trim(); }

export class Screen {
    private view: View = {
        timeDiv: nearest(profile.tdiv_ns, 1e6), triggerPosition: COLUMNS / 2, inputs: profile.available & -profile.available, lines: 0,
        channels: Array.from({ length: INPUTS }, () => ({ perDiv: 0.5, offset: -75 })),
        focus: bitsOf(profile.available)[0], level: 1.65, source: bitsOf(profile.available)[0], digital: false, edge: 0, logicBit: 0,
    };
    private readonly x = new Float64Array(SIZE);
    private readonly ref = new Float64Array(SIZE);
    /** By series: made when a series is first drawn. */
    private readonly lines: Float64Array[] = new Array(SERIES).fill(new Float64Array(SIZE).fill(NaN));
    private readonly own = new Array<Float64Array | undefined>(SERIES);
    private readonly used = new Array<boolean>(SERIES).fill(false);
    /* The points drawn stand for a window of the record. A record of up to SIZE samples is the window, a point a sample.
       Of a longer one the window is what is seen and half a screen to each side; where that is still too much, `bucket`
       samples give two points - the lowest and the highest - and nothing that is in the record is lost from the picture. */
    private count = 0;           // points drawn
    private total = 0;           // samples of the record
    private first = 0;           // the sample point 0 stands at
    private last = 0;            // the sample the window ends before
    private bucket = 1;          // samples to two points; 1: a point a sample
    private taken: Frame | undefined; // whose samples the window holds
    private readonly source = new Array<ArrayLike<number> | undefined>(INPUTS); // volts of an input at the points
    private logicSource: ArrayLike<number> | undefined; // the digital lines at the points
    private readonly cut = new Array<Float32Array | undefined>(INPUTS);
    private cutLogic: Uint16Array | undefined;
    /** The overview of a long record: every series over the whole of it, made once for a capture. */
    private readonly whole = new Array<{ frame: Frame; values: Float32Array } | undefined>(SERIES);
    private wholeDrawn: Float32Array | undefined;
    private reference: Trace | undefined;
    private shift = 0; // seconds the window was moved along the record, on this side only
    private readonly plot: uPlot;
    private readonly layer = h("div", { class: "layer" });
    private readonly zeroMarks = Array.from({ length: INPUTS }, (_, i) => {
        const mark = h("div", { class: "mark zero", textContent: seriesName(i), hidden: true });
        mark.style.setProperty("--pen", `var(${seriesPen(i)})`);
        return mark;
    });
    private readonly levelMark = h("div", { class: "mark level", textContent: "T" });
    private readonly posMark = h("div", { class: "mark position", textContent: "T" });
    /** The two thresholds of a trigger between two: the upper one first. */
    private readonly thresholdMarks = ["H", "L"].map(textContent => h("div", { class: "mark level threshold", textContent, hidden: true }));
    private readonly thresholdLines = [0, 1].map(() => h("div", { class: "guide horizontal", hidden: true }));
    private readonly bubble = h("div", { class: "osd", hidden: true });
    /** The trace the wheel with Shift ( volts per division ) or Ctrl ( position ) is about, and where the pointer was when
        it was taken. */
    private aim: { input: number; move: boolean; x: number; y: number } | undefined;
    /** Where the mouse is over the traces. */
    private hover: { x: number; y: number; w: number; h: number } | undefined;
    private readonly aimTag = h("div", { class: "aim-tag", hidden: true });
    private bubbleTimer: number | undefined;
    /** The math trace of a capture, asked for at every drawing; undefined: there is none. */
    math: ((frame: Frame) => MathLine | undefined) | undefined;
    private mathLine: MathLine | undefined;
    private readonly mathValues = new Float64Array(SIZE).fill(NaN);
    private mathUsed = false;
    private readonly mathMark = h("div", { class: "mark zero math", textContent: "M", hidden: true });
    private readonly mathTag = h("div", { class: "math-tag", hidden: true });
    private readonly levelLine = h("div", { class: "guide horizontal" });
    private readonly probeLine = h("div", { class: "probe line", hidden: true });
    private readonly probeDot = h("div", { class: "probe dot", hidden: true });
    private readonly probeTag = h("div", { class: "probe tag", hidden: true });
    private looked: { x: number; y: number } | undefined;
    private readonly readout = h("div", { class: "readout" });
    private readonly notes = h("div", { class: "notes" });
    private noted: readonly ScreenNote[] = [];
    private readonly marks = h("div", { class: "notes pointed" });
    private marked: readonly ScreenNote[] = [];
    private readonly places = h("div", { class: "notes pointed found" });
    private placed: readonly ScreenNote[] = [];
    /** The width of a character of a note as this screen draws it: the text size is the reader's to set. */
    private noteChar = 0;
    private readonly cursorLines = [h("div", { class: "cursor vertical" }), h("div", { class: "cursor vertical" }),
        h("div", { class: "cursor horizontal" }), h("div", { class: "cursor horizontal" })];
    private cursors: number[] | undefined; // t1, t2 seconds; y1, y2 divisions
    /** Told that a cursor line was dragged. */
    cursorsMoved: (() => void) | undefined;
    private readonly overview = h("canvas", { class: "overview", hidden: true });
    /** The record reaches beyond the screen; when the strip was last needed. */
    private beyond = false;
    private neededAt = -Infinity;
    private stripTimer: number | undefined;
    /** What the strip spans while a pointer drags on it: it stays put under the finger. */
    private stripHeld: [number, number] | undefined;
    /** The zoom windows: parts of the record shown larger. */
    readonly zooms = new Zooms({
        frame: () => this.frame,
        view: () => this.view,
        range: () => this.xRange(),
        record: () => this.total > 1 && this.frame ? this.recordSpan() : undefined,
        math: () => this.mathLine,
        reference: () => this.reference,
        color: css,
        seriesPen,
        lanes: () => lanesOf(this.view.inputs, this.view.lines),
        laneAt,
        moved: () => { this.drawOverview(); this.placePeaks(); },
    });
    /** Where the times and the volts of the traces stand, for what another module lays over them ( zones.ts ). */
    readonly space = {
        span: (): [number, number] => this.xRange(),
        divs: (volts: number, input: number): number => this.divs(volts, input),
        volts: (divs: number, input: number): number => this.volts(divs, input),
        inputs: (): number => this.view.inputs,
        /** Puts `el` over the traces and their marks, under the words and the crosshair. */
        cover: (el: HTMLElement): void => { this.layer.insertBefore(el, this.notes); },
    };
    /** Told whenever the marks are placed: what lies over the traces follows them. */
    onPlaced: (() => void) | undefined;
    /** The highest and the lowest value of what is seen, by input, and their marks. */
    private seen: Omit<Seen, "y">[] = [];
    private readonly peaks = new Peaks();
    private readonly cross = new Crosshair((x, y, w, h) => this.crossAt(x, y, w, h));
    private readonly host: HTMLElement;
    private readonly box: HTMLElement;
    private readonly act: ScreenActions;

    constructor(host: HTMLElement, actions: ScreenActions) {
        this.host = host;
        this.act = actions;
        this.box = h("div", { class: "plot" });
        host.append(this.box, this.overview);
        this.plot = new uPlot({
            width: 600, height: 400,
            legend: { show: false },
            gpu: false, // the saved picture copies the pixels of the chart
            cursor: { show: false },
            padding: [0, 0, 0, 0],
            scales: {
                x: { time: false, range: () => this.xRange() },
                y: { range: () => [-HY, HY] },
            },
            axes: [{ show: false }, { show: false }], // a graticule of an oscilloscope is drawn instead
            hooks: { drawClear: [u => { this.graticule(u); this.underlay?.(u.ctx, u.bbox.left, u.bbox.top, u.bbox.width, u.bbox.height); }] },
            series: [
                {},
                { stroke: () => css("--reference"), width: 1, points: { show: false } }, // under the live traces
                ...this.lines.map((_, i) => ({ stroke: () => lineColor(i), width: 1.5, show: false, points: { show: false } })),
                { stroke: () => css("--math"), width: 1.5, show: false, points: { show: false } }, // over the inputs
            ],
        }, [this.x, this.ref, ...this.lines, this.mathValues], this.box);
        this.layer.append(this.maskCanvas, this.levelLine, ...this.thresholdLines, ...this.cursorLines, this.peaks.el, this.zooms.marks, ...this.zeroMarks, ...this.thresholdMarks, this.levelMark, this.posMark, this.mathMark, this.mathTag, this.readout, this.probeLine, this.probeDot, this.probeTag, this.notes, this.marks, this.places, this.cross.el, this.aimTag, this.bubble);
        this.cross.watch(this.layer);
        this.plot.over.append(this.layer);
        this.gestures();
        new ResizeObserver(() => this.resize()).observe(this.box);
        this.overviewGestures();
        this.draw();
    }

    private readonly maskCanvas = h("canvas", { class: "mask-limits", hidden: true });
    private maskLimits: readonly (Limits | undefined)[] = [];
    private maskDrawn = "";

    /** The limits a mask test holds the inputs to, by input, drawn over the traces; [] - none. */
    setMask(limits: readonly (Limits | undefined)[]): void {
        if (limits.length === this.maskLimits.length && limits.every((l, i) => l === this.maskLimits[i])) return;
        this.maskLimits = limits;
        this.maskDrawn = "";
        this.drawMask();
    }

    /** The limits stand on the grid, in the columns of the instrument's screen: not while this one is moved along. */
    private drawMask(): void {
        const c = this.maskCanvas, w = this.plot.over.clientWidth, hgt = this.plot.over.clientHeight;
        const shown = this.shift === 0 ? this.maskLimits.map((l, i) => this.view.inputs >>> i & 1 ? l : undefined) : [];
        c.hidden = !shown.some(l => l);
        if (c.hidden || !w || !hgt) { this.maskDrawn = ""; return; }
        const ratio = window.devicePixelRatio || 1, key = `${w} ${hgt} ${ratio} ${shown.map(l => !!l)}`;
        if (key === this.maskDrawn) return;
        this.maskDrawn = key;
        c.width = Math.round(w * ratio);
        c.height = Math.round(hgt * ratio);
        const g = c.getContext("2d")!;
        g.setTransform(ratio, 0, 0, ratio, 0, 0);
        shown.forEach((limits, input) => {
            if (!limits) return;
            const x = (column: number) => (column + 0.5) / MASK_COLUMNS * w, y = (code: number) => (HY - code / UNITS_PER_DIV) / DY * hgt;
            g.beginPath();
            for (let i = 0; i < MASK_COLUMNS; i++) g.lineTo(x(i), y(limits.high[i]));
            for (let i = MASK_COLUMNS - 1; i >= 0; i--) g.lineTo(x(i), y(limits.low[i]));
            g.closePath();
            g.fillStyle = g.strokeStyle = lineColor(input);
            g.globalAlpha = 0.14;
            g.fill();
            g.globalAlpha = 0.7;
            g.lineWidth = 1;
            g.stroke();
            g.globalAlpha = 1;
        });
    }

    /** The analog input the scale and the cursors are of; with none taken, undefined. */
    private get analog(): number | undefined {
        const v = this.view;
        return v.focus < LINE0 ? v.focus : v.inputs ? bitsOf(v.inputs)[0] : undefined;
    }

    /** Whether the capture holds series `s`. */
    private has(s: number): boolean {
        const f = this.frame;
        return !!f && (s >= LINE0 ? !!f.logic && !!(f.lines >>> (s - LINE0) & 1) : !!f.traces[s]);
    }

    /** Volts of an input, or the level of a digital line, at sample `i`. */
    private valueAt(i: number, s: number): number {
        return s >= LINE0 ? this.logicSource![i] >> (s - LINE0) & 1 : this.source[s]![i];
    }

    /** Seconds from the trigger of the first and the last sample of the record. */
    private recordSpan(): [number, number] {
        const f = this.frame, dt = f ? 1 / f.rate : 0, trigger = f?.triggerIndex ?? 0;
        return [-trigger * dt, (this.total - 1 - trigger) * dt];
    }

    /** Gives the points their times and their samples: the whole record, or the window of a long one that is looked at. */
    private takeWindow(): void {
        const f = this.frame;
        if (!f) return;
        const total = this.total;
        let from = 0, to = total, m = 1;
        if (total > SIZE) {
            const [a, b] = this.xRange(), lo = a * f.rate + f.triggerIndex, hi = b * f.rate + f.triggerIndex;
            const span = Math.min(total, 2 * Math.ceil(hi - lo) + 2); // what is seen, and as much around it
            m = span > SIZE ? Math.ceil(2 * span / (SIZE - 8)) : 1;
            // while what is seen stays inside the window that is taken, a drag of it costs nothing
            if (f === this.taken && m === this.bucket && Math.max(0, lo) >= this.first && Math.min(total, hi) <= this.last) return;
            from = Math.max(0, Math.min(total - span, Math.floor((lo + hi - span) / 2)));
            to = from + span;
            from -= from % m; // the same samples fall into a bucket wherever the window stands: a trace does not shimmer
        } else if (f === this.taken) return;
        this.taken = f;
        this.first = from;
        this.last = to;
        this.bucket = m;
        const count = m === 1 ? to - from : 2 * Math.ceil((to - from) / m), trigger = f.triggerIndex, rate = f.rate;
        this.count = count;
        for (let i = 0; i < count; i++) this.x[i] = (from + (m === 1 ? i : i * m / 2) - trigger) / rate;
        for (let c = 0; c < INPUTS; c++) {
            const shown = f.traces[c]?.shown;
            if (!shown) this.source[c] = undefined;
            else if (m === 1) this.source[c] = from === 0 && to === total ? shown : shown.subarray(from, to);
            else this.source[c] = envelope(shown, from, to, m, this.cut[c] ??= new Float32Array(SIZE));
        }
        const logic = f.logic;
        if (!logic || m === 1) this.logicSource = logic && (from === 0 && to === total ? logic : logic.subarray(from, to));
        else this.logicSource = envelopeOfLines(logic, from, to, m, this.cutLogic ??= new Uint16Array(SIZE));
    }

    /** Volts of an input as divisions from the middle, and back. */
    private divs(volts: number, c: number): number { const ch = this.view.channels[c]; return volts / ch.perDiv + ch.offset / UNITS_PER_DIV; }
    private volts(divs: number, c: number): number { const ch = this.view.channels[c]; return (divs - ch.offset / UNITS_PER_DIV) * ch.perDiv; }

    /** Reads the trace where the eye is, in the coordinates of the page as laid out: the voltage and the time there. */
    probe(at: { x: number; y: number } | undefined): void {
        this.looked = at;
        this.placeProbe();
    }

    private probed = -1;
    private probedAt = 0;

    private placeProbe(): void {
        const at = this.looked, hgt = this.plot.over.clientHeight, w = this.plot.over.clientWidth;
        let x = at?.x ?? -1, y = at?.y ?? -1;
        // offsets are those of the layout: a magnified page does not move them
        for (let e: HTMLElement | null = this.layer; e && e !== document.body; e = e.offsetParent as HTMLElement | null) {
            x -= e.offsetLeft + (e.offsetParent?.clientLeft ?? 0);
            y -= e.offsetTop + (e.offsetParent?.clientTop ?? 0);
        }
        const [x0, x1] = this.xRange();
        const at_s = x0 + x / w * (x1 - x0), i = this.count < 2 ? -1 : Math.round((at_s - this.x[0]) / (this.x[1] - this.x[0]));
        const inside = at !== undefined && !this.host.hidden && x >= 0 && x <= w && y >= 0 && y <= hgt && i >= 0 && i < this.count;
        this.probeLine.hidden = this.probeDot.hidden = this.probeTag.hidden = !inside;
        if (!inside) return;
        const bit = lineAt(lanesOf(this.view.inputs, this.view.lines), HY - y / hgt * DY);
        const s = bit === undefined ? this.view.focus : LINE0 + bit;
        if (!this.has(s)) { this.probeLine.hidden = this.probeDot.hidden = this.probeTag.hidden = true; return; }
        const v = this.valueAt(i, s), d = s >= LINE0 ? this.lines[s][i] : this.divs(v, s);
        this.probeLine.style.left = this.probeDot.style.left = `${x}px`;
        this.probeDot.style.top = `${Math.min(hgt, Math.max(0, (HY - d) / DY * hgt))}px`;
        // a finger that stays reads a number that stands long enough to be read
        const now = performance.now();
        if (i !== this.probed || now - this.probedAt >= 500) {
            this.probed = i;
            this.probedAt = now;
            this.probeTag.textContent = `${seriesName(s)} ${s >= LINE0 ? `= ${v}` : si(v, "V", 3)}   ${timeLabel(at_s, this.perDiv() / 10)}`;
        }
        this.probeTag.style.left = `${Math.min(w - 48, Math.max(48, x))}px`;
        this.probeTag.style.top = `${y > 34 ? y - 30 : y + 14}px`;
    }

    /** The two times of the cursors, seconds from the trigger, the earlier first; undefined without cursors. */
    cursorTimes(): [number, number] | undefined {
        const c = this.cursors;
        return c && [Math.min(c[0], c[1]), Math.max(c[0], c[1])];
    }

    /** Words over the trace at their times: what a decoder reads. */
    annotate(notes: readonly ScreenNote[]): void {
        this.noted = notes;
        this.boxes(this.notes, notes);
    }

    /** Places another viewer points at: an AI, or a person at another screen. */
    point(notes: readonly ScreenNote[]): void {
        this.marked = notes;
        this.boxes(this.marks, notes);
    }

    /** The places an analysis speaks of; the current one says its words. */
    found(notes: readonly ScreenNote[]): void {
        this.placed = notes;
        this.boxes(this.places, notes);
    }

    /** Brings a place onto the screen: the window moves along the record, the instrument stays as it is. */
    showAt(from: number, to: number): void {
        const [a, b] = this.xRange(), width = b - a;
        if (from >= a + width * 0.05 && to <= b - width * 0.05) return;
        const left = to - from < width * 0.8 ? (from + to - width) / 2 : from - width * 0.1;
        this.shift += left - a;
        this.draw();
    }

    private boxes(row: HTMLElement, notes: readonly ScreenNote[]): void {
        // the boxes stay from capture to capture: only as many are made or removed as the count changed by
        const boxes = row.children;
        while (boxes.length > notes.length) row.lastElementChild!.remove();
        while (boxes.length < notes.length) row.append(h("span"));
        for (let i = 0; i < notes.length; i++) boxes[i].className = `${notes[i].bad ? "bad" : ""}${notes[i].current ? " current" : ""}`;
        this.placeNotes();
    }

    private placeNotes(): void {
        this.placeRow(this.notes, this.noted);
        this.placeRow(this.marks, this.marked);
        this.placeRow(this.places, this.placed);
    }

    private placeRow(row: HTMLElement, notes: readonly ScreenNote[]): void {
        const w = this.plot.over.clientWidth, [x0, x1] = this.xRange();
        notes.forEach((n, i) => {
            const el = row.children[i] as HTMLElement, a = (n.from - x0) / (x1 - x0) * w, b = (n.to - x0) / (x1 - x0) * w;
            el.hidden = b < 0 || a > w;
            // one row: a box is as wide as its word on the trace, so neighbours never meet, and says as much as fits
            if (!this.noteChar && !el.hidden) {
                el.style.width = "auto";
                el.textContent = "0000000000";
                this.noteChar = el.offsetWidth / 10;
            }
            // a box cut by an edge says it in the part that is seen
            const left = Math.max(a, 0), width = Math.max(2, Math.min(b, w) - left - 1), fits = (s: string) => s.length * this.noteChar + 2 <= width;
            el.style.left = `${left}px`;
            el.style.width = `${width}px`;
            // what is pointed at says its word whole, over its band
            const said = row !== this.notes || fits(n.text) ? n.text : n.short !== undefined && fits(n.short) ? n.short : "";
            if (el.textContent !== said) el.textContent = said;
        });
    }

    /** Says for a moment what a turn or a drag sets, over the trace. */
    osd(text: string): void {
        this.bubble.textContent = text;
        this.bubble.hidden = false;
        clearTimeout(this.bubbleTimer);
        this.bubbleTimer = window.setTimeout(() => this.bubble.hidden = true, 1100);
    }

    /** The divisions, the centre lines ticked five times a division, what a division is worth along the edges. */
    private graticule(u: uPlot): void {
        const g = u.ctx, { left, top, width, height } = u.bbox, r = g.canvas.width / (g.canvas.clientWidth || g.canvas.width); // canvas pixels per CSS pixel
        const [x0, x1] = this.xRange();
        const across = (i: number) => Math.round(left + width * i / DX) + 0.5, down = (j: number) => Math.round(top + height * j / DY) + 0.5;
        const line = (ax: number, ay: number, bx: number, by: number) => { g.moveTo(ax, ay); g.lineTo(bx, by); };
        g.save();
        g.lineWidth = 1;
        const v0 = this.view, lanes = lanesOf(v0.inputs, v0.lines), analog = this.analog;
        const laneTop = (k: number) => top + height * (HY - lanes.top + k * lanes.height) / DY;
        const focused = lanes.lines.indexOf(v0.focus - LINE0);
        if (focused >= 0) { // the chosen line stands out
            g.fillStyle = css("--window");
            g.fillRect(left, laneTop(focused), width, height * lanes.height / DY);
        }
        g.strokeStyle = css("--grid");
        g.setLineDash([r, 4 * r]);
        g.beginPath();
        for (let i = 1; i < DX; i++) if (i !== DX / 2) line(across(i), top, across(i), top + height);
        for (let j = 1; j < DY; j++) if (j !== HY || analog === undefined) line(left, down(j), left + width, down(j));
        g.stroke();
        g.setLineDash([]);
        g.strokeStyle = css("--axis");
        g.beginPath();
        line(across(DX / 2), top, across(DX / 2), top + height);
        if (analog !== undefined) {
            line(left, down(HY), left + width, down(HY));
            for (let i = 1; i < 5 * DX; i++) line(Math.round(left + width * i / (5 * DX)) + 0.5, down(HY) - 3 * r, Math.round(left + width * i / (5 * DX)) + 0.5, down(HY) + 3 * r);
            for (let j = 1; j < 5 * DY; j++) line(across(DX / 2) - 3 * r, Math.round(top + height * j / (5 * DY)) + 0.5, across(DX / 2) + 3 * r, Math.round(top + height * j / (5 * DY)) + 0.5);
        }
        g.stroke();
        g.fillStyle = analog === undefined ? css("--scale") : lineColor(analog); // the volts are those of this input
        g.font = `${10 * r}px system-ui, sans-serif`;
        g.textBaseline = "middle";
        if (analog !== undefined)
            for (let j = 1; j < DY; j++) {
                if (lanes.lines.length && down(j) > laneTop(0)) break; // the lanes are there
                const v = this.volts(HY - j, analog);
                g.fillText(Math.abs(v) < v0.channels[analog].perDiv / 100 ? "0" : si(v, "V", 4), left + 28 * r, down(j) - 7 * r);
            }
        g.font = `bold ${Math.min(11, lanes.height * height / DY / r) * r}px system-ui, sans-serif`;
        lanes.lines.forEach((bit, k) => {
            g.fillStyle = lineColor(LINE0 + bit);
            g.fillText(profile.lines[bit], left + 5 * r, laneTop(k + 0.5));
        });
        g.fillStyle = css("--scale");
        g.font = `${10 * r}px system-ui, sans-serif`;
        g.textAlign = "center";
        const skip = width / DX < 62 * r ? 2 : 1;
        for (let i = 1; i < DX; i += skip) {
            const v = x0 + (x1 - x0) * i / DX;
            g.fillText(Math.abs(v) < this.perDiv() / 1000 ? "0" : timeLabel(v, this.perDiv()), across(i), (lanes.lines.length ? laneTop(0) : top + height) - 9 * r);
        }
        g.restore();
    }

    private perDiv(): number { return profile.tdiv_ns[this.view.timeDiv] * 1e-9; }
    private xRange(): [number, number] {
        const width = DX * this.perDiv(), home = -this.view.triggerPosition / COLUMNS * width;
        let from = home + this.shift;
        // a window moved along the record stays on it: the record of a faster timebase is shorter and may end before it
        if (this.shift && this.total > 1) {
            const [start, end] = this.recordSpan();
            from = this.shift > 0 ? Math.min(from, Math.max(home, end - width)) : Math.max(from, Math.min(home, start));
        }
        return [from, from + width];
    }

    resize(): void {
        const w = this.box.clientWidth, hgt = this.box.clientHeight;
        if (w < 50 || hgt < 50) return;
        this.plot.setSize({ width: w, height: hgt });
        this.draw();
        queueMicrotask(() => this.placeMarks()); // the plot takes its new size a moment later
    }

    /** The analog input whose trace is nearest to the point, up or down; of two as near, the one the knobs are of. */
    private nearest(p: { x: number; y: number; w: number; h: number }): number | undefined {
        if (this.count < 2) return this.analog;
        const [a, b] = this.xRange(), i = Math.round((a + p.x / p.w * (b - a) - this.x[0]) / (this.x[1] - this.x[0]));
        const span = Math.max(1, Math.round(this.count / p.w * 3)), d = HY - p.y / p.h * DY;
        let best: number | undefined, near = Infinity;
        for (const c of bitsOf(this.view.inputs)) {
            let low = Infinity, high = -Infinity;
            for (let k = Math.max(0, i - span); this.used[c] && k < Math.min(this.count, i + span); k++) {
                const v = this.lines[c][k];
                if (v < low) low = v;
                if (v > high) high = v;
            }
            const far = Math.max(0, d - high, low - d); // of a band of noise or a fast signal: anywhere inside it
            if (far < near || far === near && c === this.view.focus) { near = far; best = c; }
        }
        return best ?? this.analog;
    }

    /** Shift or Ctrl with the mouse over the traces takes aim: the nearest trace stands out, the others step back. */
    private takeAim(mode: "scale" | "move" | undefined): void {
        const p = this.hover, held = this.aim;
        // the aim stays with its trace while the mouse rests: turning it moves the traces under a still pointer
        const same = !!held && !!p && Math.hypot(p.x - held.x, p.y - held.y) < 6;
        const input = mode && p ? same ? held!.input : this.nearest(p) : undefined;
        this.aim = input === undefined ? undefined : { input, move: mode === "move", x: same ? held!.x : p!.x, y: same ? held!.y : p!.y };
        if (held?.input !== input) {
            this.lines.forEach((_, c) => {
                const line = this.plot.series[2 + c]!;
                line.alpha = input === undefined || c === input ? 1 : 0.3;
                line.width = c === input ? 2.5 : 1.5;
            });
            this.layer.classList.toggle("aiming", input !== undefined);
            this.plot.redraw(true);
        }
        this.placeAim();
    }

    /** By the pointer: which input the wheel is about, and what it stands at. */
    private placeAim(): void {
        const aim = this.aim, p = this.hover;
        this.aimTag.hidden = !aim || !p;
        if (!aim || !p) return;
        const c = this.view.channels[aim.input];
        const text = `${seriesName(aim.input)}   ${aim.move ? `↕ ${si(c.offset / UNITS_PER_DIV * c.perDiv, "V")}` : `${si(c.perDiv, "V")} V/div`}`;
        if (this.aimTag.textContent !== text) this.aimTag.textContent = text;
        this.aimTag.style.setProperty("--pen", `var(${seriesPen(aim.input)})`);
        this.aimTag.style.left = `${Math.max(2, Math.min(p.w - this.aimTag.offsetWidth - 2, p.x + 14))}px`;
        this.aimTag.style.top = `${Math.max(2, p.y - 34)}px`;
    }

    /** What a turn of the wheel or two fingers on the time scale hold in place: the point at `at`, a share of the width,
     *  showed `time`, seconds from the trigger. Kept a moment: the new scale and position come back from the page. */
    private anchor: { at: number; time: number; till: number } | undefined;

    private zoom(step: number, at: number): void {
        const now = performance.now(), held = this.anchor;
        // turns at one spot keep one anchor: rounding does not creep
        if (!held || now > held.till || Math.abs(held.at - at) > 0.01) {
            const [a, b] = this.xRange();
            this.anchor = { at, time: a + at * (b - a), till: 0 };
        }
        this.anchor!.till = now + 1000;
        this.act.timeDiv(step);
    }

    /** Puts the held time back under its point: the trigger position goes there; what the instrument can not give - a
     *  trigger off the screen - the window of this page makes up. */
    private settle(): void {
        const held = this.anchor;
        if (!held || performance.now() > held.till) return;
        this.shift = 0;
        const [a, b] = this.xRange(), width = b - a;
        this.shift = held.time - held.at * width - a;
        const share = held.at - held.time / width;
        queueMicrotask(() => this.act.position(Math.round(share * COLUMNS)));
    }

    setView(view: View): void {
        // the page tells the view with every state that arrives: what changes nothing here is no reason to draw again
        if (same(view, this.view)) return;
        // a window moved along a record that stays may be where coming captures have no samples: running starts at home
        if (view.timeDiv !== this.view.timeDiv || view.triggerPosition !== this.view.triggerPosition || view.running && !this.view.running) this.shift = 0;
        this.view = view;
        this.settle();
        this.draw();
    }

    /** Drawn over the graticule and under the traces, into the plot given in canvas pixels: the afterglow ( persist.ts ). */
    underlay: ((g: CanvasRenderingContext2D, left: number, top: number, width: number, height: number) => void) | undefined;

    /** Seconds from the trigger at the left and at the right edge of the screen. */
    timeRange(): [number, number] { return this.xRange(); }

    /** Draws again what is on the screen. */
    repaint(): void { if (!this.host.hidden) this.plot.redraw(false); }

    /** Draws everything anew in other colours: also what is made once and kept. */
    recolor(): void {
        this.maskDrawn = "";
        this.draw();
        this.drawMask();
        this.zooms.restyle();
    }

    /** The capture the traces come from. */
    frame: Frame | undefined;
    private held: { frame: Frame; shown?: () => void } | undefined;
    private holdTimer: number | undefined;

    /** Whether the arrays of `f` are still read here: it is on the screen, or waits to get there. */
    holds(f: Frame): boolean { return this.frame === f || this.held?.frame === f; }

    /** Takes a capture. While captures come, one that ends before the overview does would blank the right edge for a
        moment, so it waits for one that reaches there; a signal that gives none is shown all the same, half a second
        later. One whose overview lies behind the screen waits for nothing but the screen itself. `shown` runs when this
        capture gets onto the screen. */
    setFrame(frame: Frame, shown?: () => void): void {
        this.held = { frame, shown };
        const width = DX * this.perDiv(), home = -this.view.triggerPosition / COLUMNS * width;
        const n = samplesOf(frame), dt = 1 / frame.rate;
        const behind = this.behind(-frame.triggerIndex * dt, (n - 1 - frame.triggerIndex) * dt, home, width);
        const reaches = (n - frame.triggerIndex + 2) * dt >= home + (behind ? width : Math.max(width, (n - 1) * dt * OVERVIEW_PART));
        // a capture that grows from the start of a slow one is shown at once
        if (!this.view.running || this.total < 2 || reaches || !frame.triggered && n > this.total) this.showHeld();
        else this.holdTimer ??= window.setTimeout(() => this.showHeld(), 500);
    }

    private showHeld(): void {
        clearTimeout(this.holdTimer);
        this.holdTimer = undefined;
        const held = this.held;
        if (!held) return;
        this.held = undefined;
        const { frame, shown } = held;
        this.frame = frame;
        this.total = samplesOf(frame);
        this.taken = undefined; // the same frame object may come again with other samples
        this.zooms.capture();
        this.draw();
        shown?.();
    }

    /** The traces in divisions, as the panel stands now: a knob moves a capture that is held, too. */
    private project(): void {
        const n = this.count, v = this.view, lanes = lanesOf(v.inputs, v.lines);
        for (let s = 0; s < SERIES; s++) {
            const taken = s >= LINE0 ? v.lines >>> (s - LINE0) & 1 : v.inputs >>> s & 1;
            const used = !!taken && this.has(s) && n > 0;
            if (used) {
                const out = this.own[s] ??= new Float64Array(SIZE);
                this.lines[s] = out;
                if (s >= LINE0) {
                    const bit = s - LINE0, lane = laneAt(lanes, lanes.lines.indexOf(bit)), swing = LANE_SWING * lanes.height, bits = this.logicSource!;
                    for (let i = 0; i < n; i++) out[i] = lane + (bits[i] >> bit & 1 ? swing : -swing);
                } else {
                    const ch = v.channels[s], k = 1 / ch.perDiv, z = ch.offset / UNITS_PER_DIV, volts = this.source[s]!;
                    for (let i = 0; i < n; i++) out[i] = volts[i] * k + z;
                }
            }
            if (used !== this.used[s]) {
                this.used[s] = used;
                this.plot.setSeries(s + 2, { show: used });
            }
        }
    }

    private projectMath(): void {
        const m = this.frame && this.count > 0 ? this.math?.(this.frame) : undefined;
        this.mathLine = m;
        const used = !!m && m.values.length > 0;
        if (used) {
            const out = this.mathValues, k = 1 / m.perDiv, held = this.perPoint(m.rate_hz);
            if (held > 1) this.reduce(out, m.values, m.start_s, m.rate_hz, held, k, m.zero);
            else for (let i = 0; i < this.count; i++) {
                const at = Math.floor((this.x[i] - m.start_s) * m.rate_hz + 1e-6);
                out[i] = at >= 0 && at < m.values.length ? m.values[at] * k + m.zero : NaN;
            }
        }
        if (used !== this.mathUsed) {
            this.mathUsed = used;
            this.plot.setSeries(SERIES + 2, { show: used });
        }
    }

    /** How many values of a series of `rate` a second fall on two points of a long record drawn in buckets; 0: a point
        stands for one sample. */
    private perPoint(rate: number): number { return this.bucket > 1 ? rate * this.bucket / this.frame!.rate : 0; }

    /** A series with its own rate on the points of a long record: of every two points the lowest and the highest of the
        `held` values that fall on them, as the inputs have it. */
    private reduce(out: Float64Array, values: ArrayLike<number>, start: number, rate: number, held: number, k: number, zero: number): void {
        for (let i = 0; i < this.count; i += 2) {
            const at = Math.floor((this.x[i] - start) * rate + 1e-6), end = Math.min(values.length, at + Math.ceil(held));
            let low = Infinity, high = -Infinity;
            for (let j = Math.max(0, at); j < end; j++) { const v = values[j]; if (v < low) low = v; if (v > high) high = v; }
            out[i] = low > high ? NaN : low * k + zero;
            out[i + 1] = low > high ? NaN : high * k + zero;
        }
    }

    /** What is drawn of the capture changed on this side: draws it anew. */
    redraw(): void {
        this.zooms.capture();
        this.draw();
    }

    private readonly now = new Float64Array(SIZE); // what current() gives

    /** The trace of the line that is read, for the spectrum and the reference: the next call writes over its values.
        Every sample of it: of a record longer than SIZE the SIZE samples around the middle of what is seen - a point of
        two for a bucket would be no signal to a spectrum. With `middles` a capture of (lowest, highest) pairs is read as
        the middle of each pair, at half the rate: taken one after another the two are a swing at half the rate that the
        signal does not have. The reference keeps the pairs, it is drawn as the screen draws. */
    current(middles = false): Trace | undefined {
        const line = this.view.focus, f = this.frame;
        if (!f || this.total < 2 || !this.has(line)) return undefined;
        const per = middles && f.peak && line < LINE0 ? 2 : 1;
        const count = Math.min(Math.floor(this.total / per), SIZE), [a, b] = this.xRange();
        const middle = Math.round((a + b) / 2 * f.rate) + f.triggerIndex;
        const first = Math.max(0, Math.min(this.total - count * per, middle - count * per / 2));
        const from = first - first % per; // a pair is not split
        const values = this.now.subarray(0, count);
        if (line >= LINE0) for (let i = 0; i < count; i++) values[i] = f.logic![from + i] >> (line - LINE0) & 1;
        else {
            const shown = f.traces[line]!.shown;
            if (per === 1) values.set(shown.subarray(from, from + count));
            else for (let i = 0; i < count; i++) values[i] = (shown[from + 2 * i] + shown[from + 2 * i + 1]) / 2;
        }
        return { start: (from - f.triggerIndex) / f.rate, step: per / f.rate, values, count };
    }

    keepReference(keep: boolean): boolean {
        const trace = keep ? this.current() : undefined;
        this.reference = trace && { ...trace, values: trace.values.slice() };
        this.draw();
        return this.reference !== undefined;
    }

    /** The cursor lines: two times in seconds from the trigger, two heights in divisions; undefined: none. */
    get cursorPlaces(): ArrayLike<number> | undefined { return this.cursors; }
    set cursorPlaces(places: ArrayLike<number> | undefined) {
        this.cursors = places && Array.from(places);
        this.draw();
    }

    toggleCursors(): boolean {
        if (this.cursors) this.cursors = undefined;
        else {
            const [a, b] = this.xRange();
            this.cursors = [a + (b - a) * 0.35, a + (b - a) * 0.65, -1.6, 1.6];
        }
        this.draw();
        return this.cursors !== undefined;
    }

    /** The picture of the screen on an opaque background. */
    png(): Promise<Blob> {
        this.plot.batch(() => this.plot.redraw(false)); // painted now: a chart out of view puts its repaint off
        const source = this.plot.root.querySelector("canvas")!;
        const out = h("canvas", { width: source.width, height: source.height });
        const g = out.getContext("2d")!;
        g.fillStyle = css("--screen");
        g.fillRect(0, 0, out.width, out.height);
        g.drawImage(source, 0, 0);
        return new Promise(resolve => out.toBlob(b => resolve(b!)));
    }

    private draw(): void {
        this.takeWindow();
        this.project();
        const n = Math.max(this.count, 1);
        const r = this.reference;
        const analog = this.analog;
        if (r && analog !== undefined) {
            const held = this.perPoint(1 / r.step), ch = this.view.channels[analog];
            if (held > 1) this.reduce(this.ref, r.values.subarray(0, r.count), r.start, 1 / r.step, held, 1 / ch.perDiv, ch.offset / UNITS_PER_DIV);
            else for (let i = 0; i < n; i++) {
                const at = Math.round((this.x[i] - r.start) / r.step);
                this.ref[i] = at >= 0 && at < r.count ? this.divs(r.values[at], analog) : NaN;
            }
        } else this.ref.fill(NaN, 0, n);
        this.projectMath();
        this.plot.setData([this.x, this.ref, ...this.lines, this.mathValues].map(column => column.subarray(0, this.count)));
        this.plot.redraw(true);
        this.measure();
        this.placeMarks();
        this.cross.refresh();
        this.drawOverview();
        this.zooms.renderAll();
    }

    private placeMarks(): void {
        const hgt = this.plot.over.clientHeight, w = this.plot.over.clientWidth;
        const [x0, x1] = this.xRange();
        const top = (d: number) => Math.min(hgt, Math.max(0, (HY - d) / DY * hgt));
        const left = (s: number) => (s - x0) / (x1 - x0) * w;
        const v = this.view;
        this.zeroMarks.forEach((mark, c) => {
            mark.hidden = !(v.inputs >>> c & 1);
            if (mark.hidden) return;
            const at = top(this.divs(0, c));
            mark.style.top = `${at}px`;
            mark.classList.toggle("off", at <= 0 || at >= hgt);
        });
        const m = this.mathLine;
        this.mathTag.hidden = !m;
        this.mathMark.hidden = !this.mathUsed;
        if (m && this.mathTag.textContent !== `M  ${m.label}`) this.mathTag.textContent = `M  ${m.label}`;
        if (m && this.mathUsed) {
            const at = top(m.zero);
            this.mathMark.style.top = `${at}px`;
            this.mathMark.classList.toggle("off", at <= 0 || at >= hgt);
        }
        this.levelMark.hidden = this.levelLine.hidden = v.digital || !!v.external;
        if (!v.digital && !v.external) this.levelMark.style.top = this.levelLine.style.top = `${top(this.divs(v.level, v.source))}px`;
        this.levelMark.textContent = v.noSlope ? "T" : v.edge ? "T↓" : "T↑";
        this.thresholdMarks.forEach((mark, i) => {
            const at = v.thresholds === undefined || v.digital || v.external ? undefined : top(this.divs(v.thresholds[i], v.source));
            mark.hidden = this.thresholdLines[i].hidden = at === undefined;
            if (at === undefined) return;
            mark.style.top = this.thresholdLines[i].style.top = `${at}px`;
            mark.classList.toggle("off", at <= 0 || at >= hgt);
        });
        this.posMark.style.left = `${Math.min(w, Math.max(0, left(0)))}px`;
        this.posMark.textContent = v.digital ? `D${v.logicBit}${v.edge ? "↓" : "↑"}` : "T";
        if (this.looked) this.placeProbe(); // the trace is alive under the eye
        if (this.noted.length || this.marked.length || this.placed.length) this.placeNotes();
        this.zooms.placeMarks();
        this.placePeaks();
        this.placeAim();
        this.drawMask();
        this.onPlaced?.();
        const c = this.cursors;
        const analog = this.analog;
        this.cursorLines.forEach((line, i) => line.hidden = !c || analog === undefined && i > 1);
        this.readout.hidden = !c;
        if (!c) return;
        this.cursorLines[0].style.left = `${left(c[0])}px`;
        this.cursorLines[1].style.left = `${left(c[1])}px`;
        this.cursorLines[2].style.top = `${top(c[2])}px`;
        this.cursorLines[3].style.top = `${top(c[3])}px`;
        const dt = Math.abs(c[1] - c[0]);
        const dv = analog === undefined ? "" : `   ${t("ΔV")} ${si(Math.abs(c[3] - c[2]) * v.channels[analog].perDiv, "V")}`;
        this.readout.textContent = `${t("Δt")} ${si(dt, "s")}   1/Δt ${dt ? si(1 / dt, "Hz") : "—"}${dv}`;
    }

    /** The points that are on the screen: the first and the last. */
    private shown(): [number, number] {
        const [x0, x1] = this.xRange(), dt = this.count > 1 ? this.x[1] - this.x[0] : 1;
        const from = Math.max(0, Math.ceil((x0 - this.x[0]) / dt - 1e-6));
        return [this.bucket > 1 ? from & ~1 : from, Math.min(this.count - 1, Math.floor((x1 - this.x[0]) / dt + 1e-6))];
    }

    /** The highest and the lowest of what is seen of every input. */
    private measure(): void {
        const [from, to] = this.shown(), f = this.frame;
        this.seen = !f || this.count < 2 ? [] : bitsOf(this.view.inputs).flatMap(c => {
            const volts = this.source[c], trace = f.traces[c], range = volts && this.used[c] ? extremes(volts, from, to) : undefined;
            return range && trace ? [{ input: c, pen: `var(${seriesPen(c)})`, low: range[0], high: range[1], step: trace.step, perDiv: this.view.channels[c].perDiv }] : [];
        });
    }

    /** The marks of the highest and the lowest values, left of the trigger level's mark and clear of what else stands in
        their column: the trigger's place, the tags of zoom windows, the cursors. */
    private placePeaks(): void {
        const hgt = this.plot.over.clientHeight, w = this.plot.over.clientWidth, [x0, x1] = this.xRange();
        const inset = this.view.thresholds !== undefined ? 32 : 0, column = w - inset - 112;
        this.peaks.el.style.setProperty("--inset", `${inset}px`);
        const blocked: [number, number][] = [];
        if (!this.posMark.hidden && parseFloat(this.posMark.style.left) > column) blocked.push([0, 22]);
        blocked.push(...this.zooms.tagsBeyond(column));
        for (const y of this.cursors?.slice(2) ?? []) {
            const at = (HY - y) / DY * hgt;
            blocked.push([at - 3, at + 3]);
        }
        this.peaks.show(this.seen.map(s => ({ ...s, y: (volts: number) => (HY - this.divs(volts, s.input)) / DY * hgt })),
            hgt, blocked, !!this.view.running, `${x1 - x0} ${x0} ${this.seen.map(s => `${s.input}:${s.perDiv}`)}`);
    }

    /** What the crosshair says at `x`, `y`: the time, the voltage on the scale of the chosen input, and the traces. */
    private crossAt(x: number, y: number, w: number, hgt: number): CrossTold | undefined {
        if (this.count < 2) return undefined;
        const [x0, x1] = this.xRange(), at = x0 + x / w * (x1 - x0), dt = this.x[1] - this.x[0];
        const lane = lineAt(lanesOf(this.view.inputs, this.view.lines), HY - y / hgt * DY), analog = this.analog;
        const top = (d: number) => (HY - d) / DY * hgt;
        const rows: CrossTold["rows"] = [];
        for (const c of bitsOf(this.view.inputs)) {
            // past the last point, the rooms of a long record hold what an earlier one left
            const volts = this.source[c], there = volts && this.used[c] && at <= this.x[this.count - 1] + dt / 2;
            const found = there ? sampleAt(volts, this.x[0], dt, at, this.bucket > 1) : undefined;
            if (found) rows.push({ pen: `var(${seriesPen(c)})`, name: seriesName(c), value: traceWritten(found, this.view.channels[c].perDiv, this.bucket > 1), y: top(this.divs((found[0] + found[1]) / 2, c)) });
        }
        if (lane !== undefined && this.has(LINE0 + lane)) {
            const s = LINE0 + lane, i = Math.round((at - this.x[0]) / dt);
            if (i >= 0 && i < this.count) rows.push({ pen: `var(${seriesPen(s)})`, name: seriesName(s), value: { number: `${this.valueAt(i, s)}`, unit: "" }, y: top(this.lines[s][i]) });
        }
        return {
            time: timeWritten(at, this.perDiv()),
            volts: lane === undefined && analog !== undefined
                ? { ...voltsWritten(this.volts(HY - y / hgt * DY, analog), this.view.channels[analog].perDiv), pen: `var(${seriesPen(analog)})` } : undefined,
            rows,
        };
    }

    private gestures(): void {
        const layer = this.layer;
        const pointers = new Map<number, { x: number; y: number }>();
        let drag: ((x: number, y: number, dx: number, dy: number) => void) | undefined;
        let origin = { x: 0, y: 0 };
        let pinch: { dx: number; dy: number; x: boolean; y: boolean } | undefined;
        let pressed: { at: number; x: number; y: number; target: EventTarget | null; still: boolean } | undefined;
        let tapped: { at: number; x: number; y: number; target: EventTarget | null } | undefined;
        // the second press of a double tap on the traces: dragged sideways it selects what a zoom window is to show
        let pick: { id: number; from: number; dragged: boolean } | undefined;
        const PICK = 10; // pixels: less is a tap
        const at = (e: PointerEvent | WheelEvent) => {
            const r = layer.getBoundingClientRect();
            return { x: e.clientX - r.left, y: e.clientY - r.top, w: r.width, h: r.height };
        };
        const divs = (y: number, hgt: number) => HY - y / hgt * DY;
        const second = (x: number, w: number) => { const [a, b] = this.xRange(); return a + x / w * (b - a); };
        /** What a selection that began at `from` covers with the pointer at `x`, either way round. */
        const picked = (from: number, x: number, w: number): [number, number] => {
            const to = second(Math.min(w, Math.max(0, x)), w);
            return [Math.min(from, to), Math.max(from, to)];
        };
        /** The input whose trace runs under the pointer, within a finger of it. */
        const under = (p: { x: number; y: number; w: number; h: number }): number | undefined => {
            if (this.count < 2) return undefined;
            const s = second(p.x, p.w), i = Math.round((s - this.x[0]) / (this.x[1] - this.x[0])), span = Math.max(1, Math.round(this.count / p.w * 3));
            let best: number | undefined, near = 16 / p.h * DY;
            for (const c of bitsOf(this.view.inputs))
                for (let k = Math.max(0, i - span); this.used[c] && k < Math.min(this.count, i + span); k++) {
                    const d = Math.abs(this.lines[c][k] - divs(p.y, p.h));
                    if (d < near) { near = d; best = c; }
                }
            return best;
        };

        layer.addEventListener("pointerdown", e => {
            e.stopPropagation();
            e.preventDefault();
            if (pick?.dragged) return; // other fingers are no part of a selection
            pick = undefined;
            layer.setPointerCapture(e.pointerId);
            const p = at(e);
            pointers.set(e.pointerId, p);
            if (pointers.size === 2) {
                const [a, b] = [...pointers.values()];
                const dx = Math.abs(a.x - b.x), dy = Math.abs(a.y - b.y), slope = Math.atan2(dy, dx) * 180 / Math.PI;
                pinch = { dx, dy, x: slope < 55, y: slope > 35 }; // fingers side by side: time; one above the other: volts
                drag = undefined;
                pressed = undefined;
                return;
            }
            origin = p;
            pressed = { at: e.timeStamp, x: p.x, y: p.y, target: e.target, still: true };
            if (e.target === layer && tapped?.target === layer && e.timeStamp - tapped.at < 450 && Math.hypot(p.x - tapped.x, p.y - tapped.y) < 40)
                pick = { id: e.pointerId, from: second(p.x, p.w), dragged: false };
            const target = e.target as HTMLElement;
            const cursor = this.cursorLines.indexOf(target as HTMLDivElement), zero = this.zeroMarks.indexOf(target as HTMLDivElement);
            if (cursor >= 0) drag = (x, y) => { this.cursors![cursor] = cursor < 2 ? second(x, at(e).w) : divs(y, at(e).h); this.placeMarks(); this.cursorsMoved?.(); };
            else if (target === this.mathMark) drag = (_x, y) => this.act.mathMove(divs(y, at(e).h));
            else if (zero >= 0) { this.act.choose(zero); drag = (_x, y) => this.act.offset(zero, Math.round(divs(y, at(e).h) * UNITS_PER_DIV)); }
            else if (target === this.levelMark) drag = (_x, y) => { this.levelLine.classList.add("on"); this.act.level(this.volts(divs(y, at(e).h), this.view.source)); };
            else if (this.thresholdMarks.includes(target as HTMLDivElement)) {
                const which = this.thresholdMarks.indexOf(target as HTMLDivElement);
                drag = (_x, y) => { this.thresholdLines[which].classList.add("on"); this.act.threshold(which, this.volts(divs(y, at(e).h), this.view.source)); };
            } else if (target === this.posMark) drag = x => this.act.position(Math.round(x / at(e).w * COLUMNS));
            else {
                // the plot itself: up and down moves the trace under the finger, sideways the trigger position
                const c = under(p);
                if (c !== undefined && c !== this.view.focus) this.act.choose(c);
                const chosen = c ?? this.analog;
                const offset = chosen === undefined ? 0 : this.view.channels[chosen].offset, position = this.view.triggerPosition, hgt = p.h, w = p.w;
                let axis: "x" | "y" | undefined;
                drag = (_x, _y, dx, dy) => {
                    if (!axis && Math.hypot(dx, dy) > 6) axis = Math.abs(dx) > Math.abs(dy) ? "x" : "y";
                    if (axis === "y" && chosen !== undefined) this.act.offset(chosen, offset + Math.round(-dy / hgt * DY * UNITS_PER_DIV));
                    else if (axis === "x") this.act.position(position + Math.round(dx / w * COLUMNS));
                };
            }
        });
        layer.addEventListener("pointermove", e => {
            e.stopPropagation();
            if (!pointers.has(e.pointerId)) return;
            const p = at(e);
            pointers.set(e.pointerId, p);
            if (pick && e.pointerId === pick.id) {
                const dx = p.x - origin.x, dy = p.y - origin.y;
                if (!pick.dragged && Math.hypot(dx, dy) > PICK) {
                    // sideways it is a selection, and nothing else follows the pointer; up or down, the drag it always was
                    if (Math.abs(dx) > Math.abs(dy)) { pick.dragged = true; drag = undefined; pressed = undefined; tapped = undefined; }
                    else pick = undefined;
                }
                if (pick?.dragged) { this.zooms.select(picked(pick.from, p.x, p.w)); return; }
            }
            if (pinch && pointers.size === 2) {
                const [a, b] = [...pointers.values()];
                const dx = Math.abs(a.x - b.x), dy = Math.abs(a.y - b.y);
                const past = (now: number, was: number) => Math.max(now, 30) / Math.max(was, 30);
                const wide = past(dx, pinch.dx), tall = past(dy, pinch.dy);
                if (pinch.x && (wide > 1.4 || wide < 1 / 1.4)) { this.zoom(wide > 1 ? -1 : 1, (a.x + b.x) / 2 / p.w); pinch.dx = dx; }
                if (pinch.y && (tall > 1.4 || tall < 1 / 1.4)) { this.act.voltsDiv(tall > 1 ? -1 : 1); pinch.dy = dy; }
                return;
            }
            const slack = pressed?.target === layer ? 10 : e.pointerType === "mouse" ? 1 : 5; // a marker follows at once
            if (pressed && Math.hypot(p.x - pressed.x, p.y - pressed.y) > slack) pressed.still = false;
            if (pressed?.still) return; // a tap is not a drag
            drag?.(p.x, p.y, p.x - origin.x, p.y - origin.y);
        });
        const up = (e: PointerEvent) => {
            if (pick && e.pointerId === pick.id) {
                if (pick.dragged) {
                    const p = at(e);
                    this.zooms.select();
                    if (e.type === "pointerup" && Math.abs(p.x - origin.x) > PICK) this.zooms.add(picked(pick.from, p.x, p.w), e.clientY);
                }
                pick = undefined;
            }
            if (e.type === "pointerup" && pressed?.still && pointers.size === 1 && e.timeStamp - pressed.at < 400) {
                const { x, y, target } = pressed;
                const bit = lineAt(lanesOf(this.view.inputs, this.view.lines), divs(y, at(e).h));
                if (target === layer && bit !== undefined) this.act.choose(LINE0 + bit);
                if (tapped && target === tapped.target && e.timeStamp - tapped.at < 450 && Math.hypot(x - tapped.x, y - tapped.y) < 40) {
                    tapped = undefined;
                    const zero = this.zeroMarks.indexOf(target as HTMLDivElement);
                    if (zero >= 0) this.act.offset(zero, 0);
                    else if (target === this.mathMark) this.act.mathMove(undefined);
                    else if (target === this.levelMark) this.act.half();
                    else if (target === this.posMark) this.act.centre();
                    else if (target === layer) {
                        const w = at(e).w;
                        this.zooms.toggle(second(x, w), second(x + 8, w) - second(x, w), e.clientY);
                    }
                } else tapped = { at: e.timeStamp, x, y, target };
            }
            pressed = undefined;
            pointers.delete(e.pointerId);
            if (pointers.size < 2) pinch = undefined;
            drag = undefined;
            this.levelLine.classList.remove("on");
            for (const line of this.thresholdLines) line.classList.remove("on");
        };
        layer.addEventListener("pointerup", up);
        layer.addEventListener("pointercancel", up);
        layer.addEventListener("dblclick", e => e.stopPropagation());

        // Shift or Ctrl over the traces: the aim is shown at once, before the wheel is touched
        const modeOf = (e: { shiftKey: boolean; ctrlKey: boolean }) => e.shiftKey ? "scale" : e.ctrlKey ? "move" : undefined;
        layer.addEventListener("pointermove", e => {
            if (e.pointerType !== "mouse") return;
            this.hover = at(e);
            this.takeAim(e.buttons ? undefined : modeOf(e));
        });
        layer.addEventListener("pointerleave", () => { this.hover = undefined; this.takeAim(undefined); });
        const keyed = (e: KeyboardEvent) => { if (this.hover && (e.key === "Shift" || e.key === "Control")) this.takeAim(modeOf(e)); };
        addEventListener("keydown", keyed);
        addEventListener("keyup", keyed);
        addEventListener("blur", () => this.takeAim(undefined));

        // the wheel: time per division. Volts per division: of the trace aimed at with Shift, of the input whose zero mark
        // it is over, of the input the knobs are of over the left axis. With Ctrl the aimed trace goes up and down
        let turned = 0;
        this.box.addEventListener("pointerdown", () => { this.anchor = undefined; }, true); // a hand takes over
        this.box.addEventListener("wheel", e => {
            e.preventDefault();
            e.stopPropagation();
            const delta = (e.deltaY || e.deltaX) * (e.deltaMode === 1 ? 33 : 1); // Shift turns the wheel sideways
            turned += delta;
            if (Math.abs(turned) < 50) return;
            const step = Math.sign(turned);
            turned = 0;
            // a pinch on a touchpad says Ctrl too, in small deltas and with no key that went down: it zooms the time
            const move = e.ctrlKey && (!!this.aim?.move || Math.abs(delta) >= 50);
            const mark = this.zeroMarks.indexOf(e.target as HTMLDivElement);
            if (mark >= 0) {
                if (move) this.act.moveTrace(mark, -step * WHEEL_MOVE);
                else this.act.scaleTrace(mark, step, this.view.channels[mark].offset / UNITS_PER_DIV); // its zero stays
            } else if (e.shiftKey || move) {
                this.hover = at(e);
                this.takeAim(move ? "move" : "scale");
                const aim = this.aim;
                if (!aim) this.act.voltsDiv(step);
                else if (move) this.act.moveTrace(aim.input, -step * WHEEL_MOVE);
                else this.act.scaleTrace(aim.input, step, HY - aim.y / this.hover.h * DY); // what is under the pointer stays
            } else if (at(e).x < 40) this.act.voltsDiv(step);
            else this.zoom(step, at(e).x / at(e).w);
        }, { capture: true, passive: false });
    }

    /** What the strip spans: the record as captures cover it, and with zoom windows their parts and the screen too. */
    private overviewRange(): [number, number] {
        if (this.stripHeld) return this.stripHeld;
        let [from, to] = this.recordRange();
        const spans = this.zooms.spans();
        if (spans.length) {
            const [a, b] = this.xRange();
            from = Math.min(from, a, ...spans.map(s => s.from));
            to = Math.max(to, b, ...spans.map(s => s.to));
        }
        return [from, to];
    }

    /** Shows the strip while it says more than the screen does. */
    private showOverview(): void {
        const now = performance.now(), data = this.total > 1 && !!this.frame;
        let needed = false;
        if (data) {
            const [first, last] = this.recordSpan(), [a, b] = this.xRange();
            this.beyond = Math.max(a - first, last - b) / (b - a) > (this.beyond ? STRIP_TILL : STRIP_FROM);
            needed = this.beyond || this.shift !== 0 || this.stripHeld !== undefined || this.zooms.outside();
        }
        if (needed) this.neededAt = now;
        const kept = data && now - this.neededAt < STRIP_KEPT;
        this.overview.hidden = !needed && !kept;
        clearTimeout(this.stripTimer);
        if (!needed && kept) this.stripTimer = window.setTimeout(() => this.drawOverview(), STRIP_KEPT - (now - this.neededAt) + 20);
    }

    /** What the overview spans of the record, seconds from the trigger. The trigger lands at another sample of every record, so while
        captures come the strip is held to the trigger: from the earliest place it can have, three quarters of a record,
        which nearly every capture holds. A record that stays is shown whole. */
    private recordRange(): [number, number] {
        const [first, last] = this.recordSpan();
        if (!this.view.running) return [first, last];
        const screen = DX * this.perDiv(), from = -this.view.triggerPosition / COLUMNS * screen;
        const span = Math.max(screen, (last - first) * OVERVIEW_PART);
        return this.behind(first, last, from, screen) ? [from + screen - span, from + screen] : [from, from + span];
    }

    /** The overview goes from the screen to the side where a capture has more: ahead of it, or - the newest of a
        converter that runs round, its trigger near the end - behind it. */
    private behind(first: number, last: number, from: number, screen: number): boolean {
        return last - (from + screen) < from - first;
    }

    private drawOverview(): void {
        this.showOverview();
        const c = this.overview, w = c.clientWidth, hgt = c.clientHeight;
        if (!w) return;
        const ratio = devicePixelRatio;
        if (c.width !== Math.round(w * ratio) || c.height !== Math.round(hgt * ratio)) {
            c.width = Math.round(w * ratio);
            c.height = Math.round(hgt * ratio);
        }
        const g = c.getContext("2d")!;
        g.setTransform(ratio, 0, 0, ratio, 0, 0);
        g.clearRect(0, 0, w, hgt);
        const line = this.view.focus;
        if (this.total < 2) return;
        const [from, to] = this.overviewRange(), span = to - from, [a, b] = this.xRange();
        g.fillStyle = css("--window");
        g.fillRect((a - from) / span * w, 0, (b - a) / span * w, hgt);
        if (this.used[line]) this.overviewTrace(g, line, from, span, w, hgt);
        this.zooms.overview(g, from, span, w, hgt);
    }

    private overviewTrace(g: CanvasRenderingContext2D, line: number, from: number, span: number, w: number, hgt: number): void {
        const lanes = lanesOf(this.view.inputs, this.view.lines), lane = lanes.lines.indexOf(line - LINE0);
        // the points of the screen hold the whole of a record up to SIZE; a longer one has its own, over all of it
        const long = this.total > SIZE;
        const values = long ? this.overall(line, lanes) : this.lines[line], n = long ? values.length : this.count;
        const [first] = this.recordSpan();
        const step = long ? Math.ceil(this.total / (WHOLE / 2)) / 2 / this.frame!.rate : this.x[1] - this.x[0];
        const sample = (col: number) => Math.round((from + col / w * span - first) / step);
        // the lane of a logic line, or all divisions of the screen
        const [y0, y1] = lane >= 0 ? [laneAt(lanes, lane) - lanes.height / 2, laneAt(lanes, lane) + lanes.height / 2] : [-HY, HY];
        g.strokeStyle = lineColor(line);
        g.beginPath();
        for (let col = 0, before = Infinity; col < w; col++) {
            const begin = sample(col), end = Math.max(begin + 1, sample(col + 1));
            // the first column of a sample takes the one before it too: the step between them is drawn
            const start = before < begin ? begin - 1 : begin;
            before = begin;
            let lo = Infinity, hi = -Infinity;
            for (let i = Math.max(0, start); i < end && i < n; i++) { const v = values[i]; if (v < lo) lo = v; if (v > hi) hi = v; }
            if (lo > hi) continue; // this capture does not reach here
            const top = (y1 - hi) / (y1 - y0) * hgt, bottom = (y1 - lo) / (y1 - y0) * hgt;
            g.moveTo(col + 0.5, top);
            g.lineTo(col + 0.5, Math.max(bottom, top + 1));
        }
        g.stroke();
    }

    /** Series `s` over the whole of a long record, divisions from the middle. The extremes are found once for a capture;
        a knob only places them anew. */
    private overall(s: number, lanes: Lanes): Float32Array {
        const f = this.frame!, total = this.total, m = Math.ceil(total / (WHOLE / 2)), count = 2 * Math.ceil(total / m);
        let held = this.whole[s];
        if (!held || held.frame !== f) {
            const values = new Float32Array(count);
            if (s >= LINE0) {
                const bits = envelopeOfLines(f.logic!, 0, total, m, new Uint16Array(count));
                for (let i = 0; i < count; i++) values[i] = bits[i] >> (s - LINE0) & 1;
            } else envelope(f.traces[s]!.shown, 0, total, m, values);
            held = this.whole[s] = { frame: f, values };
        }
        if (this.wholeDrawn?.length !== count) this.wholeDrawn = new Float32Array(count);
        const out = this.wholeDrawn, values = held.values;
        if (s >= LINE0) {
            const lane = laneAt(lanes, lanes.lines.indexOf(s - LINE0)), swing = LANE_SWING * lanes.height;
            for (let i = 0; i < count; i++) out[i] = lane + (values[i] ? swing : -swing);
        } else {
            const ch = this.view.channels[s], k = 1 / ch.perDiv, z = ch.offset / UNITS_PER_DIV;
            for (let i = 0; i < count; i++) out[i] = values[i] * k + z;
        }
        return out;
    }

    private overviewGestures(): void {
        const c = this.overview;
        // the band of a zoomed part that is dragged, and where in it the finger took it, seconds
        let band: number | undefined, grab = 0;
        const time = (e: PointerEvent) => {
            const r = c.getBoundingClientRect(), [from, to] = this.overviewRange();
            return from + (e.clientX - r.left) / r.width * (to - from);
        };
        const move = (e: PointerEvent) => {
            if (this.total < 2) return;
            if (band !== undefined) return this.zooms.moveTo(band, time(e) - grab);
            const r = c.getBoundingClientRect();
            const [from, to] = this.recordRange();
            const width = DX * this.perDiv(), home = -this.view.triggerPosition / COLUMNS * width;
            this.shift = time(e) - width / 2 - home;
            // while captures come the window stays within the overview: beyond it a capture may have no samples
            if (this.view.running) this.shift = Math.min(Math.max(this.shift, from - home), to - home - width);
            this.draw();
        };
        c.onpointerdown = e => {
            c.setPointerCapture(e.pointerId);
            if (this.total < 2) return;
            this.stripHeld = this.overviewRange();
            const r = c.getBoundingClientRect(), [from, to] = this.stripHeld;
            band = this.zooms.overviewHit((e.clientX - r.left) / r.width * c.clientWidth, from, to - from, c.clientWidth);
            if (band !== undefined) grab = time(e) - this.zooms.startOf(band)!;
            else move(e);
        };
        c.onpointermove = e => { if (e.buttons) move(e); };
        c.onpointerup = c.onpointercancel = () => {
            band = undefined;
            this.stripHeld = undefined;
            this.drawOverview();
        };
        c.ondblclick = () => { this.shift = 0; this.draw(); };
        new ResizeObserver(() => this.drawOverview()).observe(c);
    }

    /** Back to the trigger: the window moved along the record returns. */
    recentre(): void {
        this.shift = 0;
        this.draw();
    }

    /** Another zoom window; false: there are no more. */
    addZoom(): boolean {
        if (!this.zooms.add()) return false;
        this.drawOverview();
        return true;
    }

    show(visible: boolean): void {
        this.zooms.show(visible);
        this.host.hidden = !visible;
        if (visible) this.resize();
    }
}

/** Whether two views make the same picture. */
const same = (a: View, b: View): boolean => a.timeDiv === b.timeDiv && a.triggerPosition === b.triggerPosition && a.inputs === b.inputs
    && a.lines === b.lines && a.focus === b.focus && a.level === b.level && a.source === b.source && a.digital === b.digital && a.external === b.external
    && a.edge === b.edge && a.noSlope === b.noSlope && a.thresholds?.[0] === b.thresholds?.[0] && a.thresholds?.[1] === b.thresholds?.[1]
    && a.logicBit === b.logicBit && a.running === b.running
    && a.channels.every((c, i) => c.perDiv === b.channels[i].perDiv && c.offset === b.channels[i].offset);

/** A time on the screen, with enough digits to tell it from the time `step` away. Three digits are enough near the
 *  trigger; a screen seconds off the trigger at 200 us/div would otherwise read "2 s" at every division. */
export function timeLabel(s: number, step: number): string {
    return si(s, "s", Math.min(12, Math.max(3, Math.floor(Math.log10(Math.abs(s) || step)) - Math.floor(Math.log10(step)) + 2)));
}

/** The lowest and the highest of every `m` samples of `from` ... `to`, two values for each, into `out`. */
function envelope(values: Float32Array, from: number, to: number, m: number, out: Float32Array): Float32Array {
    let k = 0;
    for (let i = from; i < to; i += m, k += 2) {
        let low = values[i], high = low;
        for (let j = i + 1, end = Math.min(to, i + m); j < end; j++) { const v = values[j]; if (v < low) low = v; else if (v > high) high = v; }
        out[k] = low;
        out[k + 1] = high;
    }
    return out;
}

/** The same of the digital lines, all at once: the lines that are high in all of the `m` samples, and in any. */
function envelopeOfLines(states: Uint16Array, from: number, to: number, m: number, out: Uint16Array): Uint16Array {
    let k = 0;
    for (let i = from; i < to; i += m, k += 2) {
        let all = states[i], any = all;
        for (let j = i + 1, end = Math.min(to, i + m); j < end; j++) { const v = states[j]; all &= v; any |= v; }
        out[k] = all;
        out[k + 1] = any;
    }
    return out;
}

/** Samples of each array of a capture. */
export const samplesOf = (f: Frame): number => f.traces.find(t => t)?.shown.length ?? f.logic?.length ?? 0;

/** A value of a trace as the crosshair writes it: of a trace kept as lowest and highest, both - also when they are one,
    so that the line keeps its width. */
export function traceWritten([low, high]: [number, number], perDiv: number, pairs: boolean): Written {
    const a = voltsWritten(low, perDiv);
    return pairs ? { number: `${a.number} … ${voltsWritten(high, perDiv).number}`, unit: a.unit } : a;
}
