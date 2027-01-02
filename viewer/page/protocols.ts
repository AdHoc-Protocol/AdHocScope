// The protocols a logic analyzer reads. Each one gets the lines as one byte a sample, a line a bit ( the logic inputs
// as they are, or analog traces turned into bits ), which bit is which of its wires, and the samples a second; it gives
// words with their places. Pure.

import { bit, hex, i2c, spi } from "../core/buses.ts";
import { BAUDS, edges, findBaud, messages, nec, oneWire, uart, type Parity, type Word } from "./decode.ts";
import { checkLine } from "./line.ts";

export interface Options { mode?: number; lsbFirst?: boolean }
/** note: "coarse" - too few samples a bit for this protocol, the time base is to be shorter. */
export interface Reading { words: Word[]; note?: "coarse" }
export interface Protocol {
    id: string; name: string;
    /** The wires; the first `needs` of them it cannot do without. */
    wires: readonly string[]; needs: number;
    read(x: Uint8Array, rate: number, pins: readonly number[], o: Options): Reading;
}

// ------------------------------------------------------------------------------------------------ helpers

const words = (w: Word[], note?: Reading["note"]): Reading => note ? { words: w, note } : { words: w };
const word = (from: number, to: number, text: string, short?: string, bad?: boolean): Word => ({ from, to, text, ...(short === undefined ? {} : { short }), ...(bad ? { bad } : {}) });

/** The samples where a line changes, and its level before the first of them. */
function changes(x: Uint8Array, line: number): { first: number; at: number[] } {
    const at: number[] = [], first = bit(x, 0, line);
    for (let i = 1, was = first; i < x.length; i++) if (bit(x, i, line) !== was) { was ^= 1; at.push(i); }
    return { first, at };
}

/** The runs of one level that are whole: they began and ended within the record. */
function runs(x: Uint8Array, line: number): { from: number; to: number; level: number }[] {
    const c = changes(x, line), out: { from: number; to: number; level: number }[] = [];
    for (let i = 1; i < c.at.length; i++) out.push({ from: c.at[i - 1], to: c.at[i], level: (c.first + i) & 1 });
    return out;
}

/** The samples where a line turns to `level`. */
function turns(x: Uint8Array, line: number, level: number): number[] {
    const out: number[] = [];
    for (let i = 1; i < x.length; i++) if (bit(x, i, line) === level && bit(x, i - 1, line) !== level) out.push(i);
    return out;
}

/** A line as volts, for the readers that work on a trace. */
function volts(x: Uint8Array, line: number): Float32Array {
    const out = new Float32Array(x.length);
    for (let i = 0; i < x.length; i++) if (x[i] >> line & 1) out[i] = 3.3;
    return out;
}

/** The bytes of a serial line at a speed and a format that are given. */
const serial = (x: Uint8Array, rate: number, line: number, baud: number, parity: Parity = "none", invert = false): Word[] =>
    uart(volts(x, line), 1 / rate, { baud, parity, invert }).words;

/** The bytes of a serial line, speed, format and polarity told by the line itself. */
function heard(x: Uint8Array, rate: number, line: number): { words: Word[]; baud: number; coarse: boolean } {
    const v = volts(x, line), set = checkLine(v, 1 / rate, { ac: false, clipped: false }).setting;
    if (!set) return { words: [], baud: 0, coarse: false };
    const read = uart(v, 1 / rate, set);
    return { words: read.words, baud: read.baud, coarse: rate / read.baud < 4 };
}

export function crc15(bits: readonly number[]): number {
    let c = 0;
    for (const b of bits) { const top = b ^ c >> 14 & 1; c = c << 1 & 0x7FFF; if (top) c ^= 0x4599; }
    return c;
}
/** The reflected CRC-16 of Modbus and USB, from 0xFFFF. */
export function crc16(bytes: readonly number[]): number {
    let c = 0xFFFF;
    for (const b of bytes) { c ^= b; for (let i = 0; i < 8; i++) c = c & 1 ? c >>> 1 ^ 0xA001 : c >>> 1; }
    return c;
}
/** The CRC-8 of DVB-S2, as CRSF takes it: polynomial D5 from 0, the high bit first. */
export function crc8d5(bytes: readonly number[]): number {
    let c = 0;
    for (const b of bytes) { c ^= b; for (let i = 0; i < 8; i++) c = c & 0x80 ? (c << 1 ^ 0xD5) & 0xFF : c << 1 & 0xFF; }
    return c;
}
export function crc5(value: number, bits: number): number {
    let c = 0x1F;
    for (let i = 0; i < bits; i++) { const top = (c ^ value >> i) & 1; c >>>= 1; if (top) c ^= 0x14; }
    return c ^ 0x1F;
}

// ------------------------------------------------------------------------------------------------ buses with a clock

const readI2c: Protocol["read"] = (x, _rate, [scl, sda]) => {
    const out: Word[] = [];
    for (const m of i2c(x, scl, sda)) {
        out.push(word(m.at, m.places[0][0], m.restart ? "restart" : "start", "S"));
        const bytes = [m.address << 1 | +m.read, ...m.data];
        m.places.forEach(([from, to], i) => {
            const nak = m.nak[i] && !(m.read && i === bytes.length - 1); // the reader ends a read with no acknowledge
            const text = i ? hex(bytes[i]) : `${hex(m.address)} ${m.read ? "R" : "W"}`;
            out.push(word(from, to, nak ? `${text} NAK` : text, i ? hex(bytes[i]) : hex(m.address), nak));
        });
        if (m.end !== undefined) out.push(word(m.places[m.places.length - 1][1], m.end, "stop", "P"));
    }
    return words(out);
};

const readSpi: Protocol["read"] = (x, _rate, [clk, mosi, miso, cs], o) => {
    const used = (p: number) => p < 0 ? undefined : p;
    const out: Word[] = [];
    for (const t of spi(x, { clk, mosi: used(mosi), miso: used(miso), cs: used(cs), mode: o.mode, lsbFirst: o.lsbFirst }).transfers)
        t.places.forEach(([from, to], i) => {
            const a = t.mosi[i], b = t.miso[i], parts = [a === undefined ? "" : hex(a), b === undefined ? "" : hex(b)].filter(Boolean);
            out.push(word(from, to, parts.join(" / "), parts[0]));
        });
    return words(out);
};

/** Standard I2S: a word begins one clock after the word select turns, the high bit first; low - left, high - right. */
const readI2s: Protocol["read"] = (x, _rate, [sck, ws, sd]) => {
    const out: Word[] = [];
    let side = -1, bits: number[] = [], from = 0, whole = false;
    for (const i of turns(x, sck, 1)) {
        const now = bit(x, i, ws), value = bit(x, i, sd);
        if (side < 0) side = now;
        if (!bits.length) from = i;
        bits.push(value);
        if (now === side) continue;
        if (whole && bits.length > 1 && bits.length <= 32) { // this bit is the last one of the word before
            let v = 0;
            for (const b of bits) v = v * 2 + b;
            if (bits[0]) v -= 2 ** bits.length;
            out.push(word(from, i, `${side ? "R" : "L"} ${v}`, `${v}`));
        }
        side = now; bits = []; whole = true;
    }
    return words(out);
};

const TAP = [ // state: [ TMS 0, TMS 1 ]; 0 reset, 1 idle, 2.. DR, 9.. IR
    [1, 0], [1, 2], [3, 9], [4, 5], [4, 5], [6, 8], [6, 7], [4, 8], [1, 2], [10, 0], [11, 12], [11, 12], [13, 15], [13, 14], [11, 15], [1, 2]];

/** Bits, the first one the lowest, as hexadecimal. */
function lsbHex(bits: readonly number[]): string {
    let out = "";
    for (let i = 0; i < bits.length; i += 4) out = (bits[i] | (bits[i + 1] ?? 0) << 1 | (bits[i + 2] ?? 0) << 2 | (bits[i + 3] ?? 0) << 3).toString(16).toUpperCase() + out;
    return out;
}

const readJtag: Protocol["read"] = (x, _rate, [tck, tms, tdi, tdo]) => {
    const out: Word[] = [];
    let state = 1, ones = 0, from = 0;
    const into: number[] = [], back: number[] = [];
    for (const i of turns(x, tck, 1)) {
        const mode = bit(x, i - 1, tms);
        if (state === 4 || state === 11) { // Shift-DR, Shift-IR: the bit moves on this edge
            if (!into.length) from = i;
            into.push(bit(x, i - 1, tdi));
            if (tdo >= 0) back.push(bit(x, i - 1, tdo));
            if (mode) {
                const name = state === 4 ? "DR" : "IR";
                out.push(word(from, i, `${name}[${into.length}] ${lsbHex(into)}${tdo >= 0 ? ` / ${lsbHex(back)}` : ""}`, `${name} ${lsbHex(into)}`));
                into.length = back.length = 0;
            }
        }
        ones = mode ? ones + 1 : 0;
        if (ones === 5) { out.push(word(i, i, "test-logic reset", "TLR")); state = 0; into.length = back.length = 0; }
        else state = TAP[state][mode];
    }
    return words(out);
};

const DP_READ = ["IDCODE", "CTRL/STAT", "RESEND", "RDBUFF"], DP_WRITE = ["ABORT", "CTRL/STAT", "SELECT", "reserved"];

const readSwd: Protocol["read"] = (x, _rate, [swclk, swdio]) => {
    const edge = turns(x, swclk, 1), b = edge.map(i => bit(x, i - 1, swdio)), out: Word[] = [];
    const take = (from: number, n: number) => { let v = 0; for (let i = 0; i < n; i++) v += b[from + i] * 2 ** i; return v; };
    for (let i = 0; i + 8 < b.length;) {
        let ones = 0;
        while (b[i + ones] === 1) ones++;
        if (ones >= 50) { out.push(word(edge[i], edge[i + ones - 1], "line reset", "RESET")); i += ones; continue; }
        // start, APnDP, RnW, A2, A3, parity, stop, park
        const [start, ap, rnw, a2, a3, parity, stop, park] = b.slice(i, i + 8);
        if (!(start && !stop && park && (ap ^ rnw ^ a2 ^ a3) === parity)) { i++; continue; }
        const ack = take(i + 9, 3), at = a2 | a3 << 1;
        const reg = ap ? `AP ${hex(at * 4, 1)}` : `DP ${(rnw ? DP_READ : DP_WRITE)[at]}`;
        if (i + 12 > b.length) break;
        out.push(word(edge[i], edge[i + 7], `${reg} ${rnw ? "read" : "write"}`, reg));
        const answer = ack === 1 ? "OK" : ack === 2 ? "WAIT" : ack === 4 ? "FAULT" : "no answer";
        out.push(word(edge[i + 9], edge[i + 11], answer, answer, ack !== 1));
        if (ack !== 1) { i += 12; continue; }
        const data = i + (rnw ? 12 : 13); // a write gets the line back first
        if (data + 33 > b.length) break;
        const v = take(data, 32);
        let sum = 0;
        for (let k = 0; k < 32; k++) sum ^= b[data + k];
        out.push(word(edge[data], edge[data + 32], hex(v, 8) + (sum === b[data + 32] ? "" : " parity!"), hex(v, 8), sum !== b[data + 32]));
        i = data + 33 + (rnw ? 1 : 0);
    }
    return words(out);
};

/** Device to host and back: a bit is taken as the clock falls; start 0, eight bits the lowest first, odd parity, stop 1. */
const readPs2: Protocol["read"] = (x, rate, [clk, data]) => {
    const out: Word[] = [];
    let bits: number[] = [], from = 0, last = 0;
    for (const i of turns(x, clk, 0)) {
        if (bits.length && i - last > rate * 150e-6) bits = [];
        last = i;
        const b = bit(x, i, data);
        if (!bits.length) { if (b) continue; from = i; }
        bits.push(b);
        if (bits.length < 11) continue;
        let v = 0, sum = 0;
        for (let k = 0; k < 8; k++) { v |= bits[1 + k] << k; sum ^= bits[1 + k]; }
        const bad = (sum ^ bits[9]) !== 1 || !bits[10];
        out.push(word(from, i, bad ? `${hex(v)} error` : hex(v), hex(v), bad));
        bits = [];
    }
    return words(out);
};

/** A management frame of an Ethernet PHY. `at`: the beat of its first start bit; `preamble`: the ones before it;
    `ok`: the turnaround is as it has to be ( of a read: the PHY answered ). */
export interface Mdio { at: number; preamble: number; c45: boolean; op: number; read: boolean; phy: number; reg: number; data: number; ok: boolean }

/** The frames in the bits of MDIO, one a rising edge of MDC: 32 ones, a start of two bits, the operation, five bits of
    the PHY, five of the register, a turnaround of two and 16 of data, all with the high bit first. A preamble may be
    cut by the start of the record, or left out after a frame. */
export function mdioFrames(b: readonly number[]): Mdio[] {
    const out: Mdio[] = [], take = (from: number, n: number) => { let v = 0; while (n--) v = v * 2 + b[from++]; return v; };
    for (let k = 0, ones = 0, end = -1; k + 32 <= b.length; k++) {
        if (b[k]) { ones++; continue; }
        const preamble = ones;
        ones = 0;
        if (!(preamble >= 32 || preamble && (preamble === k || end >= 0 && preamble === k - end))) continue;
        const c45 = !b[k + 1], op = take(k + 2, 2);
        if (!c45 && op !== 1 && op !== 2) continue;
        const read = c45 ? op >= 2 : op === 2;
        const ok = !b[k + 15] && (read || !!b[k + 14]);
        out.push({ at: k, preamble, c45, op, read, phy: take(k + 4, 5), reg: take(k + 9, 5), data: take(k + 16, 16), ok });
        end = k + 32;
        k += 31;
    }
    return out;
}

/** The registers every PHY has ( clause 22 ). */
const PHY_REGISTERS: Record<number, string> = { 0: "BMCR", 1: "BMSR", 2: "PHYID1", 3: "PHYID2", 4: "ANAR", 5: "ANLPAR", 6: "ANER", 9: "GBCR", 10: "GBSR" };
const C45_OPS = ["address", "write", "read+", "read"];

/** MDC, MDIO: what both ends put is read just before the clock rises. */
const readMdio: Protocol["read"] = (x, _rate, [mdc, mdio]) => {
    const edge = turns(x, mdc, 1), out: Word[] = [];
    for (const f of mdioFrames(edge.map(i => bit(x, i - 1, mdio)))) {
        const at = (from: number, to: number, text: string, short: string, bad?: boolean) => out.push(word(edge[f.at + from], edge[f.at + to], text, short, bad));
        const op = f.c45 ? `C45 ${C45_OPS[f.op]}` : f.read ? "read" : "write";
        at(0, 3, op, f.read ? "R" : f.c45 && !f.op ? "A" : "W");
        at(4, 8, `PHY ${f.phy}`, `${f.phy}`);
        const name = f.c45 ? undefined : PHY_REGISTERS[f.reg];
        at(9, 13, f.c45 ? `dev ${f.reg}` : name ? `reg ${f.reg} ${name}` : `reg ${f.reg}`, `${f.reg}`);
        const value = `0x${hex(f.data, 4)}`;
        at(16, 31, f.ok ? value : f.read ? "no answer" : `${value} turnaround error`, hex(f.data, 4), !f.ok);
    }
    return words(out);
};

const KEYS = ["0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "*", "#", "A", "B", "C", "D"];

/** Wiegand: D0 and D1 rest high, a short low on D0 is a 0, on D1 a 1. A frame ends with 25 ms of silence. Of 26 and 34
    bits the first makes the ones of the first half even, the last makes those of the second half odd. */
const readWiegand: Protocol["read"] = (x, rate, [d0, d1]) => {
    const pulses = [d0, d1].flatMap((line, value) => runs(x, line).filter(r => !r.level).map(r => ({ from: r.from, to: r.to, value }))).sort((a, b) => a.from - b.from);
    const out: Word[] = [];
    let frame: typeof pulses = [], broken = false;
    const close = () => {
        const n = frame.length, b = frame.map(p => p.value);
        const number = (from: number, to: number) => { let v = 0; for (let i = from; i < to; i++) v = v * 2 + b[i]; return v; };
        const ones = (from: number, to: number) => { let k = 0; for (let i = from; i < to; i++) k += b[i]; return k; };
        const tell = (from: number, to: number, text: string, short: string, bad?: boolean) => out.push(word(frame[from].from, frame[to].to, text, short, bad));
        if (broken) tell(0, n - 1, "both lines low", "!", true);
        else if (n === 26 || n === 34) {
            const card = n === 26 ? 9 : 17, good = ones(0, n / 2) % 2 === 0 && ones(n / 2, n) % 2 === 1;
            tell(0, 0, `${n} bits`, `${n}`);
            tell(1, card - 1, `facility ${number(1, card)}`, `${number(1, card)}`);
            tell(card, n - 2, `card ${number(card, n - 1)}`, `${number(card, n - 1)}`);
            tell(n - 1, n - 1, good ? "parity ok" : "parity error", good ? "P" : "!", !good);
        } else if (n === 4 || n === 8 && number(0, 4) === 15 - number(4, 8)) { // a key of a keypad, alone or with its inverse
            const key = KEYS[number(n - 4, n)];
            tell(0, n - 1, `key ${key}`, key);
        } else if (n) {
            let digits = "";
            for (let i = n; i > 0; i -= 4) digits = number(Math.max(0, i - 4), i).toString(16).toUpperCase() + digits;
            tell(0, n - 1, `${n} bits ${digits}`, `${n}`);
        }
        frame = [];
        broken = false;
    };
    for (const p of pulses) {
        if (p.to - p.from > rate * 1e-3) { close(); out.push(word(p.from, p.to, "pulse too long", "!", true)); continue; }
        const last = frame[frame.length - 1];
        if (last && p.from - last.to > rate * 25e-3) close();
        else if (last && p.from < last.to) broken = true;
        frame.push(p);
    }
    close();
    return words(out.sort((a, b) => a.from - b.from), rate < 50_000 ? "coarse" : undefined);
};

/** A clock and whatever stands on the other seven lines as it rises. */
const readParallel: Protocol["read"] = (x, _rate, [clk]) => {
    const at = turns(x, clk, 1);
    return words(at.map((i, k) => {
        const v = x[i] & ~(1 << clk) & 0xFF;
        return word(i, at[k + 1] ?? i, hex(v));
    }));
};

// ------------------------------------------------------------------------------------------------ one wire with its own time

const CAN_RATES = [10_000, 20_000, 50_000, 83_333, 100_000, 125_000, 250_000, 500_000, 800_000, 1_000_000];

/** Classic CAN off the receive line of a transceiver: a dominant bit is low. */
const readCan: Protocol["read"] = (x, rate, [rx]) => {
    const whole = runs(x, rx).filter(r => r.to - r.from >= 2);
    if (!whole.length) return words([]);
    // the bit time from the runs of the frames, shortest first: each longer one is counted with what is known by then
    const lengths = whole.map(r => r.to - r.from).sort((a, b) => a - b);
    let width = 0, count = 0, unit = lengths[0];
    for (const length of lengths) {
        const n = Math.round(length / unit);
        if (n > 5) break; // the quiet between frames
        width += length; count += n; unit = width / count;
    }
    const told = rate / unit, baud = CAN_RATES.find(b => Math.abs(told - b) < b * 0.06) ?? told, size = rate / baud;
    if (size < 3) return words([], "coarse");
    const falls = turns(x, rx, 0), rises = turns(x, rx, 1), out: Word[] = [];
    let free = 0;
    for (let f = 0, r = 0; f < falls.length; f++) {
        const sof = falls[f];
        if (sof < free) continue;
        while (r < rises.length && rises[r] < sof) r++;
        if (sof - (r ? rises[r - 1] : 0) < size * 7) continue; // a frame begins after a quiet bus
        let next = f, at = sof + size * 0.6, last = 0, same = 0, broken = false, end = sof;
        const seen: number[] = [];
        /** The next bit of the bus, the edges to dominant keeping the time. */
        const raw = (): number => {
            // only an edge before the point of reading is of this bit: a later one begins the next
            while (next + 1 < falls.length && falls[next + 1] < at) at = falls[++next] + size * 0.6;
            const i = Math.round(at);
            if (i >= x.length) { broken = true; return 1; }
            end = i; at += size;
            return bit(x, i, rx);
        };
        /** The next bit of the frame: after five alike one that only keeps the time is left out. */
        const stuffed = (): number => {
            let b = raw();
            if (same === 5) { if (b === last) broken = true; same = 1; last = b; b = raw(); }
            same = b === last ? same + 1 : 1;
            last = b;
            seen.push(b);
            return b;
        };
        const field = (n: number) => { let v = 0; while (n--) v = v * 2 + stuffed(); return v; };
        const place = () => Math.round(end + size * 0.4);
        last = 1;
        if (stuffed()) continue; // no start of frame
        let id = field(11);
        let rtr = field(1);
        const long = field(1);
        if (long) { id = id * 0x40000 + field(18); rtr = field(1); field(2); }
        else if (field(1)) { out.push(word(sof, place(), "CAN FD: not read", "FD", true)); free = place(); continue; }
        const name = long ? `ID ${hex(id, 8)}x` : `ID ${hex(id, 3)}`;
        let from = sof;
        const tell = (text: string, short: string, bad?: boolean) => { out.push(word(from, place(), text, short, bad)); from = place(); };
        tell(rtr ? `${name} remote` : name, hex(id, long ? 8 : 3));
        const dlc = field(4);
        tell(`DLC ${dlc}`, `${dlc}`);
        for (let i = 0; i < (rtr ? 0 : Math.min(8, dlc)); i++) { const v = field(8); tell(hex(v), hex(v)); }
        const counted = crc15(seen), sent = field(15);
        if (same === 5) raw(); // the check sum ended on five alike: one bit more that only keeps the time
        if (broken) { tell("broken frame", "!", true); free = place(); continue; }
        tell(sent === counted ? "CRC" : "CRC error", "CRC", sent !== counted);
        raw(); // the delimiter
        const ack = raw();
        tell(ack ? "no ACK" : "ACK", ack ? "!" : "A", !!ack);
        free = Math.round(at + size);
    }
    return words(out, size < 4 ? "coarse" : undefined);
};

/** LIN: a long low, the byte 0x55 that tells the speed, the identifier with its two parities, data and their sum. */
const readLin: Protocol["read"] = (x, _rate, [line]) => {
    const falls = turns(x, line, 0), rises = turns(x, line, 1), out: Word[] = [];
    let free = 0, coarse = false;
    for (let f = 0, r = 0; f + 5 < falls.length; f++) {
        const brk = falls[f];
        if (brk < free) continue;
        while (r < rises.length && rises[r] <= brk) r++;
        const sync = falls.slice(f + 1, f + 6), size = (sync[4] - sync[0]) / 8;
        if (rises[r] === undefined || rises[r] - brk < size * 10.5 || sync.some((v, i) => i && Math.abs(v - sync[i - 1] - 2 * size) > size * 0.5)) continue;
        coarse ||= size < 4;
        out.push(word(brk, rises[r], "break", "BRK"), word(sync[0], Math.round(sync[0] + 10 * size), "sync", "SYNC"));
        const bytes: number[] = [], places: [number, number][] = [];
        let next = f + 6, start = Math.round(sync[0] + 10 * size);
        for (;;) {
            while (next < falls.length && falls[next] < start - size * 0.5) next++;
            const at = falls[next];
            if (at === undefined || bytes.length >= 10 || bytes.length && at - places[places.length - 1][1] > size * 14 || at + size * 9.5 >= x.length) break;
            if (!bit(x, Math.round(at + size * 9.5), line)) break; // no stop bit: the break of the next frame
            let v = 0;
            for (let i = 0; i < 8; i++) v |= bit(x, Math.round(at + size * (1.5 + i)), line) << i;
            bytes.push(v); places.push([at, Math.round(at + size * 10)]);
            start = Math.round(at + size * 9.5);
        }
        free = places.length ? places[places.length - 1][1] : start;
        if (!bytes.length) continue;
        const pid = bytes[0], id = pid & 0x3F, b = (i: number) => id >> i & 1;
        const good = pid >> 6 === ((b(0) ^ b(1) ^ b(2) ^ b(4)) | (b(1) ^ b(3) ^ b(4) ^ b(5) ^ 1) << 1);
        out.push(word(places[0][0], places[0][1], good ? `ID ${hex(id)}` : `ID ${hex(id)} parity!`, hex(id), !good));
        const sum = (from: number) => { let s = 0; for (let i = from; i < bytes.length - 1; i++) { s += bytes[i]; if (s > 255) s -= 255; } return ~s & 0xFF; };
        for (let i = 1; i < bytes.length; i++) {
            const [from, to] = places[i];
            if (i < bytes.length - 1 || bytes.length < 3) { out.push(word(from, to, hex(bytes[i]))); continue; }
            const kind = bytes[i] === sum(0) ? "enhanced" : bytes[i] === sum(1) ? "classic" : undefined;
            out.push(word(from, to, kind ? `sum ${hex(bytes[i])} ${kind}` : `sum ${hex(bytes[i])} error`, hex(bytes[i]), !kind));
        }
    }
    return words(out, coarse ? "coarse" : undefined);
};

/** USB at low speed, both wires: idle is D- high. */
const readUsb: Protocol["read"] = (x, rate, [dp, dm]) => {
    const size = rate / 1_500_000;
    if (size < 3) return words([], "coarse");
    const state = (i: number) => bit(x, i, dp) << 1 | bit(x, i, dm); // 1: J, 2: K, 0: end of packet
    const NAMES: Record<number, string> = { 1: "OUT", 9: "IN", 5: "SOF", 13: "SETUP", 3: "DATA0", 11: "DATA1", 2: "ACK", 10: "NAK", 14: "STALL" };
    const out: Word[] = [];
    for (let i = 1; i < x.length; i++) {
        if (!(state(i) === 2 && state(i - 1) === 1)) continue;
        const from = i, bits: number[] = [];
        let at = i + size * 0.5, was = 1, ones = 0, edge = i;
        for (;;) {
            const k = Math.round(at);
            if (k >= x.length) { bits.length = 0; break; }
            const s = state(k);
            if (s === 0 || s === 3) break;
            const b = s === was ? 1 : 0;
            if (ones === 6) ones = 0; // the bit that only keeps the time
            else { bits.push(b); ones = b ? ones + 1 : 0; }
            was = s; at += size;
            // the next change keeps the time
            for (let j = Math.max(edge + 1, Math.round(at - size)); j <= Math.round(at) && j < x.length; j++)
                if (state(j) !== state(j - 1) && state(j) !== 0) { edge = j; at = j + size * 0.5; break; }
        }
        const end = Math.round(at);
        i = Math.min(x.length - 1, end + Math.round(size * 2));
        if (bits.length < 16) continue;
        const bytes: number[] = [];
        for (let k = 8; k + 8 <= bits.length; k += 8) { let v = 0; for (let j = 0; j < 8; j++) v |= bits[k + j] << j; bytes.push(v); }
        const pid = bytes[0] & 0xF;
        if ((bytes[0] >> 4 ^ pid) !== 0xF || !NAMES[pid]) { out.push(word(from, end, "bad packet", "!", true)); continue; }
        const name = NAMES[pid], rest = bytes.slice(1);
        if (pid === 3 || pid === 11) {
            const data = rest.slice(0, -2), good = rest.length >= 2 && (crc16(data) ^ 0xFFFF) === (rest[rest.length - 2] | rest[rest.length - 1] << 8);
            out.push(word(from, end, [name, ...data.map(v => hex(v))].join(" ") + (good ? "" : " CRC error"), name, !good));
        } else if (rest.length === 2) {
            const v = rest[0] | rest[1] << 8, good = crc5(v, 11) === v >> 11;
            const what = pid === 5 ? `${v & 0x7FF}` : `${hex(v & 0x7F)}.${v >> 7 & 0xF}`;
            out.push(word(from, end, `${name} ${what}${good ? "" : " CRC error"}`, name, !good));
        } else out.push(word(from, end, name));
    }
    return words(out, size < 4 ? "coarse" : undefined);
};

/** Addressable LEDs ( WS2812 and its kin ): a long high is a one, a long low ends the chain; green, red, blue. */
const readWs2812: Protocol["read"] = (x, rate, [line]) => {
    if (rate < 3_800_000) return words([], "coarse");
    const out: Word[] = [];
    let v = 0, n = 0, led = 0, from = 0, last = 0;
    const c = changes(x, line);
    for (let i = c.first ? 1 : 0; i + 1 < c.at.length; i += 2) {
        const up = c.at[i], down = c.at[i + 1];
        if (up - last > rate * 40e-6 && last) { n = v = led = 0; }
        last = down;
        if ((down - up) / rate > 2e-6) { n = v = 0; continue; }
        if (!n) from = up;
        v = v * 2 + ((down - up) / rate > 0.55e-6 ? 1 : 0);
        if (++n < 24) continue;
        const rgb = hex((v >> 8 & 0xFF) << 16 | (v >> 16 & 0xFF) << 8 | v & 0xFF, 6);
        out.push(word(from, down, `${++led} #${rgb}`, `#${rgb}`));
        n = v = 0;
    }
    return words(out);
};

/** DHT11 and DHT22: the answer of 80 µs low and high, then 40 bits told by how long the line stays high. */
const readDht: Protocol["read"] = (x, rate, [line]) => {
    const r = runs(x, line), us = (i: number) => (r[i].to - r[i].from) / rate * 1e6, out: Word[] = [];
    for (let i = 0; i + 81 < r.length; i++) {
        if (r[i].level || us(i) < 65 || us(i) > 100 || us(i + 1) < 65 || us(i + 1) > 100) continue;
        const bytes = [0, 0, 0, 0, 0];
        for (let k = 0; k < 40; k++) bytes[k >> 3] |= (us(i + 3 + 2 * k) > 45 ? 1 : 0) << (7 - (k & 7));
        const good = (bytes[0] + bytes[1] + bytes[2] + bytes[3] & 0xFF) === bytes[4];
        // DHT22 counts tenths in two bytes: its humidity is never above 0x03E8; DHT11 puts whole numbers first
        const fine = bytes[0] <= 3;
        const rh = fine ? (bytes[0] << 8 | bytes[1]) / 10 : bytes[0] + bytes[1] / 10;
        const t = fine ? ((bytes[2] & 0x7F) << 8 | bytes[3]) / 10 * (bytes[2] & 0x80 ? -1 : 1) : bytes[2] + (bytes[3] & 0x7F) / 10;
        out.push(word(r[i].from, r[i + 81].to, good ? `${rh} %RH ${t} °C` : "checksum error", good ? `${t} °C` : "!", !good));
        i += 81;
    }
    return words(out);
};

/** DShot: sixteen pulses; three quarters of a bit high is a one. Throttle, the wish for telemetry, a sum of four bits. */
const readDshot: Protocol["read"] = (x, _rate, [line]) => {
    const up = turns(x, line, 1), down = turns(x, line, 0), out: Word[] = [];
    if (up.length < 16) return words(out);
    const period = up.slice(1).map((v, i) => v - up[i]).sort((a, b) => a - b)[up.length >> 1];
    if (period < 6) return words(out, "coarse");
    for (let i = 0, d = 0; i + 15 < up.length; i++) {
        if (i && up[i] - up[i - 1] < period * 1.5) continue;
        let v = 0, k = 0;
        for (; k < 16; k++) {
            const from = up[i + k];
            if (k && from - up[i + k - 1] > period * 1.5) break;
            while (d < down.length && down[d] < from) d++;
            if (down[d] === undefined) break;
            v = v * 2 + (down[d] - from > period * 0.55 ? 1 : 0);
        }
        if (k < 16) continue;
        const body = v >> 4, good = ((body ^ body >> 4 ^ body >> 8) & 0xF) === (v & 0xF);
        const throttle = v >> 5, text = `${throttle}${v & 0x10 ? " telemetry" : ""}${good ? "" : " CRC error"}`;
        out.push(word(up[i], down[d], text, `${throttle}`, !good));
        i += 15;
    }
    return words(out);
};

/** The pulses of a radio control servo: 0.5 to 2.5 ms high, repeated some 50 to 500 times a second. */
const readServo: Protocol["read"] = (x, rate, [line]) => {
    const up = turns(x, line, 1), down = turns(x, line, 0), out: Word[] = [];
    for (let i = 0, d = 0; i < up.length; i++) {
        while (d < down.length && down[d] < up[i]) d++;
        if (down[d] === undefined) break;
        const us = Math.round((down[d] - up[i]) / rate * 1e6), good = us >= 500 && us <= 2500;
        const hz = i + 1 < up.length ? ` ${Math.round(rate / (up[i + 1] - up[i]))} Hz` : "";
        out.push(word(up[i], down[d], `${us} µs${hz}${good ? "" : " out of range"}`, `${us}`, !good));
    }
    return words(out, rate < 100_000 ? "coarse" : undefined);
};

/** RC5: fourteen bits of 1.778 ms, each told by the way the line turns in its middle; a receiver idles high. */
const readRc5: Protocol["read"] = (x, rate, [line]) => {
    const size = rate * 1.778e-3, c = changes(x, line), idle = c.first, out: Word[] = [];
    let free = 0;
    for (let e = 0; e < c.at.length; e++) {
        const start = c.at[e];
        if (start < free || bit(x, start, line) === idle || start - (e ? c.at[e - 1] : 0) < size * 1.5) continue;
        let mid = start, v = 1, n = 1, next = e;
        for (; n < 14; n++) {
            mid += size;
            while (next < c.at.length && c.at[next] < mid - size * 0.25) next++;
            if (c.at[next] === undefined || c.at[next] > mid + size * 0.25) break; // no turn in the middle of a bit
            mid = c.at[next];
            v = v * 2 + (bit(x, mid, line) !== idle ? 1 : 0);
        }
        if (n < 14) continue;
        const address = v >> 6 & 0x1F, command = v & 0x3F | (v & 0x1000 ? 0 : 0x40);
        out.push(word(Math.max(0, Math.round(start - size / 2)), Math.round(mid + size / 2), `addr ${address} cmd ${command}${v & 0x800 ? " T" : ""}`, `${command}`));
        free = mid + size;
    }
    return words(out);
};

// ------------------------------------------------------------------------------------------------ protocols over a UART

const readUart: Protocol["read"] = (x, rate, [tx, rx]) => {
    const out: Word[] = [];
    let coarse = false;
    for (const [line, name] of [[tx, "TX"], [rx, "RX"]] as const) {
        if (line < 0) continue;
        const read = heard(x, rate, line);
        coarse ||= read.coarse;
        out.push(...read.words.map(w => rx < 0 ? w : { ...w, text: `${name} ${w.text}` }));
    }
    return words(out.sort((a, b) => a.from - b.from), coarse ? "coarse" : undefined);
};

const FUNCTIONS: Record<number, string> = { 1: "read coils", 2: "read inputs", 3: "read holding", 4: "read input registers", 5: "write coil", 6: "write register", 15: "write coils", 16: "write registers" };

/** Modbus RTU: a frame ends where the line is quiet for longer than a byte and a half. */
const readModbus: Protocol["read"] = (x, rate, [line]) => {
    const read = heard(x, rate, line), out: Word[] = [];
    if (!read.words.length) return words(out);
    const bit_ = rate / read.baud, frames: Word[][] = [[]];
    for (const w of read.words) {
        const last = frames[frames.length - 1];
        if (last.length && w.from - last[last.length - 1].to > bit_ * 20) frames.push([w]);
        else last.push(w);
    }
    for (const f of frames) {
        if (f.length < 4) { out.push(...f); continue; }
        const bytes = f.map(w => w.byte!), body = bytes.slice(0, -2), good = crc16(body) === (bytes[bytes.length - 2] | bytes[bytes.length - 1] << 8);
        out.push(word(f[0].from, f[0].to, `unit ${bytes[0]}`, `${bytes[0]}`));
        const fn = bytes[1] & 0x7F, name = FUNCTIONS[fn] ?? `function ${fn}`;
        out.push(word(f[1].from, f[1].to, bytes[1] & 0x80 ? `${name}: exception` : name, hex(bytes[1]), !!(bytes[1] & 0x80)));
        for (let i = 2; i < f.length - 2; i++) out.push(word(f[i].from, f[i].to, hex(bytes[i])));
        out.push(word(f[f.length - 2].from, f[f.length - 1].to, good ? "CRC" : "CRC error", "CRC", !good));
    }
    return words(out, read.coarse ? "coarse" : undefined);
};

/** DMX512: a break, then the start code and up to 512 channels at 250 kBd. */
const readDmx: Protocol["read"] = (x, rate, [line]) => {
    const size = rate / 250_000, out: Word[] = [];
    if (size < 3) return words(out, "coarse");
    const falls = turns(x, line, 0), rises = turns(x, line, 1);
    let inside = false, slot = 0, free = 0;
    for (let f = 0, r = 0; f < falls.length; f++) {
        const at = falls[f];
        if (at < free) continue;
        while (r < rises.length && rises[r] <= at) r++;
        if (rises[r] !== undefined && rises[r] - at >= size * 22) { out.push(word(at, rises[r], "break", "BRK")); inside = true; slot = 0; free = rises[r]; continue; }
        if (!inside || at + size * 9.5 >= x.length) continue;
        let v = 0;
        for (let i = 0; i < 8; i++) v |= bit(x, Math.round(at + size * (1.5 + i)), line) << i;
        const to = Math.round(at + size * 11), stop = bit(x, Math.round(at + size * 9.5), line);
        out.push(word(at, to, slot ? `${slot}: ${v}` : `start code ${hex(v)}`, `${v}`, !stop));
        slot++;
        free = Math.round(at + size * 9.5);
    }
    return words(out);
};

const MIDI = ["note off", "note on", "key pressure", "control", "program", "channel pressure", "pitch bend"];

const readMidi: Protocol["read"] = (x, rate, [line]) => {
    const bytes = serial(x, rate, line, 31_250), out: Word[] = [];
    let status = 0, data: number[] = [], from = 0;
    for (const w of bytes) {
        const b = w.byte!;
        if (b >= 0xF8) { out.push(word(w.from, w.to, b === 0xF8 ? "clock" : `real time ${hex(b)}`, hex(b))); continue; }
        if (b >= 0x80) {
            status = b; data = []; from = w.from;
            if (b >= 0xF0) out.push(word(w.from, w.to, b === 0xF0 ? "system exclusive" : b === 0xF7 ? "end of exclusive" : `system ${hex(b)}`, hex(b)));
            continue;
        }
        if (!status || status >= 0xF0) { out.push(word(w.from, w.to, hex(b))); continue; }
        if (!data.length && from < 0) from = w.from;
        data.push(b);
        const kind = (status >> 4) - 8, need = kind === 4 || kind === 5 ? 1 : 2;
        if (data.length < need) continue;
        const value = kind === 6 ? `${(data[0] | data[1] << 7) - 8192}` : data.join(" ");
        out.push(word(from, w.to, `ch${(status & 0xF) + 1} ${MIDI[kind]} ${value}`, value));
        data = []; from = -1; // the status byte runs on
    }
    return words(out);
};

/** SBUS of radio control receivers: 100 kBd, even parity, inverted; 16 channels of 11 bits in 25 bytes. */
function sbusWords(bytes: readonly Word[]): Word[] {
    const out: Word[] = [];
    for (let i = 0; i + 25 <= bytes.length; i++) {
        if (bytes[i].byte !== 0x0F || bytes[i + 24].byte !== 0) continue;
        let v = 0, have = 0, channel = 1;
        for (let k = 1; k <= 22; k++) {
            v |= bytes[i + k].byte! << have;
            have += 8;
            if (have < 11) continue;
            out.push(word(bytes[i + k - 1].from, bytes[i + k].to, `ch${channel++} ${v & 0x7FF}`, `${v & 0x7FF}`));
            v >>>= 11; have -= 11;
        }
        const flags = bytes[i + 23].byte!;
        out.push(word(bytes[i + 23].from, bytes[i + 24].to, flags & 8 ? "failsafe" : flags & 4 ? "frame lost" : "flags " + hex(flags), "F", !!(flags & 12)));
        i += 24;
    }
    return out;
}

const readSbus: Protocol["read"] = (x, rate, [line]) => words(sbusWords(serial(x, rate, line, 100_000, "even", true)));

const CRSF_SPEEDS = [115_200, 400_000, 416_666, 420_000, 921_600, 1_870_000, 3_750_000];
const CRSF_SYNC = [0xC8, 0xEA, 0xEC, 0xEE]; // to the flight controller, the radio, the receiver, the transmitter module
/** The kinds of frames that are told apart, with the length of their data where it is one. */
const CRSF_TYPES: Record<number, [name: string, length?: number]> = {
    0x02: ["GPS", 15], 0x07: ["vario", 2], 0x08: ["battery", 8], 0x14: ["link", 10], 0x16: ["channels", 22], 0x1E: ["attitude", 6], 0x21: ["flight mode"],
};
const CRSF_POWER = [0, 10, 25, 100, 500, 1000, 2000, 250, 50]; // mW

/** The frames of CRSF in the bytes of a line: an address, the length of what follows, the kind, the data, a CRC-8 of
    the kind and the data. A frame with a wrong sum is told only where its kind and length are right. */
function crsfWords(bytes: readonly Word[]): Word[] {
    const v = bytes.map(w => w.byte!), out: Word[] = [];
    for (let i = 0; i + 3 < v.length; i++) {
        const length = v[i + 1];
        if (!CRSF_SYNC.includes(v[i]) || length < 2 || length > 62 || i + 2 + length > v.length) continue;
        const type = v[i + 2], data = v.slice(i + 3, i + 1 + length), known = CRSF_TYPES[type];
        const good = crc8d5(v.slice(i + 2, i + 1 + length)) === v[i + 1 + length];
        if (!good && known?.[1] !== data.length) continue;
        /** A word over bytes `from` .. `to` of the data. */
        const tell = (from: number, to: number, text: string, short: string) => out.push(word(bytes[i + 3 + from].from, bytes[i + 3 + to].to, text, short));
        const u16 = (k: number) => data[k] << 8 | data[k + 1], s16 = (k: number) => u16(k) << 16 >> 16;
        const s32 = (k: number) => data[k] << 24 | data[k + 1] << 16 | data[k + 2] << 8 | data[k + 3];
        const name = known?.[0] ?? `type ${hex(type)}`;
        out.push(word(bytes[i].from, bytes[i + 2].to, name, name));
        if (known?.[1] !== undefined && known[1] !== data.length) tell(0, data.length - 1, `${data.length} bytes`, "?");
        else if (type === 0x16) // 16 channels of 11 bits, the low bit first
            for (let c = 0; c < 16; c++) {
                const at = c * 11 >> 3, value = (data[at] | data[at + 1] << 8 | (data[at + 2] ?? 0) << 16) >> (c * 11 & 7) & 0x7FF;
                tell(at, c * 11 + 10 >> 3, `ch${c + 1} ${value}`, `${value}`);
            }
        else if (type === 0x14) {
            const snr = (k: number) => data[k] << 24 >> 24;
            tell(0, 1, `RSSI ${-data[0]} / ${-data[1]} dBm`, `${-data[data[4] ? 1 : 0]}`);
            tell(2, 3, `LQ ${data[2]} % SNR ${snr(3)} dB`, `${data[2]}%`);
            tell(4, 6, `antenna ${data[4] + 1} mode ${data[5]} ${CRSF_POWER[data[6]] ?? "?"} mW`, `${CRSF_POWER[data[6]] ?? "?"}mW`);
            tell(7, 9, `down RSSI ${-data[7]} dBm LQ ${data[8]} % SNR ${snr(9)} dB`, `${data[8]}%`);
        } else if (type === 0x08) {
            const volts = (u16(0) / 10).toFixed(1), amps = (u16(2) / 10).toFixed(1), used = data[4] << 16 | data[5] << 8 | data[6];
            tell(0, 1, `${volts} V`, volts);
            tell(2, 3, `${amps} A`, amps);
            tell(4, 6, `${used} mAh`, `${used}`);
            tell(7, 7, `${data[7]} %`, `${data[7]}%`);
        } else if (type === 0x02) {
            const degrees = (k: number) => (s32(k) / 1e7).toFixed(7);
            tell(0, 3, `lat ${degrees(0)}°`, degrees(0));
            tell(4, 7, `lon ${degrees(4)}°`, degrees(4));
            tell(8, 9, `${(u16(8) / 10).toFixed(1)} km/h`, `${u16(8) / 10}`);
            tell(10, 11, `heading ${(u16(10) / 100).toFixed(2)}°`, `${u16(10) / 100}°`);
            tell(12, 13, `alt ${u16(12) - 1000} m`, `${u16(12) - 1000}m`);
            tell(14, 14, `${data[14]} satellites`, `${data[14]}`);
        } else if (type === 0x1E) // radians * 10000
            ["pitch", "roll", "yaw"].forEach((axis, k) => {
                const degrees = (s16(2 * k) / 10_000 * 180 / Math.PI).toFixed(1);
                tell(2 * k, 2 * k + 1, `${axis} ${degrees}°`, degrees);
            });
        else if (type === 0x07) tell(0, 1, `${(s16(0) / 100).toFixed(2)} m/s`, `${s16(0) / 100}`);
        else if (data.length) {
            const text = type === 0x21 ? String.fromCharCode(...data.slice(0, data.indexOf(0) < 0 ? data.length : data.indexOf(0))) : data.map(b => hex(b)).join(" ");
            tell(0, data.length - 1, text, text.slice(0, 4));
        }
        const sum = bytes[i + 1 + length];
        out.push(word(sum.from, sum.to, good ? "CRC" : "CRC error", "CRC", !good));
        i += 1 + length;
    }
    return out;
}

/** CRSF of radio control receivers and telemetry: 8N1, not inverted, 420 kBd in most; the speed is told by the line. */
const readCrsf: Protocol["read"] = (x, rate, [line]) => {
    const found = edges(volts(x, line));
    const told = found ? findBaud(found, 1 / rate) : 0;
    if (!told) return words([]);
    const near = CRSF_SPEEDS.reduce((a, b) => Math.abs(b - told) < Math.abs(a - told) ? b : a), baud = Math.abs(near / told - 1) < 0.04 ? near : told;
    return words(crsfWords(serial(x, rate, line, baud)), rate / baud < 4 ? "coarse" : undefined);
};

const isCapital = (c: string) => c >= "A" && c <= "Z" || c >= "0" && c <= "9";

/** "4807.038" and "N" - degrees and minutes as receivers write them - as degrees; undefined: not such a pair. */
function degrees(value: string, side: string): string | undefined {
    const dot = value.indexOf(".");
    if (side.length !== 1 || !"NSEW".includes(side) || dot < 3 || dot > 5 || [...value].some(c => c !== "." && !(c >= "0" && c <= "9"))) return undefined;
    const whole = +value.slice(0, dot - 2), minutes = +value.slice(dot - 2);
    return ((whole + minutes / 60) * (side === "S" || side === "W" ? -1 : 1)).toFixed(6);
}

/** The sentences of NMEA 0183 in the bytes of a line: "$" or "!", fields between commas, "*" and the exclusive or of
    what lies between as two hexadecimal digits, a line end. A sentence cut by the end of the record has no sum yet. */
function nmeaWords(bytes: readonly Word[]): Word[] {
    const out: Word[] = [], printed = (b: number) => b >= 0x20 && b < 0x7F && b !== 0x24 && b !== 0x21;
    for (let i = 0; i < bytes.length; i++) {
        if (bytes[i].byte !== 0x24 && bytes[i].byte !== 0x21) continue;
        let end = i + 1;
        while (end < bytes.length && printed(bytes[end].byte!)) end++;
        const text = String.fromCharCode(...bytes.slice(i + 1, end).map(w => w.byte!)), whole = bytes[end]?.byte === 13 || bytes[end]?.byte === 10;
        const star = text.lastIndexOf("*"), fields = (star < 0 ? text : text.slice(0, star)).split(",");
        if (fields[0].length < 3 || fields[0].length > 10 || ![...fields[0]].every(isCapital)) continue;
        /** A word over the characters `from` .. `to` ( not the last one ) of the sentence. */
        const tell = (from: number, to: number, said: string, short: string, bad?: boolean) => out.push(word(bytes[i + from].from, bytes[i + to].to, said, short, bad));
        for (let f = 0, at = 1; f < fields.length; at += fields[f++].length + 1) {
            const value = fields[f];
            if (!value) continue;
            const place = f + 1 < fields.length ? degrees(value, fields[f + 1]) : undefined;
            if (place === undefined) { tell(f ? at : 0, at + value.length - 1, f ? value : `$${value}`, value); continue; }
            tell(at, at + value.length + 1, `${value} ${fields[f + 1]} = ${place}°`, place);
            at += value.length + 1;
            f++;
        }
        if (whole) {
            let sum = 0;
            for (let k = 0; k < (star < 0 ? text.length : star); k++) sum ^= text.charCodeAt(k);
            if (star < 0) tell(text.length, text.length, "no checksum", "!", true);
            else {
                const good = text.slice(star + 1).toUpperCase() === hex(sum);
                tell(star + 1, text.length, good ? "checksum ok" : `checksum error, ${hex(sum)} computed`, good ? "OK" : "!", !good);
            }
        }
        i = end - 1;
    }
    return out;
}

const readNmea: Protocol["read"] = (x, rate, [line]) => {
    const read = heard(x, rate, line);
    return words(nmeaWords(read.words), read.coarse ? "coarse" : undefined);
};

/** What the bytes of a serial line carry, told only where their sums and frames leave no doubt: the protocol and its
    words in the place of the bytes. */
export function carried(bytes: readonly Word[], setting: { baud: number; parity: Parity; invert: boolean }): { id: string; name: string; words: Word[] } | undefined {
    const found = (id: string, w: Word[]) => ({ id, name: PROTOCOLS.find(p => p.id === id)!.name, words: w });
    if (setting.invert) { // SBUS alone: its speed, parity and polarity are all of its own
        if (setting.parity !== "even" || Math.abs(setting.baud / 100_000 - 1) > 0.03) return undefined;
        const sbus = sbusWords(bytes);
        return sbus.length && sbus.every(w => !w.bad || w.text === "failsafe" || w.text === "frame lost") ? found("sbus", sbus) : undefined;
    }
    if (setting.parity !== "none") return undefined;
    const nmea = nmeaWords(bytes);
    if (nmea.some(w => w.text === "checksum ok") && !nmea.some(w => w.bad)) return found("nmea", nmea);
    if (setting.baud < 100_000) return undefined;
    const crsf = crsfWords(bytes), sums = crsf.filter(w => w.text === "CRC").length;
    // one byte of a sum may fit by chance: a frame of channels or two frames of any kind
    return !crsf.some(w => w.bad) && (sums >= 2 || sums === 1 && crsf.some(w => w.text === "channels")) ? found("crsf", crsf) : undefined;
}

const ofTrace = (read: typeof oneWire): Protocol["read"] => (x, rate, [line]) => words(read(volts(x, line), 1 / rate).words);

// ------------------------------------------------------------------------------------------------ the list

const one = (id: string, name: string, read: Protocol["read"]): Protocol => ({ id, name, wires: ["line"], needs: 1, read });

export const PROTOCOLS: readonly Protocol[] = [
    { id: "uart", name: "UART", wires: ["TX", "RX"], needs: 1, read: readUart },
    { id: "i2c", name: "I²C", wires: ["SCL", "SDA"], needs: 2, read: readI2c },
    { id: "spi", name: "SPI", wires: ["CLK", "MOSI", "MISO", "CS"], needs: 2, read: readSpi },
    one("onewire", "1-Wire", ofTrace(oneWire)),
    one("can", "CAN", readCan),
    one("lin", "LIN", readLin),
    one("modbus", "Modbus RTU", readModbus),
    one("dmx", "DMX512", readDmx),
    one("midi", "MIDI", readMidi),
    one("sbus", "SBUS", readSbus),
    one("crsf", "CRSF", readCrsf),
    one("nmea", "NMEA 0183", readNmea),
    { id: "i2s", name: "I²S", wires: ["SCK", "WS", "SD"], needs: 3, read: readI2s },
    { id: "swd", name: "SWD", wires: ["SWCLK", "SWDIO"], needs: 2, read: readSwd },
    { id: "mdio", name: "MDIO", wires: ["MDC", "MDIO"], needs: 2, read: readMdio },
    { id: "wiegand", name: "Wiegand", wires: ["D0", "D1"], needs: 2, read: readWiegand },
    { id: "jtag", name: "JTAG", wires: ["TCK", "TMS", "TDI", "TDO"], needs: 3, read: readJtag },
    { id: "usb", name: "USB LS", wires: ["D+", "D−"], needs: 2, read: readUsb },
    { id: "ps2", name: "PS/2", wires: ["CLK", "DATA"], needs: 2, read: readPs2 },
    one("ws2812", "WS2812", readWs2812),
    one("dht", "DHT11/22", readDht),
    one("dshot", "DShot", readDshot),
    one("servo", "Servo PWM", readServo),
    one("nec", "IR NEC", ofTrace(nec)),
    one("rc5", "IR RC5", readRc5),
    { id: "parallel", name: "Parallel", wires: ["CLK"], needs: 1, read: readParallel },
];

export { BAUDS, messages };
