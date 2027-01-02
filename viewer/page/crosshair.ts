// The crosshair of a mouse or a pen over traces: dashed lines through the pointer, the voltage there as a tag at the left
// edge and the time as a tag at the bottom, a box beside the pointer with both and the value of every trace at that time,
// and a dot on each. It lies on a layer of its own - captures redraw nothing for it - and takes no events: a drag goes
// through it, and it is gone while a button is down. A finger has its own gestures and gets none.

import { beside, type Written } from "../core/marks.ts";
import { h } from "./ui";

/** A trace at the time of the pointer; `y` - pixels from the top where its dot stands, none without it. */
export interface CrossRow { pen: string; name: string; value: Written; y?: number }

export interface CrossTold {
    time: Written;
    /** The voltage at the height of the pointer, on the scale of one input; none over the lanes of the lines. */
    volts?: Written & { pen: string };
    rows: CrossRow[];
}

/** Under a pointer that rests the written values change no oftener than this, ms: faster ones are not read. The dots
    stay on their traces with every capture. */
const WRITE_MS = 120;

export class Crosshair {
    private readonly upright = h("div", { class: "cross-line upright" });
    private readonly level = h("div", { class: "cross-line level" });
    private readonly volts = h("div", { class: "cross-tag volts" });
    private readonly time = h("div", { class: "cross-tag time" });
    private readonly box = h("div", { class: "cross-box" });
    private readonly dots = h("div", { class: "cross-dots" });
    readonly el = h("div", { class: "cross", hidden: true }, this.upright, this.level, this.dots, this.volts, this.time, this.box);
    /** Where the pointer is, on the glass; undefined: it is not over the traces. */
    private at: { x: number; y: number } | undefined;
    private written = 0;
    private again: number | undefined;
    private readonly read: (x: number, y: number, w: number, h: number) => CrossTold | undefined;

    /** `read` - what is at `x`, `y` of an area of `w` × `h` pixels; undefined: nothing is. */
    constructor(read: (x: number, y: number, w: number, h: number) => CrossTold | undefined) { this.read = read; }

    /** Follows the pointer over `surface`, which `el` covers. */
    watch(surface: HTMLElement): void {
        const follow = (e: PointerEvent) => {
            if (e.pointerType === "touch" || e.buttons) return this.leave();
            this.at = { x: e.clientX, y: e.clientY };
            this.paint(true);
        };
        surface.addEventListener("pointermove", follow);
        surface.addEventListener("pointerup", follow);
        surface.addEventListener("pointerdown", () => this.leave());
        surface.addEventListener("pointerleave", () => this.leave());
    }

    /** The traces are others now. */
    refresh(): void {
        if (!this.at) return;
        const wait = this.written + WRITE_MS - performance.now();
        this.paint(wait <= 0);
        // no capture may follow to write what this one holds
        if (wait > 0 && this.again === undefined) this.again = window.setTimeout(() => { this.again = undefined; this.paint(true); }, wait);
    }

    private leave(): void {
        this.at = undefined;
        this.el.hidden = true;
    }

    /** `write`: the values too, not the dots alone. */
    private paint(write: boolean): void {
        const at = this.at;
        if (!at) return;
        const shown = !this.el.hidden;
        write ||= !shown;
        this.el.hidden = false;
        const r = this.el.getBoundingClientRect(), w = this.el.offsetWidth, hgt = this.el.offsetHeight;
        const x = (at.x - r.left) * w / r.width, y = (at.y - r.top) * hgt / r.height;
        const told = x >= 0 && x <= w && y >= 0 && y <= hgt ? this.read(x, y, w, hgt) : undefined;
        if (!told) { this.el.hidden = true; return; }
        this.placeDots(told.rows, x, hgt);
        if (!write) return;
        this.written = performance.now();
        this.upright.style.left = `${x}px`;
        this.level.style.top = `${y}px`;
        const whole = (v: Written) => v.unit ? `${v.number} ${v.unit}` : v.number;
        this.volts.hidden = !told.volts;
        if (told.volts) {
            this.volts.textContent = whole(told.volts);
            this.volts.style.setProperty("--pen", told.volts.pen);
            this.volts.style.top = `${Math.min(hgt - this.volts.offsetHeight, Math.max(0, y - this.volts.offsetHeight / 2))}px`;
        }
        this.time.textContent = whole(told.time);
        this.time.style.left = `${Math.min(w - this.time.offsetWidth, Math.max(0, x - this.time.offsetWidth / 2))}px`;

        const cell = (cls: string, text: string, pen?: string) => {
            const el = h("span", { class: cls, textContent: text });
            if (pen) el.style.setProperty("--pen", pen);
            return el;
        };
        // the number ends at one place in every line and the unit begins at one: see core/marks.ts, Written
        const line = (v: Written) => [cell("number", v.number), cell("unit", v.unit)];
        this.box.replaceChildren(cell("what", "t"), ...line(told.time),
            ...told.volts ? [cell("what", "V"), ...line(told.volts)] : [],
            ...told.rows.flatMap(row => [cell("name", row.name, row.pen), ...line(row.value)]));
        const [left, top] = beside(x, y, this.box.offsetWidth, this.box.offsetHeight, w, hgt);
        this.box.style.left = `${left}px`;
        this.box.style.top = `${top}px`;
    }

    private placeDots(rows: readonly CrossRow[], x: number, hgt: number): void {
        while (this.dots.childElementCount > rows.length) this.dots.lastElementChild!.remove();
        while (this.dots.childElementCount < rows.length) this.dots.append(h("i", { class: "cross-dot" }));
        rows.forEach((row, i) => {
            const dot = this.dots.children[i] as HTMLElement;
            dot.hidden = row.y === undefined || row.y < 0 || row.y > hgt;
            dot.style.left = `${x}px`;
            dot.style.top = `${row.y ?? 0}px`;
            dot.style.setProperty("--pen", row.pen);
        });
    }
}
