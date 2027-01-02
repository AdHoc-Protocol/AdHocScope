// An instrument that lives in the page: to try the interface without a board. PA1 listens to its own square generator
// ( as if wired to PB9 ), PB1 is the pin of its waveform generator, the other analog inputs take tones of their own; of the
// digital inputs PB0 is a UART line that talks, PB1 the waveform, PB9 the square generator, the others count.

import {
    G4, Scope, decodeCalibration, listOf16, topRate, bitsOf, CONVERTERS, GAIN_INPUTS, INPUTS, MEMORY,
    type Frame, type Horizontal, type Vertical, type Trigger, type Generator, type Subscription, type Wave,
} from "../core/scope.ts";

const BAUD = 9600, TEXT = "AdHoc G431 instrument\r\n";
const STREAM_CHUNK = 512;
const WAVE_INPUT = 11; // PB1
/** Readings a second of one converter at its rated clock: what Average has time for comes of it. */
const ONE_CONVERTER = 2833333;

export class DemoScope extends Scope {
    private clock: ReturnType<typeof setInterval> | undefined;
    private sent = 0;
    private streamFrom = 0;
    private sequence = 0;
    private lastFrame = 0;

    start(): void {
        this.connected = true;
        const info = new G4.Info();
        info.major = 1;
        info.uid_new();
        info.hse_hz = 8000000;
        info.vdda_mv = 3300;
        this.raw = info;
        this.wiring = { joined: [] };
        const cal = new G4.Calibration();
        cal.uv_per_code_new();
        cal.zero_code_new();
        cal.converter_offset_new();
        cal.converter_gain_new();
        this.calibration = decodeCalibration(cal, 3300);
        this.horizontal = { inputs: 2, logic: 0, rate_hz: 1000000, length: 8000, pretrigger_permille: 125, acquire: 0, overclock: 0 };
        for (const i of bitsOf(GAIN_INPUTS)) this.vertical[i] = { input_range: 0, offset: 0 };
        this.trigger = { mode: 0, source: 1, digital: false, edge: 0, level: 2048, hysteresis: 60, logic_bit: 0, running: true };
        this.generator = { on: true, frequency_hz: 1000, duty_permille: 500 };
        this.actual_mhz = 1000_000;
        this.wave = { on: true, shape: 0, frequency_hz: 250, amplitude: 3000, offset: 2048, duty_permille: 500 };
        this.wave_mhz = 250_000;
        this.subscription = { frames: false, stream_hz: 0, stream_8_bit: false, settings: false };
        this.refreshInfo();
        this.emit("link", true);
        this.getState();
        this.clock = setInterval(() => this.tick(), 20);
    }

    private later(act: () => void): void { queueMicrotask(() => { if (this.connected) act(); }); }

    override disconnect(): void {
        clearInterval(this.clock);
        this.clock = undefined;
        if (!this.connected) return;
        this.connected = false;
        this.emit("link", false);
    }

    override getState(): void {
        this.later(() => {
            this.emit("info", this.info!);
            this.emit("calibration", this.calibration!);
            this.emit("wiring", this.wiring!);
            this.emit("horizontal", this.horizontal!);
            for (const i of bitsOf(GAIN_INPUTS)) this.emit("vertical", i, this.vertical[i]!);
            this.emit("trigger", this.trigger!);
            this.emit("generator", this.generator!, this.actual_mhz);
            this.emit("wave", this.wave!, this.wave_mhz);
            this.emit("subscription", this.subscription!);
        });
    }
    override setHorizontal(patch: Partial<Horizontal>): void {
        const before = this.horizontal!.inputs, h = Object.assign(this.horizontal!, patch);
        if (!h.inputs && !h.logic) h.inputs = 2;
        this.fit();
        this.later(() => {
            if (h.inputs !== before) this.refreshInfo();
            this.emit("horizontal", { ...h });
        });
    }
    /** The rate and the length the instrument can give for the selection. */
    private fit(): void {
        const h = this.horizontal!, analog = bitsOf(h.inputs).length;
        h.rate_hz = Math.min(this.most(), Math.max(1, h.rate_hz));
        h.length = Math.min(Math.floor(MEMORY / Math.max(1, analog + (h.logic ? 1 : 0))), Math.max(16, h.length));
    }
    override setWiring(joined: readonly number[]): void {
        const w = this.wiring = { joined: joined.filter(g => g).slice(0, CONVERTERS) };
        this.later(() => {
            this.refreshInfo();
            this.fit();
            this.emit("wiring", w);
            this.emit("horizontal", { ...this.horizontal! });
        });
    }
    /** Instants a second at the most: the fastest clocks, with the converters wired and the gains as they are. */
    private most(): number {
        const h = this.horizontal!;
        return topRate(h.inputs, this.gained(), h.inputs ? 3 : 2, this.wiring!.joined);
    }
    override setVertical(input: number, patch: Partial<Vertical>): void {
        const at = this.vertical[input];
        if (!at) return;
        const v = Object.assign(at, patch);
        this.later(() => this.refreshInfo());
        this.later(() => this.emit("vertical", input, { ...v }));
    }
    override setTrigger(patch: Partial<Trigger>): void {
        const t = Object.assign(this.trigger!, patch);
        if (patch.mode !== undefined && patch.running === undefined) t.running = true;
        this.later(() => this.emit("trigger", { ...t }));
    }
    override setGenerator(patch: Partial<Generator>): void {
        const g = Object.assign(this.generator!, patch);
        const period = Math.max(2, Math.round(170e6 / g.frequency_hz));
        this.actual_mhz = g.on ? Math.round(170e9 / period) : 0;
        this.later(() => this.emit("generator", { ...g }, this.actual_mhz));
    }
    override setWave(patch: Partial<Wave>): void {
        const w = Object.assign(this.wave!, patch);
        this.wave_mhz = w.on ? w.frequency_hz * 1000 : 0;
        this.later(() => this.emit("wave", { ...w }, this.wave_mhz));
    }
    /** One period of Shape.Table, -1 .. 1. */
    private table: Float32Array = new Float32Array(1);
    override setWaveTable(codes: ArrayLike<number>): void {
        this.table = Float32Array.from(codes, c => c * 2 / 4095 - 1);
    }
    override subscribe(patch: Partial<Subscription>): void {
        const s = Object.assign(this.subscription!, patch);
        if (patch.frames) this.trigger!.running = true;
        this.later(() => this.emit("subscription", { ...s }));
        if (patch.stream_hz) {
            this.sent = 0;
            this.streamFrom = performance.now();
            const h = this.horizontal!, inputs = bitsOf(h.inputs);
            this.later(() => this.emit("stream", {
                rate_hz: s.stream_hz, tick_hz: s.stream_hz * 1000, acquire: h.acquire, overclock: h.overclock, inputs,
                logic: inputs.length ? 0 : h.logic, range: inputs.map(i => this.vertical[i]?.input_range ?? 0),
                converter: inputs.map((_, e) => e % CONVERTERS), offset_ticks: inputs.map(() => 0), bits: s.stream_8_bit ? 8 : 12,
            }));
        }
        if (patch.frames) this.later(() => this.emit("trigger", { ...this.trigger! }));
    }
    override setCalibration(c: InstanceType<typeof G4.Calibration>): void {
        this.later(() => { this.calibration = decodeCalibration(c, 3300); this.emit("done"); this.emit("calibration", this.calibration); });
    }
    override forceTrigger(): void {
        this.trigger!.running = true;
        this.later(() => this.emit("trigger", { ...this.trigger! }));
        this.frame(true);
    }
    override restart(): void {
        this.later(() => { this.emit("done"); this.disconnect(); });
    }

    // ------------------------------------------------------------------------------------ the signals

    protected square(t: number): number {
        const g = this.generator!;
        if (!g.on) return 0;
        const p = t * this.actual_mhz / 1000 % 1;
        return (p < 0 ? p + 1 : p) < g.duty_permille / 1000 ? 1 : 0;
    }

    /** The waveform generator, volts. */
    protected waved(t: number): number {
        const w = this.wave!;
        if (!w.on) return 0;
        const x = t * w.frequency_hz % 1, p = x < 0 ? x + 1 : x, d = w.duty_permille / 1000;
        const v = w.shape === 0 ? Math.sin(2 * Math.PI * p)
            : w.shape === 1 ? p < d ? -1 + 2 * p / d : 1 - 2 * (p - d) / (1 - d)
            : w.shape === 2 ? 2 * p - 1
            : w.shape === 3 ? p < d ? 1 : -1
            : w.shape === 4 ? 2 * Math.random() - 1
            : w.shape === 6 ? this.table[p * this.table.length | 0] : 0;
        return (w.offset + v * w.amplitude / 2) * 3.3 / 4095;
    }

    /** A UART line, 8N1, its text with a pause after each time. */
    private uart(t: number): number {
        const bits = TEXT.length * 10, bit = Math.floor(t * BAUD) % (bits + 160);
        if (bit < 0 || bit >= bits) return 1;
        const byte = TEXT.charCodeAt(Math.floor(bit / 10)), at = bit % 10;
        return at === 0 ? 0 : at === 9 ? 1 : byte >> (at - 1) & 1;
    }

    /** PB0 .. PB15 at `t`. */
    protected logic(t: number): number {
        const count = Math.floor(t * 20000) & 0x3FFF;
        return this.uart(t) | (this.waved(t) > 1.65 ? 2 : 0) | (count << 2 & ~0x200) | this.square(t) << 9;
    }

    /** Volts at analog input `input` at `t`. */
    protected volts_at(input: number, t: number): number {
        if (input === 1) return this.square(t) * 3.25 + 0.02;
        if (input === WAVE_INPUT) return this.waved(t);
        const x = (t * (100 + 50 * input)) % 1;
        return 1.65 + 1.2 * (input % 3 === 2 ? 2 * Math.abs(2 * x - 1) - 1 : Math.sin(2 * Math.PI * x + input));
    }

    /** The 12-bit code of analog input `input` at `t`; `noise` - how far a reading strays, codes. */
    protected code(input: number, t: number, noise = 12): number {
        const gain = 1 << (this.vertical[input]?.input_range ?? 0);
        return Math.max(0, Math.min(4095, this.volts_at(input, t) / 3.3 * 4095 * gain + (Math.random() - 0.5) * noise));
    }

    /** What the trigger compares, at `t`. */
    private watched(t: number): number {
        const tr = this.trigger!;
        return tr.digital ? this.logic(t) >> tr.logic_bit & 1 : this.code(tr.source, t);
    }

    // ------------------------------------------------------------------------------------ captures and the stream

    private tick(): void {
        if (!this.connected) return;
        const s = this.subscription!;
        if (s.stream_hz) this.stream();
        else if (s.frames && this.trigger!.running) {
            const h = this.horizontal!;
            // no faster than the record is long, as the instrument
            if (performance.now() - this.lastFrame >= Math.max(40, h.length / h.rate_hz * 1000)) this.frame(false);
        }
    }

    /** The instant of the trigger: searched over two records after `from`. */
    private find(from: number, dt: number, span: number): number | undefined {
        const tr = this.trigger!;
        const level = tr.digital ? 1 : tr.level, hysteresis = tr.digital ? tr.edge ? 0 : 1 : Math.max(1, tr.hysteresis);   // a line is 0 or 1
        let armed = false;
        for (let i = 0; i < span; i++) {
            const v = this.watched(from + i * dt);
            if (tr.edge === 0) {
                if (armed && v >= level) return from + i * dt;
                if (v <= level - hysteresis) armed = true;
            } else {
                if (armed && v < level) return from + i * dt;
                if (v >= level + hysteresis) armed = true;
            }
        }
        return undefined;
    }

    private frame(forced: boolean): void {
        const h = this.horizontal!, tr = this.trigger!;
        this.lastFrame = performance.now();
        const rate = h.rate_hz, n = h.length, dt = 1 / rate, pre = Math.round(n * h.pretrigger_permille / 1000);
        const now = performance.now() / 1000;
        const at = this.find(now, dt, Math.min(2 * n, 20000));
        if (at === undefined && tr.mode !== 0 && !forced) return;
        const start = (at ?? now + pre * dt) - pre * dt;
        const peak = !!h.inputs && h.acquire === 2 && rate < this.most() / 4;
        const acquire = peak ? 2 : h.inputs && h.acquire === 1 ? 1 : 0;
        // Average: an instant is the mean of the readings the converters have time for, its noise smaller
        const readings = acquire === 1 && rate < ONE_CONVERTER ? Math.min(256, 1 << Math.floor(Math.log2(ONE_CONVERTER / rate))) : 1;
        const noise = 12 / Math.sqrt(readings);
        const ch: Frame["ch"] = new Array(INPUTS).fill(undefined);
        const range = new Array<number>(INPUTS).fill(0);
        for (const input of bitsOf(h.inputs)) {
            const out = new Uint16Array(peak ? 2 * n : n);
            if (!peak) for (let i = 0; i < n; i++) out[i] = this.code(input, start + i * dt, noise) * 16;
            else for (let i = 0; i < n; i++) {
                let lo = 4095, hi = 0;
                for (let k = 0; k < 8; k++) { const c = this.code(input, start + (i + k / 8) * dt); if (c < lo) lo = c; if (c > hi) hi = c; }
                out[2 * i] = lo * 16;
                out[2 * i + 1] = hi * 16;
            }
            ch[input] = listOf16(out);
            range[input] = this.vertical[input]?.input_range ?? 0;
        }
        const f: Frame = {
            sequence: this.sequence++, acquire, overclock: h.overclock, rate_hz: rate, trigger_index: pre, trigger_offset: 0,
            triggered: at !== undefined, inputs: h.inputs, ch, range, zero: this.calibration!.zero, logic_pins: h.logic, ways: 1,
        };
        if (h.logic) {
            const out = new Uint16Array(n);
            for (let i = 0; i < n; i++) out[i] = this.logic(start + i * dt) & h.logic;
            f.logic = listOf16(out);
        }
        this.emit("frame", f);
        if (tr.mode === 2) { tr.running = false; this.emit("trigger", { ...tr }); }
    }

    private stream(): void {
        const s = this.subscription!, h = this.horizontal!, rate = s.stream_hz, inputs = bitsOf(h.inputs), k = inputs.length;
        const due = Math.floor((performance.now() - this.streamFrom) / 1000 * rate);
        if (due - this.sent > rate) { // the tab slept: what was not made is lost
            this.emit("lost", due - this.sent - STREAM_CHUNK, this.sent);
            this.sent = due - STREAM_CHUNK;
        }
        while (due - this.sent >= Math.min(STREAM_CHUNK, rate / 50)) {
            const n = Math.min(STREAM_CHUNK, due - this.sent);
            if (!k) {
                const logic = new Uint16Array(n);
                for (let i = 0; i < n; i++) logic[i] = this.logic((this.sent + i) / rate) & h.logic;
                this.emit("samples", { logic }, this.sent);
            } else {
                const codes = s.stream_8_bit ? undefined : new Uint16Array(n * k);
                const high = codes ? undefined : new Uint8Array(n * k);
                for (let i = 0; i < n; i++)
                    for (let e = 0; e < k; e++) {
                        const code = this.code(inputs[e], (this.sent + i) / rate);
                        if (codes) codes[i * k + e] = code * 16;
                        else high![i * k + e] = code / 16;
                    }
                this.emit("samples", codes ? { codes } : { high: high! }, this.sent);
            }
            this.sent += n;
        }
    }
}
