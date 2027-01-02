// FNIRSI 1013D ( connection FNIRSI1013DLink ): the instrument sends the readings of its two ADC cores untouched, the
// scale of them in every Frame; here they become volts at the input. A stream goes the same way, word by word.

import Viewer from "../../../common/typescript/protocol/Viewer/gen/Viewer";
import Link from "../../../common/typescript/protocol/Viewer/gen/FNIRSI1013DLink/Connection";
import Actor0 from "../../../common/typescript/protocol/Viewer/gen/FNIRSI1013DLink/Actor0";
import Uint8List from "../../../common/typescript/protocol/Viewer/lib/collections/Uint8List";
import AdHoc from "../../../common/typescript/protocol/Viewer/lib/AdHoc";
import { bytesSrc, crc32, FileIn, LinkDevice } from "../link.ts";
import { lines as packedLines, slot } from "../capture.ts";
import { profileOf } from "../profile.ts";
import {
    COLUMNS, UNITS_PER_DIV, type Device, type Driver, type Frame, type GeneratorState, type InstrumentFile, type Piece,
    type Profile, type Service, type Setting, type Settings, type Told, type Stream,
    type Segment, type Sequences, type SequenceWant,
} from "../device.ts";
import { channelTo, Follow, overlaid, takenTo, timeTo, triggerTo } from "../follow.ts";

import FN = Viewer.FNIRSI1013D_;

const C = Viewer.Viewer_.Instruments.FNIRSI1013D;
/** The constants as plain lists: a value is looked up in them. */
const RANGES: readonly number[] = C.UV_PER_DIV, TIMES: readonly number[] = C.PS_PER_DIV;

// ------------------------------------------------------------------------------------------------ the scales

/** The clock of the sampling: intervals and frequencies are counted in its periods. */
const CLOCK = 200_000_000;
/** The first time bases of the instrument are rolls, a stream here. */
const ROLLS = 11;
const CODES_PER_DIV = 25, MAX_OFFSET = 200, FLAT = 10, HYSTERESIS = 2;
const FREQUENCY_MHZ = [24, 25_000_000_000] as const, OUTPUT_V = 3.3;
/** Bytes a second the line carries without gaps, and the stream rates of the panel. */
const LINE_BYTES = 500_000;
const STREAM_RATES = [500, 1000, 2000, 5000, 10000, 20000, 50000, 100000, 200000, 250000, 500000];
/** Bytes of a sample by Layout: Raw8, Wide16, Peak, Sum16, Sum32. */
const WIDTH = [1, 2, 2, 2, 4];
/** The units of a corrected code of a stream of Raw8: the two cores become one. */
const DIVISOR = 128;
/** A record of the trigger, samples: the shortest and the longest, and the longest with a filter. */
const MIN_SAMPLES = 80, MAX_SAMPLES = 16382, MAX_FILTERED = 8190;
/** The memory of segments, words, and a segment of it: 2^slot words. A record takes a word for two samples, for one
    with a filter, and two words more. */
const SEGMENT_WORDS = 8192, MIN_SLOT = 5, MAX_SLOT = 12;
/** Samples x positions of an average, without and with a filter; captures summed at most without one. */
const AVERAGE_SAMPLES = 4000, AVERAGE_FILTERED = 2000, PLAIN_RECORDS = 257;
/** A wait for the trigger, ms: the user ends it with Stop. */
const TRIGGER_WAIT = 3_600_000;
/** The trigger types that count: samples of the trigger stream, or edges. */
const EDGE = FN.TriggerType.Edge, PULSE = FN.TriggerType.PulseWidth, NTH = FN.TriggerType.NthEdge, TIMEOUT = FN.TriggerType.Timeout;
const EXT = FN.TriggerSource.EXT;
const MOST_SAMPLES = 0xFF_FFFF, MOST_EDGES = 65535;
/** What a counting trigger type starts with, where the instrument has no count for it yet. */
const START_TIME_NS = 2000, START_EDGES = 2;

/** What a filter of the instrument is as an acquisition of the panel: it has several kinds of average. */
const acquireOf = (filter: FN.Filter) => filter === FN.Filter.Off ? "Sample" : filter === FN.Filter.Peak ? "Peak" : "Average";

const clamp = (v: number, lo: number, hi: number) => v < lo ? lo : v > hi ? hi : v;
const voltsPerCode = (s: FN.Scaling) => s.uv_per_code_q8 / 256e6;

// ------------------------------------------------------------------------------------------------ the packs received

/** A list filled by the receiver, reused: `size` items with no fill pass. */
class Reused extends Uint8List.RW {
    resize(size: number): this { this.ensureCapacity(size); this._size = size; return this; }
}
class RxFrame extends FN.Frame {
    private readonly a = new Reused(-16384);
    private readonly b = new Reused(-16384);
    override ch1_new(size: number): Uint8List.RW { return this.ch1 = this.a.resize(size); }
    override ch2_new(size: number): Uint8List.RW { return this.ch2 = this.b.resize(size); }
    /** The receiver leaves what the sender left out: emptied for the next one. */
    empty(): void { this.capture = this.scaling1 = this.scaling2 = this.level1 = this.level2 = this.ch1 = this.ch2 = undefined; }
}
class RxData extends FN.StreamData {
    private readonly list = new Reused(-32768);
    override data_new(size: number): Uint8List.RW { return this.data = this.list.resize(size); }
}
const rxFrames = new WeakMap<object, RxFrame>(), rxData = new WeakMap<object, RxData>();
Viewer._Allocator.DEFAULT.new_FNIRSI1013D_Frame = source => {
    let p = rxFrames.get(source);
    if (!p) rxFrames.set(source, p = new RxFrame());
    return p;
};
Viewer._Allocator.DEFAULT.new_FNIRSI1013D_StreamData = source => {
    let p = rxData.get(source);
    if (!p) rxData.set(source, p = new RxData());
    return p;
};

/** The replies that carry their bytes as a file. */
class RxFile extends FN.FileData {
    readonly body = new FileIn();
    protected override _data_() { return this.body; }
}
class RxScreen extends FN.Screen {
    readonly body = new FileIn();
    protected override _pixels_() { return this.body; }
}
class RxReport extends FN.Report {
    readonly body = new FileIn();
    protected override _text_() { return this.body; }
}
Viewer._Allocator.DEFAULT.new_FNIRSI1013D_FileData = () => new RxFile();
Viewer._Allocator.DEFAULT.new_FNIRSI1013D_Screen = () => new RxScreen();
Viewer._Allocator.DEFAULT.new_FNIRSI1013D_Report = () => new RxReport();

// ------------------------------------------------------------------------------------------------ the firmware

/** A firmware on its way to the instrument. */
class Image extends Viewer.FNIRSI1013D_.UpdateFirmware {
    constructor(private readonly source: AdHoc.BytesSrc) { super(); }
    protected override image_() { return this.source; }
    protected override _image_hasValue() { return true; }
}

/** Whether the instrument would write an image to its card: the eGON header its boot ROM wants, whole sectors, the
    checksum of the header. */
function bootImage(image: Uint8Array): boolean {
    if (image.length < 1024 || image.length > FN.MAX_FIRMWARE_BYTES || image.length & 511) return false;
    for (let i = 0; i < 8; i++) if (image[4 + i] !== "eGON.BT0".charCodeAt(i)) return false;
    const words = new DataView(image.buffer, image.byteOffset, image.length);
    let sum = 0; // of the words, with a constant in the place of the sum itself
    for (let i = 0; i < image.length; i += 4) sum = sum + (i === 12 ? 0x5F0A6C39 : words.getUint32(i, true)) >>> 0;
    return sum === words.getUint32(12, true);
}

// ------------------------------------------------------------------------------------------------ a capture

/** The readings of a channel as they came, and what turns them into volts. */
interface Raw { bytes: Uint8Array; scale: FN.Scaling }

class Record1013 implements Frame {
    rate_hz = 0; triggerIndex = 0; triggered = false; peak = false; inputs = 0; lines = 0; boxcar = 1;
    readonly volts: (Float32Array | undefined)[] = [undefined, undefined];
    readonly step = [0, 0];
    readonly low = [0, 0];
    readonly high = [0, 0];
    logic?: Uint16Array;
    readonly raw: (Raw | undefined)[] = [undefined, undefined];
    sequence = 0;
    layout = FN.Layout.Raw8;
    records = 1;
    interval = 1;
    pretrigger = 0;

    capture(probe: (input: number) => number): Viewer.Capture {
        const capture = new Viewer.Capture(), iv = this.interval, start = -this.pretrigger * iv;
        const layout = this.layout, peak = layout === FN.Layout.Peak;
        capture.record = this.sequence >>> 0;
        capture.triggered = this.triggered;
        const blocks: Viewer.Block[] = [];
        for (let c = 0; c < 2; c++) {
            const raw = this.raw[c];
            if (!raw || !(this.inputs >>> c & 1)) continue;
            const s = raw.scale, block = new Viewer.Block(), tenths = Math.round(probe(c) * 10);
            // the instrument sends its readings raw: an inverted input is turned over here, codes and zero alike, so that
            // a recording holds what the screen shows. `top` is the largest code of one reading
            const invert = s.invert, top = layout === FN.Layout.Wide16 || layout === FN.Layout.Sum32 ? 65535 : 255;
            block.tick_hz = CLOCK;
            block.period = 2 * iv; // a group holds a sample of each core
            block.start = start;
            block.format = layout === FN.Layout.Raw8 || peak ? Viewer.SampleFormat.U8
                : layout === FN.Layout.Sum32 ? Viewer.SampleFormat.U32 : Viewer.SampleFormat.U16;
            block.divisor = layout === FN.Layout.Sum16 || layout === FN.Layout.Sum32 ? this.records || 1 : 1;
            const u = voltsPerCode(s), slots = block.slots_new(peak ? 4 : 2);
            for (let core = 0; core < 2; core++) {
                const adc = core ? s.odd : s.even, g = adc.gain / 16777216;
                const reads0 = (s.zero_q8 / 256 - adc.offset / 65536) / g; // the code that is 0 V
                const nv = g * u * 1e9, zero = (invert ? top - reads0 : reads0) * 256, delay = core * iv;
                if (!peak) slots[core] = slot(c, Viewer.SlotKind.Value, nv, zero, tenths, delay);
                else {
                    slots[2 * core] = slot(c, Viewer.SlotKind.Min, nv, zero, tenths, delay);
                    slots[2 * core + 1] = slot(c, Viewer.SlotKind.Max, nv, zero, tenths, delay);
                }
            }
            const from = raw.bytes, codes = block.codes_new(from.length).array();
            if (!peak) codes.set(from);
            else for (let i = 0; i + 1 < from.length; i += 2) { // the two readings of an instant: lowest first
                const a = from[i]!, b = from[i + 1]!;
                codes[i] = a < b ? a : b;
                codes[i + 1] = a < b ? b : a;
            }
            if (invert) turnOver(codes, block.format, top * block.divisor, peak);
            blocks.push(block);
        }
        const into = capture.blocks_new(blocks.length);
        for (let i = 0; i < blocks.length; i++) into[i] = blocks[i]!;
        let logic = this.logic;
        if (logic && this.lines) {
            if (this.peak) {
                const once = new Uint16Array(logic.length >> 1);
                for (let i = 0; i < once.length; i++) once[i] = logic[2 * i]!;
                logic = once;
            }
            capture.lines = packedLines(CLOCK, this.lines, logic, start, iv);
        }
        return capture;
    }
}

/** The codes of a block mirrored within 0 .. `top`; of a peak pair the highest reading becomes the lowest. */
function turnOver(codes: Uint8Array, format: Viewer.SampleFormat, top: number, peak: boolean): void {
    if (peak) {
        for (let i = 0; i + 1 < codes.length; i += 2) {
            const lowest = codes[i]!;
            codes[i] = top - codes[i + 1]!;
            codes[i + 1] = top - lowest;
        }
    } else if (format === Viewer.SampleFormat.U8) {
        for (let i = 0; i < codes.length; i++) codes[i] = top - codes[i]!;
    } else {
        const words = new DataView(codes.buffer, codes.byteOffset, codes.length); // the low byte first
        if (format === Viewer.SampleFormat.U16)
            for (let i = 0; i + 1 < codes.length; i += 2) words.setUint16(i, top - words.getUint16(i, true), true);
        else
            for (let i = 0; i + 3 < codes.length; i += 4) words.setUint32(i, top - words.getUint32(i, true), true);
    }
}

/** A running stream, and the buffers of its pieces. */
interface Running {
    info: FN.StreamInfo;
    /** The number of the first word heard: a stream joined while it runs begins there. */
    origin?: number;
    stream: Stream;
    perWord: number;
    /** Channels in the words, in their order. */
    channels: number[];
    /** The line of a channel is read from its analog values ( mask ). */
    derived: number;
    word: number;                 // the next one
    volts: Float32Array[];
    logic: Uint16Array;
    codes: Uint8Array;
    high: number;                 // the lines as they stand
}

// ------------------------------------------------------------------------------------------------ words

const PROBLEMS = [
    "A value is out of range for this instrument", "The instrument is busy: calibration, saving or USB drive mode",
    "Not now: a capture or a stream runs, or the screen shows another view", "The FPGA bitstream does not match the firmware",
    "The FPGA does not answer", "No card in the instrument", "Card error", "The card is full", "No such file",
    "The firmware image is damaged or not for this instrument", "The file is too large",
    "No instrument at the gateway: only its recordings",
];

/** The instrument has no word of its own for it: it refuses a good date as out of range. */
const NO_CLOCK = "This instrument has no clock module ( DS3231 ): there is no clock to set";

/** By FN.Folder: what the files of a folder of the card are. */
const EXTENSIONS = [".bmp", ".wav"];

// ------------------------------------------------------------------------------------------------ the profile

function profile1013(): Profile {
    const tdiv_ns = C.PS_PER_DIV.slice(ROLLS).map(ps => ps / 1000).sort((a, b) => a - b);
    return profileOf(C, { tdiv_ns });
}

// ------------------------------------------------------------------------------------------------ the device

const devices = new WeakMap<object, F1013d>();

class F1013d extends LinkDevice<Link> implements Device {
    readonly profile = profile1013();
    running: boolean | undefined;
    stream_hz = 0;
    record: { rate_hz: number; length: number } | undefined;

    private settings: Settings | undefined;
    private info_: FN.Info | undefined;
    private health: FN.Health | undefined;
    private readonly channels: (FN.Channel | undefined)[] = [undefined, undefined];
    private horizontal = false;
    private triggerTold: FN.Trigger | undefined;
    private counterSetup: FN.CounterSetup | undefined;
    private told = false;
    private wave: FN.Generator | undefined;
    private actual_mhz = 0;
    private genWish: Partial<GeneratorState> = {};
    private frames = false;
    private reports = false;
    private eight = false;
    private wantHz = 0;
    private asked = "";                  // the stream asked for: format, channels, divider
    private ranBefore = false;
    private live: Running | undefined;
    /** By channel and range: microvolts a code, and the code of 0 V against the nominal. */
    private readonly scales: { u: number; dz: number }[][] = [[], []];
    private readonly middle = [1.65, 1.65];
    private sent = 0;                    // the trigger level as sent last, a code
    /** The instrument triggers on its EXT input: chosen there or by the key of the page. */
    private external = false;
    /** The source of the panel as it was: only another one chosen on the page takes the trigger off EXT. */
    private pageSource = 0;
    /** Invert of each input, as set on the instrument: the samples come raw and are turned over here. */
    private readonly inverted = [false, false];
    /** The filter and the sample divider the instrument runs. */
    private filter: FN.Filter | undefined;
    private divider = 0;
    /** The counts of the counting trigger types, by type, and the side of the pulse width: as told or set. */
    private readonly counts: (number | undefined)[] = [];
    private longer: boolean | undefined;
    private logicViews = new WeakMap<ArrayBufferLike, Uint16Array>();
    /** The screen settings of the instrument, and what of them was changed here and is not sent yet. */
    private panel = FN.Panel.EMPTY_PACK;
    private panelWish = FN.Panel.EMPTY_PACK;
    /** The last job on the card: they go one at a time, a reply does not say which request it answers. */
    private card: Promise<unknown> = Promise.resolve();
    /** Segments and averaging: what Arm takes as told, what is held, what is under way. */
    private sequence: FN.Sequence | undefined;
    private captures: readonly Segment[] = [];
    private taking: { stopped: boolean; armed: boolean } | undefined;
    /** The record length as it was before an acquisition shortened it, and that length on its way back. */
    private shortened: number | undefined;
    private restore: number | undefined;
    private abandoned = false;           // an acquisition given up for RUN: the instrument says Busy of it

    constructor() { super(Link); }

    protected opened(): void {
        devices.set(this.conn!, this);
        this.send("state", conn => Actor0.Start.send_GetState(conn));
        this.subscribe({ settings: true });
    }

    protected override closed(): void {
        this.atKeys.reset();
        this.running = this.record = this.info_ = this.health = this.wave = this.live = this.triggerTold = this.counterSetup = undefined;
        this.channels.fill(undefined);
        this.horizontal = this.told = this.frames = this.reports = false;
        this.stream_hz = this.wantHz = 0;
        this.asked = "";
        this.genWish = {};
        this.panel = this.panelWish = FN.Panel.EMPTY_PACK;
        this.sequence = this.taking = this.shortened = this.restore = undefined;
        this.captures = [];
        this.abandoned = false;
        this.external = false;
        this.pageSource = this.divider = 0;
        this.inverted.fill(false);
        this.filter = this.longer = undefined;
        this.counts.length = 0;
    }

    // -------------------------------------------------------------------------------------------- what else it does

    /** Sends a command that is answered with Done of `action`. */
    private done(action: FN.Done.Action, make: (c: Link) => boolean, ms?: number): Promise<void> {
        return this.ask(`done:${action}`, make, ms);
    }

    private inTurn<T>(job: () => Promise<T>): Promise<T> {
        const result = this.card.then(job);
        this.card = result.catch(() => { });
        return result;
    }

    /** The files of both folders of the card: the pictures, then the waveforms, each the newest first. A folder numbers
        its files itself, and the extension tells one from the other. */
    private async list(): Promise<{ files: InstrumentFile[]; free: number; older: boolean }> {
        const files: InstrumentFile[] = [];
        let free = 0, older = false;
        for (const folder of [FN.Folder.Pictures, FN.Folder.Waveforms]) {
            const told = await this.ask<FN.Files>("files", c => Actor0.Start.send_FNIRSI1013D_ListFiles(folder, c));
            const entries = told.raw_files ?? [];
            for (const entry of entries) {
                const number = FN.FileEntry.get.file(entry);
                files.push({ id: `${folder}:${number}`, name: String(number).padStart(4, "0") + EXTENSIONS[folder], bytes: FN.FileEntry.get.bytes(entry) });
            }
            free = told.free_kb * 1024;
            older ||= entries.length === FN.MAX_FILES;
        }
        return { files, free, older };
    }

    private async read(file: InstrumentFile): Promise<Uint8Array> {
        const [folder, number] = file.id.split(":").map(Number) as [FN.Folder, number];
        const p = FN.ReadFile.New.of(folder, number);
        return (await this.ask<RxFile>("file", c => Actor0.Start.send_FNIRSI1013D_ReadFile(p, c), 60_000)).body.bytes;
    }

    private remove(file: InstrumentFile): Promise<void> {
        const [folder, number] = file.id.split(":").map(Number) as [FN.Folder, number];
        const p = FN.DeleteFile.New.of(folder, number);
        return this.done(FN.Done.Action.DeleteFile, c => Actor0.Start.send_FNIRSI1013D_DeleteFile(p, c));
    }

    private change(wish: (p: FN.Panel) => FN.Panel): void {
        this.panel = wish(this.panel);
        this.panelWish = wish(this.panelWish);
        this.send("panel", c => {
            if (!Actor0.Start.send_FNIRSI1013D_Panel(this.panelWish, c)) return false;
            this.panelWish = FN.Panel.EMPTY_PACK;
            return true;
        });
    }

    private panelSettings(): Setting[] {
        const p = this.panel, has = FN.Panel.hasValue, get = FN.Panel.get, set = FN.Panel.set;
        return [
            { name: "Brightness", min: 0, max: 100, unit: " %", value: has.brightness(p) ? get.brightness(p) : undefined, set: v => this.change(w => set.brightness(w, v)) },
            { name: "Grid brightness", min: 0, max: 100, unit: " %", value: has.grid_brightness(p) ? get.grid_brightness(p) : undefined, set: v => this.change(w => set.grid_brightness(w, v)) },
        ];
    }

    private async screenPicture(): Promise<{ width: number; height: number; rgb565: Uint16Array }> {
        const bytes = (await this.ask<RxScreen>("screen", c => Actor0.Start.send_ReadScreen(c), 30_000)).body.bytes;
        const width = FN.SCREEN_WIDTH, height = FN.SCREEN_HEIGHT;
        if (bytes.length !== width * height * 2) throw new Error("The picture of the screen is not whole");
        return { width, height, rgb565: new Uint16Array(bytes.buffer, 0, width * height) }; // the low byte first
    }

    readonly service: Service = {
        screen: () => this.screenPicture(),
        files: {
            list: () => this.inTurn(() => this.list()),
            read: file => this.inTurn(() => this.read(file)),
            remove: file => this.inTurn(() => this.remove(file)),
            save: [
                { name: "Picture", run: () => this.inTurn(() => this.done(FN.Done.Action.SavePicture, c => Actor0.Start.send_FNIRSI1013D_SavePicture(c), 20_000)) },
                { name: "Capture", run: () => this.inTurn(() => this.done(FN.Done.Action.SaveWaveform, c => Actor0.Start.send_FNIRSI1013D_SaveWaveform(c), 20_000)) },
            ],
        },
        actions: [
            { name: "Save settings", run: () => this.done(FN.Done.Action.SaveSettings, c => Actor0.Start.send_SaveSettings(c)) },
            { name: "Reset settings", hold: true, run: () => this.done(FN.Done.Action.ResetSettings, c => Actor0.Start.send_ResetSettings(c)) },
            // the clock dates the files of the card: that of this computer, in its time zone
            { name: "Set the clock", run: () => {
                const t = new Date(), p = FN.SetClock.New.of(t.getFullYear(), t.getMonth() + 1, t.getDate(), t.getHours(), t.getMinutes());
                return this.done(FN.Done.Action.SetClock, c => Actor0.Start.send_FNIRSI1013D_SetClock(p, c)).catch((e: Error) => {
                    // the date is this computer's, so "out of range" can only mean: no clock module is fitted
                    throw e.message === PROBLEMS[FN.Problem.Code.BadArgument] ? new Error(NO_CLOCK) : e;
                });
            } },
        ],
        settings: () => [...this.panelSettings(), ...this.triggerSettings()],
        report: async () => new TextDecoder().decode((await this.ask<RxReport>("report", c => Actor0.Start.send_FNIRSI1013D_GetReport(c), 30_000)).body.bytes),
        firmware: {
            file: "fnirsi_1013d.bin",
            refuse: image => bootImage(image) ? undefined : "This is not a firmware of this board",
            send: async (image, progress) => {
                const pack = new Image(bytesSrc(image, progress)), crc = crc32(image);
                await this.done(FN.Done.Action.UpdateFirmware, c => Actor0.Start.send_FNIRSI1013D_UpdateFirmware(pack, crc, c), 120_000);
                // the image is on the card; the instrument runs it from its next start
                await this.done(FN.Done.Action.Restart, c => Actor0.Start.send_Restart(c));
            },
        },
    };

    // -------------------------------------------------------------------------------------------- segments and averaging

    readonly sequences: Sequences = (() => {
        const device = this;
        return {
            most: (samples?: number) => device.most(samples),
            get taking() { return !!device.taking; },
            get captures() { return device.captures; },
            acquire: (want: SequenceWant) => device.acquire(want),
            show: (number: number) => device.show(number),
            stop: () => device.halt(),
        };
    })();

    private filtered(): boolean { return !!this.settings && this.filterOf(this.settings) !== FN.Filter.Off; }

    /** The smallest slot that holds a record; above MAX_SLOT: none does. */
    private slotOf(samples: number): number {
        const words = (this.filtered() ? samples : samples + 1 >> 1) + 2;
        let slot = MIN_SLOT;
        while (slot <= MAX_SLOT && 1 << slot < words) slot++;
        return slot;
    }

    private most(samples = this.shortened ?? this.triggerTold?.samples): number | undefined {
        return samples === undefined ? undefined : SEGMENT_WORDS >> Math.min(MAX_SLOT, this.slotOf(samples));
    }

    private pretriggerOf(s: Settings, samples: number): number {
        return clamp(Math.round(s.position / COLUMNS * samples), 0, samples - 2) & ~1;
    }

    /** Sets the record length of the trigger and waits until the instrument tells it. */
    private async setLength(s: Settings, samples: number): Promise<void> {
        if (this.triggerTold?.samples === samples) return;
        await this.ask(`length:${samples}`, conn => {
            const t = new FN.Trigger();
            t.samples = samples;
            t.pretrigger = this.pretriggerOf(s, samples);
            if (!Actor0.Start.send_FNIRSI1013D_Trigger(t, conn)) return false;
            this.atKeys.sent("position", t.pretrigger);
            return true;
        });
    }

    private async acquire(want: SequenceWant): Promise<void> {
        const s = this.settings;
        if (this.taking) throw new Error("The instrument is busy");
        if (!this.connected || !s || this.triggerTold?.samples === undefined) throw new Error("Disconnected");
        const mean = "average" in want, filtered = this.filtered();
        if (mean && this.filterOf(s) === FN.Filter.Peak) throw new Error("A peak record cannot be averaged");
        if (mean && !filtered && want.average > PLAIN_RECORDS) throw new Error("Without a filter at most 257 captures are summed");
        const taking = this.taking = { stopped: false, armed: false };
        this.abandoned = false;
        const restoring = this.restore; // a length on its way back since RUN, not told yet
        this.restore = undefined;
        this.captures = [];
        this.emit("state");
        try {
            // the instrument's own acquisition stands still for it
            await this.done(FN.Done.Action.Stop, c => Actor0.Start.send_Stop(c));
            this.running = false;
            if (taking.stopped) return;

            // one record: as asked or as it is, made short where the memory does not take it
            const own = this.shortened ?? restoring ?? this.triggerTold!.samples!;
            const summed = filtered ? AVERAGE_FILTERED : AVERAGE_SAMPLES;
            const positions = mean ? clamp(Math.round(want.positions), 1, summed / MIN_SAMPLES | 0) : 1;
            const longest = mean ? summed / positions | 0
                : Math.min(filtered ? MAX_FILTERED : MAX_SAMPLES, ((1 << MAX_SLOT) - 2) * (filtered ? 1 : 2));
            const samples = clamp(Math.round(want.samples ?? own), MIN_SAMPLES, longest) & ~1;
            this.shortened = samples === own ? undefined : own;
            await this.setLength(s, samples);
            if (taking.stopped) return;

            const q = new FN.Sequence();
            q.holdoff = clamp(Math.round(want.holdoff_s * 1e9), 0, 0xFFFF_FFFE);
            if ("average" in want) {
                q.mode = FN.SequenceMode.Average;
                q.records = clamp(Math.round(want.average), 1, 65536);
                q.count = positions;
            } else {
                const slot = this.slotOf(samples);
                q.mode = FN.SequenceMode.Segments;
                q.slot = slot;
                q.count = clamp(Math.round(want.segments), 1, SEGMENT_WORDS >> slot);
                q.circular = want.circular;
            }
            this.sequence = q;
            await this.ask("sequence", c => Actor0.Start.send_FNIRSI1013D_Sequence(q, c));
            if (taking.stopped) return;

            taking.armed = true;
            const arm = (c: Link) => Actor0.Start.send_FNIRSI1013D_Arm(c);
            if (mean) { // answered with the first position
                if (!await this.ask<boolean | undefined>("segment", arm, TRIGGER_WAIT)) return;
                this.captures = Array.from({ length: positions }, (_, number) => ({ number }));
            } else {
                const told = await this.ask<FN.Segments | undefined>("segments", arm, TRIGGER_WAIT);
                if (!told) return;
                const list = (told.segments ?? []).map((x, number) => ({ number, seconds: x.time / CLOCK, triggered: x.triggered }));
                if (!list.length) throw new Error("No capture came from the instrument");
                this.captures = list.sort((a, b) => a.seconds - b.seconds); // gone round: the memory is not in the order of time
                await this.show(this.captures[0]!.number);
            }
        } finally {
            if (this.taking === taking) this.taking = undefined;
            this.emit("state");
        }
    }

    private async show(number: number): Promise<void> {
        const p = FN.ReadSegment.New.of(number);
        await this.ask("segment", c => Actor0.Start.send_FNIRSI1013D_ReadSegment(p, c));
    }

    private halt(): void {
        const taking = this.taking;
        if (!taking || taking.stopped) return;
        taking.stopped = true;
        this.send("halt", c => Actor0.Start.send_Stop(c));
        // the instrument ends with what it holds and tells it; one that holds nothing may tell nothing
        setTimeout(() => { if (this.taking === taking) { this.answer("segments"); this.answer("segment"); } }, 5000);
    }

    /** The instrument's own acquisition goes on: what was taken is let go. While Arm is set to more than one capture
        the instrument has no live view, and a record shortened for it goes back to its length. */
    private leave(): void {
        const taking = this.taking;
        if (taking) {
            taking.stopped = true;
            this.abandoned = taking.armed;
            this.answer("segments");
            this.answer("segment");
        }
        const q = this.sequence;
        if (taking || q?.mode_hasValue && q.mode !== FN.SequenceMode.Off) {
            const off = this.sequence = new FN.Sequence();
            off.mode = FN.SequenceMode.Off;
            this.send("leave", c => Actor0.Start.send_FNIRSI1013D_Sequence(off, c));
        }
        if (this.shortened !== undefined) {
            this.restore = Math.min(this.shortened, this.filtered() ? MAX_FILTERED : MAX_SAMPLES);
            this.shortened = undefined;
        }
        if (this.captures.length) {
            this.captures = [];
            this.emit("state");
        }
    }

    onSequence(p: FN.Sequence): void {
        this.sequence = p;
        this.answer("sequence", p);
    }

    onSegments(p: FN.Segments): void { this.answer("segments", p); }

    // -------------------------------------------------------------------------------------------- the panel

    /** What the keys of the instrument change. */
    private readonly atKeys = new Follow(told => {
        this.emit("panel", told);
        if (this.settings) this.pageSource = this.watched(this.settings); // taken from the instrument, not chosen here
    }, (told, code) => this.levelTold(told, code));

    push(s: Settings, running: boolean): void {
        this.settings = s;
        this.pageSource = this.watched(s);
        for (let c = 0; c < 2; c++) {
            const told = this.channels[c]; // the offset is sent by what the instrument has
            this.inverted[c] = told !== undefined && FN.Channel.hasValue.invert(told) && !!FN.Channel.get.invert(told);
            this.sendChannel(s, c);
        }
        this.sendHorizontal(s);
        this.sendTrigger(s, running);
        this.restream();
        this.openCounter();
    }

    /** The instrument has keys of its own: what it has is kept. */
    adopt(s: Settings): void {
        this.settings = s;
        this.pageSource = this.watched(s);
        this.atKeys.adopt();
    }

    time(s: Settings): void {
        this.settings = s;
        this.pageSource = this.watched(s); // a source that had to move with what is taken was not chosen
        for (let c = 0; c < 2; c++) this.sendChannel(s, c);
        this.sendHorizontal(s);
        this.sendTrigger(s);
        this.restream();
        this.openCounter();
    }

    channel(s: Settings, input: number): void {
        this.settings = s;
        this.sendChannel(s, input);
        if (input === this.watched(s)) this.sendTrigger(s); // the level is a code of its channel
        this.restream();
        this.openCounter();
    }

    trigger(s: Settings, o: { running?: boolean; mode?: boolean }): void {
        this.settings = s;
        if (this.watched(s) !== this.pageSource) this.external = false;
        this.pageSource = this.watched(s);
        this.sendTrigger(s, o.running ?? (o.mode ? true : undefined));
        this.openCounter();
    }

    private sendChannel(s: Settings, c: number): void {
        const own = s.channel[c]!;
        this.send("channel" + c, conn => {
            const set = FN.Channel.set;
            let p = set.channel(FN.Channel.EMPTY_PACK, c as FN.ChannelName);
            p = set.on(p, ((s.inputs | s.lines) >>> c & 1) !== 0);
            p = set.volts_div(p, this.rangeOf(s, c) as FN.VoltsDiv);
            p = set.probe(p, own.probe as FN.Probe);
            p = set.coupling(p, this.profile.couplings[own.coupling] === "AC" ? Viewer.CouplingDcAc.AC : Viewer.CouplingDcAc.DC);
            p = set.offset(p, this.offsetOf(s, c));
            p = set.mode(p, (s.lines & ~s.inputs) >>> c & 1 ? FN.InputMode.Logic : FN.InputMode.Analog);
            this.atKeys.sent("on" + c, ((s.inputs | s.lines) >>> c & 1) !== 0);
            this.atKeys.sent("volts" + c, this.rangeOf(s, c));
            this.atKeys.sent("probe" + c, own.probe);
            this.atKeys.sent("coupling" + c, this.profile.couplings[own.coupling] === "AC" ? Viewer.CouplingDcAc.AC : Viewer.CouplingDcAc.DC);
            this.atKeys.sent("offset" + c, this.offsetOf(s, c));
            return Actor0.Start.send_FNIRSI1013D_Channel(p, conn);
        });
    }

    private sendHorizontal(s: Settings): void {
        this.atKeys.sent("timeDiv", TIMES.indexOf(this.profile.tdiv_ns[s.timeDiv]! * 1000, ROLLS));
        this.atKeys.sent("acquire", s.acquire);
        this.send("horizontal", conn => {
            const set = FN.Horizontal.set;
            let p = set.time_div(FN.Horizontal.EMPTY_PACK, TIMES.indexOf(this.profile.tdiv_ns[s.timeDiv]! * 1000, ROLLS) as FN.TimeDiv);
            // left out while the filter of the instrument is of this acquisition already: it has finer averages than the
            // panel ( CIC, with an anti-alias filter ), and a change of the time base must not take them away
            const filter = this.filterOf(s), change = this.filter === undefined || acquireOf(this.filter) !== acquireOf(filter);
            if (change) {
                p = set.filter(p, filter);
                p = set.fir(p, false);
            }
            if (!Actor0.Start.send_FNIRSI1013D_Horizontal(p, conn)) return false;
            if (change) this.filter = filter;
            return true;
        });
    }

    private wish: boolean | undefined;    // to run or stop, until it is sent

    private sendTrigger(s: Settings, running?: boolean): void {
        if (running !== undefined) this.wish = running;
        if (running) this.leave();
        this.send("trigger", conn => {
            const t = new FN.Trigger(), code = this.levelCode(s), told = this.triggerTold;
            // EXT is no source of the panel: what the panel watches is not sent over it. It is named only when the
            // instrument was last told or heard to be on an input: the key of the page
            const source = !this.external ? this.watched(s) as FN.TriggerSource
                : this.atKeys.last("source") === EXT ? undefined : EXT;
            if (source !== undefined) t.source = source;
            t.edge = s.edge as Viewer.Edge;
            t.mode = s.triggerMode as FN.TriggerMode;
            const kind = s.triggerType as FN.TriggerType;
            t.kind = kind;
            // the instrument refuses a counting type that has no count, and keeps none for a type it is not set to
            if (kind !== EDGE && !(told?.kind_hasValue && told.kind === kind && told.count)) this.countInto(t, kind);
            if (!this.external) t.level = code; // EXT is a digital input
            const samples = this.restore ?? told?.samples;
            if (this.restore !== undefined) t.samples = this.restore;
            if (samples) t.pretrigger = this.pretriggerOf(s, samples);
            if (this.wish !== undefined) t.running = this.wish;
            if (source !== undefined) this.atKeys.sent("source", source);
            this.atKeys.sent("edge", t.edge);
            this.atKeys.sent("mode", t.mode);
            this.atKeys.sent("type", kind);
            if (!this.external) this.atKeys.sent("level", code);
            if (t.pretrigger !== undefined) this.atKeys.sent("position", t.pretrigger);
            if (!Actor0.Start.send_FNIRSI1013D_Trigger(t, conn)) return false;
            if (!this.external) this.sent = code;
            this.wish = this.restore = undefined;
            return true;
        });
    }

    get externalTrigger() { return { on: this.external, set: (on: boolean) => this.setExternal(on) }; }

    private setExternal(on: boolean): void {
        if (on === this.external) return;
        this.external = on;
        if (this.settings) this.sendTrigger(this.settings);
        this.emit("state");
    }

    /** Nanoseconds of a sample of the trigger stream, what pulse widths and timeouts are counted in: 5 ns on EXT, else a
        word of the record memory - two samples of the 8-bit path, one with a filter ( which the instrument does not run
        at the full rate or on a long record ). */
    private wordNs(): number {
        if (this.external) return 5;
        const wide = !!this.filter && this.divider > 0 && (this.triggerTold?.samples ?? 0) <= MAX_FILTERED;
        return 10 * (wide ? (this.divider >> 1) + 1 : this.divider + 1);
    }

    /** The count of a counting type and, of a pulse width, its side, into a pack that names the type. */
    private countInto(t: FN.Trigger, kind: FN.TriggerType): void {
        t.count = this.counts[kind] ??= kind === NTH ? START_EDGES
            : clamp(Math.round(START_TIME_NS / this.wordNs()), 2, MOST_SAMPLES);
        if (kind === PULSE && this.longer !== undefined) t.longer = this.longer;
    }

    /** The count goes with its type: the instrument then never takes it for another one. */
    private sendCount(kind: FN.TriggerType): void {
        this.atKeys.sent("type", kind);
        this.send("count", conn => {
            const t = new FN.Trigger();
            t.kind = kind;
            this.countInto(t, kind);
            return Actor0.Start.send_FNIRSI1013D_Trigger(t, conn);
        });
        this.emit("state");
    }

    private setCount(kind: FN.TriggerType, count: number): void {
        this.counts[kind] = clamp(Math.round(count), 1, kind === NTH ? MOST_EDGES : MOST_SAMPLES);
        this.sendCount(kind);
    }

    /** What the counting trigger types count, beside the trigger. */
    private triggerSettings(): Setting[] {
        const now = this.settings?.triggerType, unit = this.wordNs() * 1e-9;
        const of = (kind: FN.TriggerType, s: Setting): Setting => ({ ...s, place: "trigger", hidden: now !== kind });
        const time = (name: string, kind: FN.TriggerType): Setting => {
            const n = this.counts[kind];
            return of(kind, { name, entry: "s", value: n === undefined ? undefined : n * unit, set: v => this.setCount(kind, v / unit) });
        };
        return [
            of(PULSE, {
                name: "Pulse condition", options: ["<", ">"], value: this.longer === undefined ? undefined : +this.longer,
                set: v => { this.longer = !!v; this.sendCount(PULSE); },
            }),
            time("Pulse width", PULSE),
            of(NTH, { name: "Edges", entry: "", value: this.counts[NTH], set: v => this.setCount(NTH, v) }),
            time("Time", TIMEOUT),
        ];
    }

    private watched(s: Settings): number { return s.digital ? s.logicBit : s.source; }
    private filterOf(s: Settings): FN.Filter {
        const acquire = this.profile.acquires[s.acquire];
        return acquire === "Average" ? FN.Filter.Boxcar : acquire === "Peak" ? FN.Filter.Peak : FN.Filter.Off;
    }
    private rangeOf(s: Settings, c: number): number {
        return RANGES.indexOf(this.profile.vdiv_mv[s.channel[c]!.voltsDiv]! * 1000);
    }
    /** Volts of an ADC code of a channel as its settings stand: as the captures of the range showed, else nominal. */
    private uOf(s: Settings, c: number): number {
        return this.scales[c]![this.rangeOf(s, c)]?.u ?? this.profile.vdiv_mv[s.channel[c]!.voltsDiv]! / 1000 / CODES_PER_DIV;
    }
    /** -1 for an inverted input: the screen is turned over against the codes of the ADC. */
    private signOf(c: number): 1 | -1 { return this.inverted[c] ? -1 : 1; }
    /** Where 0 V stands, in ADC codes above the middle. */
    private offsetOf(s: Settings, c: number): number {
        const perDiv = this.profile.vdiv_mv[s.channel[c]!.voltsDiv]! / 1000 / this.uOf(s, c);
        return clamp(Math.round(this.signOf(c) * s.channel[c]!.offset / UNITS_PER_DIV * perDiv), -MAX_OFFSET, MAX_OFFSET);
    }
    private zeroOf(s: Settings, c: number): number {
        return 128 + this.offsetOf(s, c) + (this.scales[c]![this.rangeOf(s, c)]?.dz ?? 0);
    }
    private levelCode(s: Settings): number {
        const c = this.watched(s);
        const volts = s.digital ? s.channel[c]?.threshold ?? this.middle[c]! : s.level;
        return clamp(Math.round(this.zeroOf(s, c) + this.signOf(c) * volts / this.uOf(s, c)), 0, 255);
    }

    levelSpan(s: Settings): [number, number] {
        const c = this.watched(s), u = this.uOf(s, c), zero = this.zeroOf(s, c);
        return this.inverted[c] ? [(zero - 255) * u, zero * u] : [-zero * u, (255 - zero) * u];
    }

    follow(): void { } // the trigger has no hysteresis to set

    forceTrigger(): void { // a sequence takes no Force
        if (!this.taking) this.send("force", conn => Actor0.Start.send_Force(conn));
    }

    restart(): void { this.send("restart", conn => Actor0.Start.send_Restart(conn)); }

    // -------------------------------------------------------------------------------------------- what comes

    subscribe(want: { frames?: boolean; stream_hz?: number; stream_8_bit?: boolean; settings?: boolean }): void {
        if (want.frames !== undefined) this.frames = want.frames;
        if (want.settings !== undefined) this.reports = want.settings;
        if (want.stream_8_bit !== undefined) this.eight = want.stream_8_bit;
        if (want.stream_hz !== undefined) {
            if (want.stream_hz && !this.wantHz) this.ranBefore = this.running !== false;
            this.wantHz = want.stream_hz;
        }
        this.sendSubscription();
        this.restream();
    }

    private sendSubscription(): void {
        this.send("subscription", conn => {
            const set = FN.Subscription.set;
            let p = set.frames(FN.Subscription.EMPTY_PACK, this.frames && !this.wantHz); // no captures beside a stream
            p = set.settings(p, this.reports);
            p = set.health(p, this.reports);
            p = set.counter(p, this.reports);
            return Actor0.Start.send_FNIRSI1013D_Subscription(p, conn);
        });
    }

    private formatOf(s: Settings, hz: number): FN.StreamFormat {
        const filter = this.filterOf(s), taken = s.inputs | s.lines, channels = (taken & 1) + (taken >> 1 & 1);
        if (filter === FN.Filter.Off) return FN.StreamFormat.Raw8;
        if (filter === FN.Filter.Peak) return FN.StreamFormat.Peak;
        return !this.eight && s.inputs && hz * channels * 2 <= LINE_BYTES ? FN.StreamFormat.Wide16 : FN.StreamFormat.High8;
    }

    /** The stream runs as the panel wants it: started, changed or stopped. */
    private restream(): void {
        const s = this.settings, hz = this.wantHz;
        if (hz && s) {
            const taken = s.inputs | s.lines, format = this.formatOf(s, hz);
            const key = `${format} ${s.inputs} ${s.lines} ${hz}`;
            if (key === this.asked || !(taken & 3)) return;
            let stopped = !this.asked;
            this.asked = key;
            if (this.captures.length) { // the stream is written over them
                this.captures = [];
                this.emit("state");
            }
            this.send("stream", conn => {
                if (!stopped && !(stopped = Actor0.Start.send_Stop(conn))) return false;
                const p = new FN.StreamStart();
                p.ch1 = (taken & 1) !== 0;
                p.ch2 = (taken & 2) !== 0;
                p.format = format;
                p.divider = Math.max(0, Math.round(CLOCK / hz) - 1);
                p.duration_ms = 0;
                return Actor0.Start.send_FNIRSI1013D_StreamStart(p, conn);
            });
        } else if (!hz && this.asked) {
            this.asked = "";
            this.send("stream", conn => Actor0.Start.send_Stop(conn));
            if (this.ranBefore && s) this.sendTrigger(s, true);
        }
    }

    streamRates(s: Settings): { hz: number; eight: boolean }[] {
        const taken = s.inputs | s.lines, channels = (taken & 1) + (taken >> 1 & 1) || 1;
        const most = LINE_BYTES / channels / (this.filterOf(s) === FN.Filter.Peak ? 2 : 1);
        return STREAM_RATES.filter(hz => hz <= most).map(hz => {
            const format = this.formatOf(s, hz);
            return { hz, eight: format === FN.StreamFormat.Raw8 || format === FN.StreamFormat.High8 };
        });
    }

    onFrame(p: RxFrame, sequence: number): void {
        const c = p.capture;
        if (!c) { p.empty(); return; }
        this.rooms.next();
        const f = new Record1013(), interval = c.sample_interval || 1, layout = p.layout, peak = layout === FN.Layout.Peak;
        const taken = this.settings?.inputs ?? 3, wanted = this.settings?.lines ?? 0, per = peak ? 2 : 1;
        f.sequence = sequence;
        f.layout = layout;
        f.records = c.records;
        f.interval = interval;
        f.pretrigger = c.pretrigger;
        f.peak = peak;
        f.rate_hz = CLOCK / interval * per;
        f.triggerIndex = c.pretrigger * per;
        f.triggered = c.triggered;
        f.boxcar = c.filter === FN.Filter.Off || peak ? 1 : interval;
        let samples = 0;
        for (let ch = 0; ch < 2; ch++) {
            const data = ch ? p.ch2 : p.ch1, scale = ch ? p.scaling2 : p.scaling1;
            if (data && scale) samples = Math.max(samples, p.lines >> ch & 1 ? Math.min(c.samples, data.size * 8) : data.size / WIDTH[layout]! | 0);
        }
        let logic: Uint16Array | undefined;
        if (wanted || p.lines) {
            const room = this.rooms.of(2, samples * per + 1 >> 1);
            let view = this.logicViews.get(room.buffer);
            if (!view || view.length !== samples * per) this.logicViews.set(room.buffer, view = new Uint16Array(room.buffer, 0, samples * per));
            logic = view.fill(0);
        }
        for (let ch = 0; ch < 2; ch++) {
            const data = ch ? p.ch2 : p.ch1, scale = ch ? p.scaling2 : p.scaling1, bit = 1 << ch;
            if (!data || !scale) continue;
            const line = (p.lines >> ch & 1) !== 0, size = data.size;
            const room = this.rooms.of(3 + ch, size + 3 >> 2), raw = new Uint8Array(room.buffer, 0, size);
            raw.set(data.array().subarray(0, size));
            if (line) {
                // a logic line of the instrument's own: a bit a sample
                const n = Math.min(c.samples, size * 8);
                for (let i = 0; i < n; i++) if (raw[i >> 3]! >> (i & 7) & 1) {
                    logic![i * per]! |= bit;
                    if (peak) logic![2 * i + 1]! |= bit;
                }
                f.lines |= bit;
                continue;
            }
            const n = size / WIDTH[layout]! | 0, v = this.rooms.of(ch, n * per);
            const sum = layout === FN.Layout.Sum16 || layout === FN.Layout.Sum32 ? c.records || 1 : 1;
            const u = voltsPerCode(scale), zero = scale.zero_q8 / 256, invert = scale.invert, shown = invert ? -u : u;
            const a0 = scale.even.gain / 16777216 / sum * shown, o0 = (scale.even.offset / 65536 - zero) * shown;
            const a1 = scale.odd.gain / 16777216 / sum * shown, o1 = (scale.odd.offset / 65536 - zero) * shown;
            if (peak) {
                for (let i = 0; i < n; i++) {
                    const x = raw[2 * i]!, y = raw[2 * i + 1]!, a = i & 1 ? a1 : a0, o = i & 1 ? o1 : o0;
                    const lowest = x < y ? x : y, highest = x < y ? y : x;
                    v[2 * i] = (invert ? highest : lowest) * a + o; // the lowest in volts first
                    v[2 * i + 1] = (invert ? lowest : highest) * a + o;
                }
            } else {
                const words = layout === FN.Layout.Raw8 ? raw
                    : layout === FN.Layout.Sum32 ? new Uint32Array(room.buffer, 0, n) : new Uint16Array(room.buffer, 0, n);
                const even = n & ~1;
                for (let i = 0; i < even; i += 2) {
                    v[i] = words[i]! * a0 + o0;
                    v[i + 1] = words[i + 1]! * a1 + o1;
                }
                if (n & 1) v[n - 1] = words[n - 1]! * a0 + o0;
            }
            f.raw[ch] = { bytes: raw, scale };
            f.step[ch] = u;
            f.low[ch] = invert ? (zero - 255) * u : -zero * u;
            f.high[ch] = invert ? zero * u : (255 - zero) * u;
            this.learn(ch, scale);
            if (logic && wanted & bit && n) {
                let min = v[0]!, max = min;
                for (let i = 1; i < v.length; i++) { const x = v[i]!; if (x < min) min = x; else if (x > max) max = x; }
                const threshold = this.middle[ch] = this.settings?.channel[ch]?.threshold ?? (max - min < FLAT * u ? 1.65 : (min + max) / 2);
                const up = threshold + HYSTERESIS * u, down = threshold - HYSTERESIS * u;
                let high = v[0]! > threshold;
                for (let i = 0; i < n; i++) {
                    const x = peak ? (v[2 * i]! + v[2 * i + 1]!) / 2 : v[i]!;
                    if (high ? x < down : x > up) high = !high;
                    if (high) { logic[i * per]! |= bit; if (peak) logic[2 * i + 1]! |= bit; }
                }
                f.lines |= bit;
            }
            if (taken & bit) { f.volts[ch] = v; f.inputs |= bit; }
        }
        if (f.lines) f.logic = logic;
        this.record = { rate_hz: CLOCK / interval, length: c.samples };
        p.empty();
        this.emit("frame", f);
        if (c.segment !== undefined) this.answer("segment", true);
        this.relevel();
    }

    private learn(c: number, scale: FN.Scaling): void {
        const told = this.channels[c];
        if (told === undefined || FN.Channel.get.volts_div(told) !== scale.volts_div) return;
        this.scales[c]![scale.volts_div] = { u: voltsPerCode(scale), dz: scale.zero_q8 / 256 - 128 - FN.Channel.get.offset(told) };
    }

    /** The level stands at its volts when the scale of its channel turns out to differ from what it was sent by. */
    private relevel(): void {
        const s = this.settings;
        if (!this.atKeys.guest && !this.external && s && this.triggerTold && this.running && Math.abs(this.levelCode(s) - this.sent) > (s.digital ? 4 : 0)) this.sendTrigger(s);
    }

    // -------------------------------------------------------------------------------------------- the stream

    onStreamInfo(info: FN.StreamInfo): void {
        if (this.live && FN.StreamInfo.equals(this.live.info, info)) return; // told again, for a state asked
        const s = this.settings, format = info.format;
        const perWord = format === FN.StreamFormat.Raw8 ? 2 : 1, interval = (info.word_interval || perWord) / perWord;
        const channels: number[] = [], inputs: number[] = [], step: number[] = [], low: number[] = [], high: number[] = [];
        const taken = s?.inputs ?? 3, lines = s?.lines ?? 0, bits = info.bits;
        let logic = 0, derived = 0;
        for (let c = 0; c < 2; c++) {
            const scale = c ? info.scaling2 : info.scaling1;
            if (!scale) continue;
            channels.push(c);
            if (bits) { logic |= 1 << c; continue; }
            if (lines >>> c & 1) { logic |= 1 << c; derived |= 1 << c; }
            if (!(taken >>> c & 1)) continue;
            const u = voltsPerCode(scale), zero = scale.zero_q8 / 256;
            inputs.push(c);
            step.push(u);
            low.push(scale.invert ? (zero - 255) * u : -zero * u);
            high.push(scale.invert ? zero * u : (255 - zero) * u);
        }
        const rate_hz = CLOCK / interval;
        const stream: Stream = {
            rate_hz, inputs, logic, step, low, high,
            start: probe => {
                const p = new Viewer.StreamStart(), peak = format === FN.StreamFormat.Peak, per = peak ? 2 : 1;
                p.tick_hz = CLOCK;
                p.period = interval;
                p.format = format === FN.StreamFormat.Raw8 || format === FN.StreamFormat.Wide16 ? Viewer.SampleFormat.U16 : Viewer.SampleFormat.U8;
                p.divisor = format === FN.StreamFormat.Raw8 ? DIVISOR : 1;
                p.lines = inputs.length ? 0 : logic;
                p.width = inputs.length ? 0 : logic === 3 ? 2 : 1;
                const slots = p.slots_new(inputs.length * per);
                inputs.forEach((c, k) => {
                    const scale = c ? info.scaling2! : info.scaling1!, u = voltsPerCode(scale), zero = scale.zero_q8 / 256;
                    // the codes of a piece: corrected ones of Raw8, the instrument's own otherwise
                    let g = 1, b = 0;
                    if (format !== FN.StreamFormat.Raw8) {
                        g = scale.even.gain / 16777216;
                        b = scale.even.offset / 65536;
                        if (format === FN.StreamFormat.High8) { b += 128 * g; g *= 256; }
                    }
                    const reads0 = (zero - b) / g, top = format === FN.StreamFormat.Wide16 ? 65535 : 255;
                    for (let e = 0; e < per; e++)
                        slots[k * per + e] = slot(c, peak ? e ? Viewer.SlotKind.Max : Viewer.SlotKind.Min : Viewer.SlotKind.Value,
                            g * u * 1e9, (scale.invert ? top - reads0 : reads0) * 256, Math.round(probe(c) * 10));
                });
                return p;
            },
        };
        this.live = {
            info, stream, perWord, channels, derived, word: 0, high: 0,
            volts: [], logic: new Uint16Array(0), codes: new Uint8Array(0),
        };
        this.stream_hz = rate_hz;
        this.emit("stream", stream);
    }

    onStreamData(p: RxData): void {
        const r = this.live, list = p.data, told = p.words;
        p.words = undefined;
        if (!r || !list) return;
        const { info, stream, perWord, channels, derived } = r, data = list.array(), size = list.size, format = info.format, bits = info.bits;
        const width = format === FN.StreamFormat.High8 ? 1 : 2, step = width * channels.length;
        if (!step) return;
        const whole = (bits ? size * 8 : size) / step | 0, words = bits ? Math.min(told ?? whole, whole) : whole;
        const n = words * perWord;
        const word = p.word - (r.origin ??= p.word);
        if (word > r.word) this.emit("lost", (word - r.word) * perWord, r.word * perWord);
        const first = word * perWord;
        r.word = word + words;
        const places = stream.inputs.length, peak = format === FN.StreamFormat.Peak, per = peak ? 2 : 1;
        const bytes = (format === FN.StreamFormat.Raw8 || format === FN.StreamFormat.Wide16 ? 2 : 1) * per * places;
        if (stream.logic && r.logic.length < n) r.logic = new Uint16Array(Math.max(n, 32768));
        if (r.codes.length < n * bytes) r.codes = new Uint8Array(Math.max(n * bytes, 65536));
        const logic = stream.logic ? r.logic.subarray(0, n).fill(0) : undefined, codes = r.codes;
        const volts: Float32Array[] = [];
        for (let k = 0; k < channels.length; k++) {
            const c = channels[k]!, at = k * width, bit = 1 << c;
            if (bits) {
                // the bytes of a word are bits one after another: two samples of a channel side by side in Raw8
                for (let w = 0, b = at; w < words; w++, b += step)
                    for (let j = 0; j < perWord; j++) if (data[b + j >> 3]! >> (b + j & 7) & 1) logic![w * perWord + j]! |= bit;
                continue;
            }
            const place = stream.inputs.indexOf(c);
            if (place < 0 && !(derived & bit)) continue;
            const scale = c ? info.scaling2! : info.scaling1!, u = voltsPerCode(scale), zero = scale.zero_q8 / 256;
            let buffer = r.volts[c];
            if (!buffer || buffer.length < n) buffer = r.volts[c] = new Float32Array(Math.max(n, 32768));
            const v = buffer.subarray(0, n);
            const g0 = scale.even.gain / 16777216, b0 = scale.even.offset / 65536;
            const g1 = scale.odd.gain / 16777216, b1 = scale.odd.offset / 65536;
            const invert = scale.invert, shown = invert ? -u : u;
            const a = g0 * shown, o = (b0 - zero) * shown;
            // codes of a place: instant after instant, the places of an instant side by side
            let out = place * per * (bytes / per / places | 0);
            if (format === FN.StreamFormat.Raw8) {
                const a1 = g1 * shown, o1 = (b1 - zero) * shown;
                for (let w = 0, i = at; w < words; w++, i += step) {
                    const x = data[i]!, y = data[i + 1]!;
                    v[2 * w] = x * a + o;
                    v[2 * w + 1] = y * a1 + o1;
                    if (place < 0) continue;
                    let m = x * g0 + b0, n = y * g1 + b1;
                    if (invert) { m = 255 - m; n = 255 - n; }
                    const e = clamp(Math.round(m * DIVISOR), 0, 0xFFFF), f = clamp(Math.round(n * DIVISOR), 0, 0xFFFF);
                    codes[out] = e; codes[out + 1] = e >> 8;
                    out += bytes;
                    codes[out] = f; codes[out + 1] = f >> 8;
                    out += bytes;
                }
            } else if (format === FN.StreamFormat.High8) {
                for (let w = 0, i = at; w < words; w++, i += step) {
                    const x = data[i]!;
                    v[w] = (x * 256 + 128) * a + o;
                    if (place >= 0) { codes[out] = invert ? 255 - x : x; out += bytes; }
                }
            } else if (format === FN.StreamFormat.Wide16) {
                for (let w = 0, i = at; w < words; w++, i += step) {
                    const x = data[i]! | data[i + 1]! << 8;
                    v[w] = x * a + o;
                    const code = invert ? 0xFFFF - x : x;
                    if (place >= 0) { codes[out] = code; codes[out + 1] = code >> 8; out += bytes; }
                }
            } else {
                for (let w = 0, i = at; w < words; w++, i += step) {
                    const x = data[i]!, y = data[i + 1]!, lo = x < y ? x : y, hi = x < y ? y : x;
                    v[w] = (lo + hi) / 2 * a + o;
                    if (place >= 0) { codes[out] = invert ? 255 - hi : lo; codes[out + 1] = invert ? 255 - lo : hi; out += bytes; }
                }
            }
            if (derived & bit && n) {
                let min = v[0]!, max = min;
                for (let i = 1; i < n; i++) { const x = v[i]!; if (x < min) min = x; else if (x > max) max = x; }
                const own = this.settings?.channel[c]?.threshold;
                if (own !== undefined) this.middle[c] = own;
                else if (max - min >= FLAT * u) this.middle[c] = (min + max) / 2;
                const up = this.middle[c]! + HYSTERESIS * u, down = this.middle[c]! - HYSTERESIS * u;
                let high = r.high & bit;
                for (let i = 0; i < n; i++) {
                    const x = v[i]!;
                    if (high ? x < down : x > up) high ^= bit;
                    logic![i]! |= high;
                }
                r.high = r.high & ~bit | high;
            }
            if (place >= 0) volts[place] = v;
        }
        const piece: Piece = { volts, logic, codes: places ? codes.subarray(0, n * bytes) : undefined };
        this.emit("piece", piece, first);
    }

    onStreamEnd(): void {
        const r = this.live;
        this.live = undefined;
        this.stream_hz = 0;
        if (r) this.emit("stream", { ...r.stream, rate_hz: 0 });
    }

    // -------------------------------------------------------------------------------------------- the reports

    onInfo(p: FN.Info): void { this.info_ = p; this.check(); this.emit("state"); }
    onChannel(p: FN.Channel): void {
        const has = FN.Channel.hasValue, get = FN.Channel.get, i = get.channel(p) as number;
        this.channels[i] = p;
        if (has.on(p)) {
            const v = !!get.on(p);
            this.atKeys.has("on" + i, v, t => takenTo(t, i, v));
        }
        const range = has.volts_div(p) ? get.volts_div(p) as number : undefined;
        if (range !== undefined) {
            const place = this.profile.vdiv_mv.indexOf(RANGES[range]! / 1000);
            this.atKeys.has("volts" + i, range, t => { if (place >= 0) channelTo(t, i, { voltsDiv: place }); });
        }
        if (has.probe(p)) {
            const v = get.probe(p) as number;
            this.atKeys.has("probe" + i, v, t => channelTo(t, i, { probe: v }));
        }
        if (has.coupling(p)) {
            const v = get.coupling(p) as number, place = this.profile.couplings.indexOf(v === Viewer.CouplingDcAc.AC ? "AC" : "DC");
            this.atKeys.has("coupling" + i, v, t => { if (place >= 0) channelTo(t, i, { coupling: place }); });
        }
        if (has.invert(p)) {
            const v = !!get.invert(p);
            // taken together with the offset, which turns over with it: until then both are of the sign they had
            this.atKeys.has("invert" + i, v, t => {
                if (this.inverted[i] === v) return;
                this.inverted[i] = v;
                const told = this.channels[i];
                if (told && has.offset(told)) this.offsetTold(t, i, get.offset(told)!);
            });
        }
        if (has.offset(p)) {
            const v = get.offset(p)!;
            this.atKeys.has("offset" + i, v, t => this.offsetTold(t, i, v));
        }
        this.check();
    }
    /** An offset of the instrument, codes of its range, for the screen, which counts 1/25 of a division. */
    private offsetTold(t: Told, i: number, codes: number): void {
        const s = this.settings, told = this.channels[i];
        if (!s) return;
        const div = this.profile.vdiv_mv[t.channels?.[i]?.voltsDiv ?? s.channel[i]!.voltsDiv]! / 1000;
        const range = told && FN.Channel.hasValue.volts_div(told) ? FN.Channel.get.volts_div(told) as number : this.rangeOf(s, i);
        const u = this.scales[i]![range]?.u ?? div / CODES_PER_DIV;
        channelTo(t, i, { offset: Math.round(this.signOf(i) * codes * u / div * UNITS_PER_DIV) });
    }
    onHorizontal(p: FN.Horizontal): void {
        if (FN.Horizontal.hasValue.filter(p)) {
            const v = this.filter = FN.Horizontal.get.filter(p), place = this.profile.acquires.indexOf(acquireOf(v));
            this.atKeys.has("acquire", place, t => timeTo(t, { acquire: place }));
        }
        if (FN.Horizontal.hasValue.divider(p)) this.divider = FN.Horizontal.get.divider(p);
        if (FN.Horizontal.hasValue.time_div(p)) {
            const v = FN.Horizontal.get.time_div(p) as number, place = this.profile.tdiv_ns.indexOf(TIMES[v]! / 1000);
            this.atKeys.has("timeDiv", v, t => { if (place >= 0) timeTo(t, { timeDiv: place }); });
        }
        this.horizontal = true;
        this.check();
        this.emit("state"); // the times of the trigger are counts of samples at this rate
    }
    onTrigger(p: FN.Trigger): void {
        const samples = this.triggerTold?.samples;
        this.triggerTold = p;
        // before anything goes back to the instrument: a write must not name another source than it has
        if (p.source_hasValue && (p.source === EXT) !== this.external) {
            this.external = !this.external;
            this.emit("state");
        }
        if (p.kind_hasValue && p.count) this.counts[p.kind] = p.count; // of an edge trigger there is none
        if (p.longer_hasValue) this.longer = p.longer;
        if (p.count !== undefined || p.longer_hasValue) this.emit("state");
        if (p.running_hasValue && p.running !== this.running) {
            const again = p.running && this.running === false; // RUN, here or at the instrument
            this.running = p.running;
            if (again) {
                this.leave();
                if (this.restore !== undefined && this.settings && !this.atKeys.guest) this.sendTrigger(this.settings);
            }
            this.emit("state");
        }
        this.answer(`length:${p.samples}`);
        this.check();
        // the trigger point is a count of samples: told again when their number changes
        if (this.told && this.settings && !this.atKeys.guest && p.samples !== samples) this.sendTrigger(this.settings);
        this.followTrigger(p);
    }

    private followTrigger(p: FN.Trigger): void {
        if (p.source_hasValue) {
            const v = p.source as number;
            // EXT moves no source of the panel: it is noted so that the way back to an input is heard as a change
            this.atKeys.has("source", v, t => { if (v !== EXT) triggerTo(t, { source: v, digital: false }); });
        }
        if (p.edge_hasValue) {
            const v = p.edge as number;
            this.atKeys.has("edge", v, t => triggerTo(t, { edge: v }));
        }
        if (p.mode_hasValue) {
            const v = p.mode as number;
            this.atKeys.has("mode", v, t => triggerTo(t, { triggerMode: v }));
        }
        if (p.kind_hasValue) {
            const v = p.kind as number;
            this.atKeys.has("type", v, t => triggerTo(t, { triggerType: v }));
        }
        if (p.level !== undefined && !this.external) {
            const v = p.level;
            this.atKeys.has("level", v, t => this.levelTold(t, v));
        }
        const all = p.samples;
        if (p.pretrigger !== undefined && all) {
            const v = p.pretrigger;
            this.atKeys.has("position", v, t => timeTo(t, { position: clamp(Math.round(v / all * COLUMNS), 0, COLUMNS - 1) }));
        }
    }

    private levelTold(t: Told, code: number): void {
        if (!this.settings) return;
        const s = overlaid(this.settings, t);
        if (s.digital) return; // the level is the threshold of the line then
        const c = this.watched(s);
        triggerTo(t, { level: this.signOf(c) * (code - this.zeroOf(s, c)) * this.uOf(s, c) });
    }
    onCounterSetup(p: FN.CounterSetup): void {
        this.counterSetup = p;
        this.openCounter();
    }

    /** The counter of the screen needs a gate: opened once the instrument is the page's to set, not on coming to it. */
    private openCounter(): void {
        const p = this.counterSetup;
        if (this.told && !this.atKeys.guest && p !== undefined && FN.CounterSetup.get.gate(p) === FN.CounterGate.Off)
            this.send("counter", conn => Actor0.Start.send_FNIRSI1013D_CounterSetup(
                FN.CounterSetup.set.gate(FN.CounterSetup.EMPTY_PACK, FN.CounterGate.s1), conn));
    }

    private check(): void {
        if (this.told || !this.info_ || this.channels[0] === undefined || this.channels[1] === undefined || !this.horizontal || !this.triggerTold) return;
        this.told = true;
        this.emit("ready");
    }

    onHealth(p: FN.Health): void {
        this.health = p;
        const set = Viewer.Health.set;
        let health = set.charging(set.battery_percent(Viewer.Health.EMPTY_PACK, p.battery_percent), p.charging);
        if (p.temperature !== undefined) health = set.temperature_c(health, p.temperature);
        this.emit("health", health);
    }

    onCounter(p: FN.Counter): void {
        const r = new Viewer.CounterReading(), source = p.source;
        r.channel = source === FN.CounterSource.CH2 ? 1 : source === FN.CounterSource.Trigger && this.settings ? this.settings.source : 0;
        r.hertz = Viewer.Frequency.fromNumber(p.valid && p.period ? p.events * CLOCK / p.period : 0, AdHoc.RoundingMode.HALF_EVEN); // 0: no signal
        r.edges = p.events;
        r.gate_us = [0, 10_000, 100_000, 1_000_000][p.gate] ?? 0;
        this.emit("counter", r);
    }

    onProblem(p: FN.Problem): void {
        const code = FN.Problem.get.code(p) as number, why = PROBLEMS[code] ?? `Problem ${code}`;
        if (this.abandoned && code === FN.Problem.Code.Busy) { this.abandoned = false; return; }
        if (!this.refuse(why)) this.emit("problem", why);
    }

    onDone(p: FN.Done): void { this.answer(`done:${FN.Done.get.action(p)}`); }
    onPanel(p: FN.Panel): void {
        this.panel = p;
        this.emit("state");
    }
    onFiles(p: FN.Files): void { this.answer("files", p); }
    onFileData(p: RxFile): void { this.answer("file", p); }
    onScreen(p: RxScreen): void { this.answer("screen", p); }
    onReport(p: RxReport): void { this.answer("report", p); }

    // -------------------------------------------------------------------------------------------- generator

    onGenerator(p: FN.Generator, actual_mhz: number): void {
        this.wave = p;
        this.actual_mhz = actual_mhz;
        this.emit("state");
    }

    generator(output: number): GeneratorState | undefined {
        const g = this.wave;
        if (output !== 0 || g === undefined) return undefined;
        const get = FN.Generator.get;
        return {
            on: get.on(g) ?? false, waveform: 0, frequency_hz: (get.frequency_mhz(g) ?? 0) / 1000, actual_hz: this.actual_mhz / 1000,
            amplitude_v: OUTPUT_V, offset_v: OUTPUT_V / 2, duty: (get.duty(g) ?? 5000) / 10000,
        };
    }

    setGenerator(output: number, want: Partial<GeneratorState>): void {
        if (output !== 0) return;
        Object.assign(this.genWish, want);
        this.send("generator", conn => {
            const w = this.genWish, set = FN.Generator.set;
            let p = FN.Generator.EMPTY_PACK;
            if (w.on !== undefined) p = set.on(p, w.on);
            if (w.frequency_hz !== undefined) p = set.frequency_mhz(p, clamp(Math.round(w.frequency_hz * 1000), ...FREQUENCY_MHZ));
            if (w.duty !== undefined) p = set.duty(p, clamp(Math.round(w.duty * 10000), 0, 10000));
            if (!Actor0.Start.send_FNIRSI1013D_Generator(p, 0, conn)) return false;
            this.genWish = {};
            return true;
        });
    }

    setTable(): void { }
    setMeter(): void { }

    get firmware(): string | undefined {
        const i = this.info_;
        return i && `${i.major}.${i.minor}.${i.patch}`;
    }

    info(): string[] {
        const i = this.info_, h = this.health, out: string[] = [];
        if (i) out.push(`firmware ${i.major}.${i.minor}.${i.patch}`, `FPGA ${i.fpga}${i.fpga === i.fpga_needed ? "" : ` ( needs ${i.fpga_needed} )`}`,
            i.calibrated ? "calibrated" : "not calibrated", i.card_sectors ? `card ${(i.card_sectors * 512 / 1e9).toFixed(1)} GB` : "no card");
        if (h) out.push(`battery ${h.battery_percent} %`);
        return out;
    }
}

const on = Actor0.Start.OnReceived;
on.FNIRSI1013D_Info.handlers.subscribe((p, conn) => devices.get(conn)?.onInfo(p));
on.FNIRSI1013D_Health.handlers.subscribe((p, conn) => devices.get(conn)?.onHealth(p));
on.FNIRSI1013D_Channel.handlers.subscribe((p, conn) => devices.get(conn)?.onChannel(p));
on.FNIRSI1013D_Horizontal.handlers.subscribe((p, conn) => devices.get(conn)?.onHorizontal(p));
on.FNIRSI1013D_Trigger.handlers.subscribe((p, conn) => devices.get(conn)?.onTrigger(p));
on.FNIRSI1013D_CounterSetup.handlers.subscribe((p, conn) => devices.get(conn)?.onCounterSetup(p));
on.FNIRSI1013D_Frame.handlers.subscribe((p, n, conn) => devices.get(conn)?.onFrame(p as RxFrame, n.capture_sequence));
on.FNIRSI1013D_StreamInfo.handlers.subscribe((p, conn) => devices.get(conn)?.onStreamInfo(p));
on.FNIRSI1013D_StreamData.handlers.subscribe((p, conn) => devices.get(conn)?.onStreamData(p as RxData));
on.FNIRSI1013D_StreamEnd.handlers.subscribe((_p, conn) => devices.get(conn)?.onStreamEnd());
on.FNIRSI1013D_Counter.handlers.subscribe((p, conn) => devices.get(conn)?.onCounter(p));
on.FNIRSI1013D_Generator.handlers.subscribe((p, at, conn) => devices.get(conn)?.onGenerator(p, at.actual_mhz));
on.FNIRSI1013D_Problem.handlers.subscribe((p, conn) => devices.get(conn)?.onProblem(p));
on.FNIRSI1013D_Done.handlers.subscribe((p, conn) => devices.get(conn)?.onDone(p));
on.FNIRSI1013D_Panel.handlers.subscribe((p, conn) => devices.get(conn)?.onPanel(p));
on.FNIRSI1013D_Files.handlers.subscribe((p, conn) => devices.get(conn)?.onFiles(p));
on.FNIRSI1013D_FileData.handlers.subscribe((p, conn) => devices.get(conn)?.onFileData(p as RxFile));
on.FNIRSI1013D_Screen.handlers.subscribe((p, conn) => devices.get(conn)?.onScreen(p as RxScreen));
on.FNIRSI1013D_Report.handlers.subscribe((p, conn) => devices.get(conn)?.onReport(p as RxReport));
on.FNIRSI1013D_Sequence.handlers.subscribe((p, conn) => devices.get(conn)?.onSequence(p));
on.FNIRSI1013D_Segments.handlers.subscribe((p, conn) => devices.get(conn)?.onSegments(p));

export const driver: Driver = {
    links: [new Link().id],
    create: () => new F1013d(),
    serial: { baudRate: 115200 },
};
