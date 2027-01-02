// The common data packs as the screen takes them: a Capture as a Frame, a StreamStart as a Stream, its data as pieces.
// Volts are at the input: each slot says what a code is, the probe it says apart.

import Viewer from "../../common/typescript/protocol/Viewer/gen/Viewer";
import { bitsOf } from "./panel.ts";
import type { Frame, Piece, Stream } from "./device.ts";

/** The input of the screen a channel of the file is; refuses what the instrument has not. */
export type Channels = (channel: number, probe_tenths: number) => number;

const BITS: Record<number, number> = {
    [Viewer.SampleFormat.U8]: 8, [Viewer.SampleFormat.S8]: 8, [Viewer.SampleFormat.U16]: 16, [Viewer.SampleFormat.S16]: 16,
    [Viewer.SampleFormat.U32]: 32, [Viewer.SampleFormat.U12]: 12,
};
const bitsOfFormat = (format: Viewer.SampleFormat) => BITS[format] ?? 16;

/** The number `i` as the bytes of its format hold it. */
function numberAt(format: Viewer.SampleFormat, bytes: Uint8Array, i: number): number {
    switch (format) {
        case Viewer.SampleFormat.U8: return bytes[i];
        case Viewer.SampleFormat.S8: return bytes[i] << 24 >> 24;
        case Viewer.SampleFormat.U16: return bytes[2 * i] | bytes[2 * i + 1] << 8;
        case Viewer.SampleFormat.S16: return (bytes[2 * i] | bytes[2 * i + 1] << 8) << 16 >> 16;
        case Viewer.SampleFormat.U32: return (bytes[4 * i] | bytes[4 * i + 1] << 8 | bytes[4 * i + 2] << 16 | bytes[4 * i + 3] << 24) >>> 0;
        default: {
            const at = (i >> 1) * 3;
            return i & 1 ? bytes[at + 1] >> 4 | bytes[at + 2] << 4 : bytes[at] | (bytes[at + 1] & 15) << 8;
        }
    }
}

/** The codes a format reaches: the span of an input, as far as a file says it. */
function span(format: Viewer.SampleFormat, divisor: number): [number, number] {
    const bits = bitsOfFormat(format), signed = format === Viewer.SampleFormat.S8 || format === Viewer.SampleFormat.S16;
    const top = 2 ** (signed ? bits - 1 : bits) - 1;
    return [signed ? -top / divisor : 0, top / divisor];
}

const listBytes = (list: { array(): Uint8Array; size: number } | undefined) => list ? list.array().subarray(0, list.size) : new Uint8Array(0);

/** The groups of a block: a value of each of its slots. */
export const groupsOf = (block: Viewer.Block): number =>
    Math.floor(Math.floor(listBytes(block.codes).length * 8 / bitsOfFormat(block.format)) / (block.slots?.length || 1));

/** The states of the lines out of packed lines: `width` bits a sample, a bit for each line of `lines` in their order. */
export function unpackLines(bytes: Uint8Array, lines: number, width: number, samples: number, out: Uint16Array): void {
    const pins = bitsOf(lines);
    for (let i = 0; i < samples; i++) {
        const at = i * width;
        const v = width >= 16 ? bytes[at >> 3] | bytes[(at >> 3) + 1] << 8 : bytes[at >> 3] >> (at & 7);
        let state = 0;
        for (let k = 0; k < pins.length; k++) state |= (v >>> k & 1) << pins[k];
        out[i] = state;
    }
}

interface Own { first: number; period: number; chunks: Float32Array[]; length: number; nv: number; zero: number; low: number; high: number }

/** `n` values at T0, T0 + step ... out of samples at first, first + period ..., on the line between two of them. */
function regrid(from: Float32Array, n: number, T0: number, step: number, first: number, period: number): Float32Array {
    const out = new Float32Array(n), last = from.length - 1, by = step / period;
    let at = (T0 - first) / period;
    for (let i = 0; i < n; i++, at += by) {
        if (at <= 0) out[i] = from[0];
        else if (at >= last) out[i] = from[last];
        else {
            const k = at | 0, part = at - k;
            out[i] = from[k] + (from[k + 1] - from[k]) * part;
        }
    }
    return out;
}

/** A capture of a file or of another viewer: every input on the grid of the fastest one. `acquire` - 1: Average. */
export function frameOfCapture(c: Viewer.Capture, seat: Channels, acquire: number): Frame {
    const blocks = c.blocks ?? [], tick_hz = blocks[0]?.tick_hz || c.lines?.tick_hz || 1;
    const own = new Map<number, Own>();
    let peak = false;
    for (const block of blocks) {
        const slots = block.slots ?? [];
        if (!slots.length || !block.tick_hz) continue;
        const bytes = listBytes(block.codes), six = block.sixteenths, unit = 1 / (block.divisor || 1);
        const groups = groupsOf(block);
        const scale = tick_hz / block.tick_hz;
        for (const channel of new Set(slots.map(s => s.channel))) {
            // the slots of the channel in the group, in time: interleaved converters, or the lowest and the highest
            const places = slots.map((_, i) => i).filter(i => slots[i].channel === channel).sort((a, b) => slots[a].delay - slots[b].delay);
            const first = slots[places[0]], input = seat(channel, first.probe_tenths);
            const paired = places.length === 2 && first.kind !== Viewer.SlotKind.Value;
            if (paired) places.sort((a, b) => slots[a].kind - slots[b].kind);   // Min, then Max
            peak ||= paired;
            const nv = first.nv_per_code, zero = first.zero_q8 / 256, volts = new Float32Array(groups * places.length);
            for (let g = 0; g < groups; g++)
                for (let k = 0; k < places.length; k++) {
                    const i = g * slots.length + places[k];
                    let code = numberAt(block.format, bytes, i) * unit;
                    if (six && i < six.size) code += block.sixteenthsˑ(i) / 16;
                    volts[g * places.length + k] = (code - zero) * nv * 1e-9;
                }
            let one = own.get(input);
            if (!one) {
                const [low, high] = span(block.format, block.divisor || 1);
                own.set(input, one = { first: (Number(block.start) + first.delay) * scale, period: block.period * scale / (paired ? 1 : places.length), chunks: [], length: 0, nv, zero, low, high });
            }
            one.chunks.push(volts);
            one.length += volts.length;
        }
    }
    const per = peak ? 2 : 1;
    const joined = [...own].map(([input, one]) => {
        let volts = one.chunks[0];
        if (one.chunks.length > 1) {
            volts = new Float32Array(one.length);
            let at = 0;
            for (const chunk of one.chunks) { volts.set(chunk, at); at += chunk.length; }
        }
        return { input, one, volts };
    });
    let states: { first: number; period: number; pins: number; samples: Uint16Array } | undefined;
    const lines = c.lines;
    if (lines && lines.lines && lines.width && lines.tick_hz) {
        const bytes = listBytes(lines.bits), n = Math.min(lines.samples, Math.floor(bytes.length * 8 / lines.width));
        const samples = new Uint16Array(n), scale = tick_hz / lines.tick_hz;
        unpackLines(bytes, lines.lines, lines.width, n, samples);
        states = { pins: lines.lines & 0xFFFF, first: Number(lines.start) * scale, period: lines.period * scale, samples };
    }
    let fast: typeof joined[number] | undefined;
    for (const j of joined) if (!fast || j.one.period < fast.one.period) fast = j;
    const step = fast?.one.period || states?.period || 1;
    const T0 = fast ? fast.one.first : states?.first ?? 0;
    const n = fast ? fast.volts.length / per : states?.samples.length ?? 0;
    const frame: Frame = {
        rate_hz: tick_hz / step * per, peak, triggerIndex: Math.floor(-T0 / step) * per, triggered: c.triggered,
        inputs: 0, volts: [], step: [], low: [], high: [], logic: undefined, lines: states?.pins ?? 0, boxcar: acquire === 1 ? 8 : 1,
        capture: () => c,
    };
    for (const { input, one, volts } of joined) {
        frame.inputs |= 1 << input;
        frame.volts[input] = peak || one.period === step && one.first === T0 && volts.length === n ? volts : regrid(volts, n, T0, step, one.first, one.period);
        frame.step[input] = one.nv * 1e-9;
        frame.low[input] = (one.low - one.zero) * one.nv * 1e-9;
        frame.high[input] = (one.high - one.zero) * one.nv * 1e-9;
    }
    if (states?.samples.length) {
        const s = states.samples, last = s.length - 1, out = new Uint16Array(n * per), by = step / states.period;
        let at = (T0 - states.first) / states.period;
        for (let i = 0; i < n; i++, at += by) {
            const v = s[at <= 0 ? 0 : at >= last ? last : at + 1e-6 | 0] & states.pins;
            for (let k = 0; k < per; k++) out[i * per + k] = v;
        }
        frame.logic = out;
    }
    return frame;
}

/** The stream a StreamStart of a file describes. */
export class FileStream implements Stream {
    readonly rate_hz: number;
    readonly inputs: number[];
    readonly logic: number;
    readonly step: number[] = [];
    readonly low: number[] = [];
    readonly high: number[] = [];
    readonly zero: number[] = [];

    constructor(private readonly pack: Viewer.StreamStart, seat: Channels) {
        const slots = pack.slots ?? [], [lowest, highest] = span(pack.format, pack.divisor || 1);
        this.rate_hz = pack.tick_hz / (pack.period || 1);
        this.inputs = slots.map(s => seat(s.channel, s.probe_tenths));
        this.logic = slots.length ? 0 : pack.lines & 0xFFFF;
        slots.forEach((s, k) => {
            const step = s.nv_per_code * 1e-9, zero = s.zero_q8 / 256;
            this.step[k] = step;
            this.zero[k] = zero;
            this.low[k] = (lowest - zero) * step;
            this.high[k] = (highest - zero) * step;
        });
    }

    start(): Viewer.StreamStart { return this.pack; }
    get format(): Viewer.SampleFormat { return this.pack.format; }
    get divisor(): number { return this.pack.divisor || 1; }
    get width(): number { return this.pack.width; }
}

/** The values of a pack of the stream of a file, volts by place. */
export class StreamPiece implements Piece {
    readonly volts: Float32Array[];
    readonly logic = undefined;
    constructor(stream: FileStream, p: Viewer.StreamData) {
        const bytes = listBytes(p.codes), k = stream.inputs.length, six = p.sixteenths, unit = 1 / stream.divisor;
        const n = Math.floor(Math.floor(bytes.length * 8 / bitsOfFormat(stream.format)) / k);
        this.volts = stream.inputs.map((_, e) => {
            const out = new Float32Array(n);
            for (let i = 0; i < n; i++) {
                const at = i * k + e;
                let code = numberAt(stream.format, bytes, at) * unit;
                if (six && at < six.size) code += p.sixteenthsˑ(at) / 16;
                out[i] = (code - stream.zero[e]) * stream.step[e];
            }
            return out;
        });
    }
}

/** The logic lines of a pack of the stream of a file. */
export class LinesPiece implements Piece {
    readonly volts: Float32Array[] = [];
    readonly logic: Uint16Array;
    constructor(stream: FileStream, p: Viewer.LinesData) {
        const bytes = listBytes(p.bits), n = stream.width ? Math.floor(bytes.length * 8 / stream.width) : 0;
        this.logic = new Uint16Array(n);
        unpackLines(bytes, stream.logic, stream.width, n, this.logic);
    }
}
