// What is on the probes: a survey of every pair, then the tests the survey asks for.

import { H470K, H680, H100, L100, L680, PAIRS, drives, type Meter, type State } from "./meter.ts";
import { capacitance, esr, inductance, resistance } from "./passive.ts";
import { bipolar, bipolarGains, diode, jfet, mosfet, thyristor, type Found, type Item, type Junction, type Kind, type Note, type Title } from "./semi.ts";
import { q, type Say } from "./format.ts";

export type { Found, Item };

/** What a pair does in one direction. */
type Way = "open" | "resistive" | "junction";
interface Survey {
    /** [from][to] - from the positive probe to the grounded one. */
    way: Way[][];
    ohm: number[][];
    /** Volts across the pair with 680 ohm at both ends. */
    volts: number[][];
    /** The pairs that keep charging: by PAIRS. */
    charging: boolean[];
}

async function survey(m: Meter): Promise<Survey> {
    const way: Way[][] = [0, 1, 2].map(() => ["open", "open", "open"]);
    const ohm: number[][] = [0, 1, 2].map(() => [Infinity, Infinity, Infinity]);
    const volts: number[][] = [0, 1, 2].map(() => [0, 0, 0]);
    const charging: boolean[] = [];
    for (const [a, b] of PAIRS) {
        await m.discharge();
        const directions: [number, number][] = [[a, b], [b, a]];
        const steps = directions.flatMap(([x, y]) => [
            { drive: drives([x, H680], [y, L680]), settle_us: 1000, averages: 32 },
            { drive: drives([x, H680], [y, L680]), settle_us: 20000, averages: 32 },
            { drive: drives([x, H470K], [y, L680]), settle_us: 5000, averages: 64 },
            { drive: drives([x, H470K], [y, L680]), settle_us: 40000, averages: 64 },
        ]);
        const got = await m.states(steps);
        let moving = false;
        directions.forEach(([x, y], d) => {
            const [early, settled, earlySmall, small] = got.slice(4 * d, 4 * d + 4);
            const u = (s: State) => s.v[x] - s.v[y];
            if (Math.abs(u(settled) - u(early)) > 0.015 || Math.abs(u(small) - u(earlySmall)) > 0.035) moving = true;
            const i = settled.i[x], iSmall = small.i[x];
            volts[x][y] = u(settled);
            const on = i > 15e-6, onSmall = m.vdda - small.v[x] > 0.1;
            if (!on && !onSmall) return;
            const r = on ? u(settled) / i : Infinity, rSmall = onSmall ? u(small) / iSmall : Infinity;
            ohm[x][y] = on && r < 50e3 ? r : rSmall;
            way[x][y] = on && u(settled) > 0.1 && u(small) > 0.08 && onSmall && rSmall > 4 * r ? "junction" : "resistive";
        });
        charging.push(moving);
    }
    await m.discharge();
    return { way, ohm, volts, charging };
}

const nothing = (): Found => ({ kind: "none", title: "nothing", pins: [], items: [], notes: [] });
/** A series resistance under what can be told from none. */
const under50m = (r: number) => r < 0.05 ? { x: 0.05, unit: "ohm", prefix: "", is: "below" } as const : undefined;

async function capacitor(m: Meter, a: number, b: number, leak: number): Promise<Found | undefined> {
    let c = await capacitance(m, a, b, leak);
    if (c.farads < 8e-12) return undefined;
    if (!leak && c.farads > 1e-6 && c.farads < 600e-6) {
        // charged for ten time constants, what still flows goes through a resistance in parallel
        const settle = { drive: drives([a, H680], [b, L680]), settle_us: Math.max(1000, c.farads * 1500 * 10 * 1e6) };
        const [first, later] = await m.states([settle, settle]);
        const i = (later.i[a] - later.i[b]) / 2, u = later.v[a] - later.v[b];
        if (i > 10e-6 && Math.abs(u - (first.v[a] - first.v[b])) < 0.005) {
            leak = u / i;
            c = await capacitance(m, a, b, leak);
        }
    }
    const items: Item[] = [{ name: "capacitance", value: { of: q(c.farads, "F") } }];
    const notes: Note[] = [];
    if (c.farads > 0.5e-6) {
        const r = await esr(m, a, b);
        items.push({ name: "esr", value: { of: under50m(r) ?? q(r, "ohm", 2) } });
    }
    if (isFinite(leak) && leak > 0) items.push({ name: "leakage", value: { of: q(leak, "ohm", 2) } });
    if (c.farads > 10e-6 && !(leak > 0 && isFinite(leak))) {
        // charged, then left alone: how fast it loses the charge
        const [, first, later] = await m.states([
            { drive: drives([a, H100], [b, L100]), settle_us: Math.min(10e6, Math.max(100e3, c.farads * 250 * 8e6)) },
            { drive: drives([b, L100]), settle_us: 50000, averages: 256 },
            { drive: drives([b, L100]), settle_us: 5e6, averages: 256 },
        ]);
        const lost = (first.v[a] - first.v[b]) - (later.v[a] - later.v[b]);
        // half a millivolt over the five seconds is the least that shows
        const amps = (volts: number) => q(c.farads * volts / 5, "A", 2);
        items.push({ name: "selfDischarge", value: { of: lost < 5e-4 ? { ...amps(5e-4), is: "below" } : amps(lost) } });
        await m.discharge();
    }
    if (c.farads > 1e-6) notes.push({ key: "plusOn", probe: a });
    return { kind: "capacitor", title: "capacitor", pins: [{ probe: a, role: "+" }, { probe: b, role: "−" }], items, notes };
}

async function resistor(m: Meter, a: number, b: number, rough: number): Promise<Found> {
    const r = await resistance(m, a, b, rough);
    const items: Item[] = [{ name: "resistance", value: { of: under50m(r) ?? q(r, "ohm", 4) } }];
    let title: Title = r < 0.5 ? "jumper" : "resistor", kind: Kind = "resistor";
    if (r < 2000) {
        const l = await inductance(m, a, b);
        if (l) {
            title = "inductor";
            kind = "inductor";
            items.unshift({ name: "inductance", value: { of: q(l, "H", 2) } });
            items[1].name = "winding";
        }
    }
    return { kind, title, pins: [{ probe: a, role: "lead" }, { probe: b, role: "lead" }], items, notes: [] };
}

/** Looks at the probes and names what is there; `say` tells what it is doing. */
export async function identify(m: Meter, say: Say = () => { }): Promise<Found[]> {
    say("survey");     // the survey empties the probes before each pair
    const s = await survey(m);
    const is = (x: number, y: number, w: Way) => s.way[x][y] === w;
    const both = (x: number, y: number) => is(x, y, "resistive") && is(y, x, "resistive")
        && Math.abs(s.ohm[x][y] - s.ohm[y][x]) < 0.2 * (s.ohm[x][y] + s.ohm[y][x]);

    let junctions: Junction[] = [];
    PAIRS.forEach(([a, b], n) => {
        if (s.charging[n]) return;
        if (is(a, b, "junction")) junctions.push({ a, k: b });
        if (is(b, a, "junction")) junctions.push({ a: b, k: a });
    });
    const has = (a: number, k: number) => junctions.some(j => j.a === a && j.k === k);

    if (junctions.length) {
        say("transistors");
        for (let g = 0; g < 3; g++) {
            const [x, y] = [0, 1, 2].filter(p => p !== g);
            if (!both(x, y)) continue;
            const n = has(g, x) && has(g, y);
            if (!n && !(has(x, g) && has(y, g))) continue;
            const found = await jfet(m, g, x, y, n);
            if (found) return [found];
        }
        const gains = await bipolarGains(m);
        const best = gains.filter(g => {
            const collector = g.npn ? g.a : g.b, emitter = g.npn ? g.b : g.a;
            return g.npn ? has(g.c, collector) && has(g.c, emitter) : has(collector, g.c) && has(emitter, g.c);
        }).sort((x, y) => y.gain - x.gain)[0];
        if (best && best.gain > 3) {
            const found = await bipolar(m, best);
            const collector = best.npn ? best.a : best.b, emitter = best.npn ? best.b : best.a;
            if (best.npn ? has(emitter, collector) : has(collector, emitter)) found.notes.push({ key: "bodyDiodeCE" });
            return [found];
        }
        for (const j of junctions) {
            const found = await mosfet(m, j);
            if (found) return [found];
        }
        for (const j of junctions) {
            const found = await thyristor(m, j);
            if (found) return [found];
        }
        say("diodes");
        // a junction in series with a resistance of another pair is not a junction of its own: the lower voltage is
        for (const [x, y] of PAIRS) {
            if (!both(x, y)) continue;
            const o = 3 - x - y;
            for (const [one, two] of [[x, y], [y, x]]) {
                if (has(o, one) && has(o, two) && s.volts[o][two] > s.volts[o][one] + 0.05) junctions = junctions.filter(j => !(j.a === o && j.k === two));
                if (has(one, o) && has(two, o) && s.volts[two][o] > s.volts[one][o] + 0.05) junctions = junctions.filter(j => !(j.a === two && j.k === o));
            }
        }
        const found: Found[] = [];
        for (const j of junctions) {
            const d = await diode(m, j, junctions.length > 1 ? found.length + 1 : undefined);
            if (has(j.k, j.a)) d.notes.push({ key: "bothWays" });
            found.push(d);
        }
        for (const [a, b] of PAIRS) if (both(a, b)) found.push(await resistor(m, a, b, s.ohm[a][b]));
        return found;
    }

    const found: Found[] = [];
    for (let n = 0; n < PAIRS.length; n++) {
        if (!s.charging[n]) continue;
        const [a, b] = PAIRS[n];
        say("capacitor", a, b);
        const leak = both(a, b) && s.ohm[a][b] > 1000 ? s.ohm[a][b] : 0;
        const c = await capacitor(m, a, b, leak);
        if (c) found.push(c);
    }
    if (found.length) return found;

    const resistive = PAIRS.filter(([a, b]) => both(a, b));
    if (resistive.length === 1) {
        // the gate of a triac is a resistance to one of its terminals: does a path latch?
        const [x, y] = resistive[0];
        if (s.ohm[x][y] < 1000) for (const j of [{ a: x, k: y }, { a: y, k: x }]) {
            const latched = await thyristor(m, j);
            if (latched) return [latched];
        }
    }
    if (resistive.length) {
        say("resistance");
        if (resistive.length === 3) {
            const r: number[] = [];
            for (const [a, b] of PAIRS) r.push(await resistance(m, a, b, s.ohm[a][b]));
            const most = r.indexOf(Math.max(...r));
            const [a, b] = PAIRS[most], mid = 3 - a - b;
            const sum = r.reduce((x, y) => x + y, 0) - r[most];
            const pot = Math.abs(sum - r[most]) < 0.05 * r[most] + 2;
            return [{
                kind: pot ? "potentiometer" : "resistors", title: pot ? "potentiometer" : "resistors",
                pins: pot ? [{ probe: mid, role: "wiper" }, { probe: a, role: "end" }, { probe: b, role: "end" }] : [],
                items: (["p12", "p13", "p23"] as const).map((name, n) => ({ name, value: { of: q(r[n], "ohm", 4) } })),
                notes: pot ? [] : [{ key: "thirdFree" }],
            }];
        }
        for (const [a, b] of resistive) found.push(await resistor(m, a, b, s.ohm[a][b]));
        return found;
    }

    say("small");
    const small: { pair: [number, number]; farads: number }[] = [];
    for (const [a, b] of PAIRS) small.push({ pair: [a, b], farads: (await capacitance(m, a, b)).farads });
    // a capacitor on one pair shows on the other two as well, in series with the stray capacitance of the third
    // probe: what is much less than the largest is that shadow
    const most = Math.max(...small.map(c => c.farads));
    for (const { pair: [a, b], farads } of small) {
        if (farads < 8e-12 || farads < 0.7 * most) continue;
        const c = await capacitor(m, a, b, 0);
        if (c) found.push(c);
    }
    return found.length ? found : [nothing()];
}

