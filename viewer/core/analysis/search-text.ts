// Numbers as adhocscope prints and takes them ( common/csharp/Units.cs ), its error, and an input as a line of volts:
// what the expressions of a source need ( source.ts ). Pure.

import type { Input } from "./types.ts";

/** What happened, and what to do next. */
export class Failure extends Error {
    constructor(message: string, hint?: string) { super(hint === undefined ? message : `${message}\n  -> ${hint}`); }
}

// ------------------------------------------------------------------------------------------------ numbers

/** To the nearest whole number, halves to the even one. */
export function even(x: number): number {
    const r = Math.round(x);
    return r - x === 0.5 && r % 2 !== 0 ? r - 1 : r;
}

/** `x` with at most `decimals` places, of 15 significant digits, halves away from zero. */
function custom(x: number, decimals: number, trim: boolean): string {
    const [mantissa, exponent] = Math.abs(x).toExponential(14).split("e");
    const digits = mantissa.replace(".", ""), keep = Number(exponent) + 1 + decimals;
    let whole: string;
    if (keep < 0) whole = "0";
    else if (keep >= digits.length) whole = digits + "0".repeat(keep - digits.length);
    else whole = String(BigInt(digits.slice(0, keep) || "0") + (digits[keep] >= "5" ? 1n : 0n));
    const zero = [...whole].every(c => c === "0");
    whole = whole.padStart(decimals + 1, "0");
    let head = whole.slice(0, whole.length - decimals), tail = whole.slice(whole.length - decimals);
    head = String(BigInt(head));
    if (trim) { let end = tail.length; while (end > 0 && tail[end - 1] === "0") end--; tail = tail.slice(0, end); }
    return `${x < 0 && !zero ? "-" : ""}${head}${tail ? "." + tail : ""}`;
}

const PREFIXES: readonly [number, string][] = [[1e6, "M"], [1e3, "k"], [1, ""], [1e-3, "m"], [1e-6, "u"], [1e-9, "n"]];

function significant(x: number, digits: number): string {
    if (x === 0) return "0";
    const scale = Number(`1e${Math.floor(Math.log10(Math.abs(x))) + 1 - digits}`);
    return custom(even(x / scale) * scale, 9, true);
}

/** 1000, "Hz" gives "1kHz"; 0.00012, "s" gives "120us". */
export function si(x: number, unit: string, digits = 4): string {
    if (!Number.isFinite(x)) return "?";
    if (x === 0) return "0" + unit;
    const a = Math.abs(x);
    let p = 0;
    while (p < PREFIXES.length - 1 && a < PREFIXES[p][0] * 0.9999999) p++;
    if (p > 0 && Math.abs(Number(significant(x / PREFIXES[p][0], digits))) >= 1000) p--;
    return significant(x / PREFIXES[p][0], digits) + PREFIXES[p][1] + unit;
}

const SUFFIXES: Record<"f" | "s" | "v" | "n", Record<string, number>> = {
    f: { "": 1, hz: 1, k: 1e3, khz: 1e3, m: 1e6, mhz: 1e6, meg: 1e6 },
    s: { "": 1, s: 1, ms: 1e-3, us: 1e-6, ns: 1e-9 },
    v: { "": 1, v: 1, mv: 1e-3 },
    n: { "": 1, k: 1e3, m: 1e6 },
};

/** A typed value, "2.5k" gives 2500. Kind: f frequency, s time, v volts, n number. */
export function parse(text: string, kind: keyof typeof SUFFIXES, name: string): number {
    const t = text.trim();
    let end = t.length;
    while (end > 0 && (/\p{L}/u.test(t[end - 1]) || t[end - 1] === "%")) end--;
    const scale = SUFFIXES[kind][t.slice(end).toLowerCase()], head = t.slice(0, end).trim();
    const number = head === "" || /^[+-]?0[xbo]/i.test(head) ? NaN : Number(head);
    if (scale !== undefined && !Number.isNaN(number)) return number * scale;
    throw new Failure(`bad value ${name}=${text}`, "expected a number with one of: " + Object.keys(SUFFIXES[kind]).filter(k => k).join(" "));
}

// ------------------------------------------------------------------------------------------------ a line of samples

/** An input as an analysis reads it: volts, whatever it was. */
export interface Line {
    name: string;
    of: string;                   // the input of the capture its places are on
    v: Float32Array;
    rate: number;
    trigger: number;              // the sample of the trigger point
    low?: number; high?: number;  // the ends of the range of the input, volts
}

const HIGH = Math.fround(3.3);

export function lineOf(input: Input & { of?: string; low_v?: number; high_v?: number }): Line {
    let v = input.volts;
    if (!v) {
        const bits = input.bits;
        if (!bits) throw new Failure(`${input.name} has no samples`);
        v = new Float32Array(bits.length);
        for (let i = 0; i < v.length; i++) v[i] = bits[i] ? HIGH : 0;
    }
    if (!v.length) throw new Failure(`${input.name} has no samples`);
    const trigger = -input.start_s * input.rate_hz, whole = Math.round(trigger);
    return {
        name: input.name, of: input.of ?? input.name, v, rate: input.rate_hz,
        trigger: Math.abs(trigger - whole) < 1e-6 ? whole : trigger,
        low: input.low_v, high: input.high_v,
    };
}
