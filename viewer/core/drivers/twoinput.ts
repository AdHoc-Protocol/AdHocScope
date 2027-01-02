// What the drivers of the two-input instruments with a multimeter share ( f2c23t.ts, f2c53t.ts, hantek.ts ): the capture
// in volts, the logic lines read from the inputs above a threshold ( these instruments have no digital inputs of their
// own ), the common Capture of a record, the readings, and what a Device of them does alike.

import type { Follow } from "../follow.ts";
import Viewer from "../../../common/typescript/protocol/Viewer/gen/Viewer";
import { LinkDevice, type Conn } from "../link.ts";
import { block, lines as packedLines } from "../capture.ts";
import { UNITS_PER_DIV, type Device, type Frame, type GeneratorState, type Profile, type Settings } from "../device.ts";

export const INPUTS = [0, 1] as const;

/** A logic input of 3.3 V: the middle of it, and the least swing that says the line itself where its middle is; volts
    at the tip of the probe. */
const LOGIC_V = 1.65, SWING_V = 0.5;

/** The ticks of a record of `rate_hz` samples a second, a whole number of them from one sample to the next. */
export function clockOf(rate_hz: number): { tick_hz: number; period: number } {
    const period = Math.max(1, Math.min(1000, Math.floor(4_000_000_000 / rate_hz)));
    return { tick_hz: Math.max(1, Math.round(rate_hz * period)), period };
}

/** The codes of one input as taken, in units of 1 / `divisor` of a code; a peak record: the lowest and the highest of
    each instant in turn. */
export interface Taken {
    codes: ArrayLike<number>; format: Viewer.SampleFormat.U8 | Viewer.SampleFormat.U16; divisor: number;
    nv_per_code: number; zero_q8: number;
}

export class TwoFrame implements Frame {
    rate_hz = 0; peak = false; triggerIndex = 0; triggered = false; inputs = 0; lines = 0; boxcar = 1;
    readonly volts: (Float32Array | undefined)[] = [undefined, undefined];
    readonly step = [0, 0];
    readonly low = [0, 0];
    readonly high = [0, 0];
    logic: Uint16Array | undefined;
    record = 0;
    readonly taken: (Taken | undefined)[] = [undefined, undefined];

    capture(probe: (input: number) => number): Viewer.Capture {
        const c = new Viewer.Capture();
        c.record = this.record >>> 0;
        c.triggered = this.triggered;
        const peak = this.peak ? 2 : 1, clock = clockOf(this.rate_hz / peak);
        const first = -Math.round(this.triggerIndex / peak) * clock.period;
        const inputs = INPUTS.filter(i => this.taken[i] !== undefined);
        const blocks = c.blocks_new(inputs.length);
        inputs.forEach((i, b) => {
            const t = this.taken[i]!;
            blocks[b] = block(clock.tick_hz, {
                channel: i, codes: t.codes, nv_per_code: t.nv_per_code, zero_q8: t.zero_q8,
                probe_tenths: Math.round(probe(i) * 10), first, period: clock.period,
            }, peak, t.format, t.divisor);
        });
        const logic = this.logic;
        if (logic && this.lines) {
            let states = logic;
            if (this.peak) {   // one state an instant: high where the line was high in it
                states = new Uint16Array(logic.length >> 1);
                for (let i = 0; i < states.length; i++) states[i] = logic[2 * i] | logic[2 * i + 1];
            }
            c.lines = packedLines(clock.tick_hz, this.lines, states, first, clock.period);
        }
        return c;
    }
}

/** Where line of input cuts `volts`: the middle of its swing, else of a 3.3 V input. `probe` - the factor. */
export function thresholdOf(volts: Float32Array, probe: number): number {
    let low = volts[0] ?? 0, high = low;
    for (let i = 1; i < volts.length; i++) {
        const v = volts[i];
        if (v < low) low = v;
        else if (v > high) high = v;
    }
    return (high - low) * probe >= SWING_V ? (low + high) / 2 : LOGIC_V / probe;
}

/** Sets `bit` of out[i] where the line is high; it rises above `at + hysteresis` and falls below `at - hysteresis`.
    `high` - the line before the first sample; returns it after the last. */
export function cutLine(volts: Float32Array, at: number, hysteresis: number, bit: number, out: Uint16Array, high = volts[0] > at): boolean {
    const up = at + hysteresis, down = at - hysteresis;
    for (let i = 0; i < volts.length; i++) {
        const v = volts[i];
        high = high ? v >= down : v > up;
        if (high) out[i] |= bit;
    }
    return high;
}

export const MEASURES: { readonly [name: string]: Viewer.MeterFunction } = {
    Auto: Viewer.MeterFunction.Auto, VoltsDC: Viewer.MeterFunction.VoltsDC, VoltsAC: Viewer.MeterFunction.VoltsAC,
    MilliVoltsDC: Viewer.MeterFunction.MilliVoltsDC, MilliVoltsAC: Viewer.MeterFunction.MilliVoltsAC,
    AmperesDC: Viewer.MeterFunction.AmperesDC, AmperesAC: Viewer.MeterFunction.AmperesAC,
    MilliAmperesDC: Viewer.MeterFunction.MilliAmperesDC, MilliAmperesAC: Viewer.MeterFunction.MilliAmperesAC,
    Resistance: Viewer.MeterFunction.Resistance, Continuity: Viewer.MeterFunction.Continuity, Diode: Viewer.MeterFunction.Diode,
    Capacitance: Viewer.MeterFunction.Capacitance, TemperatureC: Viewer.MeterFunction.TemperatureC,
    TemperatureF: Viewer.MeterFunction.TemperatureF, LiveWire: Viewer.MeterFunction.LiveWire, Loop4to20mA: Viewer.MeterFunction.Loop4to20mA,
};

export function meterReading(measures: Viewer.MeterFunction, unit: Viewer.Unit, value: number | undefined, overload: boolean, hold: boolean,
    relative?: number): Viewer.MeterReading {
    const r = new Viewer.MeterReading();
    r.measures = measures;
    r.unit = unit;
    r.value = value;
    r.relative = relative;
    r.overload = overload;
    r.hold = hold;
    return r;
}

/** The drawn waveform the instrument tells, codes 0 … 255: taken into `g` when it is not the one `known` - its own
    echo of what was sent changes nothing. Returns the codes known now. */
export function waveTold(g: GeneratorState, codes: Uint8Array, known: Uint8Array | undefined): Uint8Array {
    if (known && codes.length === known.length && codes.every((v, i) => v === known[i])) return known;
    g.table = Float32Array.from(codes, v => v / 255);
    return codes.slice();
}

export function healthOf(battery_mv: number, charging: boolean, percent?: number): Viewer.Health {
    const set = Viewer.Health.set;
    let h = set.battery_mv(Viewer.Health.EMPTY_PACK, Math.round(battery_mv));
    h = set.charging(h, charging);
    return percent === undefined ? h : set.battery_percent(h, percent);
}

/** The finest of `ranges` input ranges that reaches both edges of the screen, for an instrument that has no offset of its
    own: on range r its converter reads `above( r )` codes over 0 V and `below( r )` under it, `perCode( r )` volts each. */
export function rangeFor(profile: Profile, s: Settings, input: number, ranges: number, perCode: (range: number) => number,
    above: (range: number) => number, below: (range: number) => number): number {
    const c = s.channel[input], half = profile.divisions_y / 2, div = profile.vdiv_mv[c.voltsDiv] / 1000;
    const top = (half - c.offset / UNITS_PER_DIV) * div, bottom = (half + c.offset / UNITS_PER_DIV) * div;
    for (let r = 0; r < ranges; r++) {
        const step = perCode(r);
        if (above(r) * step >= top * 0.95 && below(r) * step >= bottom * 0.95) return r;
    }
    return ranges - 1;
}

/** A Device of a two-input instrument: the panel as last pushed, the lines read from the inputs, `ready`. */
export abstract class TwoInput<C extends Conn> extends LinkDevice<C> implements Device {
    abstract readonly profile: Profile;
    protected last: Settings | undefined;
    protected runs: boolean | undefined;
    protected meterOn = false;
    protected wantFrames = false;
    protected wantStream = 0;
    /** The instrument echoed the subscription: all it tells of itself has come. */
    protected echoed = false;
    private told = false;
    /** Of each line, volts at the input where it was cut last. */
    protected readonly thresholds = [LOGIC_V, LOGIC_V];

    get running(): boolean | undefined { return this.runs; }

    /** What the keys of the instrument change. */
    protected abstract readonly atKeys: Follow;

    protected reset(): void {
        this.atKeys.reset();
        this.echoed = this.told = false;
        this.runs = undefined;
    }
    protected override closed(): void { this.reset(); }

    /** `ready` once, when the instrument has told its state. */
    protected ready(known: boolean): void {
        if (this.told || !this.echoed || !known) return;
        this.told = true;
        this.emit("ready");
    }

    protected factor(input: number): number { return this.profile.probes[this.last?.channel[input]?.probe ?? 0] ?? 1; }
    /** An input is on: taken as it is, or as a logic line. */
    protected taken(s: Settings, input: number): boolean { return ((s.inputs | s.lines) >>> input & 1) !== 0; }
    /** The input the trigger watches, and the level it watches for, volts at the input. */
    protected watched(s: Settings): number { return (s.digital ? s.logicBit : s.source) & 1; }
    protected level(s: Settings): number { return s.digital ? this.thresholds[this.watched(s)] : s.level; }

    /** Cuts the taken lines out of the volts of a frame; then the trigger of a line follows its threshold. */
    protected cut(f: TwoFrame): void {
        const s = this.last, lines = (s?.lines ?? 0) & f.inputs;
        if (!s || !lines) return;
        const n = f.volts[lines & 1 ? 0 : 1]!.length, out = new Uint16Array(n);
        const was = this.thresholds[this.watched(s)];
        for (const i of INPUTS) {
            if (!(lines >>> i & 1)) continue;
            const volts = f.volts[i]!, at = this.thresholds[i] = s.channel[i]?.threshold ?? thresholdOf(volts, this.factor(i));
            cutLine(volts, at, 2 * f.step[i], (1 << i), out);
        }
        f.logic = out;
        f.lines = lines;
        const i = this.watched(s);
        if (!this.atKeys.guest && s.digital && Math.abs(this.thresholds[i] - was) > 4 * f.step[i]) this.sendTrigger(s);
    }

    push(s: Settings, running: boolean): void {
        this.last = s;
        for (const i of INPUTS) this.thresholds[i] = s.channel[i]?.threshold ?? LOGIC_V / this.factor(i);
        if (!this.meterOn) this.scopeScreen();
        this.sendVerticals(s);
        this.sendHorizontal(s);
        this.sendTrigger(s, running, true);
    }
    /** The inputs that are turned on go first: an instrument refuses to turn off its only input. */
    private sendVerticals(s: Settings): void {
        for (const on of [true, false])
            for (const i of INPUTS)
                if (this.taken(s, i) === on) this.sendVertical(s, i);
    }
    /** The instrument has keys of its own: what it has is kept, the screen it shows too. */
    adopt(s: Settings): void {
        this.last = s;
        for (const i of INPUTS) this.thresholds[i] = s.channel[i]?.threshold ?? LOGIC_V / this.factor(i);
        this.atKeys.adopt();
    }

    time(s: Settings): void {
        this.last = s;
        this.sendVerticals(s);
        this.sendHorizontal(s);
    }
    channel(s: Settings, input: number): void {
        this.last = s;
        this.thresholds[input] = s.channel[input]?.threshold ?? this.thresholds[input]!;
        this.sendVertical(s, input);
        if (input === this.watched(s)) this.sendTrigger(s);
    }
    trigger(s: Settings, o: { running?: boolean; mode?: boolean }): void {
        this.last = s;
        this.sendTrigger(s, o.running, o.mode);
    }
    follow(_input: number, _swing_v: number): void { }
    forceTrigger(): void { }

    /** The instrument shows its oscilloscope. */
    protected abstract scopeScreen(): void;
    protected abstract sendVertical(s: Settings, input: number): void;
    protected abstract sendHorizontal(s: Settings): void;
    protected abstract sendTrigger(s: Settings, running?: boolean, mode?: boolean): void;
    protected abstract sendSubscription(): void;
    abstract levelSpan(s: Settings): [number, number];

    subscribe(want: { frames?: boolean; stream_hz?: number; stream_8_bit?: boolean; settings?: boolean }): void {
        if (want.frames !== undefined) this.wantFrames = want.frames;
        if (want.stream_hz !== undefined) this.wantStream = want.stream_hz;
        this.sendSubscription();   // the settings are always taken: `running` comes with them
    }

    get stream_hz(): number { return 0; }
    streamRates(_s: Settings): { hz: number; eight: boolean; gaps?: boolean }[] { return []; }
    abstract readonly record: { rate_hz: number; length: number } | undefined;
    abstract generator(output: number): GeneratorState | undefined;
    abstract setGenerator(output: number, want: Partial<GeneratorState>): void;
    abstract setTable(output: number, values: ArrayLike<number>): void;
    abstract setMeter(want: { on?: boolean; measures?: string; range?: number }): void;
    abstract info(): string[];
}
