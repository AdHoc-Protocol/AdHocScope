// The DSO150 as the screen sees it ( device.ts ): one analog input behind its own front end, a logic line made of it,
// a square wave, captures and a stream without gaps. The coupling is a mechanical switch: the scope only tells it.

import Viewer from "../../../common/typescript/protocol/Viewer/gen/Viewer";
import Link from "../../../common/typescript/protocol/Viewer/gen/DSO150Link/Connection";
import Actor0 from "../../../common/typescript/protocol/Viewer/gen/DSO150Link/Actor0";
import { instrumentOf } from "../../../common/typescript/core/instrument.ts";
import { LinkDevice } from "../link.ts";
import { profileOf } from "../profile.ts";
import { COLUMNS, type Device, type Driver, type GeneratorState, type Profile, type Service, type Settings, type Told } from "../device.ts";
import { AnalogLine } from "./oneinput.ts";
import { CodedFrame, CodedPiece, CodedStream, hysteresisOf } from "./coded.ts";
import { bestPlace, channelTo, Follow, overlaid, placeOfRange, timeTo, triggerTo } from "../follow.ts";

const DSO = Viewer.DSO150_, api = Actor0.Start;
type Conn = InstanceType<typeof Link>;
type Info = Viewer.DSO150_.Info;
type Calibration = Viewer.DSO150_.Calibration;
type Coupling = Viewer.DSO150_.Coupling;

const ANALOG = 0 as Viewer.Inputs, MIXED = 1 as Viewer.Inputs, LOGIC = 2 as Viewer.Inputs;
const COUPLING_DC = 1, COUPLING_AC = 2, COUPLING_NAMES = ["GND", "DC", "AC"];
const PEAK = 2, AVERAGE = 1;
/** The input range the scope takes for each volts a division, as its own screen does; 0 grounds the input. */
const VDIV_MV = [5, 10, 20, 50, 100, 200, 500, 1000, 2000, 5000, 10_000];
const RANGE_OF_VDIV = [1, 1, 2, 3, 4, 5, 7, 7, 8, 9, 10];
const MAX_RATE = 5_142_857;
/** Instants of a capture: the most, with Peak, the least. */
const MOST = 4400, MOST_PEAK = 3000, LEAST = 64;
/** Raw instants a second the scope still averages, and the most of them in one. */
const REDUCED_HZ = 1_714_285.7, MOST_AVERAGED = 4096;
/** The threshold of the logic line until the scope told its own: volts at the input. */
const THRESHOLD_V = 1.5;
const STREAM = [1000, 2000, 5000, 10_000, 20_000, 50_000, 100_000, 200_000, 500_000, 1_000_000, 2_000_000, MAX_RATE];
/** Values a second a serial port at 921600 baud carries: of 12 bits, of 8 bits, of the line. */
const CARRIED_12 = 60_000, CARRIED_8 = 90_000, CARRIED_LINE = 700_000;
const BOARDS = ["DSO150 kit", "FNIRSI DSO-150"], FNIRSI = 1;
const PROBLEM_WORDS = [
    "Writing to the memory of the instrument failed", "The instrument is busy", "The instrument did not take the setting",
    "The gateway has no instrument", "The gateway could not read or write the recording",
];
const BUSY = PROBLEM_WORDS[1];

/** The controls in the order of DSO150.Key: the four buttons as printed on the case, and the knob ADJ - pressed, turned
    left and right. */
const KEYS = ["V/DIV", "SEC/DIV", "TRIGGER", "OK", "ADJ ●", "ADJ −", "ADJ +"];
/** Input ranges of the front end ( DSO150.RANGES ), and the one of the 5 V calibration, as the menu of the instrument. */
const RANGES = 12, RANGE_5V = 9;
/** Of a calibration: the rate and the instants of its captures, how far the code of 0 V may be from the middle and swing. */
const CAL_RATE = 200_000, CAL_LENGTH = 1000, CAL_OFF = 512, CAL_SWING = 512;

const inputsOf = (s: Settings): Viewer.Inputs => !(s.lines & 1) ? ANALOG : s.inputs & 1 ? MIXED : LOGIC;
const clamp = (v: number, min: number, max: number) => Math.min(max, Math.max(min, v));
const items16 = (list: { array(): Uint16Array; size: number } | undefined) => list?.array().subarray(0, list.size);
const items8 = (list: { array(): Uint8Array; size: number } | undefined) => list?.array().subarray(0, list.size);

/** Raw codes, two in three bytes, as sixteenths. */
function unpack(packed: Uint8Array, out: Uint16Array): Uint16Array {
    for (let i = 0, at = 0; i < out.length; i += 2, at += 3) {
        out[i] = (packed[at] | (packed[at + 1] & 0x0F) << 8) << 4;
        out[i + 1] = (packed[at + 1] >> 4 | packed[at + 2] << 4) << 4;
    }
    return out;
}

/** The codes of a capture of the input, sixteenths; undefined - it carries none. */
function codesOf(p: Viewer.DSO150_.Frame): Uint16Array | undefined {
    const codes = items16(p.codes);
    if (codes?.length) return codes;
    const packed = items8(p.packed);
    return packed?.length ? unpack(packed, new Uint16Array(packed.length / 3 * 2)) : undefined;
}

/** `n` states of the line, 8 instants a byte, the first one in the lowest bit. */
function unpackBits(bits: Uint8Array, n: number, out: Uint16Array): Uint16Array {
    for (let i = 0; i < n; i++) out[i] = bits[i >> 3] >> (i & 7) & 1;
    return out;
}

interface Trigger { mode?: number; edge?: number; level?: number; hysteresis?: number; running?: boolean }
interface Generator { on?: boolean; frequency_hz?: number; duty_permille?: number; low_amplitude?: boolean }
interface Subscription { frames?: boolean; stream_hz?: number; stream_8_bit?: boolean; settings?: boolean }
interface Vertical { range: number; inputs: Viewer.Inputs; coupling: number; threshold: number | undefined }
interface Scale { rate_hz: number; input_range: number; coupling: number }

/** The generator of this board has two amplitudes, not a range of them. */
const twoAmplitudes = (p: Profile): Profile => ({ ...p, generators: p.generators.map(g => ({ ...g, amplitudes_vpp: [g.min_vpp, g.max_vpp] })) });
/** One for every connection: the page is built on that of the first one, and what a board says of itself later is
    written into it. */
const PROFILE = twoAmplitudes(profileOf(instrumentOf(new Link().id)!, { couplings: [], vdiv_mv: VDIV_MV }));
const LOW_VPP = PROFILE.generators[0].min_vpp;

/** The device of each connection: the handlers of the packs are one for all of them. */
const devices = new WeakMap<object, Dso150Device>();

export class Dso150Device extends LinkDevice<Conn> implements Device {
    readonly profile: Profile = PROFILE;
    private settings: Settings | undefined;
    /** The instrument was told a threshold of the user's. */
    private ownTold = false;
    private ready = false;
    private about: Info | undefined;
    private calibration: Calibration | undefined;
    private horizontal: { rate_hz: number; length: number } | undefined;
    private vertical: Vertical | undefined;
    /** The threshold of the logic line as the instrument holds it. It tells a code of the input range in use, so one
        voltage reads as another code on another range: `value` - the volts the screen knows it by, `at` - the volts
        behind the last code sent or read, `step` - what a code of that was worth. */
    private held: { value: number; at: number; step: number } | undefined;
    private told: Subscription | undefined;
    private armed: boolean | undefined;
    private wave: (Required<Generator> & { actual_mhz: number }) | undefined;
    private hysteresis: number | undefined;
    /** What was last sent, not to send it again. */
    private panel = "";
    private smoothed = 0;
    private aimed = "";
    /** Fields not yet sent: a later order adds to them. */
    private order: Trigger = {};
    private generated: Generator = {};
    private wanted: Subscription = {};
    private scale: Scale | undefined;
    /** 8 bit values of the stream were asked, or told so. */
    private eight = false;
    private streamed: CodedStream | undefined;
    private readonly pieces = new CodedPiece();
    private readonly logicLine = new AnalogLine();
    private unpacked = new Uint16Array(1024);
    /** What the page asked to be sent, all of it: given back after a calibration. */
    private asks: Subscription = {};
    /** A calibration runs: the panel of the page waits, the captures go to `measure`. */
    private calibrating = false;
    private measure: ((p: Viewer.DSO150_.Frame) => void) | undefined;

    constructor() { super(Link); }

    // ------------------------------------------------------------------------------------ what else it does

    readonly service: Service = {
        keys: {
            names: KEYS, long: true, // a long turn of the knob is a turn
            press: (key, long) => this.send("key", conn => api.send_DSO150_PressKey(
                DSO.PressKey.New.of(key as Viewer.DSO150_.Key, long ? Viewer.Press.Long : Viewer.Press.Short), conn)),
        },
        actions: [
            { name: "Zero calibration", hold: true, note: "Short the probe to its ground clip before a zero calibration.", run: () => this.zeroCalibration() },
            { name: "Clear the zero calibration", hold: true, run: () => this.clearZero() },
            { name: "5 V calibration", hold: true, note: "Apply 5 V DC to the input before a 5 V calibration.", run: () => this.fiveVolts() },
        ],
    };

    /** Runs `work` with nothing else sent by the instrument; then the panel and the subscription of the page are given
        back. */
    private async calibrate(work: () => Promise<void>): Promise<void> {
        if (!this.ready || !this.calibration || !this.about) throw new Error("The instrument does not answer");
        if (this.calibrating) throw new Error("The instrument is busy");
        this.calibrating = true;
        const conn = this.conn;
        try {
            this.tell({ frames: false, stream_hz: 0 });
            await work();
        } finally {
            this.calibrating = false;
            this.measure = undefined;
            if (this.conn === conn && this.settings) { // the same link still
                this.push(this.settings, this.armed ?? true);
                this.tell({ frames: this.asks.frames ?? false, stream_hz: this.asks.stream_hz ?? 0 });
            }
        }
    }

    /** Free running captures of the input, one reading an instant. */
    private startMeasuring(): void {
        this.tell({ frames: true, stream_hz: 0 });
        const vertical = DSO.Vertical.set.inputs(DSO.Vertical.EMPTY_PACK, ANALOG);
        this.send("vertical", conn => api.send_DSO150_Vertical(vertical, conn));
        const set = DSO.Horizontal.set;
        let pack = set.rate_hz(DSO.Horizontal.EMPTY_PACK, CAL_RATE);
        pack = set.length(pack, CAL_LENGTH);
        pack = set.pretrigger_permille(pack, 500);
        pack = set.acquire(pack, 0 as Viewer.BasicAcquire);
        this.send("horizontal", conn => api.send_DSO150_Horizontal(pack, conn));
        this.sendOrder({ mode: 0, running: true });
    }

    /** The mean code of two captures of `range` and their swing. The first one of the range is left: the input may still
        settle. */
    private meanAt(range: number): Promise<{ mean: number; swing: number }> {
        let skip = 1, takes = 2, sum = 0, count = 0, low = Infinity, high = -Infinity;
        this.measure = p => {
            const codes = p.input_range === range ? codesOf(p) : undefined;
            if (!codes || skip-- > 0) return;
            for (let i = 0; i < codes.length; i++) {
                const x = codes[i] / 16;
                sum += x;
                if (x < low) low = x;
                if (x > high) high = x;
            }
            count += codes.length;
            if (--takes) return;
            this.measure = undefined;
            this.answer("capture", { mean: sum / count, swing: high - low });
        };
        const pack = DSO.Vertical.set.input_range(DSO.Vertical.EMPTY_PACK, range);
        return this.ask("capture", conn => api.send_DSO150_Vertical(pack, conn));
    }

    /** Writes the calibration into the flash of the instrument. A capture still on its way refuses it for a moment. */
    private async write(zero_dc: ArrayLike<number>, zero_ac: ArrayLike<number>, gain: number): Promise<void> {
        const pack = new DSO.Calibration();
        pack.zero_dc_new().set(zero_dc);
        pack.zero_ac_new().set(zero_ac);
        pack.gain = gain;
        this.tell({ frames: false });
        for (let attempt = 0; ; attempt++) {
            try {
                await this.ask("done", conn => api.send_DSO150_Calibration(pack, conn));
                this.calibration = pack;
                return;
            } catch (e) {
                if (attempt >= 4 || (e as Error).message !== BUSY) throw e;
                await new Promise(go => setTimeout(go, 200));
            }
        }
    }

    private zeros(ac: boolean): ArrayLike<number> {
        return (ac ? this.calibration?.zero_ac : this.calibration?.zero_dc) ?? new Array<number>(RANGES).fill(2048);
    }

    /** The input shorted: the code of 0 V of every range, for the position of the coupling switch. Nothing is written
        when the input does not look shorted. */
    private zeroCalibration(): Promise<void> {
        return this.calibrate(async () => {
            const ac = this.vertical?.coupling === COUPLING_AC, zeros: number[] = [];
            this.startMeasuring();
            for (let range = 0; range < RANGES; range++) {
                const { mean, swing } = await this.meanAt(range);
                if (Math.abs(mean - 2048) > CAL_OFF || swing > CAL_SWING) throw new Error("Auto zero failed: short the input and try again");
                zeros.push(Math.round(mean));
            }
            await this.write(ac ? this.zeros(false) : zeros, ac ? zeros : this.zeros(true), this.calibration!.gain);
        });
    }

    /** The codes of 0 V of the factory, both couplings; the gain stays. */
    private clearZero(): Promise<void> {
        return this.calibrate(async () => {
            const zeros = new Array<number>(RANGES).fill(2048);
            await this.write(zeros, zeros, this.calibration!.gain);
        });
    }

    /** 5 V DC on the input: the gain is corrected by what it reads. */
    private fiveVolts(): Promise<void> {
        return this.calibrate(async () => {
            if (this.vertical?.coupling !== COUPLING_DC) throw new Error("The coupling switch of the instrument is to be at DC");
            this.startMeasuring();
            const { mean } = await this.meanAt(RANGE_5V);
            const volts = (mean - this.zeros(false)[RANGE_5V]) * this.uv(RANGE_5V) / 1e6;
            const gain = this.calibration!.gain * 5 / volts;
            if (!(volts > 3.5 && volts < 6.5 && gain > 0.5 && gain < 2)) throw new Error("The input does not read 5 V: nothing was written");
            await this.write(this.zeros(false), this.zeros(true), gain);
        });
    }

    // ------------------------------------------------------------------------------------ the link

    protected opened(): void {
        devices.set(this.conn!, this);
        this.send("state", conn => api.send_GetState(conn));
        this.subscribe({ settings: true });
    }

    protected override closed(): void {
        this.theirNoise = false;
        this.atKeys.reset();
        this.ready = false;
        this.about = undefined;
        this.calibration = undefined;
        this.horizontal = undefined;
        this.vertical = undefined;
        this.held = undefined;
        this.told = undefined;
        this.armed = undefined;
        this.wave = undefined;
        this.hysteresis = undefined;
        this.scale = undefined;
        this.streamed = undefined;
        this.panel = "";
        this.aimed = "";
        this.order = {};
        this.generated = {};
        this.wanted = {};
        this.eight = false;
        this.asks = {};
        this.calibrating = false;
        this.measure = undefined;
    }

    // ------------------------------------------------------------------------------------ what the instrument tells

    onInfo(p: Info): void {
        this.about = p;
        // The FNIRSI boards have no 0.1 V test signal, its pin reads their coupling switch: one amplitude is fixed, and
        // the page shows no knob for a fixed one
        const square = this.profile.generators[0], low = (p.board as number) === FNIRSI ? square.max_vpp : LOW_VPP;
        square.min_vpp = low;
        square.amplitudes_vpp = low === square.max_vpp ? [low] : [low, square.max_vpp];
        if (this.ready && this.settings && !this.calibrating && !this.atKeys.guest) this.reaim(this.settings); // the level is a code of its scale
        this.emit("state");
    }

    onCalibration(p: Calibration): void {
        this.calibration = p;
        if (this.ready && this.settings && !this.calibrating && !this.atKeys.guest) this.reaim(this.settings); // the level is a code of its zeros
        this.emit("state");
    }

    onDone(): void { this.answer("done"); }

    onHorizontal(p: Viewer.DSO150_.Horizontal): void {
        if (this.calibrating) return; // the settings of a calibration are not the panel's
        const get = DSO.Horizontal.get, has = DSO.Horizontal.hasValue;
        this.horizontal = {
            rate_hz: has.rate_hz(p) ? get.rate_hz(p) : this.horizontal?.rate_hz ?? 0,
            length: has.length(p) ? get.length(p) : this.horizontal?.length ?? 0,
        };
        if (has.rate_hz(p)) this.followRate(get.rate_hz(p));
        if (has.pretrigger_permille(p)) {
            const v = get.pretrigger_permille(p);
            this.atKeys.has("position", v, t => timeTo(t, { position: clamp(Math.round(v * COLUMNS / 1000), 0, COLUMNS - 1) }));
        }
        this.emit("state");
    }

    /** The instrument tells the rate it makes, not the one asked: one near what was asked is the asked one, another
        was set by its keys. The steps of the time base are two times apart or more. */
    private followRate(rate_hz: number): void {
        const asked = this.atKeys.last("timeDiv") as number | undefined; // undefined: nothing was asked yet
        const off = (place: number) => Math.abs(Math.log(rate_hz / this.rateOf(place)));
        const at = asked !== undefined && off(asked) <= Math.log(1.4) ? asked
            : bestPlace(this.profile.tdiv_ns.length, asked ?? this.settings?.timeDiv ?? 0, off);
        this.atKeys.has("timeDiv", at, t => timeTo(t, { timeDiv: at }));
    }

    onVertical(p: Viewer.DSO150_.Vertical): void {
        if (this.calibrating) return;
        const get = DSO.Vertical.get, has = DSO.Vertical.hasValue, was = this.vertical;
        this.vertical = {
            range: has.input_range(p) ? get.input_range(p) : was?.range ?? RANGE_OF_VDIV[0],
            inputs: has.inputs(p) ? get.inputs(p) : was?.inputs ?? ANALOG,
            coupling: has.coupling(p) ? get.coupling(p) as number : was?.coupling ?? 1,
            threshold: has.threshold(p) ? get.threshold(p) : was?.threshold,
        };
        if (this.settings && this.ready && !this.atKeys.guest) this.reaim(this.settings); // 0 V and the threshold are codes of the scale
        // Each of these, changed past this page, is no longer what was sent last: the next order of the panel goes out
        // even if the screen has come back to what it had sent
        if (has.input_range(p)) { // the input range: the screen keeps its scale while that asks for it
            const v = get.input_range(p);
            this.atKeys.has("range", v, t => {
                this.panel = "";
                const s = this.settings;
                if (!s) return;
                const now = s.channel[0].voltsDiv;
                const at = placeOfRange(this.profile.vdiv_mv.length, now, v, place => RANGE_OF_VDIV[place] ?? RANGE_OF_VDIV[0]);
                if (at !== undefined && at !== now) channelTo(t, 0, { voltsDiv: at });
            });
        }
        if (has.inputs(p)) { // "Inputs" of its menu
            const v = get.inputs(p) as number;
            this.atKeys.has("inputs", v, t => {
                this.panel = "";
                timeTo(t, { inputs: v === LOGIC ? 0 : 1, lines: v === ANALOG ? 0 : 1 });
            });
        }
        if (has.threshold(p)) this.thresholdTold(get.threshold(p));
        if (has.coupling(p)) { // a switch of the instrument: the screen only shows it
            const v = get.coupling(p) as number, place = this.profile.couplings.indexOf(v === Viewer.Coupling.AC ? "AC" : "DC");
            this.atKeys.has("coupling", v, t => { if (place >= 0) channelTo(t, 0, { coupling: place }); });
        }
        this.emit("state");
    }

    /** The instrument reports the threshold as `code` of the range in use. A code that the held voltage would read as,
        give or take what the two codes are worth, is no change. Its default is "Auto" on the screen. */
    private thresholdTold(code: number): void {
        const range = this.vertical!.range, uv = this.uv(range);
        if (!uv) return; // the scale has not come yet
        const step = uv / 1e6, volts = (code - this.zero(range)) * step;
        let held = this.held;
        if (!held || Math.abs(code - this.codeOf(held.at, range)) > 1 + held.step / step) {
            const standard = Math.abs(code - this.codeOf(THRESHOLD_V, range)) <= 2, v = standard ? THRESHOLD_V : volts;
            held = this.held = { value: v, at: v, step };
        } else if (step < held.step && code > 0 && code < 4095) { // a finer range tells it more closely
            held.at = volts;
            held.step = step;
        }
        const value = held.value;
        this.atKeys.has("threshold", value, t => {
            this.panel = "";
            this.ownTold = value !== THRESHOLD_V; // "Auto", chosen on the screen, is to take it back
            channelTo(t, 0, { threshold: value === THRESHOLD_V ? undefined : value });
        });
    }

    onTrigger(p: Viewer.DSO150_.Trigger): void {
        if (this.calibrating) return;
        if (DSO.Trigger.hasValue.running(p)) this.armed = DSO.Trigger.get.running(p);
        if (DSO.Trigger.hasValue.hysteresis(p) && this.hysteresis === undefined) this.hysteresis = DSO.Trigger.get.hysteresis(p);
        const has = DSO.Trigger.hasValue, get = DSO.Trigger.get;
        if (has.edge(p)) {
            const v = get.edge(p) as number;
            this.atKeys.has("edge", v, t => triggerTo(t, { edge: v }));
        }
        if (has.mode(p)) {
            const v = get.mode(p) as number;
            this.atKeys.has("mode", v, t => triggerTo(t, { triggerMode: v }));
        }
        if (has.level(p)) {
            const v = get.level(p);
            this.atKeys.has("level", v, t => this.levelTold(t, v));
        }
        this.emit("state");
    }

    onGenerator(p: Viewer.DSO150_.Generator, actual_mhz: number): void {
        const get = DSO.Generator.get;
        this.wave = { on: get.on(p), frequency_hz: get.frequency_hz(p), duty_permille: get.duty_permille(p), low_amplitude: get.low_amplitude(p), actual_mhz };
        this.emit("state");
    }

    onSubscription(p: Viewer.DSO150_.Subscription): void {
        if (this.calibrating) return;
        const get = DSO.Subscription.get;
        this.told = { frames: get.frames(p), stream_hz: get.stream_hz(p), stream_8_bit: get.stream_8_bit(p), settings: get.settings(p) };
        this.eight = this.told.stream_8_bit!;
        if (!this.ready && this.about) {                 // the last of the state
            this.ready = true;
            this.emit("ready");
        } else this.emit("state");
    }

    onProblem(p: Viewer.DSO150_.Problem): void {
        const code = DSO.Problem.get.code(p) as number, why = PROBLEM_WORDS[code] ?? `Problem ${code}`;
        if (!this.refuse(why)) this.emit("problem", why);
    }

    onLost(count: number, first: number): void { this.emit("lost", count, first); }

    // ------------------------------------------------------------------------------------ the scale

    /** Microvolts at the input of one code; 0 with the input grounded. */
    private uv(range: number): number {
        const list = this.about?.raw_uv_per_code;
        return list && range < list.size ? list.array()[range] : 0;
    }

    /** The code of 0 V. */
    private zero(range: number, coupling = this.vertical?.coupling): number {
        return (coupling === COUPLING_AC ? this.calibration?.zero_ac : this.calibration?.zero_dc)?.[range] ?? 2048;
    }

    private range(s: Settings): number { return RANGE_OF_VDIV[s.channel[0].voltsDiv] ?? RANGE_OF_VDIV[0]; }

    /** A trigger level code of the instrument is of its input range. */
    private levelTold(t: Told, code: number): void {
        if (!this.settings) return;
        const s = overlaid(this.settings, t), range = this.vertical?.range ?? this.range(s), uv = this.uv(range);
        if (s.digital || inputsOf(s) === LOGIC || !uv) return; // the level is the threshold of the line then
        triggerTo(t, { level: (code - this.zero(range)) * uv / 1e6 });
    }

    private codeOf(volts: number, range: number): number {
        const uv = this.uv(range), zero = this.zero(range);
        return clamp(Math.round(uv ? zero + volts * 1e6 / uv : zero), 0, 4095);
    }

    private threshold(range: number): number {
        const own = this.settings?.channel[0]?.threshold;
        if (own !== undefined) return this.codeOf(own, range);
        return this.vertical?.threshold ?? this.codeOf(THRESHOLD_V, range);
    }

    /** The states of the line of `codes`, `unit` of them a code of the converter, `half` - a code's middle: as the scope
        makes it, up at the threshold, down a trigger hysteresis below it. */
    private drawLine(codes: ArrayLike<number>, n: number, range: number, unit: number, half: number, out: Uint16Array): Uint16Array {
        const up = (this.threshold(range) - half) / unit, down = up - (this.hysteresis ?? 8) / unit;
        this.logicLine.read(codes, n, up, down, up, out);
        return out;
    }

    // ------------------------------------------------------------------------------------ captures

    onFrame(p: Viewer.DSO150_.Frame, record: number): void {
        if (this.calibrating) { this.measure?.(p); return; }
        const range = p.input_range, bits = items8(p.bits);
        this.rooms.next();
        if (bits?.length) {                              // the logic line alone
            const n = bits.length * 8, frame = new CodedFrame(record, p.rate_hz, p.trigger_index, false, p.triggered);
            frame.digital(unpackBits(bits, n, new Uint16Array(n)), 1);
            this.emit("frame", frame);
            return;
        }
        const codes = codesOf(p);
        if (!codes) return;
        const peak = p.acquire === PEAK;
        const frame = new CodedFrame(record, p.rate_hz, p.trigger_index, peak, p.triggered);
        frame.add(this.rooms, 0, codes, this.uv(range), this.zero(range, p.coupling as number));
        if (this.vertical?.inputs === MIXED) {
            this.logicLine.begin();
            frame.digital(this.drawLine(codes, codes.length, range, 1 / 16, 0, new Uint16Array(codes.length)), 1);
        }
        if (p.acquire === AVERAGE) {                     // raw instants in each one given out
            const k = Math.floor(REDUCED_HZ / p.rate_hz);
            frame.boxcar = clamp(k, 1, MOST_AVERAGED);
        }
        this.emit("frame", frame);
    }

    // ------------------------------------------------------------------------------------ the stream

    onStreamScale(p: Viewer.DSO150_.StreamScale): void {
        const get = DSO.StreamScale.get;
        this.scale = { rate_hz: get.rate_hz(p), input_range: get.input_range(p), coupling: get.coupling(p) as number };
        const inputs = this.vertical?.inputs ?? ANALOG;
        this.restream(inputs !== LOGIC && this.eight, inputs);
    }

    private restream(eight: boolean, inputs: Viewer.Inputs): void {
        const { rate_hz, input_range, coupling } = this.scale!;
        const analog = rate_hz && inputs !== LOGIC ? [0] : [];
        this.logicLine.begin();
        this.streamed = new CodedStream(rate_hz, analog, rate_hz && inputs !== ANALOG ? 1 : 0,
            analog.map(() => this.uv(input_range)), analog.map(() => this.zero(input_range, coupling)), eight && !!analog.length);
        this.emit("stream", this.streamed);
    }

    onSamples(p: Viewer.DSO150_.Samples, first: number): void {
        let stream = this.streamed;
        if (!stream?.rate_hz) return;
        const piece = this.pieces, bits = items8(p.bits);
        if (bits?.length) {
            if (stream.inputs.length) this.restream(false, LOGIC); // what came says what it is, when the scale could not yet
            const n = bits.length * 8;
            piece.alone(unpackBits(bits, n, piece.room(n)));
            this.emit("piece", piece, first);
            return;
        }
        const high = items8(p.high);
        let source: Uint16Array | Uint8Array | undefined = high?.length ? high : items16(p.codes);
        if (!source?.length) {
            const packed = items8(p.packed);
            if (!packed?.length) return;
            const n = packed.length / 3 * 2;
            if (this.unpacked.length < n) this.unpacked = new Uint16Array(2 * n);
            source = unpack(packed, this.unpacked.subarray(0, n));
        }
        const eight = source instanceof Uint8Array;
        if (eight !== stream.eight || !stream.inputs.length) {
            const inputs = this.vertical?.inputs ?? ANALOG;
            this.restream(eight, inputs === LOGIC ? ANALOG : inputs);
            stream = this.streamed!;
        }
        const n = piece.take(stream, source);
        // an upper byte stands for the code in the middle of its sixteen
        piece.logic = stream.logic ? this.drawLine(source, n, this.scale!.input_range, eight ? 16 : 1 / 16, eight ? 8 : 0, piece.room(n)) : undefined;
        this.emit("piece", piece, first);
    }

    // ------------------------------------------------------------------------------------ the panel

    private setVertical(s: Settings): void {
        const range = this.range(s), inputs = inputsOf(s), own = s.channel[0].threshold;
        // a threshold of the user's is told; one taken back goes to the default once, else the instrument keeps its own
        const threshold = own !== undefined ? this.codeOf(own, range) : this.ownTold ? this.codeOf(THRESHOLD_V, range) : undefined;
        const now = `${range} ${inputs} ${threshold}`;
        if (this.panel === now) return;
        this.panel = now;
        this.ownTold = own !== undefined;
        if (this.vertical) this.vertical = { ...this.vertical, inputs };
        const set = DSO.Vertical.set;
        let pack = set.inputs(set.input_range(DSO.Vertical.EMPTY_PACK, range), inputs);
        this.atKeys.sent("range", range);
        this.atKeys.sent("inputs", inputs);
        if (threshold !== undefined) {
            const volts = own ?? THRESHOLD_V;
            this.held = { value: volts, at: volts, step: this.uv(range) / 1e6 };
            this.atKeys.sent("threshold", volts);
            pack = set.threshold(pack, threshold);
        } else if (this.atKeys.last("threshold") === undefined) { // the instrument keeps the one it has: no change of it
            this.atKeys.sent("threshold", this.held?.value ?? THRESHOLD_V);
        }
        this.send("vertical", conn => api.send_DSO150_Vertical(pack, conn));
    }

    /** The sample rate asked for a place of the time base: a thousand instants on the screen. */
    private rateOf(timeDiv: number): number {
        return clamp(Math.round(1000 / this.profile.divisions_x / (this.profile.tdiv_ns[timeDiv] * 1e-9)), 1, MAX_RATE);
    }

    private sampling(s: Settings): void {
        const smooth = s.channel[0].smoothing;
        const acquire = s.acquire === 0 && smooth && inputsOf(s) !== LOGIC ? AVERAGE : s.acquire;
        const tdiv = this.profile.tdiv_ns[s.timeDiv] * 1e-9; // a thousand instants on the screen, a record of two screens
        const rate = this.rateOf(s.timeDiv);
        const length = Math.min(acquire === PEAK ? MOST_PEAK : MOST, Math.max(LEAST, Math.ceil(2 * this.profile.divisions_x * tdiv * rate)));
        const set = DSO.Horizontal.set;
        let pack = set.rate_hz(DSO.Horizontal.EMPTY_PACK, rate);
        pack = set.length(pack, length);
        const permille = clamp(Math.round(s.position * 1000 / COLUMNS), 0, 1000);
        pack = set.pretrigger_permille(pack, permille);
        this.atKeys.sent("timeDiv", s.timeDiv);
        this.atKeys.sent("position", permille);
        pack = set.acquire(pack, acquire as Viewer.BasicAcquire);
        this.smoothed = smooth;
        this.send("horizontal", conn => api.send_DSO150_Horizontal(pack, conn));
    }

    /** The level the trigger compares with: of the logic line its threshold. */
    private levelCode(s: Settings): number {
        const range = this.range(s);
        return s.digital || inputsOf(s) === LOGIC ? this.threshold(range) : this.codeOf(s.level, range);
    }

    levelSpan(s: Settings): [number, number] {
        const range = this.range(s), uv = this.uv(range), zero = this.zero(range);
        return [-zero * uv / 1e6, (4095 - zero) * uv / 1e6];
    }

    private sendOrder(order: Trigger): void {
        if (order.edge !== undefined) this.atKeys.sent("edge", order.edge);
        if (order.level !== undefined) this.atKeys.sent("level", order.level);
        if (order.mode !== undefined) this.atKeys.sent("mode", order.mode);
        this.order = { ...this.order, ...order };
        this.send("trigger", conn => {
            const o = this.order, set = DSO.Trigger.set;
            let v = DSO.Trigger.EMPTY_PACK;
            if (o.mode !== undefined) v = set.mode(v, o.mode as Viewer.DSO150_.TriggerMode);
            if (o.edge !== undefined) v = set.edge(v, o.edge as Viewer.EdgeBoth);
            if (o.level !== undefined) v = set.level(v, o.level);
            if (o.hysteresis !== undefined) v = set.hysteresis(v, o.hysteresis);
            if (o.running !== undefined) v = set.running(v, o.running);
            if (!api.send_DSO150_Trigger(v, conn)) return false;
            this.order = {};
            return true;
        });
    }

    private aim(s: Settings): Trigger {
        const aim = { edge: s.edge, level: this.levelCode(s) };
        this.aimed = `${aim.edge} ${aim.level}`;
        return aim;
    }

    private reaim(s: Settings): void {
        const before = this.aimed, aim = this.aim(s);
        if (this.aimed !== before) this.sendOrder(aim);
    }

    /** What the keys of the instrument change. */
    private readonly atKeys = new Follow(told => this.emit("panel", told), (told, code) => this.levelTold(told, code));

    push(s: Settings, running: boolean): void {
        this.settings = s;
        this.theirNoise = false;
        if (this.calibrating) { this.armed = running; return; }
        this.panel = "";
        this.setVertical(s);
        this.sampling(s);
        this.armed = running;
        this.sendOrder({ ...this.aim(s), mode: s.triggerMode, running });
    }

    /** The noise reject of an instrument taken as it stood is its own until the trigger is set from this page. */
    private theirNoise = false;

    /** The instrument has keys of its own: what it has is kept. */
    adopt(s: Settings): void {
        this.settings = s;
        this.smoothed = s.channel[0].smoothing;
        this.panel = this.aimed = "";
        this.theirNoise = true;
        this.atKeys.adopt();
    }

    time(s: Settings): void {
        this.settings = s;
        if (this.calibrating) return;
        this.setVertical(s);
        this.sampling(s);
        this.reaim(s);
    }

    channel(s: Settings, _input: number): void {
        this.settings = s;
        if (this.calibrating) return;
        this.setVertical(s);
        if (this.smoothed !== s.channel[0].smoothing) this.sampling(s);
        this.reaim(s);
    }

    trigger(s: Settings, o: { running?: boolean; mode?: boolean }): void {
        this.settings = s;
        this.theirNoise = false;
        if (o.running !== undefined) this.armed = o.running;
        if (this.calibrating) return;
        this.sendOrder({
            ...this.aim(s),
            ...(o.mode ? { mode: s.triggerMode } : {}),
            ...(o.running === undefined ? {} : { running: o.running }),
        });
    }

    follow(input: number, swing_v: number): void {
        const s = this.settings, uv = s && this.uv(this.range(s));
        if (input !== 0 || !uv || this.theirNoise) return;
        const next = hysteresisOf(swing_v * 1e6 / uv);
        if (this.hysteresis !== undefined && Math.abs(next - this.hysteresis) <= this.hysteresis / 4) return;
        this.hysteresis = next;
        this.sendOrder({ hysteresis: next });
    }

    forceTrigger(): void { this.send("force", conn => api.send_ForceTrigger(conn)); }

    // ------------------------------------------------------------------------------------ what it sends by itself

    subscribe(want: Subscription): void {
        this.asks = { ...this.asks, ...want };
        this.eight = want.stream_8_bit ?? this.eight;
        if (!this.calibrating) this.tell(want);
    }

    private tell(want: Subscription): void {
        this.wanted = { ...this.wanted, ...want };
        this.send("subscription", conn => {
            const w = this.wanted, set = DSO.Subscription.set;
            let v = DSO.Subscription.EMPTY_PACK;
            if (w.frames !== undefined) v = set.frames(v, w.frames);
            if (w.stream_hz !== undefined) v = set.stream_hz(v, Math.round(w.stream_hz));
            if (w.stream_8_bit !== undefined) v = set.stream_8_bit(v, w.stream_8_bit);
            if (w.settings !== undefined) v = set.settings(v, w.settings);
            if (!api.send_DSO150_Subscription(v, conn)) return false;
            this.wanted = {};
            return true;
        });
    }

    get running(): boolean | undefined { return this.armed; }
    get stream_hz(): number { return this.told?.stream_hz ?? 0; }

    streamRates(s: Settings): { hz: number; eight: boolean; gaps?: boolean }[] {
        const analog = inputsOf(s) !== LOGIC;
        return STREAM.map(hz => ({ hz, eight: analog && hz > CARRIED_12, gaps: hz > (analog ? CARRIED_8 : CARRIED_LINE) }));
    }

    get record(): { rate_hz: number; length: number } | undefined { return this.horizontal; }

    // ------------------------------------------------------------------------------------ the generator

    generator(output: number): GeneratorState | undefined {
        const g = output === 0 ? this.wave : undefined, one = this.profile.generators[0];
        if (!g) return undefined;
        const amplitude_v = g.low_amplitude ? one.min_vpp : one.max_vpp;
        return {
            on: g.on, waveform: 0, frequency_hz: g.frequency_hz, actual_hz: g.actual_mhz ? g.actual_mhz / 1000 : undefined,
            amplitude_v, offset_v: amplitude_v / 2, duty: g.duty_permille / 1000,
        };
    }

    setGenerator(output: number, want: Partial<GeneratorState>): void {
        if (output !== 0) return;
        const one = this.profile.generators[0];
        const patch: Generator = {
            ...(want.on === undefined ? {} : { on: want.on }),
            ...(want.frequency_hz === undefined ? {} : { frequency_hz: Math.round(want.frequency_hz) }),
            ...(want.duty === undefined ? {} : { duty_permille: clamp(Math.round(want.duty * 1000), 0, 1000) }),
            ...(want.amplitude_v === undefined ? {} : { low_amplitude: want.amplitude_v < (one.min_vpp + one.max_vpp) / 2 }),
        };
        if (this.wave) this.wave = { ...this.wave, ...patch };
        this.generated = { ...this.generated, ...patch };
        this.send("generator", conn => {
            const g = this.generated, set = DSO.Generator.set;
            let v = DSO.Generator.EMPTY_PACK;
            if (g.on !== undefined) v = set.on(v, g.on);
            if (g.frequency_hz !== undefined) v = set.frequency_hz(v, g.frequency_hz);
            if (g.duty_permille !== undefined) v = set.duty_permille(v, g.duty_permille);
            if (g.low_amplitude !== undefined) v = set.low_amplitude(v, g.low_amplitude);
            if (!api.send_DSO150_Generator(v, 0, conn)) return false;
            this.generated = {};
            return true;
        });
    }

    setTable(): void { }
    setMeter(): void { }

    // ------------------------------------------------------------------------------------ the instrument

    restart(): void { this.send("restart", conn => api.send_Restart(conn)); }

    get serial(): string | undefined {
        const uid = this.about?.uid;
        return uid && Array.from(uid, w => w.toString(16).padStart(8, "0")).join("");
    }
    get firmware(): string | undefined {
        const i = this.about;
        return i && `${i.major}.${i.minor}.${i.patch}`;
    }
    info(): string[] {
        const i = this.about, v = this.vertical;
        return i ? [BOARDS[i.board as number] ?? "DSO150", ...(v ? [`Coupling switch: ${COUPLING_NAMES[v.coupling]}`] : [])] : [];
    }
}

const on = Actor0.Start.OnReceived, of = (conn: object) => devices.get(conn);
on.DSO150_Info.handlers.subscribe((p, conn) => of(conn)?.onInfo(p));
on.DSO150_Calibration.handlers.subscribe((p, conn) => of(conn)?.onCalibration(p));
on.Done.handlers.subscribe(conn => of(conn)?.onDone());
on.DSO150_Horizontal.handlers.subscribe((p, conn) => of(conn)?.onHorizontal(p));
on.DSO150_Vertical.handlers.subscribe((p, conn) => of(conn)?.onVertical(p));
on.DSO150_Trigger.handlers.subscribe((p, conn) => of(conn)?.onTrigger(p));
on.DSO150_Generator.handlers.subscribe((p, h, conn) => of(conn)?.onGenerator(p, Number(h.actual_mhz)));
on.DSO150_Subscription.handlers.subscribe((p, conn) => of(conn)?.onSubscription(p));
on.DSO150_Frame.handlers.subscribe((p, h, conn) => of(conn)?.onFrame(p, h.capture_sequence));
on.DSO150_StreamScale.handlers.subscribe((p, conn) => of(conn)?.onStreamScale(p));
on.DSO150_Samples.handlers.subscribe((p, h, conn) => of(conn)?.onSamples(p, h.first_index));
on.DSO150_Problem.handlers.subscribe((p, conn) => of(conn)?.onProblem(p));
on.LostSamples.handlers.subscribe((p, h, conn) => of(conn)?.onLost(Number(p), h.first_index));

export const driver: Driver = {
    links: [new Link().id],
    create: () => new Dso150Device(),
    serial: { baudRate: 921_600 },
};
