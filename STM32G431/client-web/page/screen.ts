// The screen of the oscilloscope: the traces of a capture on a grid of 10 × 8 divisions - the analog inputs that are
// taken and, on lanes below them, the digital lines - markers to drag, cursors, a kept reference and the whole record.

import uPlot from "../vendor/uplot/adhoc-uplot.es.js";
import { COLUMNS, TDIV_NS, UNITS_PER_DIV } from "../core/panel.ts";
import { bitsOf, INPUT_NAMES, INPUTS } from "../core/scope.ts";
import type { Frame } from "../core/dsp.ts";
import { h, si, t } from "./ui";

/** The part of a record the overview spans while captures come. */
const OVERVIEW_PART = 0.75;
const SIZE = 65536; // over the longest frame, with peaks
const LANE_SWING = 0.35;

/* What is drawn is numbered: an analog input by its number, the digital line PBn as LINE0 + n. */
export const LINE0 = INPUTS;
const SERIES = INPUTS + 16;

export const seriesName = (s: number): string => s >= LINE0 ? `D${s - LINE0}` : INPUT_NAMES[s].slice(1);
/** The pen: a lasting one for every input, A1 - the first one - yellow. */
export const seriesPen = (s: number): string => `--d${s >= LINE0 ? (s - LINE0) % 8 : (s + 7) % 8}`;
export const lineColor = (s: number): string => css(seriesPen(s));

/** Where the digital lines stand, divisions from the middle: under the traces of the inputs, or over the whole screen
    where there are none. `lines` - those taken, from the top. */
export interface Lanes { lines: number[]; top: number; height: number }
export function lanesOf(inputs: number, mask: number): Lanes {
    const lines = bitsOf(mask), height = inputs ? Math.min(0.5, 4 / (lines.length || 1)) : Math.min(1, 8 / (lines.length || 1));
    return { lines, top: inputs ? -4 + height * lines.length : 4, height };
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
    logicBit: number;
    running?: boolean;
}

export interface ScreenNote { from: number; to: number; text: string; short?: string; bad?: boolean } // seconds from the trigger

export interface ScreenActions {
    timeDiv(step: number): void;
    voltsDiv(step: number): void;
    offset(input: number, units: number): void;
    level(volts: number): void;
    position(columns: number): void;
    /** A trace or a digital line was tapped: the knobs and the tools are of it from here on. */
    choose(series: number): void;
    /** Double taps: the trigger to the middle of the screen, the level to 50 %, the screen alone. */
    centre(): void;
    half(): void;
    full(): void;
}

export interface Trace { start: number; step: number; values: Float64Array; count: number } // seconds, volts

export function css(name: string): string { return getComputedStyle(document.documentElement).getPropertyValue(name).trim(); }

export class Screen {
    private view: View = {
        timeDiv: 8, triggerPosition: COLUMNS / 2, inputs: 1 << 1, lines: 0,
        channels: Array.from({ length: INPUTS }, () => ({ perDiv: 0.5, offset: -75 })),
        focus: 1, level: 1.65, source: 1, digital: false, edge: 0, logicBit: 0,
    };
    private readonly x = new Float64Array(SIZE);
    private readonly ref = new Float64Array(SIZE);
    /** By series: made when a series is first drawn. */
    private readonly lines: Float64Array[] = new Array(SERIES).fill(new Float64Array(SIZE).fill(NaN));
    private readonly own = new Array<Float64Array | undefined>(SERIES);
    private readonly used = new Array<boolean>(SERIES).fill(false);
    private count = 0;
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
    private readonly bubble = h("div", { class: "osd", hidden: true });
    private bubbleTimer: number | undefined;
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
    /** The width of a character of a note as this screen draws it: the text size is the reader's to set. */
    private noteChar = 0;
    private readonly cursorLines = [h("div", { class: "cursor vertical" }), h("div", { class: "cursor vertical" }),
        h("div", { class: "cursor horizontal" }), h("div", { class: "cursor horizontal" })];
    private cursors: number[] | undefined; // t1, t2 seconds; y1, y2 divisions
    private readonly overview = h("canvas", { class: "overview" });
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
                y: { range: () => [-4, 4] },
            },
            axes: [{ show: false }, { show: false }], // a graticule of an oscilloscope is drawn instead
            hooks: { drawClear: [u => this.graticule(u)] },
            series: [
                {},
                { stroke: () => css("--reference"), width: 1, points: { show: false } }, // under the live traces
                ...this.lines.map((_, i) => ({ stroke: () => lineColor(i), width: 1.5, show: false, points: { show: false } })),
            ],
        }, [this.x, this.ref, ...this.lines], this.box);
        this.layer.append(this.levelLine, ...this.cursorLines, ...this.zeroMarks, this.levelMark, this.posMark, this.readout, this.probeLine, this.probeDot, this.probeTag, this.notes, this.marks, this.bubble);
        this.plot.over.append(this.layer);
        this.gestures();
        new ResizeObserver(() => this.resize()).observe(this.box);
        this.overviewGestures();
        this.draw();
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
        const f = this.frame!;
        return s >= LINE0 ? f.logic![i] >> (s - LINE0) & 1 : f.traces[s]!.shown[i];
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
        const bit = lineAt(lanesOf(this.view.inputs, this.view.lines), 4 - y / hgt * 8);
        const s = bit === undefined ? this.view.focus : LINE0 + bit;
        if (!this.has(s)) { this.probeLine.hidden = this.probeDot.hidden = this.probeTag.hidden = true; return; }
        const v = this.valueAt(i, s), d = s >= LINE0 ? this.lines[s][i] : this.divs(v, s);
        this.probeLine.style.left = this.probeDot.style.left = `${x}px`;
        this.probeDot.style.top = `${Math.min(hgt, Math.max(0, (4 - d) / 8 * hgt))}px`;
        // a finger that stays reads a number that stands long enough to be read
        const now = performance.now();
        if (i !== this.probed || now - this.probedAt >= 500) {
            this.probed = i;
            this.probedAt = now;
            this.probeTag.textContent = `${seriesName(s)} ${s >= LINE0 ? `= ${v}` : si(v, "V", 3)}   ${si(at_s, "s", 3)}`;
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

    private boxes(row: HTMLElement, notes: readonly ScreenNote[]): void {
        // the boxes stay from capture to capture: only as many are made or removed as the count changed by
        const boxes = row.children;
        while (boxes.length > notes.length) row.lastElementChild!.remove();
        while (boxes.length < notes.length) row.append(h("span"));
        for (let i = 0; i < notes.length; i++) boxes[i].className = notes[i].bad ? "bad" : "";
        this.placeNotes();
    }

    private placeNotes(): void {
        this.placeRow(this.notes, this.noted);
        this.placeRow(this.marks, this.marked);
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
            const said = row === this.marks || fits(n.text) ? n.text : n.short !== undefined && fits(n.short) ? n.short : "";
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

    /** 10 × 8 divisions, the centre lines ticked five times a division, what a division is worth along the edges. */
    private graticule(u: uPlot): void {
        const g = u.ctx, { left, top, width, height } = u.bbox, r = g.canvas.width / (g.canvas.clientWidth || g.canvas.width); // canvas pixels per CSS pixel
        const [x0, x1] = this.xRange();
        const across = (i: number) => Math.round(left + width * i / 10) + 0.5, down = (j: number) => Math.round(top + height * j / 8) + 0.5;
        const line = (ax: number, ay: number, bx: number, by: number) => { g.moveTo(ax, ay); g.lineTo(bx, by); };
        g.save();
        g.lineWidth = 1;
        const v0 = this.view, lanes = lanesOf(v0.inputs, v0.lines), analog = this.analog;
        const laneTop = (k: number) => top + height * (4 - lanes.top + k * lanes.height) / 8;
        const focused = lanes.lines.indexOf(v0.focus - LINE0);
        if (focused >= 0) { // the chosen line stands out
            g.fillStyle = css("--window");
            g.fillRect(left, laneTop(focused), width, height * lanes.height / 8);
        }
        g.strokeStyle = css("--grid");
        g.setLineDash([r, 4 * r]);
        g.beginPath();
        for (let i = 1; i < 10; i++) if (i !== 5) line(across(i), top, across(i), top + height);
        for (let j = 1; j < 8; j++) if (j !== 4 || analog === undefined) line(left, down(j), left + width, down(j));
        g.stroke();
        g.setLineDash([]);
        g.strokeStyle = css("--axis");
        g.beginPath();
        line(across(5), top, across(5), top + height);
        if (analog !== undefined) {
            line(left, down(4), left + width, down(4));
            for (let i = 1; i < 50; i++) line(Math.round(left + width * i / 50) + 0.5, down(4) - 3 * r, Math.round(left + width * i / 50) + 0.5, down(4) + 3 * r);
            for (let j = 1; j < 40; j++) line(across(5) - 3 * r, Math.round(top + height * j / 40) + 0.5, across(5) + 3 * r, Math.round(top + height * j / 40) + 0.5);
        }
        g.stroke();
        g.fillStyle = css("--scale");
        g.font = `${10 * r}px system-ui, sans-serif`;
        g.textBaseline = "middle";
        if (analog !== undefined)
            for (let j = 1; j < 8; j++) {
                if (lanes.lines.length && down(j) > laneTop(0)) break; // the lanes are there
                const v = this.volts(4 - j, analog);
                g.fillText(Math.abs(v) < v0.channels[analog].perDiv / 100 ? "0 V" : si(v, "V", 3), left + 28 * r, down(j) - 7 * r);
            }
        g.font = `bold ${Math.min(11, lanes.height * height / 8 / r) * r}px system-ui, sans-serif`;
        lanes.lines.forEach((bit, k) => {
            g.fillStyle = lineColor(LINE0 + bit);
            g.fillText(`D${bit}`, left + 5 * r, laneTop(k + 0.5));
        });
        g.fillStyle = css("--scale");
        g.font = `${10 * r}px system-ui, sans-serif`;
        g.textAlign = "center";
        const skip = width / 10 < 62 * r ? 2 : 1;
        for (let i = 1; i < 10; i += skip) {
            const v = x0 + (x1 - x0) * i / 10;
            g.fillText(Math.abs(v) < this.perDiv() / 1000 ? "0" : si(v, "s", 3), across(i), (lanes.lines.length ? laneTop(0) : top + height) - 9 * r);
        }
        g.restore();
    }

    private perDiv(): number { return TDIV_NS[this.view.timeDiv] * 1e-9; }
    private xRange(): [number, number] {
        const width = 10 * this.perDiv(), from = -this.view.triggerPosition / COLUMNS * width + this.shift;
        return [from, from + width];
    }

    resize(): void {
        const w = this.box.clientWidth, hgt = this.box.clientHeight;
        if (w < 50 || hgt < 50) return;
        this.plot.setSize({ width: w, height: hgt });
        this.draw();
        queueMicrotask(() => this.placeMarks()); // the plot takes its new size a moment later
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

    /** The capture the traces come from. */
    frame: Frame | undefined;
    private held: { frame: Frame; shown?: () => void } | undefined;
    private holdTimer: number | undefined;

    /** Whether the arrays of `f` are still read here: it is on the screen, or waits to get there. */
    holds(f: Frame): boolean { return this.frame === f || this.held?.frame === f; }

    /** Takes a capture. While captures come, one that ends before the overview does would blank the right edge for a
        moment, so it waits for one that reaches there; a signal that gives none is shown all the same, half a second
        later. `shown` runs when this capture gets onto the screen. */
    setFrame(frame: Frame, shown?: () => void): void {
        this.held = { frame, shown };
        const width = 10 * this.perDiv(), home = -this.view.triggerPosition / COLUMNS * width;
        const n = Math.min(samplesOf(frame), SIZE), dt = 1 / frame.rate;
        const reaches = (n - frame.triggerIndex) * dt >= home + Math.max(width, (n - 1) * dt * OVERVIEW_PART);
        // a capture that grows from the start of a slow one is shown at once
        if (!this.view.running || this.count < 2 || reaches || !frame.triggered && n > this.count) this.showHeld();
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
        const n = Math.min(samplesOf(frame), SIZE), dt = 1 / frame.rate;
        for (let i = 0; i < n; i++) this.x[i] = (i - frame.triggerIndex) * dt;
        this.count = n;
        this.draw();
        shown?.();
    }

    /** The traces in divisions, as the panel stands now: a knob moves a capture that is held, too. */
    private project(): void {
        const f = this.frame, n = this.count, v = this.view, lanes = lanesOf(v.inputs, v.lines);
        for (let s = 0; s < SERIES; s++) {
            const taken = s >= LINE0 ? v.lines >>> (s - LINE0) & 1 : v.inputs >>> s & 1;
            const used = !!taken && this.has(s) && n > 0;
            if (used) {
                const out = this.own[s] ??= new Float64Array(SIZE);
                this.lines[s] = out;
                if (s >= LINE0) {
                    const bit = s - LINE0, lane = laneAt(lanes, lanes.lines.indexOf(bit)), swing = LANE_SWING * lanes.height, bits = f!.logic!;
                    for (let i = 0; i < n; i++) out[i] = lane + (bits[i] >> bit & 1 ? swing : -swing);
                } else {
                    const ch = v.channels[s], k = 1 / ch.perDiv, z = ch.offset / UNITS_PER_DIV, volts = f!.traces[s]!.shown;
                    for (let i = 0; i < n; i++) out[i] = volts[i] * k + z;
                }
            }
            if (used !== this.used[s]) {
                this.used[s] = used;
                this.plot.setSeries(s + 2, { show: used });
            }
        }
    }

    private readonly now = new Float64Array(SIZE); // what current() gives

    /** The trace of the line that is read, for the spectrum and the reference: the next call writes over its values. */
    current(): Trace | undefined {
        const line = this.view.focus;
        if (this.count < 2 || !this.has(line)) return undefined;
        const values = this.now.subarray(0, this.count);
        for (let i = 0; i < this.count; i++) values[i] = this.valueAt(i, line);
        return { start: this.x[0], step: this.x[1] - this.x[0], values, count: this.count };
    }

    keepReference(keep: boolean): boolean {
        const trace = keep ? this.current() : undefined;
        this.reference = trace && { ...trace, values: trace.values.slice() };
        this.draw();
        return this.reference !== undefined;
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
        this.project();
        const n = Math.max(this.count, 1);
        const r = this.reference;
        const analog = this.analog;
        if (r && analog !== undefined) {
            for (let i = 0; i < n; i++) {
                const at = Math.round((this.x[i] - r.start) / r.step);
                this.ref[i] = at >= 0 && at < r.count ? this.divs(r.values[at], analog) : NaN;
            }
        } else this.ref.fill(NaN, 0, n);
        this.plot.setData([this.x, this.ref, ...this.lines].map(column => column.subarray(0, this.count)));
        this.plot.redraw(true);
        this.placeMarks();
        this.drawOverview();
    }

    private placeMarks(): void {
        const hgt = this.plot.over.clientHeight, w = this.plot.over.clientWidth;
        const [x0, x1] = this.xRange();
        const top = (d: number) => Math.min(hgt, Math.max(0, (4 - d) / 8 * hgt));
        const left = (s: number) => (s - x0) / (x1 - x0) * w;
        const v = this.view;
        this.zeroMarks.forEach((mark, c) => {
            mark.hidden = !(v.inputs >>> c & 1);
            if (mark.hidden) return;
            const at = top(this.divs(0, c));
            mark.style.top = `${at}px`;
            mark.classList.toggle("off", at <= 0 || at >= hgt);
        });
        this.levelMark.hidden = this.levelLine.hidden = v.digital;
        if (!v.digital) this.levelMark.style.top = this.levelLine.style.top = `${top(this.divs(v.level, v.source))}px`;
        this.levelMark.textContent = v.edge ? "T↓" : "T↑";
        this.posMark.style.left = `${Math.min(w, Math.max(0, left(0)))}px`;
        this.posMark.textContent = v.digital ? `D${v.logicBit}${v.edge ? "↓" : "↑"}` : "T";
        if (this.looked) this.placeProbe(); // the trace is alive under the eye
        if (this.noted.length || this.marked.length) this.placeNotes();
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

    private gestures(): void {
        const layer = this.layer;
        const pointers = new Map<number, { x: number; y: number }>();
        let drag: ((x: number, y: number, dx: number, dy: number) => void) | undefined;
        let origin = { x: 0, y: 0 };
        let pinch: { dx: number; dy: number; x: boolean; y: boolean } | undefined;
        let pressed: { at: number; x: number; y: number; target: EventTarget | null; still: boolean } | undefined;
        let tapped: { at: number; x: number; y: number } | undefined;
        const at = (e: PointerEvent | WheelEvent) => {
            const r = layer.getBoundingClientRect();
            return { x: e.clientX - r.left, y: e.clientY - r.top, w: r.width, h: r.height };
        };
        const divs = (y: number, hgt: number) => 4 - y / hgt * 8;
        const second = (x: number, w: number) => { const [a, b] = this.xRange(); return a + x / w * (b - a); };
        /** The input whose trace runs under the pointer, within a finger of it. */
        const under = (p: { x: number; y: number; w: number; h: number }): number | undefined => {
            if (this.count < 2) return undefined;
            const s = second(p.x, p.w), i = Math.round((s - this.x[0]) / (this.x[1] - this.x[0])), span = Math.max(1, Math.round(this.count / p.w * 3));
            let best: number | undefined, near = 16 / p.h * 8;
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
            const target = e.target as HTMLElement;
            const cursor = this.cursorLines.indexOf(target as HTMLDivElement), zero = this.zeroMarks.indexOf(target as HTMLDivElement);
            if (cursor >= 0) drag = (x, y) => { this.cursors![cursor] = cursor < 2 ? second(x, at(e).w) : divs(y, at(e).h); this.placeMarks(); };
            else if (zero >= 0) { this.act.choose(zero); drag = (_x, y) => this.act.offset(zero, Math.round(divs(y, at(e).h) * UNITS_PER_DIV)); }
            else if (target === this.levelMark) drag = (_x, y) => { this.levelLine.classList.add("on"); this.act.level(this.volts(divs(y, at(e).h), this.view.source)); };
            else if (target === this.posMark) drag = x => this.act.position(Math.round(x / at(e).w * COLUMNS));
            else {
                // the plot itself: up and down moves the trace under the finger, sideways the trigger position
                const c = under(p);
                if (c !== undefined && c !== this.view.focus) this.act.choose(c);
                const chosen = c ?? this.analog;
                const offset = chosen === undefined ? 0 : this.view.channels[chosen].offset, position = this.view.triggerPosition, hgt = p.h, w = p.w;
                let axis: "x" | "y" | undefined;
                drag = (_x, _y, dx, dy) => {
                    if (!axis && Math.hypot(dx, dy) > 6) axis = Math.abs(dx) > Math.abs(dy) ? "x" : "y";
                    if (axis === "y" && chosen !== undefined) this.act.offset(chosen, offset + Math.round(-dy / hgt * 8 * UNITS_PER_DIV));
                    else if (axis === "x") this.act.position(position + Math.round(dx / w * COLUMNS));
                };
            }
        });
        layer.addEventListener("pointermove", e => {
            e.stopPropagation();
            if (!pointers.has(e.pointerId)) return;
            const p = at(e);
            pointers.set(e.pointerId, p);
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
            if (e.type === "pointerup" && pressed?.still && pointers.size === 1 && e.timeStamp - pressed.at < 400) {
                const { x, y, target } = pressed;
                const bit = lineAt(lanesOf(this.view.inputs, this.view.lines), divs(y, at(e).h));
                if (target === layer && bit !== undefined) this.act.choose(LINE0 + bit);
                if (tapped && e.timeStamp - tapped.at < 450 && Math.hypot(x - tapped.x, y - tapped.y) < 40) {
                    tapped = undefined;
                    const zero = this.zeroMarks.indexOf(target as HTMLDivElement);
                    if (zero >= 0) this.act.offset(zero, 0);
                    else if (target === this.levelMark) this.act.half();
                    else if (target === this.posMark) this.act.centre();
                    else if (target === layer && e.pointerType === "mouse") this.act.full(); // a finger magnifies: loupe.ts
                } else tapped = { at: e.timeStamp, x, y };
            }
            pressed = undefined;
            pointers.delete(e.pointerId);
            if (pointers.size < 2) pinch = undefined;
            drag = undefined;
            this.levelLine.classList.remove("on");
        };
        layer.addEventListener("pointerup", up);
        layer.addEventListener("pointercancel", up);
        layer.addEventListener("dblclick", e => e.stopPropagation());

        // the wheel: time per division; volts per division over the left axis or with Shift
        let turned = 0;
        this.box.addEventListener("pointerdown", () => { this.anchor = undefined; }, true); // a hand takes over
        this.box.addEventListener("wheel", e => {
            e.preventDefault();
            e.stopPropagation();
            const delta = (e.deltaY || e.deltaX) * (e.deltaMode === 1 ? 33 : 1);
            turned += delta;
            if (Math.abs(turned) < 50) return;
            const step = Math.sign(turned);
            turned = 0;
            if (e.shiftKey || at(e).x < 40) this.act.voltsDiv(step);
            else this.zoom(step, at(e).x / at(e).w);
        }, { capture: true, passive: false });
    }

    /** What the overview spans, seconds from the trigger. The trigger lands at another sample of every record, so while
        captures come the strip is held to the trigger: from the earliest place it can have, three quarters of a record,
        which nearly every capture holds. A record that stays is shown whole. */
    private overviewRange(): [number, number] {
        const first = this.x[0], last = this.x[this.count - 1];
        if (!this.view.running) return [first, last];
        const screen = 10 * this.perDiv(), from = -this.view.triggerPosition / COLUMNS * screen;
        return [from, from + Math.max(screen, (last - first) * OVERVIEW_PART)];
    }

    private drawOverview(): void {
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
        const n = this.count, line = this.view.focus, values = this.lines[line];
        if (n < 2 || !this.used[line]) return;
        const [from, to] = this.overviewRange(), span = to - from, first = this.x[0], step = this.x[1] - first;
        const sample = (col: number) => Math.round((from + col / w * span - first) / step);
        // the lane of a logic line, or the eight divisions of the screen
        const lanes = lanesOf(this.view.inputs, this.view.lines), lane = lanes.lines.indexOf(line - LINE0);
        const [y0, y1] = lane >= 0 ? [laneAt(lanes, lane) - lanes.height / 2, laneAt(lanes, lane) + lanes.height / 2] : [-4, 4];
        const [a, b] = this.xRange();
        g.fillStyle = css("--window");
        g.fillRect((a - from) / span * w, 0, (b - a) / span * w, hgt);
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

    private overviewGestures(): void {
        const c = this.overview;
        const move = (e: PointerEvent) => {
            if (this.count < 2) return;
            const r = c.getBoundingClientRect();
            const [from, to] = this.overviewRange();
            const width = 10 * this.perDiv(), home = -this.view.triggerPosition / COLUMNS * width;
            this.shift = from + (e.clientX - r.left) / r.width * (to - from) - width / 2 - home;
            // while captures come the window stays within the overview: beyond it a capture may have no samples
            if (this.view.running) this.shift = Math.min(Math.max(this.shift, 0), to - from - width);
            this.draw();
        };
        c.onpointerdown = e => { c.setPointerCapture(e.pointerId); move(e); };
        c.onpointermove = e => { if (e.buttons) move(e); };
        c.ondblclick = () => { this.shift = 0; this.draw(); };
        new ResizeObserver(() => this.drawOverview()).observe(c);
    }

    /** Back to the trigger: the window moved along the record returns. */
    recentre(): void {
        this.shift = 0;
        this.draw();
    }

    show(visible: boolean): void {
        this.host.hidden = !visible;
        if (visible) this.resize();
    }
}

/** Whether two views make the same picture. */
const same = (a: View, b: View): boolean => a.timeDiv === b.timeDiv && a.triggerPosition === b.triggerPosition && a.inputs === b.inputs
    && a.lines === b.lines && a.focus === b.focus && a.level === b.level && a.source === b.source && a.digital === b.digital
    && a.edge === b.edge && a.logicBit === b.logicBit && a.running === b.running
    && a.channels.every((c, i) => c.perDiv === b.channels[i].perDiv && c.offset === b.channels[i].offset);

/** Samples of each array of a capture. */
export const samplesOf = (f: Frame): number => f.traces.find(t => t)?.shown.length ?? f.logic?.length ?? 0;
