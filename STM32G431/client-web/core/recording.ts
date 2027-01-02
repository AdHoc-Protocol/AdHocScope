// A recording - a data file, however long - indexed so that any window of it is looked at at once: the page reads a
// file of the computer this way. The index keeps, for every BLOCK instants, where their
// packs are in the file and what each series amounts to; a window of many instants is drawn from that, a short one is
// read from the file again. It is built by reading the file once, or as the file is written.
// A series is an analog input or a digital line: input n is series n, the line PBn is series LINE0 + n.
// Nothing here knows the generated code: a Reader tells what the packs hold.

import { bitsOf, INPUTS } from "./inputs.ts";

export const LINE0 = INPUTS;

/** Instants of one pack: the volts of the inputs of `inputs`, one after another in each instant; the states of the port,
    of which the bits of `lines` mean something. The arrays may be longer and are filled again by the next pack. */
export interface Instants {
    count: number;
    inputs: number; volts: Float32Array;
    lines: number; states: Uint16Array;
}

/** What a reader of packs tells. `at` - where in the piece it was given the pack ends. */
export interface PackSink {
    /** A pack a window read on its own needs before it: 0 - Passport, 2 - Signature, which begins a file. */
    head(kind: number, at: number): void;
    /** `rate` instants a second, 0 - the stream stopped. */
    scale(rate: number, at: number): void;
    samples(data: Instants, at: number): void;
    lost(count: number, at: number): void;
    frame(data: Instants, rate: number, at: number): void;
    mark(unixMs: number, at: number): void;
}

/** A new parser of the packs of a data file: the pieces given to it are the file in order, cut anywhere. A pack of the
    stream is read with the scale and the calibration that the parser was given before it. */
export type Reader = (sink: PackSink) => (piece: Uint8Array) => void;

export interface Source { read(at: number, length: number): Promise<Uint8Array> | Uint8Array }

/** Instants of one block of the index, about. */
const BLOCK = 4096;
/** The most of the file read in one piece. */
const PIECE = 1 << 22;
/** A time mark ahead of the samples by more than this is a break in the recording; less is the jitter of the link. */
const BREAK_S = 0.5;

// the fields of a block, STRIDE numbers each; DATA - where its sums stand
const FROM = 0, TO = 1, T0 = 2, RATE = 3, COUNT = 4, SCALE_FROM = 5, SCALE_TO = 6, CAL_FROM = 7, CAL_TO = 8,
    INPUT_MASK = 9, LINE_MASK = 10, DATA = 11, STRIDE = 12;
/** The sums of a block: these for each input; then, with lines, the AND and the OR of the states, and for each line the
    instants it was high. */
const MIN = 0, MAX = 1, SUM = 2, SQ = 3, PER_INPUT = 4;

const countOf = (mask: number): number => { let n = 0; for (; mask; mask &= mask - 1) n++; return n; };

/** The series of the masks, in their order: the inputs, then the lines. */
export const seriesOf = (inputs: number, lines: number): number[] => [...bitsOf(inputs), ...bitsOf(lines).map(n => LINE0 + n)];

/** What the instants of each of `n` equal parts of a window amount to; `min` .. `count` - series after series. */
export interface Bins {
    from: number; to: number;
    inputs: number; lines: number; series: number[];
    min: Float64Array; max: Float64Array; sum: Float64Array; sq: Float64Array; count: Float64Array;
    instants: Float64Array; lost: Float64Array;
}

/** A window of a recording as lines to draw ( NaN - nothing there ) and what their samples amount to. */
export interface View {
    from: number; to: number; seconds: number; startMs: number;
    inputs: number; lines: number;
    /** Of the points, the same for every series. */
    time: Float64Array;
    /** Series after series, each as long as `time`: volts, or 0 and 1 of a line. */
    value: Float32Array;
    /** By place of the series. */
    min: Float32Array; max: Float32Array; mean: Float32Array; rms: Float32Array;
    samples: number; lost: number; rate: number;
}

export class RecordingIndex {
    /** Seconds from the start to the end of the last sample. */
    seconds = 0;
    /** Unix time of the start, 0 - the file does not say. */
    startMs = 0;
    /** Bytes of the file read. */
    bytes = 0;
    private blocks = new Float64Array(STRIDE * 1024);
    private length = 0; // blocks
    private data = new Float64Array(1 << 14);
    private used = 0; // of data
    private readonly losses: number[] = []; // time and count of each
    private readonly feeder: (piece: Uint8Array) => void;
    private end = 0;     // of the last pack
    private base = 0;    // of the piece being read
    private rate = 0;    // of the stream
    private open = false; // the last block takes more samples
    private readonly heads: [number, number][][] = [[], [], []]; // by kind, every one of them: a window takes the last before it
    private scale_: [number, number] = [0, 0];
    private marked = 0;  // the time of the last mark

    /** The recording already has a capture up to a time later than `unixMs`. A slow instrument sends the same window again
     *  and again, shifted by less than its length: the recorder takes a capture only when the time of the one before it is
     *  over, or the captures would be laid end to end and the recording would seem many times longer than it was. */
    covers(unixMs: number): boolean {
        return this.startMs !== 0 && unixMs - this.startMs + 20 < this.seconds * 1000;
    }

    constructor(private readonly reader: Reader) {
        this.feeder = reader({
            head: (kind, at) => {
                this.heads[kind]!.push(this.pack(at));
                if (kind === 1) this.open = false; // what follows is read by the new calibration
            },
            scale: (rate, at) => {
                this.scale_ = this.pack(at);
                this.rate = rate;
                this.open = false;
            },
            samples: (d, at) => {
                const [from, to] = this.pack(at);
                if (!this.rate || !d.count) return;
                const last = (this.length - 1) * STRIDE;
                if (!this.open || this.blocks[last + COUNT] >= BLOCK || this.blocks[last + INPUT_MASK] !== d.inputs || this.blocks[last + LINE_MASK] !== d.lines) {
                    this.add(from, this.seconds, this.rate, d, this.scale_);
                    this.open = true;
                }
                this.take(d, to);
                this.seconds += d.count / this.rate;
            },
            lost: (count, at) => {
                this.pack(at);
                if (!this.rate) return;
                this.losses.push(this.seconds, count);
                this.seconds += count / this.rate;
                this.open = false;
            },
            frame: (d, rate, at) => {
                const [from, to] = this.pack(at);
                this.open = false;
                if (!rate || !d.count) return;
                if (this.marked > this.seconds) this.seconds = this.marked; // a capture stands where it was taken
                this.add(from, this.seconds, rate, d, [0, 0]);
                this.take(d, to);
                this.seconds += d.count / rate;
            },
            mark: (unixMs, at) => {
                this.pack(at);
                if (!this.startMs) this.startMs = unixMs - this.seconds * 1000;
                const marked = this.marked = (unixMs - this.startMs) / 1000;
                if (marked > this.seconds + BREAK_S) { this.seconds = marked; this.open = false; } // never back
            },
        });
    }

    /** The bytes of the pack that ends at `at` of the piece being read. */
    private pack(at: number): [number, number] {
        const from = this.end;
        this.end = this.base + at;
        return [from, this.end];
    }

    private add(from: number, t0: number, rate: number, d: Instants, scale: [number, number]): void {
        if ((this.length + 1) * STRIDE > this.blocks.length) {
            const larger = new Float64Array(this.blocks.length * 2);
            larger.set(this.blocks);
            this.blocks = larger;
        }
        const inputs = countOf(d.inputs), size = inputs * PER_INPUT + (d.lines ? 2 + countOf(d.lines) : 0);
        if (this.used + size > this.data.length) {
            const larger = new Float64Array(Math.max(this.data.length * 2, this.used + size));
            larger.set(this.data);
            this.data = larger;
        }
        for (let e = 0; e < inputs; e++) this.data.set([Infinity, -Infinity, 0, 0], this.used + e * PER_INPUT);
        if (d.lines) {
            this.data[this.used + inputs * PER_INPUT] = 0xFFFF; // the AND of nothing yet
            this.data.fill(0, this.used + inputs * PER_INPUT + 1, this.used + size);
        }
        const cal = this.heads[1]![this.heads[1]!.length - 1];
        this.blocks.set([from, from, t0, rate, 0, scale[0], scale[1], cal?.[0] ?? 0, cal?.[1] ?? 0, d.inputs, d.lines, this.used], this.length++ * STRIDE);
        this.used += size;
    }

    private take(d: Instants, to: number): void {
        const b = this.blocks, at = (this.length - 1) * STRIDE, sums = this.data, data = b[at + DATA], n = d.count;
        const k = countOf(d.inputs), volts = d.volts;
        for (let e = 0; e < k; e++) {
            const p = data + e * PER_INPUT;
            let lo = sums[p + MIN], hi = sums[p + MAX], sum = 0, sq = 0;
            for (let i = 0, j = e; i < n; i++, j += k) {
                const v = volts[j];
                if (v < lo) lo = v;
                if (v > hi) hi = v;
                sum += v;
                sq += v * v;
            }
            sums[p + MIN] = lo;
            sums[p + MAX] = hi;
            sums[p + SUM] += sum;
            sums[p + SQ] += sq;
        }
        if (d.lines) {
            const p = data + k * PER_INPUT, states = d.states, pins = bitsOf(d.lines);
            let and = sums[p], or = sums[p + 1];
            // a digital signal stands for long: the runs of one state are counted at once
            for (let i = 0; i < n;) {
                const state = states[i] & d.lines, from = i;
                while (++i < n && (states[i] & d.lines) === state);
                and &= state;
                or |= state;
                for (let l = 0; l < pins.length; l++) if (state >>> pins[l] & 1) sums[p + 2 + l] += i - from;
            }
            sums[p] = and;
            sums[p + 1] = or;
        }
        b[at + TO] = to;
        b[at + COUNT] += n;
    }

    /** The next piece of the file, in order: of a file being read, or what was just written to one being made. */
    feed(piece: Uint8Array): void {
        this.base = this.bytes;
        this.bytes += piece.length;
        this.feeder(piece);
    }

    /** The index of a file of `size` bytes; `progress` hears how much of it is read, and the reader is let breathe. */
    static async of(source: Source, size: number, reader: Reader, progress?: (done: number) => void): Promise<RecordingIndex> {
        const index = new RecordingIndex(reader);
        while (index.bytes < size) {
            const piece = await source.read(index.bytes, Math.min(PIECE, size - index.bytes));
            if (!piece.length) break;
            index.feed(piece);
            progress?.(index.bytes / size);
            await new Promise(r => setTimeout(r, 0));
        }
        return index;
    }

    /** The first block that ends after `time`. */
    private find(time: number): number {
        let lo = 0, hi = this.length;
        while (lo < hi) {
            const mid = (lo + hi) >> 1, at = mid * STRIDE;
            if (this.blocks[at + T0] + this.blocks[at + COUNT] / this.blocks[at + RATE] <= time) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    /** The window asked for, inside the recording; `to` not after `from`: all of it. */
    window(from: number, to: number): [number, number] {
        if (!(to > from)) return [0, this.seconds];
        from = Math.min(Math.max(from, 0), this.seconds);
        return [from, Math.min(Math.max(to, from), this.seconds)];
    }

    /** The blocks [first, last) with samples of the window. */
    private span(from: number, to: number): [number, number] {
        const first = this.find(from);
        let last = first;
        while (last < this.length && this.blocks[last * STRIDE + T0] < to) last++;
        return [first, last];
    }

    /** What blocks [first, last) hold. */
    private held(first: number, last: number): { inputs: number; lines: number } {
        let inputs = 0, lines = 0;
        for (let i = first; i < last; i++) {
            inputs |= this.blocks[i * STRIDE + INPUT_MASK];
            lines |= this.blocks[i * STRIDE + LINE_MASK];
        }
        return { inputs, lines };
    }

    /** Where each series of a block stands among `series`. */
    private places(block: number, series: number[]): { inputs: number[]; lines: number[]; pins: number[] } {
        const at = block * STRIDE, pins = bitsOf(this.blocks[at + LINE_MASK]);
        return {
            inputs: bitsOf(this.blocks[at + INPUT_MASK]).map(n => series.indexOf(n)),
            lines: pins.map(n => series.indexOf(LINE0 + n)), pins,
        };
    }

    /** Reads the instants of blocks [first, last) from the file again: each block with its packs, in order. */
    private async raw(source: Source, first: number, last: number, each: (block: number, data: Instants, at: number) => void): Promise<void> {
        const b = this.blocks;
        let block = 0, done = 0, scale = -1, calibration = -1;
        const take = (d: Instants) => { each(block, d, done); done += d.count; };
        const parse = this.reader({ head: () => { }, scale: () => { }, lost: () => { }, mark: () => { }, samples: take, frame: take });
        const again = async (from: number, to: number) => { if (to > from) parse(await source.read(from, to - from)); };
        const info = this.heads[0]![this.heads[0]!.length - 1];
        if (info) await again(info[0], info[1]);
        for (let i = first; i < last;) {
            const start = b[i * STRIDE + FROM];
            let j = i + 1;
            while (j < last && b[j * STRIDE + TO] - start <= PIECE) j++;
            const piece = await source.read(start, b[(j - 1) * STRIDE + TO] - start);
            for (; i < j; i++) {
                const at = i * STRIDE;
                if (b[at + CAL_FROM] !== calibration) await again(calibration = b[at + CAL_FROM], b[at + CAL_TO]);
                if (b[at + SCALE_FROM] !== scale) await again(scale = b[at + SCALE_FROM], b[at + SCALE_TO]);
                block = i;
                done = 0;
                parse(piece.subarray(b[at + FROM] - start, b[at + TO] - start));
            }
        }
    }

    /** `n` equal parts of a window. */
    async bins(source: Source, from: number, to: number, n: number): Promise<Bins> {
        [from, to] = this.window(from, to);
        const [first, last] = this.span(from, to), { inputs, lines } = this.held(first, last), series = seriesOf(inputs, lines);
        const size = series.length * n;
        const bins: Bins = {
            from, to, inputs, lines, series, min: new Float64Array(size).fill(Infinity), max: new Float64Array(size).fill(-Infinity),
            sum: new Float64Array(size), sq: new Float64Array(size), count: new Float64Array(size),
            instants: new Float64Array(n), lost: new Float64Array(n),
        };
        const width = (to - from) / n;
        if (!(width > 0)) return bins;
        const b = this.blocks;
        for (let i = 0; i < this.losses.length; i += 2)
            if (this.losses[i] >= from && this.losses[i] < to) bins.lost[Math.min(n - 1, (this.losses[i] - from) / width | 0)] += this.losses[i + 1];

        const add = (bin: number, lo: number, hi: number, sum: number, sq: number, count: number) => {
            if (lo < bins.min[bin]) bins.min[bin] = lo;
            if (hi > bins.max[bin]) bins.max[bin] = hi;
            bins.sum[bin] += sum;
            bins.sq[bin] += sq;
            bins.count[bin] += count;
        };
        let of = -1, places = this.places(0, series);
        const sample = (i: number, d: Instants, done: number) => {
            if (i !== of) places = this.places(of = i, series);
            const at = i * STRIDE, dt = 1 / b[at + RATE], k = places.inputs.length, volts = d.volts, states = d.states;
            let t = b[at + T0] + done * dt;
            for (let m = 0; m < d.count; m++, t += dt) {
                if (t < from || t >= to) continue;
                const column = Math.min(n - 1, (t - from) / width | 0);
                bins.instants[column]++;
                for (let e = 0; e < k; e++) { const v = volts[m * k + e]; add(places.inputs[e] * n + column, v, v, v, v * v, 1); }
                for (let l = 0; l < places.lines.length; l++) { const v = states[m] >>> places.pins[l] & 1; add(places.lines[l] * n + column, v, v, v, v, 1); }
            }
        };

        let samples = 0;
        for (let i = first; i < last; i++) samples += b[i * STRIDE + COUNT];
        // parts finer than the blocks are read; with many series a block to a column is fine enough
        if (samples <= n * BLOCK * Math.max(1, 4 / (series.length || 1))) await this.raw(source, first, last, sample);
        else
            for (let i = first; i < last; i++) {
                const at = i * STRIDE, t0 = b[at + T0], count = b[at + COUNT], length = count / b[at + RATE];
                if (t0 < from || t0 + length > to) { await this.raw(source, i, i + 1, sample); continue; } // an edge of the window
                const lowest = (t0 - from) / width | 0, highest = Math.min(n - 1, (t0 + length - from) / width | 0);
                const { inputs: analog, lines: digital, pins } = this.places(i, series), data = b[at + DATA], sums = this.data;
                const tail = data + analog.length * PER_INPUT;
                for (let k = lowest; k <= highest; k++) {
                    const share = (Math.min(t0 + length, from + (k + 1) * width) - Math.max(t0, from + k * width)) / length;
                    bins.instants[k] += count * share;
                    for (let e = 0; e < analog.length; e++) {
                        const p = data + e * PER_INPUT;
                        add(analog[e] * n + k, sums[p + MIN], sums[p + MAX], sums[p + SUM] * share, sums[p + SQ] * share, count * share);
                    }
                    for (let l = 0; l < digital.length; l++) {
                        const high = sums[tail + 2 + l] * share;
                        add(digital[l] * n + k, sums[tail] >>> pins[l] & 1, sums[tail + 1] >>> pins[l] & 1, high, high, count * share);
                    }
                }
            }
        return bins;
    }

    /** The window as lines of at most two points a column: its samples, or the lowest and the highest of each column. */
    async view(source: Source, from: number, to: number, columns: number): Promise<View> {
        const bins = await this.bins(source, from, to, columns);
        [from, to] = [bins.from, bins.to];
        const { inputs, lines, series } = bins, s = series.length, size = columns * 2;
        const time = new Float64Array(size), value = new Float32Array(s * size);
        const min = new Float32Array(s), max = new Float32Array(s), mean = new Float32Array(s), rms = new Float32Array(s);
        let n = 0, samples = 0, lost = 0;
        for (let i = 0; i < columns; i++) {
            samples += bins.instants[i];
            lost += bins.lost[i];
        }
        for (let e = 0; e < s; e++) {
            let lo = Infinity, hi = -Infinity, sum = 0, sq = 0, count = 0;
            for (let k = e * columns, end = k + columns; k < end; k++) {
                if (bins.min[k] < lo) lo = bins.min[k];
                if (bins.max[k] > hi) hi = bins.max[k];
                sum += bins.sum[k];
                sq += bins.sq[k];
                count += bins.count[k];
            }
            min[e] = count ? lo : NaN;
            max[e] = count ? hi : NaN;
            mean[e] = sum / count;
            rms[e] = Math.sqrt(sq / count);
        }
        const gap = (t: number) => {
            time[n] = t;
            for (let e = 0; e < s; e++) value[e * size + n] = NaN;
            n++;
        };
        const [first, last] = this.span(from, to), b = this.blocks;
        if (samples <= size) { // few enough to draw them as they are
            let next = -Infinity, of = -1, places = this.places(0, series);
            await this.raw(source, first, last, (i, d, done) => {
                if (i !== of) places = this.places(of = i, series);
                const at = i * STRIDE, dt = 1 / b[at + RATE], k = places.inputs.length;
                for (let m = 0; m < d.count && n < size - 1; m++) {
                    const t = b[at + T0] + (done + m) * dt;
                    if (t < from || t >= to) continue;
                    if (t > next + dt / 2 && n) gap(next);
                    time[n] = t;
                    for (let e = 0; e < s; e++) value[e * size + n] = NaN;
                    for (let e = 0; e < k; e++) value[places.inputs[e] * size + n] = d.volts[m * k + e];
                    for (let l = 0; l < places.lines.length; l++) value[places.lines[l] * size + n] = d.states[m] >>> places.pins[l] & 1;
                    n++;
                    next = t + dt;
                }
            });
        } else {
            const width = (to - from) / columns;
            let empty = false;
            for (let i = 0; i < columns; i++) {
                const t = from + (i + 0.5) * width;
                if (!bins.instants[i]) {
                    if (!empty && n) gap(t);
                    empty = true;
                    continue;
                }
                empty = false;
                time[n] = time[n + 1] = t;
                for (let e = 0; e < s; e++) {
                    const k = e * columns + i, there = bins.count[k] > 0;
                    value[e * size + n] = there ? bins.min[k] : NaN;
                    value[e * size + n + 1] = there ? bins.max[k] : NaN;
                }
                n += 2;
            }
        }
        let rate = first < last ? b[first * STRIDE + RATE] : 0; // of the whole window, 0 - it has more than one
        for (let i = first + 1; i < last && rate; i++) if (b[i * STRIDE + RATE] !== rate) rate = 0;
        const packed = new Float32Array(s * n);
        for (let e = 0; e < s; e++) packed.set(value.subarray(e * size, e * size + n), e * n);
        return {
            from, to, seconds: this.seconds, startMs: this.startMs, inputs, lines, time: time.subarray(0, n), value: packed,
            min, max, mean, rms, samples: Math.round(samples), lost, rate,
        };
    }

    /** The instants of a window, at most `limit` values of all series together and `rows` instants: their times and
        values, series after series. */
    async samples(source: Source, from: number, to: number, rows: number, limit = Infinity): Promise<{ inputs: number; lines: number; time: Float64Array; value: Float32Array }> {
        [from, to] = this.window(from, to);
        const [first, last] = this.span(from, to), b = this.blocks, { inputs, lines } = this.held(first, last);
        const series = seriesOf(inputs, lines), s = series.length;
        rows = Math.min(rows, Math.floor(limit / (s + 1)));
        let most = 0;
        for (let i = first; i < last; i++) most += b[i * STRIDE + COUNT];
        const size = Math.min(most, rows), time = new Float64Array(size), value = new Float32Array(s * size).fill(NaN);
        let n = 0, end = first;
        for (let held = 0; end < last && held < rows; end++) held += b[end * STRIDE + COUNT]; // no more than needed is read
        if (end < last) end++; // the first block may begin before the window
        let of = -1, places = this.places(0, series);
        await this.raw(source, first, Math.min(end, last), (i, d, done) => {
            if (i !== of) places = this.places(of = i, series);
            const at = i * STRIDE, rate = b[at + RATE], k = places.inputs.length;
            for (let m = 0; m < d.count && n < size; m++) {
                const t = b[at + T0] + (done + m) / rate;
                if (t < from || t >= to) continue;
                time[n] = t;
                for (let e = 0; e < k; e++) value[places.inputs[e] * size + n] = d.volts[m * k + e];
                for (let l = 0; l < places.lines.length; l++) value[places.lines[l] * size + n] = d.states[m] >>> places.pins[l] & 1;
                n++;
            }
        });
        const packed = new Float32Array(s * n);
        for (let e = 0; e < s; e++) packed.set(value.subarray(e * size, e * size + n), e * n);
        return { inputs, lines, time: time.subarray(0, n), value: packed };
    }

    /**
     * The window as a data file of its own: the pieces [from, to) of the file that make it, in order. At most `most`
     * instants and `bytes` bytes; a longer window is cut at its end. Empty: nothing is there.
     */
    slice(from: number, to: number, most: number, bytes: number): [number, number][] {
        [from, to] = this.window(from, to);
        const [first, last] = this.span(from, to), b = this.blocks;
        if (first >= last) return [];
        const start = b[first * STRIDE + FROM], pieces: [number, number][] = [];
        for (const heads of [this.heads[2]!, this.heads[0]!]) { // what was said of the instrument when the window began
            let i = heads.length;
            while (i && heads[i - 1]![1] > start) i--;
            if (i) pieces.push(heads[i - 1]!);
        }
        const calibration: [number, number] = [b[first * STRIDE + CAL_FROM], b[first * STRIDE + CAL_TO]];
        const scale: [number, number] = [b[first * STRIDE + SCALE_FROM], b[first * STRIDE + SCALE_TO]];
        for (const piece of [calibration, scale]) if (piece[1] > piece[0] && piece[1] <= start) pieces.push(piece);
        const head = pieces.reduce((s, p) => s + p[1] - p[0], 0);
        let samples = 0, end = start;
        for (let i = first; i < last; i++) {
            samples += b[i * STRIDE + COUNT];
            if (i > first && (samples > most || head + b[i * STRIDE + TO] - start > bytes)) break;
            end = b[i * STRIDE + TO];
        }
        pieces.push([start, end]);
        return pieces;
    }
}

/** The pieces of a slice, read and put together. */
export async function join(source: Source, pieces: readonly [number, number][]): Promise<Uint8Array<ArrayBuffer>> {
    const all = new Uint8Array(pieces.reduce((s, p) => s + p[1] - p[0], 0));
    let at = 0;
    for (const [from, to] of pieces) {
        all.set(await source.read(from, to - from), at);
        at += to - from;
    }
    return all;
}
