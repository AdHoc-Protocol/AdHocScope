// Data files: the one format every instrument of AdHocScope saves in ( connection DataFile of
// common/protocol/AdHocScope.cs, common/typescript/core/files.ts ) - Signature, Passport, then settings and data. Here a
// capture, a part of the sample stream or the table of the long recorder of this board becomes its packs, and back.
// The samples are codes with what each code means - volts and the code of 0 V - so a reader needs nothing of this board:
// a capture keeps every input as it was taken, each in a block of its own with its own times, codes in sixteenths.
// `reader` gives a file in volts to the index of recordings, see recording.ts.

import AdHoc from "../../../common/typescript/protocol/Viewer/lib/AdHoc";
import DataFile from "../../../common/typescript/protocol/Viewer/gen/DataFile/Connection";
import DataFile_Actor0 from "../../../common/typescript/protocol/Viewer/gen/DataFile/Actor0";
import { readFile as readData, writeFile, Refusal, type DataContent, type Item } from "../../../common/typescript/core/files.ts";
import {
    bitsOf, decodeInfo, frameOf, G4, items16, Viewer, AVAILABLE, INPUT_NAMES, INPUTS, MAX_RANGES, MEMORY, OVERCLOCK, PINS, STREAM_8,
    topRate, type Calibration, type Frame, type Info, type Own, type Samples, type StreamScale, type Taken,
} from "./scope.ts";
import { TDIV_NS, VDIV_MV, type Settings } from "./panel.ts";
import type { Instants, PackSink, Reader } from "./recording.ts";

export const INSTRUMENT = "AdHoc G431 oscilloscope";
const VIEWER = "AdHocScope STM32G431, https://adhoc-protocol.github.io/AdHocScope";

/** Passport.channels: the analog inputs of this chip, in the order of Input. */
const CHANNELS = bitsOf(AVAILABLE);
const channelOf = (input: number) => Math.max(0, CHANNELS.indexOf(input));

/** One step of a part of the sample stream: the scale from here on, samples, or `lost` instants from `first` on. */
export type StreamPart = { scale: StreamScale } | ({ first: number } & Samples) | { first: number; lost: number };
/** The table of the long recorder: for every interval the lowest, the mean and the highest voltage, NaN - nothing seen.
    `input` - the analog input it is of. */
export interface LogData { startMs: number; intervalS: number; min: ArrayLike<number>; avg: ArrayLike<number>; max: ArrayLike<number>; input?: number }
export interface Recording {
    info: Info | undefined; calibration: Calibration | undefined; frames: Frame[]; stream: StreamPart[];
    log: LogData | undefined;
    /** By input: 1 or 10, the probe it was taken with; absent: the file says nothing of it. */
    probe: (number | undefined)[];
}

const NOTHING = "The file holds no capture, stream or record";
/** Points of a custom waveform the board keeps: a longer one is taken at even steps ( firmware/src/gen.c ). */
const WAVE_POINTS = 512;
const MAX_LOG_POINTS = 1 << 22; // a file that claims more is not one of ours

// ------------------------------------------------------------------------------------------------ writing

function signature(info: Info | undefined): Viewer.Signature {
    const s = new Viewer.Signature();
    s.instrument = INSTRUMENT;
    s.viewer = VIEWER;
    s.firmware = info ? `${info.major}.${info.minor}.${info.patch}` : undefined;
    return s;
}

/** What the board can, as the common format says it: a viewer of another instrument builds its controls from it. */
function passport(info: Info | undefined): Viewer.Passport {
    const p = new Viewer.Passport();
    if (info?.uid) p.serial = Array.from(info.uid, w => w.toString(16).padStart(8, "0")).join("");
    p.features = Viewer.Features.Stream | Viewer.Features.ForceTrigger | Viewer.Features.FirmwareUpdate;
    const channels = p.channels_new(CHANNELS.length);
    CHANNELS.forEach((input, c) => {
        const spec = new Viewer.ChannelSpec();
        spec.name = INPUT_NAMES[input];
        const uv = spec.uv_per_div_new(VDIV_MV.length).array();
        VDIV_MV.forEach((mv, i) => uv[i] = mv * 1000);
        spec.probe_tenths_new(2).array().set([10, 100]);
        const couplings = spec.couplings_new(2);
        couplings.set1(0, Viewer.Coupling.DC);
        couplings.set1(1, Viewer.Coupling.AC);
        channels[c] = spec;
    });
    const lines = p.lines_new(16);
    for (let n = 0; n < 16; n++) lines[n] = `PB${n}`;
    const times = p.ps_per_div_new(TDIV_NS.length);
    TDIV_NS.forEach((ns, i) => times[i] = ns * 1000);
    p.divisions_x = 10;
    p.divisions_y = 8;
    p.record_lengths_new(5).array().set([512, 1024, 2048, 4096, MEMORY]);
    p.max_rate_hz = topRate(1 << 1, 0, OVERCLOCK.converters);
    p.max_stream_hz = STREAM_8;
    p.trigger_types_new(1).set1(0, Viewer.TriggerType.Edge);
    const modes = p.trigger_modes_new(3);
    [Viewer.TriggerMode.Auto, Viewer.TriggerMode.Normal, Viewer.TriggerMode.Single].forEach((m, i) => modes.set1(i, m));
    const slopes = p.slopes_new(2);
    slopes.set1(0, Viewer.Slope.Rising);
    slopes.set1(1, Viewer.Slope.Falling);
    p.trigger_channels = (1 << CHANNELS.length) - 1;
    p.trigger_lines = 0xFFFF;
    const generator = (name: string, shapes: Viewer.Waveform[], max_hz: number) => {
        const g = new Viewer.GeneratorSpec();
        g.name = name;
        const list = g.waveforms_new(shapes.length);
        shapes.forEach((s, i) => list.set1(i, s));
        g.min_mhz = 1000;
        g.max_mhz = max_hz * 1000;
        g.max_duty_permille = 1000;
        return g;
    };
    const generators = p.generators_new(2);
    generators[0] = generator(PINS.square, [Viewer.Waveform.Square], 100_000_000);
    const wave = generators[1] = generator(PINS.wave, [Viewer.Waveform.Sine, Viewer.Waveform.Triangle, Viewer.Waveform.Sawtooth, Viewer.Waveform.Square,
        Viewer.Waveform.Noise, Viewer.Waveform.DC, Viewer.Waveform.Custom], 7_000_000);
    wave.max_amplitude_mv = wave.max_offset_mv = 3300;
    wave.table_points = WAVE_POINTS;
    wave.table_bits = 12;
    return p;
}

/** Microvolts at the input of one code of an input at a range, as the page reads it. */
const uvOf = (info: Info | undefined, calibration: Calibration | undefined, input: number, range: number): number =>
    calibration?.raw_uv_per_code[input * MAX_RANGES + range] || (info?.vdda_mv || 3300) * 1000 / 4095 / (1 << range);

function slot(channel: number, kind: Viewer.SlotKind, nv: number, zero_q8: number, probe: number, delay: number): Viewer.Slot {
    const s = new Viewer.Slot();
    s.channel = channel;
    s.kind = kind;
    s.nv_per_code = Math.round(nv);
    s.zero_q8 = Math.round(zero_q8);
    s.probe_tenths = probe * 10;
    s.delay = delay;
    return s;
}

/** Ticks of the time of a capture the program has put together: a step of its grid. */
const STEP = 1000;

/** The samples of a capture the program has put together: every input on its grid. */
function gridTaken(f: Frame): Taken {
    const step = Math.max(1, Math.min(STEP, Math.floor(4_000_000_000 / f.rate_hz)));
    const first = Math.round((-f.trigger_index - f.trigger_offset) * step);
    return {
        tick_hz: Math.round(f.rate_hz * step),
        own: bitsOf(f.inputs).map(input => ({ input, first, period: step, codes: items16(f.ch[input])! })),
        logic: f.logic && { pins: f.logic_pins, first, period: step, samples: items16(f.logic)! },
    };
}

/** Instants of a window of at most `most` around the trigger, of `length` of them: where it begins. */
const around = (length: number, trigger: number, most: number): number =>
    Math.min(Math.max(0, trigger - (most >> 1)), Math.max(0, length - most));

/** The bits of the lines of `pins`, `width` of them a sample, one sample after another, the low bit of a byte first. */
function packLines(states: Uint16Array, pins: readonly number[], width: number, out: Uint8Array): void {
    for (let i = 0; i < states.length; i++) {
        let v = 0;
        for (let k = 0; k < pins.length; k++) v |= (states[i] >>> pins[k] & 1) << k;
        const at = i * width;
        if (width === 16) { out[at >> 3] = v; out[(at >> 3) + 1] = v >> 8; }
        else out[at >> 3] |= v << (at & 7);
    }
}
const widthOf = (lines: number): number => lines <= 1 ? 1 : lines <= 2 ? 2 : lines <= 4 ? 4 : lines <= 8 ? 8 : 16;

function captureOf(f: Frame, info: Info | undefined, calibration: Calibration | undefined, probe: (input: number) => number): Viewer.Capture {
    const peak = f.acquire === 2 && f.inputs ? 2 : 1, taken = f.taken?.() ?? gridTaken(f);
    const capture = new Viewer.Capture();
    capture.record = f.sequence >>> 0;
    capture.triggered = f.triggered;
    const blocks = capture.blocks_new(taken.own.length);
    taken.own.forEach((own, b) => {
        const block = new Viewer.Block();
        const groups = Math.floor(own.codes.length / peak), most = Math.floor(Viewer.MAX_BLOCK_BYTES / 2 / peak);
        const from = around(groups, Math.round(-own.first / own.period), most), n = Math.min(groups, most);
        block.tick_hz = taken.tick_hz;
        block.period = own.period;
        block.start = own.first + from * own.period;
        block.format = Viewer.SampleFormat.U16;
        block.divisor = 16;
        const nv = uvOf(info, calibration, own.input, f.range[own.input]) * 1000, zero_q8 = (f.zero[own.input] ?? 0) * 256;
        const slots = block.slots_new(peak), c = channelOf(own.input);
        for (let k = 0; k < peak; k++) slots[k] = slot(c, peak === 1 ? Viewer.SlotKind.Value : k ? Viewer.SlotKind.Max : Viewer.SlotKind.Min, nv, zero_q8, probe(own.input), 0);
        const codes = block.codes_new(n * peak * 2).array(), source = own.codes.subarray(from * peak, (from + n) * peak);
        for (let i = 0; i < source.length; i++) { codes[2 * i] = source[i]; codes[2 * i + 1] = source[i] >> 8; }
        blocks[b] = block;
    });
    const logic = taken.logic;
    if (logic) {
        const pins = bitsOf(logic.pins), width = widthOf(pins.length), most = Math.floor(Viewer.MAX_BLOCK_BYTES * 8 / width);
        const from = around(logic.samples.length, Math.round(-logic.first / logic.period), most);
        const samples = logic.samples.subarray(from, from + most);
        const lines = new Viewer.Lines();
        lines.tick_hz = taken.tick_hz;
        lines.period = logic.period;
        lines.start = logic.first + from * logic.period;
        lines.lines = logic.pins;
        lines.width = width;
        lines.samples = samples.length;
        packLines(samples, pins, width, lines.bits_new(Math.ceil(samples.length * width / 8)).array().fill(0));
        capture.lines = lines;
    }
    return capture;
}

/** How the panel stood, as the settings packs of the common format say it. */
function settingsOf(s: Settings, f: Frame, info: Info | undefined, calibration: Calibration | undefined): Item[] {
    const inputs = bitsOf(f.inputs), peak = f.acquire === 2 && f.inputs ? 2 : 1;
    const instants = inputs.length ? f.ch[inputs[0]]!.size / peak : f.logic?.size ?? 0;
    const horizontal = new Viewer.Horizontal();
    horizontal.time_div = s.timeDiv;
    horizontal.acquire = s.acquire;
    horizontal.record_length = instants;
    horizontal.trigger_permille = Math.min(1000, Math.max(0, Math.round(1000 * (f.trigger_index + f.trigger_offset) / Math.max(1, instants))));
    const items: Item[] = [{ horizontal }];
    const set = Viewer.Channel.set;
    for (const input of inputs) {
        const c = s.channel[input];
        let v = set.channel(Viewer.Channel.EMPTY_PACK, channelOf(input));
        v = set.on(v, true);
        v = set.range_index(v, c.voltsDiv);
        v = set.probe(v, c.probe);
        v = set.coupling(v, c.coupling === 0 ? Viewer.Coupling.AC : Viewer.Coupling.DC);
        v = set.smoothing(v, c.smoothing);
        items.push({ channel: v });
    }
    const trigger = new Viewer.Trigger();
    trigger.mode = s.triggerMode;
    trigger.kind = Viewer.TriggerType.Edge;
    trigger.slope = s.edge;
    trigger.source = s.digital ? 128 + s.logicBit : channelOf(s.source);
    if (!s.digital) {
        const range = f.range[s.source];
        trigger.level_q8 = Math.round((s.level * 1e6 / uvOf(info, calibration, s.source, range) + (f.zero[s.source] ?? 0)) * 256);
    }
    items.push({ trigger });
    return items;
}

/** Captures, the latest settings of the panel with them. */
export function writeFrames(frames: readonly Frame[], info?: Info, calibration?: Calibration, settings?: Settings): Uint8Array<ArrayBuffer> {
    const probe = (input: number) => settings?.channel[input]?.probe === 1 ? 10 : 1;
    const items: Item[] = settings && frames.length ? settingsOf(settings, frames[0], info, calibration) : [];
    for (const f of frames) items.push({ capture: captureOf(f, info, calibration, probe) });
    return writeFile({ signature: signature(info), passport: passport(info), items });
}

/** A part of the sample stream. `settings` - for the probe of each input, when the scales do not say it. */
export function writeStream(stream: readonly StreamPart[], info?: Info, calibration?: Calibration, settings?: Settings): Uint8Array<ArrayBuffer> {
    const items: Item[] = [];
    let k = 0, width = 8, pins: number[] = [];
    const add = (data: Uint8Array, first: number) => {
        const pack = new Viewer.StreamData();
        pack.codes_new(data.length).array().set(data);
        items.push({ stream: pack, first });
    };
    for (const part of stream)
        if ("scale" in part) {
            const scale = part.scale;
            k = scale.inputs.length;
            pins = bitsOf(scale.logic);
            width = pins.length <= 8 ? 8 : 16;               // whole bytes: a pack carries no count of its samples
            const start = new Viewer.StreamStart();
            // the period in whole ticks; a rate that does not divide its clock gets a clock of its own
            const exact = Math.abs(scale.tick_hz / Math.max(1, Math.round(scale.tick_hz / scale.rate_hz)) - scale.rate_hz) <= scale.rate_hz * 1e-7;
            start.tick_hz = exact ? scale.tick_hz : Math.round(scale.rate_hz * STEP);
            start.period = exact ? Math.round(scale.tick_hz / scale.rate_hz) : STEP;
            start.format = scale.bits === 8 || !k ? Viewer.SampleFormat.U8 : Viewer.SampleFormat.U16;
            start.divisor = scale.bits === 8 || !k ? 1 : 16;
            start.lines = k ? 0 : scale.logic;
            start.width = k ? 0 : width;
            const slots = start.slots_new(k);
            scale.inputs.forEach((input, at) => {
                const uv = scale.uv?.[at] ?? uvOf(info, calibration, input, scale.range[at]);
                const zero = scale.zero?.[at] ?? calibration?.zero[input] ?? 0;
                // 8 bits: the upper byte of a code, the code itself being raw * 16 + 8
                const nv = scale.bits === 8 ? uv * 16_000 : uv * 1000, zero_q8 = scale.bits === 8 ? (zero - 8) * 16 : zero * 256;
                const probe = settings?.channel[input]?.probe === 1 ? 10 : 1;
                const delay = Math.round((scale.offset_ticks[at] ?? 0) * start.tick_hz / scale.tick_hz);
                slots[at] = slot(channelOf(input), Viewer.SlotKind.Value, nv, zero_q8, probe, delay);
            });
            items.push({ streamStart: start });
        } else if ("lost" in part) items.push({ lost: part.lost as Viewer.Lost, first: part.first });
        else if (part.logic) {
            const states = part.logic, step = Viewer.MAX_STREAM_BYTES * 8 / width;
            for (let at = 0; at < states.length; at += step) {
                const some = states.subarray(at, at + step), pack = new Viewer.LinesData();
                packLines(some, pins, width, pack.bits_new(some.length * width / 8).array().fill(0));
                items.push({ lines: pack, first: part.first + at });
            }
        } else if (part.high && k) {
            const step = Math.floor(Viewer.MAX_STREAM_BYTES / k) * k;
            for (let at = 0; at < part.high.length; at += step) add(part.high.subarray(at, at + step), part.first + at / k);
        } else if (part.codes && k) {
            const codes = part.codes, step = Math.floor(Viewer.MAX_STREAM_BYTES / 2 / k) * k;
            for (let at = 0; at < codes.length; at += step) {
                const some = codes.subarray(at, at + step), data = new Uint8Array(2 * some.length);
                for (let i = 0; i < some.length; i++) { data[2 * i] = some[i]; data[2 * i + 1] = some[i] >> 8; }
                add(data, part.first + at / k);
            }
        }
    return writeFile({ signature: signature(info), passport: passport(info), items });
}

export function writeLog(log: LogData, info?: Info): Uint8Array<ArrayBuffer> {
    const items: Item[] = [], chunk = Viewer.MAX_POINTS;
    for (let first = 0; first === 0 || first < log.avg.length; first += chunk) {
        const n = Math.max(0, Math.min(chunk, log.avg.length - first)), pack = new Viewer.LogPoints();
        pack.channel = channelOf(log.input ?? CHANNELS[0]);
        pack.unit = Viewer.Unit.Volt;
        pack.start_ms = Math.round(log.startMs);
        pack.interval_ms = Math.round(log.intervalS * 1000);
        pack.first = first;
        const lists = [pack.min_new(n).array(), pack.avg_new(n).array(), pack.max_new(n).array()];
        for (let i = 0; i < n; i++) {
            lists[0][i] = log.min[first + i];
            lists[1][i] = log.avg[first + i];
            lists[2][i] = log.max[first + i];
        }
        items.push({ log: pack });
    }
    return writeFile({ signature: signature(info), passport: passport(info), items });
}

// ------------------------------------------------------------------------------------------------ reading

/** The input of the chip each channel of a Passport is, -1: none of this board's. */
const inputsOf = (p: Viewer.Passport): number[] => (p.channels ?? []).map(c => {
    const input = (INPUT_NAMES as readonly string[]).indexOf(c?.name ?? "");
    return input >= 0 && AVAILABLE >>> input & 1 ? input : -1;
});

/** What the slots of a file say of each input: its probe, the code of 0 V, and a range for each size of a code. */
class Scales {
    private readonly uv = new Float32Array(INPUTS * MAX_RANGES);
    private readonly known: number[][] = [];
    private readonly zero = new Array<number>(INPUTS).fill(0);
    readonly probe: (number | undefined)[] = new Array(INPUTS).fill(undefined);
    used = false;

    /** The range that stands for codes of `nv` nanovolts of an input. */
    range(input: number, nv: number): number {
        const list = this.known[input] ??= [];
        let r = list.indexOf(nv);
        if (r < 0) {
            r = Math.min(list.length, MAX_RANGES - 1);
            list[r] = nv;
            this.uv[input * MAX_RANGES + r] = nv / 1000;
        }
        return r;
    }

    take(input: number, nv: number, zero: number, probeTenths: number): number {
        if (!this.used) this.used = true;
        this.zero[input] = zero;
        this.probe[input] = probeTenths >= 100 ? 10 : 1;
        return this.range(input, nv);
    }

    uvOf(input: number, range: number): number { return this.uv[input * MAX_RANGES + range] || 3_300_000 / 4095; }

    calibration(): Calibration | undefined {
        return this.used ? {
            raw_uv_per_code: this.uv, zero: this.zero, converter_offset: [0, 0, 0, 0, 0], converter_gain: [1, 1, 1, 1, 1],
            raw: new G4.Calibration(), tables: [],
        } : undefined;
    }
}

const BITS: Record<number, number> = {
    [Viewer.SampleFormat.U8]: 8, [Viewer.SampleFormat.S8]: 8, [Viewer.SampleFormat.U16]: 16, [Viewer.SampleFormat.S16]: 16,
    [Viewer.SampleFormat.U32]: 32, [Viewer.SampleFormat.U12]: 12,
};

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

const listBytes = (list: { array(): Uint8Array; size: number } | undefined) => list ? list.array().subarray(0, list.size) : new Uint8Array(0);
const sixteenths = (code: number) => code <= 0 ? 0 : code >= 4095.9375 ? 65535 : Math.round(code * 16);

/** The states of the port out of packed lines: `width` bits a sample, a bit for each line of `lines` in their order. */
function unpackLines(bytes: Uint8Array, lines: number, width: number, samples: number, out: Uint16Array): void {
    const pins = bitsOf(lines);
    for (let i = 0; i < samples; i++) {
        const at = i * width;
        const v = width >= 16 ? bytes[at >> 3] | bytes[(at >> 3) + 1] << 8 : bytes[at >> 3] >> (at & 7);
        let state = 0;
        for (let k = 0; k < pins.length; k++) state |= (v >>> k & 1) << pins[k];
        out[i] = state;
    }
}

/** A capture of a file as the program reads one. `refuse` - a channel of the file is no input of this board. */
function captureFrame(c: Viewer.Capture, inputs: readonly number[], scales: Scales, acquire: number, refuse: () => never): Frame {
    const blocks = c.blocks ?? [], range = new Array<number>(INPUTS).fill(0), zero = new Array<number>(INPUTS).fill(0);
    const tick_hz = blocks[0]?.tick_hz || c.lines?.tick_hz || 1;
    const own = new Map<number, { first: number; period: number; chunks: Uint16Array[]; length: number }>();
    let peak = false;
    for (const block of blocks) {
        const slots = block.slots ?? [];
        if (!slots.length || !block.tick_hz) continue;
        const bytes = listBytes(block.codes), six = block.sixteenths, unit = 1 / (block.divisor || 1);
        const groups = Math.floor(Math.floor(bytes.length * 8 / BITS[block.format]) / slots.length);
        const channels = [...new Set(slots.map(s => s.channel))];
        const scale = tick_hz / block.tick_hz;
        for (const channel of channels) {
            const input = inputs[channel] ?? -1;
            if (input < 0) refuse();
            // the slots of the channel in the group, in time: interleaved converters, or the lowest and the highest
            const places = slots.map((_, i) => i).filter(i => slots[i].channel === channel).sort((a, b) => slots[a].delay - slots[b].delay);
            const first = slots[places[0]];
            const paired = places.length === 2 && first.kind !== Viewer.SlotKind.Value;
            if (paired) places.sort((a, b) => slots[a].kind - slots[b].kind);   // Min, then Max
            peak ||= paired;
            const codes = new Uint16Array(groups * places.length);
            for (let g = 0; g < groups; g++)
                for (let k = 0; k < places.length; k++) {
                    const i = g * slots.length + places[k];
                    let code = numberAt(block.format, bytes, i) * unit;
                    if (six && i < six.size) code += block.sixteenthsˑ(i) / 16;
                    codes[g * places.length + k] = sixteenths(code);
                }
            range[input] = scales.take(input, first.nv_per_code, first.zero_q8 / 256, first.probe_tenths);
            zero[input] = first.zero_q8 / 256;
            const period = block.period * scale / (paired ? 1 : places.length);
            let one = own.get(input);
            if (!one) own.set(input, one = { first: (Number(block.start) + first.delay) * scale, period, chunks: [], length: 0 });
            one.chunks.push(codes);
            one.length += codes.length;
        }
    }
    const list: Own[] = [...own.keys()].sort((a, b) => a - b).map(input => {
        const one = own.get(input)!;
        let codes = one.chunks[0];
        if (one.chunks.length > 1) {
            codes = new Uint16Array(one.length);
            let at = 0;
            for (const chunk of one.chunks) { codes.set(chunk, at); at += chunk.length; }
        }
        return { input, first: one.first, period: one.period, codes };
    });
    const taken: Taken = { tick_hz, own: list };
    const lines = c.lines;
    if (lines && lines.lines && lines.width && lines.tick_hz) {
        const bytes = listBytes(lines.bits), samples = Math.min(lines.samples, Math.floor(bytes.length * 8 / lines.width));
        const states = new Uint16Array(samples), scale = tick_hz / lines.tick_hz;
        unpackLines(bytes, lines.lines, lines.width, samples, states);
        taken.logic = { pins: lines.lines & 0xFFFF, first: Number(lines.start) * scale, period: lines.period * scale, samples: states };
    }
    return frameOf(taken, c.record, c.triggered, peak ? 2 : acquire, range, zero);
}

/** The scale of a stream of a file. */
function scaleOf(p: Viewer.StreamStart, inputs: readonly number[], scales: Scales, refuse: () => never): StreamScale {
    const slots = p.slots ?? [], bits: 8 | 12 = p.format === Viewer.SampleFormat.U8 && (p.divisor || 1) === 1 ? 8 : 12;
    const taken = slots.map(s => {
        const input = inputs[s.channel] ?? -1;
        return input < 0 ? refuse() : input;
    });
    const uv = slots.map(s => bits === 8 ? s.nv_per_code / 16_000 : s.nv_per_code / 1000);
    const zero = slots.map(s => bits === 8 ? s.zero_q8 / 16 + 8 : s.zero_q8 / 256);
    const range = slots.map((s, k) => scales.take(taken[k], uv[k] * 1000, zero[k], s.probe_tenths));
    return {
        rate_hz: p.tick_hz / (p.period || 1), tick_hz: p.tick_hz, acquire: 0, overclock: 0, inputs: taken,
        logic: slots.length ? 0 : p.lines & 0xFFFF, range, converter: taken.map(() => 0),
        offset_ticks: slots.map(s => s.delay), bits, uv, zero,
    };
}

/** The values of a pack of the stream of a file as the program reads them. */
function samplesOfPack(p: Viewer.StreamData, start: Viewer.StreamStart, scale: StreamScale): Samples {
    const bytes = listBytes(p.codes);
    if (scale.bits === 8) return { high: bytes.slice() };
    const n = Math.floor(bytes.length * 8 / BITS[start.format]), codes = new Uint16Array(n), six = p.sixteenths;
    const unit = 1 / (start.divisor || 1);
    for (let i = 0; i < n; i++) {
        let code = numberAt(start.format, bytes, i) * unit;
        if (six && i < six.size) code += p.sixteenthsˑ(i) / 16;
        codes[i] = sixteenths(code);
    }
    return { codes };
}

function statesOfPack(p: Viewer.LinesData, start: Viewer.StreamStart, scale: StreamScale): Uint16Array {
    const bytes = listBytes(p.bits), n = start.width ? Math.floor(bytes.length * 8 / start.width) : 0;
    const states = new Uint16Array(n);
    unpackLines(bytes, scale.logic, start.width, n, states);
    return states;
}

function infoOf(content: DataContent): Info {
    const p = new G4.Info();
    [p.major, p.minor, p.patch] = [0, 1, 2].map(i => Number(content.signature.firmware?.split(".")[i]) || 0);
    const serial = content.passport.serial;
    if (serial && serial.length === 24) {
        const uid = p.uid_new();
        for (let i = 0; i < 3; i++) uid[i] = parseInt(serial.slice(8 * i, 8 * i + 8), 16) >>> 0;
    }
    p.vdda_mv = 3300;
    return decodeInfo(p);
}

/** What a data file holds; throws a Refusal, or an Error that says why, when it can not be shown here. */
export function readFile(bytes: Uint8Array): Recording {
    const content = readData(bytes), { signature, passport, items } = content;
    const inputs = inputsOf(passport), scales = new Scales();
    const refuse = (): never => {
        throw new Refusal(`This file was written by ${signature.instrument || "another instrument"}: its inputs are not those of this board.` +
            (signature.viewer ? ` Its viewer: ${signature.viewer}.` : ""), signature);
    };
    const result: Recording = { info: infoOf(content), calibration: undefined, frames: [], stream: [], log: undefined, probe: scales.probe };
    let start: Viewer.StreamStart | undefined, scale: StreamScale | undefined, acquire = 0;
    const log: { min: number[]; avg: number[]; max: number[] } = { min: [], avg: [], max: [] };
    for (const item of items)
        if ("horizontal" in item) acquire = item.horizontal.acquire === Viewer.Acquire.Average ? 1 : 0;
        else if ("capture" in item) result.frames.push(captureFrame(item.capture, inputs, scales, acquire, refuse));
        else if ("streamStart" in item) {
            start = item.streamStart;
            scale = scaleOf(start, inputs, scales, refuse);
            result.stream.push({ scale });
        } else if ("stream" in item) { if (start && scale?.inputs.length) result.stream.push({ first: item.first, ...samplesOfPack(item.stream, start, scale) }); }
        else if ("lines" in item) { if (start && scale) result.stream.push({ first: item.first, logic: statesOfPack(item.lines, start, scale) }); }
        else if ("lost" in item) result.stream.push({ first: item.first, lost: Number(item.lost) });
        else if ("log" in item) {
            const p = item.log, n = p.raw_min?.size ?? 0;
            if (p.first + n > MAX_LOG_POINTS) refuse();
            result.log ??= { startMs: Number(p.start_ms), intervalS: p.interval_ms / 1000, min: log.min, avg: log.avg, max: log.max, input: inputs[p.channel] };
            for (let i = 0; i < n; i++) {
                log.min[p.first + i] = p.raw_min!.view()[i];
                log.avg[p.first + i] = p.raw_avg!.view()[i];
                log.max[p.first + i] = p.raw_max!.view()[i];
            }
        }
    result.calibration = scales.calibration();
    if (!result.frames.length && !result.stream.length && !result.log) throw new Error(NOTHING);
    return result;
}

// ------------------------------------------------------------------------------------------------ reading recordings

/** A parser of a recording: the state its packs are read by, and the arrays filled again for each. */
interface Parsing {
    link: DataFile; sink: PackSink;
    inputs: number[]; scales: Scales; acquire: number;
    start: Viewer.StreamStart | undefined; scale: StreamScale | undefined;
    data: Instants; volts: Float32Array; states: Uint16Array;
}
let parsing: Parsing | undefined;
let indexing = false;

/** The position in the piece being read just behind the pack being told. */
const at = () => (parsing!.link.receiver as unknown as { byte: number }).byte;

function voltsFor(p: Parsing, n: number): Float32Array {
    if (p.volts.length < n) p.volts = new Float32Array(n);
    return p.volts;
}

function instants(p: Parsing, count: number, inputs: number, volts: Float32Array, lines: number, states: Uint16Array): Instants {
    const d = p.data;
    d.count = count;
    d.inputs = inputs;
    d.volts = volts;
    d.lines = lines;
    d.states = states;
    return d;
}

/** Volts at the tip of the probe of code `c` ( 12-bit scale ) are ( c - zero ) * step. */
function ladder(p: Parsing, input: number, uv: number, zero: number): { zero: number; step: number } {
    return { zero, step: uv * (p.scales.probe[input] ?? 1) / 1e6 };
}

const refuseIndexed = (): never => { throw new Error("This file is of another instrument"); };

/** A capture as instants: a value of each input and of the port; Peak: the lowest and the highest, two instants. */
function takeCapture(p: Parsing, c: Viewer.Capture): void {
    const f = captureFrame(c, p.inputs, p.scales, p.acquire, refuseIndexed), inputs = bitsOf(f.inputs), k = inputs.length;
    const peak = f.acquire === 2 && k ? 2 : 1, count = k ? f.ch[inputs[0]]!.size : f.logic?.size ?? 0;
    const volts = voltsFor(p, count * k);
    for (let e = 0; e < k; e++) {
        const input = inputs[e], codes = f.ch[input]!.array(), l = ladder(p, input, p.scales.uvOf(input, f.range[input]), f.zero[input]);
        const zero = l.zero * 16, step = l.step / 16;
        for (let i = 0; i < count; i++) volts[i * k + e] = (codes[i] - zero) * step;
    }
    let states = p.states;
    if (f.logic) {
        const own = f.logic.array();
        if (states.length < count) states = p.states = new Uint16Array(count);
        for (let i = 0; i < count; i++) states[i] = own[peak === 2 ? i >> 1 : i];
    }
    p.sink.frame(instants(p, count, f.inputs, volts, f.logic ? f.logic_pins : 0, states), f.rate_hz * peak, at());
}

function takeStream(p: Parsing, pack: Viewer.StreamData): void {
    const scale = p.scale;
    if (!scale?.inputs.length || !p.start) return p.sink.samples(instants(p, 0, 0, p.volts, 0, p.states), at());
    const part = samplesOfPack(pack, p.start, scale), k = scale.inputs.length;
    const codes = part.codes, high = part.high, count = Math.floor((codes?.length ?? high!.length) / k);
    const volts = voltsFor(p, count * k), order = scale.inputs.map((_, e) => e).sort((a, b) => scale.inputs[a] - scale.inputs[b]);
    let mask = 0;
    order.forEach((from, e) => {
        const input = scale.inputs[from], l = ladder(p, input, scale.uv![from], scale.zero![from]);
        mask |= 1 << input;
        if (codes) for (let i = 0, zero = l.zero * 16, step = l.step / 16; i < count; i++) volts[i * k + e] = (codes[i * k + from] - zero) * step;
        else for (let i = 0; i < count; i++) volts[i * k + e] = (high![i * k + from] * 16 + 8 - l.zero) * l.step;
    });
    p.sink.samples(instants(p, count, mask, volts, 0, p.states), at());
}

function takeLines(p: Parsing, pack: Viewer.LinesData): void {
    const scale = p.scale;
    if (!scale || !p.start) return p.sink.samples(instants(p, 0, 0, p.volts, 0, p.states), at());
    const states = statesOfPack(pack, p.start, scale);
    p.sink.samples(instants(p, states.length, 0, p.volts, scale.logic, states), at());
}

function listenForIndex(): void {
    if (indexing) return;
    indexing = true;
    const on = DataFile_Actor0.Start.OnReceived;
    /** The handlers end with ( connection, actor ): only the packs of the file being indexed are taken. */
    const mine = <A extends unknown[]>(handle: (p: Parsing, ...a: A) => void) => (...a: A) => {
        if (parsing && a[a.length - 2] === parsing.link) handle(parsing, ...a);
    };
    on.Signature.handlers.subscribe(mine((p, _pack: Viewer.Signature, ..._: unknown[]) => p.sink.head(2, at())));
    on.Passport.handlers.subscribe(mine((p, pack: Viewer.Passport, ..._: unknown[]) => { p.inputs = inputsOf(pack); p.sink.head(0, at()); }));
    on.Horizontal.handlers.subscribe(mine((p, pack: Viewer.Horizontal, ..._: unknown[]) => { p.acquire = pack.acquire === Viewer.Acquire.Average ? 1 : 0; }));
    on.StreamStart.handlers.subscribe(mine((p, pack: Viewer.StreamStart, ..._: unknown[]) => {
        p.start = pack;
        p.scale = scaleOf(pack, p.inputs, p.scales, refuseIndexed);
        p.sink.scale(p.scale.rate_hz, at());
    }));
    on.StreamData.handlers.subscribe((pack: Viewer.StreamData, _: unknown, link: unknown) => { if (parsing && link === parsing.link) takeStream(parsing, pack); });
    on.LinesData.handlers.subscribe((pack: Viewer.LinesData, _: unknown, link: unknown) => { if (parsing && link === parsing.link) takeLines(parsing, pack); });
    on.Lost.handlers.subscribe((pack: Viewer.Lost, _: unknown, link: unknown) => { if (parsing && link === parsing.link) parsing.sink.lost(Number(pack), at()); });
    on.Capture.handlers.subscribe(mine((p, pack: Viewer.Capture, ..._: unknown[]) => takeCapture(p, pack)));
    on.TimeMark.handlers.subscribe(mine((p, pack: Viewer.TimeMark, ..._: unknown[]) => p.sink.mark(Number(pack), at())));
}

/** A connection with nothing on the other side: the packs of a file are pushed into it. */
function offline(): DataFile {
    const link = new DataFile();
    link.External({
        isOpen: true, transmitTimeout: 0, receiveTimeout: 0, WakeTransmit(): void { },
        abort(): void { throw new Error("not packs"); },
    } as unknown as AdHoc.Connection.External);
    return link;
}

/** Reads a recording for the index of recording.ts: the pieces given to the parser are the file in order. */
export const reader: Reader = sink => {
    listenForIndex();
    const p: Parsing = {
        link: offline(), sink, inputs: [], scales: new Scales(), acquire: 0, start: undefined, scale: undefined,
        data: { count: 0, inputs: 0, volts: new Float32Array(0), lines: 0, states: new Uint16Array(0) },
        volts: new Float32Array(1 << 14), states: new Uint16Array(4096),
    };
    return piece => {
        const before = parsing;
        parsing = p;
        try { p.link.receiver.write(new DataView(piece.buffer, piece.byteOffset, piece.byteLength), 0, piece.byteLength); }
        finally { parsing = before; }
    };
};
