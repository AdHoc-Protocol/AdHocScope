// Resistance, capacitance with its series resistance, inductance between two probes.

import { H100, H470K, H680, L100, L470K, L680, SAMPLE, PERIOD_LEAST, TICKS_PER_US, drives, line, mean, type Meter, type Wave } from "./meter.ts";
import type { Drive } from "./link.ts";

// ------------------------------------------------------------------------------------------------ resistance

/** The two resistors of the tester that divide best with a resistance of this order. */
function arms(r: number): [Drive, Drive, Drive, Drive] {
    if (r < 600) return [H100, L100, L100, H100];
    if (r < 25e3) return [H680, L680, L680, H680];
    if (r < 600e3) return [H470K, L680, L470K, H680];
    return [H470K, L470K, L470K, H470K];
}

/** Ohms between two probes, or Infinity when nothing conducts. Both directions: offsets cancel. */
export async function resistance(m: Meter, a: number, b: number, rough?: number): Promise<number> {
    if (rough === undefined) {
        const s = await m.state(drives([a, H680], [b, L680]), { settle_us: 5000 });
        const i = (s.i[a] - s.i[b]) / 2;
        rough = i > 3e-6 ? (s.v[a] - s.v[b]) / i : 1e6;
    }
    const [ha, lb, la, hb] = arms(rough);
    const extra = { settle_us: rough > 1e5 ? 30000 : 3000, averages: rough < 50 ? 1024 : 256 };
    const [one, two] = await m.states([{ drive: drives([a, ha], [b, lb]), ...extra }, { drive: drives([a, la], [b, hb]), ...extra }]);
    const u = (one.v[a] - one.v[b]) - (two.v[a] - two.v[b]);
    // the current of a branch of 470 kohm is measured far better than the millivolts on a small resistor
    const sides = (ha.r470k && !lb.r470k);
    const i = sides ? one.i[a] - two.i[a] : (one.i[a] - one.i[b] - (two.i[a] - two.i[b])) / 2;
    if (i < 2e-8) return Infinity;
    return u / i - m.lead(a) - m.lead(b);
}

// ------------------------------------------------------------------------------------------------ capacitance

export interface Capacitance {
    farads: number;
    /** The window and drive it was measured with, for the report. */
    seconds: number;
}

const SECONDS = TICKS_PER_US * 1e6;

/** Charge over the change of the voltage, both taken from the same record: the shape of the curve does not matter. */
function charge(m: Meter, w: Wave, a: number, b: number, leak: number): { farads: number; fraction: number; j63: number; rise: number } {
    const n = w.t.length, first = w.pre;
    const u = m.work[0], va = w.v[a], vb = w.v[b];
    for (let j = 0; j < n; j++) u[j] = va[j] - vb[j];
    const start = mean(u, 0, first);
    const end = mean(u, n - 8, n);
    const rise = end - start;
    let j63 = n;
    for (let j = first; j < n; j++) if (u[j] - start > 0.63 * rise) { j63 = j - first; break; }
    let last = first;
    while (last < n - 1 && u[last] - start < 0.85 * rise) last++;
    // from the first point after the switch: the jump on the series resistance is left out
    const from = last - first >= 4 ? first : first - 1;
    let q = 0;
    const current = (j: number) => j < first ? w.i[a][first] : w.i[a][j] - (leak ? u[j] / leak : 0);
    for (let j = from + 1; j <= last; j++) {
        const t0 = j - 1 < first ? 0 : w.t[j - 1];
        q += (current(j) + current(j - 1)) / 2 * (w.t[j] - t0);
    }
    const dv = u[last] - (from < first ? start : u[from]);
    return { farads: dv > 0 ? q / dv : 0, fraction: rise / m.vdda, j63, rise };
}

/**
 * Capacitance between two probes, `a` the positive one. The record is made longer or shorter until the charge
 * fills it. `leak`: a resistance in parallel.
 */
export async function capacitance(m: Meter, a: number, b: number, leak = 0): Promise<Capacitance> {
    const points = 512;
    let slow = false, period = 340, got = { farads: 0, fraction: 0, j63: 0, rise: 0 };
    let filled: { got: typeof got; period: number } | undefined;     // the last record the charge filled
    for (let attempt = 0; attempt < 10; attempt++) {
        await m.discharge();
        const low = slow ? L470K : L680, high = slow ? H470K : H680;
        const sample = slow ? SAMPLE.C12 : SAMPLE.C6;
        const w = await m.record({
            before: drives([a, low], [b, L680]), after: drives([a, high], [b, L680]),
            sample, buffered: slow, period_ticks: period, points, pre: 4,
            settle_us: slow ? 3000 : 200, repeats: period * points < SECONDS / 100 ? 16 : 1,
        });
        got = charge(m, w, a, b, leak);
        // a record made shorter is not filled: the estimate was off. Between the repeats the capacitor keeps a
        // charge of which a probe shows half, a false jump at the switch - the longer record stands, or the two
        // would follow each other until the attempts run out
        if (got.fraction >= 0.5) filled = { got, period };
        else if (filled) { ({ got, period } = filled); break; }
        const longest = Math.floor(19 * SECONDS / points / 4) * 4;
        if (got.fraction < 0.5 && period < longest) {
            const f = Math.max(0.001, got.fraction);
            const times = f < 0.05 ? 20 : Math.min(20, Math.max(2, 2.5 / -Math.log(1 - f)));
            period = Math.min(longest, Math.ceil(period * times / 4) * 4);
        } else if (got.j63 < 25) {
            if (period > PERIOD_LEAST[sample]) period = Math.max(PERIOD_LEAST[sample], Math.ceil(period * Math.max(1, got.j63) / 100 / 4) * 4);
            else if (!slow) { slow = true; period = 340; filled = undefined; }
            else break;
        } else break;
    }
    return { farads: got.farads - (got.farads < 1e-8 ? m.c0(a, b) : 0), seconds: period * points / SECONDS };
}

/** The jump of the voltage over the jump of the current at the switch of point `at`. */
function jump(m: Meter, w: Wave, a: number, b: number, at: number, instant: number): number {
    const [u, i] = m.work;
    for (let j = at - 6; j < at + 6; j++) { u[j] = w.v[a][j] - w.v[b][j]; i[j] = (w.i[a][j] - w.i[b][j]) / 2; }
    // the lines through six points before and six after, both taken to the instant of the switch
    const du = line(w.t, u, at, at + 6, instant).a - line(w.t, u, at - 6, at, instant).a;
    const di = line(w.t, i, at, at + 6, instant).a - line(w.t, i, at - 6, at, instant).a;
    return Math.abs(di) > 1e-3 ? du / di : 0;
}

/**
 * Equivalent series resistance: a current that turns round, and the voltage jumps with it. A pulse forth charges
 * the capacitor, at point back_at the current turns. Only this edge is used: before the first one a node may be a
 * little below ground, where the converter reads nothing, while at the turn both nodes are well inside its range.
 */
export async function esr(m: Meter, a: number, b: number): Promise<number> {
    await m.discharge();
    const pre = 4, back_at = 20, period = 340;
    const w = await m.record({
        before: drives([a, L100], [b, L100]), after: drives([a, H100], [b, L100]), back: drives([a, L100], [b, H100]),
        sample: SAMPLE.C2, period_ticks: period, delay_ticks: period / 2, pre, back_at, points: 36,
        settle_us: 200, repeats: 500,
    });
    const turn = jump(m, w, a, b, back_at, (back_at - pre) * period / SECONDS);
    return turn - m.esrZero(a, b) - m.lead(a) - m.lead(b);
}

// ------------------------------------------------------------------------------------------------ inductance

/**
 * Henries of a path of `ohm` between two probes: the flux, the integral of the voltage less the drop on the
 * resistance, over the current it ends with. 0: no inductance to speak of.
 */
export async function inductance(m: Meter, a: number, b: number): Promise<number> {
    // eight records, the instants of each shifted by an eighth of the period: their points together in the order of time
    const points = 128, pre = 4, shifts = 8, n = (points - pre) * shifts;
    const [t, u, i] = m.work;
    next: for (let period = 170; period <= 17000; period *= 10) {
        for (let k = 0; k < shifts; k++) {
            const w = await m.record({
                before: drives([a, L100], [b, L100]), after: drives([a, H100], [b, L100]),
                sample: SAMPLE.C2, period_ticks: period, delay_ticks: Math.round(period * (k + 0.5) / shifts), pre, points,
                settle_us: period * points / TICKS_PER_US, repeats: 64,
            });
            const va = w.v[a], vb = w.v[b], ia = w.i[a], ib = w.i[b];
            // the later in its period a record was delayed, the earlier it reads: no sorting is needed
            for (let j = pre, at = shifts - 1 - k; j < points; j++, at += shifts) {
                t[at] = w.t[j];
                u[at] = va[j] - vb[j];
                i[at] = (ia[j] - ib[j]) / 2;
            }
            // one record shows a current that is far from its end: the other seven are not taken
            if (k === 0 && (mean(ia, 78, 97) - mean(ib, 78, 97)) < 0.97 * (mean(ia, points - 16, points) - mean(ib, points - 16, points))) continue next;
        }
        const iEnd = mean(i, n - 128, n), uEnd = mean(u, n - 128, n);
        if (mean(i, Math.floor(n * 0.6), Math.floor(n * 0.75)) < 0.98 * iEnd) continue;     // still growing: a longer record
        const ohm = uEnd / iEnd;
        // at the switch itself: the line through the first two samples carried back ( a resistor stands there at once )
        const slope = t[1] > t[0] ? (u[0] - ohm * i[0] - (u[1] - ohm * i[1])) / (t[1] - t[0]) : 0;
        let flux = 0, last = 0, over = Math.min(m.vdda, u[0] - ohm * i[0] + Math.max(0, slope) * t[0]);
        for (let k = 0; k < n; k++) {
            const now = u[k] - ohm * i[k];
            flux += (now + over) / 2 * (t[k] - last);
            last = t[k];
            over = now;
        }
        const henries = flux / iEnd;
        return henries > 8e-6 ? henries : 0;
    }
    return 0;
}

