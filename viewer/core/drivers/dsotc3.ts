// The FNIRSI DSO-TC3 as the screen sees it: its bursts and its roll into volts, the panel into its settings groups. One
// analog input of 12 bits; the logic line is read from it. From 100 ms a division the instrument rolls: the captures
// are then put together here from the roll, and the roll is the stream.

import Viewer from "../../../common/typescript/protocol/Viewer/gen/Viewer";
import Usb from "../../../common/typescript/protocol/Viewer/gen/DSOTC3Link/Connection";
import Actor0 from "../../../common/typescript/protocol/Viewer/gen/DSOTC3Link/Actor0";
import { profileOf } from "../profile.ts";
import { LinkDevice } from "../link.ts";
import { COLUMNS, type Device, type Driver, type Frame, type GeneratorState, type Piece, type Port, type Profile, type Service, type Settings, type Told, type Stream } from "../device.ts";
import { AnalogLine, captureOf, middle, type Trace } from "./oneinput.ts";
import { channelTo, Follow, timeTo, triggerTo } from "../follow.ts";

import D = Viewer.DSOTC3_;

/** Samples of a burst, samples a division, the first time base of the roll mode. */
const BURST = 600, PER_DIV = 25, ROLL = D.TimeDiv.ms100 as number;
/** Volts of a code: the reference, the codes of the converter, the gain of the front end; the code of 0 V. */
const ADC_VOLTS = 2.5, ADC_MAX = 4095, FRONT_END = 7.843137, ADC_ZERO = 2047.5;
const GAIN_BY_VDIV = [1, 1, 2, 4, 5, 48, 48, 96, 240, 480];
/** The instrument counts its trace position and its trigger level on its screen. */
const POSITION_MAX = 99;
/** Of a logic line, ADC codes: the hysteresis, the least swing whose middle is a threshold. */
const HYSTERESIS = 32, SWING = 100;
/** ADC codes a signal is beyond the trigger level before it crosses it: the stock firmware too asks for a move to both
    sides of the level, noise on it is no edge. */
const TRIGGER_NOISE = 8;
/** The clock of the two fastest time bases and the ticks between their samples. */
const CLOCK = 144_000_000, FAST = [14, 14, 28];
const SCREENS = ["Starting", "Menu", "Tester", "Scope", "Generator", "Tools", "Settings"];
const PROBLEMS = ["The instrument is not on its scope screen", "Out of the range of the instrument", "A button of the instrument is pressed",
    "No instrument at the gateway: only its recordings", "No such recording"];
/** The groups without which the panel is not pushed. */
const INFO = 1, VERTICAL = 2, TRIGGER = 4, GENERATOR = 8;
/** The buttons in the order of DSOTC3.Button; Select held down is its SelectHold. */
const KEYS = ["Back", "Select", "Up", "Down", "+", "−"];

const WHOLE = profileOf(Viewer.Viewer_.Instruments.DSOTC3, { acquires: ["Sample"] });
const PROFILE: Profile = { ...WHOLE, generators: WHOLE.generators.map(g => ({ ...g, always_on: true })) }; // it has no "off"
/** Samples a second of the roll, by time base from ROLL. */
const rollRate = (timeDiv: number) => PER_DIV / (PROFILE.tdiv_ns[timeDiv] * 1e-9);

const clamp = (v: number, low: number, high: number) => Math.min(high, Math.max(low, Math.round(v)));
const stepOf = (gain: number) => ADC_VOLTS / ADC_MAX * gain / FRONT_END;
/** Volts at the input of one unit of the screen of the instrument. */
const unitOf = (voltsDiv: number) => PROFILE.vdiv_mv[voltsDiv] / 1000 / PER_DIV;
/** The middle of the output of the generator: it swings from 0 V to the amplitude, DC stands at the amplitude. */
const middleOf = (waveform: number, amplitude_v: number) => waveform === D.Wave.Dc ? amplitude_v : amplitude_v / 2;

/** The first of `values` from `from` to `to` that crosses `level` rising ( or falling ), having been more than `noise`
    beyond it before; -1 - none does. */
function crossing(values: ArrayLike<number>, from: number, to: number, level: number, noise: number, falling: boolean): number {
    const way = falling ? -1 : 1;
    let armed = false;
    for (let i = 0; i <= to && i < values.length; i++) {
        const past = (values[i] - level) * way;
        if (past < -noise) armed = true;
        else if (armed && past >= 0) {
            if (i >= from) return i;
            armed = false;
        }
    }
    return -1;
}

// ------------------------------------------------------------------------------------------------ the serial line

/** The stock firmware of the instrument is a console: these bytes, alone in their write, open ( 1 ) and close ( 0 )
    the session of the link. A gateway does it itself. */
const session = (open: number) => Uint8Array.of(0xad, 0x0c, 0x41, 0x64, 0x48, 0x6f, 0x63, open);

function opening(port: Port): Port {
    if (port.greets) return port;
    return {
        async open(receive, gone) {
            let pass = false, heard: (() => void) | undefined;
            const line = await port.open(bytes => {
                if (pass) { receive(bytes); return; }
                heard?.(); // of a session left open: a plain stream can not be joined in its middle
            }, gone);
            /** Until bytes come, or `ms` pass. */
            const wait = (ms: number) => new Promise<boolean>(done => {
                const t = setTimeout(() => { heard = undefined; done(false); }, ms);
                heard = () => { clearTimeout(t); heard = undefined; done(true); };
            });
            line.send(session(0)); // a session left open ends
            for (let i = 0; i < 20 && await wait(100); i++);
            pass = true;
            line.send(session(1));
            return {
                send: bytes => line.send(bytes),
                close: () => { line.send(session(0)); return line.close(); },
            };
        },
    };
}

// ------------------------------------------------------------------------------------------------ the device

class Dsotc3 extends LinkDevice<Usb> implements Device {
    readonly profile = PROFILE;
    running: boolean | undefined;
    stream_hz = 0;
    record: { rate_hz: number; length: number } | undefined;
    firmware: string | undefined;

    private told = 0;
    private isReady = false;
    private screen = "";
    private framesWanted = false;
    private gen: GeneratorState | undefined;
    /** The calibration of the component tester, as the instrument keeps it. */
    private tester: D.Tester | undefined;
    // of the panel
    private analog = true;
    private lineOn = false;
    private digital = false;
    private voltsDiv = 5;
    private timeDiv = 10;
    private column = COLUMNS / 2;
    private position = 0;
    private level = 0;
    private edge = 0;
    /** The middle of the last analog trace, ADC code; the threshold the user set, volts at the input. */
    private found = ADC_ZERO + 0.5;
    private mine: number | undefined;
    /** The threshold of the line, ADC code. */
    private get threshold(): number {
        return this.mine === undefined ? this.found : clamp(Math.round(ADC_ZERO + this.mine / stepOf(GAIN_BY_VDIV[this.voltsDiv])), 0, ADC_MAX);
    }
    private readonly frameLine = new AnalogLine();
    private readonly streamLine = new AnalogLine();

    private triggerWish = D.Trigger.EMPTY_PACK;
    private subscriptionWish = D.Subscription.EMPTY_PACK;
    private generatorWish = D.Generator.EMPTY_PACK;

    // the last samples of the roll, oldest first, all of one range
    private readonly roll = new Uint16Array(BURST);
    private rolled = 0;
    private rollEpoch = -1;
    private rollRange = -1;
    private rollNext = 0;
    private captures = 0;
    // the stream: the number of its first sample; its range and what it carries
    private streamFirst: number | undefined;
    private streamShape = -1;
    private pieceVolts = new Float32Array(0);
    private pieceCodes = new Uint8Array(0);
    private pieceLine = new Uint16Array(0);

    constructor() { super(Usb); }

    override connect(port: Port): Promise<void> { return super.connect(opening(port)); }

    // ---- what else the instrument does

    readonly service: Service = {
        keys: {
            names: KEYS, long: true,
            press: (key, long) => {
                const button = long && key === D.Button.Select ? D.Button.SelectHold : key as D.Button;
                this.send("key", c => Actor0.Start.send_DSOTC3_Press(D.Press.New.of(button), c));
            },
        },
        report: async () => this.report(),
    };

    /** What the instrument tells of itself, its component tester among it. */
    private report(): string {
        const t = this.tester;
        if (!this.connected || !t?.raw_stray_pf) throw new Error("The instrument does not answer");
        const said = (v: number) => String(+v.toPrecision(6));
        return [...this.info(), "Component tester calibration",
            `Stray capacitance of the pairs of test pins, pF: ${Array.from(t.raw_stray_pf, said).join(", ")}`,
            `5 V scale: ${said(t.scale_5v)}`].join("\n") + "\n";
    }

    protected override opened(): void {
        devices.set(this.conn!, this);
        this.atKeys.reset();
        this.told = 0;
        this.isReady = false;
        this.running = undefined;
        this.stream_hz = 0;
        this.framesWanted = false;
        this.gen = undefined;
        this.screen = "";
        this.tester = undefined;
        this.record = undefined;
        this.rolled = 0;
        this.rollEpoch = -1;
        this.triggerWish = D.Trigger.EMPTY_PACK;
        this.subscriptionWish = D.Subscription.EMPTY_PACK;
        this.generatorWish = D.Generator.EMPTY_PACK;
        this.send("state", c => Actor0.Start.send_GetState(c));
    }

    info(): string[] {
        return ["FNIRSI DSO-TC3", ...this.firmware ? [`Firmware ${this.firmware}`] : [], ...this.screen ? [`The instrument shows: ${this.screen}`] : []];
    }

    // ---- the panel

    private take(s: Settings): void {
        this.analog = !!(s.inputs & 1);
        this.lineOn = !!(s.lines & 1);
        this.digital = s.digital;
        const c = s.channel[0];
        this.voltsDiv = c.voltsDiv;
        this.position = clamp(c.offset, -POSITION_MAX, POSITION_MAX);
        this.timeDiv = s.timeDiv;
        this.column = s.position;
        this.level = s.level;
        this.edge = s.edge;
        this.mine = s.channel[0]?.threshold;
    }

    /** What the keys of the instrument change. */
    private readonly atKeys = new Follow(told => this.emit("panel", told), (told, code) => this.levelTold(told, code));

    push(s: Settings, running: boolean): void {
        this.take(s);
        this.sendHorizontal();
        this.sendVertical(s);
        this.sendTrigger(s, running, true);
    }

    /** The instrument has keys of its own: what it has is kept. */
    adopt(s: Settings): void {
        this.take(s);
        this.atKeys.adopt();
    }

    time(s: Settings): void {
        this.take(s);
        this.sendHorizontal();
        this.sendVertical(s); // the line alone is the instrument's: its frames are then bits
    }

    channel(s: Settings, _input: number): void {
        this.take(s);
        this.sendVertical(s);
        this.sendTrigger(s); // counted on the screen of the instrument: the range and the position move it
    }

    trigger(s: Settings, o: { running?: boolean; mode?: boolean }): void {
        this.take(s);
        if (o.running !== undefined) this.running = o.running;
        this.sendTrigger(s, o.running, o.mode);
    }

    private sendHorizontal(): void {
        if (this.stream_hz) return; // the stream keeps its time base until it ends
        this.sendTimeDiv(this.timeDiv);
    }

    private sendTimeDiv(timeDiv: number): void {
        const p = D.Horizontal.New.of(timeDiv as D.TimeDiv);
        this.atKeys.sent("timeDiv", timeDiv);
        this.send("horizontal", c => Actor0.Start.send_DSOTC3_Horizontal(p, c));
    }

    private sendVertical(s: Settings): void {
        const ch = s.channel[0], alone = this.lineOn && !this.analog;
        let p = D.Vertical.EMPTY_PACK;
        this.atKeys.sent("volts", ch.voltsDiv);
        this.atKeys.sent("probe", ch.probe);
        this.atKeys.sent("coupling", ch.coupling);
        this.atKeys.sent("offset", this.position);
        p = D.Vertical.set.volts_div(p, ch.voltsDiv as Viewer.VoltsDiv);
        p = D.Vertical.set.probe(p, ch.probe as Viewer.Probe);
        p = D.Vertical.set.coupling(p, ch.coupling as Viewer.CouplingAcDc);
        p = D.Vertical.set.position(p, this.position);
        p = D.Vertical.set.logic(p, alone);
        if (alone) p = D.Vertical.set.threshold(p, clamp(this.threshold, 0, ADC_MAX));
        this.send("vertical", c => Actor0.Start.send_DSOTC3_Vertical(p, c));
    }

    private sendTrigger(s: Settings, running?: boolean, mode?: boolean): void {
        const volts = this.digital ? (this.threshold - ADC_ZERO) * stepOf(GAIN_BY_VDIV[this.voltsDiv]) : this.level;
        let w = this.triggerWish;
        w = D.Trigger.set.edge(w, s.edge as Viewer.Edge);
        const at = Math.round(clamp(volts / unitOf(this.voltsDiv) + this.position, -POSITION_MAX, POSITION_MAX));
        w = D.Trigger.set.level(w, at);
        this.atKeys.sent("edge", s.edge);
        this.atKeys.sent("level", at);
        if (mode) this.atKeys.sent("mode", s.triggerMode);
        if (mode) w = D.Trigger.set.mode(w, s.triggerMode as Viewer.BasicTriggerMode);
        if (running !== undefined) w = D.Trigger.set.running(w, running);
        this.triggerWish = w;
        this.send("trigger", c => {
            if (!Actor0.Start.send_DSOTC3_Trigger(this.triggerWish, c)) return false;
            this.triggerWish = D.Trigger.EMPTY_PACK;
            return true;
        });
    }

    levelSpan(s: Settings): [number, number] {
        const c = s.channel[0], unit = unitOf(c.voltsDiv), at = clamp(c.offset, -POSITION_MAX, POSITION_MAX);
        return [(-POSITION_MAX - at) * unit, (POSITION_MAX - at) * unit];
    }

    follow(_input: number, _swing_v: number): void { }
    forceTrigger(): void { }
    setMeter(_want: { on?: boolean; measures?: string; range?: number }): void { }

    // ---- what the instrument sends by itself

    private wish(change: (w: D.Subscription) => D.Subscription): void {
        this.subscriptionWish = change(this.subscriptionWish);
        this.send("subscription", c => {
            if (!Actor0.Start.send_DSOTC3_Subscription(this.subscriptionWish, c)) return false;
            this.subscriptionWish = D.Subscription.EMPTY_PACK;
            return true;
        });
    }

    subscribe(want: { frames?: boolean; stream_hz?: number; stream_8_bit?: boolean; settings?: boolean }): void {
        const { frames, stream_hz, settings } = want;
        if (frames !== undefined) this.framesWanted = frames;
        if (stream_hz !== undefined) {
            if (stream_hz > 0) {
                let at = PROFILE.tdiv_ns.length - 1; // the slowest; the time base of the greatest rate not above the wish
                while (at > ROLL && rollRate(at - 1) <= stream_hz * 1.001) at--;
                this.stream_hz = rollRate(at);
                this.streamFirst = undefined;
                this.streamShape = -1;
                this.sendTimeDiv(at);
            } else if (this.stream_hz) {
                this.stream_hz = 0;
                this.emit("stream", { rate_hz: 0, inputs: [], logic: 0, step: [], low: [], high: [], start: () => new Viewer.StreamStart() });
                this.sendTimeDiv(this.timeDiv);
            }
        }
        this.wish(w => {
            if (frames !== undefined || stream_hz !== undefined) {
                w = D.Subscription.set.frames(w, this.framesWanted);
                w = D.Subscription.set.roll(w, this.framesWanted || this.stream_hz > 0);
            }
            if (settings !== undefined) w = D.Subscription.set.settings(w, settings);
            return w;
        });
    }

    streamRates(_s: Settings): { hz: number; eight: boolean }[] {
        const rates: { hz: number; eight: boolean }[] = [];
        for (let at = PROFILE.tdiv_ns.length - 1; at >= ROLL; at--) rates.push({ hz: rollRate(at), eight: false });
        return rates;
    }

    // ---- the generator: it always runs

    generator(output: number): GeneratorState | undefined { return output === 0 ? this.gen : undefined; }

    /** What the timer of the generator makes of `hz`. */
    private made(hz: number): number {
        const points = hz < 101 ? 1200 : hz < 10_001 ? 180 : hz < 50_001 ? 72 : 24;
        return 72e6 / (Math.max(2, Math.floor((72e6 + Math.floor(hz * points / 2)) / (hz * points))) * points);
    }

    setGenerator(output: number, want: Partial<GeneratorState>): void {
        if (output !== 0) return;
        const now = this.gen ?? { on: true, waveform: 1, frequency_hz: 1000, amplitude_v: 3.3, offset_v: 1.65, duty: 0.5 };
        const g = this.gen = { ...now, ...want, on: true };
        g.offset_v = middleOf(g.waveform, g.amplitude_v);
        g.frequency_hz = clamp(g.frequency_hz, 1, 100_000);
        g.actual_hz = this.made(g.frequency_hz);
        let w = this.generatorWish;
        if (want.waveform !== undefined) w = D.Generator.set.wave(w, want.waveform as D.Wave);
        if (want.frequency_hz !== undefined) w = D.Generator.set.frequency_hz(w, g.frequency_hz);
        if (want.amplitude_v !== undefined) w = D.Generator.set.amplitude_mv(w, clamp(want.amplitude_v * 1000, 10, 3300));
        if (want.duty !== undefined) w = D.Generator.set.duty(w, clamp(want.duty * 100, 0, 100));
        this.generatorWish = w;
        this.send("generator", c => {
            if (!Actor0.Start.send_DSOTC3_Generator(this.generatorWish, c)) return false;
            this.generatorWish = D.Generator.EMPTY_PACK;
            return true;
        });
        this.emit("state");
    }

    setTable(_output: number, _values: ArrayLike<number>): void { }

    // ---- the packs

    private got(group: number): void {
        this.told |= group;
        if (!this.isReady && this.told === (INFO | VERTICAL | TRIGGER | GENERATOR)) {
            this.isReady = true;
            this.emit("ready");
        }
    }

    onInfo(p: D.Info): void {
        this.firmware = `${D.Info.get.major(p)}.${D.Info.get.minor(p)}.${D.Info.get.patch(p)}`;
        this.emit("state");
        this.got(INFO);
    }

    onStatus(p: D.Status): void {
        this.screen = SCREENS[D.Status.get.screen(p) as number] ?? "";
        this.emit("state");
    }

    onTester(p: D.Tester): void { this.tester = p; }

    onHorizontal(p: D.Horizontal): void {
        if (!D.Horizontal.hasValue.time_div(p)) return;
        const v = D.Horizontal.get.time_div(p) as number;
        this.atKeys.has("timeDiv", v, t => { this.timeDiv = v; timeTo(t, { timeDiv: v }); });
    }

    onVertical(p: D.Vertical): void {
        const has = D.Vertical.hasValue, get = D.Vertical.get;
        if (has.volts_div(p)) {
            const v = get.volts_div(p) as number;
            this.atKeys.has("volts", v, t => { this.voltsDiv = v; channelTo(t, 0, { voltsDiv: v }); });
        }
        if (has.probe(p)) {
            const v = get.probe(p) as number;
            this.atKeys.has("probe", v, t => channelTo(t, 0, { probe: v }));
        }
        if (has.coupling(p)) {
            const v = get.coupling(p) as number;
            this.atKeys.has("coupling", v, t => channelTo(t, 0, { coupling: v }));
        }
        if (has.position(p)) {
            const v = get.position(p);
            this.atKeys.has("offset", v, t => { this.position = v; channelTo(t, 0, { offset: v }); });
        }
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
            this.atKeys.has("edge", v, t => { this.edge = v; triggerTo(t, { edge: v }); });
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
        this.level = (code - this.position) * unitOf(this.voltsDiv);
        triggerTo(t, { level: this.level });
    }

    onGenerator(p: D.Generator): void {
        const now = this.gen ?? { on: true, waveform: 1, frequency_hz: 1000, amplitude_v: 3.3, offset_v: 1.65, duty: 0.5 };
        const get = D.Generator.get, has = D.Generator.hasValue;
        const frequency = has.frequency_hz(p) ? get.frequency_hz(p) : now.frequency_hz;
        const waveform = has.wave(p) ? get.wave(p) as number : now.waveform;
        const amplitude = has.amplitude_mv(p) ? get.amplitude_mv(p) / 1000 : now.amplitude_v;
        this.gen = {
            on: true,
            waveform,
            frequency_hz: frequency,
            actual_hz: this.made(frequency),
            amplitude_v: amplitude,
            offset_v: middleOf(waveform, amplitude),
            duty: has.duty(p) ? get.duty(p) / 100 : now.duty,
        };
        this.emit("state");
        this.got(GENERATOR);
    }

    onProblem(p: D.Problem): void {
        const code = D.Problem.get.code(p) as number;
        this.emit("problem", PROBLEMS[code] ?? `Problem ${code}`);
    }

    onFrame(p: D.Frame, sequence: number): void {
        const voltsDiv = p.volts_div as number, timeDiv = p.time_div as number;
        const step = stepOf(p.gain || GAIN_BY_VDIV[voltsDiv]);
        const rate = timeDiv < FAST.length ? CLOCK / FAST[timeDiv] : p.sample_rate_ksps * 1000;
        const tick = timeDiv < FAST.length ? CLOCK : Math.round(rate), period = timeDiv < FAST.length ? FAST[timeDiv] : 1;
        const samples = p.samples, bits = p.logic_samples;
        let codes: Uint16Array | undefined, logic: Uint16Array | undefined, n = 0;
        this.rooms.next();
        if (samples?.size) {
            n = samples.size;
            codes = samples.array().subarray(0, n);
            const m = middle(codes, n, SWING);
            if (m) this.found = m.at;
        } else if (bits?.size) {
            n = bits.size * 8;
        } else return;
        if (!codes && !this.lineOn) return; // a frame of the line that was on its way
        if (this.lineOn) {
            logic = new Uint16Array(this.rooms.of(1, n + 1 >> 1).buffer, 0, n);
            if (codes) this.readLine(codes, n, this.frameLine, logic, true);
            else {
                const bytes = bits!.array();
                for (let i = 0; i < n; i++) logic[i] = bytes[i >> 3] >> (i & 7) & 1;
            }
        }
        // A burst says nothing of a trigger: the stock firmware finds its edge in the picture it draws, and draws none
        // while a program is served, so a burst begins anywhere. The edge is searched for here.
        const at = this.triggerAt(codes, logic, n, step, rate, timeDiv);
        this.emitFrame(sequence, codes, logic, n, step, rate, tick, period, at < 0 ? n >> 1 : at, at >= 0);
    }

    /** The sample of a burst at which the source of the trigger crosses its level the chosen way, -1 - none does. One
        with a screen of samples around it is preferred. */
    private triggerAt(codes: Uint16Array | undefined, logic: Uint16Array | undefined, n: number, step: number, rate: number,
        timeDiv: number): number {
        const values = this.digital ? logic : codes;
        if (!values) return -1;
        const level = this.digital ? 0.5 : ADC_ZERO + this.level / step, noise = this.digital ? 0 : TRIGGER_NOISE;
        const falling = this.edge === Viewer.Edge.Falling;
        const shown = PROFILE.tdiv_ns[timeDiv] * 1e-9 * PROFILE.divisions_x * rate;
        const before = Math.round(shown * this.column / COLUMNS); // samples of the screen left of the trigger
        const at = crossing(values, before, n - Math.round(shown) + before, level, noise, falling);
        return at >= 0 ? at : crossing(values, 0, n - 1, level, noise, falling);
    }

    private readLine(codes: Uint16Array, n: number, line: AnalogLine, out: Uint16Array, anew: boolean): void {
        const at = Math.round(this.threshold);
        if (anew) line.begin();
        line.read(codes, n, at + HYSTERESIS, at - HYSTERESIS, at, out);
    }

    private emitFrame(record: number, codes: Uint16Array | undefined, logic: Uint16Array | undefined, n: number, step: number,
        rate: number, tick: number, period: number, triggerIndex: number, triggered: boolean): void {
        let volts: Float32Array | undefined;
        if (codes && this.analog) {
            volts = this.rooms.of(0, n);
            for (let i = 0; i < n; i++) volts[i] = (codes[i] - ADC_ZERO) * step;
        }
        const taken = volts ? codes : undefined;
        const frame: Frame = {
            rate_hz: rate, peak: false, triggerIndex, triggered,
            inputs: volts ? 1 : 0, volts: [volts], step: [step], low: [-ADC_ZERO * step], high: [(ADC_MAX - ADC_ZERO) * step],
            logic, lines: logic ? 1 : 0, boxcar: 1,
            capture: probe => {
                const trace: Trace | undefined = taken && {
                    codes: taken, format: Viewer.SampleFormat.U16, divisor: 1,
                    nv_per_code: step * 1e9, zero_q8: ADC_ZERO * 256, probe_tenths: probe(0) * 10,
                };
                return captureOf(record, triggered, tick, -triggerIndex * period, period, trace, logic);
            },
        };
        const changed = this.record?.rate_hz !== rate || this.record.length !== n;
        this.record = { rate_hz: rate, length: n };
        if (changed) this.emit("state");
        this.emit("frame", frame);
    }

    onRoll(p: D.Roll): void {
        const list = p.samples, n = list?.size ?? 0;
        if (!n) return;
        const samples = list!.array(), rate = p.sample_rate_ksps * 1000;
        if (p.epoch !== this.rollEpoch) {
            this.rollEpoch = p.epoch;
            this.rolled = 0;
            this.streamFirst = undefined;
            this.streamShape = -1;
        } else if (p.first_index !== this.rollNext) {
            this.rolled = 0;
            const lost = p.first_index - this.rollNext >>> 0;
            if (this.streamFirst !== undefined) {
                this.streamLine.begin();
                this.emit("lost", lost, this.rollNext - this.streamFirst >>> 0);
            }
        }
        this.rollNext = p.first_index + n >>> 0;
        const streams = this.stream_hz > 0 && Math.abs(rate - this.stream_hz) < 0.01 * rate; // not of the time base before
        if (streams) this.streamFirst ??= p.first_index;
        // runs of one range
        for (let from = 0, to; from < n; from = to) {
            const range = samples[from] >> 12;
            for (to = from + 1; to < n && samples[to] >> 12 === range; to++);
            this.keepRolled(samples, from, to, range);
            if (streams) this.streamRun(samples, from, to, range, p.first_index + from - this.streamFirst! >>> 0);
        }
        if (this.framesWanted && !this.stream_hz) this.rollFrame(rate);
    }

    private keepRolled(samples: Uint16Array, from: number, to: number, range: number): void {
        if (range !== this.rollRange) {
            this.rollRange = range;
            this.rolled = 0;
        }
        const n = Math.min(to - from, BURST);
        const stay = Math.min(this.rolled, BURST - n);
        this.roll.copyWithin(0, this.rolled - stay, this.rolled);
        for (let i = 0; i < n; i++) this.roll[stay + i] = samples[to - n + i] & 0xfff;
        this.rolled = stay + n;
    }

    /** The screen of the roll: its newest sample at the right edge. */
    private rollFrame(rate: number): void {
        const n = this.rolled;
        if (!n) return;
        this.rooms.next();
        const codes = new Uint16Array(this.rooms.of(2, n + 1 >> 1).buffer, 0, n);
        codes.set(this.roll.subarray(0, n));
        const m = middle(codes, n, SWING);
        if (m) this.found = m.at;
        let logic: Uint16Array | undefined;
        if (this.lineOn) {
            logic = new Uint16Array(this.rooms.of(1, n + 1 >> 1).buffer, 0, n);
            this.readLine(codes, n, this.frameLine, logic, true);
        }
        const step = stepOf(GAIN_BY_VDIV[this.rollRange]);
        const tick = Number.isInteger(rate) ? rate : 1_000_000, period = Number.isInteger(rate) ? 1 : Math.round(1e6 / rate);
        // a screen has PER_DIV samples a division, COLUMNS of them: a sample a column
        this.emitFrame(++this.captures, codes, logic, n, step, rate, tick, period, n - 1 - (COLUMNS - 1 - Math.round(this.column)), false);
    }

    private streamRun(samples: Uint16Array, from: number, to: number, range: number, first: number): void {
        const rate = this.stream_hz, step = stepOf(GAIN_BY_VDIV[range]), n = to - from;
        const analog = this.analog, line = this.lineOn, shape = range * 4 + (analog ? 2 : 0) + (line ? 1 : 0);
        if (shape !== this.streamShape) {
            this.streamShape = shape;
            this.streamLine.begin();
            const stream: Stream = {
                rate_hz: rate, inputs: analog ? [0] : [], logic: line ? 1 : 0,
                step: analog ? [step] : [], low: analog ? [-ADC_ZERO * step] : [], high: analog ? [(ADC_MAX - ADC_ZERO) * step] : [],
                start: probe => {
                    const s = new Viewer.StreamStart();
                    s.tick_hz = 1_000_000;
                    s.period = Math.round(1e6 / rate);
                    s.format = Viewer.SampleFormat.U16;
                    s.divisor = 1;
                    const slots = s.slots_new(analog ? 1 : 0);
                    if (analog) {
                        const slot = slots[0] = new Viewer.Slot();
                        slot.channel = 0;
                        slot.kind = Viewer.SlotKind.Value;
                        slot.nv_per_code = Math.round(step * 1e9);
                        slot.zero_q8 = ADC_ZERO * 256;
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
        if (this.pieceVolts.length < n) {
            this.pieceVolts = new Float32Array(n);
            this.pieceCodes = new Uint8Array(2 * n);
            this.pieceLine = new Uint16Array(n);
        }
        const piece: Piece = { volts: [] };
        if (analog) {
            const volts = this.pieceVolts.subarray(0, n), codes = this.pieceCodes.subarray(0, 2 * n);
            for (let i = 0; i < n; i++) {
                const c = samples[from + i] & 0xfff;
                volts[i] = (c - ADC_ZERO) * step;
                codes[2 * i] = c;
                codes[2 * i + 1] = c >> 8;
            }
            piece.volts.push(volts);
            piece.codes = codes;
        }
        if (line) {
            const m = middle(this.roll, this.rolled, SWING);
            if (m) this.found = m.at;
            const codes = new Uint16Array(n), logic = this.pieceLine.subarray(0, n);
            for (let i = 0; i < n; i++) codes[i] = samples[from + i] & 0xfff;
            this.readLine(codes, n, this.streamLine, logic, false);
            piece.logic = logic;
        }
        this.emit("piece", piece, first);
    }
}

// The handlers of a link are one for all its connections: a pack goes to the device of its connection.
const devices = new WeakMap<Usb, Dsotc3>();
const on = Actor0.Start.OnReceived;
on.DSOTC3_Info.handlers.subscribe((p, c) => devices.get(c)?.onInfo(p));
on.DSOTC3_Status.handlers.subscribe((p, c) => devices.get(c)?.onStatus(p));
on.DSOTC3_Tester.handlers.subscribe((p, c) => devices.get(c)?.onTester(p));
on.DSOTC3_Horizontal.handlers.subscribe((p, c) => devices.get(c)?.onHorizontal(p));
on.DSOTC3_Vertical.handlers.subscribe((p, c) => devices.get(c)?.onVertical(p));
on.DSOTC3_Trigger.handlers.subscribe((p, c) => devices.get(c)?.onTrigger(p));
on.DSOTC3_Generator.handlers.subscribe((p, c) => devices.get(c)?.onGenerator(p));
on.DSOTC3_Problem.handlers.subscribe((p, c) => devices.get(c)?.onProblem(p));
on.DSOTC3_Frame.handlers.subscribe((p, h, c) => devices.get(c)?.onFrame(p, h.capture_sequence));
on.DSOTC3_Roll.handlers.subscribe((p, c) => devices.get(c)?.onRoll(p));

export const driver: Driver = {
    links: [new Usb().id],
    create: () => new Dsotc3(),
    serial: { baudRate: 115200 },
};
