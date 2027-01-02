// The voltmeter: a steady voltage on a DC input, in digits that are read from across the room, over the trace. They may
// be in the way of another input's signal, so an input can be told by the small pill of the marks instead.

import { isAC, perDiv, profile, UNITS_PER_DIV, type ChannelSettings } from "../core/panel.ts";
import type { Trace } from "../core/dsp.ts";
import { seriesPen } from "./screen.ts";
import { flatTags } from "./peaks.ts";
import { written } from "../core/marks.ts";
import { h, t } from "./ui.ts";
import { load, save } from "../core/kept.ts";
import Viewer from "../../common/typescript/protocol/Viewer/gen/Viewer";

const Kept = Viewer.Viewer_.KeptVoltmeter; // how the digits look is the reader's own, on every instrument
const NO_COLOR = 0x100_0000;
const STEADY_MS = 400;  // a level of one capture may be a piece of a slow signal
const WRITE_MS = 250;   // digits that change faster are not read
const UP_DOWN_MARGIN = 0.1; // divisions: the dead zone around the centre line that keeps the block from flipping

// The inputs that are told by a pill. Kept by itself, not with the other settings: a new field there changes the format
// of the settings and data files, and the files saved so far would no longer open.
const TAGGED = "adhocscope-steady-tags";
function keptTags(): number[] {
    try { return [...JSON.parse(localStorage.getItem(TAGGED) ?? "[]")].filter(n => typeof n === "number"); }
    catch { return []; } // no storage here, or not what was written
}

/** An input of a capture that is on the screen. */
export interface Probed { input: number; name: string; trace: Trace; channel: ChannelSettings }

interface State {
    since: number | undefined; misses: number; sum: number; count: number; shown: number; beyond: number; up: boolean; step: number;
    printed: number | undefined; // what is written, held back from the small drift of `shown` by `hysteresis`
}

/** The span `written` rounds to, at this `step`: matches its own `toFixed` choice. */
const resolutionOf = (step: number): number => step > 0.5 ? 1 : step > 0.05 ? 0.1 : 0.01;

/** The mean of a steady trace; undefined: it moves. `beyond`: it stands at an end of the window, the signal is past it. */
function level({ volts, low, high, step }: Trace): { mean: number; beyond: number } | undefined {
    const n = volts.length;
    if (!n) return undefined;
    let sum = 0;
    for (let i = 0; i < n; i++) sum += volts[i];
    const mean = sum / n;
    const beyond = mean >= high - 8 * step ? 1 : low < -8 * step && mean <= low + 8 * step ? -1 : 0;
    const tolerance = Math.max(2 * step, 0.025 * Math.abs(mean), 0.025);
    let out = 0;
    for (let i = 0; i < n; i++) if (Math.abs(volts[i] - mean) > tolerance) out++;
    return out <= n / 100 ? { mean, beyond } : undefined;
}

export class Voltmeter {
    readonly el = h("div", { class: "voltmeter", hidden: true });
    private readonly states = new Map<number, State>();
    private written = 0; // when the digits were last written
    private on = true;
    private width = 90;  // of the screen, percent
    private color = "";  // empty: of the input
    private readonly tagged = new Set(keptTags());

    private readonly toggle = h("input", { type: "checkbox", onchange: () => { this.on = this.toggle.checked; this.changed(); } });
    private readonly size = h("input", { type: "range", min: "20", max: "100", step: "5", oninput: () => { this.width = +this.size.value; this.changed(); } });
    private readonly own = h("input", { type: "checkbox", onchange: () => { this.color = this.own.checked ? this.picker.value : ""; this.changed(); } });
    private readonly picker = h("input", { type: "color", value: "#35ff6a", oninput: () => { this.own.checked = true; this.color = this.picker.value; this.changed(); } });
    readonly content: Node[] = [
        h("label", { class: "check" }, this.toggle, h("span", { textContent: t("Big digits on a steady DC voltage") })),
        h("label", { class: "check" }, h("span", { textContent: t("Digit size") }), this.size),
        h("label", { class: "check" }, this.own, h("span", { textContent: t("Own color") }), this.picker),
    ];

    private readonly host: HTMLElement;
    private readonly fit: (input: number) => void;

    private readonly told: () => void;

    /** `host` - the screen the digits lie over; `fit` - finds the range of an input; `told` - what is written by the
        digits and what by pills is chosen anew. */
    constructor(host: HTMLElement, fit: (input: number) => void, told: () => void) {
        this.told = told;
        flatTags.of = input => !this.on || this.tagged.has(input);
        this.host = host;
        this.fit = fit;
        new ResizeObserver(() => this.draw()).observe(host);
        const was = load("Voltmeter");
        if (was !== undefined) {
            this.on = Kept.get.on(was);
            this.width = Kept.get.width(was);
            this.color = Kept.hasValue.color(was) ? `#${Kept.get.color(was).toString(16).padStart(6, "0")}` : "";
        }
        this.toggle.checked = this.on;
        this.size.value = String(this.width);
        this.own.checked = !!this.color;
        if (this.color) this.picker.value = this.color;
    }

    private changed(): void {
        save("Voltmeter", Kept.New.of(this.on, this.width, this.color ? parseInt(this.color.slice(1), 16) : NO_COLOR));
        this.draw();
        this.told();
    }

    /** Whether the digits are on at all. */
    get enabled(): boolean { return this.on; }
    /** Whether a steady voltage of `input` is written big. */
    big(input: number): boolean { return !this.tagged.has(input); }
    setBig(input: number, big: boolean): void {
        if (big) this.tagged.delete(input); else this.tagged.add(input);
        try { localStorage.setItem(TAGGED, JSON.stringify([...this.tagged])); } catch { /* kept for this visit only */ }
        this.draw();
        this.told();
    }

    /** The inputs of a capture that got onto the screen; `still`: no other one follows it. */
    see(inputs: readonly Probed[], still: boolean): void {
        const now = performance.now();
        const seen = new Set<number>();
        for (const p of inputs) {
            const coupling = profile.couplings[p.channel.coupling];
            if (isAC(p.channel) || coupling !== undefined && coupling !== "DC") continue;
            seen.add(p.input);
            let s = this.states.get(p.input);
            if (!s) this.states.set(p.input, s = { since: undefined, misses: 0, sum: 0, count: 0, shown: 0, beyond: 0, up: false, step: 0, printed: undefined });
            const l = level(p.trace);
            if (!l) {
                if (still || ++s.misses >= 2) { s.since = undefined; s.sum = s.count = 0; s.printed = undefined; }
                continue;
            }
            // another level, not the noise of this one: the average starts anew, and is written as soon as it is read
            if (s.count && Math.abs(l.mean - s.sum / s.count) > Math.max(2 * p.trace.step, 0.02 * Math.abs(l.mean), 0.02)) { s.sum = s.count = 0; s.printed = undefined; }
            s.misses = 0;
            s.since ??= still ? now - STEADY_MS : now;
            s.sum += l.mean;
            s.count++;
            s.beyond = l.beyond;
            // clear of the trace, above it or below it - held back the same way: near 0 V centre, noise alone must
            // not flip which half of the screen the digits sit in and jump the whole block up and down
            const divPos = l.mean / perDiv(p.channel) + p.channel.offset / UNITS_PER_DIV;
            if (divPos > UP_DOWN_MARGIN) s.up = true;
            else if (divPos < -UP_DOWN_MARGIN) s.up = false;
            s.step = p.trace.step;
            s.shown = s.sum / s.count;
            // a steady level still wobbles by a code or two of noise: what is written moves only once that wobble is
            // plainly behind, three quarters of the digit written - short of that, the last digit would flicker for nothing
            if (s.printed === undefined || Math.abs(s.shown - s.printed) > resolutionOf(s.step) * 0.75) s.printed = s.shown;
        }
        for (const input of [...this.states.keys()]) if (!seen.has(input)) this.states.delete(input);
        this.names = new Map(inputs.map(p => [p.input, p.name]));
        if (!still && now - this.written < WRITE_MS) return;
        this.written = now;
        this.draw();
        for (const s of this.states.values()) if (s.count > 1) { s.sum /= s.count; s.count = 1; } // the next digits are of what comes now
    }

    private names = new Map<number, string>();

    clear(): void {
        this.states.clear();
        this.el.hidden = true;
    }

    private draw(): void {
        const now = performance.now();
        const steady = [...this.states].filter(([input, s]) => !this.tagged.has(input) && s.since !== undefined && now - s.since >= STEADY_MS).sort((a, b) => a[0] - b[0]);
        this.el.hidden = !this.on || !steady.length;
        if (this.el.hidden) return;
        const rows = steady.map(([input, s]) => {
            const color = this.color || `var(${seriesPen(input)})`;
            const name = steady.length > 1 ? [h("small", { textContent: this.names.get(input) ?? "" })] : [];
            const row = s.beyond
                ? h("button", { type: "button", class: "beyond", onclick: () => this.fit(input) },
                    h("b", { textContent: s.beyond > 0 ? "▲" : "▼" }), h("span", { textContent: t("Out of range: tap to fit") }))
                : h("div", {}, ...name, h("b", { textContent: written(s.printed ?? s.shown, s.step) }));
            row.style.color = color;
            return row;
        });
        this.el.style.top = steady[0][1].up ? "72%" : "28%"; // clear of the trace
        this.el.replaceChildren(...rows);
        // the widest row takes the share of the screen that is asked for, as far as the height of the screen allows
        this.el.style.fontSize = "100px";
        const widest = Math.max(...rows.map(row => row.offsetWidth));
        if (widest) this.el.style.fontSize = `${100 * Math.min(this.host.clientWidth * this.width / 100 / widest, this.host.clientHeight * 0.5 / this.el.offsetHeight)}px`;
    }
}
