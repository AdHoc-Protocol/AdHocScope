// A source of an analysis: an input by its name, or an expression over inputs ( ch1-ch2/lp:10k ), as adhocscope takes
// it ( common/csharp/Signal.cs ): filters and math are part of the name. Pure.

import { crossings, hysteresis, range } from "./search-digital.ts";
import { Failure, even, lineOf, parse, si } from "./search-text.ts";
import type { Input } from "./types.ts";

export const STAGES =
    "lp:<f> hp:<f> bp:<f1>:<f2> notch:<f>[:q] ma:<n|time> med:<n|time> sg:<n|time> smooth:<1..4> wden[:k] dc abs inv x:<gain> add:<volts> " +
    "clip:<lo>:<hi> sch:<lo>:<hi> diff int env:<time> rms:<time> shift:<time> freq period duty";

/** How an expression is written: shown over the fields that take one. */
export const EXPRESSION_HELP = "ch1-ch2  ch1+ch2  ch1*ch2, then /stage:\n" + STAGES;

/** What an expression makes: an input like the others, `of` - the input of the capture its samples lie on. */
export interface Source extends Input { of: string; unit: string }

const f = Math.fround;

/** The input an expression makes of those of a capture; throws with the words that say why it cannot. */
export function source(expression: string, inputs: readonly Input[]): Input {
    const text = expression.trim(), parts = text.split("/"), head = parts[0];
    const found = (name: string): Input => {
        const low = name.toLowerCase();
        const named = inputs.find(i => i.name.toLowerCase() === low);
        if (named) return named;
        // inputs may carry other names ( pins ): then ch1, ch2 ... are the first, the second analog one
        const numbered = low.startsWith("ch") && /^\d+$/.test(low.slice(2)) ? inputs.filter(i => i.volts)[Number(low.slice(2)) - 1] : undefined;
        if (numbered) return numbered;
        throw new Failure(`no ${name} in this capture`, "it has: " + inputs.map(i => i.name).join(" "));
    };
    let at = -1;
    for (let i = Math.min(1, head.length); i < head.length && at < 0; i++) if ("-+*".includes(head[i])) at = i;
    if (at < 0 && parts.length === 1) return found(head);

    const a = found(at < 0 ? head : head.slice(0, at)), first = lineOf(a);
    let v = first.v;
    if (at >= 0) {
        const second = lineOf(found(head.slice(at + 1))).v;
        const out = new Float32Array(Math.min(v.length, second.length));
        for (let i = 0; i < out.length; i++) out[i] = head[at] === "-" ? v[i] - second[i] : head[at] === "+" ? v[i] + second[i] : v[i] * second[i];
        v = out;
    }
    let unit = at >= 0 && head[at] === "*" ? "V²" : "V";
    for (let i = 1; i < parts.length; i++) [v, unit] = stage(v, unit, parts[i], a.rate_hz);
    const made: Source = { name: text, of: a.name, volts: v, rate_hz: a.rate_hz, start_s: a.start_s, unit };
    return made;
}

function stage(v: Float32Array, unit: string, text: string, rate: number): [Float32Array, string] {
    const p = text.split(":"), name = p[0].toLowerCase();

    const arg = (i: number, kind: "f" | "s" | "v" | "n", fallback?: number): number => {
        if (i < p.length) return parse(p[i], kind, name);
        if (fallback !== undefined) return fallback;
        throw new Failure(`${name}: a value is missing`, "stages: " + STAGES);
    };
    // a width: samples, or a time
    const width = (i: number): number => {
        if (i >= p.length) throw new Failure(`${name}: give a width`, "samples ( 5 ) or a time ( 10us )");
        const samples = p[i].endsWith("s") ? parse(p[i], "s", name) * rate : parse(p[i], "n", name);
        return Math.trunc(Math.min(Math.max(1, v.length), Math.max(1, even(samples))));
    };
    const cut = (i: number): number => {
        const hz = arg(i, "f");
        if (hz > 0 && hz < rate / 2) return hz;
        throw new Failure(`${name}: ${si(hz, "Hz")} is out of reach`, `between 0 and half the sample rate, ${si(rate / 2, "Hz")}`);
    };
    const map = (of: (x: number) => number): Float32Array => {
        const out = new Float32Array(v.length);
        for (let i = 0; i < out.length; i++) out[i] = of(v[i]);
        return out;
    };
    const mean = (): number => {
        let sum = 0;
        for (const x of v) sum += x;
        return sum / Math.max(1, v.length);
    };

    switch (name) {
        case "lp": return [biquad(v, rate, cut(1), 0.7071, 0), unit];
        case "hp": return [biquad(v, rate, cut(1), 0.7071, 1), unit];
        case "bp": return [biquad(biquad(v, rate, cut(1), 0.7071, 1), rate, cut(2), 0.7071, 0), unit];
        case "notch": return [biquad(v, rate, cut(1), arg(2, "n", 10), 2), unit];
        case "ma": return [average(v, width(1)), unit];
        case "med": return [median(v, width(1)), unit];
        case "smooth": return [smooth(v, Math.trunc(arg(1, "n", 2))), unit];
        case "wden": return [denoise(v, arg(1, "n", 3)), unit];
        case "sg": return [savitzkyGolay(v, width(1)), unit];
        case "dc": { const m = mean(); return [map(x => x - m), unit]; }
        case "abs": return [map(Math.abs), unit];
        case "inv": return [map(x => -x), unit];
        case "x": { const k = f(arg(1, "n")); return [map(x => x * k), unit]; }
        case "add": { const k = f(arg(1, "v")); return [map(x => x + k), unit]; }
        case "clip": {
            const a = f(arg(1, "v")), b = f(arg(2, "v")), lo = Math.min(a, b), hi = Math.max(a, b);
            return [map(x => Math.min(hi, Math.max(lo, x))), unit];
        }
        case "sch": {
            const lo = f(arg(1, "v")), hi = f(arg(2, "v")), out = new Float32Array(v.length);
            let on = v.length > 0 && v[0] > f(lo + hi) / 2;
            for (let i = 0; i < v.length; i++) {
                on = on ? v[i] > lo : v[i] >= hi;
                out[i] = on ? 3.3 : 0;
            }
            return [out, "V"];
        }
        case "diff": {
            const out = new Float32Array(v.length);
            for (let i = 0; i < v.length; i++) {
                const a = Math.max(0, i - 1), b = Math.min(v.length - 1, i + 1);
                out[i] = b === a ? 0 : f(v[b] - v[a]) * rate / (b - a);
            }
            return [out, unit + "/s"];
        }
        case "int": {
            const out = new Float32Array(v.length);
            let sum = 0;
            for (let i = 0; i < v.length; i++) out[i] = sum += v[i] / rate;
            return [out, unit + "s"];
        }
        case "env": {
            const m = mean(), keep = Math.exp(-1 / Math.max(1, arg(1, "s") * rate)), out = new Float32Array(v.length);
            let held = 0;
            for (let i = 0; i < v.length; i++) out[i] = held = Math.max(Math.abs(v[i] - m), held * keep); // forward and back, so that the envelope does not lag
            held = 0;
            for (let i = v.length - 1; i >= 0; i--) {
                held = Math.max(Math.abs(v[i] - m), held * keep);
                out[i] = Math.max(out[i], f(held));
            }
            return [out, unit];
        }
        case "rms": {
            const m = mean(), square = map(x => (x - m) * (x - m)), out = average(square, width(1));
            for (let i = 0; i < out.length; i++) out[i] = Math.sqrt(Math.max(0, out[i]));
            return [out, unit];
        }
        case "shift": {
            const by = even(arg(1, "s") * rate), out = new Float32Array(v.length);
            for (let i = 0; i < v.length; i++) out[i] = v[Math.min(v.length - 1, Math.max(0, i - by))];
            return [out, unit];
        }
        case "freq": case "period": case "duty":
            return [perCycle(v, rate, name), name === "freq" ? "Hz" : name === "period" ? "s" : "%"];
        default:
            throw new Failure(`unknown stage ${name}`, "stages: " + STAGES);
    }
}

// second order, run forth and back: no shift in time, twice the steepness. kind: 0 low, 1 high, 2 notch
function biquad(v: Float32Array, rate: number, hz: number, q: number, kind: number): Float32Array {
    const angle = 2 * Math.PI * hz / rate, sin = Math.sin(angle), cos = Math.cos(angle);
    const alpha = sin / (2 * q);
    let [b0, b1, b2] = kind === 0 ? [(1 - cos) / 2, 1 - cos, (1 - cos) / 2] : kind === 1 ? [(1 + cos) / 2, -(1 + cos), (1 + cos) / 2] : [1, -2 * cos, 1];
    const a0 = 1 + alpha, a1 = -2 * cos / a0, a2 = (1 - alpha) / a0;
    b0 /= a0;
    b1 /= a0;
    b2 /= a0;

    // the ends are mirrored through their point, so that the filter arrives settled
    const n = v.length, pad = Math.trunc(Math.min(n - 1, Math.max(12, 3 * rate / hz)));
    const work = new Float64Array(n + 2 * pad);
    for (let i = 0; i < work.length; i++) {
        const k = i - pad;
        work[i] = k < 0 ? 2 * v[0] - v[-k] : k >= n ? 2 * v[n - 1] - v[2 * (n - 1) - k] : v[k];
    }
    for (let pass = 0; pass < 2; pass++) {
        let x1 = work[0], x2 = work[0];
        let y1 = work[0] * (b0 + b1 + b2) / (1 + a1 + a2), y2 = y1;
        for (let i = 0; i < work.length; i++) {
            const x = work[i];
            const y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
            x2 = x1;
            x1 = x;
            y2 = y1;
            y1 = y;
            work[i] = y;
        }
        work.reverse();
    }
    return new Float32Array(work.subarray(pad, pad + n));
}

function average(v: Float32Array, width: number): Float32Array {
    const sum = new Float64Array(v.length + 1), out = new Float32Array(v.length), half = Math.floor(width / 2);
    for (let i = 0; i < v.length; i++) sum[i + 1] = sum[i] + v[i];
    for (let i = 0; i < v.length; i++) {
        const a = Math.max(0, i - half), b = Math.min(v.length, i - half + width);
        out[i] = (sum[b] - sum[a]) / (b - a);
    }
    return out;
}

function median(v: Float32Array, width: number): Float32Array {
    if (width > 1001) throw new Failure("med: the window is too wide", "1001 samples at most; a wide one is ma or lp");
    const half = Math.max(1, Math.floor(width / 2)), window = new Float32Array(2 * half + 1), out = new Float32Array(v.length);
    for (let i = 0; i < v.length; i++) {
        for (let k = -half; k <= half; k++) window[k + half] = v[Math.min(v.length - 1, Math.max(0, i + k))];
        window.sort();
        out[i] = window[half];
    }
    return out;
}

/* The filters of the DSO-510 firmware, level 1 .. 4: linear phase, no ringing; the ends repeat their last value. */
const KERNELS = [[2, 1], [6, 4, 1], [46, 42, 31, 19, 9, 4], [90, 89, 83, 73, 61, 49, 38, 27, 19, 12, 8, 5, 3]];

function smooth(v: Float32Array, level: number): Float32Array {
    const w = KERNELS[level - 1];
    if (!w) return v;
    const total = w.reduce((s, x) => s + 2 * x, -w[0]), out = new Float32Array(v.length);
    for (let i = 0; i < v.length; i++) {
        let sum = f(w[0] * v[i]);
        for (let k = 1; k < w.length; k++) sum = f(sum + f(w[k] * f(v[Math.max(0, i - k)] + v[Math.min(v.length - 1, i + k)])));
        out[i] = sum / total;
    }
    return out;
}

// a parabola fitted over the window at every sample: noise goes down, peaks and edges keep their height better than
// with a moving average
function savitzkyGolay(v: Float32Array, width: number): Float32Array {
    const m = Math.max(2, Math.floor(width / 2));
    const k = new Float64Array(2 * m + 1);
    const scale = (2 * m - 1) * (2 * m + 1) * (2 * m + 3);
    for (let i = -m; i <= m; i++) k[i + m] = 3 * (3 * m * m + 3 * m - 1 - 5 * i * i) / scale;
    const out = new Float32Array(v.length);
    for (let n = 0; n < v.length; n++) {
        let sum = 0;
        for (let i = -m; i <= m; i++) sum += k[i + m] * v[Math.min(v.length - 1, Math.max(0, n + i))];
        out[n] = sum;
    }
    return out;
}

// wavelet shrinkage ( a trous, B3 spline ): in each octave what is under k times its noise goes, what is over it stays
function denoise(v: Float32Array, k: number): Float32Array {
    const n = v.length;
    let low = Float64Array.from(v), next = new Float64Array(n);
    const kept = new Float64Array(n), detail = new Float64Array(n), sorted = new Float64Array(n);
    for (let level = 0; level < 5 && (4 << level) < n; level++) {
        const step = 1 << level;
        const at = (j: number) => low[j < 0 ? Math.min(n - 1, -j) : j >= n ? Math.max(0, 2 * n - 2 - j) : j];
        for (let i = 0; i < n; i++) {
            next[i] = (at(i - 2 * step) + 4 * at(i - step) + 6 * low[i] + 4 * at(i + step) + at(i + 2 * step)) / 16;
            detail[i] = low[i] - next[i];
            sorted[i] = Math.abs(detail[i]);
        }
        sorted.sort();
        const noise = sorted[n >> 1] / 0.6745;
        for (let i = 0; i < n; i++) if (Math.abs(detail[i]) > k * noise) kept[i] += detail[i];
        [low, next] = [next, low];
    }
    const out = new Float32Array(n);
    for (let i = 0; i < n; i++) out[i] = low[i] + kept[i];
    return out;
}

// the value of each cycle, held over it: how frequency, period or duty move along the record
function perCycle(v: Float32Array, rate: number, what: string): Float32Array {
    const [min, max] = range(v);
    const mid = f(min + max) / 2;
    const rises = crossings(v, mid, hysteresis(f(max - min)));
    if (rises.length < 2) throw new Failure(`${what}: under two cycles here`, "a longer record");
    const out = new Float32Array(v.length);
    for (let r = 1; r < rises.length; r++) {
        const a = rises[r - 1], b = rises[r];
        let value: number;
        if (what === "freq") value = rate / (b - a);
        else if (what === "period") value = (b - a) / rate;
        else {
            let high = 0, all = 0;
            for (let i = Math.ceil(a); i < b; i++, all++) if (v[i] >= mid) high++;
            value = all > 0 ? 100 * high / all : 0;
        }
        out.fill(value, r === 1 ? 0 : Math.ceil(a), r === rises.length - 1 ? v.length : Math.ceil(b));
    }
    return out;
}
