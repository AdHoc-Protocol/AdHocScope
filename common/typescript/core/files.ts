// The data file of every instrument ( connection DataFile of common/protocol/AdHocScope.cs ): packs one after another,
// Signature first, then Passport, then settings and data. A file that can not be read is refused with the reason: whose
// it is, which format it has and what opens it - the Signature, which never changes, says so.

import AdHoc from "../protocol/Viewer/lib/AdHoc";
import DataFile from "../protocol/Viewer/gen/DataFile/Connection";
import DataFile_Actor0 from "../protocol/Viewer/gen/DataFile/Actor0";
import Viewer from "../protocol/Viewer/gen/Viewer";

/** What follows the Passport, in the order of the file. `first` - the place in the stream. */
export type Item =
    | { health: Viewer.Health } | { horizontal: Viewer.Horizontal } | { channel: Viewer.Channel }
    | { trigger: Viewer.Trigger } | { generator: Viewer.Generator } | { logic: Viewer.LogicSetup } | { meter: Viewer.Meter }
    | { capture: Viewer.Capture } | { streamStart: Viewer.StreamStart }
    | { stream: Viewer.StreamData; first: number } | { lines: Viewer.LinesData; first: number } | { lost: Viewer.Lost; first: number }
    | { measurements: Viewer.Measurements } | { reading: Viewer.MeterReading } | { counter: Viewer.CounterReading }
    | { log: Viewer.LogPoints } | { time: Viewer.TimeMark } | { note: Viewer.Note };

export interface DataContent { signature: Viewer.Signature; passport: Viewer.Passport; items: Item[] }

/** The file can not be read; `message` tells the user why, `signature` - whose it is when that much could be read. */
export class Refusal extends Error {
    constructor(message: string, readonly signature?: Viewer.Signature) { super(message); }
}

/** A connection with nothing on the other side: packs are pulled from it, or pushed into it. */
function offline(): DataFile {
    const link = new DataFile();
    link.External({
        isOpen: true, transmitTimeout: 0, receiveTimeout: 0, WakeTransmit(): void { },
        abort(): void { throw new Error("not packs"); },
    } as unknown as AdHoc.Connection.External);
    return link;
}

// ------------------------------------------------------------------------------------------------ writing

/** The bytes of a data file. The Signature gets MAGIC and FORMAT here: the caller gives names only. */
export function writeFile(content: DataContent): Uint8Array<ArrayBuffer> {
    const link = offline(), parts: Uint8Array[] = [];
    let chunk = new Uint8Array(1 << 16), at = 0;
    const view = () => new DataView(chunk.buffer);
    const put = (queued: boolean) => {
        if (!queued) throw new Error("The pack can not be written");
        for (;;) {
            if (chunk.length - at < 256) { parts.push(chunk.subarray(0, at)); chunk = new Uint8Array(chunk.length); at = 0; }
            const n = link.transmitter.read(view(), at, chunk.length - at) as number;
            if (n <= 0) return;
            at += n;
        }
    };
    const api = DataFile_Actor0.Start;
    content.signature.magic = Viewer.MAGIC;
    content.signature.format = Viewer.FORMAT;
    put(api.send_Signature(content.signature, link));
    put(api.send_Passport(content.passport, link));
    for (const i of content.items)
        put("capture" in i ? api.send_Capture(i.capture, link)
            : "stream" in i ? api.send_StreamData(i.stream, i.first, link)
            : "lines" in i ? api.send_LinesData(i.lines, i.first, link)
            : "lost" in i ? api.send_Lost(i.lost, i.first, link)
            : "streamStart" in i ? api.send_StreamStart(i.streamStart, link)
            : "health" in i ? api.send_Health(i.health, link)
            : "horizontal" in i ? api.send_Horizontal(i.horizontal, link)
            : "channel" in i ? api.send_Channel(i.channel, link)
            : "trigger" in i ? api.send_Trigger(i.trigger, link)
            : "generator" in i ? api.send_Generator(i.generator, link)
            : "logic" in i ? api.send_LogicSetup(i.logic, link)
            : "meter" in i ? api.send_Meter(i.meter, link)
            : "measurements" in i ? api.send_Measurements(i.measurements, link)
            : "reading" in i ? api.send_MeterReading(i.reading, link)
            : "counter" in i ? api.send_CounterReading(i.counter, link)
            : "log" in i ? api.send_LogPoints(i.log, link)
            : "time" in i ? api.send_TimeMark(i.time, link)
            : api.send_Note(i.note, link));
    const all = new Uint8Array(parts.reduce((n, p) => n + p.length, at));
    let done = 0;
    for (const p of parts) { all.set(p, done); done += p.length; }
    all.set(chunk.subarray(0, at), done);
    return all;
}

// ------------------------------------------------------------------------------------------------ reading

interface Reading { signature?: Viewer.Signature; passport?: Viewer.Passport; items: Item[] }

let reading: Reading | undefined;
let listening = false;

function listen(): void {
    if (listening) return;
    listening = true;
    const on = DataFile_Actor0.Start.OnReceived;
    /** Whatever comes before the Signature, or after one of another format, ends the reading. */
    const take = (item: Item) => {
        if (!reading) return;
        if (!reading.signature) throw new Error("no signature");
        reading.items.push(item);
    };
    on.Signature.handlers.subscribe((p: Viewer.Signature) => {
        if (!reading) return;
        if (reading.signature || p.magic !== Viewer.MAGIC) throw new Error("not a signature");
        reading.signature = p;
        if (p.format !== Viewer.FORMAT) throw new Error("another format");
    });
    on.Passport.handlers.subscribe((p: Viewer.Passport) => {
        if (!reading) return;
        if (!reading.signature || reading.passport) throw new Error("no place for a passport");
        reading.passport = p;
    });
    on.Health.handlers.subscribe((health: Viewer.Health) => take({ health }));
    on.Horizontal.handlers.subscribe((horizontal: Viewer.Horizontal) => take({ horizontal }));
    on.Channel.handlers.subscribe((channel: Viewer.Channel) => take({ channel }));
    on.Trigger.handlers.subscribe((trigger: Viewer.Trigger) => take({ trigger }));
    on.Generator.handlers.subscribe((generator: Viewer.Generator) => take({ generator }));
    on.LogicSetup.handlers.subscribe((logic: Viewer.LogicSetup) => take({ logic }));
    on.Meter.handlers.subscribe((meter: Viewer.Meter) => take({ meter }));
    on.Capture.handlers.subscribe((capture: Viewer.Capture) => take({ capture }));
    on.StreamStart.handlers.subscribe((streamStart: Viewer.StreamStart) => take({ streamStart }));
    on.StreamData.handlers.subscribe((stream: Viewer.StreamData, at: { first: number }) => take({ stream, first: at.first }));
    on.LinesData.handlers.subscribe((lines: Viewer.LinesData, at: { first: number }) => take({ lines, first: at.first }));
    on.Lost.handlers.subscribe((lost: Viewer.Lost, at: { first: number }) => take({ lost, first: at.first }));
    on.Measurements.handlers.subscribe((measurements: Viewer.Measurements) => take({ measurements }));
    on.MeterReading.handlers.subscribe((r: Viewer.MeterReading) => take({ reading: r }));
    on.CounterReading.handlers.subscribe((counter: Viewer.CounterReading) => take({ counter }));
    on.LogPoints.handlers.subscribe((log: Viewer.LogPoints) => take({ log }));
    on.TimeMark.handlers.subscribe((time: Viewer.TimeMark) => take({ time }));
    on.Note.handlers.subscribe((note: Viewer.Note) => take({ note }));
}

const UNKNOWN =
    "This is not a data file of AdHocScope: such a file begins with the name of the instrument that wrote it and of the " +
    "viewer made for it, and these bytes do not. A .adh file saved before the common format opens in the viewer of its " +
    "own instrument.";

function refusal(seen: Reading): Refusal {
    const s = seen.signature;
    if (!s) return new Refusal(UNKNOWN);
    const whose = `This file was written by ${s.instrument || "an instrument that did not name itself"}` +
        (s.firmware ? ` ( firmware ${s.firmware} )` : "");
    const viewer = s.viewer ? ` Its viewer: ${s.viewer}.` : "";
    if (s.format > Viewer.FORMAT)
        return new Refusal(`${whose} in the data format ${s.format}. This viewer reads the format ${Viewer.FORMAT}: the ` +
            `file is newer than the viewer. Open it with a newer viewer.${viewer}`, s);
    if (s.format < Viewer.FORMAT)
        return new Refusal(`${whose} in the data format ${s.format}. This viewer reads the format ${Viewer.FORMAT}: the ` +
            `file is of an older one. Open it with a viewer of the format ${s.format}.${viewer}`, s);
    return new Refusal(`${whose}, and it is damaged or cut off: the data after the name can not be read.${viewer}`, s);
}

/** What a data file holds; throws a Refusal when it can not be read. */
export function readFile(bytes: Uint8Array): DataContent {
    listen();
    const seen: Reading = { items: [] };
    reading = seen;
    try {
        const link = offline();
        link.receiver.write(new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength), 0, bytes.byteLength);
        link.receiver.close();
    } catch { throw refusal(seen); } // whatever the receiver threw on them: the bytes are not such a file
    finally { reading = undefined; }
    const { signature, passport, items } = seen;
    if (!signature || !passport) throw refusal(seen);
    return { signature, passport, items };
}

// ------------------------------------------------------------------------------------------------ the numbers

/** The number `i` of a block as its bytes hold it. */
function raw(format: Viewer.SampleFormat, bytes: Uint8Array, i: number): number {
    switch (format) {
        case Viewer.SampleFormat.U8: return bytes[i];
        case Viewer.SampleFormat.S8: return bytes[i] << 24 >> 24;
        case Viewer.SampleFormat.U16: return bytes[2 * i] | bytes[2 * i + 1] << 8;
        case Viewer.SampleFormat.S16: return (bytes[2 * i] | bytes[2 * i + 1] << 8) << 16 >> 16;
        case Viewer.SampleFormat.U32: return (bytes[4 * i] | bytes[4 * i + 1] << 8 | bytes[4 * i + 2] << 16 | bytes[4 * i + 3] << 24) >>> 0;
        default: { // U12
            const at = (i >> 1) * 3;
            return i & 1 ? bytes[at + 1] >> 4 | bytes[at + 2] << 4 : bytes[at] | (bytes[at + 1] & 15) << 8;
        }
    }
}

const BITS = { [Viewer.SampleFormat.U8]: 8, [Viewer.SampleFormat.S8]: 8, [Viewer.SampleFormat.U16]: 16,
    [Viewer.SampleFormat.S16]: 16, [Viewer.SampleFormat.U32]: 32, [Viewer.SampleFormat.U12]: 12 };

/** The samples of one slot of a block: seconds from the trigger, and volts ( codes when not calibrated ). */
export function samplesOf(block: Viewer.Block, slot: number): { seconds: Float64Array; values: Float32Array; volts: boolean } {
    const slots = block.slots ?? [], s = slots[slot], codes = block.codes;
    const bytes = codes ? codes.array().subarray(0, codes.size) : new Uint8Array(0);
    const groups = s && block.tick_hz ? Math.floor(Math.floor(bytes.length * 8 / BITS[block.format]) / slots.length) : 0;
    const seconds = new Float64Array(groups), values = new Float32Array(groups);
    const volts = !!s?.nv_per_code, sixteenths = block.sixteenths;
    for (let g = 0; g < groups; g++) {
        const i = g * slots.length + slot;
        let code = raw(block.format, bytes, i) / (block.divisor || 1);
        if (sixteenths && i < sixteenths.size) code += block.sixteenthsˑ(i) / 16;
        seconds[g] = (Number(block.start) + g * block.period + s.delay) / block.tick_hz;
        values[g] = volts ? (code - s.zero_q8 / 256) * s.nv_per_code / 1e9 * s.probe_tenths / 10 : code;
    }
    return { seconds, values, volts };
}
