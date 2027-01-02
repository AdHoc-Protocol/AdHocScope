// Two runs: the probes joined by a short wire, then the probes empty. The result is written into the instrument.

import { DAC_MAX, FLOAT, HIGH, LOW, type CalibrationData } from "./link.ts";
import { H100, H680, L100, L680, PAIRS, SAMPLE, drives, type Meter } from "./meter.ts";
import { capacitance, esr } from "./passive.ts";
import { Fault, probe, type Say } from "./format.ts";

/** A careful static reading. */
const LONG = { sample: SAMPLE.C247, averages: 4096, settle_us: 3000 };

function copy(m: Meter): CalibrationData {
    const have = m.link.calibration;
    const at = (name: keyof CalibrationData) => [0, 1, 2].map(k => have?.[name]?.[k] ?? 0);
    return {
        pin_low_ohm: at("pin_low_ohm"), pin_high_ohm: at("pin_high_ohm"), r100_ohm: at("r100_ohm"), r680_ohm: at("r680_ohm"),
        r470k_ohm: at("r470k_ohm"), follower_offset: at("follower_offset"), lead_ohm: at("lead_ohm"), c0_pf: at("c0_pf"),
        esr_zero_ohm: at("esr_zero_ohm"),
    };
}

/** All three probes joined: the resistances of the pins, of the leads, the offsets of the followers, the zero of ESR. */
export async function calibrateJoined(m: Meter, say: Say = () => { }): Promise<void> {
    const had = m.link.calibration;
    try {
        await joined(m, say);
    } catch (e) {
        m.link.calibration = had;       // what was worked out halfway is not in the instrument
        throw e;
    }
}

async function joined(m: Meter, say: Say): Promise<void> {
    const c = copy(m);
    say("pins");
    // the 680 ohm resistor is the reference: one state with each rail on it, all three probes in one command
    const rails = await m.states([0, 1, 2].flatMap(p => [
        { drive: drives([p, { r100: LOW, r680: HIGH, r470k: FLOAT }]), ...LONG },
        { drive: drives([p, { r100: HIGH, r680: LOW, r470k: FLOAT }]), ...LONG },
    ]));
    for (let p = 0; p < 3; p++) {
        const low = rails[2 * p], high = rails[2 * p + 1];
        const r1 = m.r100(p), r6 = m.r680(p), u = m.vdda;
        const v1 = low.v[p], v2 = u - high.v[p];
        // v1 = u * (r1 + l) / (r1 + l + r6 + h),  v2 = u * (r1 + h) / (r1 + h + r6 + l): solved by steps, it converges at once
        const k1 = v1 / (u - v1), k2 = v2 / (u - v2);
        let l = 25, h = 25;
        for (let n = 0; n < 30; n++) {
            l = k1 * (r6 + h) - r1;
            h = k2 * (r6 + l) - r1;
        }
        c.pin_low_ohm[p] = Math.min(60, Math.max(5, l));
        c.pin_high_ohm[p] = Math.min(60, Math.max(5, h));
    }
    m.link.calibration = c;

    say("followers");
    // two states per pair, then per probe a reading past the follower and one through it: one command
    const got = await m.states([
        ...PAIRS.flatMap(([a, b]) => [
            { drive: drives([a, H100], [b, L100]), ...LONG, sample: SAMPLE.C47 },
            { drive: drives([a, L100], [b, H100]), ...LONG, sample: SAMPLE.C47 },
        ]),
        ...[0, 1, 2].flatMap(p => {
            const middle = drives([p, H680], [(p + 1) % 3, L680]);
            return [{ drive: middle, sample: SAMPLE.C247, averages: 4096 }, { drive: middle, sample: SAMPLE.C247, averages: 4096, buffered: true }];
        }),
    ]);
    const pair = PAIRS.map(([a, b], n) => {
        const one = got[2 * n], two = got[2 * n + 1];
        const u = (one.v[a] - one.v[b]) - (two.v[a] - two.v[b]);
        const i = (one.i[a] - one.i[b] - (two.i[a] - two.i[b])) / 2;
        // joined probes carry some 13 mA through the two resistors of 100 ohm
        if (!(i > 5e-3)) throw new Fault("notJoined", probe(a), probe(b));
        return Math.max(0, u / i);
    });
    const [ab, ac, bc] = pair;
    c.lead_ohm = [(ab + ac - bc) / 2, (ab + bc - ac) / 2, (ac + bc - ab) / 2].map(x => Math.min(5, Math.max(0, x)));

    for (let p = 0; p < 3; p++) {
        const direct = got[6 + 2 * p], buffered = got[7 + 2 * p];
        // volts() of the buffered reading takes the old offset off: put it back
        c.follower_offset[p] = (buffered.v[p] - direct.v[p]) / m.vdda * DAC_MAX + (c.follower_offset[p] || 0);
    }

    say("esrZero");
    c.esr_zero_ohm = [0, 0, 0];
    for (const [n, [a, b]] of PAIRS.entries()) c.esr_zero_ohm[n] = await esr(m, a, b);
    await m.link.writeCalibration(c);
}

/** Nothing on the probes: their own capacitance. */
export async function calibrateOpen(m: Meter, say: Say = () => { }): Promise<void> {
    const c = copy(m);
    c.c0_pf = [0, 0, 0];
    say("emptyProbes");
    for (const [n, [a, b]] of PAIRS.entries()) {
        const got = await capacitance(m, a, b);
        // the meter has taken the old value away: add it back
        const farads = got.farads + m.c0(a, b);
        if (farads > 200e-12) throw new Fault("notEmpty", probe(a), probe(b));
        c.c0_pf[n] = Math.max(0.1, farads * 1e12);
    }
    await m.link.writeCalibration(c);
}
