// The instrument as a program sees it: the state of every setting, what the instrument produces, and every command.
// The web page stands on this; it knows nothing of the DOM or of Node.
//
// The instrument is thin: it sends raw codes. Here they become what the rest of the program reads - 12-bit codes
// unpacked, each converter corrected by its own offset and gain, every input taken out of the blocks of its converters,
// and all of them put on one grid of instants ( that of the fastest ). Codes are given in sixteenths ( 0 .. 65520 ),
// volts = ( code / 16 - zero ) * uv( input, gain ) / 1e6. What is the same in every such instrument - its pins, its
// clocks, how fast its converters go - is known here; only the wires of an assembly ( Wiring ) and what was calibrated
// comes from the instrument.
//
// The protocol is the common one of AdHocScope ( common/protocol/AdHocScope.cs, connection STM32G431Link ): the packs
// are those of the STM32G474 instrument.

import AdHoc from "../../../common/typescript/protocol/Viewer/lib/AdHoc";
import Viewer from "../../../common/typescript/protocol/Viewer/gen/Viewer";
import Usb from "../../../common/typescript/protocol/Viewer/gen/STM32G431Link/Connection";
import Usb_Actor0 from "../../../common/typescript/protocol/Viewer/gen/STM32G431Link/Actor0";
import { port as named_port } from "../../../common/typescript/core/port";
import { Ets } from "./ets.ts";
import { decodeLogic } from "./logic.ts";
import {
    bitsOf, topRate, ADC_HZ, CONVERTERS, CORE_HZ, GAIN_INPUTS, INPUTS, MEMORY, OVERCLOCK,
} from "./inputs.ts";

/** The packs the board shares with the STM32G474. */
import G4 = Viewer.STM32G474_;

export { G4, Viewer };
export * from "./inputs.ts";
if (INPUTS !== G4.INPUTS || CONVERTERS > G4.CONVERTERS || MEMORY > G4.CAPTURE_SAMPLES)
    throw new Error("core/inputs.ts does not match the description of the protocol");

/** Gains of the amplifier of the chip: a range is one of them, 0 .. 6 for 1, 2, 4 .. 64. */
export const GAINS = 7, MAX_RANGES = 8;
export const MAX_SAMPLES = G4.MAX_CHUNK;

export const SHAPES = ["Sine", "Triangle", "Sawtooth", "Square", "Noise", "DC", "Table"] as const;
export const PROBLEMS = ["the calibration was not written", "the instrument is busy", "the waveform is too short"] as const;

// ------------------------------------------------------------------------------------------------ what is given out

export interface List16 { array(): Uint16Array; size: number }
export interface List8 { array(): Uint8Array; size: number }
export const listOf16 = (a: Uint16Array): List16 => ({ array: () => a, size: a.length });
export const listOf8 = (a: Uint8Array): List8 => ({ array: () => a, size: a.length });
export const items16 = (list: List16 | undefined): Uint16Array | undefined => list?.array().subarray(0, list.size);
export const items8 = (list: List8 | undefined): Uint8Array | undefined => list?.array().subarray(0, list.size);

export interface Info {
    major: number; minor: number; patch: number; uid?: Uint32Array;
    /** Millivolts the scale of the converter spans at the input, at each gain. */
    range_mv: { array(): Uint32Array; size: number };
    /** Instants a second of an input of the present selection, at the rated clocks and overclocked. */
    max_rate_hz: number; turbo_rate_hz: number; max_logic_hz: number;
    max_length: number;
    hse_hz: number; vdda_mv: number;
    raw: Viewer.STM32G474_.Info;
}

export interface Calibration {
    /** Microvolts at the input of one code, [ input * MAX_RANGES + gain ]. */
    raw_uv_per_code: Float32Array;
    zero: number[];
    converter_offset: number[]; converter_gain: number[];
    raw: Viewer.STM32G474_.Calibration;
    /** Of the converters, made when a sample first needs one. */
    tables: (Uint16Array | undefined)[];
}

export interface Frame {
    sequence: number; acquire: number; overclock: number;
    /** Instants a second of the grid; Peak: each instant is two values, lowest and highest. */
    rate_hz: number; trigger_index: number; trigger_offset: number; triggered: boolean;
    /** Bit n - input n is in ch. */
    inputs: number;
    /** By input: all of one length. */
    ch: (List16 | undefined)[];
    /** Gain and the code that reads 0 V, by input. */
    range: number[]; zero: number[];
    /** PB0 .. PB15 on the same grid, the bits of logic_pins mean something. */
    logic?: List16; logic_pins: number;
    /** Readings behind one instant of the fastest input were made by converters in turn. */
    ways: number;
    /** The samples as they were taken, before they were put on the grid: what a data file keeps. Absent for a capture the
        program has put together itself. */
    taken?: () => Taken;
}

/** The samples of one input as they were taken: codes in sixteenths, the value j of them `first + j * period` ticks
    from the trigger ( Peak: the lowest and the highest of each instant in turn, two values a period ). */
export interface Own { input: number; first: number; period: number; codes: Uint16Array }
/** The samples of a capture as they were taken; the digital pins of `pins` ( bit n - PBn ) each `period` ticks. */
export interface Taken {
    tick_hz: number; own: Own[];
    logic?: { pins: number; first: number; period: number; samples: Uint16Array };
}

export interface Horizontal {
    inputs: number; logic: number; rate_hz: number; length: number; pretrigger_permille: number; acquire: number;
    overclock: number;
}
export interface Wiring { joined: number[] }
export interface Vertical { input_range: number; offset: number }
export interface Trigger {
    mode: number; source: number; digital: boolean; edge: number; level: number; hysteresis: number; logic_bit: number; running: boolean;
}
export interface Generator { on: boolean; frequency_hz: number; duty_permille: number }
export interface Wave { on: boolean; shape: number; frequency_hz: number; amplitude: number; offset: number; duty_permille: number }
export interface Subscription { frames: boolean; stream_hz: number; stream_8_bit: boolean; settings: boolean }
export interface StreamScale {
    rate_hz: number; tick_hz: number; acquire: number; overclock: number;
    /** The analog inputs of an instant, in their order; none - the stream is digital, `logic` its pins. */
    inputs: number[]; logic: number;
    /** By place in an instant: gain, the converter, ticks from the instant to the sample. */
    range: number[]; converter: number[]; offset_ticks: number[];
    bits: 8 | 12;
    /** By place, when a data file says the scale itself: microvolts at the input of a code, the code of 0 V. */
    uv?: number[]; zero?: number[];
}
/** A piece of the stream: the values of the instants one after another ( codes in sixteenths, or the upper bytes ), or
    the digital pins. */
export interface Samples { codes?: Uint16Array; high?: Uint8Array; logic?: Uint16Array }

/** An open way to the instrument. */
export interface Line {
    send(bytes: Uint8Array): void;
    close(): void | Promise<void>;
}

export interface Port {
    open(receive: (bytes: Uint8Array) => void, gone: (why: string) => void): Promise<Line>;
}

export interface Events {
    link: (up: boolean) => void;
    failure: (why: string) => void;
    info: (info: Info) => void;
    calibration: (calibration: Calibration) => void;
    horizontal: (h: Horizontal) => void;
    wiring: (w: Wiring) => void;
    vertical: (input: number, v: Vertical) => void;
    trigger: (t: Trigger) => void;
    generator: (g: Generator, actual_mhz: number) => void;
    wave: (w: Wave, actual_mhz: number) => void;
    subscription: (s: Subscription) => void;
    /** The arrays of codes of a frame are filled again by a later frame, not by the next one: whoever needs them longer
        calls keep() while being told of it, or copies them. */
    frame: (frame: Frame) => void;
    stream: (scale: StreamScale) => void;
    /** The arrays are filled again by the next pack: copy what is kept. `first_index` counts instants. */
    samples: (samples: Samples, first_index: number) => void;
    lost: (count: number, first_index: number) => void;
    done: () => void;
    problem: (code: number) => void;
}

// ------------------------------------------------------------------------------------------------ decoding

/** Of three places that are filled in turn, the next one: never the last filled and never the one that is kept. */
export function nextPlace(last: number, kept: number): number {
    const next = (last + 1) % 3;
    return next === kept ? (next + 1) % 3 : next;
}

/** Arrays that are filled again instead of made anew: each grows to the largest length asked of it. */
export class Room {
    private readonly held: (Uint16Array | undefined)[] = [];
    of(slot: number, n: number): Uint16Array {
        let a = this.held[slot];
        if (!a || a.length < n) a = this.held[slot] = new Uint16Array(n);
        return a.length === n ? a : a.subarray(0, n);
    }
}

const sixteenth = (code: number) => code <= 0 ? 0 : code >= 4095 ? 65520 : code * 16 + 0.5 | 0;

/** A table gives what a 12-bit code of one converter reads after its correction, in sixteenths: made once for a
    calibration. PLAIN corrects nothing. */
const PLAIN = Uint16Array.from({ length: 4096 }, (_, v) => v << 4);
function tableOf(c: Calibration | undefined, converter: number): Uint16Array {
    if (!c) return PLAIN;
    let table = c.tables[converter];
    if (!table) {
        const offset = c.converter_offset[converter] ?? 0, gain = c.converter_gain[converter] || 1;
        table = offset === 0 && gain === 1 ? PLAIN : Uint16Array.from(PLAIN, (_, v) => sixteenth((v - offset) * gain));
        c.tables[converter] = table;
    }
    return table;
}

/** The packed codes of one converter. */
function fromPacked(bytes: Uint8Array, out: Uint16Array, table: Uint16Array): void {
    const n = out.length;
    let i = 0, k = 0;
    for (; i + 1 < n; i += 2, k += 3) {
        const middle = bytes[k + 1];
        out[i] = table[bytes[k] | (middle & 15) << 8];
        out[i + 1] = table[middle >> 4 | bytes[k + 2] << 4];
    }
    if (n & 1) out[i] = table[bytes[k] | (bytes[k + 1] & 15) << 8];
}

/** Places of a Room: the inputs, the digital pins, the blocks, samples before they are put on the grid. */
const LOGIC_PLACE = INPUTS, BLOCK_PLACE = INPUTS + 1, OWN_PLACE = BLOCK_PLACE + G4.CONVERTERS;

/** The values of each block of a frame, corrected by its converter. */
const CLAIMS_MORE = "The frame claims more samples than it carries";

function blocksOf(p: Viewer.STM32G474_.Frame, calibration: Calibration | undefined, room: Room): Uint16Array[] {
    const blocks: Uint16Array[] = [];
    const packed = p.packed && viewOf(p.packed), fine = p.fine?.array();
    let at = 0;
    for (let b = 0; b < (p.values?.size ?? 0); b++) {
        const n = p.values!.array()[b], converter = p.converter!.array()[b];
        // before the room for them is made: a foreign or damaged pack claims billions
        if (b >= G4.CONVERTERS || (packed ? (n * 3 + 1) / 2 : n) > (packed ?? fine ?? []).length - at) throw new Error(CLAIMS_MORE);
        const out = room.of(BLOCK_PLACE + b, n);
        if (packed) {
            fromPacked(packed.subarray(at), out, tableOf(calibration, converter));
            at += (n * 3 + 1) >> 1;
        } else {
            const unit = 1 / (p.scale || 1);
            const offset = calibration?.converter_offset[converter] ?? 0, gain = calibration?.converter_gain[converter] || 1;
            for (let i = 0; i < n; i++) out[i] = sixteenth((fine![at + i] * unit - offset) * gain);
            at += n;
        }
        blocks.push(out);
    }
    return blocks;
}

/** The `m` samples of the input at place `e` of a frame, out of the blocks of its converters. */
function gather(p: Viewer.STM32G474_.Frame, blocks: Uint16Array[], e: number, own: Uint16Array): void {
    const lanes = p.lanes!.array()[e], ways = lanes & 7, start = p.start!.array()[e], width = p.width!.array(), m = own.length;
    if (ways === 1) {
        const b = lanes >> 3 & 7, w = width[b], block = blocks[b];
        if (w === 1) own.set(block.subarray(start, start + m));
        else for (let j = 0, at = start; j < m; j++, at += w) own[j] = block[at];
    } else {                                        // converters in turn: sample j is of way j % ways
        for (let way = 0; way < ways; way++) {
            const b = lanes >> (3 + 3 * way) & 7, w = width[b], block = blocks[b];
            for (let j = way, at = start; j < m; j += ways, at += w) own[j] = block[at];
        }
    }
}

/** Samples of an input of a frame: an input is read from the blocks, so a count beyond them is not believed. */
function countOf(p: Viewer.STM32G474_.Frame, blocks: Uint16Array[], e: number): number {
    const m = p.count!.array()[e] * (p.acquire === 2 ? 2 : 1);
    if (m > blocks.reduce((sum, b) => sum + b.length, 0)) throw new Error(CLAIMS_MORE);
    return m;
}

/** The samples of a frame as they came, corrected and taken out of their blocks, on no grid. */
function takenOf(p: Viewer.STM32G474_.Frame, calibration: Calibration | undefined): Taken {
    const blocks = blocksOf(p, calibration, new Room());
    const own = bitsOf(p.inputs).map((input, e) => {
        const codes = new Uint16Array(countOf(p, blocks, e));
        gather(p, blocks, e, codes);
        return { input, first: Number(p.first![e]), period: p.period!.array()[e], codes };
    });
    const logic = p.logic_pins && p.logic?.size ? {
        pins: p.logic_pins, first: Number(p.logic_first), period: p.logic_period, samples: p.logic.array().slice(0, p.logic.size),
    } : undefined;
    return { tick_hz: p.tick_hz, own, logic };
}

/** A capture out of samples as they were taken ( a data file says them so ): all put on the grid of the fastest input.
    `ways` and `overclock` are not known of them. */
export function frameOf(taken: Taken, sequence: number, triggered: boolean, acquire: number, range: number[], zero: number[]): Frame {
    const peak = acquire === 2, per = peak ? 2 : 1;
    let fast: Own | undefined;
    for (const own of taken.own) if (!fast || own.period < fast.period) fast = own;
    const step = fast?.period || taken.logic?.period || 1;
    const T0 = fast ? fast.first : taken.logic?.first ?? 0;
    const n = fast ? fast.codes.length / per : taken.logic?.samples.length ?? 0;
    const ch: (List16 | undefined)[] = new Array(INPUTS).fill(undefined);
    let mask = 0;
    for (const own of taken.own) {
        mask |= 1 << own.input;
        if (peak || own.period === step && own.first === T0 && own.codes.length === n) ch[own.input] = listOf16(own.codes);
        else {
            const out = new Uint16Array(n);
            if (own.codes.length) regrid(own.codes, out, T0, step, own.first, own.period);
            ch[own.input] = listOf16(out);
        }
    }
    let logic: List16 | undefined;
    const lines = taken.logic;
    if (lines?.samples.length) {
        const own = lines.samples, last = own.length - 1, out = new Uint16Array(n), by = step / lines.period;
        let at = (T0 - lines.first) / lines.period;
        for (let i = 0; i < n; i++, at += by) out[i] = own[at <= 0 ? 0 : at >= last ? last : at + 1e-6 | 0] & lines.pins;
        logic = listOf16(out);
    }
    const position = -T0 / step, trigger_index = Math.floor(position);
    return {
        sequence, acquire, overclock: 0, rate_hz: taken.tick_hz / step, trigger_index, trigger_offset: position - trigger_index,
        triggered, inputs: mask, ch, range, zero, logic, logic_pins: logic ? lines!.pins : 0, ways: 1, taken: () => taken,
    };
}

/** `n` values at T0, T0 + step ... out of samples at first, first + period ..., on the line between two of them. */
function regrid(from: Uint16Array, out: Uint16Array, T0: number, step: number, first: number, period: number): void {
    const last = from.length - 1;
    let at = (T0 - first) / period;
    const by = step / period;
    for (let i = 0; i < out.length; i++, at += by) {
        if (at <= 0) out[i] = from[0];
        else if (at >= last) out[i] = from[last];
        else {
            const k = at | 0, part = at - k;
            out[i] = from[k] + (from[k + 1] - from[k]) * part + 0.5 | 0;
        }
    }
}

/** A frame as it came into a frame as the program reads it. `sequence` - its number, a header of the pack. `room` - where
    the codes go; without it, new arrays. */
export function decodeFrame(p: Viewer.STM32G474_.Frame, sequence: number, calibration: Calibration | undefined, room: Room = new Room()): Frame {
    const inputs = bitsOf(p.inputs), peak = p.acquire === 2;
    if (p.inputs >>> INPUTS) throw new Error(CLAIMS_MORE);
    const blocks = blocksOf(p, calibration, room);
    const period = p.period?.array(), first = p.first, count = p.count?.array(), lanes = p.lanes?.array(), gain = p.gain?.array();

    // the grid: that of the fastest input, or of the digital pins when there is none
    let fast = 0;
    for (let e = 1; e < inputs.length; e++) if (period![e] < period![fast]) fast = e;
    const step = inputs.length ? period![fast] : p.logic_period || 1;
    const T0 = inputs.length ? Number(first![fast]) : Number(p.logic_first);
    const n = inputs.length ? count![fast] : p.logic?.size ?? 0;

    const ch: (List16 | undefined)[] = new Array(INPUTS).fill(undefined);
    const range = new Array<number>(INPUTS).fill(0);
    for (let e = 0; e < inputs.length; e++) {
        const input = inputs[e], from = Number(first![e]), every = period![e];
        const m = countOf(p, blocks, e);
        const direct = peak || every === step && from === T0 && m === n;
        const own = room.of(direct ? input : OWN_PLACE + e, m);
        gather(p, blocks, e, own);
        if (direct) ch[input] = listOf16(own);
        else {
            const out = room.of(input, n);
            if (m) regrid(own, out, T0, step, from, every);
            ch[input] = listOf16(out);
        }
        range[input] = gain![e];
    }

    let logic: List16 | undefined;
    if (p.logic_pins && p.logic?.size) {
        const own = p.logic.array(), last = p.logic.size - 1, out = room.of(LOGIC_PLACE, n), pins = p.logic_pins;
        const by = step / p.logic_period;
        let at = (T0 - Number(p.logic_first)) / p.logic_period;
        for (let i = 0; i < n; i++, at += by) out[i] = own[at <= 0 ? 0 : at >= last ? last : at + 1e-6 | 0] & pins;
        logic = listOf16(out);
    }

    const position = -T0 / step, trigger_index = Math.floor(position);
    return {
        sequence, acquire: p.acquire, overclock: p.overclock, rate_hz: p.tick_hz / step,
        trigger_index, trigger_offset: position - trigger_index, triggered: p.triggered,
        inputs: p.inputs, ch, range, zero: calibration?.zero ?? new Array<number>(INPUTS).fill(0),
        logic, logic_pins: logic ? p.logic_pins : 0, ways: inputs.length ? lanes![fast] & 7 : 1,
        taken: () => takenOf(p, calibration),
    };
}

/** The items of a list of a received pack as they lie in it: the array is the pack's own. */
const NO_BYTES = new Uint8Array(0);
function viewOf(list: List8): Uint8Array {
    const a = list.array();
    return a.length === list.size ? a : a.subarray(0, list.size);
}

export function decodeCalibration(p: Viewer.STM32G474_.Calibration, vdda_mv: number): Calibration {
    const uv = new Float32Array(INPUTS * MAX_RANGES);
    for (let i = 0; i < INPUTS; i++) {
        const one = p.raw_uv_per_code?.[i] || (vdda_mv || 3300) * 1000 / 4095;
        for (let g = 0; g < GAINS; g++) uv[i * MAX_RANGES + g] = one / (1 << g);
    }
    return {
        raw_uv_per_code: uv, zero: Array.from({ length: INPUTS }, (_, i) => p.raw_zero_code?.[i] ?? 0),
        converter_offset: Array.from(p.raw_converter_offset ?? [0, 0, 0, 0, 0]),
        converter_gain: Array.from(p.raw_converter_gain ?? [1, 1, 1, 1, 1], g => g || 1), raw: p, tables: [],
    };
}

/** What the page tells of the instrument; the rates - of the inputs taken now ( core/inputs.ts, an estimate of
    firmware/src/inputs.c; what the instrument made it says itself ). */
export function decodeInfo(p: Viewer.STM32G474_.Info, inputs = 2, gained = 0, joined: readonly number[] = []): Info {
    const ranges = new Uint32Array(GAINS);
    for (let g = 0; g < GAINS; g++) ranges[g] = Math.round((p.vdda_mv || 3300) / (1 << g));
    return {
        major: p.major, minor: p.minor, patch: p.patch, uid: p.uid, range_mv: { array: () => ranges, size: GAINS },
        max_rate_hz: topRate(inputs, gained, OVERCLOCK.rated, joined),
        turbo_rate_hz: topRate(inputs, gained, inputs ? OVERCLOCK.converters : OVERCLOCK.core240, joined),
        max_logic_hz: topRate(0, 0, OVERCLOCK.core240),
        max_length: MEMORY, hse_hz: p.hse_hz, vdda_mv: p.vdda_mv, raw: p,
    };
}

const listed = (l: { array(): ArrayLike<number>; size: number } | undefined) => l ? Array.from(l.array()).slice(0, l.size) : [];

export function streamScaleOf(p: Viewer.STM32G474_.StreamScale): StreamScale {
    return {
        rate_hz: p.rate_hz, tick_hz: p.tick_hz, acquire: p.acquire, overclock: p.overclock, inputs: bitsOf(p.inputs),
        logic: p.logic, range: listed(p.gain), converter: listed(p.converter), offset_ticks: listed(p.offset),
        bits: p.bits === 0 ? 8 : 12,
    };
}

/** The data of a pack of the stream as the program reads it. `room` - where the codes go; without it, new arrays. */
export function decodeSamples(data: Uint8Array, scale: StreamScale, calibration: Calibration | undefined, room?: Room): Samples {
    const k = scale.inputs.length;
    if (!k) {
        const n = data.length >> 1, logic = room ? room.of(LOGIC_PLACE, n) : new Uint16Array(n);
        for (let i = 0; i < n; i++) logic[i] = data[2 * i] | data[2 * i + 1] << 8;
        return { logic };
    }
    if (scale.bits === 8) return { high: data };
    const n = Math.floor(data.length * 2 / 3), codes = room ? room.of(0, n) : new Uint16Array(n);
    const tables = scale.converter.map(c => tableOf(calibration, c));
    if (tables.every(t => t === tables[0])) fromPacked(data, codes, tables[0] ?? PLAIN);
    else for (let i = 0, at = 0, turn = 0; i < n; i += 2, at += 3) {       // a pack holds an even number of values
        const middle = data[at + 1];
        codes[i] = tables[turn][data[at] | (middle & 15) << 8];
        if (++turn === k) turn = 0;
        codes[i + 1] = tables[turn][middle >> 4 | data[at + 2] << 4];
        if (++turn === k) turn = 0;
    }
    return { codes };
}

// ------------------------------------------------------------------------------------------------ the instrument

type Api = typeof Usb_Actor0.Start;

let current: Scope | undefined;
let listening = false;

/** The handlers of the packs of the connection, once. */
function listen(api: Api): void {
    if (listening) return;
    listening = true;
    const on = api.OnReceived;
    on.STM32G474_Info.handlers.subscribe(p => current?.onInfo(p));
    on.STM32G474_Calibration.handlers.subscribe(p => current?.onCalibration(p));
    on.STM32G474_Horizontal.handlers.subscribe(p => current?.onHorizontal(p));
    on.STM32G474_Wiring.handlers.subscribe(p => current?.onWiring(p));
    on.STM32G474_Vertical.handlers.subscribe(p => current?.onVertical(p));
    on.STM32G474_Trigger.handlers.subscribe(p => current?.onTrigger(p));
    on.STM32G474_Square.handlers.subscribe((p, h) => current?.onSquare(p, Number(h.actual_mhz)));
    on.STM32G474_Wave.handlers.subscribe((p, h) => current?.onWave(p, Number(h.actual_mhz)));
    on.STM32G474_Subscription.handlers.subscribe(p => current?.onSubscription(p));
    on.STM32G474_Frame.handlers.subscribe((p, h) => current?.onFrame(p, h.capture_sequence));
    on.STM32G474_StreamScale.handlers.subscribe(p => current?.onStreamScale(p));
    on.STM32G474_Samples.handlers.subscribe((p, h) => current?.onSamples(p, h.first_index));
    on.STM32G474_Logic.handlers.subscribe((p, h) => current?.onLogic(p, h.first_index));
    on.LostSamples.handlers.subscribe((p, h) => current?.emit("lost", Number(p), h.first_index));
    on.Done.handlers.subscribe(() => current?.emit("done"));
    on.STM32G474_Problem.handlers.subscribe(p => current?.onProblem(G4.Problem.get.code(p) as number));
}

export class Scope {
    info: Info | undefined;
    calibration: Calibration | undefined;
    horizontal: Horizontal | undefined;
    wiring: Wiring | undefined;
    readonly vertical: (Vertical | undefined)[] = new Array(INPUTS).fill(undefined);
    trigger: Trigger | undefined;
    generator: Generator | undefined;
    actual_mhz = 0;
    wave: Wave | undefined;
    wave_mhz = 0;
    subscription: Subscription | undefined;
    connected = false;

    private conn: Usb | undefined;
    private readonly api: Api = Usb_Actor0.Start;
    private line: Line | undefined;
    private port: Port | undefined;
    private readonly listeners: { [E in keyof Events]?: Events[E][] } = {};
    /** What the send queue had no room for, the latest wish of each kind. */
    private readonly pending = new Map<string, () => boolean>();
    private timer: ReturnType<typeof setTimeout> | undefined;
    protected raw: Viewer.STM32G474_.Info | undefined;
    /** Of the running stream: what its packs are decoded by. */
    private streamed: StreamScale | undefined;
    /** Instants a second asked of the instrument: what it cannot give is put together out of several captures. */
    private wanted = 0;
    private readonly ets = new Ets();
    /** Where the codes of frames go, in turn, and of the packs of the stream. */
    private readonly frameRooms = [new Room(), new Room(), new Room()];
    private frameRoom = 0;
    private keptRoom = -1;
    private readonly streamRoom = new Room();

    on<E extends keyof Events>(event: E, listener: Events[E]): () => void {
        // a new list for every change: what is being told keeps to the list it began with
        const all = this.listeners as { [name: string]: Events[E][] | undefined };
        if (!all[event]?.includes(listener)) all[event] = [...all[event] ?? [], listener];
        return () => { all[event] = all[event]?.filter(l => l !== listener); };
    }
    emit<E extends keyof Events>(event: E, ...args: Parameters<Events[E]>): void;
    /** No array of the arguments is made: packs of the stream come by the hundred a second. */
    emit(event: keyof Events, a?: unknown, b?: unknown, c?: unknown): void {
        const list = this.listeners[event] as ((a: unknown, b: unknown, c: unknown) => void)[] | undefined;
        if (list) for (let i = 0; i < list.length; i++) list[i](a, b, c);
    }

    /** The arrays of the frame that is being told stay as they are until another one is kept. */
    keep(): void {
        this.keptRoom = this.frameRoom;
        this.ets.keep();
    }

    /** The clocks in use are above the rated ones. */
    get turbo(): boolean { return !!this.horizontal?.overclock; }

    // ------------------------------------------------------------------------------------ the link

    async connect(port: Port): Promise<void> {
        listen(this.api);
        this.disconnect();
        current = this;
        this.port = port;
        await this.openLine(port);
        if (this.port !== port) return;                         // disconnected meanwhile
        this.connected = true;
        this.emit("link", true);
        this.getState();
    }

    private async openLine(port: Port): Promise<void> {
        let conn: Usb | undefined;
        const chunk = new Uint8Array(1 << 16), view = new DataView(chunk.buffer);
        // the stream is plain both ways: packs back to back, no framing
        let asked = false;
        const pump = () => {
            asked = false;
            while (conn !== undefined && this.conn === conn && this.line !== undefined) {
                let at = 0;
                for (let n; at < chunk.length && (n = conn.transmitter.read(view, at, chunk.length - at) as number) > 0;) at += n;
                if (at === 0) return;
                this.line.send(chunk.slice(0, at));
            }
        };
        const wake = () => { if (!asked) { asked = true; queueMicrotask(pump); } };
        const broken = () => queueMicrotask(() => { if (this.conn === conn) this.drop("corrupted bytes from the instrument"); });
        const external = { isOpen: true, transmitTimeout: 0, receiveTimeout: 0, WakeTransmit: wake, abort: broken, close: broken } as unknown as AdHoc.Connection.External;
        // The instrument speaks first: one byte, the link it is ( ViewerPort ). Its connection begins behind the byte.
        let known!: (ours: boolean) => void;
        const name = new Promise<boolean>(done => { known = done; });
        const receive = named_port([Usb], found => {
            if (this.port !== port) { known(false); return () => { }; }  // disconnected meanwhile
            conn = this.conn = found;
            found.External(external);
            known(true);
            // input the parser refuses ends the session: where the next pack would begin is not known any more
            let refused = false;
            return bytes => {
                if (refused || this.conn !== found) return;
                if (found.receiver.write(new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength), 0, bytes.byteLength) >= 0) return;
                refused = true;
                broken();
            };
        }, () => known(false));
        const line = await port.open(receive, why => { known(false); if (this.port === port) this.drop(why); });
        if (this.port !== port) { void line.close(); return; }     // disconnected meanwhile
        this.line = line;
        const late = setTimeout(() => known(false), 2000);
        const ours = await name;
        clearTimeout(late);
        if (this.port !== port) return;                           // disconnect() has closed the line
        if (!ours) { this.drop("the instrument did not name its link: its firmware is older than this page"); return; }
        wake();
    }

    private drop(why: string): void {
        this.emit("failure", why);
        this.disconnect();
    }

    disconnect(): void {
        const line = this.line, was = this.connected;
        this.port = undefined;
        this.conn = undefined;
        this.line = undefined;
        this.pending.clear();
        this.ets.reset();
        if (this.timer !== undefined) clearTimeout(this.timer);
        this.timer = undefined;
        void line?.close();
        this.connected = false;
        if (was) this.emit("link", false);
    }

    // ------------------------------------------------------------------------------------ sending

    private send(kind: string, make: (conn: Usb) => boolean): void {
        this.pending.set(kind, () => this.conn !== undefined && make(this.conn));
        this.flush();
    }
    private flush(): void {
        if (!this.connected) return;
        for (const [kind, make] of this.pending) if (make()) this.pending.delete(kind);
        if (this.pending.size && this.timer === undefined)
            this.timer = setTimeout(() => { this.timer = undefined; this.flush(); }, 10);
    }

    private readonly patches: { horizontal?: Partial<Horizontal>; vertical?: Partial<Vertical>[]; trigger?: Partial<Trigger>; generator?: Partial<Generator>; wave?: Partial<Wave>; subscription?: Partial<Subscription> } = {};

    /** A rate above the rated one takes the converters overclocked by itself; say `overclock` to choose it. */
    setHorizontal(patch: Partial<Horizontal>): void {
        const h = { ...patch };
        if (h.rate_hz !== undefined) {
            this.wanted = h.rate_hz;
            if (h.overclock === undefined) {
                const inputs = h.inputs ?? this.horizontal?.inputs ?? 2;
                const rated = topRate(inputs, this.gained(), OVERCLOCK.rated, this.wiring?.joined);
                // the digital pins are read by the core, the analog inputs by the converters
                h.overclock = h.rate_hz <= rated * 1.02 ? OVERCLOCK.rated : inputs ? OVERCLOCK.converters : OVERCLOCK.core240;
            }
        }
        this.ets.reset();
        this.patches.horizontal = { ...this.patches.horizontal, ...h };
        this.send("horizontal", conn => {
            const v = new G4.Horizontal();
            Object.assign(v, this.patches.horizontal);
            if (v.rate_hz !== undefined) v.rate_hz = Math.max(1, Math.round(v.rate_hz));
            if (v.length !== undefined) v.length = Math.min(MEMORY, Math.max(16, Math.round(v.length)));
            if (!this.api.send_STM32G474_Horizontal(v, conn)) return false;
            delete this.patches.horizontal;
            return true;
        });
    }
    /** The wires of this assembly, groups of inputs as bit masks: the instrument keeps them in its flash, a group for
        each of its converters. */
    setWiring(joined: readonly number[]): void {
        this.ets.reset();
        this.send("wiring", conn => {
            const p = new G4.Wiring(), groups = joined.filter(g => g).slice(0, CONVERTERS);
            const list = p.joined_new(groups.length).array();
            groups.forEach((g, i) => list[i] = g);
            return this.api.send_STM32G474_Wiring(p, conn);
        });
    }
    /** `offset` is the panel's own: the instrument has none, its range is the gain. */
    setVertical(input: number, patch: Partial<Vertical>): void {
        if (patch.input_range === undefined || !(GAIN_INPUTS >>> input & 1)) return;
        this.ets.reset();
        const all = (this.patches.vertical ??= []);
        all[input] = { ...all[input], ...patch };
        // the rates a gain leaves are known before the instrument answers
        const before = this.vertical[input];
        if (before && before.input_range !== patch.input_range) {
            this.vertical[input] = { ...before, input_range: patch.input_range };
            this.refreshInfo();
        }
        this.send("vertical" + input, conn => {
            const p = this.patches.vertical?.[input] ?? {}, set = G4.Vertical.set;
            let v = set.input(G4.Vertical.EMPTY_PACK, input);
            if (p.input_range !== undefined) v = set.gain(v, p.input_range);
            if (!this.api.send_STM32G474_Vertical(v, conn)) return false;
            delete this.patches.vertical![input];
            return true;
        });
    }
    setTrigger(patch: Partial<Trigger>): void {
        this.ets.reset();
        this.patches.trigger = { ...this.patches.trigger, ...patch };
        this.send("trigger", conn => {
            const p = this.patches.trigger ?? {}, set = G4.Trigger.set;
            let v = G4.Trigger.EMPTY_PACK;
            if (p.mode !== undefined) v = set.mode(v, p.mode);
            if (p.source !== undefined) v = set.source(v, p.source);
            if (p.edge !== undefined) v = set.edge(v, p.edge);
            if (p.level !== undefined) v = set.level(v, Math.min(4095, Math.max(0, Math.round(p.level))));
            if (p.hysteresis !== undefined) v = set.hysteresis(v, Math.round(p.hysteresis));
            if (p.logic_bit !== undefined) v = set.logic_bit(v, p.logic_bit);
            if (p.digital !== undefined) v = set.digital(v, p.digital);
            if (p.running !== undefined) v = set.running(v, p.running);
            if (!this.api.send_STM32G474_Trigger(v, conn)) return false;
            delete this.patches.trigger;
            return true;
        });
    }
    setGenerator(patch: Partial<Generator>): void {
        this.patches.generator = { ...this.patches.generator, ...patch };
        this.send("generator", conn => {
            const p = this.patches.generator ?? {}, set = G4.Square.set;
            let v = G4.Square.EMPTY_PACK;
            if (p.on !== undefined) v = set.on(v, p.on);
            if (p.frequency_hz !== undefined) v = set.frequency_hz(v, Math.round(p.frequency_hz));
            if (p.duty_permille !== undefined) v = set.duty_permille(v, Math.round(p.duty_permille));
            // the header ( what the hardware makes ) is told by the instrument, not asked
            if (!this.api.send_STM32G474_Square(v, 0, conn)) return false;
            delete this.patches.generator;
            return true;
        });
    }
    setWave(patch: Partial<Wave>): void {
        this.patches.wave = { ...this.patches.wave, ...patch };
        this.send("wave", conn => {
            const v = new G4.Wave();
            Object.assign(v, this.patches.wave);
            if (!this.api.send_STM32G474_Wave(v, 0, conn)) return false;
            delete this.patches.wave;
            return true;
        });
    }
    /** One period of the arbitrary waveform, codes 0 .. 4095, up to 2048 of them. */
    setWaveTable(codes: ArrayLike<number>): void {
        this.send("waveTable", conn => {
            const p = new G4.WaveTable();
            const n = Math.min(codes.length, G4.MAX_WAVE), list = p.values_new(n).array();
            for (let i = 0; i < n; i++) list[i] = Math.min(4095, Math.max(0, Math.round(codes[i])));
            return this.api.send_STM32G474_WaveTable(p, conn);
        });
    }
    subscribe(patch: Partial<Subscription>): void {
        this.patches.subscription = { ...this.patches.subscription, ...patch };
        this.send("subscription", conn => {
            const p = this.patches.subscription ?? {}, set = G4.Subscription.set;
            let v = G4.Subscription.EMPTY_PACK;
            if (p.frames !== undefined) v = set.frames(v, p.frames);
            if (p.stream_hz !== undefined) v = set.stream_hz(v, Math.round(p.stream_hz));
            if (p.stream_8_bit !== undefined) v = set.stream_bits(v, p.stream_8_bit ? 0 : 1);
            if (p.settings !== undefined) v = set.settings(v, p.settings);
            if (!this.api.send_STM32G474_Subscription(v, conn)) return false;
            delete this.patches.subscription;
            return true;
        });
    }

    setCalibration(c: Viewer.STM32G474_.Calibration): void { this.send("calibration", conn => this.api.send_STM32G474_Calibration(c, conn)); }
    getState(): void { this.send("getState", conn => this.api.send_GetState(conn)); }
    forceTrigger(): void { this.send("force", conn => this.api.send_ForceTrigger(conn)); }
    restart(): void { this.send("restart", conn => this.api.send_Restart(conn)); }
    /** Into the boot loader of the board, for a new firmware. */
    bootloader(): void { this.send("bootloader", conn => this.api.send_STM32G474_Bootloader(conn)); }

    // ------------------------------------------------------------------------------------ received

    /** Inputs with a gain above 1, a bit mask. */
    protected gained(): number {
        let mask = 0;
        for (let i = 0; i < INPUTS; i++) if (this.vertical[i]?.input_range) mask |= 1 << i;
        return mask;
    }

    protected refreshInfo(): void {
        if (!this.raw) return;
        this.info = decodeInfo(this.raw, this.horizontal?.inputs ?? 2, this.gained(), this.wiring?.joined);
        this.emit("info", this.info);
    }

    onInfo(p: Viewer.STM32G474_.Info): void {
        this.raw = p;
        if (this.calibration) this.calibration = decodeCalibration(this.calibration.raw, p.vdda_mv);
        this.refreshInfo();
    }
    onCalibration(p: Viewer.STM32G474_.Calibration): void {
        this.calibration = decodeCalibration(p, this.raw?.vdda_mv ?? 3300);
        this.emit("calibration", this.calibration);
    }
    onFrame(p: Viewer.STM32G474_.Frame, sequence: number): void {
        this.frameRoom = nextPlace(this.frameRoom, this.keptRoom);
        const frame = decodeFrame(p, sequence, this.calibration, this.frameRooms[this.frameRoom]);
        this.emit("frame", this.ets.take(frame, this.wanted));
    }
    onProblem(code: number): void { this.emit("problem", code); }
    onStreamScale(p: Viewer.STM32G474_.StreamScale): void {
        this.streamed = streamScaleOf(p);
        this.emit("stream", this.streamed);
    }
    onSamples(p: Viewer.STM32G474_.Samples, first_index: number): void {
        const data = p.data;
        if (!data || !this.streamed) return;
        this.emit("samples", decodeSamples(viewOf(data), this.streamed, this.calibration, this.streamRoom), first_index);
    }
    /** The digital stream: the records back into the states of the port, instant by instant. */
    onLogic(p: Viewer.STM32G474_.Logic, first_index: number): void {
        if (!this.streamed) return;
        const n = p.instants, logic = this.streamRoom.of(LOGIC_PLACE, n);
        decodeLogic(p.code, n, p.lines, p.edges, p.order, p.data ? viewOf(p.data) : NO_BYTES, this.streamed.logic, logic);
        this.emit("samples", { logic }, first_index);
    }
    onWiring(p: Viewer.STM32G474_.Wiring): void {
        this.wiring = { joined: listed(p.joined) };
        this.refreshInfo();
        this.emit("wiring", this.wiring);
    }
    onHorizontal(p: Viewer.STM32G474_.Horizontal): void {
        const changed = this.horizontal?.inputs !== p.inputs;
        this.horizontal = {
            inputs: p.inputs!, logic: p.logic ?? 0, rate_hz: p.rate_hz!, length: p.length!,
            pretrigger_permille: p.pretrigger_permille!, acquire: p.acquire!, overclock: p.overclock!,
        };
        if (changed) this.refreshInfo();
        this.emit("horizontal", this.horizontal);
    }
    onVertical(p: Viewer.STM32G474_.Vertical): void {
        const get = G4.Vertical.get, input = get.input(p), before = this.vertical[input]?.input_range;
        const v = this.vertical[input] = { input_range: get.gain(p), offset: this.calibration?.zero[input] ?? 0 };
        if (before !== v.input_range) this.refreshInfo();
        this.emit("vertical", input, v);
    }
    onTrigger(p: Viewer.STM32G474_.Trigger): void {
        const get = G4.Trigger.get;
        this.trigger = {
            mode: get.mode(p), source: get.source(p), digital: get.digital(p), edge: get.edge(p), level: get.level(p),
            hysteresis: get.hysteresis(p), logic_bit: get.logic_bit(p), running: get.running(p),
        };
        this.emit("trigger", this.trigger);
    }
    onSquare(p: Viewer.STM32G474_.Square, actual_mhz: number): void {
        const get = G4.Square.get;
        this.generator = { on: get.on(p), frequency_hz: get.frequency_hz(p), duty_permille: get.duty_permille(p) };
        this.actual_mhz = actual_mhz;
        this.emit("generator", this.generator, actual_mhz);
    }
    onWave(p: Viewer.STM32G474_.Wave, actual_mhz: number): void {
        this.wave = {
            on: p.on!, shape: p.shape!, frequency_hz: p.frequency_hz!, amplitude: p.amplitude!, offset: p.offset!,
            duty_permille: p.duty_permille!,
        };
        this.wave_mhz = actual_mhz;
        this.emit("wave", this.wave, actual_mhz);
    }
    onSubscription(p: Viewer.STM32G474_.Subscription): void {
        const get = G4.Subscription.get;
        this.subscription = { frames: get.frames(p), stream_hz: get.stream_hz(p), stream_8_bit: get.stream_bits(p) === 0, settings: get.settings(p) };
        this.emit("subscription", this.subscription);
    }

    // ------------------------------------------------------------------------------------ volts

    /** Volts at the input of a code ( 12-bit scale, may be fractional ) of an input at a range. */
    volts(input: number, code: number, input_range: number, _offset?: number): number {
        const c = this.calibration;
        const uv = c?.raw_uv_per_code[input * MAX_RANGES + input_range] || (this.info?.vdda_mv || 3300) * 1000 / 4095 / (1 << input_range);
        return (code - (c?.zero[input] ?? 0)) * uv / 1e6;
    }
}
