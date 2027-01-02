// Why a UART line may not be read: what its trace says about the levels, the speed, the format, the edges and the noise.
// Pure: volts in, numbers and findings out. The speed is measured, never taken from a setting.

import { bare } from "../core/marks.ts";
import { fixed } from "./fixed.ts";
import { BAUDS, type Parity, inOrder, uart } from "./decode.ts";

export type Fault =
    | "clipped" | "ac" | "silent-high" | "silent-zero" | "silent-negative" | "silent-odd" | "rs232" | "inverted" | "low-high"
    | "ones-weak" | "logic-1v8" | "logic-5v" | "two-levels" | "off-speed" | "odd-speed" | "errors" | "slow-rise" | "slow-fall"
    | "noise" | "spikes" | "ringing" | "coarse";

export interface Finding { fault: Fault; value?: string; bad: boolean } // bad: a receiver may well fail on it

/** How a UART line is read: nobody sets it, the trace says it. */
export interface Setting { baud: number; parity: Parity; invert: boolean }

export interface LineReport {
    setting?: Setting;
    low: number; high: number; // volts of a zero and of a one; a silent line: both are its level
    rest?: number;             // the level of the quiet line, undefined: no pause is seen
    silent: boolean;
    baud?: number;             // as measured
    standard?: number;         // the standard speed next to it
    off?: number;              // how far from it, as a fraction
    format?: string;           // "8N1"
    bytes: number; errors: number;
    rise?: number; fall?: number; // seconds, 10 to 90 percent; undefined: shorter than the samples can tell
    sample: number;            // seconds of a sample
    noise: number;             // volts, peak to peak on a level
    findings: Finding[];
}

export interface LineOptions { ac: boolean; clipped: boolean } // how the trace was taken

function median(values: number[]): number {
    values.sort((a, b) => a - b);
    return values.length ? values[values.length >> 1] : 0;
}

/** The samples of one level of a trace, gathered to take their median; the room is used again by every look. */
class Gathered {
    private values = new Float64Array(0);
    length = 0;
    clear(room: number): this {
        if (this.values.length < room) this.values = new Float64Array(room);
        this.length = 0;
        return this;
    }
    push(value: number): void { this.values[this.length++] = value; }
    median(): number { return this.length ? this.values.subarray(0, this.length).sort()[this.length >> 1] : 0; }
}
const ONES = new Gathered(), ZEROS = new Gathered(), REST = new Gathered();

const volt = (v: number) => bare(fixed(v, 2));

interface Reading { setting: Setting; bytes: number[]; errors: number; starts: number[] } // starts: of the good frames

/** The bytes a setting reads, counted from the first one that is certainly in step. */
function read(volts: ArrayLike<number>, dt: number, setting: Setting): Reading {
    const r = uart(volts, dt, setting);
    const words = r.step ? r.words.filter(w => w.from >= r.step!) : r.words;
    return { setting, bytes: words.map(w => w.byte!), errors: words.filter(w => w.bad).length, starts: words.filter(w => !w.bad).map(w => w.from) };
}

const share = (r: Reading) => r.bytes.length ? r.errors / r.bytes.length : 2; // nothing read is the worst

/**
 * The width of a bit, in samples, measured within the frames: from the edge that starts one to the edges of the same
 * direction in it. What lies between two bytes is anything a sender likes and must not be counted.
 */
function within(edges: readonly { at: number; rising: boolean }[], starts: readonly number[], bit: number, bits: number): number | undefined {
    let product = 0, square = 0, e = 0;
    for (const from of starts) {
        while (e < edges.length && edges[e].at < from - bit * 0.5) e++;
        if (e === edges.length) break;
        const start = edges[e];
        for (let i = e + 1; i < edges.length && edges[i].at < start.at + bit * (bits - 0.6); i++) {
            if (edges[i].rising !== start.rising) continue;
            const width = edges[i].at - start.at, k = Math.round(width / bit);
            if (Math.abs(width / bit - k) > 0.2) continue; // not whole bits apart: across two bytes read as one
            product += width * k;
            square += k * k;
        }
    }
    return square >= 30 ? product / square : undefined;
}

/** The parity and, where no pause tells it, the polarity that read with the fewest errors. */
function findFormat(volts: ArrayLike<number>, dt: number, baud: number, inverted: boolean | undefined): Reading | undefined {
    let best: Reading | undefined;
    for (const invert of inverted === undefined ? [false, true] : [inverted])
        for (const parity of ["none", "even", "odd"] as const) {
            const r = read(volts, dt, { baud, parity, invert });
            // inverted is the rare one: where the trace does not say it has to read clearly better
            if (r.bytes.length && (!best || share(r) + (r.setting.invert && inverted === undefined ? 0.1 : 0) < share(best))) best = r;
        }
    return best;
}

/**
 * The setting to read the line with: the one it was read with before while that one still reads it, else what this trace
 * says - a short capture that reads by chance as something else does not shake it.
 */
export function settle(volts: ArrayLike<number>, dt: number, before: Setting | undefined, now: Setting | undefined): Setting | undefined {
    if (!before || !now) return now ?? before;
    // a speed of its own that was once believed gives way to a standard one that reads: on a repeating message both may
    // read without an error
    if (!BAUDS.includes(before.baud) && BAUDS.includes(now.baud) && share(read(volts, dt, now)) === 0) return now;
    const kept = read(volts, dt, before);
    if (kept.bytes.length && !kept.errors) return before;
    return share(read(volts, dt, now)) < share(kept) ? now : before;
}

export function checkLine(volts: ArrayLike<number>, dt: number, o: LineOptions): LineReport {
    const n = volts.length, sorted = inOrder(volts);
    const at = (q: number) => sorted[Math.min(n - 1, Math.floor(q * n))];
    const min = at(0.001), max = at(0.999);
    const r: LineReport = { low: at(0.5), high: at(0.5), silent: true, bytes: 0, errors: 0, sample: dt, noise: max - min, findings: [] };
    const tell = (fault: Fault, bad: boolean, value?: string) => r.findings.push({ fault, bad, value });
    if (o.ac) tell("ac", true);
    if (o.clipped) tell("clipped", true);
    if (!n || max - min < 0.5) { // nothing moves
        const level = r.low;
        r.rest = level;
        if (!o.ac) tell(level > 1.4 ? "silent-high" : level < -3 ? "silent-negative" : Math.abs(level) <= 0.5 ? "silent-zero" : "silent-odd", level <= 1.4, volt(level));
        return r;
    }
    r.silent = false;

    // the edges: where the line crosses the middle, between two samples
    const mid = (min + max) / 2, up = min + (max - min) * 0.6, down = min + (max - min) * 0.4;
    const edges: { at: number; rising: boolean }[] = [];
    let level = volts[0] > mid;
    for (let i = 1; i < n; i++) {
        const v = volts[i];
        if (level ? v >= down : v <= up) continue;
        level = !level;
        let j = i;
        while (j > 1 && (volts[j - 1] > mid) === level) j--;
        const a = volts[j - 1], b = volts[j];
        edges.push({ at: b === a ? j : j - 1 + (mid - a) / (b - a), rising: level });
    }

    // the width of a bit: from the shortest pulse first, then from falls to falls and rises to rises, which a threshold
    // off the middle or a slow edge does not stretch
    let shortest = Infinity;
    for (let i = 1; i < edges.length; i++) {
        const w = edges[i].at - edges[i - 1].at;
        if (w >= 2.5 && w < shortest) shortest = w;
    }
    let bit = 0;
    if (Number.isFinite(shortest)) {
        let width = 0, bits = 0;
        for (let i = 1; i < edges.length; i++) {
            const w = edges[i].at - edges[i - 1].at, k = Math.round(w / shortest);
            if (k >= 1 && k <= 9) { width += w; bits += k; }
        }
        bit = width / bits;
        width = bits = 0;
        for (let i = 2; i < edges.length; i++) {
            const w = edges[i].at - edges[i - 2].at, k = Math.round(w / bit);
            if (k >= 2 && k <= 10 && Math.abs(w / bit - k) < 0.25) { width += w; bits += k; }
        }
        if (bits >= 6) bit = width / bits;
    }

    // the runs between the edges: the levels of the bits, the pauses, the spikes. A run of 11 bits and more is a pause:
    // the quiet line, which may sit at another level than a one
    const margin = Math.max(1, Math.round(bit * 0.2)), ones = ONES.clear(n), zeros = ZEROS.clear(n), rest = REST.clear(n), spread: number[] = [];
    let spikes = 0;
    for (let e = 0; e <= edges.length; e++) {
        const start = e ? edges[e - 1].at : 0, end = e < edges.length ? edges[e].at : n - 1;
        const pause = bit > 0 && end - start >= bit * 11;
        if (bit && e && e < edges.length && end - start < bit * 0.5) spikes++;
        const from = Math.ceil(start) + margin, to = Math.floor(end) - margin;
        let lo = Infinity, hi = -Infinity;
        for (let i = from; i <= to; i++) {
            const v = volts[i];
            (pause ? rest : v > mid ? ones : zeros).push(v);
            if (v < lo) lo = v;
            if (v > hi) hi = v;
        }
        if (!pause && to - from >= 2) spread.push(hi - lo);
    }
    r.low = zeros.length ? zeros.median() : min;
    r.high = ones.length ? ones.median() : max;
    r.noise = median(spread);
    if (rest.length) r.rest = rest.median();
    const swing = r.high - r.low, top = Math.max(r.high, r.rest ?? r.high);
    const rs232 = r.low < -2.5 && r.high > 2.5, inverted = r.rest !== undefined && r.rest < mid;

    if (!o.ac) {
        if (rs232) tell("rs232", true, `${volt(r.low)} … ${volt(r.high)}`);
        else {
            if (inverted) tell("inverted", true);
            if (r.low > 0.5) tell("low-high", r.low > 0.8, volt(r.low));
            if (top < 1.4) tell("ones-weak", true, volt(top));
            else if (top < 2.3) tell("logic-1v8", true, volt(top));
            else if (top > 4.2) tell("logic-5v", false, volt(top));
            else if (r.high < 2) tell("ones-weak", true, volt(r.high));
        }
        if (r.rest !== undefined && !inverted && Math.abs(r.rest - r.high) > Math.max(0.3, swing * 0.15)) tell("two-levels", false, `${volt(r.high)} / ${volt(r.rest)}`);
    }

    if (!bit) return r;
    if (bit < 4) tell("coarse", false);
    const nearest = (baud: number) => BAUDS.reduce((best, b) => Math.abs(b - baud) < Math.abs(best - baud) ? b : best);
    const format = (baud: number) => findFormat(volts, dt, baud, r.rest === undefined ? undefined : inverted);
    // first with the standard speed next to the rough measure, then the measure is taken within the frames it read
    const rough = 1 / (bit * dt), near = Math.abs(rough / nearest(rough) - 1) <= 0.05 ? nearest(rough) : undefined;
    const first = format(near ?? rough);
    if (first) bit = within(edges, first.starts, near ? 1 / (near * dt) : bit, first.setting.parity === "none" ? 10 : 11) ?? bit;
    r.baud = 1 / (bit * dt);
    r.standard = nearest(r.baud);
    r.off = r.baud / r.standard - 1;
    if (Math.abs(r.off) > 0.05) tell("odd-speed", true, `${Math.round(r.baud)} Bd`);
    else if (Math.abs(r.off) > 0.02) tell("off-speed", true, `${(r.off * 100).toFixed(1)} %`);

    // a line near a standard speed is read at it: a receiver bears a few percent. Its own speed only where that reads better
    let best = format(Math.abs(r.off) <= 0.05 ? r.standard : r.baud);
    if (best && best.errors && Math.abs(r.off) > 0.02 && Math.abs(r.off) <= 0.05) {
        const own = format(r.baud);
        if (own && share(own) < share(best)) best = own;
    }
    if (best) {
        r.setting = best.setting;
        const parity = best.setting.parity;
        r.bytes = best.bytes.length;
        r.errors = best.errors;
        const ones7 = (b: number) => { let k = 0; for (let i = 0; i < 7; i++) k += b >> i & 1; return k & 1; };
        const seven = parity === "none" && !best.errors && best.bytes.length >= 4 && best.bytes.some(b => b & 0x80)
            ? best.bytes.every(b => b >> 7 === ones7(b)) ? "7E1" : best.bytes.every(b => b >> 7 !== ones7(b)) ? "7O1" : "" : "";
        r.format = seven || { none: "8N1", even: "8E1", odd: "8O1" }[parity];
        if (best.errors) tell("errors", true, `${best.errors} / ${best.bytes.length}`);
    }

    if (bit >= 4) {
        // 10 to 90 percent of the swing, seen from the middle crossing
        const ten = r.low + swing * 0.1, ninety = r.low + swing * 0.9, reach = Math.ceil(bit * 0.7);
        const cross = (i: number, level: number) => i - 1 + (level - volts[i - 1]) / (volts[i] - volts[i - 1]);
        const rises: number[] = [], falls: number[] = [];
        let over = 0;
        for (const e of edges) {
            const c = Math.round(e.at), from = e.rising ? ten : ninety, to = e.rising ? ninety : ten;
            const before = (v: number) => e.rising ? v <= from : v >= from, after = (v: number) => e.rising ? v >= to : v <= to;
            let a = c, b = c;
            while (a > 0 && c - a < reach && !before(volts[a])) a--;
            while (b < n - 1 && b - c < reach && !after(volts[b])) b++;
            if (!before(volts[a]) || !after(volts[b])) continue; // the level was never reached: told by other findings
            (e.rising ? rises : falls).push((cross(b, to) - cross(a + 1, from)) * dt);
            for (let i = b; i < Math.min(n, b + reach); i++) over = Math.max(over, e.rising ? volts[i] - r.high : r.low - volts[i]);
        }
        const settle = (list: number[]) => { const m = median(list); return list.length && m > dt * 1.5 ? m : undefined; };
        r.rise = settle(rises);
        r.fall = settle(falls);
        const slow = bit * dt * 0.3;
        if (r.rise !== undefined && r.rise > slow) tell("slow-rise", true);
        if (r.fall !== undefined && r.fall > slow) tell("slow-fall", true);
        if (over > swing * 0.25) tell("ringing", false, volt(over));
    }
    if (r.noise > swing * 0.15) tell("noise", r.noise > swing * 0.3, volt(r.noise));
    if (spikes) tell("spikes", true, `${spikes}`);
    return r;
}
