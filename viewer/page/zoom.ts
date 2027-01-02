// The zoom windows of the screen. A part of the record lies between two lines of a colour of its own, numbered: the left
// tag moves the part, the right one changes its width; a window of the same colour and number shows that part larger and
// magnifies further inside. Lines that are off the screen leave their tags at its edge, and the strip under the screen
// shows every part as a band that can be dragged. A double tap ( double click ) on the traces opens a window there; on a
// part, its tags or its window closes it; its second press dragged sideways selects what a new window is to show ( the
// gesture is screen.ts, the selection is drawn here ). A window has the marks of the highest and the lowest value and the
// crosshair of the screen. An instrument that cuts parts of its record finer is asked for those of the windows touched
// last, and their samples are drawn where they are of the capture on the screen. The arithmetic is core/zoom.ts.
//
// On a computer a zoom window is a window of the browser, one of its own: the same element, moved into it, drawn at its
// own frames - so it stays live while the page is covered - and placed on the desktop where it was left. A browser opens
// one window at a press of the user: after a reload the parts are lines alone until the Zoom key or a tag opens them.
// On a phone and a tablet a zoom window lies on the page.

import { Extremes, MOST_ZOOMS, columns, freeNumber, moved, newSpan, pannedInside, placeOf, resized, samplesFor, seen, serves,
    spacingOf, zoomedInside, type Box, type Samples, type ZoomSpan } from "../core/zoom.ts";
import type { Cut, Details, Frame as Raw } from "../core/device.ts";
import { extremes as rangeOf, sampleAt, voltsWritten, timeWritten } from "../core/marks.ts";
import { Peaks, type Seen } from "./peaks.ts";
import { Crosshair, type CrossTold } from "./crosshair.ts";
import { INPUTS, UNITS_PER_DIV, bitsOf, profile } from "../core/panel.ts";
import type { Frame } from "../core/dsp.ts";
import { h, key, named, si, t } from "./ui";
import { icon } from "./icons";
import { seriesName, traceWritten, type Lanes, type MathLine, type Trace, type View } from "./screen.ts";

const zoomPen = (n: number): string => `--z${n}`;
const DX = profile.divisions_x, DY = profile.divisions_y, HY = DY / 2;
/** Where a tag stands, pixels from the top of the screen: one row a window, under the mark of the trigger. */
const TAG_TOP = 26, TAG_ROW = 22;
/** The smallest window, pixels. */
const LEAST_W = 250, LEAST_H = 130;
/** The parts to be cut finer are asked of the instrument no oftener than this, ms: a tag that is dragged moves faster. */
const ASK_MS = 150;
/** A part is no narrower than this share of the screen, so its two tags can be told apart and taken. */
const LEAST_PART = 1 / 200;
/** Two taps this close in time, ms, and place, pixels, are a double tap; a tap moves less than STILL. */
const AGAIN_MS = 450, AGAIN_PX = 40, STILL = 6;
/** A sample this far from the next one, pixels of a window, is all the record holds: said in the window. */
const SPARSE_PX = 4, DOTS_PX = 8;
const LANE_SWING = 0.35;

/** Reading the whole record of the instrument's memory, where it has one. */
export interface ZoomMemory { read(progress: (share: number) => void): Promise<unknown> }

/** An instrument that sends finer samples of parts of its record. */
export interface ZoomFine {
    /** undefined: it cuts no parts, or none now. */
    details(): Details | undefined;
    /** A part it sent, made into volts as the capture on the screen is. */
    convert(part: Raw): Frame;
    running(): boolean;
}

/** A computer with a mouse: the zoom windows are windows of the browser there. */
const desktop = (): boolean => typeof matchMedia === "function" && matchMedia("(pointer: fine) and (hover: hover)").matches;

export interface ZoomHost {
    frame(): Frame | undefined;
    view(): View;
    /** What the screen shows, seconds from the trigger. */
    range(): [number, number];
    /** The first and the last time of the record. */
    record(): [number, number] | undefined;
    math(): MathLine | undefined;
    reference(): Trace | undefined;
    color(variable: string): string;
    seriesPen(series: number): string;
    lanes(): Lanes;
    laneAt(lanes: Lanes, k: number): number;
    /** A part moved: the lines and the strip are drawn anew. */
    moved(): void;
}

interface Win {
    span: ZoomSpan;
    el: HTMLElement;
    head: HTMLElement;
    info: HTMLElement;
    canvas: HTMLCanvasElement;
    note: HTMLElement;
    said: HTMLElement;
    read: HTMLButtonElement;
    progress: HTMLProgressElement;
    lines: [HTMLElement, HTMLElement];
    band: HTMLElement;
    tags: [HTMLElement, HTMLElement];   // move, width
    resize?: ResizeObserver;
    /** The window of the browser it stands in, on a computer; `asked` - a frame of it is waited for. */
    popup?: Window;
    asked: boolean;
    /** The key that shows the whole part again, while the window magnifies inside it. */
    whole: HTMLButtonElement;
    /** The window covers the page. */
    full: boolean;
    /** The higher, the later it was made or touched: the instrument cuts the parts of the last ones. */
    used: number;
    /** The seconds it asked the instrument to cut for it, and what came last: as sent, and in volts. */
    part?: [number, number];
    cut?: { raw: Raw; at: number; frame?: Frame };
    /** The marks of the highest and the lowest value, the crosshair, and what it reads: the times and the samples that
        were drawn. */
    peaks: Peaks;
    cross: Crosshair;
    drawn?: { t0: number; t1: number; traces: [series: number, samples: Samples][] };
}

export class Zooms {
    /** The lines, bands and tags, over the screen. */
    readonly marks = h("div", { class: "zoom-marks" });
    private readonly windows: Win[] = [];
    /** A window was made, moved, zoomed or closed: what is kept is out of date. */
    changed: (() => void) | undefined;
    /** The record memory of the instrument, while it can be read now. */
    memory: (() => ZoomMemory | undefined) | undefined;
    /** A read of the memory failed. */
    failed: ((e: Error) => void) | undefined;
    /** A window was asked for, and there are as many as there are colours. */
    refused: (() => void) | undefined;
    /** The browser opened no window. */
    blocked: (() => void) | undefined;
    /** No window was asked of the browser: the press it takes for one is too old, a selection was dragged for long. */
    lapsed: (() => void) | undefined;
    /** The selection being dragged: its band, its two edges and its time. */
    private readonly picking = [h("div", { class: "zoom-band pick" }), h("div", { class: "zoom-line" }), h("div", { class: "zoom-line" }),
        h("div", { class: "zoom-tag pick" })] as const;
    /** The instrument's finer samples, where it has them. */
    fine: ZoomFine | undefined;
    private touches = 0;
    /** The parts asked for, as one string, when, and the timer of the next asking. */
    private askedParts = "";
    private askedAt = 0;
    private asking: number | undefined;
    readonly desktop = desktop();
    private watching: number | undefined;
    /** The page goes: its windows are closed, the parts stay. */
    private leaving = false;
    private reading: number | undefined; // the share read
    private visible = true;
    /** The samples of each series of the capture on the screen, made once for it. */
    private readonly samples = new Map<number, Samples | undefined>();
    private readonly lineRooms = new Map<number, Float32Array>();
    private readonly extremes = new Map<number, Extremes>();
    private low = new Float32Array(0);
    private high = new Float32Array(0);

    constructor(private readonly host: ZoomHost) {
        // the page is as large as its window: a turned phone takes the zoom windows along
        if (!this.desktop) new ResizeObserver(() => { for (const w of this.windows) this.place(w); }).observe(document.body);
    }

    get count(): number { return this.windows.length; }

    /** The parts and the windows as they are kept. */
    spans(): ZoomSpan[] { return this.windows.map(w => w.span); }

    restore(spans: readonly ZoomSpan[]): void {
        for (const s of spans)
            if (s.n >= 1 && s.n <= MOST_ZOOMS && !this.windows.some(w => w.span.n === s.n) && s.to > s.from)
                this.make({ ...s, box: { ...s.box } });
        this.draw();
    }

    /** A new window on `part` of the record, or on a part of the screen of its own; `tapY` - where on the page it was
        asked for: the window stands clear of it. false: there are as many windows as there are colours. */
    add(part?: [number, number], tapY?: number): boolean {
        const n = freeNumber(this.windows.map(w => w.span.n));
        if (n === undefined) { this.refused?.(); return false; }
        const [from, to] = part ?? newSpan(n, ...this.host.range()), box = this.desktop ? deskBoxFor(n) : boxFor(n);
        if (!this.desktop) box.y = clearOf(box, this.windows.map(w => w.span.box), tapY);
        const win = this.make({ n, from, to, a: 0, b: 1, box });
        if (this.desktop) {
            // a browser opens a window within a few seconds of a press; later it takes it for a pop-up
            if (navigator.userActivation?.isActive === false) this.lapsed?.();
            else this.openOne(win);
        }
        this.draw();
        this.host.moved();
        this.changed?.();
        return true;
    }

    /** The part a drag selects for a new window, in the colour that window will have; undefined: no drag runs. */
    select(part?: readonly [number, number]): void {
        const layer = this.marks.parentElement;
        if (!part || !layer) { for (const el of this.picking) el.remove(); return; }
        if (!this.picking[0].isConnected) this.marks.append(...this.picking);
        const n = freeNumber(this.windows.map(w => w.span.n)), pen = n === undefined ? "var(--scale)" : `var(${zoomPen(n)})`;
        for (const el of this.picking) el.style.setProperty("--pen", pen);
        const [band, left, right, tag] = this.picking, w = layer.clientWidth, [x0, x1] = this.host.range();
        const a = placeOf(part[0], x0, x1, w).x, b = placeOf(part[1], x0, x1, w).x;
        band.style.left = left.style.left = `${a}px`;
        band.style.width = `${b - a}px`;
        right.style.left = `${b}px`;
        tag.textContent = si(part[1] - part[0], "s", 3);
        tag.style.top = `${TAG_TOP + ((n ?? 1) - 1) * TAG_ROW}px`;
        tag.style.left = `${Math.min(w - tag.offsetWidth, Math.max(0, (a + b - tag.offsetWidth) / 2))}px`;
    }

    /** Parts whose windows are not open: on a computer, after a reload. */
    get waiting(): boolean { return this.desktop && this.windows.some(w => !w.popup); }

    /** The windows of the windows of the browser that are open. */
    popups(): Window[] { return this.windows.flatMap(w => w.popup && !w.popup.closed && reachable(w.popup) ? [w.popup] : []); }

    /** Opens the windows that wait, as many as the browser lets this press open; false: none waits. */
    openWaiting(): boolean {
        const waiting = this.desktop ? this.windows.filter(w => !w.popup) : [];
        for (const w of waiting) if (!this.openOne(w)) break;
        this.draw();
        return waiting.length > 0;
    }

    /** The windows of the browser take the colours of the beams as they are now: each has a copy of the style they stand
        in ( beams.ts ). */
    restyle(): void {
        const now = document.getElementById("beams")?.textContent ?? "";
        for (const win of this.windows) {
            const copy = win.popup && reachable(win.popup) ? win.popup.document.getElementById("beams") : null;
            if (copy) copy.textContent = now;
        }
    }

    /** A window of the browser for `win`, on the desktop where its box says - to be asked for by a press of the user. */
    private openOne(win: Win): boolean {
        const b = win.span.box, dw = screen.availWidth, dh = screen.availHeight;
        const width = Math.round(Math.min(dw, Math.max(LEAST_W, b.width * dw))), height = Math.round(Math.min(dh, Math.max(LEAST_H, b.height * dh)));
        const popup = window.open("", "_blank", `popup,width=${width},height=${height},left=${Math.round(b.x * dw)},top=${Math.round(b.y * dh)}`);
        if (!popup) {
            this.blocked?.();
            return false;
        }
        win.popup = popup;
        this.fill(win, popup);
        if (this.watching === undefined) {
            // a window that is moved says nothing of it: it is asked where it stands
            this.watching = window.setInterval(() => this.watch(), 1000);
            addEventListener("pagehide", () => this.leave());
            addEventListener("pageshow", () => { this.leaving = false; this.draw(); });
        }
        return true;
    }

    /** The page of a window of the browser: the styles and the language of this one, and the zoom window in it. */
    private fill(win: Win, popup: Window): void {
        const d = popup.document;
        d.open();
        d.write("<!doctype html><meta charset=utf-8>");
        d.close();
        d.title = `${t("Zoom window")} ${win.span.n} · AdHocScope`;
        d.documentElement.lang = document.documentElement.lang;
        d.documentElement.dir = document.documentElement.dir;
        for (const style of document.querySelectorAll("style, link[rel=stylesheet]")) d.head.append(d.importNode(style, true));
        d.body.className = "zoom-popup";
        d.body.append(win.el);
        win.el.hidden = false;
        win.asked = false;
        win.resize?.disconnect();
        win.resize = new (popup as Window & typeof globalThis).ResizeObserver(() => this.request(win));
        win.resize.observe(win.canvas.parentElement!);
        d.addEventListener("fullscreenchange", () => this.fullKey(win, !!d.fullscreenElement));
        // closed by its cross, or loaded anew
        popup.addEventListener("pagehide", () => setTimeout(() => {
            if (win.popup !== popup || this.leaving) return;
            if (popup.closed) this.remove(win);
            else if (reachable(popup)) this.fill(win, popup);
            else this.lose(win);
        }, 100));
        this.request(win);
    }

    /** Keeps where the windows of the browser stand; one that went without a word is closed. */
    private watch(): void {
        for (const win of [...this.windows]) {
            const p = win.popup;
            if (!p || this.leaving) continue;
            if (p.closed) { this.remove(win); continue; }
            if (!reachable(p)) { this.lose(win); continue; }
            if (p.screenX <= -30000 || !p.innerWidth) continue; // minimized
            const box = { x: p.screenX / screen.availWidth, y: p.screenY / screen.availHeight, width: p.innerWidth / screen.availWidth, height: p.innerHeight / screen.availHeight };
            const was = win.span.box;
            if (Math.abs(box.x - was.x) + Math.abs(box.y - was.y) + Math.abs(box.width - was.width) + Math.abs(box.height - was.height) < 2e-3) continue;
            win.span.box = box;
            this.changed?.();
        }
    }

    /** Closes a window of the browser that nothing can be drawn in any more; its part stays on the screen and waits to
        be opened again. */
    private lose(win: Win): void {
        const p = win.popup;
        win.popup = undefined;
        win.resize?.disconnect();
        p?.close();
        this.draw();
    }

    private leave(): void {
        this.watch();
        this.leaving = true;
        for (const win of this.windows) {
            const p = win.popup;
            win.popup = undefined;
            p?.close();
        }
    }

    // ------------------------------------------------------------------------------------------- finer samples

    /** Asks the instrument for the parts the open windows show - as many as it cuts at once, of the windows touched
        last. */
    private refine(): void {
        if (this.asking !== undefined) return;
        const wait = this.askedAt + ASK_MS - performance.now();
        if (wait > 0) {
            this.asking = window.setTimeout(() => { this.asking = undefined; this.refine(); }, wait);
            return;
        }
        const details = this.fine?.details();
        if (!details) return;
        const wanted = this.windows.filter(w => this.desktop ? w.popup : this.visible)
            .sort((a, b) => b.used - a.used).slice(0, details.most).sort((a, b) => a.span.n - b.span.n);
        const parts = wanted.map(w => seen(w.span)), key = parts.join(" ");
        if (key === this.askedParts) return;
        this.askedParts = key;
        this.askedAt = performance.now();
        for (const w of this.windows) w.part = undefined;
        wanted.forEach((w, i) => { w.part = parts[i]; });
        details.ask(parts);
    }

    /** The samples of a part came: the window that asked for it keeps them. */
    cut(c: Cut): void {
        const at = performance.now();
        for (const w of this.windows)
            if (w.part?.[0] === c.from && w.part[1] === c.to) {
                w.cut = { raw: c.frame, at };
                this.request(w);
            }
    }

    /** The instrument knows of no part: of a new connection, or of another instrument. */
    forget(): void {
        this.askedParts = "";
        for (const w of this.windows) w.part = w.cut = undefined;
        this.refine();
    }

    /** The part cut for `win`, where it shows what the window is to show of the capture `f`. */
    private finer(win: Win, f: Frame): Frame | undefined {
        const cut = win.cut, fine = this.fine;
        if (!cut || !fine) return undefined;
        const frame = cut.frame ??= fine.convert(cut.raw);
        return serves(frame, performance.now() - cut.at, fine.running(), f, ...seen(win.span)) ? frame : undefined;
    }

    /** Draws `win` now, or - in a window of its own - at the next frame of that window. */
    private request(win: Win): void {
        this.refine();
        const p = win.popup;
        if (!p) {
            if (!this.desktop && this.visible) this.render(win);
        } else if (!win.asked && reachable(p)) {
            win.asked = true;
            p.requestAnimationFrame(() => { win.asked = false; if (win.popup === p) this.render(win); });
        }
    }

    /** A double tap on the traces at `time`: the part under it goes with its window - of two the narrower one - and
        where there is none a window opens on two divisions around it. `slack` - a finger beside a line still means it. */
    toggle(time: number, slack: number, tapY: number): void {
        let found: Win | undefined;
        for (const w of this.windows) {
            const s = w.span;
            if (time >= s.from - slack && time <= s.to + slack && (!found || s.to - s.from < found.span.to - found.span.from)) found = w;
        }
        if (found) return this.remove(found);
        const [x0, x1] = this.host.range(), division = (x1 - x0) / DX;
        this.add([time - division, time + division], tapY);
    }

    /** Back from a window over the whole page; false: there is none. */
    leaveFull(): boolean {
        const w = this.windows.find(w => !w.popup && w.full && !w.el.hidden);
        if (w) this.setFull(w, false);
        return !!w;
    }

    private setFull(win: Win, full: boolean): void {
        const d = win.popup?.document;
        if (d) { // a window of the browser takes the whole screen of the computer
            void (full ? d.documentElement.requestFullscreen() : d.exitFullscreen()).catch(() => { });
            return;
        }
        win.el.classList.toggle("full", full);
        this.fullKey(win, full);
        this.front(win);
    }

    private fullKey(win: Win, full: boolean): void {
        win.full = full;
        const b = win.el.querySelector<HTMLButtonElement>(".zoom-full")!;
        b.replaceChildren(icon(full ? "shrink" : "full"));
        named(b, t(full ? "Back to a window" : "Full screen"));
    }

    private remove(w: Win): void {
        if (!this.windows.includes(w)) return;
        const popup = w.popup;
        w.popup = undefined;
        w.resize?.disconnect();
        w.el.remove();
        popup?.close();
        for (const el of [...w.lines, w.band, ...w.tags]) el.remove();
        this.windows.splice(this.windows.indexOf(w), 1);
        this.refine();
        this.host.moved();
        this.changed?.();
    }

    /** A new capture, or the same one again with other samples: what was worked out of the last one goes. */
    capture(): void {
        this.samples.clear();
        for (const e of this.extremes.values()) e.forget();
        for (const w of this.windows) if (w.cut) w.cut.frame = undefined;
    }

    show(visible: boolean): void {
        this.visible = visible;
        // the windows of the browser stand on their own
        if (!this.desktop) for (const w of this.windows) w.el.hidden = !visible;
        if (visible) this.draw();
        else this.refine();
    }

    /** Whether a part lies wholly or partly off the screen: the strip under the screen then shows where. */
    outside(): boolean {
        const [x0, x1] = this.host.range(), slack = (x1 - x0) * 1e-3;
        return this.windows.some(w => w.span.from < x0 - slack || w.span.to > x1 + slack);
    }

    // ------------------------------------------------------------------------------------------- the screen and the windows

    /** Every window anew. */
    renderAll(): void {
        for (const w of this.windows) this.request(w);
    }

    private draw(): void {
        this.placeMarks();
        this.renderAll();
        this.refine();
    }

    placeMarks(): void {
        const layer = this.marks.parentElement;
        if (!layer) return;
        const w = layer.clientWidth, [x0, x1] = this.host.range();
        for (const win of this.windows) {
            const s = win.span, a = placeOf(s.from, x0, x1, w), b = placeOf(s.to, x0, x1, w), top = TAG_TOP + (s.n - 1) * TAG_ROW;
            const [moveTag, widthTag] = win.tags;
            win.lines[0].hidden = a.side !== 0;
            win.lines[1].hidden = b.side !== 0;
            win.lines[0].style.left = `${a.x}px`;
            win.lines[1].style.left = `${b.x}px`;
            win.band.style.left = `${a.x}px`;
            win.band.style.width = `${Math.max(0, b.x - a.x)}px`;
            const moveText = a.side < 0 ? `‹${s.n}` : a.side > 0 ? `${s.n}›` : `${s.n}`;
            const widthText = b.side < 0 ? `‹↔${s.n}` : b.side > 0 ? `↔${s.n}›` : `↔${s.n}`;
            if (moveTag.textContent !== moveText) moveTag.textContent = moveText;
            if (widthTag.textContent !== widthText) widthTag.textContent = widthText;
            moveTag.style.top = widthTag.style.top = `${top}px`;
            // a tag hangs outward from its line, inward where there is no room; tags pinned at one edge stand side by side
            const mw = moveTag.offsetWidth || 24, ww = widthTag.offsetWidth || 34;
            let left = a.x - mw < 0 ? a.x : a.x - mw, right = b.x + ww > w ? b.x - ww : b.x;
            if (a.side < 0 && b.side < 0) right = mw + 2;
            if (a.side > 0 && b.side > 0) left = w - ww - mw - 2;
            moveTag.style.left = `${Math.max(0, left)}px`;
            widthTag.style.left = `${Math.min(w - ww, Math.max(0, right))}px`;
            moveTag.classList.toggle("off", a.side !== 0);
            widthTag.classList.toggle("off", b.side !== 0);
            const waiting = this.desktop && !win.popup;
            if (moveTag.classList.contains("waiting") !== waiting) {
                for (const tag of win.tags) tag.classList.toggle("waiting", waiting);
                named(moveTag, t(waiting ? "Open the zoom window" : "Move the zoomed part"));
                named(widthTag, t(waiting ? "Open the zoom window" : "Change the width of the zoomed part"));
            }
        }
    }

    /** The stretches down the screen that tags right of `column` pixels take. */
    tagsBeyond(column: number): [number, number][] {
        return this.windows.flatMap(w => w.tags).filter(tag => tag.offsetLeft + tag.offsetWidth > column)
            .map(tag => [tag.offsetTop, tag.offsetTop + tag.offsetHeight]);
    }

    /** The samples of series `s` of the capture on the screen. */
    private samplesOfSeries(f: Frame, s: number): Samples | undefined {
        if (!this.samples.has(s))
            this.samples.set(s, samplesFor(f, s, INPUTS, n => {
                let room = this.lineRooms.get(s);
                if (!room || room.length !== n) this.lineRooms.set(s, room = new Float32Array(n));
                return room;
            }));
        return this.samples.get(s);
    }

    private render(win: Win): void {
        const c = win.canvas, w = c.clientWidth, hgt = c.clientHeight;
        if (!w || !hgt) return;
        const ratio = (win.popup ?? window).devicePixelRatio || 1;
        if (c.width !== Math.round(w * ratio) || c.height !== Math.round(hgt * ratio)) {
            c.width = Math.round(w * ratio);
            c.height = Math.round(hgt * ratio);
        }
        const g = c.getContext("2d")!;
        g.setTransform(ratio, 0, 0, ratio, 0, 0);
        g.clearRect(0, 0, w, hgt);
        const [t0, t1] = seen(win.span), x = (s: number) => (s - t0) / (t1 - t0) * w, y = (d: number) => (HY - d) / DY * hgt;
        const host = this.host, view = host.view(), f = host.frame();
        this.grid(g, w, hgt);
        if (t0 < 0 && t1 > 0) this.stroke(g, host.color("--position"), [3, 3], () => { g.moveTo(Math.round(x(0)) + 0.5, 0); g.lineTo(Math.round(x(0)) + 0.5, hgt); });

        const lanes = host.lanes(), fine = f && this.finer(win, f);
        let finest = Infinity, anything = false;
        const seenOf: Seen[] = [], traced: [number, Samples][] = [];
        const draw = (samples: Samples | undefined, map: (v: number) => number, color: string, width: number, key: number) => {
            if (!samples) return;
            const end = samples.start + samples.values.length * samples.step;
            if (end < t0 || samples.start > t1) return;
            anything = true;
            if (key >= 0) finest = Math.min(finest, samples.step * (samples.pairs ? 2 : 1));
            return this.trace(g, samples, t0, t1, w, map, color, width, key);
        };
        const reference = host.reference();
        const analog = view.focus < INPUTS ? view.focus : bitsOf(view.inputs)[0];
        if (reference && analog !== undefined) {
            const ch = view.channels[analog];
            draw({ values: reference.values.subarray(0, reference.count), start: reference.start, step: reference.step, pairs: false },
                v => y(v / ch.perDiv + ch.offset / UNITS_PER_DIV), host.color("--reference"), 1, -1);
        }
        if (f) {
            // the series the knobs are of goes on top
            const series = [...bitsOf(view.inputs), ...bitsOf(view.lines).map(n => INPUTS + n)].sort((a, b) => +(a === view.focus) - +(b === view.focus));
            for (const s of series) {
                const room = (n: number) => new Float32Array(n);
                const samples = fine?.traces[s] ? samplesFor(fine, s, INPUTS, room) : this.samplesOfSeries(f, s), color = host.color(host.seriesPen(s));
                if (s >= INPUTS) {
                    const bit = s - INPUTS, lane = host.laneAt(lanes, lanes.lines.indexOf(bit)), swing = LANE_SWING * lanes.height;
                    draw(samples, v => y(lane + (v > 0.5 ? swing : -swing)), color, 1.5, s);
                    if (samples) traced.push([s, samples]);
                } else {
                    const ch = view.channels[s], k = 1 / ch.perDiv, z = ch.offset / UNITS_PER_DIV;
                    const range = draw(samples, v => y(v * k + z), color, 1.5, s), trace = f.traces[s];
                    if (samples) traced.push([s, samples]);
                    if (range && trace) seenOf.push({ input: s, pen: `var(${host.seriesPen(s)})`, low: range[0], high: range[1], step: trace.step, perDiv: ch.perDiv, y: v => y(v * k + z) });
                }
            }
            const m = host.math();
            if (m) draw({ values: m.values, start: m.start_s, step: 1 / m.rate_hz, pairs: false }, v => y(v / m.perDiv + m.zero), host.color("--math"), 1.5, INPUTS + 16);
        }
        // the zero of every input at the left edge
        for (const i of bitsOf(view.inputs)) {
            const at = Math.min(hgt, Math.max(0, y(view.channels[i].offset / UNITS_PER_DIV)));
            g.fillStyle = host.color(host.seriesPen(i));
            g.beginPath();
            g.moveTo(0, at - 4);
            g.lineTo(6, at);
            g.lineTo(0, at + 4);
            g.fill();
        }
        g.font = "10px system-ui, sans-serif";
        g.textBaseline = "bottom";
        g.textAlign = "left";
        const corner = (s: number, right: boolean) => {
            // a time that is the trigger's but for the last bits of a double is written as 0
            const text = Math.abs(s) < (t1 - t0) * 1e-6 ? "0" : si(s, "s", 4), wide = g.measureText(text).width;
            const x = right ? w - wide - (win.el.lastElementChild as HTMLElement).offsetWidth - 2 : 4; // beside the grip
            g.fillStyle = host.color("--screen");
            g.fillRect(x - 2, hgt - 13, wide + 4, 13);
            g.fillStyle = host.color("--scale");
            g.fillText(text, x, hgt - 2);
        };
        corner(t0, false);
        corner(t1, true);

        win.drawn = { t0, t1, traces: traced };
        // above the times in the corners, below what the window says of its samples
        win.peaks.show(seenOf, hgt, [[hgt - 15, hgt], ...win.note.hidden ? [] : [[0, win.note.offsetTop + win.note.offsetHeight] as const]],
            !!view.running, `${t0} ${t1} ${seenOf.map(s => `${s.input}:${s.perDiv}`)}`);
        win.cross.refresh();
        win.whole.hidden = win.span.b - win.span.a >= 1 - 1e-9;
        const span = `${si(t1 - t0, "s", 3)}  ·  ${si((t1 - t0) / DX, "s", 3)}/div`;
        if (win.info.textContent !== span) win.info.textContent = span;
        this.tell(win, f, !!fine, anything, finest, t0, t1, w);
    }

    /** What the window says of its samples, and the way to more of them. */
    private tell(win: Win, f: Frame | undefined, fine: boolean, anything: boolean, finest: number, t0: number, t1: number, w: number): void {
        const sparse = anything && Number.isFinite(finest) && finest / (t1 - t0) * w > SPARSE_PX;
        // more windows than the instrument cuts parts for
        const left = sparse && !win.part && f?.recordNo !== undefined && !!this.fine?.details();
        const text = !f || !anything ? t("No data here") : sparse ? `${t("One sample every")} ${si(finest, "s", 3)}` +
            (left ? ` · ${t("Finer samples go to the four windows touched last")}` : "") : "";
        if (win.said.textContent !== text) win.said.textContent = text;
        // of a part the instrument cut, the record memory holds nothing more
        const memory = !fine && (sparse || f && !anything) ? this.memory?.() : undefined;
        win.read.hidden = !memory || this.reading !== undefined;
        win.progress.hidden = this.reading === undefined;
        if (this.reading !== undefined) win.progress.value = this.reading;
        win.note.hidden = !text && this.reading === undefined;
    }

    private grid(g: CanvasRenderingContext2D, w: number, hgt: number): void {
        this.stroke(g, this.host.color("--grid"), [1, 4], () => {
            for (let i = 1; i < DX; i++) { const x = Math.round(w * i / DX) + 0.5; g.moveTo(x, 0); g.lineTo(x, hgt); }
            for (let j = 1; j < DY; j++) if (j !== HY) { const y = Math.round(hgt * j / DY) + 0.5; g.moveTo(0, y); g.lineTo(w, y); }
        });
        this.stroke(g, this.host.color("--axis"), [], () => { const y = Math.round(hgt / 2) + 0.5; g.moveTo(0, y); g.lineTo(w, y); });
    }

    private stroke(g: CanvasRenderingContext2D, color: string, dash: number[], path: () => void, width = 1): void {
        g.strokeStyle = color;
        g.lineWidth = width;
        g.setLineDash(dash);
        g.beginPath();
        path();
        g.stroke();
        g.setLineDash([]);
    }

    /** What the crosshair of `win` says at `x`, `y`. */
    private crossAt(win: Win, x: number, y: number, w: number, hgt: number): CrossTold | undefined {
        const drawn = win.drawn, view = this.host.view();
        if (!drawn) return undefined;
        const { t0, t1 } = drawn, at = t0 + x / w * (t1 - t0);
        const analog = view.focus < INPUTS ? view.focus : bitsOf(view.inputs)[0];
        // the lane of a digital line under the pointer: that line is told too, and no voltage
        const lanes = this.host.lanes(), k = Math.floor((lanes.top - (HY - y / hgt * DY)) / lanes.height), line = lanes.lines[k];
        const rows: CrossTold["rows"] = [...drawn.traces].sort((a, b) => a[0] - b[0]).flatMap(([s, samples]) => {
            if (s >= INPUTS && s - INPUTS !== line) return [];
            const found = sampleAt(samples.values, samples.start, samples.step, at, samples.pairs);
            if (!found) return [];
            const ch = view.channels[s];
            const d = s >= INPUTS ? this.host.laneAt(lanes, k) + (found[1] > 0.5 ? LANE_SWING : -LANE_SWING) * lanes.height
                : (found[0] + found[1]) / 2 / ch.perDiv + ch.offset / UNITS_PER_DIV;
            return [{ pen: `var(${this.host.seriesPen(s)})`, name: seriesName(s), value: s >= INPUTS ? { number: `${found[1]}`, unit: "" } : traceWritten(found, ch.perDiv, !!samples.pairs), y: (HY - d) / DY * hgt }];
        });
        const ch = analog === undefined || line !== undefined ? undefined : view.channels[analog];
        return {
            time: timeWritten(at, (t1 - t0) / DX),
            volts: ch && { ...voltsWritten((HY - y / hgt * DY - ch.offset / UNITS_PER_DIV) * ch.perDiv, ch.perDiv), pen: `var(${this.host.seriesPen(analog!)})` },
            rows,
        };
    }

    /** Draws a series; the lowest and the highest value of it in the window. */
    private trace(g: CanvasRenderingContext2D, s: Samples, t0: number, t1: number, w: number, map: (v: number) => number, color: string, width: number, key: number): [number, number] | undefined {
        const per = (t1 - t0) / w / s.step; // samples to a pixel
        if (per > 1) {
            const n = Math.ceil(w);
            if (this.low.length < n) { this.low = new Float32Array(n); this.high = new Float32Array(n); }
            let long = this.extremes.get(key);
            if (!long) this.extremes.set(key, long = new Extremes());
            columns(s, t0, t0 + n * (t1 - t0) / w, n, this.low, this.high, key >= 0 ? long : undefined);
            this.stroke(g, color, [], () => {
                for (let col = 0; col < n; col++) {
                    if (Number.isNaN(this.low[col])) continue;
                    const top = Math.min(map(this.high[col]), map(this.low[col])), bottom = Math.max(map(this.high[col]), map(this.low[col]));
                    g.moveTo(col + 0.5, top);
                    g.lineTo(col + 0.5, Math.max(bottom, top + 1));
                }
            }, width);
            const lows = rangeOf(this.low, 0, n - 1), highs = rangeOf(this.high, 0, n - 1);
            return lows && highs && [lows[0], highs[1]];
        }
        const i0 = Math.max(0, Math.floor((t0 - s.start) / s.step)), i1 = Math.min(s.values.length - 1, Math.ceil((t1 - s.start) / s.step));
        const x = (i: number) => (s.start + i * s.step - t0) / (t1 - t0) * w;
        this.stroke(g, color, [], () => {
            for (let i = i0; i <= i1; i++) i === i0 ? g.moveTo(x(i), map(s.values[i])) : g.lineTo(x(i), map(s.values[i]));
        }, width);
        if (spacingOf(s, t0, t1, w) > DOTS_PX) {
            g.fillStyle = color;
            for (let i = i0; i <= i1; i++) g.fillRect(x(i) - 1.5, map(s.values[i]) - 1.5, 3, 3);
        }
        // the samples within the window; where it lies between two of them, those two
        const from = Math.ceil((t0 - s.start) / s.step - 1e-6), to = Math.floor((t1 - s.start) / s.step + 1e-6);
        return from <= to ? rangeOf(s.values, from, to) : rangeOf(s.values, i0, i1);
    }

    // ------------------------------------------------------------------------------------------- the strip under the screen

    /** The parts on the strip that spans `from` ... `from + span` seconds in `w` pixels. */
    overview(g: CanvasRenderingContext2D, from: number, span: number, w: number, hgt: number): void {
        for (const win of this.windows) {
            const [a, b] = this.band(win.span, from, span, w), color = this.host.color(zoomPen(win.span.n));
            g.globalAlpha = 0.25;
            g.fillStyle = color;
            g.fillRect(a, 0, b - a, hgt);
            g.globalAlpha = 1;
            g.strokeStyle = color;
            g.lineWidth = 1.5;
            g.strokeRect(a + 0.75, 0.75, Math.max(1, b - a - 1.5), hgt - 1.5);
            g.fillStyle = color;
            g.font = "bold 11px system-ui, sans-serif";
            g.textBaseline = "top";
            g.textAlign = "left";
            const off = win.span.to < from ? "‹" : win.span.from > from + span ? "›" : "";
            g.fillText(off === "›" ? `${win.span.n}›` : `${off}${win.span.n}`, Math.min(a + 3, w - 16), 2);
        }
    }

    /** A band on the strip, at least a few pixels wide, at its edge when it lies beyond. */
    private band(s: ZoomSpan, from: number, span: number, w: number): [number, number] {
        const a = (s.from - from) / span * w, b = (s.to - from) / span * w, wide = Math.max(8, b - a);
        const left = Math.min(w - wide, Math.max(0, b - a < 8 ? (a + b - wide) / 2 : a));
        return [left, left + wide];
    }

    /** The window whose band is under `x` pixels of the strip, the narrowest one; undefined: none. */
    overviewHit(x: number, from: number, span: number, w: number): number | undefined {
        let found: Win | undefined, narrowest = Infinity;
        for (const win of this.windows) {
            const [a, b] = this.band(win.span, from, span, w);
            if (x >= a - 4 && x <= b + 4 && b - a < narrowest) { found = win; narrowest = b - a; }
        }
        if (found) this.front(found);
        return found?.span.n;
    }

    startOf(n: number): number | undefined { return this.windows.find(w => w.span.n === n)?.span.from; }

    /** The part of window `n` begins at `from` now. */
    moveTo(n: number, from: number): void {
        const win = this.windows.find(w => w.span.n === n);
        if (!win) return;
        win.used = ++this.touches;
        [win.span.from, win.span.to] = moved(win.span, from, ...this.limits(win.span));
        this.after(win);
    }

    /** As far as a part goes: the record and the screen, and its own width beyond them. */
    private limits(s: ZoomSpan): [number, number] {
        const [x0, x1] = this.host.range(), record = this.host.record(), width = s.to - s.from;
        return [Math.min(x0, record?.[0] ?? x0) - width, Math.max(x1, record?.[1] ?? x1) + width];
    }

    private after(win: Win): void {
        this.placeMarks();
        this.request(win);
        this.host.moved();
        this.changed?.();
    }

    // ------------------------------------------------------------------------------------------- a window and its lines

    private front(w: Win): void {
        w.used = ++this.touches;
        for (const other of this.windows) other.el.style.zIndex = other === w ? "7" : "6";
    }

    private make(span: ZoomSpan): Win {
        const n = span.n, pen = `var(${zoomPen(n)})`;
        const own = (el: HTMLElement) => { el.style.setProperty("--pen", pen); return el; };
        const lines = [own(h("div", { class: "zoom-line", hidden: true })), own(h("div", { class: "zoom-line", hidden: true }))] as [HTMLElement, HTMLElement];
        const band = own(h("div", { class: "zoom-band" }));
        const tags = [named(own(h("div", { class: "zoom-tag move" })), t("Move the zoomed part")),
            named(own(h("div", { class: "zoom-tag width" })), t("Change the width of the zoomed part"))] as [HTMLElement, HTMLElement];
        this.marks.append(band, ...lines, ...tags);

        const info = h("span", { class: "zoom-info" });
        const head = h("header", { class: "zoom-head" }, h("b", { textContent: `${n}` }), info);
        const canvas = h("canvas");
        const said = h("span"), progress = h("progress", { max: 1, hidden: true });
        const read = h("button", { type: "button", class: "key", textContent: t("Read the record memory"), hidden: true });
        const note = h("div", { class: "zoom-note", hidden: true }, said, read, progress);
        const peaks = new Peaks(), cross = new Crosshair((x, y, w, hgt) => this.crossAt(win, x, y, w, hgt));
        const body = h("div", { class: "zoom-body" }, canvas, peaks.el, note, cross.el);
        cross.watch(body);
        const grip = named(h("div", { class: "zoom-grip" }), t("Resize the window"));
        const el = own(h("section", { class: "zoom-window", hidden: !this.visible }, head, body, grip));
        const whole = key("fit", t("The whole part"), () => inside(0.5, 1e-9));
        const win: Win = { span, el, head, info, canvas, note, said, read, progress, lines, band, tags, whole, full: false, asked: false, used: ++this.touches, peaks, cross };

        const inside = (at: number, factor: number) => {
            win.used = ++this.touches;
            [span.a, span.b] = zoomedInside(span.a, span.b, at, factor);
            this.request(win);
            this.changed?.();
        };
        const buttons = [
            key("zoomOut", t("Zoom out"), () => inside(0.5, 0.5)),
            key("zoomIn", t("Zoom in"), () => inside(0.5, 2)),
            whole,
            key("full", t("Full screen"), () => this.setFull(win, !win.full), undefined, "zoom-full"),
            key("close", t("Close"), () => this.remove(win)),
        ];
        head.append(...buttons);
        read.onclick = () => void this.readMemory();

        el.addEventListener("pointerdown", e => { e.stopPropagation(); this.front(win); });
        this.doubleTap(head, () => this.remove(win));
        this.drags(head, e => {
            if (win.popup || win.full || (e.target as HTMLElement).closest("button")) return undefined;
            const r = el.getBoundingClientRect(), dx = e.clientX - r.left, dy = e.clientY - r.top;
            return (x, y) => { span.box.x = (x - dx) / innerWidth; span.box.y = (y - dy) / innerHeight; this.place(win); this.changed?.(); };
        });
        this.drags(grip, e => {
            const r = el.getBoundingClientRect(), dx = e.clientX - r.right, dy = e.clientY - r.bottom;
            return (x, y) => {
                span.box.width = (x - dx - r.left) / innerWidth;
                span.box.height = (y - dy - r.top) / innerHeight;
                this.place(win);
                this.changed?.();
            };
        });
        this.insideGestures(win, inside);
        this.tagGestures(win);

        this.windows.push(win);
        this.windows.sort((a, b) => a.span.n - b.span.n);
        if (!this.desktop) {
            document.body.append(el);
            this.place(win);
            win.resize = new ResizeObserver(() => this.request(win));
            win.resize.observe(body);
            this.front(win);
        }
        return win;
    }

    /** The window where its box says, within the page. */
    private place(win: Win): void {
        const box = win.span.box, vw = innerWidth, vh = innerHeight;
        const width = Math.min(vw - 4, Math.max(LEAST_W, box.width * vw)), height = Math.min(vh - 4, Math.max(LEAST_H, box.height * vh));
        const x = Math.min(vw - width, Math.max(0, box.x * vw)), y = Math.min(vh - height, Math.max(0, box.y * vh));
        box.width = width / vw;
        box.height = height / vh;
        box.x = x / vw;
        box.y = y / vh;
        Object.assign(win.el.style, { left: `${x}px`, top: `${y}px`, width: `${width}px`, height: `${height}px` });
    }

    /** A drag of one pointer on `el`: `start` says what the moves do, undefined: nothing. */
    private drags(el: HTMLElement, start: (e: PointerEvent) => ((x: number, y: number) => void) | undefined): void {
        let act: ((x: number, y: number) => void) | undefined;
        el.addEventListener("pointerdown", e => {
            act = start(e);
            if (!act) return;
            e.preventDefault();
            el.setPointerCapture(e.pointerId);
        });
        el.addEventListener("pointermove", e => act?.(e.clientX, e.clientY));
        const end = () => { act = undefined; };
        el.addEventListener("pointerup", end);
        el.addEventListener("pointercancel", end);
    }

    /** Two taps, or two clicks, on `el` that move nothing; its keys are not it. `once` may take a first one for itself
        ( true ). */
    private doubleTap(el: HTMLElement, act: () => void, once?: () => boolean): void {
        let down: { x: number; y: number; at: number } | undefined, tapped: { x: number; y: number; at: number } | undefined;
        el.addEventListener("pointerdown", e => { down = (e.target as HTMLElement).closest("button") ? undefined : { x: e.clientX, y: e.clientY, at: e.timeStamp }; });
        el.addEventListener("pointerup", e => {
            const d = down;
            down = undefined;
            if (!d || Math.hypot(e.clientX - d.x, e.clientY - d.y) > STILL || e.timeStamp - d.at > AGAIN_MS) { tapped = undefined; return; }
            if (tapped && e.timeStamp - tapped.at < AGAIN_MS && Math.hypot(e.clientX - tapped.x, e.clientY - tapped.y) < AGAIN_PX) {
                tapped = undefined;
                act();
            } else tapped = once?.() ? undefined : { x: e.clientX, y: e.clientY, at: e.timeStamp };
        });
    }

    /** Inside a window: the wheel and two fingers magnify around them, a drag moves, two taps close the window. */
    private insideGestures(win: Win, inside: (at: number, factor: number) => void): void {
        const c = win.canvas, span = win.span;
        const pointers = new Map<number, number>();
        let apart = 0, last = 0, tap: { at: number; x: number } | undefined, moved = 0;
        const share = (clientX: number) => { const r = c.getBoundingClientRect(); return Math.min(1, Math.max(0, (clientX - r.left) / r.width)); };
        c.addEventListener("wheel", e => {
            e.preventDefault();
            e.stopPropagation();
            inside(share(e.clientX), Math.pow(1.0015, -(e.deltaY || e.deltaX) * (e.deltaMode === 1 ? 33 : 1)));
        }, { passive: false });
        c.addEventListener("pointerdown", e => {
            e.preventDefault();
            c.setPointerCapture(e.pointerId);
            pointers.set(e.pointerId, e.clientX);
            last = e.clientX;
            moved = 0;
            if (pointers.size === 2) { const [a, b] = [...pointers.values()]; apart = Math.abs(a - b); }
        });
        c.addEventListener("pointermove", e => {
            if (!pointers.has(e.pointerId)) return;
            pointers.set(e.pointerId, e.clientX);
            if (pointers.size === 2) {
                const [a, b] = [...pointers.values()], now = Math.max(20, Math.abs(a - b));
                if (apart) inside(share((a + b) / 2), now / Math.max(20, apart));
                apart = now;
                moved = 100;
                return;
            }
            const by = (last - e.clientX) / c.clientWidth;
            moved += Math.abs(last - e.clientX);
            last = e.clientX;
            if (span.b - span.a < 1) {
                [span.a, span.b] = pannedInside(span.a, span.b, by);
                this.request(win);
                this.changed?.();
            }
        });
        const up = (e: PointerEvent) => {
            pointers.delete(e.pointerId);
            apart = 0;
            if (pointers.size) return;
            if (e.type !== "pointerup" || moved > STILL) { tap = undefined; return; }
            if (tap && e.timeStamp - tap.at < AGAIN_MS && Math.abs(e.clientX - tap.x) < AGAIN_PX) { tap = undefined; this.remove(win); }
            else tap = { at: e.timeStamp, x: e.clientX };
        };
        c.addEventListener("pointerup", up);
        c.addEventListener("pointercancel", up);
        c.addEventListener("dblclick", e => e.stopPropagation());
    }

    /** The left tag moves the part, the right one changes its width; a tag pinned at an edge brings its line to the
        finger. */
    private tagGestures(win: Win): void {
        const span = win.span;
        for (const tag of win.tags) this.doubleTap(tag, () => this.remove(win), () => {
            if (!this.desktop || win.popup) return false;
            this.openOne(win);
            this.draw();
            return true;
        });
        win.tags.forEach((tag, which) => this.drags(tag, e => {
            e.stopPropagation();
            this.front(win);
            const time = (clientX: number) => {
                const r = this.marks.getBoundingClientRect(), [x0, x1] = this.host.range();
                // the layer as laid out: a magnified page does not move the times
                return x0 + (clientX - r.left) / r.width * (x1 - x0);
            };
            const edge = which ? span.to : span.from, [x0, x1] = this.host.range();
            const grab = edge >= x0 && edge <= x1 ? time(e.clientX) - edge : 0;
            const x0px = e.clientX;
            let dragging = false;
            return x => {
                // a tap is not a drag: a line pinned at the edge stays where it is till the finger goes
                if (!dragging && Math.abs(x - x0px) <= STILL) return;
                dragging = true;
                const [r0, r1] = this.host.range(), width = r1 - r0, at = time(x) - grab;
                if (which) [span.from, span.to] = resized(span, at, width * LEAST_PART, width * 20);
                else [span.from, span.to] = moved(span, at, ...this.limits(span));
                this.after(win);
            };
        }));
    }

    private async readMemory(): Promise<void> {
        const memory = this.memory?.();
        if (!memory || this.reading !== undefined) return;
        this.reading = 0;
        this.draw();
        try {
            await memory.read(share => { this.reading = share; this.draw(); });
        } catch (e) {
            this.failed?.(e as Error);
        }
        this.reading = undefined;
        this.draw();
    }
}

/** Where a new window stands: low over the screen, away from the parts near its top, one beside the next, above the
    strip and the badges; on a narrow page two one under the other, and the next ones a header lower each. */
function boxFor(n: number): Box {
    const vw = innerWidth, vh = innerHeight, narrow = vw < 700;
    const width = narrow ? vw - 16 : Math.min(440, Math.max(300, vw * 0.3)), height = narrow ? Math.min(180, vh * 0.2) : Math.min(260, vh * 0.3);
    const across = narrow ? 2 : Math.max(1, Math.floor((vw * 0.66) / (width + 10)));
    const col = (n - 1) % across, row = Math.floor((n - 1) / across);
    const x = narrow ? 8 : 40 + col * (width + 10);
    const y = narrow ? vh * 0.28 + col * (height + 4) + row * 36 : vh - height - 170 - row * (height + 10);
    return { x: x / vw, y: Math.max(48, y) / vh, width: width / vw, height: height / vh };
}

/** The top of a new window in the page, a share of its height: its own place where that hides neither the spot of the
    tap ( `tapY`, on the page ) nor another window, else above or below the one or the other - what hides least. */
function clearOf(box: Box, others: Box[], tapY: number | undefined): number {
    const vh = innerHeight, height = box.height * vh, clear = 40, gap = 4;
    const hidden = (y: number) => others.reduce((sum, o) => sum
        + Math.max(0, Math.min(box.x + box.width, o.x + o.width) - Math.max(box.x, o.x))
        * Math.max(0, Math.min(y + height, (o.y + o.height) * vh) - Math.max(y, o.y * vh)),
        tapY !== undefined && tapY > y - clear && tapY < y + height + clear ? vh : 0); // the tap weighs more than any window
    const tries = [box.y * vh, ...tapY === undefined ? [] : [tapY + clear, tapY - height - clear],
        ...others.flatMap(o => [(o.y + o.height) * vh + gap, o.y * vh - height - gap])]
        .map(y => Math.max(48, Math.min(vh - height - gap, y)));
    return tries.reduce((best, y) => hidden(y) < hidden(best) ? y : best) / vh;
}

/** false: the window shows a page of another origin - a page opened from a file does not get back into a window of its
    own that was loaded anew - and nothing but close() may be asked of it. */
function reachable(p: Window): boolean {
    try { return !!p.document; } catch { return false; }
}

/** Where a new window of the browser stands on the desktop: along the right side of this one, each a step lower. */
function deskBoxFor(n: number): Box {
    const width = 480, height = 300;
    const x = window.screenX + Math.max(0, window.outerWidth - width - 40 - (n - 1) * 36), y = window.screenY + 90 + (n - 1) * 44;
    return { x: x / screen.availWidth, y: y / screen.availHeight, width: width / screen.availWidth, height: height / screen.availHeight };
}
