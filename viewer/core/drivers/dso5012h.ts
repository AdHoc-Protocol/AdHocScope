// The FNIRSI 5012H as the screen sees it: the window of its record into volts, the panel into its settings groups. One
// analog input of 8 bits; the logic line is read from it. The instrument keeps 128K samples and sends the part the
// screen shows: a byte a sample, or the lowest and the highest of each block of a long window. It has no stream.

import Viewer from "../../../common/typescript/protocol/Viewer/gen/Viewer";
import Usb from "../../../common/typescript/protocol/Viewer/gen/DSO5012HLink/Connection";
import Actor0 from "../../../common/typescript/protocol/Viewer/gen/DSO5012HLink/Actor0";
import { profileOf } from "../profile.ts";
import { LinkDevice } from "../link.ts";
import { COLUMNS, UNITS_PER_DIV, type Device, type Driver, type Frame, type GeneratorState, type Profile, type Service, type Setting, type Settings, type Told } from "../device.ts";
import { AnalogLine, captureOf, middle, type Trace } from "./oneinput.ts";
import { channelTo, Follow, timeTo, triggerTo } from "../follow.ts";

import D = Viewer.DSO5012H_;

/** ADC code of 0 V with offset 0, the divider of the scale. */
const ZERO = 128, UNIT = 1024;
/** Of the offset and of the trigger level, pixels of the instrument from the centre: PX a division. */
const PX = 25, OFFSET_MAX = 250, LEVEL_MAX = 100;
/** The record and the sampling of the instrument. */
const MEMORY = 131072, BASE_PERIOD_NS = 8, MARGIN = 1024, POSITION_MAX_NS = 2_000_000_000;
/** A window of up to this many samples comes sample by sample; a longer one as lowest and highest of each block. */
const FULL = 32768, PAIRS = 4096;
/** Of a logic line, ADC codes: the hysteresis, the least swing whose middle is a threshold. */
const HYSTERESIS = 4, SWING = 6;
const PROBLEMS = ["No capture to read", "Stop the acquisition first", "The instrument is busy", "No such file", "Drive error",
    "No instrument at the gateway: only its recordings"];
/** The groups without which the panel is not pushed. */
const INFO = 1, VERTICAL = 2, TRIGGER = 4;

const PROFILE: Profile = profileOf(Viewer.Viewer_.Instruments.DSO5012H, { acquires: ["Sample"] });

/** A calibration as it is sent back: every field of it. */
function copyOf(c: D.Calibration): D.Calibration {
    const p = new D.Calibration();
    p.dac_zero = c.dac_zero;
    p.channel_delta = c.channel_delta;
    p.vs_mult = c.vs_mult?.slice();
    p.dac_mult = c.dac_mult?.slice();
    return p;
}

const clamp = (v: number, low: number, high: number) => Math.min(high, Math.max(low, Math.round(v)));
/** Volts at the input of one pixel of the instrument. */
const unitOf = (voltsDiv: number) => PROFILE.vdiv_mv[voltsDiv] / 1000 / PX;

/** The sample period the instrument takes for these settings, ns. */
function periodOf(timeDivNs: number, positionNs: number, rateLimit: number): number {
    const window = timeDivNs * PROFILE.divisions_x, away = Math.abs(positionNs);
    let period = BASE_PERIOD_NS * 2 ** rateLimit;
    while (Math.max(period * MARGIN + away + window / 2, window) >= MEMORY * period) period *= 2;
    return period;
}

class Dso5012h extends LinkDevice<Usb> implements Device {
    readonly profile = PROFILE;
    running: boolean | undefined;
    readonly stream_hz = 0;
    record: { rate_hz: number; length: number } | undefined;
    firmware: string | undefined;

    private told = 0;
    private isReady = false;
    private framesWanted = false;
    private status = "";
    private power = "";
    // of the panel
    private analog = true;
    private lineOn = false;
    private digital = false;
    private voltsDiv = 3;
    private timeDiv = 10;
    private column = COLUMNS / 2;
    private offset = 0;
    private level = 0;
    // of the instrument
    private rateLimit = 0;
    private periodNs = 0;
    private readonly uv: number[] = [];
    private instrumentThreshold = ZERO + 12;
    /** The middle of the last analog trace, volts at the input: the threshold of the line. */
    private middleVolts: number | undefined;
    /** The threshold the user set, volts at the input. */
    private mine: number | undefined;
    private readonly frameLine = new AnalogLine();
    private asked = "";

    private triggerWish = D.Trigger.EMPTY_PACK;
    private subscriptionWish: D.Subscription | undefined;
    /** The screen settings of the instrument, and what of them was changed here and is not sent yet. */
    private panel = D.Panel.EMPTY_PACK;
    private panelWish = D.Panel.EMPTY_PACK;
    /** The calibration as the instrument last told it; the one a reset of the settings has to give back. */
    private calibration: D.Calibration | undefined;
    private kept: D.Calibration | undefined;

    // the capture being received
    private head: D.Frame | undefined;
    private data: Uint8Array = new Uint8Array(0);
    private received = 0;
    private shown = true;
    private captures = 0;

    constructor() { super(Usb); }

    // ---- what else the instrument does

    readonly service: Service = {
        actions: [{ name: "Reset settings", hold: true, run: () => this.resetSettings() }],
        settings: () => this.panelSettings(),
        report: async () => this.report(),
    };

    private change(wish: (p: D.Panel) => D.Panel): void {
        this.panel = wish(this.panel);
        this.panelWish = wish(this.panelWish);
        this.send("panel", c => {
            if (!Actor0.Start.send_DSO5012H_Panel(this.panelWish, c)) return false;
            this.panelWish = D.Panel.EMPTY_PACK;
            return true;
        });
    }

    private panelSettings(): Setting[] {
        const p = this.panel, has = D.Panel.hasValue, get = D.Panel.get, set = D.Panel.set;
        return [
            { name: "Brightness", min: 0, max: 100, unit: " %", value: has.brightness(p) ? get.brightness(p) : undefined, set: v => this.change(w => set.brightness(w, v)) },
            { name: "Measurements", toggle: true, value: has.measurements(p) ? +get.measurements(p) : undefined, set: v => this.change(w => set.measurements(w, !!v)) },
        ];
    }

    /** The settings of the factory. The reset of the instrument puts back the calibration of the author of the firmware
        too, which does not fit another instrument: the one it had is written again, and this waits until the instrument
        tells it has it. */
    private async resetSettings(): Promise<void> {
        // one that was not confirmed is still the calibration of this instrument
        const kept = this.kept ??= this.calibration && copyOf(this.calibration);
        if (!kept) throw new Error("The instrument does not answer");
        let reset = false;
        await this.ask("calibration", c => (reset ||= Actor0.Start.send_ResetSettings(c)) && Actor0.Start.send_DSO5012H_Calibration(kept, c));
        this.kept = undefined;
    }

    /** The calibration the instrument keeps: it is only read. */
    private report(): string {
        const c = this.calibration;
        if (!this.connected || !c) throw new Error("The instrument does not answer");
        return [...this.info(), "Calibration", `DAC code of 0 V: ${c.dac_zero}`, `Second converter: ${c.channel_delta}`,
            "V/div: uv_scale ( millivolts a code x 1024 ), dac_mult ( DAC codes a pixel of offset x 1024 )",
            ...PROFILE.vdiv_mv.map((mv, i) => `${mv} mV/div: ${c.vs_mult?.[i]}, ${c.dac_mult?.[i]}`)].join("\n") + "\n";
    }

    protected override opened(): void {
        devices.set(this.conn!, this);
        this.atKeys.reset();
        this.told = 0;
        this.isReady = false;
        this.running = undefined;
        this.framesWanted = false;
        this.status = this.power = this.asked = "";
        this.record = undefined;
        this.head = undefined;
        this.periodNs = 0;
        this.rateLimit = 0;
        this.triggerWish = D.Trigger.EMPTY_PACK;
        this.subscriptionWish = undefined;
        this.panel = this.panelWish = D.Panel.EMPTY_PACK;
        this.calibration = this.kept = undefined;
        this.send("state", c => Actor0.Start.send_GetState(c));
        this.wish(w => w.health = true);
    }

    info(): string[] {
        return ["FNIRSI 5012H", ...this.firmware ? [`Firmware ${this.firmware}`] : [], ...this.status ? [this.status] : [],
            ...this.power ? [this.power] : []];
    }

    // ---- the scale: the calibration of the range, the offset put on by the converter of the instrument

    private uvOf(voltsDiv: number): number { return this.uv[voltsDiv] || PROFILE.vdiv_mv[voltsDiv] / PX * UNIT; }

    /** Volts at the input of code 0 and of one code. */
    private scale(uv: number, offset_mv: number): { zero: number; step: number } {
        return { step: uv / UNIT / 1000, zero: ((uv / 2 - ZERO * uv) / UNIT - offset_mv) / 1000 };
    }

    /** The threshold of the line in codes of the present range and offset. */
    private thresholdCode(): number {
        const at = this.mine ?? this.middleVolts;
        if (at === undefined) return this.instrumentThreshold;
        const { zero, step } = this.scale(this.uvOf(this.voltsDiv), this.offset * PROFILE.vdiv_mv[this.voltsDiv] / PX);
        return clamp(Math.round((at - zero) / step), 0, 255);
    }

    // ---- the panel

    private take(s: Settings): void {
        this.analog = !!(s.inputs & 1);
        this.lineOn = !!(s.lines & 1);
        this.digital = s.digital;
        const c = s.channel[0];
        this.voltsDiv = c.voltsDiv;
        this.offset = clamp(c.offset, -OFFSET_MAX, OFFSET_MAX);
        this.timeDiv = s.timeDiv;
        this.column = s.position;
        this.level = s.level;
    }

    /** What the keys of the instrument change. */
    private readonly atKeys = new Follow(told => this.emit("panel", told), (told, code) => this.levelTold(told, code));

    push(s: Settings, running: boolean): void {
        this.take(s);
        this.sendHorizontal();
        this.sendVertical(s);
        this.sendTrigger(s, running, true);
        this.askWindow();
    }

    /** The instrument has keys of its own: what it has is kept. */
    adopt(s: Settings): void {
        this.take(s);
        this.atKeys.adopt();
        this.askWindow(); // of what is sent to the page, not of what the instrument does
    }

    time(s: Settings): void {
        this.take(s);
        this.periodNs = 0; // the settings give it until a capture says otherwise
        this.sendHorizontal();
        this.sendVertical(s); // the line alone is the instrument's: its frames are then bits
        this.askWindow();
    }

    channel(s: Settings, _input: number): void {
        this.take(s);
        this.sendVertical(s);
        this.sendTrigger(s); // counted in pixels of the instrument: the range and the offset move it
    }

    trigger(s: Settings, o: { running?: boolean; mode?: boolean }): void {
        this.take(s);
        if (o.running !== undefined) this.running = o.running;
        this.sendTrigger(s, o.running, o.mode);
    }

    private positionNs(): number {
        return clamp((COLUMNS / 2 - this.column) * PROFILE.tdiv_ns[this.timeDiv] / UNITS_PER_DIV, -POSITION_MAX_NS, POSITION_MAX_NS);
    }

    private sendHorizontal(): void {
        let p = D.Horizontal.EMPTY_PACK;
        p = D.Horizontal.set.time_div(p, this.timeDiv as D.TimeDiv);
        const ns = Math.round(this.positionNs());
        p = D.Horizontal.set.position_ns(p, ns);
        this.atKeys.sent("timeDiv", this.timeDiv);
        this.atKeys.sent("position", ns);
        this.send("horizontal", c => Actor0.Start.send_DSO5012H_Horizontal(p, c));
    }

    private sendVertical(s: Settings): void {
        const alone = this.lineOn && !this.analog;
        let p = D.Vertical.EMPTY_PACK;
        this.atKeys.sent("volts", this.voltsDiv);
        this.atKeys.sent("offset", this.offset);
        this.atKeys.sent("coupling", s.channel[0].coupling);
        p = D.Vertical.set.volts_div(p, this.voltsDiv as D.VoltsDiv);
        p = D.Vertical.set.offset_px(p, this.offset);
        p = D.Vertical.set.coupling(p, s.channel[0].coupling as Viewer.CouplingDcAc);
        p = D.Vertical.set.logic(p, alone);
        if (alone) p = D.Vertical.set.threshold(p, this.thresholdCode());
        this.send("vertical", c => Actor0.Start.send_DSO5012H_Vertical(p, c));
    }

    private sendTrigger(s: Settings, running?: boolean, mode?: boolean): void {
        const unit = unitOf(this.voltsDiv);
        const px = this.digital ? (this.thresholdCode() - ZERO) * this.uvOf(this.voltsDiv) / UNIT / 1000 / unit
            : this.level / unit + this.offset;
        let w = this.triggerWish;
        w = D.Trigger.set.edge(w, s.edge as Viewer.EdgeBoth);
        const at = Math.round(clamp(px, -LEVEL_MAX, LEVEL_MAX));
        w = D.Trigger.set.level_px(w, at);
        this.atKeys.sent("edge", s.edge);
        this.atKeys.sent("level", at);
        if (mode) this.atKeys.sent("mode", s.triggerMode);
        if (mode) w = D.Trigger.set.mode(w, s.triggerMode as Viewer.BasicTriggerMode);
        if (running !== undefined) w = D.Trigger.set.running(w, running);
        this.triggerWish = w;
        this.send("trigger", c => {
            if (!Actor0.Start.send_DSO5012H_Trigger(this.triggerWish, c)) return false;
            this.triggerWish = D.Trigger.EMPTY_PACK;
            return true;
        });
    }

    levelSpan(s: Settings): [number, number] {
        const c = s.channel[0], unit = unitOf(c.voltsDiv), at = clamp(c.offset, -OFFSET_MAX, OFFSET_MAX);
        return [(-LEVEL_MAX - at) * unit, (LEVEL_MAX - at) * unit];
    }

    follow(_input: number, _swing_v: number): void { }
    forceTrigger(): void { }
    setMeter(_want: { on?: boolean; measures?: string; range?: number }): void { }
    generator(_output: number): GeneratorState | undefined { return undefined; }
    setGenerator(_output: number, _want: Partial<GeneratorState>): void { }
    setTable(_output: number, _values: ArrayLike<number>): void { }
    streamRates(_s: Settings): { hz: number; eight: boolean }[] { return []; }

    // ---- what the instrument sends by itself

    private wish(change: (w: D.Subscription) => void): void {
        change(this.subscriptionWish ??= new D.Subscription());
        this.send("subscription", c => {
            const w = this.subscriptionWish;
            if (w && !Actor0.Start.send_DSO5012H_Subscription(w, c)) return false;
            this.subscriptionWish = undefined;
            return true;
        });
    }

    /** Asks for the part of the record the screen shows, when it changed. */
    private askWindow(): void {
        if (!this.framesWanted) return;
        const tdiv = PROFILE.tdiv_ns[this.timeDiv], at = this.positionNs(), half = tdiv * PROFILE.divisions_x / 2;
        const period = this.periodNs || periodOf(tdiv, at, this.rateLimit);
        const first = clamp(Math.floor((at - half) / period) - 2, -MEMORY, MEMORY - 1);
        const count = clamp(Math.ceil(2 * half / period) + 4, 1, MEMORY);
        const peak = count <= FULL ? 1 : Math.min(4096, Math.ceil(count / PAIRS));
        const window = `${first} ${count} ${peak}`;
        if (window === this.asked) return;
        this.asked = window;
        this.wish(w => { w.frames = true; w.first = first; w.count = count; w.peak = peak; });
    }

    subscribe(want: { frames?: boolean; stream_hz?: number; stream_8_bit?: boolean; settings?: boolean }): void {
        const { frames, settings } = want;
        if (settings !== undefined) this.wish(w => w.settings = settings);
        if (frames === undefined) return;
        this.framesWanted = frames;
        this.asked = "";
        if (frames) this.askWindow();
        else this.wish(w => w.frames = false);
    }

    // ---- the packs

    private got(group: number): void {
        this.told |= group;
        if (!this.isReady && this.told === (INFO | VERTICAL | TRIGGER)) {
            this.isReady = true;
            this.emit("ready");
        }
    }

    onInfo(p: D.Info): void {
        this.firmware = `${D.Info.get.major(p)}.${D.Info.get.minor(p)}.${D.Info.get.patch(p)}`;
        this.status = D.Info.get.calibration_mode(p) ? "Calibration mode" : "";
        this.emit("state");
        this.got(INFO);
    }

    onHealth(p: D.Health): void {
        const mv = D.Health.get.battery_mv(p), charging = D.Health.get.charging(p);
        this.power = `Battery ${(mv / 1000).toFixed(2)} V${charging ? ", charging" : ""}`;
        let h = Viewer.Health.EMPTY_PACK;
        h = Viewer.Health.set.battery_mv(h, mv);
        h = Viewer.Health.set.charging(h, charging);
        this.emit("health", h);
        this.emit("state");
    }

    onCalibration(p: D.Calibration): void {
        this.calibration = p;
        const all = p.vs_mult;
        if (all) for (let i = 0; i < all.length; i++) this.uv[i] = all[i];
        if (this.kept && D.Calibration.equals(p, this.kept)) this.answer("calibration");
    }

    onPanel(p: D.Panel): void {
        this.panel = p;
        this.emit("state");
    }

    onHorizontal(p: D.Horizontal): void {
        const has = D.Horizontal.hasValue, get = D.Horizontal.get;
        if (has.time_div(p)) {
            const v = get.time_div(p) as number;
            this.atKeys.has("timeDiv", v, t => { this.timeDiv = v; this.rewindow(); timeTo(t, { timeDiv: v }); });
        }
        if (has.position_ns(p)) {
            const ns = get.position_ns(p);
            this.atKeys.has("position", ns, t => { // the screen column of the trigger point
                this.column = clamp(Math.round(COLUMNS / 2 - ns * UNITS_PER_DIV / PROFILE.tdiv_ns[this.timeDiv]), 0, COLUMNS - 1);
                this.rewindow();
                timeTo(t, { position: this.column });
            });
        }
        if (!D.Horizontal.hasValue.rate_limit(p) || D.Horizontal.get.rate_limit(p) === this.rateLimit) return;
        this.rateLimit = D.Horizontal.get.rate_limit(p);
        this.periodNs = 0;
        this.askWindow();
    }

    /** Another stretch of the memory is on the screen. */
    private rewindow(): void {
        this.periodNs = 0;
        this.askWindow();
    }

    onVertical(p: D.Vertical): void {
        const has = D.Vertical.hasValue, get = D.Vertical.get;
        if (has.volts_div(p)) {
            const v = get.volts_div(p) as number;
            this.atKeys.has("volts", v, t => { this.voltsDiv = v; channelTo(t, 0, { voltsDiv: v }); });
        }
        if (has.offset_px(p)) {
            const v = get.offset_px(p);
            this.atKeys.has("offset", v, t => { this.offset = v; channelTo(t, 0, { offset: v }); });
        }
        if (has.coupling(p)) {
            const v = get.coupling(p) as number;
            this.atKeys.has("coupling", v, t => channelTo(t, 0, { coupling: v }));
        }
        if (D.Vertical.hasValue.threshold(p)) this.instrumentThreshold = D.Vertical.get.threshold(p);
        this.got(VERTICAL);
    }

    onTrigger(p: D.Trigger): void {
        if (D.Trigger.hasValue.running(p)) {
            const running = D.Trigger.get.running(p);
            if (running !== this.running) {
                this.running = running;
                this.emit("state");
            }
        }
        const has = D.Trigger.hasValue, get = D.Trigger.get;
        if (has.edge(p)) {
            const v = get.edge(p) as number;
            this.atKeys.has("edge", v, t => triggerTo(t, { edge: v }));
        }
        if (has.mode(p)) {
            const v = get.mode(p) as number;
            this.atKeys.has("mode", v, t => triggerTo(t, { triggerMode: v }));
        }
        if (has.level_px(p)) {
            const v = get.level_px(p);
            this.atKeys.has("level", v, t => this.levelTold(t, v));
        }
        this.got(TRIGGER);
    }

    private levelTold(t: Told, px: number): void {
        if (this.digital) return; // the level is the threshold of the line then
        triggerTo(t, { level: (px - this.offset) * unitOf(this.voltsDiv) });
    }

    onProblem(p: D.Problem): void {
        const code = D.Problem.get.code(p) as number;
        this.emit("problem", PROBLEMS[code] ?? `Problem ${code}`);
    }

    /** A capture: its Samples follow. One that comes before the former one is complete replaces it. */
    onFrame(p: D.Frame): void {
        this.head = undefined;
        if (p.bytes > 2 * MEMORY) return;
        if (this.shown) {
            this.rooms.next();
            this.shown = false;
        }
        this.data = new Uint8Array(this.rooms.of(2, p.bytes + 3 >> 2).buffer, 0, p.bytes);
        this.received = 0;
        this.head = p;
        if (!p.bytes) this.complete();
    }

    onSamples(p: D.Samples, from: number): void {
        const head = this.head, list = p.data, n = list?.size ?? 0;
        if (!head || !n) return;
        if (from !== this.received || from + n > this.data.length) { this.head = undefined; return; } // not of this capture
        this.data.set(list!.array().subarray(0, n), from);
        if ((this.received += n) === this.data.length) this.complete();
    }

    private complete(): void {
        const head = this.head!, v = head.vertical, bytes = this.data;
        this.head = undefined;
        const bits = head.logic_samples, n = bits ?? bytes.length, each = head.peak, peak = each > 1;
        if (!v || !n || (bits === undefined ? !this.analog && !this.lineOn : !this.lineOn)) return;
        const { zero, step } = this.scale(v.uv_scale, v.offset_mv);
        this.uv[v.volts_div as number] ||= v.uv_scale;

        let volts: Float32Array | undefined, logic: Uint16Array | undefined, codes: Uint8Array | undefined;
        if (bits === undefined) {
            const m = middle(bytes, n, SWING);
            if (m) this.middleVolts = m.at * step + zero;
            if (this.analog) {
                codes = bytes;
                volts = this.rooms.of(0, n);
                for (let i = 0; i < n; i++) volts[i] = codes[i] * step + zero;
            }
        }
        if (this.lineOn) {
            logic = new Uint16Array(this.rooms.of(1, n + 1 >> 1).buffer, 0, n);
            if (bits !== undefined) for (let i = 0; i < n; i++) logic[i] = bytes[i >> 3] >> (i & 7) & 1;
            else {
                const t = this.thresholdCode();
                this.frameLine.begin();
                this.frameLine.read(bytes, n, t + HYSTERESIS, t - HYSTERESIS, t, logic);
            }
        }

        const period = head.sample_period_ns, first = head.first, record = ++this.captures, triggered = head.triggered;
        const rate = peak ? 2e9 / (each * period) : 1e9 / period;
        const triggerIndex = peak ? 2 * Math.round(-first / each) : -first;
        const frame: Frame = {
            rate_hz: rate, peak, triggerIndex, triggered,
            inputs: volts ? 1 : 0, volts: [volts], step: [step], low: [zero], high: [255 * step + zero],
            logic, lines: logic ? 1 : 0, boxcar: 1,
            capture: probe => {
                const trace: Trace | undefined = codes && {
                    codes, format: Viewer.SampleFormat.U8, divisor: 1, peak: peak ? 2 : 1,
                    nv_per_code: step * 1e9, zero_q8: -zero / step * 256, probe_tenths: probe(0) * 10,
                };
                // ticks are nanoseconds; the line is of the instants: of a pair, what it reached
                return captureOf(record, triggered, 1_000_000_000, first * period, each * period, trace,
                    peak ? logic?.filter((_, i) => i & 1) : logic);
            },
        };
        this.shown = true;
        const length = head.memory_last - head.memory_first + 1, taken = 1e9 / period;
        const changed = this.record?.rate_hz !== taken || this.record.length !== length;
        this.record = { rate_hz: taken, length };
        if (changed) this.emit("state");
        this.emit("frame", frame);
        // another period than the one asked for ( a capture kept from other settings ): the window follows it
        if (period !== this.periodNs) {
            this.periodNs = period;
            this.askWindow();
        }
    }
}

// The handlers of a link are one for all its connections: a pack goes to the device of its connection.
const devices = new WeakMap<Usb, Dso5012h>();
const on = Actor0.Start.OnReceived;
on.DSO5012H_Info.handlers.subscribe((p, c) => devices.get(c)?.onInfo(p));
on.DSO5012H_Health.handlers.subscribe((p, c) => devices.get(c)?.onHealth(p));
on.DSO5012H_Calibration.handlers.subscribe((p, c) => devices.get(c)?.onCalibration(p));
on.DSO5012H_Panel.handlers.subscribe((p, c) => devices.get(c)?.onPanel(p));
on.DSO5012H_Horizontal.handlers.subscribe((p, c) => devices.get(c)?.onHorizontal(p));
on.DSO5012H_Vertical.handlers.subscribe((p, c) => devices.get(c)?.onVertical(p));
on.DSO5012H_Trigger.handlers.subscribe((p, c) => devices.get(c)?.onTrigger(p));
on.DSO5012H_Problem.handlers.subscribe((p, c) => devices.get(c)?.onProblem(p));
on.DSO5012H_Frame.handlers.subscribe((p, c) => devices.get(c)?.onFrame(p));
on.DSO5012H_Samples.handlers.subscribe((p, h, c) => devices.get(c)?.onSamples(p, h.first_index));

export const driver: Driver = {
    links: [new Usb().id],
    create: () => new Dso5012h(),
    serial: { baudRate: 115200 },
};
