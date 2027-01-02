// The FNIRSI 2C23T as the screen sees it ( device.ts ). It sends the record of its converter as taken: ADC codes, 128 at
// 0 V, both channels interleaved, or the lowest and highest of each instant ( peak, chosen at the instrument ). On its
// slow time bases it rolls: points come as they are sampled, here they are a stream.

import Viewer from "../../../common/typescript/protocol/Viewer/gen/Viewer";
import Usb from "../../../common/typescript/protocol/Viewer/gen/FNIRSI2C23TLink/Connection";
import Usb_Actor0 from "../../../common/typescript/protocol/Viewer/gen/FNIRSI2C23TLink/Actor0";
import type AdHoc from "../../../common/typescript/protocol/Viewer/lib/AdHoc";
import { instrumentOf } from "../../../common/typescript/core/instrument.ts";
import { profileOf } from "../profile.ts";
import { COLUMNS, type Driver, type GeneratorState, type InstrumentFile, type Piece, type Profile, type Service, type Setting, type Settings, type Told, type Stream } from "../device.ts";
import { INPUTS, MEASURES, TwoFrame, TwoInput, cutLine, healthOf, meterReading, rangeFor, waveTold } from "./twoinput.ts";
import { channelTo, Follow, overlaid, placeOfRange, takenTo, timeTo, triggerTo } from "../follow.ts";
import { bytesSrc, cortexImage, crc32 } from "../link.ts";
import type { DriveData } from "../filepacks.ts";
import "../filepacks.ts";

import F = Viewer.FNIRSI2C23T_;

const S = Usb_Actor0.Start;
const RANGES = 9, CENTER = 128, LEVEL_MIN = 12, LEVEL_MAX = 243, ROLL_GAP = 255, GEN_TABLE = 256, POSITION_MAX = 120;
/** The first time base that rolls: 100 ms/div of hardware 4.0 and newer, else 50 ms/div. */
const rollFrom = (hw40: boolean): number => hw40 ? 19 : 18;
const PROBLEMS = [
    "The instrument is busy", "The instrument has no drive volume", "The directory of the instrument is full", "The drive of the instrument is full",
    "Writing to the drive failed", "Not with the screen the instrument shows", "No instrument at the gateway", "No such recording",
    "No capture yet", "No such file", "The firmware update failed",
];
const NOT_OURS = "This is not a firmware of this board";
/** Why an update did not go, by the Error of UpdateStatus. */
const UPDATE_ERRORS = [
    "The firmware update failed", "The firmware image does not fit the instrument", NOT_OURS, "The flash of the instrument failed",
    "The firmware image did not arrive whole", "The battery is too low to install: charge the instrument",
    "The boot logo of the instrument could not be kept",
];
/** As printed on the instrument, in the order of the protocol's Key. */
const KEYS = ["Move", "F2", "F3", "F4", "Auto", "Menu", "Left", "Right", "Up", "Down", "OK", "CH1", "CH2", "Save"];
/** The smallest firmware image the instrument takes, and the largest before hardware 4.0 and from it on. */
const MIN_FIRMWARE = 8192, MAX_FIRMWARE = 0x38000, MAX_FIRMWARE_40 = 0x79000;
/** The units of the meter, and what brings a reading to them. */
const UNITS: readonly (readonly [Viewer.Unit, number])[] = [
    [Viewer.Unit.None, 1], [Viewer.Unit.Volt, 1], [Viewer.Unit.Volt, 1e-3], [Viewer.Unit.Ampere, 1], [Viewer.Unit.Ampere, 1e-3],
    [Viewer.Unit.Ampere, 1e-6], [Viewer.Unit.Ohm, 1], [Viewer.Unit.Ohm, 1e3], [Viewer.Unit.Ohm, 1e6], [Viewer.Unit.Farad, 1],
    [Viewer.Unit.Farad, 1e-9], [Viewer.Unit.Farad, 1e-6], [Viewer.Unit.Farad, 1e-3], [Viewer.Unit.Celsius, 1], [Viewer.Unit.Fahrenheit, 1],
];

const LINK = new Usb().id;
const INSTRUMENT = instrumentOf(LINK)!;
const PROFILE: Profile = profileOf(INSTRUMENT, {
    acquires: ["Sample"], // the peak detector is chosen at the instrument only
    generators: [{
        name: "Generator", waveforms: INSTRUMENT.WAVEFORMS!, min_hz: 1, max_hz: 2_000_000, min_vpp: 0.1, max_vpp: 3.3, step_v: 0.1,
        offset: false, duty: true, table: GEN_TABLE,
        duty_shapes: ["Square", "Triangle", "SinkerPulse"], // what its firmware builds with a duty ( siggen.c )
    }],
});

interface Info { hw40: boolean; version: string; mv: [Float32Array, Float32Array] }

class RollStream implements Stream {
    readonly step: number[] = [];
    readonly low: number[] = [];
    readonly high: number[] = [];
    readonly logic: number;
    constructor(readonly rate_hz: number, private readonly interval_ms: number, readonly inputs: number[], logic: number,
        private readonly mv: readonly number[]) {
        this.logic = logic;
        mv.forEach((m, k) => {
            this.step[k] = m / 1000;
            this.low[k] = -CENTER * m / 1000;
            this.high[k] = (255 - CENTER) * m / 1000;
        });
    }
    start(probe: (input: number) => number): Viewer.StreamStart {
        const s = new Viewer.StreamStart();
        s.tick_hz = 1000;
        s.period = this.interval_ms;
        s.format = Viewer.SampleFormat.U8;
        s.divisor = 1;
        s.lines = 0;
        s.width = 0;
        const slots = s.slots_new(this.inputs.length);
        this.inputs.forEach((input, k) => {
            const slot = new Viewer.Slot();
            slot.channel = input;
            slot.kind = Viewer.SlotKind.Value;
            slot.nv_per_code = Math.round(this.mv[k] * 1e6);
            slot.zero_q8 = CENTER * 256;
            slot.probe_tenths = Math.round(probe(input) * 10);
            slot.delay = 0;
            slots[k] = slot;
        });
        return s;
    }
}

const devices = new WeakMap<Usb, F2c23t>();

class Image extends F.UpdateFirmware {
    constructor(private readonly source: AdHoc.BytesSrc) { super(); }
    protected override image_() { return this.source; }
    protected override _image_hasValue() { return true; }
}

class F2c23t extends TwoInput<Usb> {
    readonly profile = PROFILE;
    private known: Info | undefined;
    private health: Viewer.Health | undefined;
    private gen: GeneratorState | undefined;
    private held = false;                    // the meter holds its reading
    private lastRecord: { rate_hz: number; length: number } | undefined;
    /** Of each input, the range the instrument was last set to. */
    private readonly ranges = [4, 4];

    // the roll
    private rolling: RollStream | undefined;
    private rollKey = "";
    private base = 0;                        // the point the stream began with
    private next = 0;                        // the point expected
    private readonly lineHigh = [false, false];
    private readonly piece: Piece = { volts: [] };

    // fields asked for and not yet sent
    private trig: F.Trigger = F.Trigger.EMPTY_PACK;
    private meter: F.Meter = F.Meter.EMPTY_PACK;
    private made: F.Generator | undefined;
    private panelWish: F.Panel = F.Panel.EMPTY_PACK;

    /** The panel of the instrument as it told it. */
    private panel: F.Panel = F.Panel.EMPTY_PACK;
    /** The codes of its drawn waveform, as last sent or told. */
    private wave: Uint8Array | undefined;
    private updateError: string | undefined;
    private installing = false;

    constructor() { super(Usb); }

    protected opened(): void {
        devices.set(this.conn!, this);
        this.reset();
        this.send("state", c => S.send_GetState(c));
        this.sendSubscription();
    }

    protected override reset(): void {
        super.reset();
        this.known = this.health = this.gen = this.lastRecord = undefined;
        this.trig = F.Trigger.EMPTY_PACK;
        this.meter = F.Meter.EMPTY_PACK;
        this.made = undefined;
        this.panel = this.panelWish = F.Panel.EMPTY_PACK;
        this.wave = this.updateError = undefined;
        this.installing = false;
    }
    protected override closed(): void {
        this.endRoll();
        this.reset();
    }

    protected sendSubscription(): void {
        this.send("subscription", c => {
            const set = Viewer.MeterSubscription.set;
            let p = set.frames(Viewer.MeterSubscription.EMPTY_PACK, this.wantFrames || this.wantStream > 0);
            p = set.meter(p, true);
            p = set.settings(p, true);
            p = set.health(p, true);
            return S.send_MeterSubscription(p, c);
        });
        if (!this.wantFrames && !this.wantStream) this.endRoll();
    }

    // ------------------------------------------------------------------------------------ what arrives

    onSubscription(p: Viewer.MeterSubscription): void {
        if (Viewer.MeterSubscription.get.settings(p)) this.echoed = true;
        this.ready(this.known !== undefined);
    }

    onInfo(p: F.Info): void {
        const mv = (list: typeof p.raw_ch1_mv_per_code) => Float32Array.from({ length: RANGES }, (_, i) => list && i < list.size ? list.get(i) : 0);
        this.known = { hw40: p.hw40, version: `${p.version_year}.${p.version_month}.${p.version_patch}`, mv: [mv(p.raw_ch1_mv_per_code), mv(p.raw_ch2_mv_per_code)] };
        this.ready(true);
        this.emit("state");
    }

    onHealth(p: F.Health): void {
        const g = F.Health.get;
        this.health = healthOf(Viewer.BatteryVolts.toNumber(g.battery(p)) * 1000, g.charging(p), g.battery_percent(p));
        this.emit("health", this.health);
    }

    onHorizontal(p: F.Horizontal): void {
        const has = F.Horizontal.hasValue, get = F.Horizontal.get;
        if (has.time_div(p)) {
            const v = get.time_div(p) as number;
            this.atKeys.has("timeDiv", v, t => timeTo(t, { timeDiv: v }));
        }
        if (has.trigger_position(p)) {
            const v = get.trigger_position(p);
            this.atKeys.has("position", v, t => timeTo(t, { position: Math.max(0, Math.min(COLUMNS - 1, Math.round((v / POSITION_MAX / 2 + 0.5) * COLUMNS))) }));
        }
    }

    onVertical(p: F.Vertical): void {
        const has = F.Vertical.hasValue, get = F.Vertical.get, i = get.channel(p) as number;
        if (has.enabled(p)) {
            const v = !!get.enabled(p);
            this.atKeys.has("on" + i, v, t => takenTo(t, i, v));
        }
        if (has.volts_div(p)) { // the input range: the screen keeps its scale while that asks for it
            const v = get.volts_div(p) as number;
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
            const v = get.level(p);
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
        triggerTo(t, { level: (code - CENTER) * this.mv(i, this.ranges[i]) / 1000 });
    }

    onMeter(p: F.Meter): void {
        if (F.Meter.hasValue.hold(p)) this.held = !!F.Meter.get.hold(p);
    }

    onReading(p: F.MeterReading): void {
        const g = F.MeterReading.get, state = g.state(p), [unit, k] = UNITS[g.unit(p)] ?? UNITS[0];
        const has = state === F.MeterState.Value && F.MeterReading.hasValue.reading(p);
        this.emit("meter", meterReading(MEASURES[INSTRUMENT.METER_FUNCTIONS![g.mode(p)]] ?? Viewer.MeterFunction.Auto, unit,
            has ? Viewer.MeterValue.toNumber(g.reading(p)!) * k : undefined, state === F.MeterState.Open, this.held));
    }

    onGenerator(p: F.Generator): void {
        const g = this.gen ??= { on: false, waveform: 0, frequency_hz: 1000, amplitude_v: 3.3, offset_v: 0, duty: 0.5 };
        if (p.on_hasValue) g.on = p.on;
        if (p.waveform_hasValue) g.waveform = p.waveform as number;
        if (p.frequency_hz !== undefined) g.frequency_hz = p.frequency_hz;
        if (p.amplitude_dv_hasValue) g.amplitude_v = p.amplitude_dv / 10;
        if (p.duty_percent_hasValue) g.duty = p.duty_percent / 100;
        if (p.table) this.wave = waveTold(g, p.table, this.wave);   // told while the drawn waveform is the output's
        this.emit("state");
    }

    onPanel(p: F.Panel): void {
        this.panel = p;
        this.emit("state");
    }

    onUpdateStatus(p: F.UpdateStatus): void {
        const get = F.UpdateStatus.get, state = get.state(p);
        this.updateError = state === F.UpdateStatus.State.Failed ? UPDATE_ERRORS[get.error(p)] : undefined;
        if (!this.installing) return;
        if (this.updateError) this.refuse(this.updateError);
        else if (state === F.UpdateStatus.State.Applying) this.answer("installing");
    }

    onProblem(p: F.Problem): void {
        const code = F.Problem.get.code(p) as number;
        const why = code === F.Problem.Code.UpdateFailed && this.updateError || (PROBLEMS[code] ?? `Problem ${code}`);
        if (!this.refuse(why)) this.emit("problem", why);
    }

    onDone(action: F.Done): void { this.answer(`done:${action}`); }
    onZeroDone(ok: boolean): void { this.answer("zero", ok); }
    onScreenshot(): void { this.answer("picture"); }
    onCaptures(p: Viewer.Captures): void { this.answer("captures", p); }
    onCaptureData(p: DriveData): void { this.answer("data", p); }

    /** Millivolts a code of an input at a range; without the table of the instrument, 25 codes a division. */
    private mv(input: number, range: number): number {
        return this.known?.mv[input][range] || INSTRUMENT.UV_PER_DIV![range] / 25_000;
    }
    private mvOf(input: number, scale: F.Scale): number { return this.mv(input, F.Scale.get.volts_div(scale) as number); }
    /** Zero stays at code 128. */
    private range(s: Settings, input: number): number {
        return rangeFor(PROFILE, s, input, RANGES, r => this.mv(input, r) / 1000, () => 255 - CENTER, () => CENTER);
    }

    onFrame(p: F.Frame, sequence: number): void {
        this.endRoll();
        if (!this.wantFrames) return;            // the stream alone was asked for, and this is no roll
        const mono = p.mono_hasValue ? p.mono as number : undefined, peak = p.peak, each = peak ? 2 : 1;
        const scales = [p.ch1, p.ch2];
        const bytes = p.samples && p.samples.array().subarray(0, p.samples.size);
        const bits = p.logic && p.logic.array().subarray(0, p.logic.size);
        const both = mono === undefined;
        const n = bytes ? both ? (bytes.length / (2 * each) | 0) * each : bytes.length : bits ? bits.length * (both ? 4 : 8) : 0;
        if (!n) return;
        const f = new TwoFrame();
        this.rooms.next();
        for (const i of INPUTS) {
            const scale = scales[i];
            if (scale === undefined || !both && mono !== i) continue;
            const mv = this.mvOf(i, scale), step = mv / 1000, volts = f.volts[i] = this.rooms.of(i, n);
            f.inputs |= 1 << i;
            f.step[i] = step;
            f.low[i] = -CENTER * step;
            f.high[i] = (255 - CENTER) * step;
            if (bytes) {
                let codes = bytes;
                if (both) {
                    codes = new Uint8Array(n);
                    if (peak) for (let j = 0, at = i; j < n; j += 2, at += 4) { codes[j] = bytes[at]; codes[j + 1] = bytes[at + 2]; } // min CH1, min CH2, max CH1, max CH2
                    else for (let j = 0, at = i; j < n; j++, at += 2) codes[j] = bytes[at];
                }
                for (let j = 0; j < n; j++) volts[j] = (codes[j] - CENTER) * step;
                f.taken[i] = { codes, format: Viewer.SampleFormat.U8, divisor: 1, nv_per_code: mv * 1e6, zero_q8: CENTER * 256 };
            } else { // logic lines only, as bits: a 3.3 V input
                const at = both ? 2 : 1, first = both ? i : 0, high = 3.3 / this.factor(i);
                for (let j = 0; j < n; j++) { const b = j * at + first; volts[j] = bits![b >> 3] >> (b & 7) & 1 ? high : 0; }
            }
        }
        f.peak = peak;
        // sample_interval_ns and trigger_index count the numbers of a channel: with peak detect an instant ( a bin of
        // the instrument, two intervals long ) has two of them, the lowest and the highest
        f.rate_hz = 1e9 / p.sample_interval_ns;
        f.triggered = p.trigger_index !== undefined;
        f.triggerIndex = f.triggered ? p.trigger_index! : n >> 1;
        f.record = sequence;
        this.lastRecord = { rate_hz: f.rate_hz / each, length: n / each };
        this.cut(f);
        if (this.runs !== p.running) { this.runs = p.running; this.emit("state"); }
        this.emit("frame", f);
    }

    // ------------------------------------------------------------------------------------ the roll, as a stream

    private endRoll(): void {
        if (!this.rolling) return;
        this.rolling = undefined;
        this.rollKey = "";
        this.emit("stream", new RollStream(0, 1, [], 0, []));
    }

    onRoll(p: F.Roll): void {
        const lists = [p.ch1_samples, p.ch2_samples], scales = [p.ch1, p.ch2];
        const inputs = INPUTS.filter(i => lists[i] !== undefined && scales[i] !== undefined) as number[];
        if (!inputs.length || !p.interval_ms) return;
        const codes = inputs.map(i => lists[i]!.array().subarray(0, lists[i]!.size));
        const ranges = p.ranges && p.ranges.array().subarray(0, p.ranges.size);
        const mv = inputs.map(i => this.mvOf(i, scales[i]!));
        const n = codes[0].length, first = p.first;
        let lines = 0;
        for (const i of inputs) if ((this.last?.lines ?? 0) >>> i & 1) lines |= 1 << i;
        const key = `${p.interval_ms} ${lines} ${inputs.join()} ${mv.join()}`;
        if (!this.rolling || key !== this.rollKey || first < this.next) {
            this.rollKey = key;
            this.base = this.next = first;
            this.rolling = new RollStream(1000 / p.interval_ms, p.interval_ms, inputs, lines, mv);
            for (const i of inputs) this.lineHigh[i] = false;
            this.emit("stream", this.rolling);
        } else if (first > this.next) this.emit("lost", first - this.next, this.next - this.base);
        this.next = first + n;
        // runs of sampled points, and the gaps between them
        for (let from = 0; from < n;) {
            const gap = ranges?.[from] === ROLL_GAP;
            let to = from + 1;
            while (to < n && (ranges?.[to] === ROLL_GAP) === gap) to++;
            if (gap) this.emit("lost", to - from, first + from - this.base);
            else this.rollRun(inputs, codes, ranges, mv, lines, from, to, first + from - this.base);
            from = to;
        }
    }

    private rollRun(inputs: number[], codes: Uint8Array[], ranges: Uint8Array | undefined, mv: number[], lines: number,
        from: number, to: number, first: number): void {
        const n = to - from, k = inputs.length, out = this.piece;
        const raw = new Uint8Array(n * k), logic = lines ? new Uint16Array(n) : undefined;
        this.rooms.next();
        inputs.forEach((input, e) => {
            const volts = out.volts[e] = this.rooms.of(e, n), list = codes[e], known = this.known?.mv[input];
            for (let j = 0; j < n; j++) {
                const range = ranges ? (input ? ranges[from + j] >> 4 : ranges[from + j] & 15) - 1 : -1;
                const code = list[from + j];
                raw[j * k + e] = code;
                volts[j] = (code - CENTER) * (known?.[range] || mv[e]) / 1000;
            }
            if (logic && lines >>> input & 1)
                this.lineHigh[input] = cutLine(volts, this.thresholds[input], 2 * mv[e] / 1000, (1 << input), logic, this.lineHigh[input]);
        });
        out.volts.length = k;
        out.logic = logic;
        out.codes = raw;
        this.emit("piece", out, first);
    }

    override get stream_hz(): number { return this.rolling?.rate_hz ?? 0; }

    override streamRates(s: Settings): { hz: number; eight: boolean }[] {
        if (!this.known || s.timeDiv < rollFrom(this.known.hw40)) return [];
        const interval = Math.max(1, Math.round(PROFILE.tdiv_ns[s.timeDiv] * PROFILE.divisions_x / 300 / 1e6)); // 300 points a screen
        return [{ hz: 1000 / interval, eight: true }];
    }

    get record(): { rate_hz: number; length: number } | undefined { return this.lastRecord; }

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
            if (!S.send_FNIRSI2C23T_Panel(this.panelWish, c)) return false;
            this.panelWish = F.Panel.EMPTY_PACK;
            return true;
        });
    }

    protected sendVertical(s: Settings, input: number): void {
        const set = F.Vertical.set, c = s.channel[input];
        this.ranges[input] = this.range(s, input);
        let p = set.channel(F.Vertical.EMPTY_PACK, input as Viewer.TwoChannels);
        p = set.enabled(p, this.taken(s, input));
        p = set.volts_div(p, this.ranges[input] as F.VoltsDiv);
        p = set.probe(p, c.probe as Viewer.Probe);
        p = set.coupling(p, c.coupling as Viewer.CouplingAcDc);
        p = set.logic(p, false);                 // the lines are read here, from the codes
        this.atKeys.sent("on" + input, this.taken(s, input));
        this.atKeys.sent("volts" + input, this.ranges[input]);
        this.atKeys.sent("probe" + input, c.probe);
        this.atKeys.sent("coupling" + input, c.coupling);
        this.send("vertical" + input, conn => S.send_FNIRSI2C23T_Vertical(p, conn));
    }

    protected sendHorizontal(s: Settings): void {
        const set = F.Horizontal.set;
        let p = set.time_div(F.Horizontal.EMPTY_PACK, s.timeDiv as F.TimeDiv);
        // ±120 of the instrument are the edges of its screen
        const at = Math.max(-POSITION_MAX, Math.min(POSITION_MAX, Math.round((s.position / COLUMNS - 0.5) * 2 * POSITION_MAX)));
        p = set.trigger_position(p, at);
        this.atKeys.sent("timeDiv", s.timeDiv);
        this.atKeys.sent("position", at);
        p = set.display(p, F.Display.YT);
        this.send("horizontal", c => S.send_FNIRSI2C23T_Horizontal(p, c));
    }

    protected sendTrigger(s: Settings, running?: boolean, mode = false): void {
        const set = F.Trigger.set, i = this.watched(s);
        let p = this.trig;
        if (mode) p = set.mode(p, s.triggerMode as F.TriggerMode);
        p = set.edge(p, s.edge as Viewer.Edge);
        p = set.source(p, i as Viewer.TwoChannels);
        const at = Math.max(LEVEL_MIN, Math.min(LEVEL_MAX, Math.round(this.level(s) * 1000 / this.mv(i, this.ranges[i])) + CENTER));
        p = set.level(p, at);
        this.atKeys.sent("edge", s.edge);
        this.atKeys.sent("source", i);
        this.atKeys.sent("level", at);
        if (mode) this.atKeys.sent("mode", s.triggerMode);
        if (running !== undefined) { p = set.running(p, running); this.runs = running; }
        this.trig = p;
        this.send("trigger", c => {
            if (!S.send_FNIRSI2C23T_Trigger(this.trig, c)) return false;
            this.trig = F.Trigger.EMPTY_PACK;
            return true;
        });
    }

    levelSpan(s: Settings): [number, number] {
        const i = this.watched(s), mv = this.mv(i, this.range(s, i));
        return [(LEVEL_MIN - CENTER) * mv / 1000, (LEVEL_MAX - CENTER) * mv / 1000];
    }

    // ------------------------------------------------------------------------------------ generator and meter

    generator(output: number): GeneratorState | undefined { return output === 0 ? this.gen : undefined; }

    setGenerator(output: number, want: Partial<GeneratorState>): void {
        if (output !== 0) return;
        const g = this.made ??= new F.Generator(); // a field not set holds no value
        if (want.on !== undefined) g.on = want.on;
        if (want.waveform !== undefined) g.waveform = want.waveform as F.Waveform;
        if (want.frequency_hz !== undefined) g.frequency_hz = Math.max(1, Math.min(2_000_000, Math.round(want.frequency_hz)));
        if (want.amplitude_v !== undefined) g.amplitude_dv = Math.max(1, Math.min(33, Math.round(want.amplitude_v * 10)));
        if (want.duty !== undefined) g.duty_percent = Math.max(1, Math.min(100, Math.round(want.duty * 100)));
        this.sendGenerator();
    }

    private sendGenerator(): void {
        this.send("generator", c => {
            if (!S.send_FNIRSI2C23T_Generator(this.made!, c)) return false;
            this.made = undefined; // the pack stays with the transmitter until it is out
            return true;
        });
    }

    setTable(output: number, values: ArrayLike<number>): void {
        if (output !== 0 || !values.length) return;
        const g = this.made ??= new F.Generator();
        const table = g.table_new();
        for (let i = 0; i < GEN_TABLE; i++) table[i] = Math.max(0, Math.min(255, Math.round(values[i * values.length / GEN_TABLE | 0] * 255)));
        this.wave = table.slice();
        this.sendGenerator();
    }

    setMeter(want: { on?: boolean; measures?: string; range?: number }): void {
        const mode = want.measures === undefined ? -1 : INSTRUMENT.METER_FUNCTIONS!.indexOf(want.measures);
        if (want.on === false) { this.meterOn = false; this.scopeScreen(); return; }
        if (want.on) { this.meterOn = true; this.screen(F.DeviceMode.Meter); }
        if (mode < 0) return;
        this.meter = F.Meter.set.mode(this.meter, mode as F.MeterMode);
        this.send("meter", c => {
            if (!S.send_FNIRSI2C23T_Meter(this.meter, c)) return false;
            this.meter = F.Meter.EMPTY_PACK;
            return true;
        });
    }

    // ------------------------------------------------------------------------------------ what the instrument offers

    private done(action: F.Done, make: (conn: Usb) => boolean, ms?: number): Promise<void> {
        return this.ask(`done:${action}`, make, ms);
    }

    private async zeroCalibration(): Promise<void> {
        this.meterOn = false;
        this.scopeScreen(); // it is taken on the oscilloscope
        if (!await this.ask<boolean>("zero", c => S.send_AutoZero(c), 300_000))
            throw new Error("Auto zero failed: short the input and try again");
    }

    private panelSettings(): Setting[] {
        const p = this.panel, has = F.Panel.hasValue, get = F.Panel.get, set = F.Panel.set;
        return [
            { name: "Brightness", min: 1, max: 5, value: has.brightness(p) ? get.brightness(p)! + 1 : undefined, set: v => this.change(w => set.brightness(w, v - 1)) },
            { name: "Beep volume", min: 0, max: 4, value: has.beep_volume(p) ? get.beep_volume(p) : undefined, set: v => this.change(w => set.beep_volume(w, v)) },
            { name: "Auto power off", options: ["Never", "10 min", "20 min", "30 min"], value: has.sleep(p) ? get.sleep(p) : undefined, set: v => this.change(w => set.sleep(w, v as F.SleepAfter)) },
            { name: "Start screen", options: ["Main menu", "Multimeter", "Oscilloscope", "Generator"], value: has.startup(p) ? get.startup(p) : undefined, set: v => this.change(w => set.startup(w, v as F.StartScreen)) },
        ];
    }

    /** The capture files of the drive, a page of the list. */
    private async list(): Promise<{ files: InstrumentFile[]; free: number; older: boolean }> {
        const told = await this.ask<Viewer.Captures>("captures", c => S.send_ListCaptures(0, c));
        const files: InstrumentFile[] = [];
        for (let i = 0, n = told.raw_files?.size ?? 0; i < n; i++) {
            const entry = told.filesˑ(i), number = Viewer.CaptureEntry.get.file_number(entry);
            files.push({ id: String(number), name: `CAP${String(number).padStart(4, "0")}.ADH`, bytes: Viewer.CaptureEntry.get.bytes(entry) });
        }
        return { files, free: told.free_bytes, older: told.older > 0 };
    }

    /** Images of the two hardware targets differ in where they begin: the reset handler stands right after the vectors. */
    private refuseImage(image: Uint8Array): string | undefined {
        const hw40 = this.known?.hw40;
        if (image.length < MIN_FIRMWARE || image.length > (hw40 === false ? MAX_FIRMWARE : MAX_FIRMWARE_40) || !cortexImage(image)) return NOT_OURS;
        if (hw40 === undefined) return undefined;
        const at = new DataView(image.buffer, image.byteOffset).getUint32(4, true) - (hw40 ? 0x0800_7000 : 0x0800_8000);
        return at >= 0 && at < 0x1000 ? undefined : NOT_OURS;
    }

    private async update(image: Uint8Array, progress: (share: number) => void): Promise<void> {
        const pack = new Image(bytesSrc(image, progress)), crc = crc32(image);
        this.updateError = undefined;
        await this.done(F.Done.Action.UpdateFirmware, c => S.send_FNIRSI2C23T_UpdateFirmware(pack, crc, c), 300_000);
        // the instrument installs a moment later, and may refuse then: the battery, the boot logo
        this.installing = true;
        try {
            await this.ask("installing", () => true, 3000);
        } catch (e) {
            if (this.updateError) throw e; // else it went to install: the image is in and checked
        } finally {
            this.installing = false;
        }
    }

    readonly service: Service = {
        keys: { names: KEYS, long: true, press: (key, long) => this.send("key", c => S.send_FNIRSI2C23T_PressKey(F.PressKey.New.of(key as F.Key, long), c)) },
        files: {
            list: () => this.list(),
            read: async file => (await this.ask<DriveData>("data", c => S.send_ReadCapture(+file.id, c), 30_000)).file.bytes,
            remove: file => this.done(F.Done.Action.DeleteCapture, c => S.send_DeleteCapture(+file.id, c)),
            save: [
                { name: "Capture", run: () => this.done(F.Done.Action.SaveCapture, c => S.send_SaveCapture(c), 20_000) },
                { name: "Picture", run: () => this.ask<void>("picture", c => S.send_FNIRSI2C23T_Screenshot(c), 20_000) },
            ],
        },
        actions: [
            { name: "Zero calibration", hold: true, note: "Short both probes to their ground clips before a zero calibration.", run: () => this.zeroCalibration() },
            { name: "Save settings", run: () => this.send("save", c => S.send_SaveSettings(c)) },
            { name: "Beep", run: () => this.send("beep", c => S.send_Beep(Viewer.Beep.New.of(200), c)) },
            { name: "Power off", hold: true, run: () => this.send("off", c => S.send_PowerOff(c)) },
        ],
        settings: () => this.panelSettings(),
        firmware: {
            file: "F2C23T-*.bin",
            refuse: image => this.refuseImage(image),
            send: (image, progress) => this.update(image, progress),
        },
    };

    get firmware(): string | undefined { return this.known?.version; }

    info(): string[] {
        const i = this.known;
        if (!i) return [];
        const lines = [`Firmware ${i.version}`, i.hw40 ? "Hardware 4.0 or newer" : "Hardware before 4.0"];
        const h = this.health;
        if (h !== undefined) lines.push(`Battery ${(Viewer.Health.get.battery_mv(h)! / 1000).toFixed(2)} V, ${Viewer.Health.get.battery_percent(h)} %`);
        return lines;
    }
}

const on = S.OnReceived;
on.MeterSubscription.handlers.subscribe((p, c) => devices.get(c)?.onSubscription(p));
on.FNIRSI2C23T_Info.handlers.subscribe((p, c) => devices.get(c)?.onInfo(p));
on.FNIRSI2C23T_Health.handlers.subscribe((p, c) => devices.get(c)?.onHealth(p));
on.FNIRSI2C23T_Horizontal.handlers.subscribe((p, c) => devices.get(c)?.onHorizontal(p));
on.FNIRSI2C23T_Vertical.handlers.subscribe((p, c) => devices.get(c)?.onVertical(p));
on.FNIRSI2C23T_Trigger.handlers.subscribe((p, c) => devices.get(c)?.onTrigger(p));
on.FNIRSI2C23T_Meter.handlers.subscribe((p, c) => devices.get(c)?.onMeter(p));
on.FNIRSI2C23T_MeterReading.handlers.subscribe((p, c) => devices.get(c)?.onReading(p));
on.FNIRSI2C23T_Generator.handlers.subscribe((p, c) => devices.get(c)?.onGenerator(p));
on.FNIRSI2C23T_Problem.handlers.subscribe((p, c) => devices.get(c)?.onProblem(p));
on.FNIRSI2C23T_Frame.handlers.subscribe((p, header, c) => devices.get(c)?.onFrame(p, header.capture_sequence));
on.FNIRSI2C23T_Roll.handlers.subscribe((p, c) => devices.get(c)?.onRoll(p));
on.FNIRSI2C23T_Panel.handlers.subscribe((p, c) => devices.get(c)?.onPanel(p));
on.FNIRSI2C23T_UpdateStatus.handlers.subscribe((p, c) => devices.get(c)?.onUpdateStatus(p));
on.FNIRSI2C23T_Done.handlers.subscribe((p, _header, c) => devices.get(c)?.onDone(p));
on.FNIRSI2C23T_ZeroDone.handlers.subscribe((p, c) => devices.get(c)?.onZeroDone(p));
on.FNIRSI2C23T_ScreenshotSaved.handlers.subscribe(c => devices.get(c)?.onScreenshot());
on.Captures.handlers.subscribe((p, c) => devices.get(c)?.onCaptures(p));
on.CaptureData.handlers.subscribe((p, _header, c) => devices.get(c)?.onCaptureData(p as DriveData));

export const driver: Driver = {
    links: [LINK],
    create: () => new F2c23t(),
    serial: { baudRate: 115200 },
};
