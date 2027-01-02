// The FNIRSI 2C53T as the screen sees it ( device.ts ). Its frames hold ADC codes, with what averaging added in 1/256
// of a code; the volts per code of each range come calibrated from the instrument. Which code is 0 V differs from unit
// to unit, channel to channel and range to range: the instrument measures it ( Zero calibration ) and tells it, with
// each capture too; where it did not, 0 V is taken at code 128. It has no offset of its own: the range is the finest one
// that still reaches both edges of the screen.

import Viewer from "../../../common/typescript/protocol/Viewer/gen/Viewer";
import Usb from "../../../common/typescript/protocol/Viewer/gen/FNIRSI2C53TLink/Connection";
import Usb_Actor0 from "../../../common/typescript/protocol/Viewer/gen/FNIRSI2C53TLink/Actor0";
import AdHoc from "../../../common/typescript/protocol/Viewer/lib/AdHoc";
import { instrumentOf } from "../../../common/typescript/core/instrument.ts";
import { profileOf } from "../profile.ts";
import { COLUMNS, type Driver, type GeneratorState, type Profile, type Service, type Setting, type Settings, type Told } from "../device.ts";
import { INPUTS, MEASURES, TwoFrame, TwoInput, healthOf, meterReading, rangeFor, waveTold } from "./twoinput.ts";
import { channelTo, Follow, overlaid, placeOfRange, takenTo, timeTo, triggerTo } from "../follow.ts";
import { bytesSrc, cortexImage, crc32 } from "../link.ts";

import F = Viewer.FNIRSI2C53T_;

const S = Usb_Actor0.Start;
const CENTER = 128, CLIP_LOW = 3, CLIP_HIGH = 227, FINE = 256, RECORD = 1024, TIMEBASES = 21, RANGES = 10, GEN_TABLE = 256;
const LEVEL_MIN = 16, LEVEL_MAX = 4064;          // trigger level, 1/16 of a code
const SCREEN = 320;                              // columns of its screen, a sample each
const STOCK_COLUMN_MIN = 8, STOCK_COLUMN_MAX = 312;
const PROBLEMS = [
    "The instrument is busy", "This build or this FPGA cannot do it", "The hardware did not take the setting",
    "The firmware image is damaged or not for this instrument", "The flash of the instrument failed", "The slot holds no checked image",
    "The settings could not be saved", "No instrument at the gateway", "No such recording",
    "An input was not quiet: check the inputs and repeat the zero calibration",
];
/** Shown with the facts of the instrument while a channel has a range whose zero is not measured. */
const NO_ZERO = "The zero is not measured: 0 V is taken at code 128, so DC levels may be off";
const UNITS: readonly (readonly [Viewer.Unit, number])[] = [
    [Viewer.Unit.None, 1], [Viewer.Unit.Volt, 1], [Viewer.Unit.Volt, 1e-3], [Viewer.Unit.Ampere, 1], [Viewer.Unit.Ampere, 1e-3],
    [Viewer.Unit.Ohm, 1], [Viewer.Unit.Ohm, 1e3], [Viewer.Unit.Ohm, 1e6], [Viewer.Unit.Hertz, 1], [Viewer.Unit.Hertz, 1e3],
    [Viewer.Unit.Hertz, 1e6], [Viewer.Unit.Farad, 1e-9], [Viewer.Unit.Farad, 1e-6], [Viewer.Unit.Celsius, 1], [Viewer.Unit.Fahrenheit, 1],
];

/** As printed on the instrument, in the order of the protocol's Key; without Power, which it does not take from a computer. */
const KEYS = ["CH1", "CH2", "Move", "Select", "Trigger", "Prm", "Auto", "Save", "Menu", "Up", "Down", "Left", "Right", "OK"];
/** The smallest and the largest firmware image its loader takes. */
const MIN_FIRMWARE = 8192, MAX_FIRMWARE = 740 * 1024;

const LINK = new Usb().id;
const INSTRUMENT = instrumentOf(LINK)!;
const PROFILE: Profile = profileOf(INSTRUMENT, {
    // "Auto": the meter finds the function that fits what is on the probes ( MeterAutoSelect )
    meter_functions: ["Auto", ...INSTRUMENT.METER_FUNCTIONS!],
    generators: [{
        name: "Generator", waveforms: INSTRUMENT.WAVEFORMS!, min_hz: 0.1, max_hz: 25_000, min_vpp: 0, max_vpp: 3.3,
        offset: true, offset_limit_v: 3.3, duty: true, table: GEN_TABLE,
        duty_range: [10, 90],
        duty_shapes: ["Square", "Pulse"], // its other waveforms are made without a duty cycle
    }],
});
/** All three; of them the stock FPGA design has only the first. */
const ACQUIRES = PROFILE.acquires;
/** Of each time a division of the screen, the time base code: the last one of those that take the same, fastest rate. */
const TIME_BASE = PROFILE.tdiv_ns.map(ns => INSTRUMENT.PS_PER_DIV.lastIndexOf(ns * 1000));

interface Info {
    build: string; captures: boolean; ownFpga: boolean; spectrum: boolean;
    rates: Float32Array;
    /** Of each range, volts per code at the connector, CH1 and CH2; 0 - not calibrated. */
    vpc: [Float32Array, Float32Array];
    /** Of each range, the code of 0 V in 1/16 of a code, CH1 and CH2; 0 - not measured. */
    zero: [Float32Array, Float32Array];
}

const devices = new WeakMap<Usb, F2c53t>();

class Image extends F.UpdateFirmware {
    constructor(private readonly source: AdHoc.BytesSrc) { super(); }
    protected override image_() { return this.source; }
    protected override _image_hasValue() { return true; }
}

class F2c53t extends TwoInput<Usb> {
    readonly profile = PROFILE;
    private known: Info | undefined;
    private health: F.Health | undefined;
    private gen: GeneratorState | undefined;
    private column = SCREEN >> 1;
    private timeBase: number | undefined;
    private readonly ranges = [RANGES - 1, RANGES - 1];
    private sequence = 0;

    private trig: F.Trigger = F.Trigger.EMPTY_PACK;
    private made: F.Generator | undefined;
    private meter: F.Meter = F.Meter.EMPTY_PACK;
    private panelWish: F.Panel = F.Panel.EMPTY_PACK;

    /** The panel, the backlight and the firmware slots as the instrument told them. */
    private panel: F.Panel = F.Panel.EMPTY_PACK;
    private backlight: number | undefined;
    private slots: { a: number; b: number } | undefined;    // the sizes of the images held, 0 - none
    /** The codes of its drawn waveform, as last sent or told. */
    private wave: Uint8Array | undefined;

    constructor() { super(Usb); }

    protected opened(): void {
        devices.set(this.conn!, this);
        this.reset();
        this.send("state", c => S.send_GetState(c));
        this.sendSubscription();
    }

    protected override reset(): void {
        super.reset();
        this.known = this.health = this.gen = this.timeBase = this.made = undefined;
        this.trig = F.Trigger.EMPTY_PACK;
        this.meter = F.Meter.EMPTY_PACK;
        this.panel = this.panelWish = F.Panel.EMPTY_PACK;
        this.backlight = this.slots = this.wave = undefined;
    }

    protected sendSubscription(): void {
        this.send("subscription", c => {
            const set = Viewer.MeterSubscription.set;
            let p = set.frames(Viewer.MeterSubscription.EMPTY_PACK, this.wantFrames);
            p = set.meter(p, true);
            p = set.settings(p, true);
            p = set.health(p, true);
            return S.send_MeterSubscription(p, c);
        });
    }

    // ------------------------------------------------------------------------------------ what arrives

    onSubscription(p: Viewer.MeterSubscription): void {
        if (Viewer.MeterSubscription.get.settings(p)) this.echoed = true;
        this.ready(this.known !== undefined);
    }

    onInfo(p: F.Info): void {
        const list = (l: { size: number; get(i: number): number } | undefined, n: number) =>
            Float32Array.from({ length: n }, (_, i) => l && i < l.size ? l.get(i) : 0);
        const was = this.known?.zero;
        this.known = {
            build: p.build ?? "", captures: p.captures, ownFpga: p.own_fpga, spectrum: p.spectrum, rates: list(p.raw_sample_rate_hz, TIMEBASES),
            vpc: [list(p.raw_ch1_volts_per_code, RANGES), list(p.raw_ch2_volts_per_code, RANGES)],
            zero: [list(p.ch1_zero, RANGES), list(p.ch2_zero, RANGES)],
        };
        // a zero measured while the page is here: what it holds in volts is other codes now
        if (was && this.known.zero.some((zeros, i) => zeros.some((z, r) => z !== 0 && z !== was[i][r]))) this.rezero();
        // no keys for what does not take effect: the stock design refuses Average and Peak
        PROFILE.acquires = p.own_fpga ? ACQUIRES : ACQUIRES.slice(0, 1);
        this.ready(true);
        this.emit("state");
    }

    private rezero(): void {
        const code = this.atKeys.last("level");
        if (typeof code !== "number") return;
        if (this.atKeys.guest) {          // the instrument is as others set it: the page shows it anew
            const told: Told = {};
            this.levelTold(told, code);
            this.emit("panel", told);
        } else if (this.last) {           // the panel is the page's: its volts go into the instrument anew
            for (const i of INPUTS) this.channel(this.last, i);
        }
    }

    onHealth(p: F.Health): void {
        this.health = p;
        this.emit("health", healthOf(Viewer.BatteryVolts.toNumber(p.battery) * 1000, p.charging, p.battery_percent));
    }

    onHorizontal(p: F.Horizontal): void {
        const has = F.Horizontal.hasValue, g = F.Horizontal.get;
        if (has.trigger_column(p)) this.column = g.trigger_column(p)!;
        if (has.time_base(p)) this.timeBase = g.time_base(p)!;
        if (has.time_base(p)) {
            const v = g.time_base(p)!, place = TIME_BASE.indexOf(v);
            this.atKeys.has("timeDiv", v, t => { if (place >= 0) timeTo(t, { timeDiv: place }); });
        }
        if (has.trigger_column(p)) {
            const v = g.trigger_column(p)!;
            this.atKeys.has("position", v, t => timeTo(t, { position: Math.max(0, Math.min(COLUMNS - 1, Math.round(v * COLUMNS / SCREEN))) }));
        }
        if (has.acquire(p)) {
            const v = g.acquire(p) as number;
            const name = v === F.AcquireMode.Peak ? "Peak" : v === F.AcquireMode.Average ? "Average" : "Sample";
            this.atKeys.has("acquire", v, t => {
                const place = PROFILE.acquires.indexOf(name);
                if (place >= 0) timeTo(t, { acquire: place });
            });
        }
        this.emit("state");
    }

    onVertical(p: F.Vertical): void {
        const has = F.Vertical.hasValue, get = F.Vertical.get, i = get.channel(p) as number;
        if (has.enabled(p)) {
            const v = !!get.enabled(p);
            this.atKeys.has("on" + i, v, t => takenTo(t, i, v));
        }
        if (has.Range(p)) { // the input range: the screen keeps its scale while that asks for it
            const v = get.Range(p)!;
            this.atKeys.has("volts" + i, v, t => {
                this.ranges[i] = v;
                const s = this.last;
                if (!s) return;
                const at = placeOfRange(PROFILE.vdiv_mv.length, s.channel[i].voltsDiv, v,
                    place => this.range({ ...s, channel: s.channel.map((c, n) => n === i ? { ...c, voltsDiv: place } : c) }, i));
                if (at !== undefined && at !== s.channel[i].voltsDiv) channelTo(t, i, { voltsDiv: at });
            });
        }
        if (has.probe(p)) {
            const v = get.probe(p) as number;
            this.atKeys.has("probe" + i, v, t => channelTo(t, i, { probe: v }));
        }
        if (has.coupling(p)) {
            const v = get.coupling(p) as number;
            this.atKeys.has("coupling" + i, v, t => channelTo(t, i, { coupling: v }));
        }
    }

    onTrigger(p: F.Trigger): void {
        const has = F.Trigger.hasValue, get = F.Trigger.get;
        if (has.source(p)) {
            const v = get.source(p) as number; // a source chosen at the instrument is an analog input
            this.atKeys.has("source", v, t => triggerTo(t, { source: v, digital: false }));
        }
        if (has.edge(p)) {
            const v = get.edge(p) as number;
            this.atKeys.has("edge", v, t => triggerTo(t, { edge: v }));
        }
        if (has.mode(p)) {
            const v = get.mode(p) as number;
            this.atKeys.has("mode", v, t => triggerTo(t, { triggerMode: v }));
        }
        if (has.level(p)) {
            const v = get.level(p)!;
            this.atKeys.has("level", v, t => this.levelTold(t, v));
        }
        if (!has.running(p)) return;
        this.runs = !!get.running(p);
        this.emit("state");
    }

    private levelTold(t: Told, code: number): void {
        const last = this.last;
        if (!last) return;
        const s = overlaid(last, t);
        if (s.digital) return; // the level is the threshold of the line then
        const i = this.watched(s);
        triggerTo(t, { level: (code / 16 - this.zero(i, this.ranges[i])) * this.vpc(i, this.ranges[i]) });
    }

    private generated(): GeneratorState {
        return this.gen ??= { on: false, waveform: 0, frequency_hz: 1000, amplitude_v: 3.3, offset_v: 0, duty: 0.5 };
    }

    onWave(p: F.GeneratorWave): void {
        if (!p.table) return;
        this.wave = waveTold(this.generated(), p.table, this.wave);
        this.emit("state");
    }

    onPanel(p: F.Panel): void {
        this.panel = p;
        this.emit("state");
    }

    onBacklight(p: F.Backlight): void {
        this.backlight = p;
        this.emit("state");
    }

    onSlots(p: F.FirmwareSlots): void { this.slots = { a: p.size_a, b: p.size_b }; }

    onDone(action: F.Done): void { this.answer(`done:${action}`); }

    onGenerator(p: F.Generator, actual_mhz: number): void {
        const g = this.generated();
        if (p.on_hasValue) g.on = p.on;
        if (p.waveform_hasValue) g.waveform = p.waveform as number;
        if (p.frequency_hz !== undefined) g.frequency_hz = Viewer.Hertz.toNumber(p.frequency_hz);
        if (p.amplitude_v !== undefined) g.amplitude_v = Viewer.GeneratorVolts.toNumber(p.amplitude_v);
        if (p.offset_v !== undefined) g.offset_v = Viewer.GeneratorVolts.toNumber(p.offset_v);
        if (p.duty_percent_hasValue) g.duty = p.duty_percent / 100;
        g.actual_hz = actual_mhz ? actual_mhz / 1000 : undefined;
        this.emit("state");
    }

    onReading(p: F.MeterReading): void {
        const [unit, k] = UNITS[p.unit as number] ?? UNITS[0], result = p.result as number;
        const over = result === (F.MeterReading.Result.Overload as number) || result === (F.MeterReading.Result.Overrange as number);
        this.emit("meter", meterReading(MEASURES[INSTRUMENT.METER_FUNCTIONS![p.mode as number]] ?? Viewer.MeterFunction.Auto, unit,
            p.value === undefined || over ? undefined : p.value * k, over, p.hold, p.reference === undefined ? undefined : p.reference * k));
    }

    onProblem(p: F.Problem): void {
        const code = F.Problem.get.code(p) as number;
        const why = PROBLEMS[code] ?? `Problem ${code}`;
        // a setting the hardware did not take answers no request that waits
        if (code === (F.Problem.Code.Rejected as number) || !this.refuse(why)) this.emit("problem", why);
    }

    /** Volts per code at the connector; without the calibration, the span of the converter at that range. */
    private vpc(input: number, range: number): number {
        return this.known?.vpc[input][range] || INSTRUMENT.INPUT_RANGE_UV![range] / 256e6;
    }

    /** The code of 0 V of a range; 128 where it was not measured. */
    private zero(input: number, range: number): number {
        const z = this.known?.zero[input][range];
        return z ? z / 16 : CENTER;
    }

    onFrame(p: F.Frame): void {
        const a = p.acquisition;
        if (!a) return;
        const lists = [p.ch1_samples, p.ch2_samples], fines = [p.ch1_fine, p.ch2_fine], scales = [p.ch1, p.ch2];
        const f = new TwoFrame();
        this.rooms.next();
        let n = 0;
        for (const i of INPUTS) {
            const list = lists[i], scale = scales[i];
            if (!list || scale === undefined) continue;
            n = Math.min(list.size, RECORD);
            const samples = list.array(), range = F.Scale.get.Range(scale)!;
            const step = F.Scale.get.volts_per_code(scale)! || this.vpc(i, range), volts = f.volts[i] = this.rooms.of(i, n);
            // the zero this capture was taken with; none - not measured, whatever Info held before
            const zero = F.Scale.hasValue.zero(scale) ? F.Scale.get.zero(scale)! / 16 : CENTER;
            const fine = fines[i] && fines[i]!.size >= n ? fines[i]!.array() : undefined;
            let codes: ArrayLike<number>, divisor = 1, format: Viewer.SampleFormat.U8 | Viewer.SampleFormat.U16 = Viewer.SampleFormat.U8;
            if (fine) {
                const whole = new Uint16Array(n);
                for (let j = 0; j < n; j++) {
                    const c = Math.max(0, samples[j] * FINE + fine[j]);
                    whole[j] = c;
                    volts[j] = (c / FINE - zero) * step;
                }
                codes = whole;
                divisor = FINE;
                format = Viewer.SampleFormat.U16;
            } else {
                for (let j = 0; j < n; j++) volts[j] = (samples[j] - zero) * step;
                codes = samples.subarray(0, n);
            }
            f.inputs |= 1 << i;
            f.step[i] = step;
            f.low[i] = (CLIP_LOW - zero) * step;
            f.high[i] = (CLIP_HIGH - zero) * step;
            f.taken[i] = { codes, format, divisor, nv_per_code: step * 1e9, zero_q8: zero * 256 };
        }
        if (!n) return;
        f.peak = a.acquire === F.AcquireMode.Peak;
        f.boxcar = a.acquire === F.AcquireMode.Average ? 4 : 1;
        f.rate_hz = a.sample_rate_hz || 1;
        f.triggered = a.trigger_index !== undefined;
        // untriggered: where the trigger would stand, so that the middle of the record is the middle of the screen
        f.triggerIndex = a.trigger_index ?? this.column - (SCREEN >> 1) + (n >> 1);
        this.sequence += 1 + p.skipped;
        f.record = this.sequence;
        this.cut(f);
        this.emit("frame", f);
    }

    get record(): { rate_hz: number; length: number } | undefined {
        const rate = this.timeBase === undefined ? 0 : this.known?.rates[this.timeBase] ?? 0;
        return rate ? { rate_hz: rate, length: RECORD } : undefined;
    }

    // ------------------------------------------------------------------------------------ the panel

    /** What the keys of the instrument change. */
    protected readonly atKeys = new Follow(told => this.emit("panel", told), (told, code) => this.levelTold(told, code));

    protected scopeScreen(): void { this.screen(F.DeviceMode.Scope); }

    private screen(mode: F.DeviceMode): void { this.change(p => F.Panel.set.mode(p, mode)); }

    /** The fields of the panel that `to` sets, sent together with those still waiting. */
    private change(to: (p: F.Panel) => F.Panel): void {
        this.panel = to(this.panel); // the instrument tells it back: until then the wish is shown
        this.panelWish = to(this.panelWish);
        this.send("panel", c => {
            if (!S.send_FNIRSI2C53T_Panel(this.panelWish, c)) return false;
            this.panelWish = F.Panel.EMPTY_PACK;
            return true;
        });
    }

    private setBacklight(percent: number): void {
        this.backlight = percent;
        this.send("backlight", c => S.send_FNIRSI2C53T_Backlight(F.Backlight.New.of(percent), c));
    }

    /** The zero stays where the converter has it: what is left above and below it differs by range. */
    private range(s: Settings, input: number): number {
        return rangeFor(PROFILE, s, input, RANGES, r => this.vpc(input, r),
            r => CLIP_HIGH - this.zero(input, r), r => this.zero(input, r) - CLIP_LOW);
    }

    protected sendVertical(s: Settings, input: number): void {
        const set = F.Vertical.set, c = s.channel[input];
        this.ranges[input] = this.range(s, input);
        let p = set.channel(F.Vertical.EMPTY_PACK, input as Viewer.TwoChannels);
        p = set.enabled(p, this.taken(s, input));
        p = set.Range(p, this.ranges[input]);
        p = set.coupling(p, c.coupling as Viewer.CouplingDcAc);
        p = set.probe(p, c.probe as Viewer.Probe);
        p = set.input(p, F.InputKind.Analog);    // the lines are read here, from the codes
        this.atKeys.sent("on" + input, this.taken(s, input));
        this.atKeys.sent("volts" + input, this.ranges[input]);
        this.atKeys.sent("probe" + input, c.probe);
        this.atKeys.sent("coupling" + input, c.coupling);
        this.send("vertical" + input, conn => S.send_FNIRSI2C53T_Vertical(p, conn));
    }

    protected sendHorizontal(s: Settings): void {
        const set = F.Horizontal.set, stock = this.known?.ownFpga === false;
        const column = Math.round(s.position * SCREEN / COLUMNS);
        let p = set.time_base(F.Horizontal.EMPTY_PACK, TIME_BASE[s.timeDiv]);
        const at = stock ? Math.max(STOCK_COLUMN_MIN, Math.min(STOCK_COLUMN_MAX, column)) : column;
        p = set.trigger_column(p, at);
        this.atKeys.sent("timeDiv", TIME_BASE[s.timeDiv]);
        this.atKeys.sent("position", at);
        // the stock design takes no acquisition mode, not even Normal: a pack that names one is answered with a Problem
        if (!stock) {
            const name = PROFILE.acquires[s.acquire];
            const mode = name === "Peak" ? F.AcquireMode.Peak : name === "Average" ? F.AcquireMode.Average : F.AcquireMode.Normal;
            p = set.acquire(p, mode);
            this.atKeys.sent("acquire", mode);
        }
        this.timeBase = TIME_BASE[s.timeDiv];
        this.column = column;
        this.send("horizontal", c => S.send_FNIRSI2C53T_Horizontal(p, c));
    }

    protected sendTrigger(s: Settings, running?: boolean, mode = false): void {
        const set = F.Trigger.set, i = this.watched(s);
        let p = this.trig;
        if (mode) p = set.mode(p, s.triggerMode as Viewer.BasicTriggerMode);
        p = set.edge(p, s.edge as Viewer.Edge);
        p = set.source(p, i as Viewer.TwoChannels);
        const code = this.zero(i, this.ranges[i]) + this.level(s) / this.vpc(i, this.ranges[i]);
        const at = Math.max(LEVEL_MIN, Math.min(LEVEL_MAX, Math.round(code * 16)));
        p = set.level(p, at);
        this.atKeys.sent("edge", s.edge);
        this.atKeys.sent("source", i);
        this.atKeys.sent("level", at);
        if (mode) this.atKeys.sent("mode", s.triggerMode);
        if (running !== undefined) { p = set.running(p, running); this.runs = running; }
        this.trig = p;
        this.send("trigger", c => {
            if (!S.send_FNIRSI2C53T_Trigger(this.trig, c)) return false;
            this.trig = F.Trigger.EMPTY_PACK;
            return true;
        });
    }

    levelSpan(s: Settings): [number, number] {
        const i = this.watched(s), range = this.range(s, i), vpc = this.vpc(i, range), zero = this.zero(i, range);
        return [(LEVEL_MIN / 16 - zero) * vpc, (LEVEL_MAX / 16 - zero) * vpc];
    }

    // ------------------------------------------------------------------------------------ generator and meter

    generator(output: number): GeneratorState | undefined { return output === 0 ? this.gen : undefined; }

    setGenerator(output: number, want: Partial<GeneratorState>): void {
        if (output !== 0) return;
        const g = this.made ??= new F.Generator(), up = AdHoc.RoundingMode.HALF_UP; // a field not set holds no value
        if (want.on !== undefined) g.on = want.on;
        if (want.waveform !== undefined) g.waveform = want.waveform as F.Waveform;
        if (want.frequency_hz !== undefined) g.frequency_hz = Viewer.Hertz.fromNumber(Math.max(0.1, Math.min(25_000, want.frequency_hz)), up);
        if (want.amplitude_v !== undefined) g.amplitude_v = Viewer.GeneratorVolts.fromNumber(Math.max(0, Math.min(3.3, want.amplitude_v)), up);
        if (want.offset_v !== undefined) g.offset_v = Viewer.GeneratorVolts.fromNumber(Math.max(-3.3, Math.min(3.3, want.offset_v)), up);
        if (want.duty !== undefined) g.duty_percent = Math.max(10, Math.min(90, Math.round(want.duty * 100)));
        this.send("generator", c => {
            if (!S.send_FNIRSI2C53T_Generator(this.made!, 0, c)) return false; // the header tells the rate made: the instrument's
            this.made = undefined;
            return true;
        });
    }

    setTable(output: number, values: ArrayLike<number>): void {
        if (output !== 0 || !values.length) return;
        const wave = new F.GeneratorWave(), table = wave.table_new();
        for (let i = 0; i < GEN_TABLE; i++) table[i] = Math.max(0, Math.min(255, Math.round(values[i * values.length / GEN_TABLE | 0] * 255)));
        this.wave = table.slice();
        this.send("wave", c => S.send_FNIRSI2C53T_GeneratorWave(wave, c));
    }

    setMeter(want: { on?: boolean; measures?: string; range?: number }): void {
        const mode = want.measures === undefined ? -1 : INSTRUMENT.METER_FUNCTIONS!.indexOf(want.measures);
        if (want.on === false) { this.meterOn = false; this.scopeScreen(); return; }
        if (want.on) { this.meterOn = true; this.screen(F.DeviceMode.Meter); }
        if (want.measures === "Auto") { this.send("meter auto", c => S.send_FNIRSI2C53T_MeterAutoSelect(c)); return; }
        if (mode < 0) return;
        this.meter = F.Meter.set.mode(this.meter, mode as F.MeterMode);
        this.send("meter", c => {
            if (!S.send_FNIRSI2C53T_Meter(this.meter, c)) return false;
            this.meter = F.Meter.EMPTY_PACK;
            return true;
        });
    }

    // ------------------------------------------------------------------------------------ what the instrument offers

    private done(action: F.Done, make: (conn: Usb) => boolean, ms?: number): Promise<void> {
        return this.ask(`done:${action}`, make, ms);
    }

    private panelSettings(): Setting[] {
        const p = this.panel, has = F.Panel.hasValue, get = F.Panel.get, set = F.Panel.set;
        const chosen = <V extends number>(name: string, options: string[], told: boolean, value: V,
            to: (w: F.Panel, v: V) => F.Panel): Setting =>
            ({ name, options, value: told ? value : undefined, set: v => this.change(w => to(w, v as V)) });
        const turned = (name: string, told: boolean, value: boolean, to: (w: F.Panel, v: boolean) => F.Panel): Setting =>
            ({ name, toggle: true, value: told ? +value : undefined, set: v => this.change(w => to(w, !!v)) });
        return [
            { name: "Brightness", min: 0, max: 100, unit: " %", value: this.backlight, set: v => this.setBacklight(v) },
            chosen("Auto power off", ["Never", "5 min", "10 min", "15 min", "30 min", "60 min"], has.auto_off(p), get.auto_off(p), set.auto_off),
            // a build without the FFT shows the trace only
            ...this.known?.spectrum ? [chosen("Screen view", ["Trace", "Spectrum", "Split", "Waterfall", "XY"], has.view(p), get.view(p), set.view)] : [],
            chosen("Active channel", ["CH1", "CH2"], has.active(p), get.active(p), set.active),
            turned("Math", has.math(p), get.math(p), set.math),
            chosen("Math operation", ["A+B", "A-B", "A*B", "-A", "-B"], has.math_op(p), get.math_op(p), set.math_op),
            turned("Persistence", has.persistence(p), get.persistence(p), set.persistence),
            chosen("Info bars", ["Always", "Auto-hide", "Off"], has.bars(p), get.bars(p), set.bars),
            chosen("Theme", ["Dark Blue", "Classic Green", "High Contrast", "Night Red"], has.theme(p), get.theme(p), set.theme),
            chosen("Start screen", ["Oscilloscope", "Multimeter"], has.startup(p), get.startup(p), set.startup),
        ];
    }

    private refuseImage(image: Uint8Array): string | undefined {
        return image.length < MIN_FIRMWARE || image.length > MAX_FIRMWARE || image.length & 1 || !cortexImage(image) ?
            "This is not a firmware of this board" : undefined;
    }

    /** Into a slot of its flash, then installed from there: one update for the user. */
    private async update(image: Uint8Array, progress: (share: number) => void): Promise<void> {
        // an empty slot keeps what the other one holds; with none empty, the one the loader takes by itself
        const slot = this.slots && this.slots.b && !this.slots.a ? F.Slot.A : F.Slot.B;
        const pack = new Image(bytesSrc(image, progress)), crc = crc32(image);
        await this.done(F.Done.Action.UpdateFirmware, c => S.send_FNIRSI2C53T_UpdateFirmware(pack, crc, slot, c), 300_000);
        await this.done(F.Done.Action.InstallFirmware, c => S.send_FNIRSI2C53T_InstallFirmware(F.InstallFirmware.New.of(slot), c), 30_000);
    }

    readonly service: Service = {
        keys: { names: KEYS, long: false, press: key => this.send("key", c => S.send_FNIRSI2C53T_PressKey(F.PressKey.New.of(key as F.Key), c)) },
        actions: [
            { name: "Zero calibration", hold: true, note: "Short both probes to their ground clips before a zero calibration.",
                run: () => this.done(F.Done.Action.AutoZero, c => S.send_AutoZero(c), 300_000) },
            { name: "Save settings", run: () => this.done(F.Done.Action.SaveSettings, c => S.send_SaveSettings(c)) },
            { name: "Reset settings", hold: true, run: () => this.done(F.Done.Action.ResetSettings, c => S.send_ResetSettings(c)) },
            { name: "Beep", run: () => this.send("beep", c => S.send_Beep(Viewer.Beep.New.of(200), c)) },
            { name: "Power off", hold: true, run: () => this.send("off", c => S.send_PowerOff(c)) },
        ],
        settings: () => this.panelSettings(),
        firmware: {
            file: "firmware.bin",
            refuse: image => this.refuseImage(image),
            send: (image, progress) => this.update(image, progress),
        },
    };

    get firmware(): string | undefined { return this.known?.build; }

    info(): string[] {
        const i = this.known;
        if (!i) return [];
        const lines = [i.build, i.ownFpga ? "Own FPGA design" : "Stock FPGA design"];
        if (!i.captures) lines.push("This build takes no live captures");
        if (i.zero.some(zeros => zeros.includes(0))) lines.push(NO_ZERO);
        const h = this.health;
        if (h) lines.push(`Battery ${Viewer.BatteryVolts.toNumber(h.battery).toFixed(2)} V, ${h.battery_percent} %`);
        return lines;
    }
}

const on = S.OnReceived;
on.MeterSubscription.handlers.subscribe((p, c) => devices.get(c)?.onSubscription(p));
on.FNIRSI2C53T_Info.handlers.subscribe((p, c) => devices.get(c)?.onInfo(p));
on.FNIRSI2C53T_Health.handlers.subscribe((p, c) => devices.get(c)?.onHealth(p));
on.FNIRSI2C53T_Horizontal.handlers.subscribe((p, c) => devices.get(c)?.onHorizontal(p));
on.FNIRSI2C53T_Vertical.handlers.subscribe((p, c) => devices.get(c)?.onVertical(p));
on.FNIRSI2C53T_Trigger.handlers.subscribe((p, c) => devices.get(c)?.onTrigger(p));
on.FNIRSI2C53T_Generator.handlers.subscribe((p, header, c) => devices.get(c)?.onGenerator(p, header.actual_mhz32));
on.FNIRSI2C53T_MeterReading.handlers.subscribe((p, c) => devices.get(c)?.onReading(p));
on.FNIRSI2C53T_Problem.handlers.subscribe((p, c) => devices.get(c)?.onProblem(p));
on.FNIRSI2C53T_Frame.handlers.subscribe((p, c) => devices.get(c)?.onFrame(p));
on.FNIRSI2C53T_GeneratorWave.handlers.subscribe((p, c) => devices.get(c)?.onWave(p));
on.FNIRSI2C53T_Panel.handlers.subscribe((p, c) => devices.get(c)?.onPanel(p));
on.FNIRSI2C53T_Backlight.handlers.subscribe((p, c) => devices.get(c)?.onBacklight(p));
on.FNIRSI2C53T_FirmwareSlots.handlers.subscribe((p, c) => devices.get(c)?.onSlots(p));
on.FNIRSI2C53T_Done.handlers.subscribe((p, c) => devices.get(c)?.onDone(p));

export const driver: Driver = {
    links: [LINK],
    create: () => new F2c53t(),
    serial: { baudRate: 576000 },
};
