// The math trace and the XY view, what of them is pure: an expression over the inputs - those of the analyses
// ( analysis/source.ts ) - worked out of a capture, and the scale that makes it readable. No DOM.

import { source, type Source } from "./analysis/source.ts";
import { Failure, lineOf } from "./analysis/search-text.ts";
import type { Input } from "./analysis/types.ts";

/** What an expression gives of a capture. */
export interface Worked { v: Float32Array; rate_hz: number; start_s: number; unit: string }

/** The inputs an expression starts with: one, or the two around its - + *. */
export function operands(expression: string): string[] {
    const head = expression.trim().split("/")[0];
    for (let i = Math.min(1, head.length); i < head.length; i++)
        if ("-+*".includes(head[i])) return [head.slice(0, i), head.slice(i + 1)];
    return [head];
}

/** The number of an analog input by its name, from 0: "ch1" → 0; no such name - undefined. */
export const inputNumber = (name: string): number | undefined => /^ch\d+$/i.test(name) ? Number(name.slice(2)) - 1 : undefined;

/** `expression` over the inputs of a capture; throws with the words that say why it cannot. */
export function work(expression: string, inputs: readonly Input[]): Worked {
    // here an input is named by its own number: one that is not taken must not become the next one that is
    for (const name of operands(expression))
        if (inputNumber(name) !== undefined && !inputs.some(i => i.name === name.toLowerCase()))
            throw new Failure(`no ${name} in this capture`, "it has: " + inputs.map(i => i.name).join(" "));
    const made = source(expression, inputs) as Source;
    return { v: made.volts ?? lineOf(made).v, rate_hz: made.rate_hz, start_s: made.start_s, unit: made.unit ?? "V" };
}

// ------------------------------------------------------------------------------------------------ scales

/** Rung `k` of the ladder 1-2-5: 0 → 1, 1 → 2, 2 → 5, 3 → 10, -1 → 0.5. */
export const rung = (k: number): number => {
    const decade = Math.floor(k / 3), one = [1, 2, 5][k - 3 * decade];
    return decade < 0 ? one / 10 ** -decade : one * 10 ** decade;
};
/** The first rung at or above `x`, a positive number. */
export function rungAbove(x: number): number {
    let k = Math.floor(3 * Math.log10(x)) - 2;
    while (rung(k) < x * 0.999999) k++;
    return k;
}

/** How a worked out trace is drawn: its units a division, and where its zero stands, divisions from the middle. */
export interface Scale { perDiv: number; zero: number }

export function extremes(v: ArrayLike<number>): [low: number, high: number] {
    let low = Infinity, high = -Infinity;
    for (let i = 0; i < v.length; i++) { const x = v[i]; if (x < low) low = x; if (x > high) high = x; }
    return low <= high ? [low, high] : [0, 0];
}

/** The scale of a trace from `min` to `max` over a screen `rows` divisions high: it takes up to half of them, in the
    middle. `floor` - a span under it is not magnified: a difference of equal signals stays flat. */
export function fitScale(min: number, max: number, floor = 0, rows = 8): Scale {
    const mid = (min + max) / 2;
    let span = Math.max(max - min, floor, Math.abs(mid) * 0.02);
    if (!(span > 0)) span = rows / 2; // nothing but zero: one a division
    const perDiv = rung(rungAbove(span / (rows / 2)));
    return { perDiv, zero: Math.round(-mid / perDiv) || 0 };
}

/** The scale of `was` while the trace stays on the screen and is not too small in it, else a new one: captures that
    come do not make the trace jump. */
export function keptScale(was: Scale | undefined, min: number, max: number, floor = 0, rows = 8): Scale {
    const next = fitScale(min, max, floor, rows);
    if (!was || was.perDiv > next.perDiv * 2.5) return next;
    const low = was.zero + min / was.perDiv, high = was.zero + max / was.perDiv;
    return low >= -rows / 2 && high <= rows / 2 ? was : next;
}

// ------------------------------------------------------------------------------------------------ the delayed self

/** `v` as it was `by` samples before: against `v` itself it draws the loop of the signal. The first `by` samples have
    no past: they are no numbers, and nothing is drawn of them. */
export function delayed(v: ArrayLike<number>, by: number): Float32Array {
    const out = new Float32Array(v.length);
    for (let i = 0; i < v.length; i++) out[i] = i < by ? NaN : v[i - by];
    return out;
}
