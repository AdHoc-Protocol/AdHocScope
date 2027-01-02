// The Hantek 2C42/2C72/2D42/2D72 ( OpenHantek firmware ) as the screen sees it ( device.ts ). It sends the bytes of its
// screen: 25 codes a division, the zero of a channel `position` codes above 128, one pack of each channel of a capture.
// Its vertical position is that of the screen, so the offset goes to the instrument. The D models have a generator.

import Viewer from "../../../common/typescript/protocol/Viewer/gen/Viewer";
import Usb from "../../../common/typescript/protocol/Viewer/gen/Hantek2xx2Link/Connection";
import Usb_Actor0 from "../../../common/typescript/protocol/Viewer/gen/Hantek2xx2Link/Actor0";
import { instrumentOf } from "../../../common/typescript/core/instrument.ts";
import { profileOf } from "../profile.ts";
import { COLUMNS, type Driver, type GeneratorState, type Profile, type ScreenPicture, type Service, type Setting, type Settings, type Told } from "../device.ts";
import { INPUTS, MEASURES, TwoFrame, TwoInput, healthOf, meterReading } from "./twoinput.ts";
import { channelTo, Follow, overlaid, takenTo, timeTo, triggerTo } from "../follow.ts";

import H = Viewer.Hantek2xx2_;

const S = Usb_Actor0.Start;
const ADC_MIDDLE = 128, CODES_PER_DIV = 25, DEPTH = 3072, GEN_TABLE = 512;
const POSITION_MAX = 100, LEVEL_MAX = 100, COLUMN_MAX = 225;
const PROBLEMS = [
    "Not with what is set otherwise", "Out of range", "No capture or reading yet", "This model has no generator",
    "An input was not at 0 V: short the inputs and calibrate again", "Auto set found no signal", "Another command is running",
    "No such file", "Drive error", "No instrument at the gateway",
];
const UNITS = [Viewer.Unit.None, Viewer.Unit.Volt, Viewer.Unit.Ampere, Viewer.Unit.Ohm, Viewer.Unit.Farad, Viewer.Unit.Hertz, Viewer.Unit.Percent];
/** The keys in the order of Hantek2xx2.Key, as they are printed. */
const KEYS = ["F4", "F3", "F2", "F1", "Menu", "AWG", "DMM", "Scope", "Enter", "Up", "Left", "Multi", "Auto", "Right", "Down", "Trig", "Run/Stop", "Time", "Channel"];
/** How long a key is down, ms: a press, and a long one ( a held arrow goes on acting ). */
const PRESS_MS = 100, LONG_MS = 1000;
const SCREEN_W = 320, SCREEN_H = 240;

const LINK = new Usb().id;
const INSTRUMENT = instrumentOf(LINK)!;
const PROFILE: Profile = profileOf(INSTRUMENT, {
    acquires: ["Sample"],
    generators: [{
        name: "Generator", waveforms: INSTRUMENT.WAVEFORMS!, min_hz: 1, max_hz: 25_000_000, min_vpp: 0, max_vpp: 5,
        offset: true, offset_limit_v: 2.5, level_limit_v: 2.5, duty: true, table: GEN_TABLE,
        duty_shapes: ["Square"], // the ramp is shaped by its symmetry, the trapezoid by rise, high and fall
    }],
});

const clamp = (v: number, most: number): number => Math.max(-most, Math.min(most, Math.round(v)));
const text = (bytes: Uint8Array | undefined): string => bytes ? new TextDecoder().decode(bytes) : "";

const devices = new WeakMap<Usb, Hantek>();

class Hantek extends TwoInput<Usb> {
    profile: Profile = PROFILE;
    private known: { version: string; serial: string; generator: boolean } | undefined;
    private health: Viewer.Health | undefined;
    private gen: GeneratorState | undefined;
    private triggered = false;
    private lastRecord: { rate_hz: number; length: number } | undefined;
    /** The capture whose channels are coming. */
    private half: TwoFrame | undefined;

    private trig: H.Trigger = H.Trigger.EMPTY_PACK;
    private made: H.Generator | undefined;
    private meter: H.Meter = H.Meter.EMPTY_PACK;
    // what else the instrument tells: the multimeter and the screen as they are, the last statistics, a picture on its way
    private toldMeter: H.Meter = H.Meter.EMPTY_PACK;
    private panel: H.Panel = H.Panel.EMPTY_PACK;
    private panelWish: H.Panel = H.Panel.EMPTY_PACK;
    private statistics: string | undefined;
    private picture: { pixels: Uint16Array; rows: number } | undefined;

    constructor() { super(Usb); }

    // ------------------------------------------------------------------------------------ what else it does

    /** Sends a command that is answered with Done of `action`. */
    private done(action: H.Done.Action, make: (c: Usb) => boolean, ms?: number): Promise<void> {
        return this.ask(`done:${action}`, make, ms);
    }

    private change(wish: (p: H.Panel) => H.Panel): void {
        this.panel = wish(this.panel);
        this.panelWish = wish(this.panelWish);
        this.send("panel", c => {
            if (!S.send_Hantek2xx2_Panel(this.panelWish, c)) return false;
            this.panelWish = H.Panel.EMPTY_PACK;
            return true;
        });
    }

    /** The picture of the screen. The screen is off while this page watches: it is lit for the picture and put back. */
    private async screen(): Promise<ScreenPicture> {
        const has = H.Panel.hasValue, get = H.Panel.get, set = H.Panel.set;
        const dark = has.remote(this.panel) && get.remote(this.panel);
        if (dark) {
            this.change(p => set.remote(p, false));
            await new Promise(lit => setTimeout(lit, 500));
        }
        try {
            const picture = this.picture = { pixels: new Uint16Array(SCREEN_W * SCREEN_H), rows: 0 };
            await this.ask("screen", c => S.send_ReadScreen(c), 20_000);
            return { width: SCREEN_W, height: SCREEN_H, rgb565: picture.pixels };
        } finally {
            if (dark) this.change(p => set.remote(p, true));
        }
    }

    private async diagnostics(): Promise<string> {
        const d = await this.ask<H.Diagnostics>("report", c => S.send_Hantek2xx2_GetDiagnostics(c));
        const pages = (values: ArrayLike<number> | undefined) => values ? Array.from(values).join(" ") : "";
        const out = [
            ...this.info(),
            `RAM never used by the stack: ${d.stack_unused} bytes`,
            `heap free: ${d.heap_free} bytes, the least it was: ${d.heap_low} bytes`,
            `FPGA reads: ${d.transfers}, unanswered: ${d.unanswered}, failed: ${d.failed}`,
            `captures: ${d.captures}, dropped: ${d.dropped}, skipped: ${d.skipped}, unheard: ${d.unheard}`,
            `USB resets: ${d.usb_resets}`,
            `flash pages of the settings and calibration, sequence: ${pages(d.page_sequence)}; bytes used: ${pages(d.page_used)}`,
        ];
        if (this.statistics) out.push(this.statistics);
        return out.join("\n");
    }

    private panelSettings(): Setting[] {
        const p = this.panel, has = H.Panel.hasValue, get = H.Panel.get, set = H.Panel.set;
        const m = this.toldMeter, meterHas = H.Meter.hasValue, meter = H.Meter.get;
        return [
            // told in tenths
            { name: "Brightness", min: 1, max: 10, unit: "0 %", value: has.backlight(p) ? get.backlight(p) : undefined, set: v => this.change(w => set.backlight(w, v)) },
            { name: "Key sound", toggle: true, value: has.sound(p) ? +get.sound(p) : undefined, set: v => this.change(w => set.sound(w, !!v)) },
            { name: "Persistence", options: ["Off", "1 s", "5 s", "Infinite"], value: has.persistence(p) ? get.persistence(p) : undefined, set: v => this.change(w => set.persistence(w, v as H.Persistence)) },
            { name: "Cursors on the instrument", options: ["Off", "Time", "Voltage", "Both"], value: has.cursor_mode(p) ? get.cursor_mode(p) : undefined, set: v => this.change(w => set.cursor_mode(w, v as H.CursorMode)) },
            { name: "Screen off while connected", toggle: true, value: has.remote(p) ? +get.remote(p) : undefined, set: v => this.change(w => set.remote(w, !!v)) },
            { name: "Multimeter hold", toggle: true, value: meterHas.hold(m) ? +meter.hold(m) : undefined, set: v => this.sendMeter(H.Meter.set.hold(this.meter, !!v)) },
            { name: "Multimeter relative", toggle: true, value: meterHas.relative(m) ? +meter.relative(m) : undefined, set: v => this.sendMeter(H.Meter.set.relative(this.meter, !!v)) },
        ];
    }

    readonly service: Service = {
        keys: {
            names: KEYS, long: true,
            press: (key, long) => this.send("key", c => S.send_Hantek2xx2_PressKey(H.PressKey.New.of(key as H.Key, long ? LONG_MS : PRESS_MS), c)),
        },
        screen: () => this.screen(),
        actions: [
            { name: "Zero calibration", hold: true, note: "Short both inputs before a zero calibration.", run: () => this.done(H.Done.Action.ZeroCalibrate, c => S.send_Hantek2xx2_ZeroCalibrate(c), 90_000) },
            { name: "Clear the zero calibration", hold: true, run: () => this.done(H.Done.Action.ZeroClear, c => S.send_Hantek2xx2_ZeroClear(c)) },
            { name: "Reset settings", hold: true, run: () => this.done(H.Done.Action.ResetSettings, c => S.send_ResetSettings(c), 20_000) },
            { name: "Reset statistics", run: () => this.done(H.Done.Action.ResetStatistics, c => S.send_ResetStatistics(c)).then(() => { this.statistics = undefined; }) },
        ],
        settings: () => this.panelSettings(),
        report: () => this.diagnostics(),
    };

    protected opened(): void {
        devices.set(this.conn!, this);
        this.reset();
        this.send("state", c => S.send_GetState(c));
        this.sendSubscription();
    }

    protected override reset(): void {
        super.reset();
        this.known = this.health = this.gen = this.lastRecord = this.half = this.made = undefined;
        this.trig = H.Trigger.EMPTY_PACK;
        this.meter = this.toldMeter = H.Meter.EMPTY_PACK;
        this.panel = this.panelWish = H.Panel.EMPTY_PACK;
        this.statistics = this.picture = undefined;
    }

    protected sendSubscription(): void {
        this.send("subscription", c => {
            const set = H.Subscription.set;
            let p = set.frames(H.Subscription.EMPTY_PACK, this.wantFrames);
            p = set.meter(p, true);
            p = set.settings(p, true);
            p = set.state(p, true);
            p = set.health(p, true);
            return S.send_Hantek2xx2_Subscription(p, c);
        });
    }

    // ------------------------------------------------------------------------------------ what arrives

    onSubscription(p: H.Subscription): void {
        if (H.Subscription.get.settings(p)) this.echoed = true;
        this.ready(this.known !== undefined);
    }

    onInfo(p: H.Info): void {
        this.known = { version: text(p.version), serial: text(p.serial), generator: p.generator };
        this.profile = p.generator ? PROFILE : { ...PROFILE, generators: [] };
        this.ready(true);
        this.emit("state");
    }

    onHealth(p: H.Health): void {
        const g = H.Health.get;
        this.health = healthOf(g.battery_mv(p), g.charging(p));
        this.emit("health", this.health);
    }

    onState(p: H.State): void {
        const a = H.State.get.acquisition(p);
        this.triggered = a !== H.Acquisition.Auto && a !== H.Acquisition.Roll;
    }

    onHorizontal(p: H.Horizontal): void {
        const has = H.Horizontal.hasValue, get = H.Horizontal.get;
        if (has.time_div(p)) {
            const v = get.time_div(p) as number;
            this.atKeys.has("timeDiv", v, t => timeTo(t, { timeDiv: v }));
        }
        if (has.position(p)) {
            const v = get.position(p);
            this.atKeys.has("position", v, t => timeTo(t, { position: Math.max(0, Math.min(COLUMNS - 1, v + COLUMNS / 2)) }));
        }
    }

    onVertical(p: H.Vertical): void {
        const has = H.Vertical.hasValue, get = H.Vertical.get, i = get.channel(p) as number;
        if (has.on(p)) {
            const v = !!get.on(p);
            this.atKeys.has("on" + i, v, t => takenTo(t, i, v));
        }
        if (has.volts_div(p)) {
            const v = get.volts_div(p) as number;
            this.atKeys.has("volts" + i, v, t => channelTo(t, i, { voltsDiv: v }));
        }
        if (has.probe(p)) {
            const v = get.probe(p) as number;
            this.atKeys.has("probe" + i, v, t => channelTo(t, i, { probe: v }));
        }
        if (has.coupling(p)) {
            const v = get.coupling(p) as number;
            this.atKeys.has("coupling" + i, v, t => channelTo(t, i, { coupling: v }));
        }
        if (has.position(p)) {
            const v = get.position(p);
            this.atKeys.has("offset" + i, v, t => channelTo(t, i, { offset: v }));
        }
    }

    onTrigger(p: H.Trigger): void {
        const has = H.Trigger.hasValue, get = H.Trigger.get;
        if (has.source(p)) {
            const v = get.source(p) as number; // a source chosen at the instrument is an analog input
            this.atKeys.has("source", v, t => triggerTo(t, { source: v, digital: false }));
        }
        if (has.slope(p)) {
            const v = get.slope(p) as number;
            this.atKeys.has("edge", v, t => triggerTo(t, { edge: v }));
        }
        if (has.sweep(p)) {
            const v = get.sweep(p) as number;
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
        const [step, zero] = this.scale(s, i);
        triggerTo(t, { level: (code - zero) * step });
    }

    onGenerator(p: H.Generator): void {
        const g = this.gen ??= { on: false, waveform: 2, frequency_hz: 1000, amplitude_v: 2, offset_v: 0, duty: 0.5 };
        if (p.output_hasValue) g.on = p.output;
        if (p.wave_hasValue) g.waveform = p.wave as number;
        if (p.frequency_hz !== undefined) g.frequency_hz = p.frequency_hz;
        if (p.amplitude_mv !== undefined) g.amplitude_v = p.amplitude_mv * 2 / 1000; // told as the peak
        if (p.offset_mv !== undefined) g.offset_v = p.offset_mv / 1000;
        if (p.duty_percent_hasValue) g.duty = p.duty_percent / 100;
        if (p.symmetry_percent_hasValue) g.symmetry = p.symmetry_percent / 100;
        this.emit("state");
    }

    onReading(p: H.MeterReading): void {
        if (!p.time_ms) return;
        const s = p.statistics;
        if (s) {
            const scale = 10 ** s.exponent, said = (v: number) => (v * scale).toPrecision(5);
            this.statistics = `multimeter ${INSTRUMENT.METER_FUNCTIONS![p.measure as number]}: ${s.count} readings, min ${said(s.min)}, max ${said(s.max)}, mean ${said(Number(s.mean))}`;
        }
        const status = p.status as number, over = status === (H.MeterReading.Status.Overload as number);
        const value = status === (H.MeterReading.Status.Ok as number) ? p.digits * 10 ** (p.prefix - p.decimals) : undefined;
        this.emit("meter", meterReading(MEASURES[INSTRUMENT.METER_FUNCTIONS![p.measure as number]] ?? Viewer.MeterFunction.Auto,
            UNITS[p.unit as number] ?? Viewer.Unit.None, value, over, p.hold));
    }

    onProblem(p: H.Problem): void {
        const code = H.Problem.get.code(p) as number, why = PROBLEMS[code] ?? `Problem ${code}`;
        if (!this.refuse(why)) this.emit("problem", why);
    }

    onDone(p: H.Done): void { this.answer(`done:${H.Done.get.action(p)}`); }

    onPanel(p: H.Panel): void {
        this.panel = p;
        this.emit("state");
    }

    onMeter(p: H.Meter): void {
        this.toldMeter = p;
        this.emit("state");
    }

    onDiagnostics(p: H.Diagnostics): void { this.answer("report", p); }

    onRow(p: H.ScreenRow): void {
        const picture = this.picture, list = p.pixels;
        if (!picture || !list || p.row >= SCREEN_H) return;
        const bytes = list.array(), at = p.row * SCREEN_W, n = Math.min(SCREEN_W, list.size >> 1);
        for (let x = 0; x < n; x++) picture.pixels[at + x] = bytes[2 * x]! & 0xFF | (bytes[2 * x + 1]! & 0xFF) << 8; // the low byte first
        if (++picture.rows === SCREEN_H) {
            this.picture = undefined;
            this.answer("screen");
        }
    }

    onFrame(p: H.Frame, sequence: number): void {
        const i = p.channel as number, list = p.samples;
        if (!list) return;
        let f = this.half;
        if (f && f.record !== sequence) { this.hand(f); f = undefined; }
        if (!f) {
            f = this.half = new TwoFrame();
            f.record = sequence;
            this.rooms.next();
        }
        const step = INSTRUMENT.UV_PER_DIV![p.volts_div as number] / 1e6 / CODES_PER_DIV, zero = ADC_MIDDLE + p.position;
        const bits = p.logic_samples, n = Math.min(bits ?? list.size, DEPTH);
        const bytes = list.array().subarray(0, list.size), volts = f.volts[i] = this.rooms.of(i, n);
        if (bits === undefined) {
            for (let j = 0; j < n; j++) volts[j] = (bytes[j] - zero) * step;
            f.taken[i] = { codes: bytes.subarray(0, n), format: Viewer.SampleFormat.U8, divisor: 1, nv_per_code: step * 1e9, zero_q8: zero * 256 };
        } else { // a logic line of the instrument: its bits, a 3.3 V input
            const high = 3.3 / this.factor(i);
            for (let j = 0; j < n; j++) volts[j] = bytes[j >> 3] >> (j & 7) & 1 ? high : 0;
        }
        f.inputs |= 1 << i;
        f.step[i] = step;
        f.low[i] = -zero * step;
        f.high[i] = (255 - zero) * step;
        f.rate_hz = 1e12 / p.sample_period_ps;
        f.triggerIndex = p.trigger_index;
        f.triggered = this.triggered;
        if ((f.inputs & p.channels) === p.channels) this.hand(f);
    }

    private hand(f: TwoFrame): void {
        this.half = undefined;
        // the two channels of a slow sweep may differ by a few samples: one length for both
        const a = f.volts[0], b = f.volts[1];
        if (a && b && a.length !== b.length) {
            const n = Math.min(a.length, b.length);
            f.volts[0] = a.subarray(0, n);
            f.volts[1] = b.subarray(0, n);
        }
        const n = (f.volts[0] ?? f.volts[1])!.length;
        this.lastRecord = { rate_hz: f.rate_hz, length: n };
        this.cut(f);
        this.emit("frame", f);
    }

    get record(): { rate_hz: number; length: number } | undefined { return this.lastRecord; }

    // ------------------------------------------------------------------------------------ the panel

    /** What the keys of the instrument change. */
    protected readonly atKeys = new Follow(told => this.emit("panel", told), (told, code) => this.levelTold(told, code));

    protected scopeScreen(): void {
        this.sendMeter(H.Meter.set.on(this.meter, false));
        if (this.known?.generator) {
            const g = this.made ??= new H.Generator(); // a field not set holds no value
            g.on_screen = false;
            this.sendGenerator();
        }
    }

    protected sendVertical(s: Settings, input: number): void {
        const set = H.Vertical.set, c = s.channel[input];
        let p = set.channel(H.Vertical.EMPTY_PACK, input as H.ChannelId);
        p = set.on(p, this.taken(s, input));
        p = set.volts_div(p, c.voltsDiv as Viewer.VoltsDiv);
        p = set.probe(p, c.probe as H.Probe);
        p = set.coupling(p, c.coupling as H.Coupling);
        p = set.position(p, clamp(c.offset, POSITION_MAX));
        p = set.logic(p, false);                 // the lines are read here, from the bytes
        this.atKeys.sent("on" + input, this.taken(s, input));
        this.atKeys.sent("volts" + input, c.voltsDiv);
        this.atKeys.sent("probe" + input, c.probe);
        this.atKeys.sent("coupling" + input, c.coupling);
        this.atKeys.sent("offset" + input, clamp(c.offset, POSITION_MAX));
        this.send("vertical" + input, conn => S.send_Hantek2xx2_Vertical(p, conn));
    }

    protected sendHorizontal(s: Settings): void {
        const set = H.Horizontal.set;
        let p = set.time_div(H.Horizontal.EMPTY_PACK, s.timeDiv as H.TimeDiv);
        p = set.position(p, clamp(s.position - COLUMNS / 2, COLUMN_MAX));
        p = set.view(p, H.View.YT);
        this.atKeys.sent("timeDiv", s.timeDiv);
        this.atKeys.sent("position", clamp(s.position - COLUMNS / 2, COLUMN_MAX));
        this.send("horizontal", c => S.send_Hantek2xx2_Horizontal(p, c));
    }

    /** Volts of one code of an input as the panel sets it, and its zero, codes above the middle. */
    private scale(s: Settings, input: number): [number, number] {
        const c = s.channel[input];
        return [PROFILE.vdiv_mv[c.voltsDiv] / 1000 / CODES_PER_DIV, clamp(c.offset, POSITION_MAX)];
    }

    protected sendTrigger(s: Settings, running?: boolean, mode = false): void {
        const set = H.Trigger.set, i = this.watched(s), [step, zero] = this.scale(s, i);
        let p = this.trig;
        if (mode) p = set.sweep(p, s.triggerMode as H.Sweep);
        p = set.slope(p, s.edge as H.Slope);
        p = set.source(p, i as H.ChannelId);
        const at = clamp(this.level(s) / step + zero, LEVEL_MAX);
        p = set.level(p, at);
        this.atKeys.sent("edge", s.edge);
        this.atKeys.sent("source", i);
        this.atKeys.sent("level", at);
        if (mode) this.atKeys.sent("mode", s.triggerMode);
        if (running !== undefined) { p = set.running(p, running); this.runs = running; }
        this.trig = p;
        this.send("trigger", c => {
            if (!S.send_Hantek2xx2_Trigger(this.trig, c)) return false;
            this.trig = H.Trigger.EMPTY_PACK;
            return true;
        });
    }

    levelSpan(s: Settings): [number, number] {
        const [step, zero] = this.scale(s, this.watched(s));
        return [(-LEVEL_MAX - zero) * step, (LEVEL_MAX - zero) * step];
    }

    override forceTrigger(): void { this.send("force", c => S.send_ForceTrigger(c)); }

    // ------------------------------------------------------------------------------------ generator and meter

    generator(output: number): GeneratorState | undefined { return output === 0 && this.known?.generator ? this.gen : undefined; }

    setGenerator(output: number, want: Partial<GeneratorState>): void {
        if (output !== 0) return;
        const g = this.made ??= new H.Generator();
        if (want.on !== undefined) g.output = want.on;
        if (want.waveform !== undefined) g.wave = want.waveform as H.Wave;
        if (want.frequency_hz !== undefined) g.frequency_hz = Math.max(1, Math.min(25_000_000, Math.round(want.frequency_hz)));
        if (want.amplitude_v !== undefined) g.amplitude_mv = Math.max(0, Math.min(2500, Math.round(want.amplitude_v * 500)));
        if (want.offset_v !== undefined) g.offset_mv = Math.max(-2500, Math.min(2500, Math.round(want.offset_v * 1000)));
        if (want.duty !== undefined) g.duty_percent = Math.max(0, Math.min(100, Math.round(want.duty * 100)));
        // "Sawtooth" is the ramp of the instrument, a triangle while its symmetry is 50 %: chosen by its button it rises
        // all the period; a state given back ( after the frequency response ) keeps the symmetry it had
        const symmetry = want.symmetry ?? (want.waveform === H.Wave.Ramp ? 1 : undefined);
        if (symmetry !== undefined) g.symmetry_percent = Math.max(0, Math.min(100, Math.round(symmetry * 100)));
        this.sendGenerator();
    }

    private sendGenerator(): void {
        this.send("generator", c => {
            if (!S.send_Hantek2xx2_Generator(this.made!, c)) return false;
            this.made = undefined; // the pack stays with the transmitter until it is out
            return true;
        });
    }

    setTable(output: number, values: ArrayLike<number>): void {
        if (output !== 0 || !values.length) return;
        const wave = new H.WaveTable(), table = wave.samples_new();
        for (let i = 0; i < GEN_TABLE; i++) table[i] = Math.max(0, Math.min(255, Math.round(values[i * values.length / GEN_TABLE | 0] * 255)));
        this.send("wave", c => S.send_Hantek2xx2_WaveTable(wave, c));
    }

    private sendMeter(p: H.Meter): void {
        this.meter = p;
        this.send("meter", c => {
            if (!S.send_Hantek2xx2_Meter(this.meter, c)) return false;
            this.meter = H.Meter.EMPTY_PACK;
            return true;
        });
    }

    setMeter(want: { on?: boolean; measures?: string; range?: number }): void {
        const mode = want.measures === undefined ? -1 : INSTRUMENT.METER_FUNCTIONS!.indexOf(want.measures);
        let p = this.meter;
        if (want.on !== undefined) { this.meterOn = want.on; p = H.Meter.set.on(p, want.on); }
        if (mode >= 0) p = H.Meter.set.measure(p, mode as H.MeterFunction);
        if (p !== H.Meter.EMPTY_PACK) this.sendMeter(p);
    }

    get serial(): string | undefined { return this.known?.serial; }
    get firmware(): string | undefined { return this.known?.version; }

    info(): string[] {
        const i = this.known;
        if (!i) return [];
        const lines = [`Firmware ${i.version}`, `Serial ${i.serial}`, i.generator ? "With a generator" : "No generator"];
        const h = this.health;
        if (h !== undefined) lines.push(`Battery ${(Viewer.Health.get.battery_mv(h)! / 1000).toFixed(2)} V`);
        return lines;
    }
}

const on = S.OnReceived;
on.Hantek2xx2_Subscription.handlers.subscribe((p, c) => devices.get(c)?.onSubscription(p));
on.Hantek2xx2_Info.handlers.subscribe((p, c) => devices.get(c)?.onInfo(p));
on.Hantek2xx2_Health.handlers.subscribe((p, c) => devices.get(c)?.onHealth(p));
on.Hantek2xx2_State.handlers.subscribe((p, c) => devices.get(c)?.onState(p));
on.Hantek2xx2_Horizontal.handlers.subscribe((p, c) => devices.get(c)?.onHorizontal(p));
on.Hantek2xx2_Vertical.handlers.subscribe((p, c) => devices.get(c)?.onVertical(p));
on.Hantek2xx2_Trigger.handlers.subscribe((p, c) => devices.get(c)?.onTrigger(p));
on.Hantek2xx2_Generator.handlers.subscribe((p, c) => devices.get(c)?.onGenerator(p));
on.Hantek2xx2_MeterReading.handlers.subscribe((p, c) => devices.get(c)?.onReading(p));
on.Hantek2xx2_Problem.handlers.subscribe((p, c) => devices.get(c)?.onProblem(p));
on.Hantek2xx2_Done.handlers.subscribe((p, c) => devices.get(c)?.onDone(p));
on.Hantek2xx2_Panel.handlers.subscribe((p, c) => devices.get(c)?.onPanel(p));
on.Hantek2xx2_Meter.handlers.subscribe((p, c) => devices.get(c)?.onMeter(p));
on.Hantek2xx2_Diagnostics.handlers.subscribe((p, c) => devices.get(c)?.onDiagnostics(p));
on.Hantek2xx2_ScreenRow.handlers.subscribe((p, c) => devices.get(c)?.onRow(p));
on.Hantek2xx2_Frame.handlers.subscribe((p, header, c) => devices.get(c)?.onFrame(p, header.capture_sequence));

export const driver: Driver = {
    links: [LINK],
    create: () => new Hantek(),
    serial: { baudRate: 115200 },
};
