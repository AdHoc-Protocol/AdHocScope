// Data files: the one format every instrument of AdHocScope saves in ( connection DataFile of
// common/protocol/AdHocScope.cs, common/typescript/core/files.ts ) - Signature, Passport, then settings and data. Here
// the screen's captures, a part of the sample stream or the table of the long recorder become its packs, and back:
// what is read is volts at the input, whatever instrument wrote it ( packs.ts ). A long file is looked through by the
// program behind the gateway ( common/tool/RecordIndex.cs, core/compute.ts ).

import Viewer from "../../common/typescript/protocol/Viewer/gen/Viewer";
import { readFile as readData, writeFile, Refusal, type DataContent, type Item } from "../../common/typescript/core/files.ts";
import { packLines } from "./capture.ts";
import { bitsOf } from "./panel.ts";
import { FileStream, StreamPiece, LinesPiece, frameOfCapture, groupsOf, type Channels } from "./packs.ts";
import type { Frame, Piece, Profile, Settings, Stream } from "./device.ts";

export { Refusal };

const VIEWER = "AdHocScope, https://adhoc-protocol.github.io/AdHocScope";
const NOTHING = "The file holds no capture, stream or record";
const MAX_LOG_POINTS = 1 << 22; // a file that claims more is not one of ours

/** Whose data this is: the instrument of the screen and what it told of itself. */
export interface About { profile: Profile; serial?: string; firmware?: string }

/** What a recording of the stream view keeps: each scale, then its pieces and holes. */
export type Saved =
    | { start: Viewer.StreamStart }
    | { first: number; codes?: Uint8Array; logic?: Uint16Array }
    | { first: number; lost: number };

/** One step of a part of the sample stream, as it is read: the scale from here on, a piece, or `lost` instants. */
export type StreamPart = { stream: Stream } | { first: number; piece: Piece } | { first: number; lost: number };
/** The table of the long recorder: for every interval the lowest, the mean and the highest voltage, NaN - nothing seen.
    `input` - the analog input it is of. */
export interface LogData { startMs: number; intervalS: number; min: ArrayLike<number>; avg: ArrayLike<number>; max: ArrayLike<number>; input?: number }
export interface Recording {
    signature: Viewer.Signature;
    frames: Frame[]; stream: StreamPart[];
    log: LogData | undefined;
    /** By input: the factor of the probe it was taken with; absent: the file says nothing of it. */
    probe: (number | undefined)[];
}

// ------------------------------------------------------------------------------------------------ writing

/** The analog inputs of an instrument, in the order of the channels of its passport. */
export const channelsOf = (profile: Profile): number[] => bitsOf(profile.available);
export const channelOf = (profile: Profile, input: number): number => Math.max(0, channelsOf(profile).indexOf(input));

function signature(about: About): Viewer.Signature {
    const s = new Viewer.Signature();
    s.instrument = about.profile.instrument.INSTRUMENT;
    s.viewer = VIEWER;
    s.firmware = about.firmware;
    return s;
}

const COUPLING: Record<string, Viewer.Coupling> = { DC: Viewer.Coupling.DC, AC: Viewer.Coupling.AC, GND: Viewer.Coupling.GND };
const MODE: Record<string, Viewer.TriggerMode> = { Auto: Viewer.TriggerMode.Auto, Normal: Viewer.TriggerMode.Normal, Single: Viewer.TriggerMode.Single, Free: Viewer.TriggerMode.Free };
const SLOPE: Record<string, Viewer.Slope> = { Rising: Viewer.Slope.Rising, Falling: Viewer.Slope.Falling, Either: Viewer.Slope.Either };
const KIND: Record<string, Viewer.TriggerType> = {
    Edge: Viewer.TriggerType.Edge, PulseWidth: Viewer.TriggerType.PulseLonger, Width: Viewer.TriggerType.PulseLonger, NthEdge: Viewer.TriggerType.NthEdge,
    Timeout: Viewer.TriggerType.Timeout, Dropout: Viewer.TriggerType.Timeout, Runt: Viewer.TriggerType.Runt, Transition: Viewer.TriggerType.Transition, Video: Viewer.TriggerType.Video,
};
const SHAPE: Record<string, Viewer.Waveform> = {
    Sine: Viewer.Waveform.Sine, Square: Viewer.Waveform.Square, Triangle: Viewer.Waveform.Triangle, Sawtooth: Viewer.Waveform.Sawtooth,
    DC: Viewer.Waveform.DC, Pulse: Viewer.Waveform.Pulse, HalfSine: Viewer.Waveform.HalfSine, PositiveSine: Viewer.Waveform.PositiveSine,
    FullWaveSine: Viewer.Waveform.FullWaveSine, ExpRise: Viewer.Waveform.ExpRise, ExpFall: Viewer.Waveform.ExpFall, Custom: Viewer.Waveform.Custom, Noise: Viewer.Waveform.Noise,
};
const known = <T>(names: readonly string[], table: Record<string, T>): T[] => names.flatMap(n => n in table ? [table[n]] : []);

/** What the instrument can, as the common format says it: a viewer builds its controls from it. */
function passport(about: About): Viewer.Passport {
    const profile = about.profile, p = new Viewer.Passport();
    p.serial = about.serial;
    p.features = ((profile.instrument.MAX_STREAM_HZ ? Viewer.Features.Stream : 0) | (profile.force_trigger ? Viewer.Features.ForceTrigger : 0)
        | (profile.firmware_update ? Viewer.Features.FirmwareUpdate : 0)) as Viewer.Features;
    const inputs = channelsOf(profile);
    const channels = p.channels_new(inputs.length);
    inputs.forEach((input, c) => {
        const spec = new Viewer.ChannelSpec();
        spec.name = profile.channels[input];
        const uv = spec.uv_per_div_new(profile.vdiv_mv.length).array();
        profile.vdiv_mv.forEach((mv, i) => uv[i] = Math.round(mv * 1000));
        spec.probe_tenths_new(profile.probes.length).array().set(profile.probes.map(f => Math.round(f * 10)));
        const couplings = known(profile.couplings, COUPLING), list = spec.couplings_new(couplings.length);
        couplings.forEach((v, i) => list.set1(i, v));
        channels[c] = spec;
    });
    const lines = p.lines_new(profile.lines.length);
    profile.lines.forEach((name, n) => lines[n] = name);
    const times = p.ps_per_div_new(profile.tdiv_ns.length);
    profile.tdiv_ns.forEach((ns, i) => times[i] = Math.round(ns * 1000));
    p.divisions_x = profile.divisions_x;
    p.divisions_y = profile.divisions_y;
    p.record_lengths_new(profile.instrument.RECORD_LENGTHS.length).array().set(profile.instrument.RECORD_LENGTHS);
    p.max_rate_hz = profile.instrument.MAX_RATE_HZ;
    p.max_stream_hz = profile.instrument.MAX_STREAM_HZ;
    const types = known(profile.trigger_types, KIND), typeList = p.trigger_types_new(types.length);
    types.forEach((v, i) => typeList.set1(i, v));
    const modes = known(profile.trigger_modes, MODE), modeList = p.trigger_modes_new(modes.length);
    modes.forEach((v, i) => modeList.set1(i, v));
    const slopes = known(profile.slopes, SLOPE), slopeList = p.slopes_new(slopes.length);
    slopes.forEach((v, i) => slopeList.set1(i, v));
    p.trigger_channels = (1 << inputs.length) - 1;
    p.trigger_lines = (1 << profile.lines.length) - 1;
    const generators = p.generators_new(profile.generators.length);
    profile.generators.forEach((spec, i) => {
        const g = new Viewer.GeneratorSpec();
        g.name = spec.name;
        const shapes = known(spec.waveforms, SHAPE), list = g.waveforms_new(shapes.length);
        shapes.forEach((v, k) => list.set1(k, v));
        g.min_mhz = Math.round(spec.min_hz * 1000);
        g.max_mhz = Math.round(spec.max_hz * 1000);
        if (spec.duty) g.max_duty_permille = 1000;
        if (spec.min_vpp < spec.max_vpp) g.max_amplitude_mv = Math.round(spec.max_vpp * 1000);
        if (spec.offset) g.max_offset_mv = Math.round(spec.max_vpp * 1000);
        if (spec.table) g.table_points = spec.table;
        generators[i] = g;
    });
    return p;
}

/** How the panel stood, as the settings packs of the common format say it. */
function settingsOf(profile: Profile, s: Settings, f: Frame): Item[] {
    const inputs = bitsOf(f.inputs), per = f.peak ? 2 : 1;
    const instants = inputs.length ? f.volts[inputs[0]]!.length / per : f.logic?.length ?? 0;
    const horizontal = new Viewer.Horizontal();
    horizontal.time_div = s.timeDiv;
    horizontal.acquire = profile.acquires[s.acquire] === "Average" ? Viewer.Acquire.Average : profile.acquires[s.acquire] === "Peak" ? Viewer.Acquire.Peak : Viewer.Acquire.Sample;
    horizontal.record_length = instants;
    horizontal.trigger_permille = Math.min(1000, Math.max(0, Math.round(1000 * f.triggerIndex / per / Math.max(1, instants))));
    const items: Item[] = [{ horizontal }];
    const set = Viewer.Channel.set;
    for (const input of inputs) {
        const c = s.channel[input];
        if (!c) continue;
        let v = set.channel(Viewer.Channel.EMPTY_PACK, channelOf(profile, input));
        v = set.on(v, true);
        v = set.range_index(v, c.voltsDiv);
        v = set.probe(v, c.probe);
        v = set.coupling(v, COUPLING[profile.couplings[c.coupling]] ?? Viewer.Coupling.DC);
        v = set.smoothing(v, c.smoothing);
        items.push({ channel: v });
    }
    const trigger = new Viewer.Trigger();
    trigger.mode = MODE[profile.trigger_modes[s.triggerMode]] ?? Viewer.TriggerMode.Auto;
    trigger.kind = KIND[profile.trigger_types[s.triggerType]] ?? Viewer.TriggerType.Edge;
    trigger.slope = SLOPE[profile.slopes[s.edge]] ?? Viewer.Slope.Rising;
    trigger.source = s.digital ? 128 + s.logicBit : channelOf(profile, s.source);
    if (!s.digital && f.step[s.source]) trigger.level_q8 = Math.round(s.level / f.step[s.source] * 256); // codes from 0 V
    items.push({ trigger });
    return items;
}

const probeOf = (s: Settings | undefined, profile: Profile) => (input: number) => profile.probes[s?.channel[input]?.probe ?? 0] ?? 1;

/** Captures, the latest settings of the panel with them. */
export function writeFrames(frames: readonly Frame[], about: About, settings?: Settings, whole = false): Uint8Array<ArrayBuffer> {
    const items: Item[] = settings && frames.length ? settingsOf(about.profile, settings, frames[0]) : [];
    const probe = probeOf(settings, about.profile);
    // `whole`: a record too long for one capture goes as all the captures it takes, else as the one around its trigger
    for (const f of frames) for (const capture of whole && f.captures ? f.captures(probe) : [f.capture(probe)]) items.push({ capture });
    return writeFile({ signature: signature(about), passport: passport(about), items });
}

/** A part of the sample stream. */
export function writeStream(stream: readonly Saved[], about: About): Uint8Array<ArrayBuffer> {
    const items: Item[] = [];
    let start: Viewer.StreamStart | undefined;
    for (const part of stream)
        if ("start" in part) {
            start = part.start;
            items.push({ streamStart: start });
        } else if ("lost" in part) items.push({ lost: part.lost as Viewer.Lost, first: part.first });
        else {
        if (part.logic && start?.lines && start.width) {
            // at the width the start names: a piece carries none of its own
            const step = Math.floor(Viewer.MAX_STREAM_BYTES * 8 / start.width), pins = bitsOf(start.lines);
            for (let at = 0; at < part.logic.length; at += step) {
                const some = part.logic.subarray(at, at + step), size = Math.ceil(some.length * start.width / 8);
                const pack = new Viewer.LinesData();
                packLines(some, pins, start.width, pack.bits_new(size).array());
                items.push({ lines: pack, first: part.first + at });
            }
        }
        if (part.codes && start?.slots?.length) {
            const per = start.slots.length * (start.format === Viewer.SampleFormat.U8 ? 1 : 2);
            const step = Math.floor(Viewer.MAX_STREAM_BYTES / per) * per;
            for (let at = 0; at < part.codes.length; at += step) {
                const some = part.codes.subarray(at, at + step), pack = new Viewer.StreamData();
                pack.codes_new(some.length).array().set(some);
                items.push({ stream: pack, first: part.first + at / per });
            }
        }
        }
    return writeFile({ signature: signature(about), passport: passport(about), items });
}

export function writeLog(log: LogData, about: About): Uint8Array<ArrayBuffer> {
    const items: Item[] = [], chunk = Viewer.MAX_POINTS;
    for (let first = 0; first === 0 || first < log.avg.length; first += chunk) {
        const n = Math.max(0, Math.min(chunk, log.avg.length - first)), pack = new Viewer.LogPoints();
        pack.channel = channelOf(about.profile, log.input ?? channelsOf(about.profile)[0]);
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
    return writeFile({ signature: signature(about), passport: passport(about), items });
}

// ------------------------------------------------------------------------------------------------ reading

/** The input of the screen each channel of a Passport is, -1: none of this instrument's. */
const inputsOf = (profile: Profile, p: Viewer.Passport): number[] => (p.channels ?? []).map(c => {
    const input = profile.channels.indexOf(c?.name ?? "");
    return c?.name && input >= 0 && profile.available >>> input & 1 ? input : -1;
});

function channels(inputs: readonly number[], probe: (number | undefined)[], refuse: () => never): Channels {
    return (channel, probe_tenths) => {
        const input = inputs[channel] ?? -1;
        if (input < 0) refuse();
        probe[input] = probe_tenths / 10;
        return input;
    };
}

/** Whether `next` goes on where `last` ends: a record too long for one capture, the same record and channels, every
    channel from the very next sample. */
function continues(last: Viewer.Capture, next: Viewer.Capture): boolean {
    if (last.record !== next.record || last.triggered !== next.triggered || last.lines || next.lines) return false;
    const ends = new Map<number, Viewer.Block>(), seen = new Set<number>();
    for (const b of last.blocks ?? []) if (b.slots?.length) ends.set(b.slots[0].channel, b);
    for (const b of next.blocks ?? []) {
        if (!b.slots?.length || seen.has(b.slots[0].channel)) continue;
        seen.add(b.slots[0].channel);
        const end = ends.get(b.slots[0].channel);
        if (!end || end.tick_hz !== b.tick_hz || end.period !== b.period || end.format !== b.format || end.slots!.length !== b.slots.length
            || Number(end.start) + end.period * groupsOf(end) !== Number(b.start)) return false;
    }
    return seen.size > 0 && seen.size === ends.size;
}

/** The frame of captures that continue one another; it is written to a file again as they came. */
function frameOfPieces(pieces: Viewer.Capture[], seat: Channels, acquire: number): Frame {
    if (pieces.length === 1) return frameOfCapture(pieces[0], seat, acquire);
    const whole = new Viewer.Capture(), blocks = pieces.flatMap(c => c.blocks ?? []);
    whole.record = pieces[0].record;
    whole.triggered = pieces[0].triggered;
    const list = whole.blocks_new(blocks.length);
    blocks.forEach((b, i) => list[i] = b);
    const frame = frameOfCapture(whole, seat, acquire);
    // where one capture is wanted: the one the trigger is in
    const around = pieces.find(c => c.blocks?.some(b => Number(b.start) + b.period * groupsOf(b) > 0)) ?? pieces[pieces.length - 1];
    frame.capture = () => around;
    frame.captures = () => pieces;
    return frame;
}

/** What a data file holds, for the instrument of `profile`; throws a Refusal, or an Error that says why, when it can not
    be shown here. */
export function readFile(bytes: Uint8Array, profile: Profile): Recording {
    const content: DataContent = readData(bytes), { signature, passport, items } = content;
    const inputs = inputsOf(profile, passport);
    const refuse = (): never => {
        throw new Refusal(`This file was written by ${signature.instrument || "another instrument"}: its inputs are not those of this instrument.` +
            (signature.viewer ? ` Its viewer: ${signature.viewer}.` : ""), signature);
    };
    const result: Recording = { signature, frames: [], stream: [], log: undefined, probe: new Array(profile.channels.length).fill(undefined) };
    const seat = channels(inputs, result.probe, refuse);
    let stream: FileStream | undefined, acquire = 0;
    const log: { min: number[]; avg: number[]; max: number[] } = { min: [], avg: [], max: [] };
    let pieces: Viewer.Capture[] = [];
    const taken = () => {
        if (pieces.length) result.frames.push(frameOfPieces(pieces, seat, acquire));
        pieces = [];
    };
    for (const item of items)
        if ("capture" in item) {
            if (pieces.length && !continues(pieces[pieces.length - 1], item.capture)) taken();
            pieces.push(item.capture);
        } else if ("horizontal" in item) {
            taken(); // the captures before it were taken as it was then
            acquire = item.horizontal.acquire === Viewer.Acquire.Average ? 1 : 0;
        } else if ("streamStart" in item) {
            stream = new FileStream(item.streamStart, seat);
            result.stream.push({ stream });
        } else if ("stream" in item) { if (stream?.inputs.length) result.stream.push({ first: item.first, piece: new StreamPiece(stream, item.stream) }); }
        else if ("lines" in item) { if (stream) result.stream.push({ first: item.first, piece: new LinesPiece(stream, item.lines) }); }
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
    taken();
    if (!result.frames.length && !result.stream.length && !result.log) throw new Error(NOTHING);
    return result;
}
