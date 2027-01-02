// Reading bytes off a captured trace: UART, 1-Wire and the NEC code of infrared remotes. Pure: samples in volts and the
// time between them in, words with their places out.

export interface Word { from: number; to: number; text: string; short?: string; byte?: number; bad?: boolean } // from/to in samples; short: for a narrow place

export interface Edge { at: number; high: boolean }
export interface Line { first: boolean; edges: Edge[] }

export type Parity = "none" | "even" | "odd";
export interface UartOptions { baud: number; parity: Parity; invert: boolean } // baud 0: found from the shortest pulse

export const BAUDS = [300, 600, 1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200, 230400, 460800, 921600];

let scratch = new Float64Array(0);
/** The values in rising order, in a buffer every call uses again: read it before the next one. */
export function inOrder(values: ArrayLike<number>): Float64Array {
    if (scratch.length < values.length) scratch = new Float64Array(values.length);
    const copy = scratch.subarray(0, values.length);
    copy.set(values);
    return copy.sort();
}

/** The trace as a logic line: the level changes, with a hysteresis around the middle of its swing. Undefined: no swing. */
export function edges(volts: ArrayLike<number>, swing = 0.3): Line | undefined {
    let lo = Infinity, hi = -Infinity;
    for (let i = 0; i < volts.length; i++) { const v = volts[i]; if (v < lo) lo = v; if (v > hi) hi = v; }
    if (!(hi - lo >= swing)) return undefined;
    const up = lo + (hi - lo) * 0.6, down = lo + (hi - lo) * 0.4;
    let high = volts[0] > (lo + hi) / 2;
    const first = high, out: Edge[] = [];
    for (let i = 1; i < volts.length; i++) {
        const v = volts[i];
        if (high ? v < down : v > up) {
            high = !high;
            out.push({ at: i, high });
        }
    }
    return { first, edges: out };
}

/** The level of the line at a sample, for readers that go forward only. `flip`: the line is read inverted. */
function reader(line: Line, flip: boolean): (at: number) => boolean {
    let next = 0, level = line.first !== flip;
    return at => {
        while (next < line.edges.length && line.edges[next].at <= at) level = line.edges[next++].high !== flip;
        return level;
    };
}

const hex = (b: number) => b.toString(16).toUpperCase().padStart(2, "0");
const ascii = (b: number) => b >= 0x20 && b < 0x7F ? ` '${String.fromCharCode(b)}'` : "";

/** The bit rate the pulses of a line speak: the shortest one is a bit; a standard rate within 5 % is taken for it. */
export function findBaud(line: { edges: Edge[] }, dt: number): number {
    let shortest = Infinity;
    for (let i = 1; i < line.edges.length; i++) {
        const w = line.edges[i].at - line.edges[i - 1].at;
        if (w >= 3 && w < shortest) shortest = w; // one or two samples are a glitch, not a bit
    }
    if (!Number.isFinite(shortest)) return 0;
    // every pulse is a whole number of bits: their sum over the sum of bits tells the width far better than one pulse
    let width = 0, bits = 0;
    for (let i = 1; i < line.edges.length; i++) {
        const w = line.edges[i].at - line.edges[i - 1].at, n = Math.round(w / shortest);
        if (n >= 1 && n <= 10) { width += w; bits += n; }
    }
    const raw = 1 / (width / bits * dt);
    return BAUDS.find(b => Math.abs(raw - b) < b * 0.05) ?? Math.round(raw);
}

/** A frame read before: the sample of its start bit, which may lie before the capture, and its byte. */
export interface Known { at: number; byte: number }

/** A code of `Frames`: the byte, with these bits where the frame has no stop bit or a wrong parity. */
export const BROKEN = 0x100, WRONG = 0x200;

/** The frames of a line as numbers, for what tries many settings and words none of them. */
export interface Frames {
    starts: number[]; codes: number[];
    line?: Line;
    baud: number; bit: number; bits: number; // samples of a bit, bits of a frame
    note?: string; step?: number;
}

/** `step`: the sample from which the frames are certainly in step, 0: the capture does not say. `line` - edges( volts ),
    found once for the many settings a trace is tried with. */
export function uartFrames(volts: ArrayLike<number>, dt: number, o: UartOptions, line = edges(volts)): Frames {
    const none = (note: string, baud = 0): Frames => ({ starts: [], codes: [], baud, bit: 0, bits: 0, note });
    if (!line) return none("no signal");
    const flip = o.invert;
    const baud = o.baud || findBaud(line, dt);
    if (!baud) return none("no signal");
    const bit = 1 / (baud * dt); // samples
    if (bit < 3) return none("too slow a time base", baud);
    const data = 8, frame = 1 + data + (o.parity === "none" ? 0 : 1) + 1;
    const falls: number[] = [], rises: number[] = []; // a start bit is a fall of an idle ( high ) line
    for (const e of line.edges) (e.high !== flip ? rises : falls).push(e.at);
    /** The frames read with the fall `first` taken for a start bit. idle: the shortest high before a start bit, where
        the frames are many enough for it to say something. */
    const frames = (first: number): { starts: number[]; codes: number[]; bad: number; broken: number; idle: number } => {
        const level = reader(line, flip), starts: number[] = [], codes: number[] = [];
        let free = 0, bad = 0, broken = 0; // free: the sample from which a start bit may begin; broken: stop bits missing
        let idle = Infinity, rose = -1, r = 0;
        for (let f = first; f < falls.length; f++) {
            const start = falls[f];
            if (start < free) continue;
            if (start + bit * (frame - 0.4) >= volts.length) break;
            if (level(start + bit * 0.5)) continue; // a glitch
            while (r < rises.length && rises[r] < start) rose = rises[r++];
            if (starts.length && rose >= 0) idle = Math.min(idle, start - rose);
            let byte = 0, ones = 0;
            for (let i = 0; i < data; i++) if (level(start + bit * (1.5 + i))) { byte |= 1 << i; ones++; }
            let wrong = false;
            if (o.parity !== "none") wrong = ((ones + (level(start + bit * (1.5 + data)) ? 1 : 0)) & 1) !== (o.parity === "even" ? 0 : 1);
            const stop = level(start + bit * (frame - 0.5));
            starts.push(start);
            codes.push(byte | (stop ? 0 : BROKEN) | (wrong ? WRONG : 0));
            if (wrong || !stop) bad++;
            if (!stop) broken++;
            free = start + bit * (frame - 0.5);
        }
        return { starts, codes, bad, broken, idle: starts.length >= 8 ? idle : 0 };
    };
    const firstFall = frames(0);
    let best = firstFall;
    // where no pause tells where a byte begins the first fall may be one within a byte: of the falls of two frames the
    // one is taken that reads with the fewest errors, and among those the one that is never short of idle before a
    // start bit - a true one has a whole stop bit there, one taken within a byte has sometimes less
    // ( a single wrong parity with every stop bit in place is a damaged byte, not a wrong start )
    if (firstFall.broken || firstFall.bad !== 1)
        for (let f = 1; f < falls.length && falls[f] < falls[0] + bit * frame * 2; f++) {
            const other = frames(f);
            if (!other.starts.length || other.starts.length < firstFall.starts.length - 2) continue;
            const longer = other.idle - best.idle;
            if (other.bad < best.bad || other.bad === best.bad && (longer > bit * 0.25 || longer >= -bit * 0.25 && other.starts.length > best.starts.length)) best = other;
        }
    // a line high for a whole frame holds no start bit in it: the fall that ends it is one. Before the first such fall a
    // capture that began within a byte may be read from the wrong bit
    let step = 0, rose = line.first !== flip ? 0 : -1;
    for (const e of line.edges)
        if (e.high !== flip) rose = e.at;
        else if (rose >= 0 && e.at - rose >= bit * frame) { step = e.at; break; }
    return { starts: best.starts, codes: best.codes, line, baud, bit, bits: frame, step };
}

/** The frames as words with their places; `known` - frames read before, told of the part that is not yet in step. */
export function uart(volts: ArrayLike<number>, dt: number, o: UartOptions, known: readonly Known[] = []): { words: Word[]; baud: number; note?: string; step?: number } {
    const r = uartFrames(volts, dt, o), line = r.line;
    if (!line) return { words: [], baud: r.baud, note: r.note };
    const { baud, bit, bits: frame, step } = r as Frames & { step: number }, data = 8;
    const word = (start: number, byte: number, stop: boolean, wrong: boolean): Word => ({ from: start, to: start + bit * frame, byte, short: byte >= 0x20 && byte < 0x7F ? String.fromCharCode(byte) : hex(byte), text: hex(byte) + ascii(byte) + (stop ? wrong ? " parity!" : "" : " frame!"), bad: wrong || !stop });
    let words = r.starts.map((start, i) => word(start, r.codes[i] & 0xFF, !(r.codes[i] & BROKEN), !!(r.codes[i] & WRONG)));
    if (step && known.length) {
        const flip = o.invert, again = reader(line, flip), seen: Word[] = [];
        let next = -Infinity;
        for (const k of known) { // in the order of the line
            const start = k.at < 0 ? k.at : line.edges.find(e => e.high === flip && Math.abs(e.at - k.at) <= bit * 0.3)?.at;
            if (start === undefined || start >= step || start < next) continue;
            const bits = [0];
            for (let i = 0; i < data; i++) bits.push(k.byte >> i & 1);
            if (o.parity !== "none") bits.push((bits.reduce((a, b) => a + b, 0) + (o.parity === "odd" ? 1 : 0)) & 1);
            bits.push(1);
            let checked = 0, agrees = true;
            for (let i = 0; i < bits.length && agrees; i++) {
                const at = start + bit * (i + 0.5);
                if (at < 0 || at >= volts.length) continue;
                checked++;
                agrees = again(at) === (bits[i] === 1);
            }
            if (!agrees || !checked) continue; // a frame cut by the start of the capture is judged by what is left of it
            seen.push(word(start, k.byte, true, false));
            next = start + bit * (frame - 0.5);
        }
        // the message seen before: of what came before the line was in step only what agrees with it is told
        if (seen.length) words = [...seen, ...words.filter(w => w.from >= step)];
    }
    return { words, baud, step };
}

/**
 * The messages that are whole in a capture, a message being bytes with no pause of a byte's time between them. One that
 * may have begun before the capture or go on after it is left out: a log of pieces says nothing.
 */
export function messages(words: readonly Word[], bit: number, length: number, step = 0): Word[][] {
    const pause = bit * 10, out: Word[][] = [];
    let from = 0;
    for (let i = 1; i <= words.length; i++) {
        if (i < words.length && words[i].from - words[i - 1].to < pause) continue;
        const first = words[from], last = words[i - 1];
        // the first one: after the fall that ended a long quiet, or far enough in for a cut byte and a pause
        const began = from > 0 || (first.from >= 0 && ((step > 0 && first.from >= step - 1) || first.from >= pause * 2));
        const ended = i < words.length || length - last.to >= pause * 2;
        if (began && ended) out.push(words.slice(from, i));
        from = i;
    }
    return out;
}

/** What a capture of a line that sends without pauses can still tell: no message is whole on any capture, so what lies
    between the first word and the last is taken as a piece. Nothing for a line that pauses: `step` was found or a
    message is whole. */
export function piece(words: readonly Word[], whole: readonly Word[][], step = 0): Word[] {
    return !step && !whole.length && words.length > 2 ? words.slice(1, -1) : [];
}

export function oneWire(volts: ArrayLike<number>, dt: number): { words: Word[]; note?: string } {
    const line = edges(volts);
    if (!line) return { words: [], note: "no signal" };
    if (dt > 8e-6) return { words: [], note: "too slow a time base" };
    const words: Word[] = [];
    let fell = -1, byte = 0, bits = 0, byteFrom = 0, resetEnd = -1;
    for (const e of line.edges) {
        if (!e.high) { fell = e.at; continue; }
        if (fell < 0) continue;
        const low = (e.at - fell) * dt;
        if (low > 400e-6) {
            words.push({ from: fell, to: e.at, text: "RESET" });
            resetEnd = e.at;
            bits = byte = 0;
        } else if (resetEnd >= 0 && (fell - resetEnd) * dt < 80e-6 && low > 50e-6) {
            words.push({ from: fell, to: e.at, text: "presence" });
            resetEnd = -1;
        } else if (low < 130e-6) { // a time slot: a short low is a one
            resetEnd = -1;
            if (!bits) byteFrom = fell;
            if (low < 25e-6) byte |= 1 << bits;
            if (++bits === 8) {
                words.push({ from: byteFrom, to: e.at, byte, text: hex(byte) });
                bits = byte = 0;
            }
        }
    }
    return { words };
}

/** NEC: a leading 9 ms and 4.5 ms, then 32 bits; a repeat is 9 ms and 2.25 ms. A receiver module idles high. */
export function nec(volts: ArrayLike<number>, dt: number): { words: Word[]; note?: string } {
    const line = edges(volts);
    if (!line) return { words: [], note: "no signal" };
    const e = line.edges, words: Word[] = [];
    const near = (seconds: number, want: number) => Math.abs(seconds - want) < want * 0.3;
    // marks and spaces alternate; which level is a mark is told by the space after the 9 ms of a leader, not by the level
    // at the first sample: a capture may begin within a frame
    for (let i = 0; i + 2 < e.length; i++) {
        const mark = (e[i + 1].at - e[i].at) * dt, space = (e[i + 2].at - e[i + 1].at) * dt;
        if (!near(mark, 9e-3)) continue;
        if (near(space, 2.25e-3)) { words.push({ from: e[i].at, to: e[i + 2].at, text: "repeat" }); continue; }
        if (!near(space, 4.5e-3)) continue;
        let value = 0, n = 0, at = i + 2;
        for (; n < 32 && at + 2 < e.length; n++, at += 2) {
            const m = (e[at + 1].at - e[at].at) * dt, s = (e[at + 2].at - e[at + 1].at) * dt;
            if (!near(m, 562e-6)) break;
            if (near(s, 1687e-6)) value += 2 ** n;
            else if (!near(s, 562e-6)) break;
        }
        const bytes = [0, 8, 16, 24].map(shift => Math.floor(value / 2 ** shift) & 0xFF);
        if (n < 32) { words.push({ from: e[i].at, to: e[at].at, text: `cut after ${n} bits`, bad: true }); continue; }
        const command = (bytes[2] ^ bytes[3]) === 0xFF;
        // the extended code gives both address bytes to the address
        const address = (bytes[0] ^ bytes[1]) === 0xFF ? hex(bytes[0]) : hex(bytes[1]) + hex(bytes[0]);
        words.push({ from: e[i].at, to: e[at].at, byte: bytes[2], short: hex(bytes[2]), text: `addr ${address} cmd ${hex(bytes[2])}${command ? "" : " check!"}`, bad: !command });
        i = at - 1;
    }
    return { words };
}
