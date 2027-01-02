// Diodes, bipolar and field-effect transistors, thyristors.

import { H100, H470K, H680, L100, L470K, L680, SAMPLE, Z, dac, drives, mean, type Meter, type State, type StateStep } from "./meter.ts";
import { q, type Quantity } from "./format.ts";

export type Kind = "none" | "capacitor" | "resistor" | "inductor" | "potentiometer" | "resistors" | "diode" | "bjt" | "mosfet" | "jfet" | "thyristor" | "triac";
export type Title = "nothing" | "capacitor" | "jumper" | "resistor" | "inductor" | "potentiometer" | "resistors" | "led" | "schottky" | "silicon"
    | "diode" | "npn" | "pnp" | "mosfetN" | "mosfetP" | "jfetN" | "jfetP" | "thyristor" | "triac";
export type Role = "lead" | "wiper" | "end" | "+" | "−" | "anode" | "cathode" | "base" | "collector" | "emitter" | "gate" | "drain" | "source"
    | "drainSource" | "sourceDrain" | "control" | "T1" | "T2";
/** "" - one more reading of the value above; "p12" - between TP1 and TP2. */
export type Name = "capacitance" | "esr" | "leakage" | "selfDischarge" | "resistance" | "inductance" | "winding" | "forward" | "" | "reverse"
    | "junction" | "gain" | "vbe" | "collectorLeak" | "threshold" | "thresholdAt" | "onResistance" | "gateCapacitance" | "bodyDiode" | "cutoff"
    | "initialCurrent" | "drainCurrent" | "onVoltage" | "controlVoltage" | "p12" | "p13" | "p23";
export type Remark = "bodyDiodeCE" | "bothWays" | "thirdFree" | "darlington" | "lowDrive" | "interchangeable" | "holding" | "plusOn";
export interface Note { key: Remark; probe?: number; }

/** A value of a part: a number, or what stands in its place; what it was measured under. */
export interface Value {
    of: Quantity | "openAtZero" | "beyondReach";
    at?: Quantity;
    /** What `at` is of. */
    by?: "Ic" | "Ib" | "Vgs";
    /** "(at …)". */
    bracket?: boolean;
    /** How the gain was measured. */
    how?: "commonEmitter" | "follower";
}
export interface Item { name: Name; value: Value; }
export interface Found {
    kind: Kind;
    title: Title;
    /** Which of several diodes. */
    number?: number;
    pins: { probe: number; role: Role }[];
    items: Item[];
    notes: Note[];
}

/** Current flows from `a` to `k` when `a` is the positive one, and not the other way about. */
export interface Junction { a: number; k: number; }

const third = (a: number, b: number) => 3 - a - b;

// ------------------------------------------------------------------------------------------------ diodes

/** Forward voltage at three currents, leakage and capacitance when reversed. */
export async function diode(m: Meter, j: Junction, number?: number): Promise<Found> {
    const { a, k } = j;
    const [ten, two, small, back] = await m.states([
        { drive: drives([a, H100], [k, L100]), sample: SAMPLE.C47, averages: 256 },
        { drive: drives([a, H680], [k, L680]), sample: SAMPLE.C47, averages: 256 },
        { drive: drives([a, H470K], [k, L680]), settle_us: 20000, averages: 256 },
        { drive: drives([k, H470K], [a, L680]), settle_us: 30000, averages: 1024 },
    ]);
    const forward = (s: State): Value => ({ of: q(s.v[a] - s.v[k], "V"), at: q((s.i[a] - s.i[k]) / 2, "A") });
    const vf = two.v[a] - two.v[k];
    const reverse = Math.max(0, back.i[k]);
    const items: Item[] = [
        { name: "forward", value: forward(ten) },
        { name: "", value: forward(two) },
        { name: "", value: forward(small) },
        { name: "reverse", value: { of: reverse < 5e-9 ? { x: 5e-9, unit: "A", prefix: "n", is: "below" } : q(reverse, "A") } },
    ];
    const c = await junctionCapacitance(m, k, a);
    if (c > 2e-12) items.push({ name: "junction", value: { of: q(c, "F", 2) } });
    return {
        kind: "diode", title: number !== undefined ? "diode" : vf > 1.45 ? "led" : vf < 0.45 ? "schottky" : "silicon", number,
        pins: [{ probe: a, role: "anode" }, { probe: k, role: "cathode" }],
        items, notes: [],
    };
}

/** Capacitance of the reversed junction: the node of the cathode `k` charged through 470 kohm. */
async function junctionCapacitance(m: Meter, k: number, a: number): Promise<number> {
    let period = 340;
    for (let attempt = 0; attempt < 3; attempt++) {
        const points = 256, pre = 4;
        const w = await m.record({
            before: drives([k, L470K], [a, L680]), after: drives([k, H470K], [a, L680]),
            sample: SAMPLE.C6, buffered: true, period_ticks: period, points, pre, settle_us: 3000, repeats: 32,
        });
        const v = w.v[k], start = mean(v, 0, pre), goal = m.vdda;
        if (mean(v, points - 8, points) - start < 0.75 * (goal - start)) { period *= 8; continue; }
        // the follower is true away from the rails: the charge between a fifth and two thirds of the way
        let from = pre, to = pre;
        while (from < points - 1 && v[from] < start + 0.15 * goal) from++;
        to = from;
        while (to < points - 1 && v[to] < 0.66 * goal) to++;
        if (to - from < 2) return 0;
        let q = 0;
        for (let j = from + 1; j <= to; j++) q += (w.i[k][j] + w.i[k][j - 1]) / 2 * (w.t[j] - w.t[j - 1]);
        return Math.max(0, q / (v[to] - v[from]) - m.c0(k, a));
    }
    return 0;
}

// ------------------------------------------------------------------------------------------------ bipolar

interface Gain { c: number; a: number; b: number; npn: boolean; gain: number; }

/**
 * Which probe is the base, which the collector: every way is tried, the largest gain is the right one.
 * `c` - the control, `a` - the upper terminal, `b` - the lower.
 */
export async function bipolarGains(m: Meter): Promise<Gain[]> {
    const ways: Omit<Gain, "gain">[] = [];
    for (let c = 0; c < 3; c++) {
        const [x, y] = [0, 1, 2].filter(p => p !== c);
        for (const [a, b] of [[x, y], [y, x]]) for (const npn of [true, false]) ways.push({ c, a, b, npn });
    }
    const steps: StateStep[] = [];
    for (const w of ways) {
        const upper = w.npn ? H680 : H100, lower = w.npn ? L100 : L680;
        for (const base of [Z, w.npn ? H470K : L470K])
            steps.push({ drive: drives([w.a, upper], [w.b, lower], [w.c, base]), settle_us: 5000 });
    }
    const got = await m.states(steps);
    return ways.map((w, n) => {
        const off = got[2 * n], on = got[2 * n + 1];
        // the collector: the upper terminal of an NPN, the lower one of a PNP
        const collector = w.npn ? w.a : w.b;
        const ic = Math.abs(on.i[collector]) - Math.abs(off.i[collector]);
        const ib = Math.abs(on.i[w.c]);
        return { ...w, gain: ib > 3e-7 ? ic / ib : 0 };
    });
}

export async function bipolar(m: Meter, g: Gain): Promise<Found> {
    const { c: base, npn } = g;
    const collector = npn ? g.a : g.b, emitter = npn ? g.b : g.a;
    const common = npn
        ? (b: typeof Z) => drives([collector, H100], [emitter, L100], [base, b])
        : (b: typeof Z) => drives([emitter, H100], [collector, L100], [base, b]);
    const [off, on, dark] = await m.states([
        { drive: common(Z), settle_us: 10000, averages: 1024 },
        { drive: common(npn ? H470K : L470K), settle_us: 10000, averages: 256 },
        // the leakage through 470 kohm: nanoamperes show
        { drive: npn ? drives([collector, H470K], [emitter, L100]) : drives([emitter, H100], [collector, L470K]), settle_us: 100000, averages: 1024 },
    ]);
    const share = Math.abs(dark.v[collector] - dark.v[emitter]) / m.vdda;
    // a leaky one takes the whole voltage of the 470 kohm: then the current of the stiff drive
    const leak = share > 0.2 ? Math.abs(dark.i[collector]) : Math.abs(off.i[collector]);
    let ib = Math.abs(on.i[base]), ic = Math.abs(on.i[collector]), how: Value["how"] = "commonEmitter";
    let hfe = (ic - Math.abs(off.i[collector])) / ib;
    const vbe = Math.abs(on.v[base] - on.v[emitter]);
    if (Math.abs(on.v[collector] - on.v[emitter]) < 0.25) {
        // saturated: the gain is above what the base current gives, the emitter follower limits itself
        const s = await m.state(npn
            ? drives([collector, H100], [emitter, L680], [base, H470K])
            : drives([emitter, H680], [collector, L100], [base, L470K]), { settle_us: 10000, averages: 256 });
        ib = Math.abs(s.i[base]);
        ic = Math.abs(s.i[emitter]) - ib;
        hfe = ic / ib;
        how = "follower";
    }
    const items: Item[] = [
        { name: "gain", value: { of: q(hfe, ""), at: q(ic, "A"), by: "Ic", how } },
        { name: "vbe", value: { of: q(vbe, "V"), at: q(ib, "A"), by: "Ib" } },
        { name: "collectorLeak", value: { of: leak < 1e-7 ? { x: 1e-7, unit: "A", prefix: "u", is: "below" } : q(leak, "A") } },
    ];
    const notes: Note[] = [];
    if (vbe > 1.0) notes.push({ key: "darlington" });
    return {
        kind: "bjt", title: npn ? "npn" : "pnp",
        pins: [{ probe: base, role: "base" }, { probe: collector, role: "collector" }, { probe: emitter, role: "emitter" }],
        items, notes,
    };
}

// ------------------------------------------------------------------------------------------------ MOSFET

/** `g` - the gate; the body diode `j` tells the source and the drain once the type is known. */
export async function mosfet(m: Meter, j: Junction): Promise<Found | undefined> {
    const g = third(j.a, j.k);
    for (const n of [true, false]) {
        // N channel: the body diode goes from the source to the drain; P channel: from the drain to the source
        const s = n ? j.a : j.k, d = n ? j.k : j.a;
        const set = (gate: typeof Z) => n ? drives([d, H680], [s, L100], [g, gate]) : drives([s, H100], [d, L680], [g, gate]);
        const [off, on, again] = await m.states([
            { drive: set(n ? L680 : H680), settle_us: 5000 },
            { drive: set(n ? H680 : L680), settle_us: 5000 },
            { drive: set(n ? H470K : L470K), settle_us: 50000 },
        ]);
        const through = (x: State) => Math.abs(x.i[d]);
        if (through(on) - through(off) < 2e-4 || through(off) > 1e-4) continue;
        if (Math.abs(again.i[g]) > 1e-6) continue;               // a gate takes no current
        return await mosfetValues(m, n, g, d, s);
    }
    return undefined;
}

async function mosfetValues(m: Meter, n: boolean, g: number, d: number, s: number): Promise<Found> {
    const items: Item[] = [];
    const set = (code: number) => n ? drives([d, H680], [s, L100], [g, dac(code)]) : drives([s, H100], [d, L680], [g, dac(code)]);
    // the threshold as the data sheets define it: the gate to source voltage at 250 uA
    const at = 250e-6;
    const sweep = async (from: number, to: number) => {
        const codes = Array.from({ length: 16 }, (_, k) => Math.round(from + (to - from) * k / 15));
        const got = await m.states(codes.map(code => ({ drive: set(code), settle_us: 3000, averages: 16 })));
        return got.map((x, k) => ({ code: codes[k], vgs: Math.abs(x.v[g] - x.v[s]), id: Math.abs(x.i[d]) }));
    };
    let [from, to] = n ? [0, 4095] : [4095, 0];
    for (let round = 0; round < 2; round++) {
        const points = await sweep(from, to);
        const k = points.findIndex(p => p.id > at);
        if (k <= 0) {
            if (round === 0) items.push({ name: "threshold", value: { of: k === 0 ? "openAtZero" : { x: points[15].vgs, unit: "V", is: "above" } } });
            break;
        }
        const a = points[k - 1], b = points[k];
        from = a.code;
        to = b.code;
        if (round === 1) items.push({ name: "thresholdAt", value: { of: q(a.vgs + (b.vgs - a.vgs) * (at - a.id) / (b.id - a.id), "V") } });
    }
    // on resistance: the channel conducts both ways. The terminal that serves as the source stays near its rail
    // ( 100 ohm there, the load of 680 ohm on the other one ), so the gate has nearly the whole supply
    // the body diode is read in the same command, the gate off
    const [one, two, body] = await m.states([
        { drive: n ? drives([d, H680], [s, L100], [g, H680]) : drives([s, H100], [d, L680], [g, L680]), sample: SAMPLE.C47, averages: 4096, settle_us: 5000 },
        { drive: n ? drives([s, H680], [d, L100], [g, H680]) : drives([d, H100], [s, L680], [g, L680]), sample: SAMPLE.C47, averages: 4096, settle_us: 5000 },
        { drive: n ? drives([s, H680], [d, L680], [g, L680]) : drives([d, H680], [s, L680], [g, H680]), sample: SAMPLE.C47 },
    ]);
    const u = (one.v[d] - one.v[s]) - (two.v[d] - two.v[s]);
    const i = (one.i[d] - one.i[s] - (two.i[d] - two.i[s])) / 2;
    const rds = i ? u / i : Infinity;
    const vgs = Math.abs(one.v[g] - one.v[s]);
    items.push({ name: "onResistance", value: { of: rds < 0.5 ? { x: 0.5, unit: "ohm", prefix: "", is: "below" } : q(rds, "ohm", 2), at: q(vgs, "V", 2), by: "Vgs" } });
    const cg = await gateCapacitance(m, n, g, d, s);
    if (cg > 1e-12) items.push({ name: "gateCapacitance", value: { of: q(cg, "F", 2) } });
    items.push({ name: "bodyDiode", value: { of: q(Math.abs(body.v[d] - body.v[s]), "V") } });
    return {
        kind: "mosfet", title: n ? "mosfetN" : "mosfetP",
        pins: [{ probe: g, role: "gate" }, { probe: d, role: "drain" }, { probe: s, role: "source" }],
        items, notes: rds > 20 ? [{ key: "lowDrive" }] : [],
    };
}

async function gateCapacitance(m: Meter, n: boolean, g: number, d: number, s: number): Promise<number> {
    let period = 680;
    for (let attempt = 0; attempt < 4; attempt++) {
        const points = 256, pre = 4;
        const hold = n ? L100 : H100;
        const w = await m.record({
            before: drives([d, hold], [s, hold], [g, n ? L470K : H470K]),
            after: drives([d, hold], [s, hold], [g, n ? H470K : L470K]),
            sample: SAMPLE.C12, buffered: true, period_ticks: period, points, pre, settle_us: period * 3, repeats: 4,
        });
        // a P channel is charged towards ground: turned over, both kinds are read the same way
        const [v, i] = m.work, sign = n ? 1 : -1, base = n ? 0 : m.vdda;
        for (let j = 0; j < points; j++) { v[j] = base + sign * w.v[g][j]; i[j] = sign * w.i[g][j]; }
        if (mean(v, points - 8, points) < 0.75 * m.vdda) { period *= 8; continue; }
        let from = pre;
        while (from < points - 1 && v[from] < 0.1 * m.vdda) from++;
        let to = from;
        while (to < points - 1 && v[to] < 0.75 * m.vdda) to++;
        if (to - from < 2) return 0;
        let q = 0;
        for (let j = from + 1; j <= to; j++) q += (i[j] + i[j - 1]) / 2 * (w.t[j] - w.t[j - 1]);
        return Math.max(0, q / (v[to] - v[from]) - m.c0(g, s));
    }
    return 0;
}

// ------------------------------------------------------------------------------------------------ JFET

/**
 * `g` - the gate with a junction to each of the other two, which conduct between themselves by themselves.
 * undefined: the gate does not act on the path, these are diodes and a resistance.
 */
export async function jfet(m: Meter, g: number, x: number, y: number, n: boolean): Promise<Found | undefined> {
    // the source is raised above the gate by the drop on its own resistor: the gate is biased against the channel
    const set = (source: typeof Z) => n
        ? drives([x, H100], [y, source], [g, L100])
        : drives([x, L100], [y, source], [g, H100]);
    const [one, free, pinch] = await m.states([
        { drive: set(n ? L680 : H680), settle_us: 10000, averages: 256 },
        { drive: n ? drives([x, H100], [y, L680]) : drives([x, L100], [y, H680]), settle_us: 10000, averages: 256 },
        { drive: set(n ? L470K : H470K), settle_us: 100000, averages: 256 },
    ]);
    const vgs1 = Math.abs(one.v[y] - one.v[g]), i1 = Math.abs(one.i[x]);
    const off = Math.abs(pinch.v[y] - pinch.v[g]), i2 = Math.abs(pinch.i[y]);
    const ohm = (s: State) => Math.abs(s.v[x] - s.v[y]) / Math.max(1e-9, Math.abs(s.i[x]));
    if (ohm(one) < 1.08 * ohm(free)) return undefined;
    const items: Item[] = [];
    if (off < m.vdda - 0.3) {
        items.push({ name: "cutoff", value: { of: q(off, "V"), at: q(i2, "A"), bracket: true } });
        const share = 1 - vgs1 / off;
        if (share > 0.05) items.push({ name: "initialCurrent", value: { of: { x: i1 / share ** 2, unit: "A", digits: 2, is: "about" } } });
    } else items.push({ name: "cutoff", value: { of: "beyondReach" } });
    items.push({ name: "drainCurrent", value: { of: q(i1, "A"), at: q(vgs1, "V"), by: "Vgs" } });
    return {
        kind: "jfet", title: n ? "jfetN" : "jfetP",
        pins: [{ probe: g, role: "gate" }, { probe: x, role: "drainSource" }, { probe: y, role: "sourceDrain" }],
        items, notes: [{ key: "interchangeable" }],
    };
}

// ------------------------------------------------------------------------------------------------ thyristor

/** A junction `j` from the gate to the cathode and a third probe: does the path anode - cathode latch? */
export async function thyristor(m: Meter, j: Junction): Promise<Found | undefined> {
    const g = j.a, k = j.k, a = third(g, k);
    const latch = async (plus: number, minus: number, gate: typeof Z) => {
        const got = await m.states([
            { drive: drives([plus, H100], [minus, L100]), settle_us: 2000 },
            { drive: drives([plus, H100], [minus, L100], [g, gate]), settle_us: 2000 },
            { drive: drives([plus, H100], [minus, L100]), settle_us: 2000 },
            { drive: drives([minus, L100]), settle_us: 2000 },
            { drive: drives([plus, H100], [minus, L100]), settle_us: 2000 },
        ]);
        const on = got.map(s => Math.abs(s.i[minus]) > 1.5e-3);
        return { latches: !on[0] && on[1] && on[2] && !on[4], fired: got[1], held: got[2] };
    };
    const forth = await latch(a, k, H680);
    if (!forth.latches) return undefined;
    const reverse = await latch(k, a, L680);
    const items: Item[] = [
        { name: "onVoltage", value: { of: q(forth.held.v[a] - forth.held.v[k], "V"), at: q(Math.abs(forth.held.i[k]), "A") } },
        { name: "controlVoltage", value: { of: q(forth.fired.v[g] - forth.fired.v[k], "V"), at: q(Math.abs(forth.fired.i[g]), "A") } },
    ];
    const triac = reverse.latches;
    return {
        kind: triac ? "triac" : "thyristor", title: triac ? "triac" : "thyristor",
        pins: triac
            ? [{ probe: g, role: "control" }, { probe: k, role: "T1" }, { probe: a, role: "T2" }]
            : [{ probe: g, role: "control" }, { probe: a, role: "anode" }, { probe: k, role: "cathode" }],
        items, notes: [{ key: "holding" }],
    };
}

