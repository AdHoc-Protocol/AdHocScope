// What runs on several lines at once: which of them is the clock, which the data and the select, and the protocol by
// its name. Told only when the lines themselves leave no doubt, else nothing: a guess is worse than silence. Pure.

import { PROTOCOLS, mdioFrames, type Options } from "./protocols.ts";
import type { Word } from "./decode.ts";

/** A line as its changes: the level before the first of them and the samples at which it turns. */
export interface Track { first: number; at: number[] }

/** `pins`: the line of each wire of the protocol, -1: the wire is not there. */
export interface Found { id: string; pins: number[]; options: Options }

/** The first `count` lines of states that hold a line a bit: the port, or bytes. */
export function tracks(x: Uint8Array | Uint16Array, count: number): Track[] {
    const out = Array.from({ length: count }, (_, k): Track => ({ first: x.length ? x[0] >> k & 1 : 0, at: [] })), all = (1 << count) - 1;
    for (let i = 1; i < x.length; i++)
        for (let k = 0, turned = (x[i] ^ x[i - 1]) & all; turned; k++, turned >>= 1) if (turned & 1) out[k].at.push(i);
    return out;
}

/** How many changes of a line are at or before a sample. */
function past(t: Track, i: number): number {
    let low = 0, high = t.at.length;
    while (low < high) { const mid = low + high >> 1; if (t.at[mid] <= i) low = mid + 1; else high = mid; }
    return low;
}
const level = (t: Track, i: number): number => t.first ^ past(t, i) & 1;
/** The level a line has after its change `k`. */
const after = (t: Track, k: number): number => t.first ^ (k + 1) & 1;

/** The samples from a change of a line to the next one the same way, the middle one. Every pair of lines asks for it:
    it is sorted out once for a line. */
const periods = new WeakMap<Track, number>();
function periodOf(t: Track): number {
    let p = periods.get(t);
    if (p === undefined) {
        const v = new Int32Array(Math.max(0, t.at.length - 2)); // a typed array sorts numbers with no call for each pair
        for (let i = 0; i < v.length; i++) v[i] = t.at[i + 2] - t.at[i];
        periods.set(t, p = v.sort()[v.length >> 1]);
    }
    return p;
}
/** The changes of a line that go down, sorted out once: every pair of lines asks. */
const downs = new WeakMap<Track, number[]>();
function fallsOf(t: Track): number[] {
    let f = downs.get(t);
    if (!f) downs.set(t, f = t.at.filter((_, k) => !after(t, k)));
    return f;
}
/** Samples from the change of the clock before sample `i`, or at it, to `i`. */
const lag = (c: Track, i: number): number => i - (c.at[past(c, i) - 1] ?? -Infinity);

/** The words a protocol reads off these lines. */
function words(id: string, lines: Track[], pins: number[], length: number, rate: number, options: Options = {}): Word[] {
    const x = new Uint8Array(length);
    pins.forEach((pin, wire) => {
        if (pin < 0) return;
        const t = lines[pin];
        for (let k = 0, from = 0; k <= t.at.length; k++) {
            const to = t.at[k] ?? length;
            if ((t.first ^ k & 1) !== 0) for (let i = from; i < to; i++) x[i] |= 1 << wire;
            from = to;
        }
    });
    return PROTOCOLS.find(p => p.id === id)!.read(x, rate, pins.map((pin, wire) => pin < 0 ? -1 : wire), options).words;
}

// ------------------------------------------------------------------------------------------------ a clock

/** A run of even beats: its first and last change; `whole`: the line was quiet before and after within the record. */
interface Burst { from: number; to: number; whole: boolean }
interface Clock { period: number; bursts: Burst[] }

/** A line that beats evenly, in one run or in several. Sorted out once for a line. */
const clocks = new WeakMap<Track, { beat: Clock | undefined }>();
function clock(t: Track, length: number): Clock | undefined {
    let c = clocks.get(t);
    if (!c) clocks.set(t, c = { beat: beats(t, length) });
    return c.beat;
}
function beats(t: Track, length: number): Clock | undefined {
    const at = t.at;
    if (at.length < 16) return;
    const period = periodOf(t), half = period / 2;
    if (half < 2) return; // too few samples a beat to tell on which side of it the data turn
    const split = Math.max(period * 0.75, half + 1), bursts: Burst[] = [];
    let uneven = 0;
    for (let i = 1, from = 0; i <= at.length; i++) {
        if (i < at.length && at[i] - at[i - 1] <= split) {
            if (at[i] - at[i - 1] < half * 0.5 - 1) uneven++;
            continue;
        }
        const to = i - 1;
        bursts.push({ from, to, whole: at[from] - (from ? at[from - 1] : 0) > split && (at[i] ?? length) - at[to] > split });
        from = i;
    }
    return uneven > at.length * 0.05 ? undefined : { period, bursts };
}

// ------------------------------------------------------------------------------------------------ the protocols

/** The changes stand at even distances, give or take a sample. */
function even(at: number[]): boolean {
    let low = Infinity, high = 0;
    for (let i = 1; i < at.length; i++) {
        const apart = at[i] - at[i - 1];
        low = Math.min(low, apart); high = Math.max(high, apart);
        if (high - low > 2) return false;
    }
    return true;
}

/** A candidate: the lower the rank and the higher the score, the surer. */
interface Candidate extends Found { rank: number; score: number }

/** SCL and SDA: SDA turns while SCL is high only to start and to stop a message, between two such turns the clock rises
    nine times a byte and once more, and no byte goes on after one that was not acknowledged. */
function i2c(lines: Track[], scl: number, sda: number): Candidate | undefined {
    const c = lines[scl], d = lines[sda];
    // turns at even distances are a divider of the clock or a wave in step with it, not data
    if (c.at.length < 18 || d.at.length < 2 || d.at.length >= 4 && even(d.at)) return;
    const soon = periodOf(c) / 4 + 1;
    let open = false, seen = false, rested = false, rises = 0, within = 0, addressed = 0, late = 0, nak = 0, good = 0, data = 0; // nak: the beat of the byte that was not acknowledged
    for (let i = 0, j = 0; i < c.at.length || j < d.at.length;) {
        const ci = c.at[i] ?? Infinity, dj = d.at[j] ?? Infinity;
        if (ci <= dj) { // the clock turns, maybe with the data set in the same sample
            if (ci === dj) { if (open) within++; j++; }
            if (rested) return; // between a stop and the next start the clock does not turn
            if (after(c, i) && open && ++rises % 9 === 0) {
                if (nak) return;
                if (level(d, ci)) nak = rises;
            }
            i++;
            continue;
        }
        if (!level(c, dj)) {
            if (open) { within++; if (rises < 8) addressed++; if (lag(c, dj) > soon) late++; }
            j++;
            continue;
        }
        const start = !after(d, j++);
        if (open) {
            if (rises < 10 || rises % 9 !== 1) return; // a message is whole bytes, each with its acknowledge
            good++; data += within;
        } else if (!start && seen) return; // a stop on a resting bus
        seen = true; open = start; rested = !start;
        rises = within = addressed = late = nak = 0;
    }
    if (good && data >= 2) return { id: "i2c", pins: [scl, sda], options: {}, rank: 3, score: good };
    // one message that goes on past the capture: its start and two bytes or more and, with no stop to vouch for it, an
    // address that turns the data twice at least and the data set soon after the clock fell
    if (!good && open && rises >= 19 && within >= 4 && addressed >= 2 && !late) return { id: "i2c", pins: [scl, sda], options: {}, rank: 6, score: rises };
    return undefined;
}

/** CLK, MOSI, MISO, CS: the clock beats in whole bytes, the data turn on one side of it, the select, if there is one,
    frames the bytes. Which data line is MOSI the signal does not say: the lower one is taken. */
function spi(lines: Track[], clk: number, length: number, rate: number): Candidate | undefined {
    const c = lines[clk], beat = clock(c, length);
    if (!beat) return;
    const spans = beat.bursts.map(b => [c.at[b.from], c.at[b.to]] as const), whole = beat.bursts.filter(b => b.whole);
    if (!whole.length) return;
    // the select: quiet during every run of the clock, at one level, with whole windows around runs; of several such
    // lines the one that stands closest around the runs
    let cs = -1, slack = Infinity, windows: [number, number][] = [];
    for (let s = 0; s < lines.length; s++) {
        const d = lines[s];
        if (s === clk || !d.at.length || d.at.length > 2 * spans.length + 2) continue; // it turns twice a run at most
        const active = level(d, spans[0][0]);
        if (spans.some(([from, to]) => level(d, from) !== active || past(d, from) !== past(d, to - 1))) continue;
        const around: [number, number][] = [];
        let spare = 0;
        for (let k = 0; k + 1 < d.at.length; k++) {
            if (after(d, k) !== active) continue;
            const inside = spans.filter(([from, to]) => from >= d.at[k] && to <= d.at[k + 1]);
            if (!inside.length) continue;
            around.push([d.at[k], d.at[k + 1]]);
            spare += d.at[k + 1] - d.at[k] - (inside[inside.length - 1][1] - inside[0][0]);
        }
        if (around.length && spare / around.length < slack) { cs = s; slack = spare / around.length; windows = around; }
    }
    if (cs >= 0) {
        for (const [from, to] of windows) { // 8 beats are 16 changes
            const changes = past(c, to) - past(c, from);
            if (!changes || changes % 16) return;
        }
    } else if (whole.some(b => (b.to - b.from + 1) % 16)) return;
    const idle = after(c, whole[0].from) ^ 1;
    if (whole.some(b => after(c, b.from) === idle)) return; // the clock rests at one level
    // the data lines: within the runs of the clock they turn at one level of it, once a beat at most
    const turns: { line: number; at: number[] }[] = [];
    for (let s = 0; s < lines.length; s++) {
        if (s === clk || s === cs) continue;
        const d = lines[s], at = [0, 0];
        let last = -1, twice = false, late = false, within = 0;
        for (const [from, to] of spans) {
            for (let k = past(d, from - 1); k < d.at.length && d.at[k] <= to && !twice && !late; k++) {
                const changes = past(c, d.at[k]);
                late = lag(c, d.at[k]) > beat.period / 4 + 1;
                twice = changes === last;
                last = changes;
                at[level(c, d.at[k])]++;
                within++;
            }
            if (twice || late) break; // no data line: the rest of it says nothing more
        }
        if (twice || late) continue;
        // while the bus rests - not selected, or with no select far from the runs - a data line is at rest too, but for a
        // turn now and then: one that goes on as it does within the runs is another's line
        const selected = cs >= 0 ? level(lines[cs], spans[0][0]) : 0;
        const outside = d.at.filter(i => cs >= 0 ? level(lines[cs], i) !== selected : spans.every(([from, to]) => i < from - beat.period || i > to + beat.period)).length;
        if (outside > within / 2 + 1) continue;
        if (!(at[0] && at[1]) && within >= 2) turns.push({ line: s, at });
    }
    const sum = (side: number) => turns.reduce((n, t) => n + t.at[side], 0), side = sum(0) >= sum(1) ? 0 : 1;
    const data = turns.filter(t => t.at[side]).map(t => t.line);
    if (!data.length || data.length > 2 || sum(side) < (cs >= 0 ? 3 : 6)) return;
    const mode = side ? idle ? 2 : 1 : idle ? 3 : 0, pins = [clk, data[0], data[1] ?? -1, cs];
    if (!words("spi", lines, pins, length, rate, { mode }).length) return;
    return { id: "spi", pins, options: { mode }, rank: 5, score: sum(side) + (cs >= 0 ? 1000 : 0) };
}

/** SCK, WS, SD: a clock without a pause, the word select turns every 16, 24 or 32 beats, both it and the data turn as
    the clock falls. */
function i2s(lines: Track[], sck: number, length: number, rate: number): Candidate | undefined {
    const c = lines[sck], beat = c.at.length >= 64 ? clock(c, length) : undefined;
    if (!beat || beat.bursts.length !== 1) return;
    const falls = (d: Track) => d.at.every(i => !level(c, i));
    for (let ws = 0; ws < lines.length; ws++) {
        const w = lines[ws];
        if (ws === sck || w.at.length < 3 || !falls(w)) continue;
        const bits = (past(c, w.at[1]) - past(c, w.at[0])) / 2;
        if (bits !== 16 && bits !== 24 && bits !== 32 || w.at.some((v, i) => i && past(c, v) - past(c, w.at[i - 1]) !== 2 * bits)) continue;
        for (let sd = 0; sd < lines.length; sd++) {
            const d = lines[sd];
            if (sd === sck || sd === ws || d.at.length < 8 || !falls(d)) continue;
            const apart = d.at.slice(1).map((v, i) => past(c, v) - past(c, d.at[i]));
            // data that turn at even distances are a divider of the clock, not samples of anything
            if (apart.includes(0) || apart.every(n => n === apart[0])) continue;
            if (words("i2s", lines, [sck, ws, sd], length, rate).length >= 2) return { id: "i2s", pins: [sck, ws, sd], options: {}, rank: 4, score: d.at.length };
        }
    }
    return undefined;
}

/** SWCLK, SWDIO: transfers with their parity right that take up much of the beats of the clock. */
function swd(lines: Track[], clk: number, io: number, length: number, rate: number): Candidate | undefined {
    const c = lines[clk];
    const d = lines[io];
    if (c.at.length < 90 || d.at.length < 8) return;
    // either end sets the line right after a change of the clock: a line that turns at any time has nothing to do with it
    const soon = periodOf(c) / 8 + 1, most = d.at.length * 0.05;
    for (let k = 0, off = 0; k < d.at.length; k++) if (lag(c, d.at[k]) > soon && ++off > most) return;
    const read = words("swd", lines, [clk, io], length, rate);
    let good = 0, told = 0, reset = false, beats = 0;
    for (const w of read) {
        beats += (past(c, w.to) - past(c, w.from - 1) + 1) / 2;
        reset ||= w.text === "line reset";
        if (w.text === "no answer") return; // chance finds headers, not the three bits that answer them
        if (w.short?.length !== 8) continue; // a word of data is eight hexadecimal digits, a mark of its parity after them
        if (w.bad) return;
        if (w.text !== w.short) continue;
        good++;
        if (w.text !== "00000000" && w.text !== "FFFFFFFF") told++; // a resting line reads as these
    }
    if (told && (good >= 2 || reset) && beats >= c.at.length / 2 * 0.4) return { id: "swd", pins: [clk, io], options: {}, rank: 2, score: good };
    return undefined;
}

/** CLK, DATA of a device that talks: eleven beats of 60 to 110 µs a byte, the data set while the clock is high, parity
    and stop right. */
function ps2(lines: Track[], clk: number, dat: number, length: number, rate: number): Candidate | undefined {
    const c = lines[clk], d = lines[dat];
    if (c.at.length < 22 || d.at.length < 2) return;
    const falls = fallsOf(c), pause = rate * 150e-6;
    let whole = 0;
    for (let i = 1, from = 0; i <= falls.length; i++) {
        if (i < falls.length && falls[i] - falls[i - 1] <= pause) continue;
        const first = falls[from], last = falls[i - 1], n = i - from;
        from = i;
        if (first <= pause || length - last <= pause) continue;
        const period = (last - first) / 10 / rate;
        if (n !== 11 || period < 55e-6 || period > 110e-6) return;
        for (let k = past(d, first); k < d.at.length && d.at[k] < last; k++) if (!level(c, d.at[k])) return;
        whole++;
    }
    if (!whole) return;
    const read = words("ps2", lines, [clk, dat], length, rate);
    if (read.length && read.every(w => !w.bad)) return { id: "ps2", pins: [clk, dat], options: {}, rank: 1, score: read.length };
    return undefined;
}

/** MDC, MDIO: frames after a preamble of 32 ones that take up much of the beats of the clock. */
function mdio(lines: Track[], mdc: number, io: number, length: number): Candidate | undefined {
    const c = lines[mdc], d = lines[io];
    if (c.at.length < 128 || d.at.length < 4) return;
    // the preamble first, cheap to look for: the data high for 32 beats of the clock
    let preamble = !!d.first && past(c, d.at[0]) >= 62;
    for (let k = 0; k < d.at.length && !preamble; k++) preamble = !!after(d, k) && past(c, d.at[k + 1] ?? length) - past(c, d.at[k]) >= 62;
    if (!preamble) return;
    const rises = c.at.filter((_, k) => after(c, k)), frames = mdioFrames(rises.map(i => level(d, i - 1)));
    const good = frames.filter(f => f.ok && f.preamble >= 32).length;
    // a read nobody answers is a frame as well: a PHY is looked for at every address
    if (!good || frames.some(f => !f.ok && !f.read) || good < 2 && rises.length > 66 || frames.length * 64 < rises.length / 2) return;
    return { id: "mdio", pins: [mdc, io], options: {}, rank: 2, score: good };
}

/** D0, D1 of a Wiegand reader: both rest high, short pulses all alike and far apart, never both at once, and a frame of
    26 or 34 bits with its parities right - which the lines the other way round would not have. */
function wiegand(lines: Track[], d0: number, d1: number, length: number, rate: number): Candidate | undefined {
    const a = lines[d0], b = lines[d1];
    if (!a.first || !b.first || a.at.length < 2 || b.at.length < 2 || a.at.length + b.at.length < 52) return;
    const starts: number[] = [];
    let narrow = Infinity, wide = 0;
    for (const t of [a, b])
        for (let k = 0; k + 1 < t.at.length; k += 2) {
            const width = t.at[k + 1] - t.at[k];
            if (width > rate * 500e-6) return;
            narrow = Math.min(narrow, width); wide = Math.max(wide, width);
            starts.push(t.at[k]);
        }
    if (wide < rate * 10e-6 || wide > 2 * narrow + 2) return;
    starts.sort((x, y) => x - y);
    if (starts.some((v, i) => i && v - starts[i - 1] < wide * 4)) return;
    const read = words("wiegand", lines, [d0, d1], length, rate), good = read.filter(w => w.text === "parity ok").length;
    if (good && read.every(w => !w.bad)) return { id: "wiegand", pins: [d0, d1], options: {}, rank: 1, score: good };
    return undefined;
}

/** D+, D− at low speed: the two are each other's opposite, and packets pass their checks. */
function usb(lines: Track[], dp: number, dm: number, length: number, rate: number): Candidate | undefined {
    const p = lines[dp], m = lines[dm];
    if (rate < 4_500_000 || p.at.length < 8 || m.at.length < 8) return;
    let same = 0;
    for (let i = 0, j = 0, from = 0, a = p.first, b = m.first; from < length;) {
        const pi = p.at[i] ?? length, mj = m.at[j] ?? length, to = Math.min(pi, mj);
        if (a === b) same += to - from;
        if (pi === to && i < p.at.length) { a ^= 1; i++; }
        if (mj === to && j < m.at.length) { b ^= 1; j++; }
        from = to;
    }
    if (same > length * 0.2) return;
    const read = words("usb", lines, [dp, dm], length, rate);
    // a token and data carry a sum: a handshake alone is one byte and proves little
    const checked = read.filter(w => w.short !== undefined && !w.bad).length;
    if (checked && read.every(w => !w.bad)) return { id: "usb", pins: [dp, dm], options: {}, rank: 0, score: checked };
    return undefined;
}

/** The protocols that run on these lines, the surest first, no line in two of them. Empty: none can be told. */
export function detect(lines: Track[], length: number, rate: number): Found[] {
    const all: Candidate[] = [], add = (c: Candidate | undefined) => { if (c) all.push(c); };
    const live = lines.map((t, i) => t.at.length >= 2 ? i : -1).filter(i => i >= 0);
    for (const a of live) {
        add(spi(lines, a, length, rate));
        add(i2s(lines, a, length, rate));
        for (const b of live) {
            if (a === b) continue;
            add(usb(lines, a, b, length, rate));
            add(ps2(lines, a, b, length, rate));
            add(swd(lines, a, b, length, rate));
            add(mdio(lines, a, b, length));
            add(wiegand(lines, a, b, length, rate));
            add(i2c(lines, a, b));
        }
    }
    all.sort((a, b) => a.rank - b.rank || b.score - a.score);
    const out: Found[] = [], taken = new Set<number>(), used = (c: Found) => c.pins.some(p => taken.has(p));
    for (const [i, c] of all.entries()) {
        if (used(c)) continue;
        // the same lines read as surely with the wires the other way round: which is which is not told
        const twin = all.slice(i + 1).some(o => o.id === c.id && o.score === c.score && o.rank === c.rank && o.pins.every(p => c.pins.includes(p)));
        for (const p of c.pins) if (p >= 0) taken.add(p);
        if (!twin) out.push({ id: c.id, pins: c.pins, options: c.options });
    }
    return out;
}

/** The pair a line is of, a clock and what goes by it, whatever the protocol: [ clock, other ]. A line of such a pair
    is not a serial line of its own, though it may read like one. */
export function bond(lines: Track[], line: number, length: number): [number, number] | undefined {
    /** How many turns of the other line go by the beats of the clock; 0: it does not go by them. */
    const locked = (clk: number, other: number): number => {
        const c = lines[clk], d = lines[other], beat = d.at.length >= 2 ? clock(c, length) : undefined;
        if (!beat) return 0;
        const at = [0, 0];
        let inside = 0, twice = 0, last = -1;
        for (const b of beat.bursts)
            for (let k = past(d, c.at[b.from] - 1); k < d.at.length && d.at[k] <= c.at[b.to]; k++) {
                const changes = past(c, d.at[k]);
                if (changes === last) twice++;
                last = changes;
                at[level(c, d.at[k])]++;
                inside++;
            }
        return inside >= 6 && Math.max(at[0], at[1]) >= inside * 0.85 && twice <= inside * 0.1 ? inside : 0;
    };
    /** The other line turns only in the pauses of the clock, as a select around it does. */
    const framed = (clk: number, other: number): boolean => {
        const c = lines[clk], d = lines[other], beat = d.at.length >= 2 ? clock(c, length) : undefined;
        if (!beat || d.at.length > 2 * beat.bursts.length + 1 || !beat.bursts.some(b => b.whole && b.to - b.from >= 15)) return false;
        const active = level(d, c.at[beat.bursts[0].from]);
        return beat.bursts.every(b => level(d, c.at[b.from]) === active && past(d, c.at[b.from]) === past(d, c.at[b.to]));
    };
    // of several partners the one that goes by the beats the most: a wave in step with the clock by chance turns seldom
    let pair: [number, number] | undefined, most = 0;
    for (let other = 0; other < lines.length; other++) {
        if (other === line) continue;
        const leads = locked(line, other), follows = locked(other, line), score = Math.max(leads, follows, framed(line, other) ? 1 : 0);
        if (score > most) { most = score; pair = follows > leads ? [other, line] : [line, other]; }
    }
    return pair;
}
