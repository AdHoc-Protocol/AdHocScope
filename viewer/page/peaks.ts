// The marks of the highest and the lowest value of what is seen, at the right edge of the screen and of a zoom window: a
// short tick at the level and a pill with the voltage, in the colour of the input. A signal that is flat has none where
// the voltmeter writes its value in big digits; where the reader does not want those, one pill tells it. A level that is off the screen keeps its pill at the top or the bottom, with an arrow.

import { Held, flat, stacked, written } from "../core/marks.ts";
import { h, si } from "./ui";

const HEIGHT = 16, ROOM = HEIGHT + 2;

/** What is seen of one input. */
export interface Seen {
    input: number;
    /** A CSS colour. */
    pen: string;
    low: number; high: number; // volts
    step: number;              // volts a code of the converter
    perDiv: number;            // volts a division
    /** Pixels from the top at which `volts` stands, on the screen or off it. */
    y(volts: number): number;
}

/** Whether a flat signal of `input` is told by a pill here: the voltmeter says. */
export const flatTags = { of: (_input: number): boolean => false };

interface Mark { pill: HTMLElement; tick: HTMLElement; held: Held; steady?: number }

export class Peaks {
    readonly el = h("div", { class: "peaks" });
    private readonly marks = new Map<number, Mark>(); // by input × 2, + 1 for the lowest
    private view = "";
    private again: number | undefined;

    /** `seen` - the inputs with what is seen of them; `height` of the area; `blocked` - stretches of the column where
        something else stands; `live` - captures follow; `view` - what the window on the record and the scales are:
        another one starts the marks anew. */
    show(seen: readonly Seen[], height: number, blocked: readonly (readonly [number, number])[], live: boolean, view: string): void {
        if (view !== this.view) { this.view = view; this.clear(); }
        clearTimeout(this.again);
        const now = performance.now(), shown: { mark: Mark; key: number; at: number; text: string }[] = [];
        let waits = false;
        for (const s of seen) {
            const level = flat(s.low, s.high, s.step, s.perDiv);
            if (level && !flatTags.of(s.input)) continue;
            const band = Math.max(3 * s.step, 0.1 * s.perDiv);
            for (const top of level ? [true] : [true, false]) {
                const key = s.input * 2 + +!top, value = level ? (s.low + s.high) / 2 : top ? s.high : s.low;
                let mark = this.marks.get(key);
                if (!mark) {
                    mark = { pill: h("div", { class: "peak" }), tick: h("div", { class: "peak-tick" }), held: new Held(top) };
                    this.marks.set(key, mark);
                    this.el.append(mark.tick, mark.pill);
                }
                // a steady level is not an extreme to be held: it moves what is written once it has left the noise behind
                if (!level) mark.steady = undefined;
                else if (mark.steady === undefined || Math.abs(value - mark.steady) > 1.5 * s.step) mark.steady = value;
                const told = mark.steady ?? mark.held.see(value, band, now, live), at = s.y(told), off = at < -0.5 ? "▲ " : at > height + 0.5 ? "▼ " : "";
                waits ||= !level && live && mark.held.waits(value, band);
                // two places of volts tell no millivolts apart
                const text = off + (s.high - s.low < 0.05 ? si(told, "V", 3) : written(told, s.step));
                mark.pill.style.setProperty("--pen", s.pen);
                mark.tick.style.setProperty("--pen", s.pen);
                mark.tick.hidden = !!off;
                mark.tick.style.top = `${at}px`;
                shown.push({ mark, key, at: Math.min(height, Math.max(0, at)), text });
            }
        }
        for (const [key, mark] of this.marks)
            if (!shown.some(s => s.key === key)) {
                mark.pill.remove();
                mark.tick.remove();
                this.marks.delete(key);
            }
        const places = stacked(shown.map(s => s.at), ROOM, 0, height, blocked);
        shown.forEach((s, i) => {
            s.mark.pill.style.top = `${places[i]}px`;
            if (s.mark.pill.textContent !== s.text) s.mark.pill.textContent = s.text;
        });
        // no capture may come to let a mark draw back
        if (waits) this.again = window.setTimeout(() => this.show(seen, height, blocked, live, view), 250);
    }

    clear(): void {
        clearTimeout(this.again);
        this.marks.clear();
        this.el.replaceChildren();
    }
}
