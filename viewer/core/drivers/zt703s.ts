// ZOYI ZT703S / ZT706S ( connection ZT703SLink ): a capture is a Capture pack and the Samples of its inputs, codes of
// one signed byte; the logic lines are made here from the analog samples, by a threshold halfway between the levels seen.

import Viewer from "../../../common/typescript/protocol/Viewer/gen/Viewer";
import Link from "../../../common/typescript/protocol/Viewer/gen/ZT703SLink/Connection";
import Actor0 from "../../../common/typescript/protocol/Viewer/gen/ZT703SLink/Actor0";
import Uint8List from "../../../common/typescript/protocol/Viewer/lib/collections/Uint8List";
import { LinkDevice } from "../link.ts";
import { lines as packedLines, slot } from "../capture.ts";
import { profileOf } from "../profile.ts";
import {
    COLUMNS, UNITS_PER_DIV, type Device, type Driver, type Frame, type GeneratorProfile, type GeneratorState, type Port,
    type Profile, type Settings, type Told, type InstrumentFile, type Service, type Setting,
} from "../device.ts";
import { channelTo, Follow, overlaid, takenTo, timeTo, triggerTo } from "../follow.ts";

import ZT = Viewer.ZT703S_;

const C = Viewer.Viewer_.Instruments.ZT703S;
/** The constants as plain lists: a value is looked up in them. */
const RANGES: readonly number[] = C.UV_PER_DIV, TIMES: readonly number[] = C.PS_PER_DIV, FUNCTIONS: readonly string[] = C.METER_FUNCTIONS;
/** The generator's shapes in the instrument's order. */
const SHAPES: readonly string[] = C.WAVEFORMS;

// ------------------------------------------------------------------------------------------------ the scales

/** Nominal codes of the converter in a division; lines of the instrument's grid in one; its 0 V at the middle. */
const CODES_PER_DIV = 32, LINES_PER_DIV = 20, POSITION_CENTRE = 80, POSITION_MAX = 160;
/** A swing of fewer codes is a flat line: its threshold is that of 3.3 V logic. */
const FLAT = 10, FLAT_V = 1.65, HYSTERESIS = 2;
/** Full scale of the generator's DAC until the instrument tells its own, mV; the highest square of a code level, Hz;
    the swing of the PWM square, volts. */
const DAC_MV = 2540, CODE_SQUARE_HZ = 100_000, PWM_V = 3.3;

const clamp = (v: number, lo: number, hi: number) => v < lo ? lo : v > hi ? hi : v;
const positionOf = (offset: number) => clamp(Math.round(POSITION_CENTRE - offset * LINES_PER_DIV / UNITS_PER_DIV), 0, POSITION_MAX);
const nominalVpc = (range: number) => C.UV_PER_DIV[range]! / 1e6 / CODES_PER_DIV;
const nominalZero = (position: number) => (POSITION_CENTRE - position) * CODES_PER_DIV / LINES_PER_DIV;

/** What a range of an input was measured to be, against the nominal. */
interface Scale { k: number; dz: number }

// ------------------------------------------------------------------------------------------------ a capture

/** A capture, volts at the input; the codes of a data file are told back from them ( each is a whole number ). */
class Record703 implements Frame {
    rate_hz = 0; triggerIndex = 0; triggered = false; inputs = 0; lines = 0;
    readonly peak = false;
    readonly boxcar = 1;
    readonly volts: (Float32Array | undefined)[] = [undefined, undefined];
    readonly step = [0, 0];
    readonly low = [0, 0];
    readonly high = [0, 0];
    logic?: Uint16Array;
    /** By input: the code of 0 V. */
    readonly zero = [0, 0];
    constructor(readonly sequence: number, readonly num: number, readonly den: number) { }

    capture(probe: (input: number) => number): Viewer.Capture {
        const capture = new Viewer.Capture(), most = Viewer.MAX_BLOCK_BYTES, start = -this.triggerIndex * this.den;
        capture.record = this.sequence >>> 0;
        capture.triggered = this.triggered;
        const blocks: Viewer.Block[] = [];
        for (let c = 0; c < 2; c++) {
            const v = this.volts[c];
            if (!v) continue;
            const k = 1 / this.step[c]!, zero = this.zero[c]!;
            for (let from = 0; from < v.length; from += most) {
                const n = Math.min(most, v.length - from), block = new Viewer.Block();
                block.tick_hz = this.num;
                block.period = this.den;
                block.start = start + from * this.den;
                block.format = Viewer.SampleFormat.S8;
                block.divisor = 1;
                block.slots_new(1)[0] = slot(c, Viewer.SlotKind.Value, this.step[c]! * 1e9, zero * 256, Math.round(probe(c) * 10));
                const codes = block.codes_new(n).array();
                for (let i = 0; i < n; i++) codes[i] = Math.round(v[from + i]! * k + zero); // two's complement
                blocks.push(block);
            }
        }
        const into = capture.blocks_new(blocks.length);
        for (let i = 0; i < blocks.length; i++) into[i] = blocks[i]!;
        if (this.logic && this.lines) capture.lines = packedLines(this.num, this.lines, this.logic, start, this.den);
        return capture;
    }
}

/** The Capture being filled with its Samples. */
interface Building {
    frame: Record703;
    first: number;
    count: number;
    /** By input: the scale the instrument told; the samples that came, -1 - none are expected. */
    scale: (ZT.ChannelScale | undefined)[];
    filled: number[];
    data: Float32Array[];
}

/** One Samples pack for all that come: its codes are taken in the handler, before the next one is read. */
class Codes extends Uint8List.RW {
    /** Takes `size` items without filling them: the receiver writes them all. */
    resize(size: number): this { this.ensureCapacity(size); this._size = size; return this; }
}
class Samples extends ZT.Samples {
    readonly list = new Codes(-1024);
    override codes_new(size: number): Uint8List.RW { return this.codes = this.list.resize(size); }
}
const SAMPLES = new Samples();
Viewer._Allocator.DEFAULT.new_ZT703S_Samples = () => SAMPLES;

// ------------------------------------------------------------------------------------------------ words

const MODELS = ["ZT703S", "ZT706S"], MCUS = ["STM32H7B0", "GD32H737"];
/** Why a command was not done, by its Outcome. */
const REFUSED = ["", "The instrument cannot do this now", "The instrument cannot do this", "Out of range"];
/** The commands whose Result is their whole reply. */
const DONE: Readonly<Record<number, string>> = { [ZT.Command.ResetStatistics]: "statistics", [ZT.Command.SaveCapture]: "save", [ZT.Command.DeleteCapture]: "delete" };
/** The commands that are answered with something else: their Result tells a refusal only. */
const ANSWERED: Readonly<Record<number, string>> = { [ZT.Command.ReadScreen]: "screen", [ZT.Command.ZeroScope]: "zero", [ZT.Command.ListCaptures]: "captures", [ZT.Command.ReadCapture]: "data" };
/** How a zeroing ended, by ZeroResult; undefined: well. */
const ZEROED: readonly (string | undefined)[] = [
    undefined, undefined, undefined, "The zero calibration was cancelled",
    "An input was not quiet: check the inputs and repeat the zero calibration", "The scope is not calibrated",
    "The zero calibration took too long", "The zero calibration could not be saved", "The zero calibration failed",
    "The zero calibration is done, but the capture did not start again", "A hardware zero is in force: choose the factory zero on the instrument first",
];
const ZEROES = ["factory", "software", "hardware"];
const FAULTS = ["", "Generator stopped: DAC underrun", "Generator stopped: DMA transfer error", "Generator off: frequency above this clock's DAC limit"];
/** The keys in the order of the protocol's Key, as they are printed. */
const KEYS = ["F1", "F2", "F3", "F4", "MENU", "Up", "Down", "Left", "Right", "MODE", "HOLD", "AUTO", "REL"];
/** How long a key is down, ms: a press; the long press of a key; that of AUTO and REL, which wait 2 s for it
    ( a held REL switches the instrument off ). */
const PRESS_MS = 100, LONG_MS = 1200, LONGER_MS = 2500;
const CAUSES = ["a fault", "an unexpected interrupt", "a failure at the start", "a stall", "a stack overflow"], IMAGES = ["recovery", "application"];
const hex = (v: number) => "0x" + (v >>> 0).toString(16).padStart(8, "0");

/** An image or a file that comes in parts, each at its place. */
class Parts {
    private all: Uint8Array | undefined;
    private got = 0;
    /** The whole of it once the last part is in; undefined until then. */
    add(list: Uint8List.RW | undefined, at: number, total: number): Uint8Array | undefined {
        const n = list?.size ?? 0;
        if (at === 0) { this.all = new Uint8Array(total); this.got = 0; }
        const all = this.all;
        if (!all || at !== this.got || at + n > all.length) { this.all = undefined; return undefined; }
        if (n) all.set(list!.array().subarray(0, n), at);
        this.got += n;
        if (this.got < all.length) return undefined;
        this.all = undefined;
        return all;
    }
}

/** MeterFunction of the instrument, in its order, as the viewer names them. */
const METER = [
    Viewer.MeterFunction.VoltsDC, Viewer.MeterFunction.VoltsAC, Viewer.MeterFunction.Resistance, Viewer.MeterFunction.Continuity,
    Viewer.MeterFunction.Diode, Viewer.MeterFunction.Capacitance, Viewer.MeterFunction.AmperesDC, Viewer.MeterFunction.AmperesAC,
    Viewer.MeterFunction.MilliVoltsDC, Viewer.MeterFunction.MilliVoltsAC, Viewer.MeterFunction.MilliAmperesDC,
    Viewer.MeterFunction.MilliAmperesAC, Viewer.MeterFunction.TemperatureC, Viewer.MeterFunction.Loop4to20mA,
];
/** Quantity of the instrument: Unknown, Voltage, Current, Resistance, Capacitance, Frequency, Temperature. */
const UNITS = [Viewer.Unit.None, Viewer.Unit.Volt, Viewer.Unit.Ampere, Viewer.Unit.Ohm, Viewer.Unit.Farad, Viewer.Unit.Hertz, Viewer.Unit.Celsius];

// ------------------------------------------------------------------------------------------------ the profile

/** The generator as the Info of the instrument says it is, that of a ZT703S until it has come. A ZT706S has a module
    that takes an amplitude alone, in steps of 0.1 V, from 1 Hz; a ZT703S on a GD32H737 has no DAC on its jack, which
    plays the PWM square alone. The duty shapes the square only, on every model. */
function generatorOf(info?: ZT.Info): GeneratorProfile {
    const base = { ...profileOf(C).generators[0]!, duty_shapes: ["Square"] }; // no offset, no table
    const dac = { ...base, offset: true, table: 1024, max_vpp: DAC_MV / 1000 };
    if (!info) return dac;
    if (info.square_only) return { ...base, waveforms: ["Square"], min_vpp: PWM_V, max_vpp: PWM_V };
    const table = info.arbitrary_max_points; // the module takes no more than 255: a longer period is refused
    return info.generator_levels ? { ...dac, table } : { ...base, min_hz: 1, step_v: 0.1, table };
}

// the counter reads each input apart
const profile703 = (): Profile => profileOf(C, { acquires: ["Sample"], generators: [generatorOf()], counterPerInput: true });

// ------------------------------------------------------------------------------------------------ the serial port

/** A serial port of the instrument waits to be asked for AdHoc: when it does not name the link by itself ( a
    gateway or a session already open does ), SYSTem:ADHoc is sent and the text up to its answer is skipped. */
function speakingAdHoc(port: Port, id: number): Port {
    return {
        async open(receive, gone) {
            let through = false, asked = false, head = "", timer: ReturnType<typeof setTimeout> | undefined;
            const take = (bytes: Uint8Array) => {
                if (through) return receive(bytes);
                if (!bytes.length) return;
                if (!asked && bytes[0] === id) { through = true; clearTimeout(timer); return receive(bytes); }
                for (let i = 0; i < bytes.length; i++) {
                    if (bytes[i] !== 10) { if (head.length < 256) head += String.fromCharCode(bytes[i]!); continue; }
                    const line = head.trim();
                    head = "";
                    if (!line.endsWith("ADHOC 1")) continue;
                    through = true;
                    clearTimeout(timer);
                    if (i + 1 < bytes.length) receive(bytes.subarray(i + 1));
                    return;
                }
            };
            const line = await port.open(take, gone);
            if (!through) timer = setTimeout(() => { asked = true; head = ""; line.send(new TextEncoder().encode("\nSYSTem:ADHoc\n")); }, 1000); // a gateway has named the link long before
            return { send: bytes => line.send(bytes), close: () => { clearTimeout(timer); return line.close(); } };
        },
    };
}

// ------------------------------------------------------------------------------------------------ the device

const devices = new WeakMap<object, Zt703s>();

class Zt703s extends LinkDevice<Link> implements Device {
    readonly profile = profile703();
    running: boolean | undefined;
    readonly stream_hz = 0;
    record: { rate_hz: number; length: number } | undefined;

    private settings: Settings | undefined;
    private info_: ZT.Info | undefined;
    private health: ZT.Health | undefined;
    private readonly channels: (number | undefined)[] = [undefined, undefined]; // Channel groups as told
    private horizontal = false;
    private triggerTold = false;
    private told = false;
    private wave: ZT.Generator | undefined;
    private actual_mhz = 0;
    private genWish: Partial<GeneratorState> = {};
    private points = 0; // of the custom waveform sent
    private meter: boolean | undefined;
    private readonly subs: { frames?: boolean; settings?: boolean; health?: boolean; meter?: boolean; counter?: boolean } = {};
    private readonly scales: Scale[][] = [[], []]; // by input, by range
    private readonly middle = [FLAT_V, FLAT_V];    // of the swing of an input, volts: the threshold of its line
    private sent = 0;                              // the trigger level as sent last, a code
    private readonly uncounted = [false, false];   // by input: off, as sent or told last
    private building: Building | undefined;
    private dirty = true;                          // the rooms in hand were emitted: the next capture takes new ones
    private logicViews = new WeakMap<ArrayBufferLike, Uint16Array>();
    // what else the instrument tells
    private panel = ZT.Panel.EMPTY_PACK;
    private panelWish = ZT.Panel.EMPTY_PACK;
    private shownScreen = ZT.Mode.EMPTY_PACK;
    private meterSettings = ZT.MeterSettings.EMPTY_PACK;
    private zeroing: ZT.Zeroing | undefined;
    private zeroStarted = false;      // the instrument took the zeroing asked here: its end is waited for
    private output: ZT.Output | undefined;
    private crash: ZT.Crash | undefined;
    private image = new Parts();
    private data = new Parts();

    constructor() { super(Link); }

    override connect(port: Port): Promise<void> { return super.connect(speakingAdHoc(port, new Link().id)); }

    protected opened(): void {
        devices.set(this.conn!, this);
        this.send("state", conn => Actor0.Start.send_GetState(conn));
        this.subscribe({ settings: true });
    }

    protected override closed(): void {
        this.atKeys.reset();
        this.running = this.record = this.info_ = this.health = this.wave = this.building = this.meter = undefined;
        this.channels.fill(undefined);
        this.uncounted.fill(false);
        this.horizontal = this.triggerTold = this.told = false;
        this.genWish = {};
        for (const key in this.subs) delete this.subs[key as keyof typeof this.subs];
        this.panel = this.panelWish = ZT.Panel.EMPTY_PACK;
        this.shownScreen = ZT.Mode.EMPTY_PACK;
        this.meterSettings = ZT.MeterSettings.EMPTY_PACK;
        this.zeroing = this.output = this.crash = undefined;
        this.zeroStarted = false;
    }

    // -------------------------------------------------------------------------------------------- what else it does

    /** Sends a command and gives its reply of `kind`; a Result that refuses it throws. */
    private async reply<T = void>(kind: string, make: (conn: Link) => boolean, ms?: number): Promise<T> {
        const got = await this.ask<T | Error>(kind, make, ms);
        if (got instanceof Error) throw got;
        return got;
    }

    private zero(zero: ZT.Zero): Promise<void> {
        this.zeroStarted = false;
        return this.reply("zero", conn => Actor0.Start.send_ZT703S_ZeroScope(ZT.ZeroScope.set.zero(zero), conn), 600_000);
    }

    /** The captures of the drive, the newest first; the list comes a few files at a time. */
    private async list(): Promise<{ files: InstrumentFile[]; free: number }> {
        const files: (InstrumentFile & { written: number })[] = [];
        for (;;) {
            const skip = files.length;
            const told = await this.reply<ZT.Captures>("captures", conn => Actor0.Start.send_ZT703S_ListCaptures(ZT.ListCaptures.set.skip(skip), conn));
            const n = told.files?.length ?? 0;
            for (let i = 0; i < n; i++) {
                const entry = told.filesˑ(i);
                files.push({ id: entry.name!, name: entry.name!, bytes: entry.bytes, written: entry.written });
            }
            if (!n || files.length >= told.total) return { files: files.sort((a, b) => b.written - a.written), free: told.free_bytes };
        }
    }

    private change(wish: (p: ZT.Panel) => ZT.Panel): void {
        this.panel = wish(this.panel);
        this.panelWish = wish(this.panelWish);
        this.send("panel", conn => {
            if (!Actor0.Start.send_ZT703S_Panel(this.panelWish, conn)) return false;
            this.panelWish = ZT.Panel.EMPTY_PACK;
            return true;
        });
    }

    /** A group of the multimeter with one field: a `kind` of its own for each, so that none takes the place of another. */
    private meterSet(kind: string, group: ZT.MeterSettings): void {
        this.send(kind, conn => Actor0.Start.send_ZT703S_MeterSettings(group, conn));
    }

    private panelSettings(): Setting[] {
        const p = this.panel, has = ZT.Panel.hasValue, get = ZT.Panel.get, set = ZT.Panel.set;
        const m = this.meterSettings, meterHas = ZT.MeterSettings.hasValue, meter = ZT.MeterSettings.get, to = ZT.MeterSettings.set, none = ZT.MeterSettings.EMPTY_PACK;
        const shown = this.shownScreen;
        return [
            {
                name: "Screen view", options: ["Oscilloscope", "Multimeter", "Generator"], value: ZT.Mode.hasValue.screen(shown) ? ZT.Mode.get.screen(shown) : undefined,
                set: v => this.send("screen view", conn => Actor0.Start.send_ZT703S_Mode(ZT.Mode.set.screen(ZT.Mode.EMPTY_PACK, v as ZT.InstrumentMode), conn)),
            },
            { name: "Brightness", min: 10, max: 100, unit: " %", value: has.brightness(p) ? get.brightness(p) : undefined, set: v => this.change(w => set.brightness(w, v)) },
            { name: "Backlight timeout", options: ["Never", "30 s", "1 min", "2 min", "5 min", "10 min", "30 min"], value: has.backlight_off(p) ? get.backlight_off(p) : undefined, set: v => this.change(w => set.backlight_off(w, v as ZT.BacklightOff)) },
            { name: "Idle backlight", options: ["Off", "5 %", "10 %", "15 %", "20 %", "25 %"], value: has.idle_level(p) ? get.idle_level(p) : undefined, set: v => this.change(w => set.idle_level(w, v as ZT.IdleLevel)) },
            { name: "Auto power off", options: ["Never", "15 min", "30 min", "60 min"], value: has.power_off(p) ? get.power_off(p) : undefined, set: v => this.change(w => set.power_off(w, v as ZT.PowerOff)) },
            { name: "Wake on measurement", options: ["Off", "Multimeter", "Oscilloscope", "Both"], value: has.wake(p) ? get.wake(p) : undefined, set: v => this.change(w => set.wake(w, v as ZT.Wake)) },
            { name: "Multimeter hold", toggle: true, value: meterHas.hold(m) ? +meter.hold(m) : undefined, set: v => this.meterSet("hold", to.hold(none, !!v)) },
            { name: "Multimeter relative", toggle: true, value: meterHas.relative(m) ? +meter.relative(m) : undefined, set: v => this.meterSet("relative", to.relative(none, !!v)) },
            { name: "Thermocouple", options: ["B", "E", "J", "K", "N", "R", "S", "T"], value: meterHas.thermocouple(m) ? meter.thermocouple(m) : undefined, set: v => this.meterSet("thermocouple", to.thermocouple(none, v as ZT.Thermocouple)) },
            { name: "Cold junction", options: ["Manual", "At start", "Continuously"], value: meterHas.junction_source(m) ? meter.junction_source(m) : undefined, set: v => this.meterSet("junction", to.junction_source(none, v as ZT.JunctionSource)) },
            { name: "Cold junction temperature", min: -50, max: 100, unit: " °C", value: meterHas.junction_deci_c(m) ? Math.round(meter.junction_deci_c(m) / 10) : undefined, set: v => this.meterSet("junction temperature", to.junction_deci_c(none, v * 10)) },
            { name: "Fahrenheit on the instrument", toggle: true, value: meterHas.fahrenheit(m) ? +meter.fahrenheit(m) : undefined, set: v => this.meterSet("fahrenheit", to.fahrenheit(none, !!v)) },
        ];
    }

    private reportText(): string {
        const out = this.info(), c = this.crash;
        if (this.output) out.push(`generator faults since power-on: ${this.output.faults}`);
        if (c) out.push(`an earlier run ended by ${CAUSES[c.cause] ?? c.cause} in the ${IMAGES[c.image] ?? c.image} image`,
            `pc=${hex(c.pc)} lr=${hex(c.lr)} cfsr=${hex(c.cfsr)} hfsr=${hex(c.hfsr)} detail=${hex(c.detail)}`);
        else out.push("no record of a crash");
        return out.join("\n");
    }

    readonly service: Service = {
        keys: {
            names: KEYS, long: true,
            press: (key, long) => {
                const ms = !long ? PRESS_MS : key === ZT.Key.AutoRange || key === ZT.Key.Relative ? LONGER_MS : LONG_MS;
                this.send("key", conn => Actor0.Start.send_ZT703S_PressKey(ZT.PressKey.New.of(key as ZT.Key, ms), conn));
            },
        },
        screen: async () => {
            this.image = new Parts();
            return { file: await this.reply<Uint8Array>("screen", conn => Actor0.Start.send_ReadScreen(conn), 60_000), type: "image/bmp" };
        },
        files: {
            list: () => this.list(),
            read: file => {
                const pack = new ZT.ReadCapture();
                pack.name = file.id;
                this.data = new Parts();
                return this.reply<Uint8Array>("data", conn => Actor0.Start.send_ZT703S_ReadCapture(pack, conn), 600_000);
            },
            remove: file => {
                const pack = new ZT.DeleteCapture();
                pack.name = file.id;
                return this.reply("delete", conn => Actor0.Start.send_ZT703S_DeleteCapture(pack, conn), 20_000);
            },
            save: [{ name: "Capture", run: () => this.reply("save", conn => Actor0.Start.send_SaveCapture(conn), 120_000) }],
        },
        actions: [
            { name: "Zero calibration", hold: true, note: "Disconnect both scope inputs before a zero calibration.", run: () => this.zero(ZT.Zero.Software) },
            { name: "Hardware zero calibration", hold: true, note: "Ground both scope inputs before a hardware zero calibration.", run: () => this.zero(ZT.Zero.Hardware) },
            { name: "Cancel the zero calibration", run: () => this.send("cancel zero", conn => Actor0.Start.send_ZT703S_CancelZero(conn)) },
            { name: "Reset statistics", run: () => this.reply("statistics", conn => Actor0.Start.send_ResetStatistics(conn)) },
            // the instrument has no command for it: a long press of REL switches it off
            { name: "Power off", hold: true, run: () => this.send("off", conn => Actor0.Start.send_ZT703S_PressKey(ZT.PressKey.New.of(ZT.Key.Relative, LONGER_MS), conn)) },
        ],
        settings: () => this.panelSettings(),
        report: async () => this.reportText(),
    };

    // -------------------------------------------------------------------------------------------- the panel

    /** What the keys of the instrument change. */
    private readonly atKeys = new Follow(told => this.emit("panel", told), (told, code) => this.levelTold(told, code));

    push(s: Settings, running: boolean): void {
        this.settings = s;
        this.send("logic", conn => {
            const set = ZT.Logic.set;
            return Actor0.Start.send_ZT703S_Logic(set.ch2(set.ch1(ZT.Logic.EMPTY_PACK, false), false), conn); // the lines are made here
        });
        for (let c = 0; c < 2; c++) this.sendChannel(s, c);
        this.sendHorizontal(s);
        this.sendTrigger(s);
        this.run(s, running);
    }

    /** The instrument has keys of its own: what it has is kept. */
    adopt(s: Settings): void {
        this.settings = s;
        this.atKeys.adopt();
    }

    time(s: Settings): void {
        this.settings = s;
        for (let c = 0; c < 2; c++) this.sendChannel(s, c);
        this.sendHorizontal(s);
        this.sendTrigger(s);
    }

    channel(s: Settings, input: number): void {
        this.settings = s;
        this.sendChannel(s, input);
        if (input === this.watched(s)) this.sendTrigger(s); // the level is a code of its channel
    }

    trigger(s: Settings, o: { running?: boolean; mode?: boolean }): void {
        this.settings = s;
        this.sendTrigger(s);
        if (o.running === false) this.run(s, false);
        else if (o.running || o.mode) this.run(s, true);
    }

    private sendChannel(s: Settings, c: number): void {
        const own = s.channel[c]!;
        this.counted(c, ((s.inputs | s.lines) >>> c & 1) !== 0);
        this.send("channel" + c, conn => {
            const set = ZT.Channel.set;
            let p = set.channel(ZT.Channel.EMPTY_PACK, c as ZT.ChannelId);
            p = set.enabled(p, ((s.inputs | s.lines) >>> c & 1) !== 0);
            p = set.volts_div(p, this.rangeOf(s, c) as ZT.VoltsDiv);
            p = set.position(p, positionOf(own.offset));
            p = set.coupling(p, this.profile.couplings[own.coupling] === "AC" ? Viewer.CouplingDcAc.AC : Viewer.CouplingDcAc.DC);
            p = set.probe_numerator(p, this.profile.probes[own.probe] ?? 1);
            p = set.probe_denominator(p, 1);
            this.atKeys.sent("on" + c, ((s.inputs | s.lines) >>> c & 1) !== 0);
            this.atKeys.sent("volts" + c, this.rangeOf(s, c));
            this.atKeys.sent("offset" + c, positionOf(own.offset));
            this.atKeys.sent("coupling" + c, this.profile.couplings[own.coupling] === "AC" ? Viewer.CouplingDcAc.AC : Viewer.CouplingDcAc.DC);
            this.atKeys.sent("probe" + c, this.profile.probes[own.probe] ?? 1);
            return Actor0.Start.send_ZT703S_Channel(p, conn);
        });
    }

    private sendHorizontal(s: Settings): void {
        this.atKeys.sent("timeDiv", TIMES.indexOf(this.profile.tdiv_ns[s.timeDiv]! * 1000));
        this.send("horizontal", conn => Actor0.Start.send_ZT703S_Horizontal(
            ZT.Horizontal.set.time_div(ZT.Horizontal.EMPTY_PACK, TIMES.indexOf(this.profile.tdiv_ns[s.timeDiv]! * 1000) as ZT.TimeDiv), conn));
    }

    private sendTrigger(s: Settings): void {
        this.send("trigger", conn => {
            const t = new ZT.Trigger(), code = this.levelCode(s);
            t.channel = this.watched(s) as ZT.ChannelId;
            t.edge = s.edge as Viewer.Edge;
            t.mode = s.triggerMode as Viewer.BasicTriggerMode;
            t.level = code;
            t.position = clamp(Math.round(s.position * 1000 / COLUMNS), 0, 1000);
            t.tYpe = s.triggerType as ZT.TriggerType;
            this.atKeys.sent("source", t.channel);
            this.atKeys.sent("edge", t.edge);
            this.atKeys.sent("mode", t.mode);
            this.atKeys.sent("type", t.tYpe);
            this.atKeys.sent("level", code);
            this.atKeys.sent("position", t.position);
            if (!Actor0.Start.send_ZT703S_Trigger(t, conn)) return false;
            this.sent = code;
            return true;
        });
    }

    private run(s: Settings, running: boolean): void {
        this.send("run", conn => !running ? Actor0.Start.send_Stop(conn)
            : this.profile.trigger_modes[s.triggerMode] === "Single" ? Actor0.Start.send_ZT703S_Single(conn)
                : Actor0.Start.send_ZT703S_Run(conn));
    }

    private watched(s: Settings): number { return s.digital ? s.logicBit : s.source; }
    private rangeOf(s: Settings, c: number): number {
        return RANGES.indexOf(this.profile.vdiv_mv[s.channel[c]!.voltsDiv]! * 1000);
    }

    /** Volts of a code and the code of 0 V of an input as its settings stand: the nominal ones, set right by what
        captures of that range have shown. */
    private scaleOf(s: Settings, c: number): { vpc: number; zero: number } {
        const range = this.rangeOf(s, c), known = this.scales[c]![range];
        return { vpc: nominalVpc(range) * (known?.k ?? 1), zero: nominalZero(positionOf(s.channel[c]!.offset)) + (known?.dz ?? 0) };
    }

    private levelCode(s: Settings): number {
        const c = this.watched(s), { vpc, zero } = this.scaleOf(s, c);
        return clamp(Math.round(zero + (s.digital ? s.channel[c]?.threshold ?? this.middle[c]! : s.level) / vpc), -128, 127);
    }

    levelSpan(s: Settings): [number, number] {
        const { vpc, zero } = this.scaleOf(s, this.watched(s));
        return [(-128 - zero) * vpc, (127 - zero) * vpc];
    }

    follow(): void { } // the instrument's noise reject has no level of its own

    forceTrigger(): void { this.send("force", conn => Actor0.Start.send_Force(conn)); }

    // -------------------------------------------------------------------------------------------- what comes

    subscribe(want: { frames?: boolean; stream_hz?: number; stream_8_bit?: boolean; settings?: boolean }): void {
        if (want.frames !== undefined) this.subs.frames = want.frames;
        if (want.settings !== undefined) this.subs.settings = this.subs.health = this.subs.counter = want.settings;
        this.sendSubscription();
    }

    private sendSubscription(): void {
        this.send("subscription", conn => {
            const p = new ZT.Subscription(), w = this.subs;
            if (w.frames !== undefined) p.frames = w.frames;
            if (w.settings !== undefined) p.settings = w.settings;
            if (w.health !== undefined) p.health = w.health;
            if (w.meter !== undefined) p.meter = w.meter;
            if (w.counter !== undefined) p.counter = w.counter;
            return Actor0.Start.send_ZT703S_Subscription(p, conn);
        });
    }

    streamRates(): { hz: number; eight: boolean }[] { return []; }

    onCapture(p: ZT.Capture, sequence: number): void {
        const s = this.settings;
        if (this.dirty) { this.rooms.next(); this.dirty = false; }
        const num = p.sample_rate_numerator, den = p.sample_rate_denominator || 1, count = p.sample_count;
        const frame = new Record703(sequence, num, den);
        frame.rate_hz = num / den;
        frame.triggerIndex = p.trigger_index - p.first_sample;
        frame.triggered = p.triggered;
        const b: Building = { frame, first: p.first_sample, count, scale: [p.ch1, p.ch2], filled: [-1, -1], data: [] };
        for (let c = 0; c < 2; c++) if (b.scale[c]) { b.filled[c] = 0; b.data[c] = this.rooms.of(c, count); }
        this.building = b;
        this.record = { rate_hz: frame.rate_hz, length: p.samples };
        if (!count || !(p.ch1 || p.ch2)) this.complete(s);
    }

    onSamples(p: ZT.Samples, sequence: number, c: number, index: number): void {
        const b = this.building, list = p.codes;
        p.codes = undefined; // one pack for all: a receiver leaves an absent field as it was
        if (!b || !list || sequence !== b.frame.sequence || b.filled[c]! < 0) return;
        const scale = b.scale[c]!, at = index - b.first, n = list.size, into = b.data[c]!, raw = list.array();
        if (scale.threshold === undefined) {
            if (at !== b.filled[c] || at + n > b.count) { this.building = undefined; return; } // torn: the next one comes
            const vpc = scale.volts_per_code, zero = scale.zero_code;
            for (let i = 0; i < n; i++) into[at + i] = ((raw[i]! << 24 >> 24) - zero) * vpc;
            b.filled[c]! += n;
        } else {
            // a line of the instrument's own: eight points a byte, a window cut at whole bytes
            const to = Math.min(at + 8 * n, b.count);
            if (at > b.filled[c]! || to <= b.filled[c]!) { this.building = undefined; return; }
            for (let i = Math.max(at, 0); i < to; i++) into[i] = raw[i - at >> 3]! >> (i - at & 7) & 1;
            b.filled[c] = to;
        }
        if ((b.filled[0]! < 0 || b.filled[0] === b.count) && (b.filled[1]! < 0 || b.filled[1] === b.count)) this.complete(this.settings);
    }

    private complete(s: Settings | undefined): void {
        const b = this.building!, f = b.frame, n = b.count;
        this.building = undefined;
        this.dirty = true;
        const taken = s?.inputs ?? 3, lines = s?.lines ?? 0;
        let logic: Uint16Array | undefined;
        if (lines) {
            const room = this.rooms.of(2, n + 1 >> 1);
            let view = this.logicViews.get(room.buffer);
            if (!view || view.length !== n) this.logicViews.set(room.buffer, view = new Uint16Array(room.buffer, 0, n));
            logic = view.fill(0);
        }
        for (let c = 0; c < 2; c++) {
            const scale = b.scale[c], v = b.data[c];
            if (!scale || !v) continue;
            const vpc = scale.volts_per_code, zero = scale.zero_code, own = scale.threshold !== undefined;
            f.step[c] = vpc;
            f.zero[c] = zero;
            f.low[c] = (-128 - zero) * vpc;
            f.high[c] = (127 - zero) * vpc;
            let threshold = 0.5, hysteresis = 0;
            if (!own && n) {
                let min = v[0]!, max = min;
                for (let i = 1; i < n; i++) { const x = v[i]!; if (x < min) min = x; else if (x > max) max = x; }
                const flat = max - min < FLAT * vpc;
                threshold = this.middle[c] = s?.channel[c]?.threshold ?? (flat ? FLAT_V : (min + max) / 2);
                hysteresis = HYSTERESIS * vpc;
                const range = RANGES.indexOf(scale.millivolts_per_div * 1000);
                if (range >= 0) this.scales[c]![range] = { k: vpc / nominalVpc(range), dz: zero - nominalZero(scale.position) };
            }
            if (logic && lines >>> c & 1) {
                const up = threshold + hysteresis, down = threshold - hysteresis, bit = 1 << c;
                let high = v[0]! > threshold;
                for (let i = 0; i < n; i++) {
                    const x = v[i]!;
                    if (high ? x < down : x > up) high = !high;
                    if (high) logic[i]! |= bit;
                }
                f.lines |= bit;
            }
            if (!own && taken >>> c & 1) { f.volts[c] = v; f.inputs |= 1 << c; }
        }
        if (f.lines) f.logic = logic;
        this.emit("frame", f);
        if (s) this.relevel(s, b);
    }

    /** The level stands at its volts when the scale of its channel turns out to differ from what it was sent by. */
    private relevel(s: Settings, b: Building): void {
        const c = this.watched(s), scale = b.scale[c];
        if (!scale || scale.position !== positionOf(s.channel[c]!.offset) || scale.millivolts_per_div !== this.profile.vdiv_mv[s.channel[c]!.voltsDiv]) return;
        if (!this.atKeys.guest && Math.abs(this.levelCode(s) - this.sent) > (s.digital ? 4 : 0)) this.sendTrigger(s);
    }

    onInfo(p: ZT.Info): void {
        this.info_ = p;
        (this.profile.generators as GeneratorProfile[])[0] = generatorOf(p); // the page makes its controls anew
        this.check();
        this.emit("state");
    }
    onState(p: ZT.State): void {
        const running = ZT.State.get.running(p);
        if (running === this.running) return;
        this.running = running;
        this.emit("state");
    }
    onChannel(p: ZT.Channel): void {
        const has = ZT.Channel.hasValue, get = ZT.Channel.get, i = get.channel(p) as number;
        this.channels[i] = p;
        if (has.enabled(p)) {
            const v = !!get.enabled(p);
            this.counted(i, v);
            this.atKeys.has("on" + i, v, t => takenTo(t, i, v));
        }
        if (has.volts_div(p)) {
            const v = get.volts_div(p) as number, place = this.profile.vdiv_mv.indexOf(RANGES[v]! / 1000);
            this.atKeys.has("volts" + i, v, t => { if (place >= 0) channelTo(t, i, { voltsDiv: place }); });
        }
        if (has.position(p)) {
            const v = get.position(p)!;
            this.atKeys.has("offset" + i, v, t => channelTo(t, i, { offset: Math.round((POSITION_CENTRE - v) * UNITS_PER_DIV / LINES_PER_DIV) }));
        }
        if (has.coupling(p)) {
            const v = get.coupling(p) as number, place = this.profile.couplings.indexOf(v === Viewer.CouplingDcAc.AC ? "AC" : "DC");
            this.atKeys.has("coupling" + i, v, t => { if (place >= 0) channelTo(t, i, { coupling: place }); });
        }
        if (has.probe_numerator(p)) {
            const v = get.probe_numerator(p)!, place = this.profile.probes.indexOf(v);
            this.atKeys.has("probe" + i, v, t => { if (place >= 0) channelTo(t, i, { probe: place }); });
        }
        this.check();
    }
    onHorizontal(p: ZT.Horizontal): void {
        if (ZT.Horizontal.hasValue.time_div(p)) {
            const v = ZT.Horizontal.get.time_div(p) as number, place = this.profile.tdiv_ns.indexOf(TIMES[v]! / 1000);
            this.atKeys.has("timeDiv", v, t => { if (place >= 0) timeTo(t, { timeDiv: place }); });
        }
        this.horizontal = true;
        this.check();
    }
    onTrigger(p: ZT.Trigger): void {
        if (p.channel_hasValue) {
            const v = p.channel as number; // a source chosen at the instrument is an analog input
            this.atKeys.has("source", v, t => triggerTo(t, { source: v, digital: false }));
        }
        if (p.edge_hasValue) {
            const v = p.edge as number;
            this.atKeys.has("edge", v, t => triggerTo(t, { edge: v }));
        }
        if (p.mode_hasValue) {
            const v = p.mode as number;
            this.atKeys.has("mode", v, t => triggerTo(t, { triggerMode: v }));
        }
        if (p.tYpe_hasValue) {
            const v = p.tYpe as number;
            this.atKeys.has("type", v, t => triggerTo(t, { triggerType: v }));
        }
        if (p.level !== undefined) {
            const v = p.level;
            this.atKeys.has("level", v, t => this.levelTold(t, v));
        }
        if (p.position !== undefined) {
            const v = p.position;
            this.atKeys.has("position", v, t => timeTo(t, { position: clamp(Math.round(v * COLUMNS / 1000), 0, COLUMNS - 1) }));
        }
        this.triggerTold = true;
        this.check();
    }

    private levelTold(t: Told, code: number): void {
        if (!this.settings) return;
        const s = overlaid(this.settings, t);
        if (s.digital) return; // the level is the threshold of the line then
        const { vpc, zero } = this.scaleOf(s, this.watched(s));
        triggerTo(t, { level: (code - zero) * vpc });
    }

    private check(): void {
        if (this.told || !this.info_ || this.channels[0] === undefined || this.channels[1] === undefined || !this.horizontal || !this.triggerTold) return;
        this.told = true;
        this.subs.counter = true;
        this.sendSubscription();
        this.emit("ready");
    }

    onHealth(p: ZT.Health): void {
        this.health = p;
        const get = ZT.Health.get, set = Viewer.Health.set;
        let health = set.battery_mv(Viewer.Health.EMPTY_PACK, get.battery_mv(p));
        health = set.battery_percent(health, get.battery_percent(p));
        health = set.charging(health, get.external_power(p) && !get.full(p));
        this.emit("health", health);
    }

    onReading(p: ZT.MeterReading): void {
        const r = new Viewer.MeterReading();
        r.measures = METER[p.meter_function] ?? Viewer.MeterFunction.Auto;
        r.unit = UNITS[p.quantity] ?? Viewer.Unit.None;
        r.value = p.value;
        r.overload = p.status === ZT.Status.Overload;
        r.hold = p.hold;
        this.emit("meter", r);
    }

    /** The instrument counts the inputs that are on and says nothing of one that is off: its line would keep the last
        frequency. */
    private counted(input: number, on: boolean): void {
        this.uncounted[input] = !on;
        if (on) return;
        const none = new Viewer.CounterReading();
        none.channel = input;
        none.hertz = 0;
        this.emit("counter", none);
    }

    onCounter(p: ZT.CounterReading): void {
        if (this.uncounted[p.channel]) return; // it was on its way when the input went off
        const r = new Viewer.CounterReading();
        r.channel = p.channel;
        r.hertz = p.hertz ?? 0; // 0: no signal
        r.edges = p.edges;
        r.gate_us = p.gate_us;
        this.emit("counter", r);
    }

    onResult(p: ZT.Result): void {
        const command = ZT.Result.get.command(p), outcome = ZT.Result.get.outcome(p);
        if (outcome) {
            const why = REFUSED[outcome]!, kind = DONE[command] ?? ANSWERED[command];
            if (!kind || !this.answer(kind, new Error(why))) this.emit("problem", why);
        } else if (command === ZT.Command.ZeroScope) this.zeroStarted = true; // Zeroing tells how it goes
        else if (DONE[command]) this.answer(DONE[command]);
    }

    onZeroing(p: ZT.Zeroing): void {
        this.zeroing = p;
        const result = ZT.Zeroing.get.result(p);
        if (this.zeroStarted && result !== ZT.ZeroResult.Running) {
            this.zeroStarted = false;
            const why = ZEROED[result];
            this.answer("zero", why === undefined ? undefined : new Error(why));
        }
        this.emit("state");
    }

    onImage(p: ZT.ScreenImage, offset: number, total: number): void {
        const whole = this.image.add(p.bytes, offset, total);
        if (whole) this.answer("screen", whole);
    }

    onData(p: ZT.CaptureData, offset: number, total: number): void {
        const whole = this.data.add(p.bytes, offset, total);
        if (whole) this.answer("data", whole);
    }

    onCaptures(p: ZT.Captures): void { this.answer("captures", p); }

    onPanel(p: ZT.Panel): void {
        this.panel = p;
        this.emit("state");
    }

    onMode(p: ZT.Mode): void {
        this.shownScreen = p;
        this.emit("state");
    }

    onMeterSettings(p: ZT.MeterSettings): void {
        this.meterSettings = p;
        this.emit("state");
    }

    onOutput(p: ZT.Output): void {
        const before = this.output?.faults;
        this.output = p;
        if (before !== undefined && p.faults > before && FAULTS[p.fault]) this.emit("problem", FAULTS[p.fault]!);
        this.emit("state");
    }

    onCrash(p: ZT.Crash): void { this.crash = p; }

    // -------------------------------------------------------------------------------------------- generator, meter

    onGenerator(p: ZT.Generator, actual_mhz: number): void {
        this.wave = p;
        this.actual_mhz = actual_mhz;
        this.emit("state");
    }

    generator(output: number): GeneratorState | undefined {
        const g = this.wave;
        if (output !== 0 || !g) return undefined;
        const hz = (g.frequency_millihertz ?? 0) / 1000, shape = g.shape ?? 0;
        const waves = this.profile.generators[0]!.waveforms; // what the jack plays, maybe not all the shapes
        let amplitude_v: number, offset_v = 0;
        if (this.info_?.generator_levels === false) amplitude_v = (g.amplitude_mv ?? 0) / 1000;
        else if (this.info_?.square_only || shape === ZT.Shape.Square && g.level === ZT.OutputLevel.Dedicated && g.square_drive === ZT.SquareDrive.Pwm) {
            amplitude_v = PWM_V; offset_v = PWM_V / 2;
        } else {
            // the codes of a level, as the firmware has them
            const custom = g.level === ZT.OutputLevel.Custom;
            const min = custom ? g.minimum_code ?? 0 : g.level === ZT.OutputLevel.Dedicated && shape === ZT.Shape.Sine && hz >= 1000 ? 600 : 0;
            const max = custom ? g.maximum_code ?? 4095
                : g.level === ZT.OutputLevel.Low ? shape === ZT.Shape.Sine ? 1600 : 1500 : min === 600 ? 3600 : 4000;
            const volts = (g.dac_scale_mv || DAC_MV) / 1000 / 4095;
            amplitude_v = (max - min) * volts;
            offset_v = (max + min) / 2 * volts;
        }
        return {
            // a fault stops the output while the generator stays switched on
            on: (g.enabled ?? false) && !(this.output?.fault && !this.output.running),
            waveform: Math.max(0, waves.indexOf(SHAPES[shape]!)), frequency_hz: hz, actual_hz: this.actual_mhz / 1000,
            amplitude_v, offset_v, duty: (g.duty_permille ?? 500) / 1000,
        };
    }

    setGenerator(output: number, want: Partial<GeneratorState>): void {
        if (output !== 0) return;
        Object.assign(this.genWish, want);
        this.send("generator", conn => {
            const w = this.genWish, now = this.generator(0), g = new ZT.Generator();
            const asked = w.waveform === undefined ? undefined : SHAPES.indexOf(this.profile.generators[0]!.waveforms[w.waveform]!);
            const shape = asked ?? this.wave?.shape ?? 0, hz = w.frequency_hz ?? now?.frequency_hz ?? 0;
            if (w.on !== undefined) g.enabled = w.on;
            if (asked !== undefined) g.shape = asked as ZT.Shape;
            if (w.frequency_hz !== undefined) g.frequency_millihertz = Math.round(w.frequency_hz * 1000);
            if (w.duty !== undefined) g.duty_permille = clamp(Math.round(w.duty * 1000), 0, 1000);
            let custom = this.wave?.level === ZT.OutputLevel.Custom;
            // the PWM square swings as it does: a level would ask for the DAC, and the whole change would be refused
            if (!this.info_?.square_only && (w.amplitude_v !== undefined || w.offset_v !== undefined)) {
                const amplitude = w.amplitude_v ?? now?.amplitude_v ?? 1;
                if (this.info_?.generator_levels === false) g.amplitude_mv = clamp(Math.round(amplitude * 1000), 0, 5000);
                else {
                    const full = (this.wave?.dac_scale_mv || DAC_MV) / 1000, half = Math.min(amplitude, full) / 2;
                    const middle = clamp(w.offset_v ?? now?.offset_v ?? half, half, full - half); // the output is 0 .. full
                    g.level = ZT.OutputLevel.Custom;
                    g.minimum_code = clamp(Math.round((middle - half) / full * 4095), 0, 4095);
                    g.maximum_code = clamp(Math.round((middle + half) / full * 4095), 0, 4095);
                    custom = true;
                }
            }
            // a fast square is played by the dedicated drive alone
            if (shape === ZT.Shape.Square && hz > CODE_SQUARE_HZ && this.info_?.generator_levels !== false && (custom || this.wave?.level !== ZT.OutputLevel.Dedicated))
                g.level = ZT.OutputLevel.Dedicated;
            if (shape === ZT.Shape.Arbitrary && this.points && hz && (w.frequency_hz !== undefined || w.waveform !== undefined))
                g.arbitrary_rate_hz = Math.round(hz * this.points);
            if (!Actor0.Start.send_ZT703S_Generator(g, 0, conn)) return false;
            this.genWish = {};
            return true;
        });
    }

    setTable(output: number, values: ArrayLike<number>): void {
        const n = Math.min(values.length, this.profile.generators[0]!.table);
        if (output !== 0 || !n) return;
        const table = new ZT.ArbitraryTable(), points = table.points_new(n);
        for (let i = 0; i < n; i++) points.set1(i, clamp(Math.round(values[i * values.length / n | 0]! * 4095), 0, 4095));
        this.points = n;
        this.send("table", conn => Actor0.Start.send_ZT703S_ArbitraryTable(table, conn));
        const g = this.generator(0);
        if (g && this.wave!.shape === ZT.Shape.Arbitrary) this.setGenerator(0, { frequency_hz: g.frequency_hz }); // the sample rate of the new length
    }

    setMeter(want: { on?: boolean; measures?: string; range?: number }): void {
        const fn = want.measures === undefined ? -1 : FUNCTIONS.indexOf(want.measures);
        if (want.on !== undefined) {
            this.meter = this.subs.meter = want.on;
            this.sendSubscription();
            // the meter beside the scope, not in its place
            if (want.on) this.send("mode", conn => Actor0.Start.send_ZT703S_Mode(ZT.Mode.set.parallel(ZT.Mode.EMPTY_PACK, true), conn));
        }
        if (fn >= 0) this.send("function", conn => Actor0.Start.send_ZT703S_MeterSettings(
            ZT.MeterSettings.set.meter_function(ZT.MeterSettings.EMPTY_PACK, fn as ZT.MeterFunction), conn));
        const range = want.range;
        if (range !== undefined) this.send("range", conn => Actor0.Start.send_ZT703S_MeterSettings(
            range ? ZT.MeterSettings.set.range_index(ZT.MeterSettings.EMPTY_PACK, range - 1)
                : ZT.MeterSettings.set.auto_range(ZT.MeterSettings.EMPTY_PACK, true), conn));
    }

    get serial(): string | undefined { return this.info_?.serial; }
    get firmware(): string | undefined { return this.info_?.version; }

    info(): string[] {
        const i = this.info_, out: string[] = [];
        if (i) out.push(`${MODELS[i.model] ?? "ZT"} · ${MCUS[i.mcu] ?? ""}`, `firmware ${i.version ?? "?"}`, `S/N ${i.serial ?? "?"}`);
        if (this.health) out.push(`battery ${ZT.Health.get.battery_percent(this.health)} %`);
        const z = this.zeroing;
        if (z) out.push(ZT.Zeroing.get.result(z) === ZT.ZeroResult.Running ? `zero calibration ${ZT.Zeroing.get.percent(z)} %`
            : `${ZEROES[ZT.Zeroing.get.in_force(z)] ?? "?"} zero`);
        return out;
    }
}

const on = Actor0.Start.OnReceived;
on.ZT703S_Info.handlers.subscribe((p, conn) => devices.get(conn)?.onInfo(p));
on.ZT703S_State.handlers.subscribe((p, conn) => devices.get(conn)?.onState(p));
on.ZT703S_Health.handlers.subscribe((p, conn) => devices.get(conn)?.onHealth(p));
on.ZT703S_Channel.handlers.subscribe((p, conn) => devices.get(conn)?.onChannel(p));
on.ZT703S_Horizontal.handlers.subscribe((p, conn) => devices.get(conn)?.onHorizontal(p));
on.ZT703S_Trigger.handlers.subscribe((p, conn) => devices.get(conn)?.onTrigger(p));
on.ZT703S_Capture.handlers.subscribe((p, n, conn) => devices.get(conn)?.onCapture(p, n.capture_sequence));
on.ZT703S_Samples.handlers.subscribe((p, n, at, conn) => devices.get(conn)?.onSamples(p, n.capture_sequence, at.channel, at.chunk_first_index));
on.ZT703S_MeterReading.handlers.subscribe((p, conn) => devices.get(conn)?.onReading(p));
on.ZT703S_CounterReading.handlers.subscribe((p, conn) => devices.get(conn)?.onCounter(p));
on.ZT703S_Generator.handlers.subscribe((p, at, conn) => devices.get(conn)?.onGenerator(p, at.actual_mhz));
on.ZT703S_Result.handlers.subscribe((p, conn) => devices.get(conn)?.onResult(p));
on.ZT703S_Zeroing.handlers.subscribe((p, conn) => devices.get(conn)?.onZeroing(p));
on.ZT703S_ScreenImage.handlers.subscribe((p, at, conn) => devices.get(conn)?.onImage(p, at.offset, at.total));
on.ZT703S_CaptureData.handlers.subscribe((p, at, conn) => devices.get(conn)?.onData(p, at.file_offset, at.file_bytes));
on.ZT703S_Captures.handlers.subscribe((p, conn) => devices.get(conn)?.onCaptures(p));
on.ZT703S_Panel.handlers.subscribe((p, conn) => devices.get(conn)?.onPanel(p));
on.ZT703S_Mode.handlers.subscribe((p, conn) => devices.get(conn)?.onMode(p));
on.ZT703S_MeterSettings.handlers.subscribe((p, conn) => devices.get(conn)?.onMeterSettings(p));
on.ZT703S_Output.handlers.subscribe((p, conn) => devices.get(conn)?.onOutput(p));
on.ZT703S_Crash.handlers.subscribe((p, conn) => devices.get(conn)?.onCrash(p));

export const driver: Driver = {
    links: [new Link().id],
    create: () => new Zt703s(),
    serial: { baudRate: 115200 },
};
