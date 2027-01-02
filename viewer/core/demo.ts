// An instrument that lives in the page: to try the screen without a board, of whichever instrument the screen is of.
// What is on its inputs is a scene ( demo-signals.ts ): signals and the panel that shows them. It gives captures, the
// stream, the generators, the multimeter and the counter, and where the instrument of the screen has them, segments,
// averaging and files of its drive. What only a real board can do ( calibration, a new firmware ) it does not pretend.

import AdHoc from "../../common/typescript/protocol/Viewer/lib/AdHoc";
import Viewer from "../../common/typescript/protocol/Viewer/gen/Viewer";
import { bitsOf } from "./panel.ts";
import { Rooms } from "./link.ts";
import { block, lines as packedLines, slot } from "./capture.ts";
import { MEASURES, meterReading } from "./drivers/twoinput.ts";
import { writeFrames } from "./files.ts";
import { playOf, type Play, type Sources } from "./demo-signals.ts";
import { COLUMNS, type Device, type Events, type Frame, type GeneratorState, type Piece, type Profile, type Segment, type SequenceWant, type Sequences, type Service, type Settings, type Stream } from "./device.ts";

const CHUNK = 512;
/** The pretended converter: 12 bits from LOW volts, STEP volts a code. */
const LOW = -6, STEP = 3e-3;
const STREAM = [1000, 10_000, 50_000, 100_000, 200_000, 500_000, 1_000_000];
/** The longest record, and the memory of the pretended segments, samples. */
const MAX_RECORD = 16384, MEMORY = 1 << 20;

/** What the meter shows of each function: a value, how far it wanders, its unit. */
const READINGS: Record<string, [value: number, wander: number, unit: Viewer.Unit]> = {
    Auto: [5.021, 0.004, Viewer.Unit.Volt], VoltsDC: [5.021, 0.004, Viewer.Unit.Volt], VoltsAC: [229.6, 0.9, Viewer.Unit.Volt],
    MilliVoltsDC: [0.1523, 0.0004, Viewer.Unit.Volt], MilliVoltsAC: [0.0486, 0.0005, Viewer.Unit.Volt],
    AmperesDC: [1.204, 0.006, Viewer.Unit.Ampere], AmperesAC: [0.852, 0.008, Viewer.Unit.Ampere],
    MilliAmperesDC: [0.02341, 0.00008, Viewer.Unit.Ampere], MilliAmperesAC: [0.01125, 0.0001, Viewer.Unit.Ampere],
    Resistance: [4702, 3, Viewer.Unit.Ohm], Continuity: [0.6, 0.1, Viewer.Unit.Ohm], Diode: [0.612, 0.001, Viewer.Unit.Volt],
    Capacitance: [100.4e-9, 0.2e-9, Viewer.Unit.Farad], TemperatureC: [23.4, 0.3, Viewer.Unit.Celsius],
    TemperatureF: [74.1, 0.5, Viewer.Unit.Fahrenheit], LiveWire: [229.6, 1.5, Viewer.Unit.Volt], Loop4to20mA: [0.01237, 0.00003, Viewer.Unit.Ampere],
};

/** One record the pretended memory holds: the instant it was taken at, the share of noise left in it. */
interface Held extends Segment { at: number; noise: number; samples: number }

export class DemoDevice implements Device {
    connected = false;
    private clock: ReturnType<typeof setInterval> | undefined;
    private readonly listeners: { [E in keyof Events]?: Events[E][] } = {};
    private readonly rooms = new Rooms();
    private settings: Settings | undefined;
    private trig = { running: true };
    private want = { frames: false, stream_hz: 0 };
    private sent = 0;
    private since = 0;
    private sequence = 0;
    private lastFrame = 0;
    private lastReading = 0;
    private lastCount = 0;
    private readonly gens: GeneratorState[];
    private readonly table: Float32Array[] = [];
    private meter = { on: false, measures: "" };
    private play!: Play;
    private noise = 1;
    private shown: Frame | undefined;
    readonly sequences?: Sequences;
    readonly service?: Service;

    /** `like` - the device of the instrument of the screen: what parts it has, this one pretends too. */
    constructor(readonly profile: Profile, like?: Device) {
        this.gens = [];
        this.restoreGenerators();
        this.show(undefined);
        if (like?.sequences) this.sequences = this.memory();
        if (like?.service?.files) this.service = { files: this.drive(like.service.files.save ?? []) };
    }

    on<E extends keyof Events>(event: E, listener: Events[E]): () => void {
        const all = this.listeners as { [name: string]: Events[E][] | undefined };
        if (!all[event]?.includes(listener)) all[event] = [...all[event] ?? [], listener];
        return () => { all[event] = all[event]?.filter(l => l !== listener); };
    }
    private emit<E extends keyof Events>(event: E, ...args: Parameters<Events[E]>): void;
    private emit(event: keyof Events, a?: unknown, b?: unknown): void {
        const list = this.listeners[event] as ((a: unknown, b: unknown) => void)[] | undefined;
        if (list) for (let i = 0; i < list.length; i++) list[i](a, b);
    }
    private later(act: () => void): void { queueMicrotask(() => { if (this.connected) act(); }); }

    // ------------------------------------------------------------------------------------ the scene

    /** The scene that is on the inputs. */
    get scene(): Play { return this.play; }

    /** Puts the scene of this id on the inputs, with the generators as it needs them; the panel that shows it is in
        the answer. */
    show(id: string | undefined): Play {
        this.restoreGenerators();
        const sources: Sources = { out: (i, t) => this.out(i, t), state: i => this.gens[i] };
        this.play = playOf(id, this.profile, sources);
        this.play.generators?.forEach((want, i) => Object.assign(this.gens[i] ?? {}, want));
        this.trig.running = true;
        this.lastFrame = 0;
        this.shown = undefined;
        this.later(() => this.emit("state"));
        return this.play;
    }

    private restoreGenerators(): void {
        this.profile.generators.forEach((g, i) => {
            const amplitude = g.min_vpp === g.max_vpp ? g.max_vpp : Math.min(i ? 2.4 : 3.2, g.max_vpp);
            this.gens[i] = {
                on: true, waveform: Math.max(0, g.waveforms.indexOf(i ? "Sine" : "Square")), frequency_hz: i ? 500 : 1000,
                amplitude_v: amplitude, offset_v: amplitude / 2 + 0.02, duty: 0.5,
            };
        });
    }

    async connect(): Promise<void> { this.start(); }
    start(): void {
        this.connected = true;
        this.emit("link", true);
        this.later(() => this.emit("ready"));
        this.clock = setInterval(() => this.tick(), 20);
    }
    disconnect(): void {
        clearInterval(this.clock);
        this.clock = undefined;
        if (!this.connected) return;
        this.connected = false;
        this.emit("link", false);
    }
    keep(): void { this.rooms.keep(); }

    push(s: Settings, running: boolean): void { this.settings = s; this.trig.running = running; this.later(() => this.emit("state")); }
    readonly fresh = true; // made of the page: nobody else sets it
    adopt(s: Settings): void { this.settings = s; }
    time(s: Settings): void { this.settings = s; }
    channel(s: Settings): void { this.settings = s; }
    trigger(s: Settings, o: { running?: boolean; mode?: boolean }): void {
        this.settings = s;
        if (o.running !== undefined) this.trig.running = o.running;
        else if (o.mode) this.trig.running = true;
        this.later(() => this.emit("state"));
    }
    levelSpan(): [number, number] { return [-1, 5.5]; }
    follow(): void { }
    forceTrigger(): void { this.trig.running = true; this.later(() => { this.frame(true); this.emit("state"); }); }
    subscribe(want: { frames?: boolean; stream_hz?: number }): void {
        if (want.frames !== undefined) { this.want.frames = want.frames; if (want.frames) this.trig.running = true; }
        if (want.stream_hz !== undefined) {
            this.want.stream_hz = want.stream_hz;
            if (want.stream_hz) {
                this.sent = 0;
                this.since = performance.now();
                this.later(() => this.emit("stream", this.streamNow()));
            }
        }
        this.later(() => this.emit("state"));
    }
    get running(): boolean { return this.trig.running; }
    get stream_hz(): number { return this.want.stream_hz; }
    streamRates(): { hz: number; eight: boolean }[] {
        return this.profile.instrument.MAX_STREAM_HZ ? STREAM.map(hz => ({ hz, eight: false })) : [];
    }
    get record(): { rate_hz: number; length: number } | undefined {
        const s = this.settings;
        if (!s) return undefined;
        const screen = this.profile.divisions_x * this.profile.tdiv_ns[s.timeDiv] * 1e-9;
        const own = s.timeDiv === this.play.panel.timeDiv ? this.play.rate_hz : undefined;
        const rate = own ?? Math.min(50_000_000, Math.round(2000 / screen));
        return { rate_hz: rate, length: Math.min(MAX_RECORD, Math.max(64, Math.round(rate * screen * 2))) };
    }

    generator(output: number): GeneratorState | undefined {
        const g = this.gens[output];
        return g && { ...g, actual_hz: g.frequency_hz };
    }
    setGenerator(output: number, want: Partial<GeneratorState>): void {
        if (this.gens[output]) Object.assign(this.gens[output], want);
        this.later(() => this.emit("state"));
    }
    setTable(output: number, values: ArrayLike<number>): void { this.table[output] = Float32Array.from(values); }

    setMeter(want: { on?: boolean; measures?: string }): void {
        Object.assign(this.meter, want);
        this.lastReading = 0;
        this.later(() => this.emit("state"));
    }

    info(): string[] { return ["demo"]; }

    // ------------------------------------------------------------------------------------ the signals

    /** The output of generator `i` at `t`, volts. */
    private out(i: number, t: number): number {
        const g = this.gens[i], spec = this.profile.generators[i];
        if (!g?.on) return 0;
        const x = t * g.frequency_hz % 1, p = x < 0 ? x + 1 : x, d = g.duty || 0.5;
        const shape = spec.waveforms[g.waveform] ?? "Square";
        const v = shape === "Sine" ? Math.sin(2 * Math.PI * p)
            : shape === "Triangle" ? p < d ? -1 + 2 * p / d : 1 - 2 * (p - d) / (1 - d)
            : shape === "Sawtooth" ? 2 * p - 1
            : shape === "Noise" ? 2 * Math.random() - 1
            : shape === "DC" ? 0
            : shape === "Custom" ? (this.table[i] ? this.table[i][p * this.table[i].length | 0] * 2 - 1 : 0)
            : p < d ? 1 : -1;
        // an output with no middle level swings from 0 V to the amplitude, and DC stands at the amplitude
        const middle = spec.offset ? g.offset_v : shape === "DC" ? g.amplitude_v : g.amplitude_v / 2 + 0.02;
        return middle + v * g.amplitude_v / 2;
    }

    /** Volts at analog input `input` at `t`. */
    private voltsAt(input: number, t: number): number {
        return this.play.volts(Math.max(0, bitsOf(this.profile.available).indexOf(input)), t, this.noise);
    }

    /** The logic lines: what the inputs read, above their thresholds, where the instrument has no lines of its own. */
    private logicAt(t: number): number {
        if (!this.profile.linesFromAnalog) return this.play.lines?.(t) ?? (this.out(0, t) > 1.65 ? 2 : 0) | (Math.floor(t * 4000) & 0x3FFF) << 2;
        let v = 0;
        for (let i = 0; i < this.profile.lines.length; i++) if (this.voltsAt(i, t) > (this.settings?.channel[i]?.threshold ?? 1.65)) v |= 1 << i;
        return v;
    }

    private code(input: number, t: number): number { return Math.max(0, Math.min(4095, Math.round((this.voltsAt(input, t) - LOW) / STEP))); }

    // ------------------------------------------------------------------------------------ captures and the stream

    private tick(): void {
        if (!this.connected || !this.settings) return;
        const now = performance.now();
        if (this.meter.on) this.reading(now);
        if (this.profile.counter && now - this.lastCount >= 500) this.count(now);
        if (this.want.stream_hz) this.stream();
        else if (this.want.frames && this.trig.running) {
            const h = this.record!;
            if (now - this.lastFrame >= Math.max(this.play.every_ms, h.length / h.rate_hz * 1000)) this.frame(false);
        }
    }

    private reading(now: number): void {
        if (now - this.lastReading < 250) return;
        this.lastReading = now;
        const name = this.meter.measures || this.profile.meter_functions[0];
        const [value, wander, unit] = READINGS[name] ?? READINGS.VoltsDC;
        const t = now / 1000;
        // continuity: the probes are lifted now and then
        const open = name === "Continuity" && t % 8 > 6;
        this.emit("meter", meterReading(MEASURES[name] ?? Viewer.MeterFunction.VoltsDC, unit,
            open ? undefined : value + wander * (Math.sin(t / 2.3) + 0.3 * (Math.random() - 0.5)), open, false));
    }

    private count(now: number): void {
        this.lastCount = now;
        const r = new Viewer.CounterReading(), hz = this.play.hz && this.play.hz * (1 + 2e-5 * (Math.random() - 0.5));
        r.channel = 0;
        r.hertz = Viewer.Frequency.fromNumber(hz, AdHoc.RoundingMode.HALF_EVEN);
        r.edges = Math.round(hz);
        r.gate_us = 1_000_000;
        this.emit("counter", r);
    }

    private watched(t: number): number {
        const s = this.settings!;
        return s.digital ? this.logicAt(t) >> s.logicBit & 1 : this.voltsAt(s.source, t);
    }

    /** The instant of the trigger: searched over two records after `from`. */
    private find(from: number, dt: number, span: number): number | undefined {
        const s = this.settings!, falling = this.profile.slopes[s.edge] === "Falling";
        const level = s.digital ? 0.5 : s.level, hysteresis = s.digital ? 0.4 : 0.1;
        let armed = false;
        for (let i = 0; i < span; i++) {
            const v = this.watched(from + i * dt);
            if (!falling) {
                if (armed && v >= level) return from + i * dt;
                if (v <= level - hysteresis) armed = true;
            } else {
                if (armed && v < level) return from + i * dt;
                if (v >= level + hysteresis) armed = true;
            }
        }
        return undefined;
    }

    /** A capture: of now, or `held` - a record of the memory, taken at another instant. */
    private frame(forced: boolean, held?: Held): void {
        const s = this.settings!, now = this.record!;
        const rate = now.rate_hz, n = held?.samples ?? now.length, dt = 1 / rate, pre = Math.min(n - 1, Math.round(s.position / COLUMNS * now.length / 2));
        const t = held?.at ?? performance.now() / 1000;
        const from = this.play.from?.(t) ?? t;
        const mode = this.profile.trigger_modes[s.triggerMode];
        const at = mode === "Free" ? undefined : this.find(from, dt, Math.min(2 * n, 20000));
        this.lastFrame = performance.now();
        if (at === undefined && mode !== "Auto" && mode !== "Free" && !forced && !held) return;
        const start = (at ?? from + pre * dt) - pre * dt;
        const peak = !!s.inputs && this.profile.acquires[s.acquire] === "Peak";
        const per = peak ? 2 : 1, inputs = bitsOf(s.inputs);
        const codes: Uint16Array[] = [];
        const frame: Frame = {
            rate_hz: rate * per, peak, triggerIndex: pre * per, triggered: at !== undefined, inputs: s.inputs,
            volts: [], step: [], low: [], high: [], logic: undefined, lines: s.lines, boxcar: 1,
            capture: probe => this.packed(codes, inputs, rate, pre, frame, probe),
        };
        this.noise = held?.noise ?? (this.profile.acquires[s.acquire] === "Average" ? 0.25 : 1);
        this.rooms.next();
        for (const input of inputs) {
            const out = codes[input] = new Uint16Array(n * per);
            for (let i = 0; i < n; i++) {
                if (!peak) { out[i] = this.code(input, start + i * dt); continue; }
                let lo = 4095, hi = 0;
                for (let k = 0; k < 8; k++) { const c = this.code(input, start + (i + k / 8) * dt); if (c < lo) lo = c; if (c > hi) hi = c; }
                out[2 * i] = lo;
                out[2 * i + 1] = hi;
            }
            const volts = frame.volts[input] = this.rooms.of(input, n * per);
            for (let i = 0; i < volts.length; i++) volts[i] = LOW + out[i] * STEP;
            frame.step[input] = STEP;
            frame.low[input] = LOW;
            frame.high[input] = LOW + 4095 * STEP;
        }
        if (s.lines) {
            const out = frame.logic = new Uint16Array(n * per);
            for (let i = 0; i < n; i++) { const v = this.logicAt(start + i * dt) & s.lines; for (let k = 0; k < per; k++) out[i * per + k] = v; }
        }
        this.noise = 1;
        this.shown = frame;
        this.emit("frame", frame);
        if (mode === "Single" && !held) { this.trig.running = false; this.emit("state"); }
    }

    private packed(codes: Uint16Array[], inputs: number[], rate: number, pre: number, frame: Frame, probe: (input: number) => number): Viewer.Capture {
        const c = new Viewer.Capture(), list = bitsOf(this.profile.available), per = frame.peak ? 2 : 1;
        c.record = ++this.sequence >>> 0;
        c.triggered = frame.triggered;
        const blocks = c.blocks_new(inputs.length);
        inputs.forEach((input, b) => blocks[b] = block(rate * 1000, {
            channel: list.indexOf(input), codes: codes[input], nv_per_code: STEP * 1e9, zero_q8: -LOW / STEP * 256, probe_tenths: probe(input) * 10,
            first: -pre * 1000, period: 1000,
        }, per, Viewer.SampleFormat.U16, 1));
        if (frame.logic) {
            const once = new Uint16Array(frame.logic.length / per);
            for (let i = 0; i < once.length; i++) once[i] = frame.logic[i * per];
            c.lines = packedLines(rate * 1000, frame.lines, once, -pre * 1000, 1000);
        }
        return c;
    }

    private streamNow(): Stream {
        const s = this.settings!, hz = this.want.stream_hz, inputs = bitsOf(s.inputs), lines = inputs.length ? 0 : s.lines;
        const list = bitsOf(this.profile.available);
        return {
            rate_hz: hz, inputs, logic: lines,
            step: inputs.map(() => STEP), low: inputs.map(() => LOW), high: inputs.map(() => LOW + 4095 * STEP),
            start: probe => {
                const start = new Viewer.StreamStart();
                start.tick_hz = hz * 1000;
                start.period = 1000;
                start.format = inputs.length ? Viewer.SampleFormat.U16 : Viewer.SampleFormat.U8;
                start.divisor = 1;
                start.lines = lines;
                start.width = inputs.length ? 0 : 16;
                const slots = start.slots_new(inputs.length);
                inputs.forEach((input, k) => slots[k] = slot(list.indexOf(input), Viewer.SlotKind.Value, STEP * 1e9, -LOW / STEP * 256, probe(input) * 10));
                return start;
            },
        };
    }

    private stream(): void {
        const s = this.settings!, rate = this.want.stream_hz, inputs = bitsOf(s.inputs), k = inputs.length;
        const due = Math.floor((performance.now() - this.since) / 1000 * rate);
        if (due - this.sent > rate) { // the tab slept: what was not made is lost
            this.emit("lost", due - this.sent - CHUNK, this.sent);
            this.sent = due - CHUNK;
        }
        while (due - this.sent >= Math.min(CHUNK, rate / 50)) {
            const n = Math.min(CHUNK, due - this.sent);
            let piece: Piece;
            if (!k) {
                const logic = new Uint16Array(n);
                for (let i = 0; i < n; i++) logic[i] = this.logicAt((this.sent + i) / rate) & s.lines;
                piece = { volts: [], logic };
            } else {
                const codes = new Uint8Array(2 * n * k);
                const volts = inputs.map(() => new Float32Array(n));
                for (let i = 0; i < n; i++)
                    for (let e = 0; e < k; e++) {
                        const code = this.code(inputs[e], (this.sent + i) / rate), at = 2 * (i * k + e);
                        codes[at] = code;
                        codes[at + 1] = code >> 8;
                        volts[e][i] = LOW + code * STEP;
                    }
                piece = { volts, codes };
            }
            this.emit("piece", piece, this.sent);
            this.sent += n;
        }
    }

    // ------------------------------------------------------------------------------------ segments and averaging

    private memory(): Sequences {
        const demo = this;
        let taking = false, stopped = false, captures: Held[] = [];
        const length = (samples?: number) => Math.max(80, Math.min(MAX_RECORD, Math.round(samples ?? demo.record?.length ?? 4000)));
        const show = async (number: number): Promise<void> => {
            const held = captures.find(c => c.number === number);
            if (held && demo.connected && demo.settings) demo.frame(true, held);
        };
        return {
            most: (samples?: number) => Math.min(2048, Math.floor(MEMORY / length(samples))),
            get taking() { return taking; },
            get captures() { return captures; },
            async acquire(want: SequenceWant): Promise<void> {
                if (taking) throw new Error("The instrument is busy");
                if (!demo.connected || !demo.settings) throw new Error("Disconnected");
                taking = true;
                stopped = false;
                captures = [];
                demo.trig.running = false;
                demo.emit("state");
                await new Promise(r => setTimeout(r, 600)); // taking them takes a moment
                const samples = length(want.samples), base = performance.now() / 1000;
                if (!stopped) {
                    // records one after another: each of another instant of the scene
                    if ("average" in want)
                        captures = Array.from({ length: Math.max(1, Math.min(50, Math.round(want.positions))) }, (_, number) => ({ number, at: base, noise: 1 / Math.sqrt(Math.max(1, want.average)), samples }));
                    else captures = Array.from({ length: Math.max(1, Math.min(Math.round(want.segments), Math.floor(MEMORY / samples))) },
                        (_, number) => ({ number, at: base + number * 0.9, seconds: number * 0.9, triggered: true, noise: 1, samples }));
                }
                taking = false;
                demo.emit("state");
                if (captures.length) await show(captures[0].number);
            },
            show,
            stop: () => { stopped = true; },
        };
    }

    // ------------------------------------------------------------------------------------ the files of its drive

    private drive(save: readonly { name: string }[]): NonNullable<Service["files"]> {
        let names = ["DEMO0001.adh", "DEMO0001.csv"], saved = 1;
        /** The capture on the screen, as the file of that name holds it. */
        const bytes = (name: string): Uint8Array => {
            const f = this.shown;
            if (!f) throw new Error("No capture to save");
            if (name.endsWith(".adh")) return writeFrames([f], { profile: this.profile });
            const inputs = bitsOf(f.inputs), per = f.peak ? 2 : 1, rows = [["t", ...inputs.map(i => `ch${i + 1}`)].join(",")];
            const n = f.volts[inputs[0]]?.length ?? 0;
            for (let k = 0; k < n; k += per)
                rows.push([((k - f.triggerIndex) / f.rate_hz).toPrecision(6), ...inputs.map(i => f.volts[i]![k].toFixed(3))].join(","));
            return new TextEncoder().encode(rows.join("\n") + "\n");
        };
        return {
            list: async () => ({ files: this.shown ? names.map(name => ({ id: name, name, bytes: bytes(name).length })) : [] }),
            read: async file => bytes(file.id),
            remove: async file => { names = names.filter(n => n !== file.id); },
            // the keys of the instrument of the screen, in their order: a picture of its screen is not made here
            save: save.map(({ name }) => ({
                name,
                run: async () => {
                    if (name !== "Capture") throw new Error("The demo saves data files only");
                    names = [`DEMO${String(++saved).padStart(4, "0")}.adh`, ...names];
                },
            })),
        };
    }
}
