// What is on the probe: a power rail, a serial line, a pulse train, a wave. Pure: volts in, the answer out.

import { edges, inOrder, nec, oneWire, uart, type Word } from "./decode.ts";
import type { LineReport, Setting } from "./line.ts";

export type Kind =
    | "steady" | "uart" | "onewire" | "nec" | "square" | "pwm" | "servo" | "digital"
    | "sine" | "triangle" | "sawtooth" | "wave" | "irregular";

export interface Identity {
    kind: Kind;
    low: number; high: number; // volts; steady: the lowest and the highest
    level: number;             // the mean
    logic?: boolean;           // of a digital line: `low`, `high` and `level` are not volts and are not told
    hz?: number;
    duty?: number; dutyTo?: number; // shares of a period that the signal is high; dutyTo: it varies up to this
    pulse?: number;            // seconds: the servo pulse, or the shortest pulse of an irregular digital signal
    words: readonly Word[];    // what is read off it, from/to in samples; a UART line is read by its setting
    periods: number;           // whole periods seen: under two, a longer time base would tell more
    coarse: boolean;           // the shortest pulse is under 3 samples: a shorter time base would tell more
}

/** The times ( in samples, between two of them ) the trace rises through the middle, with a hysteresis. */
function risings(volts: ArrayLike<number>, mid: number, hysteresis: number): number[] {
    const out: number[] = [];
    let armed = false;
    for (let i = 0; i < volts.length; i++) {
        const v = volts[i];
        if (v < mid - hysteresis) armed = true;
        else if (armed && v > mid + hysteresis) {
            let j = i;
            while (j > 1 && volts[j - 1] > mid) j--;
            const a = volts[j - 1], b = volts[j];
            out.push(b === a ? j : j - 1 + (mid - a) / (b - a));
            armed = false;
        }
    }
    return out;
}

/** The period of rises that keep one, in samples; 0: they do not. */
function period(at: number[], tolerance: number): number {
    if (at.length < 3) return 0;
    const mean = (at[at.length - 1] - at[0]) / (at.length - 1);
    for (let i = 1; i < at.length; i++) if (Math.abs(at[i] - at[i - 1] - mean) > Math.max(2, mean * tolerance)) return 0;
    return mean;
}

export function identify(volts: ArrayLike<number>, dt: number, report: LineReport, setting: Setting | undefined, least = 0): Identity {
    const n = volts.length, sorted = inOrder(volts);
    const at = (q: number) => sorted[Math.min(n - 1, Math.floor(q * n))];
    const min = at(0.002), max = at(0.998), swing = max - min, mid = (min + max) / 2;
    let sum = 0;
    for (let i = 0; i < n; i++) sum += volts[i];
    const id: Identity = { kind: "steady", low: min, high: max, level: sum / n, words: [], periods: 0, coarse: false };

    if (swing < 0.3) { // a rail or a quiet line: its ripple, if it keeps a beat
        const beat = period(risings(volts, mid, swing * 0.25), 0.1);
        if (beat && swing > 0.02) id.hz = 1 / (beat * dt);
        return id;
    }

    let between = 0;
    for (let i = 0; i < n; i++) if (volts[i] > min + swing * 0.25 && volts[i] < min + swing * 0.65) between++;
    // a logic signal only passes through the lower middle of its swing, a wave stays there a quarter of its time and
    // more. The upper part tells nothing: ones may sit below the quiet line
    if (between / n > 0.15) return analog(volts, dt, id, mid, swing);

    id.low = report.silent ? min : report.low;
    id.high = report.silent ? max : Math.max(report.high, report.rest ?? report.high);
    const line = edges(volts);
    if (!line || !line.edges.length) return id;
    const rises = line.edges.filter(e => e.high).map(e => e.at);
    let shortest = Infinity;
    for (let i = 1; i < line.edges.length; i++) shortest = Math.min(shortest, line.edges[i].at - line.edges[i - 1].at);
    id.coarse = shortest < 3;
    id.periods = Math.max(0, rises.length - 1);

    const infrared = nec(volts, dt).words;
    if (infrared.some(w => !w.bad)) return { ...id, kind: "nec", words: infrared };
    const beat = period(risings(volts, mid, swing * 0.1), 0.04);
    // the beat of the pairs of a band ( PAIR_BEAT ): neither a frequency nor a shape is told of it
    if (beat && beat < least) return { ...id, kind: "digital", coarse: true };
    // a serial line: the setting reads it with few errors, at a speed someone would choose
    const read = setting && line.edges.length >= 3 ? uart(volts, dt, setting) : undefined;
    const words = read ? read.step ? read.words.filter(w => w.from >= read.step!) : read.words : [];
    const bad = words.filter(w => w.bad).length, usual = report.off !== undefined && Math.abs(report.off) <= 0.05;
    // one that reads cleanly is told first: its zero byte is as long a low as the reset of a 1-Wire bus
    if (!beat && usual && words.length >= 4 && !bad) return { ...id, kind: "uart" };
    // a reset of a 1-Wire bus is answered by the presence pulse
    const wire = oneWire(volts, dt).words;
    if (wire.some(w => w.text === "RESET") && wire.some(w => w.text === "presence")) return { ...id, kind: "onewire", words: wire };

    if (beat) {
        // the high time of each period: from a rise to the fall after it
        const widths: number[] = [];
        let rose = -1;
        for (const e of line.edges)
            if (e.high) rose = e.at;
            else if (rose >= 0) { widths.push(e.at - rose); rose = -1; }
        if (widths.length) {
            const from = Math.min(...widths), to = Math.max(...widths), mean = widths.reduce((a, b) => a + b, 0) / widths.length;
            id.hz = 1 / (beat * dt);
            const varies = to - from > Math.max(2, beat * 0.03);
            id.duty = (varies ? from : mean) / beat;
            if (varies) id.dutyTo = to / beat;
            id.pulse = mean * dt;
            if (beat * dt > 14e-3 && beat * dt < 26e-3 && mean * dt > 0.4e-3 && mean * dt < 2.6e-3) return { ...id, kind: "servo" };
            return { ...id, kind: !varies && id.duty > 0.45 && id.duty < 0.55 ? "square" : "pwm" };
        }
    }

    if (words.length >= 2 ? bad <= words.length * 0.2 : words.length === 1 && !bad && usual) return { ...id, kind: "uart" };

    if (Number.isFinite(shortest)) id.pulse = shortest * dt;
    return { ...id, kind: "digital" };
}

/** A signal that lives between its levels: its beat and its shape. */
function analog(volts: ArrayLike<number>, dt: number, id: Identity, mid: number, swing: number): Identity {
    const rises = risings(volts, mid, swing * 0.15), beat = period(rises, 0.08);
    id.periods = Math.max(0, rises.length - 1);
    if (!beat) return { ...id, kind: "irregular" };
    id.hz = 1 / (beat * dt);
    // over whole periods: how far from the mean it stays, and how much of the time it climbs
    const from = Math.ceil(rises[0]), to = Math.floor(rises[rises.length - 1]), step = Math.max(1, Math.round(beat / 25));
    let mean = 0;
    for (let i = from; i < to; i++) mean += volts[i];
    mean /= to - from;
    let square = 0, climbs = 0, moves = 0;
    for (let i = from; i < to; i++) {
        square += (volts[i] - mean) ** 2;
        if (i + step >= volts.length) continue;
        moves++;
        if (volts[i + step] > volts[i]) climbs++;
    }
    const spread = Math.sqrt(square / (to - from)) / (swing / 2), up = climbs / moves;
    if (spread > 0.54 && spread < 0.63 && (up > 0.75 || up < 0.25)) return { ...id, kind: "sawtooth" };
    if (spread > 0.54 && spread < 0.62) return { ...id, kind: "triangle" };
    if (spread > 0.66 && spread < 0.76) return { ...id, kind: "sine" };
    return { ...id, kind: "wave" };
}
