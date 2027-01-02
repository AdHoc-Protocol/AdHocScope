// The FNIRSI DSO-510 as the screen sees it: its captures and its stream into volts, the panel into its settings
// groups. One analog input of 8 bits, 25 codes a division; the logic line is read from it.

import Viewer from "../../../common/typescript/protocol/Viewer/gen/Viewer";
import Usb from "../../../common/typescript/protocol/Viewer/gen/DSO510Link/Connection";
import Actor0 from "../../../common/typescript/protocol/Viewer/gen/DSO510Link/Actor0";
import { profileOf } from "../profile.ts";
import { bytesSrc, cortexImage, crc32, LinkDevice } from "../link.ts";
import type { DriveData } from "../filepacks.ts";
import "../filepacks.ts"; // the producer of CaptureData
import type AdHoc from "../../../common/typescript/protocol/Viewer/lib/AdHoc";
import type { Device, Driver, Frame, GeneratorState, InstrumentFile, Piece, Profile, Service, Settings, Setting, Told, Stream } from "../device.ts";
import { AnalogLine, captureOf, middle, type Trace } from "./oneinput.ts";
import { channelTo, Follow, timeTo, triggerTo } from "../follow.ts";
import { MEASUREMENTS } from "../dsp.ts";

import D = Viewer.DSO510_;

/** ADC codes a division and the code of 0 V with offset 0. */
const PER_DIV = 25, ZERO = 128, OFFSET_MAX = 100;
/** Points of the custom waveform. */
const TABLE = 256;
/** Of a logic line: the least swing whose middle is a threshold, the least hysteresis, in codes. */
const SWING = 8, HYSTERESIS = 3;
/** Instants a second of the stream, by StreamRate. */
const RATES = [0, 1000, 2000, 5000, 10_000, 20_000, 50_000, 100_000, 200_000, 500_000];
const PROBLEMS = ["No capture to save", "The drive is full", "The drive is busy", "Drive error", "No such file",
    "Auto zero failed: short the input and try again", "The converter did not answer", "The instrument is busy",
    "The firmware image is damaged or not for this instrument", "Only over the USB cable",
    "Every place for a network client is taken: unpair first", "The instrument has no network",
    "Another client has taken the instrument", "The page was damaged on the way or is not one of the instrument",
    "No instrument at the gateway: only its recordings"];
/** The groups without which the panel is not pushed. */
const INFO = 1, TRIGGER = 2, GENERATOR = 4;

/** The keys of the front panel in the order of DSO510.Key. */
const KEYS = ["Power", "Run", "Up", "Down", "Mode", "Auto", "Wheel +", "Wheel ●", "Wheel −"];
/** The keys the firmware takes a long press of: to the others only a short one does anything. */
const HELD: ReadonlySet<number> = new Set([D.Key.Power, D.Key.Run, D.Key.Mode, D.Key.Auto]);
/** The keys the firmware repeats while they are held. */
const REPEATING: ReadonlySet<number> = new Set([D.Key.Up, D.Key.Down, D.Key.WheelLeft, D.Key.WheelRight]);
/** The largest firmware image the instrument takes ( DSO510.MAX_FIRMWARE_BYTES ). */
const MAX_FIRMWARE = 196_608;

/** A firmware on its way to the instrument. */
class Image extends Viewer.DSO510_.UpdateFirmware {
    constructor(private readonly source: AdHoc.BytesSrc) { super(); }
    protected override image_() { return this.source; }
    protected override _image_hasValue() { return true; }
}

const whole = profileOf(Viewer.Viewer_.Instruments.DSO510);
const PROFILE: Profile = {
    ...whole, acquires: ["Sample"], firmware_update: false, // that one is of a boot loader; this instrument takes it over the link, see Dso510.service
    generators: whole.generators.map(g => ({ ...g, offset: true, duty: true, duty_shapes: ["Square"], step_v: 0.1, table: TABLE })),
};

const clamp = (v: number, low: number, high: number) => Math.min(high, Math.max(low, Math.round(v)));
/** Volts of one code at the input. */
const stepOf = (voltsDiv: number) => PROFILE.vdiv_mv[voltsDiv] / 1000 / PER_DIV;

/** The threshold of the line, in codes, and its hysteresis. */
class Threshold {
    at: number | undefined;
    private half = HYSTERESIS >> 1;
    private width = HYSTERESIS;

    take(codes: ArrayLike<number>, n: number, zero: number, own?: number): void {
        const m = own === undefined ? middle(codes, n, SWING) : undefined;
        if (own !== undefined) {
            this.at = own;
            this.width = HYSTERESIS;
        } else if (m) {
            this.at = m.at;
            this.width = Math.max(HYSTERESIS, m.swing >> 3);
        } else {
            this.at ??= Math.min(255, zero + 12);
            this.width = HYSTERESIS;
        }
        this.half = this.width >> 1;
    }

    read(line: AnalogLine, codes: ArrayLike<number>, n: number, out: Uint16Array): void {
        const up = this.at! + this.half, down = up - this.width;
        line.read(codes, n, up + 1, down, ((up + down) >> 1) + 1, out);
    }
}

class Dso510 extends LinkDevice<Usb> implements Device {
    readonly profile = PROFILE;
    running: boolean | undefined;
    stream_hz = 0;
    record: { rate_hz: number; length: number } | undefined;
    firmware: string | undefined;

    private told = 0;
    private isReady = false;
    private analog = true;
    private lineOn = false;
    private digital = false;
    private offset = 0;
    private voltsDiv = 5;
    private smoothing = 0;
    private level = 0;
    /** What the keys of the instrument change. A running stream starts anew once the screen has the inputs told. */
    private readonly atKeys = new Follow(told => { this.emit("panel", told); this.restream(); }, (told, code) => this.levelTold(told, code));
    private captures = 0;
    private gen: GeneratorState | undefined;
    private status: string[] = [];
    private power = "";
    private readonly frameLine = new AnalogLine();
    private readonly streamLine = new AnalogLine();
    private readonly threshold = new Threshold();
    /** The threshold the user set for the line, volts at the input. */
    private own: number | undefined;
    /** The level of the digital trigger the instrument was last told. */
    private sentLevel = -1;

    private triggerWish = D.Trigger.EMPTY_PACK;
    private subscriptionWish = D.Subscription.EMPTY_PACK;
    private generatorWish: D.Generator | undefined;

    /** The rate of the stream asked for; of the running one the code of 0 V, volts of one code, what it carries. */
    private wantedRate = 0;
    private scale: { zero: number; step: number; analog: boolean; line: boolean } | undefined;
    private pieceVolts = new Float32Array(0);
    private pieceCodes = new Uint8Array(0);
    private pieceLine = new Uint16Array(0);

    /** The screen and power settings of the instrument, and what of them was changed here and is not sent yet. */
    private panel = D.Panel.EMPTY_PACK;
    private panelWish = D.Panel.EMPTY_PACK;

    constructor() { super(Usb); }

    // ---- what else the instrument does

    /** Sends a command that is answered with Done of `action`. */
    private done(action: D.Done.Action, make: (c: Usb) => boolean, ms?: number): Promise<void> {
        return this.ask(`done:${action}`, make, ms);
    }

    private change(wish: (p: D.Panel) => D.Panel): void {
        this.panel = wish(this.panel);
        this.panelWish = wish(this.panelWish);
        this.send("panel", c => {
            if (!Actor0.Start.send_DSO510_Panel(this.panelWish, c)) return false;
            this.panelWish = D.Panel.EMPTY_PACK;
            return true;
        });
    }

    private panelSettings(): Setting[] {
        const p = this.panel, has = D.Panel.hasValue, get = D.Panel.get, set = D.Panel.set;
        const slot = (name: string, value: number | undefined, to: (w: D.Panel, v: number) => D.Panel): Setting =>
            ({ name, options: MEASUREMENTS, value, set: v => this.change(w => to(w, v)) });
        return [
            { name: "Brightness", min: 0, max: 100, unit: " %", value: has.brightness(p) ? get.brightness(p) : undefined, set: v => this.change(w => set.brightness(w, v)) },
            { name: "Auto power off", options: ["Never", "5 min", "10 min", "30 min"], value: has.auto_off(p) ? get.auto_off(p) : undefined, set: v => this.change(w => set.auto_off(w, v as D.AutoOff)) },
            { name: "Screen view", options: ["Trace", "Spectrum"], value: has.view(p) ? get.view(p) : undefined, set: v => this.change(w => set.view(w, v as D.ScreenView)) },
            slot("Reading 1", has.slot1(p) ? get.slot1(p) : undefined, (w, v) => set.slot1(w, v as D.Measurement)),
            slot("Reading 2", has.slot2(p) ? get.slot2(p) : undefined, (w, v) => set.slot2(w, v as D.Measurement)),
            slot("Reading 3", has.slot3(p) ? get.slot3(p) : undefined, (w, v) => set.slot3(w, v as D.Measurement)),
        ];
    }

    /** The files of the drive, a page of the list at a time. */
    private async list(): Promise<{ files: InstrumentFile[]; free: number; older: boolean }> {
        const told = await this.ask<Viewer.Captures>("captures", c => Actor0.Start.send_ListCaptures(0, c));
        const files: InstrumentFile[] = [];
        for (let i = 0, n = told.raw_files?.size ?? 0; i < n; i++) {
            const entry = told.filesˑ(i), number = Viewer.CaptureEntry.get.file_number(entry);
            files.push({ id: String(number), name: `CAP${String(number).padStart(4, "0")}.ADH`, bytes: Viewer.CaptureEntry.get.bytes(entry) });
        }
        return { files, free: told.free_bytes, older: told.older > 0 };
    }

    readonly service: Service = {
        keys: {
            names: KEYS, long: true,
            repeats: REPEATING,
            press: (key, long) => {
                // A key the firmware has no long press for is pressed once when held: a long press of it does nothing.
                const press = long && HELD.has(key) ? Viewer.Press.Long : Viewer.Press.Short;
                this.send("key", c => Actor0.Start.send_DSO510_PressKey(D.PressKey.New.of(key as D.Key, press), c));
            },
        },
        files: {
            list: () => this.list(),
            read: async file => (await this.ask<DriveData>("data", c => Actor0.Start.send_ReadCapture(+file.id, c), 30_000)).file.bytes,
            remove: file => this.done(D.Done.Action.DeleteCapture, c => Actor0.Start.send_DeleteCapture(+file.id, c)),
            save: [{ name: "Capture", run: () => this.done(D.Done.Action.SaveCapture, c => Actor0.Start.send_SaveCapture(c), 20_000) }],
        },
        actions: [
            { name: "Zero calibration", hold: true, note: "Short the probe to its ground clip before a zero calibration.", run: () => this.done(D.Done.Action.AutoZero, c => Actor0.Start.send_AutoZero(c), 300_000) },
            { name: "Save settings", run: () => this.done(D.Done.Action.SaveSettings, c => Actor0.Start.send_SaveSettings(c)) },
            { name: "Reset settings", hold: true, run: () => this.done(D.Done.Action.ResetSettings, c => Actor0.Start.send_ResetSettings(c)) },
            { name: "Beep", run: () => this.send("beep", c => Actor0.Start.send_Beep(Viewer.Beep.New.of(200), c)) },
            { name: "Power off", hold: true, run: () => this.send("off", c => Actor0.Start.send_PowerOff(c)) },
        ],
        settings: () => this.panelSettings(),
        firmware: {
            file: "APP_DSO-510_*.bin",
            refuse: image => image.length > MAX_FIRMWARE || !cortexImage(image) ? "This is not a firmware of this board" : undefined,
            send: (image, progress) => {
                const pack = new Image(bytesSrc(image, progress)), crc = crc32(image);
                return this.done(D.Done.Action.UpdateFirmware, c => Actor0.Start.send_DSO510_UpdateFirmware(pack, crc, c), 120_000);
            },
        },
    };

    protected override opened(): void {
        devices.set(this.conn!, this);
        this.atKeys.reset();
        this.told = 0;
        this.isReady = false;
        this.running = undefined;
        this.stream_hz = this.wantedRate = 0;
        this.scale = undefined;
        this.record = undefined;
        this.gen = undefined;
        this.sentLevel = -1;
        this.triggerWish = D.Trigger.EMPTY_PACK;
        this.subscriptionWish = D.Subscription.EMPTY_PACK;
        this.generatorWish = undefined;
        this.send("state", c => Actor0.Start.send_GetState(c));
        this.wish(w => D.Subscription.set.health(w, true));
    }

    info(): string[] {
        return ["FNIRSI DSO-510", ...this.status, ...this.power ? [this.power] : []];
    }

    // ---- the panel

    private take(s: Settings): void {
        this.analog = !!(s.inputs & 1);
        this.lineOn = !!(s.lines & 1);
        this.digital = s.digital;
        const c = s.channel[0];
        this.own = c.threshold;
        this.offset = clamp(c.offset, -OFFSET_MAX, OFFSET_MAX);
        this.voltsDiv = c.voltsDiv;
        this.smoothing = c.smoothing;
        this.level = s.level;
    }

    push(s: Settings, running: boolean): void {
        this.take(s);
        this.sendHorizontal(s);
        this.sendVertical(s);
        this.sendLogic();
        this.sendTrigger(s, running, true);
    }

    /** The instrument has keys of its own: what it has is kept. */
    adopt(s: Settings): void {
        this.take(s);
        this.atKeys.adopt();
    }

    time(s: Settings): void {
        this.take(s);
        this.sendHorizontal(s);
        this.sendLogic();
        this.restream();
    }

    /** A running stream carries what is taken now. */
    private restream(): void {
        const now = this.scale;
        if (now && (now.analog !== this.analog || now.line !== this.lineOn)) this.beginStream(now.zero, now.step);
    }

    channel(s: Settings, _input: number): void {
        this.take(s);
        this.sendVertical(s);
        this.sendTrigger(s); // the level stays at its voltage
    }

    trigger(s: Settings, o: { running?: boolean; mode?: boolean }): void {
        this.take(s);
        if (o.running !== undefined) this.running = o.running;
        this.sendTrigger(s, o.running, o.mode);
    }

    private sendHorizontal(s: Settings): void {
        this.atKeys.sent("timeDiv", s.timeDiv);
        this.atKeys.sent("position", clamp(s.position, 0, 299));
        const p = D.Horizontal.New.of(s.timeDiv as D.TimeDiv, clamp(s.position, 0, 299));
        this.send("horizontal", c => Actor0.Start.send_DSO510_Horizontal(p, c));
    }

    private sendVertical(s: Settings): void {
        const ch = s.channel[0];
        this.atKeys.sent("volts", ch.voltsDiv);
        this.atKeys.sent("offset", this.offset);
        this.atKeys.sent("coupling", ch.coupling);
        this.atKeys.sent("probe", ch.probe);
        this.atKeys.sent("smoothing", ch.smoothing);
        const p = D.Vertical.New.of(ch.voltsDiv as Viewer.VoltsDiv, this.offset, ch.coupling as Viewer.CouplingAcDc, ch.probe as Viewer.Probe,
            ch.smoothing as D.Smoothing);
        this.send("vertical", c => Actor0.Start.send_DSO510_Vertical(p, c));
    }

    private sendLogic(): void {
        const inputs = !this.lineOn ? Viewer.Inputs.Analog : this.analog ? Viewer.Inputs.Mixed : Viewer.Inputs.Logic;
        const p = D.Logic.New.of(inputs, 0);
        this.atKeys.sent("inputs", inputs);
        this.send("logic", c => Actor0.Start.send_DSO510_Logic(p, c));
    }

    /** The code of the threshold the user set for the line, where one is set. */
    private ownCode(zero: number, step: number): number | undefined {
        return this.own === undefined ? undefined : clamp(Math.round(zero + this.own / step), 0, 255);
    }

    private triggerCode(): number {
        const zero = ZERO + this.offset;
        if (this.digital) return this.ownCode(zero, stepOf(this.voltsDiv)) ?? this.threshold.at ?? Math.min(255, zero + 12);
        return clamp(zero + this.level / stepOf(this.voltsDiv), 0, 255);
    }

    private sendTrigger(s: Settings, running?: boolean, mode?: boolean): void {
        let w = this.triggerWish;
        this.sentLevel = this.triggerCode();
        w = D.Trigger.set.edge(w, s.edge as Viewer.Edge);
        w = D.Trigger.set.level(w, this.sentLevel);
        this.atKeys.sent("edge", s.edge);
        this.atKeys.sent("level", this.sentLevel);
        if (mode) this.atKeys.sent("mode", s.triggerMode);
        if (mode) w = D.Trigger.set.mode(w, s.triggerMode as Viewer.BasicTriggerMode);
        if (running !== undefined) w = D.Trigger.set.running(w, running);
        this.triggerWish = w;
        this.flushTrigger();
    }

    private flushTrigger(): void {
        this.send("trigger", c => {
            if (!Actor0.Start.send_DSO510_Trigger(this.triggerWish, c)) return false;
            this.triggerWish = D.Trigger.EMPTY_PACK;
            return true;
        });
    }

    levelSpan(s: Settings): [number, number] {
        const c = s.channel[0], step = stepOf(c.voltsDiv), zero = ZERO + clamp(c.offset, -OFFSET_MAX, OFFSET_MAX);
        return [(0 - zero) * step, (255 - zero) * step];
    }

    follow(_input: number, _swing_v: number): void { }
    forceTrigger(): void { }
    setMeter(_want: { on?: boolean; measures?: string; range?: number }): void { }

    // ---- what the instrument sends by itself

    private wish(change: (w: D.Subscription) => D.Subscription): void {
        this.subscriptionWish = change(this.subscriptionWish);
        this.send("subscription", c => {
            if (!Actor0.Start.send_DSO510_Subscription(this.subscriptionWish, c)) return false;
            this.subscriptionWish = D.Subscription.EMPTY_PACK;
            return true;
        });
    }

    subscribe(want: { frames?: boolean; stream_hz?: number; stream_8_bit?: boolean; settings?: boolean }): void {
        const { frames, stream_hz, settings } = want;
        let rate: D.StreamRate | undefined;
        if (stream_hz !== undefined) {
            let i = 0;
            while (i < RATES.length - 1 && RATES[i + 1] <= stream_hz) i++;
            if (stream_hz > 0 && i === 0) i = 1;
            rate = i as D.StreamRate;
            this.wantedRate = RATES[i];
            if (rate === 0) this.endStream();
            else this.stream_hz = RATES[i];
        }
        this.wish(w => {
            if (frames !== undefined) w = D.Subscription.set.frames(w, frames);
            if (settings !== undefined) w = D.Subscription.set.settings(w, settings);
            if (rate !== undefined) w = D.Subscription.set.samples(w, rate);
            return w;
        });
    }

    streamRates(_s: Settings): { hz: number; eight: boolean }[] {
        return RATES.slice(1).map(hz => ({ hz, eight: false }));
    }

    // ---- the generator

    generator(output: number): GeneratorState | undefined { return output === 0 ? this.gen : undefined; }

    setGenerator(output: number, want: Partial<GeneratorState>): void {
        if (output !== 0) return;
        const now = this.gen ?? { on: false, waveform: 0, frequency_hz: 1000, amplitude_v: 1, offset_v: 1.5, duty: 0.5 };
        const g = this.gen = { ...now, ...want, actual_hz: want.frequency_hz === undefined ? now.actual_hz : undefined };
        const p = this.generatorWish ??= new D.Generator();
        const dc = PROFILE.generators[0].waveforms[g.waveform] === "DC";
        if (want.on !== undefined) p.on = want.on;
        if (want.waveform !== undefined) p.waveform = want.waveform as D.Waveform;
        if (want.frequency_hz !== undefined) p.frequency_hz = clamp(want.frequency_hz, 1, 50_000);
        if (want.amplitude_v !== undefined) p.amplitude_dv = clamp(want.amplitude_v * 10, 1, 30);
        if (want.offset_v !== undefined) {
            if (dc) p.dc_level_dv = clamp(want.offset_v * 10, 0, 31);
            else p.offset_dv = clamp(want.offset_v * 10, 0, 31);
        }
        if (want.duty !== undefined) p.duty_percent = clamp(want.duty * 100, 1, 99);
        this.send("generator", c => {
            const w = this.generatorWish;
            if (w && !Actor0.Start.send_DSO510_Generator(w, 0, c)) return false;
            this.generatorWish = undefined;
            return true;
        });
        this.emit("state");
    }

    setTable(output: number, values: ArrayLike<number>): void {
        if (output !== 0 || !values.length) return;
        const p = new D.Generator(), table = p.table_new(), n = values.length;
        for (let i = 0; i < TABLE; i++) {
            const at = i * n / TABLE, k = at | 0, a = values[k], b = values[(k + 1) % n];
            table[i] = clamp((a + (b - a) * (at - k)) * 255, 0, 255);
        }
        if (this.gen) this.gen.table = Float32Array.from(values);
        this.send("table", c => Actor0.Start.send_DSO510_Generator(p, 0, c));
    }

    // ---- the packs

    private got(group: number): void {
        this.told |= group;
        if (!this.isReady && this.told === (INFO | TRIGGER | GENERATOR)) {
            this.isReady = true;
            this.emit("ready");
        }
    }

    onInfo(p: D.Info): void {
        const get = D.Info.get;
        this.firmware = `${get.major(p)}.${get.minor(p)}.${get.patch(p)}`;
        this.status = [`Firmware ${this.firmware}`,
            `${get.factory_cal(p) ? "Factory calibration" : "No factory calibration"}${get.auto_zeroed(p) ? ", zeroed" : ""}`];
        this.emit("state");
        this.got(INFO);
    }

    onHealth(p: D.Health): void {
        const mv = D.Health.get.battery(p), percent = D.Health.get.battery_percent(p);
        this.power = `Battery ${(mv / 1000).toFixed(2)} V, ${percent} %`;
        let h = Viewer.Health.EMPTY_PACK;
        h = Viewer.Health.set.battery_mv(h, Math.max(0, mv));
        h = Viewer.Health.set.battery_percent(h, percent);
        this.emit("health", h);
        this.emit("state");
    }

    onHorizontal(p: D.Horizontal): void {
        const has = D.Horizontal.hasValue, get = D.Horizontal.get;
        if (has.time_div(p)) {
            const v = get.time_div(p) as number;
            this.atKeys.has("timeDiv", v, t => timeTo(t, { timeDiv: v }));
        }
        if (has.trigger_position(p)) {
            const v = get.trigger_position(p);
            this.atKeys.has("position", v, t => timeTo(t, { position: v }));
        }
    }

    onVertical(p: D.Vertical): void {
        const has = D.Vertical.hasValue, get = D.Vertical.get;
        if (has.volts_div(p)) {
            const v = get.volts_div(p) as number;
            this.atKeys.has("volts", v, t => { this.voltsDiv = v; channelTo(t, 0, { voltsDiv: v }); });
        }
        if (has.offset(p)) {
            const v = get.offset(p);
            this.atKeys.has("offset", v, t => { this.offset = v; channelTo(t, 0, { offset: v }); });
        }
        if (has.coupling(p)) {
            const v = get.coupling(p) as number;
            this.atKeys.has("coupling", v, t => channelTo(t, 0, { coupling: v }));
        }
        if (has.probe(p)) {
            const v = get.probe(p) as number;
            this.atKeys.has("probe", v, t => channelTo(t, 0, { probe: v }));
        }
        if (has.smoothing(p)) {
            const v = get.smoothing(p) as number;
            this.atKeys.has("smoothing", v, t => channelTo(t, 0, { smoothing: v }));
        }
    }

    /** The inputs can be chosen in the menu of the instrument too. */
    onLogic(p: D.Logic): void {
        if (!D.Logic.hasValue.inputs(p)) return;
        const v = D.Logic.get.inputs(p) as number;
        this.atKeys.has("inputs", v, t => {
            const analog = v !== Viewer.Inputs.Logic, line = v !== Viewer.Inputs.Analog, code = this.atKeys.last("level");
            this.analog = analog;
            this.lineOn = line;
            // as the panel does: without the analog input the trigger is of the line, without the line it is not
            if (!analog) this.digital = true;
            if (!line && this.digital) {
                this.digital = false;
                if (typeof code === "number") this.levelTold(t, code); // the instrument's level is of the input again
            }
            timeTo(t, { inputs: analog ? 1 : 0, lines: line ? 1 : 0 });
        });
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
        if (has.level(p)) {
            const v = get.level(p);
            this.atKeys.has("level", v, t => this.levelTold(t, v));
        }
        this.got(TRIGGER);
    }

    private levelTold(t: Told, code: number): void {
        if (this.digital) return; // the level is the threshold of the line then
        triggerTo(t, { level: (code - ZERO - this.offset) * stepOf(this.voltsDiv) });
    }

    onGenerator(p: D.Generator, mhz: number): void {
        const now = this.gen ?? { on: false, waveform: 0, frequency_hz: 1000, amplitude_v: 1, offset_v: 1.5, duty: 0.5 };
        const waveform = p.waveform_hasValue ? p.waveform : now.waveform;
        const dc = PROFILE.generators[0].waveforms[waveform] === "DC";
        const offset = dc ? p.dc_level_dv_hasValue ? p.dc_level_dv : undefined : p.offset_dv_hasValue ? p.offset_dv : undefined;
        this.gen = {
            on: p.on_hasValue ? p.on : now.on,
            waveform,
            frequency_hz: p.frequency_hz ?? now.frequency_hz,
            actual_hz: mhz ? mhz / 1000 : undefined,
            amplitude_v: p.amplitude_dv_hasValue ? p.amplitude_dv / 10 : now.amplitude_v,
            offset_v: offset === undefined ? now.offset_v : offset / 10,
            duty: p.duty_percent_hasValue ? p.duty_percent / 100 : now.duty,
            table: p.table ? Float32Array.from(p.table, v => v / 255) : now.table,
        };
        this.emit("state");
        this.got(GENERATOR);
    }

    onProblem(p: D.Problem): void {
        const code = D.Problem.get.code(p) as number, why = PROBLEMS[code] ?? `Problem ${code}`;
        if (!this.refuse(why)) this.emit("problem", why);
    }

    onDone(p: D.Done): void {
        this.answer(`done:${D.Done.get.action(p)}`);
    }

    onPanel(p: D.Panel): void {
        this.panel = p;
        this.emit("state");
    }

    onCaptures(p: Viewer.Captures): void { this.answer("captures", p); }
    onCaptureData(p: Viewer.CaptureData): void { this.answer("data", p as DriveData); }

    onFrame(p: D.Frame): void {
        const list = p.samples, n = list?.size ?? 0;
        if (!n) return;
        const samples = list!.array().subarray(0, n), fine = p.fine && p.fine.size >= n ? p.fine : undefined;
        const acq = p.acquisition, scale = D.Acquisition.get.scale(acq);
        const voltsDiv = D.Scale.get.volts_div(scale) as number, zero = D.Scale.get.zero_code(scale), step = stepOf(voltsDiv);
        const triggerIndex = D.Acquisition.get.trigger_index(acq), triggered = D.Acquisition.get.triggered(acq);

        this.rooms.next();
        let volts: Float32Array | undefined;
        if (this.analog) {
            volts = this.rooms.of(0, n);
            if (fine) for (let i = 0; i < n; i++) volts[i] = (samples[i] + p.fineˑ(i) / 16 - zero) * step;
            else for (let i = 0; i < n; i++) volts[i] = (samples[i] - zero) * step;
        }
        let logic: Uint16Array | undefined;
        if (this.lineOn) {
            this.threshold.take(samples, n, zero, this.ownCode(zero, step));
            logic = new Uint16Array(this.rooms.of(1, n + 1 >> 1).buffer, 0, n);
            this.frameLine.begin();
            this.threshold.read(this.frameLine, samples, n, logic);
        }

        const record = ++this.captures, rate = p.sample_rate_hz, boxcar = fine ? 1 << 2 * this.smoothing : 1;
        const frame: Frame = {
            rate_hz: rate, peak: false, triggerIndex, triggered,
            inputs: volts ? 1 : 0, volts: [volts], step: [step], low: [(0 - zero) * step], high: [(255 - zero) * step],
            logic, lines: logic ? 1 : 0, boxcar,
            capture: probe => {
                let trace: Trace | undefined;
                if (volts) {
                    const common = { nv_per_code: step * 1e9, zero_q8: zero * 256, probe_tenths: probe(0) * 10 };
                    if (fine) {
                        const codes = new Uint16Array(n);
                        for (let i = 0; i < n; i++) codes[i] = Math.max(0, samples[i] * 16 + p.fineˑ(i));
                        trace = { codes, format: Viewer.SampleFormat.U16, divisor: 16, ...common };
                    } else trace = { codes: samples, format: Viewer.SampleFormat.U8, divisor: 1, ...common };
                }
                return captureOf(record, triggered, rate, -triggerIndex, 1, trace, logic);
            },
        };
        const changed = this.record?.rate_hz !== rate || this.record.length !== n;
        this.record = { rate_hz: rate, length: n };
        if (changed) this.emit("state");
        this.emit("frame", frame);
        // the digital trigger stays at the middle of the signal
        if (!this.atKeys.guest && this.digital && logic && this.sentLevel >= 0 && Math.abs(this.threshold.at! - this.sentLevel) > 3) {
            this.sentLevel = this.threshold.at!;
            this.triggerWish = D.Trigger.set.level(this.triggerWish, this.sentLevel);
            this.atKeys.sent("level", this.sentLevel);
            this.flushTrigger();
        }
    }

    /** The Run key of the instrument ends a stream: only the subscription says so. One that answers an earlier wish
        comes before the scale of the stream just asked for. */
    onSubscription(p: D.Subscription): void {
        if (!this.scale || !D.Subscription.hasValue.samples(p) || D.Subscription.get.samples(p)) return;
        this.wantedRate = 0;
        this.endStream();
    }

    onStreamScale(p: D.StreamScale): void {
        const rate = RATES[D.StreamScale.get.rate(p)] ?? 0;
        if (!rate) { this.endStream(); return; }
        if (!this.wantedRate) return; // one that was on its way when the stream was ended
        const scale = D.StreamScale.get.scale(p);
        this.stream_hz = rate;
        this.beginStream(D.Scale.get.zero_code(scale), stepOf(D.Scale.get.volts_div(scale) as number));
    }

    private beginStream(zero: number, step: number): void {
        const analog = this.analog, line = this.lineOn, rate = this.stream_hz;
        this.scale = { zero, step, analog, line };
        this.streamLine.begin();
        const stream: Stream = {
            rate_hz: rate, inputs: analog ? [0] : [], logic: line ? 1 : 0,
            step: analog ? [step] : [], low: analog ? [(0 - zero) * step] : [], high: analog ? [(255 - zero) * step] : [],
            start: probe => {
                const s = new Viewer.StreamStart();
                s.tick_hz = rate;
                s.period = 1;
                s.format = Viewer.SampleFormat.U16;
                s.divisor = 16;
                const slots = s.slots_new(analog ? 1 : 0);
                if (analog) {
                    const slot = slots[0] = new Viewer.Slot();
                    slot.channel = 0;
                    slot.kind = Viewer.SlotKind.Value;
                    slot.nv_per_code = Math.round(step * 1e9);
                    slot.zero_q8 = zero * 256;
                    slot.probe_tenths = probe(0) * 10;
                    slot.delay = 0;
                }
                s.lines = line ? 1 : 0;
                s.width = line ? 1 : 0;
                return s;
            },
        };
        this.emit("stream", stream);
    }

    private endStream(): void {
        if (!this.stream_hz) return;
        this.stream_hz = 0;
        this.scale = undefined;
        this.emit("stream", { rate_hz: 0, inputs: [], logic: 0, step: [], low: [], high: [], start: () => new Viewer.StreamStart() });
    }

    onSamples(p: D.Samples, first: number): void {
        const list = p.samples, n = list?.size ?? 0, scale = this.scale;
        if (!n || !scale) return;
        const samples = list!.array().subarray(0, n), fine = p.fine && p.fine.size >= n ? p.fine : undefined;
        if (this.pieceVolts.length < n) {
            this.pieceVolts = new Float32Array(n);
            this.pieceCodes = new Uint8Array(2 * n);
            this.pieceLine = new Uint16Array(n);
        }
        const piece: Piece = { volts: [] };
        if (scale.analog) {
            const volts = this.pieceVolts.subarray(0, n), codes = this.pieceCodes.subarray(0, 2 * n);
            for (let i = 0; i < n; i++) {
                const c = Math.max(0, samples[i] * 16 + (fine ? p.fineˑ(i) : 0));
                volts[i] = (c / 16 - scale.zero) * scale.step;
                codes[2 * i] = c;
                codes[2 * i + 1] = c >> 8;
            }
            piece.volts.push(volts);
            piece.codes = codes;
        }
        if (scale.line) {
            const logic = this.pieceLine.subarray(0, n);
            this.threshold.take(samples, n, scale.zero, this.ownCode(scale.zero, scale.step));
            this.threshold.read(this.streamLine, samples, n, logic);
            piece.logic = logic;
        }
        this.emit("piece", piece, first);
    }

    onLost(instants: number, first: number): void {
        this.streamLine.begin();
        this.emit("lost", instants, first);
    }
}

// The handlers of a link are one for all its connections: a pack goes to the device of its connection.
const devices = new WeakMap<Usb, Dso510>();
const on = Actor0.Start.OnReceived;
on.DSO510_Subscription.handlers.subscribe((p, c) => devices.get(c)?.onSubscription(p));
on.DSO510_Info.handlers.subscribe((p, c) => devices.get(c)?.onInfo(p));
on.DSO510_Health.handlers.subscribe((p, c) => devices.get(c)?.onHealth(p));
on.DSO510_Horizontal.handlers.subscribe((p, c) => devices.get(c)?.onHorizontal(p));
on.DSO510_Vertical.handlers.subscribe((p, c) => devices.get(c)?.onVertical(p));
on.DSO510_Trigger.handlers.subscribe((p, c) => devices.get(c)?.onTrigger(p));
on.DSO510_Logic.handlers.subscribe((p, c) => devices.get(c)?.onLogic(p));
on.DSO510_Generator.handlers.subscribe((p, h, c) => devices.get(c)?.onGenerator(p, Number(h.actual_mhz32)));
on.DSO510_Problem.handlers.subscribe((p, c) => devices.get(c)?.onProblem(p));
on.DSO510_Done.handlers.subscribe((p, _h, c) => devices.get(c)?.onDone(p));
on.DSO510_Panel.handlers.subscribe((p, c) => devices.get(c)?.onPanel(p));
on.Captures.handlers.subscribe((p, c) => devices.get(c)?.onCaptures(p));
on.CaptureData.handlers.subscribe((p, _h, c) => devices.get(c)?.onCaptureData(p));
on.DSO510_Frame.handlers.subscribe((p, c) => devices.get(c)?.onFrame(p));
on.DSO510_StreamScale.handlers.subscribe((p, c) => devices.get(c)?.onStreamScale(p));
on.DSO510_Samples.handlers.subscribe((p, h, c) => devices.get(c)?.onSamples(p, h.first_index));
on.LostSamples.handlers.subscribe((p, h, c) => devices.get(c)?.onLost(Number(p), h.first_index));

export const driver: Driver = {
    links: [new Usb().id],
    create: () => new Dso510(),
    serial: { baudRate: 115200, usb: [{ vendorId: 0x2E3C, productId: 0x5720 }] },
};
