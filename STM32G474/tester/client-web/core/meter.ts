// What the readings mean electrically. A probe is a node with up to three resistors to a supply rail or to the DAC;
// the pin that reads it draws nothing. So the voltage of the node tells both the voltage at the terminal of the part
// and the current that goes into it: everything else is worked out from these two.

import { ANALOG, DAC_MAX, FLOAT, HIGH, LOW, MAX_STEPS, TIMER_HZ, type CalibrationData, type Drive, type Drives, type Link, type Record_, type Step } from "./link.ts";
import { Fault } from "./format.ts";

export const SAMPLE = { C2: 0, C6: 1, C12: 2, C24: 3, C47: 4, C92: 5, C247: 6, C640: 7 } as const;
export const TICKS_PER_US = TIMER_HZ / 1e6;
/** The least period of a record at a sampling time: the conversion and the margin of the firmware. */
export const PERIOD_LEAST = [68, 84, 108, 156, 248, 428, 1048, 2620];
/** Points of one record, each probe. */
export const MAX_POINTS = 1024;
/** Output resistance of the DAC without its buffer. */
const DAC_OHM = 12000;
/** Full scale of a reading in sixteenths. */
export const FULL = DAC_MAX * 16;

export const NOMINAL = { pinLow: 22, pinHigh: 30, r100: 100, r680: 680, r470k: 470000 };

export const Z: Drive = { r100: FLOAT, r680: FLOAT, r470k: FLOAT };
export const H100: Drive = { r100: HIGH, r680: FLOAT, r470k: FLOAT };
export const L100: Drive = { r100: LOW, r680: FLOAT, r470k: FLOAT };
export const H680: Drive = { r100: FLOAT, r680: HIGH, r470k: FLOAT };
export const L680: Drive = { r100: FLOAT, r680: LOW, r470k: FLOAT };
export const H470K: Drive = { r100: FLOAT, r680: FLOAT, r470k: HIGH };
export const L470K: Drive = { r100: FLOAT, r680: FLOAT, r470k: LOW };
export const dac = (code: number): Drive => ({ r100: FLOAT, r680: FLOAT, r470k: ANALOG, dac: code });

/** Three drives from a list of the driven probes: probes not named float. */
export function drives(...set: [number, Drive][]): Drives {
    const d: Drives = [Z, Z, Z];
    for (const [probe, drive] of set) d[probe] = drive;
    return d;
}

/** The pairs of probes in the order of the calibration. */
export const PAIRS: [number, number][] = [[0, 1], [0, 2], [1, 2]];
export const pairIndex = (a: number, b: number): number => PAIRS.findIndex(([x, y]) => (x === a && y === b) || (x === b && y === a));

/** Voltage and current into the part at each probe. */
export interface State { v: [number, number, number]; i: [number, number, number]; }

export interface StateStep { drive: Drives; settle_us?: number; averages?: number; sample?: number; buffered?: boolean; }

/** One array of a record per probe. */
export type Trio = [Float64Array, Float64Array, Float64Array];

/** A record in time, volts and amperes. The arrays are the meter's: they hold until its next record. */
export interface Wave {
    /** Seconds after the switch, per point. */
    t: Float64Array;
    v: Trio;
    i: Trio;
    pre: number;
    back_at: number;
    before: Drives; after: Drives; back?: Drives;
}

/** One measurement at a time: the meter's arrays serve all of them. */
export class Meter {
    constructor(readonly link: Link) { }

    /** Room for what is worked out of the records. */
    readonly work: Trio = [new Float64Array(MAX_POINTS), new Float64Array(MAX_POINTS), new Float64Array(MAX_POINTS)];
    /** The arrays of the records, by their number of points: made once. */
    private readonly traces = new Map<number, { t: Float64Array; v: Trio; i: Trio }>();
    /** What the pins of a probe make of its node: amperes into it at 0 V, and the siemens that take from them. */
    private readonly node = new Float64Array(2);

    private trace(points: number): { t: Float64Array; v: Trio; i: Trio } {
        let have = this.traces.get(points);
        if (!have) {
            const all = new Float64Array(points * 7), at = (k: number) => all.subarray(k * points, (k + 1) * points);
            this.traces.set(points, have = { t: at(0), v: [at(1), at(2), at(3)], i: [at(4), at(5), at(6)] });
        }
        return have;
    }

    get vdda(): number { return (this.link.info?.vdda_mv || 3300) / 1000; }
    private get cal(): CalibrationData | undefined { return this.link.calibration; }
    private value(name: keyof CalibrationData, at: number, otherwise: number): number {
        const x = this.cal?.[name]?.[at];
        return x ? x : otherwise;
    }

    pinLow(p: number): number { return this.value("pin_low_ohm", p, NOMINAL.pinLow); }
    pinHigh(p: number): number { return this.value("pin_high_ohm", p, NOMINAL.pinHigh); }
    r100(p: number): number { return this.value("r100_ohm", p, NOMINAL.r100); }
    r680(p: number): number { return this.value("r680_ohm", p, NOMINAL.r680); }
    r470k(p: number): number { return this.value("r470k_ohm", p, NOMINAL.r470k); }
    lead(p: number): number { return this.cal?.lead_ohm?.[p] ?? 0; }
    c0(a: number, b: number): number { return (this.cal?.c0_pf?.[pairIndex(a, b)] || 25) * 1e-12; }
    esrZero(a: number, b: number): number { return this.cal?.esr_zero_ohm?.[pairIndex(a, b)] ?? 0; }
    get calibrated(): boolean { return !!this.cal?.pin_low_ohm.some(x => x > 0); }

    volts(p: number, sixteenths: number, buffered: boolean): number {
        const zero = buffered ? (this.cal?.follower_offset?.[p] ?? 0) * 16 : 0;
        return (sixteenths - zero) / FULL * this.vdda;
    }

    private rail(p: number, what: number, ohm: number): void {
        if (what === HIGH) {
            const siemens = 1 / (ohm + this.pinHigh(p));
            this.node[0] += this.vdda * siemens;
            this.node[1] += siemens;
        } else if (what === LOW) this.node[1] += 1 / (ohm + this.pinLow(p));
    }

    private pins(p: number, d: Drive): void {
        this.node[0] = this.node[1] = 0;
        this.rail(p, d.r100, this.r100(p));
        this.rail(p, d.r680, this.r680(p));
        if (d.r470k === ANALOG) {
            const siemens = 1 / (this.r470k(p) + DAC_OHM);
            this.node[0] += (d.dac ?? 0) / DAC_MAX * this.vdda * siemens;
            this.node[1] += siemens;
        } else this.rail(p, d.r470k, this.r470k(p));
    }

    /** Amperes into the node from the pins of a probe at the voltage it has. */
    current(p: number, d: Drive, v: number): number {
        this.pins(p, d);
        return this.node[0] - this.node[1] * v;
    }

    /** The same for the points from `from` to `to` of a record: the pins do not change there. */
    private currents(p: number, d: Drive, v: Float64Array, i: Float64Array, from: number, to: number): void {
        this.pins(p, d);
        const source = this.node[0], siemens = this.node[1];
        for (let j = from; j < to; j++) i[j] = source - siemens * v[j];
    }

    /** Static states, one after another, as many in a command as the instrument takes. */
    async states(steps: StateStep[]): Promise<State[]> {
        const out = new Array<State>(steps.length);
        for (let at = 0; at < steps.length; at += MAX_STEPS) {
            const part = new Array<Step>(Math.min(MAX_STEPS, steps.length - at));
            for (let j = 0; j < part.length; j++) {
                const s = steps[at + j];
                part[j] = {
                    drive: s.drive, settle_us: s.settle_us ?? 2000, averages: s.averages ?? 64,
                    sample: s.sample ?? SAMPLE.C640, buffered: s.buffered ?? false,
                };
            }
            const codes = await this.link.probeRun(part);
            for (let j = 0; j < part.length; j++) {
                const { drive, buffered } = part[j];
                const a = this.volts(0, codes[0][j], buffered), b = this.volts(1, codes[1][j], buffered), c = this.volts(2, codes[2][j], buffered);
                out[at + j] = { v: [a, b, c], i: [this.current(0, drive[0], a), this.current(1, drive[1], b), this.current(2, drive[2], c)] };
            }
        }
        return out;
    }

    async state(drive: Drives, extra: Partial<StateStep> = {}): Promise<State> {
        return (await this.states([{ drive, ...extra }]))[0];
    }

    /** A record in time, in volts and amperes, at the instants after the switch. */
    async record(r: Partial<Record_> & { before: Drives; after: Drives }): Promise<Wave> {
        const sample = r.sample ?? SAMPLE.C2;
        const period = Math.max(PERIOD_LEAST[sample], Math.ceil((r.period_ticks ?? 0) / 4) * 4);
        const points = r.points ?? 512, pre = r.pre ?? 4;
        const full: Record_ = {
            before: r.before, after: r.after, back: r.back, settle_us: r.settle_us ?? 2000, sample, buffered: r.buffered ?? false,
            period_ticks: period, delay_ticks: Math.min(period - 1, Math.max(1, Math.round(r.delay_ticks ?? period / 2))),
            pre, back_at: r.back ? r.back_at ?? points - 1 : 0, points, repeats: r.repeats ?? 1,
        };
        const got = await this.link.transient(full);
        const { t, v, i } = this.trace(points);
        for (let j = 0; j < points; j++) t[j] = ((j - got.pre + 1) * got.period_ticks - got.delay_ticks) / TIMER_HZ;
        const turn = full.back ? Math.max(pre, full.back_at) : points;
        for (let p = 0; p < 3; p++) {
            const codes = got.codes[p], volts = v[p];
            if (codes.length !== points) throw new Fault("shortRecord", codes.length, points);
            const zero = full.buffered ? (this.cal?.follower_offset?.[p] ?? 0) * 16 : 0, scale = this.vdda / FULL;
            for (let j = 0; j < points; j++) volts[j] = (codes[j] - zero) * scale;
            this.currents(p, full.before[p], volts, i[p], 0, pre);
            this.currents(p, full.after[p], volts, i[p], pre, turn);
            if (full.back) this.currents(p, full.back[p], volts, i[p], turn, points);
        }
        return { t, v, i, pre, back_at: full.back_at, before: full.before, after: full.after, back: full.back };
    }

    /** Empties what is on the probes. */
    async discharge(): Promise<void> { await this.link.discharge(); }
}

/** The mean of the values from `from` to `to`. */
export function mean(x: ArrayLike<number>, from = 0, to = x.length): number {
    let sum = 0;
    for (let k = from; k < to; k++) sum += x[k];
    return sum / (to - from);
}

/** The least squares line y = a + b * ( x - zero ) through the points from `from` to `to`. */
export function line(x: ArrayLike<number>, y: ArrayLike<number>, from = 0, to = x.length, zero = 0): { a: number; b: number } {
    const mx = mean(x, from, to) - zero, my = mean(y, from, to);
    let xx = 0, xy = 0;
    for (let k = from; k < to; k++) { const d = x[k] - zero - mx; xx += d * d; xy += d * (y[k] - my); }
    const b = xx ? xy / xx : 0;
    return { a: my - b * mx, b };
}
