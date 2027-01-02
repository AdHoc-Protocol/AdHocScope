// What the host computes in place of the instrument: the smoothing and the measurements of the DSO-510, the volts, the
// panel, and the sampling a time base asks of an STM32G4: `node test/dsp.test.mjs` ( Node 23 or newer reads the .ts ).

import assert from "node:assert/strict";
import { analyse, delayBetween, measure, middles, smooth, smoothKernel, trace, MEASUREMENTS } from "../core/dsp.ts";
import { Panel, defaults, settle, timeDivFor, useProfile } from "../core/panel.ts";
import { acquisition, boxcarOf, hysteresisOf, plan } from "../core/drivers/g4/plan.ts";
import * as chip from "../core/drivers/g4/chip431.ts";

// what the panel and the plan read of a profile, as the STM32G431 has it
const TDIV_NS = [1e3, 2e3, 5e3, 1e4, 2e4, 5e4, 1e5, 2e5, 5e5, 1e6, 2e6, 5e6, 1e7, 2e7, 5e7, 1e8, 2e8, 5e8, 1e9];
useProfile({
    blocked: chip.takenLines, available: chip.AVAILABLE, channels: chip.INPUT_NAMES, lines: Array.from({ length: 16 }, (_, n) => "D" + n),
    vdiv_mv: [5, 10, 20, 50, 100, 200, 500, 1000, 2000], tdiv_ns: TDIV_NS, divisions_x: 10, probes: [1, 10], couplings: ["AC", "DC"],
    acquires: ["Sample", "Average", "Peak"], slopes: ["Rising", "Falling"], trigger_modes: ["Auto", "Normal", "Single"], trigger_types: [],
});

let passed = 0;
const test = (name, run) => { try { run(); } catch (e) { console.error(name); throw e; } passed++; };
const near = (a, b, by, what) => assert.ok(Math.abs(a - b) <= by, `${what}: ${a}, not ${b}`);

test("the kernel a level still asks for, as smooth.c plans it", () => {
    assert.deepEqual([0, 1, 2, 3].map(level => smoothKernel(level, 1)), [0, 1, 2, 4]); // nothing averaged
    assert.equal(smoothKernel(1, 4), 0);   // the averaging gave the bit
    assert.equal(smoothKernel(2, 4), 2);
    assert.equal(smoothKernel(3, 4), 4);
    assert.equal(smoothKernel(3, 16), 2);
    assert.equal(smoothKernel(3, 64), 0);
});

test("the kernels sum to one and leave no overshoot", () => {
    const step = Float32Array.from({ length: 100 }, (_, i) => i < 50 ? 0 : 1);
    for (let k = 1; k <= 4; k++) {
        const out = smooth(step, k);
        assert.equal(out[0], 0);
        near(out[99], 1, 1e-6, "the gain");
        assert.ok(out.every((v, i) => v >= -1e-6 && v <= 1 + 1e-6 && (!i || v >= out[i - 1] - 1e-6)), "monotonic");
    }
    // with a reach below the step nothing of one level leaks into the other
    for (let k = 1; k <= 4; k++) assert.deepEqual(smooth(step, k, undefined, 0.5), step);
});

// ---- smoothing as the screen draws it: a 0 .. 3 V square at 500 mV/div, codes of 20 mV, white noise

const CODE = 0.02, HALF_V = { voltsDiv: 6, probe: 0, coupling: 1, offset: 0 };
let seed = 1;
const random = () => (seed = seed * 48271 % 2147483647) / 2147483647;
const noise = sigma => sigma * Math.sqrt(-2 * Math.log(random())) * Math.cos(2 * Math.PI * random());
const code = v => Math.round(v / CODE) * CODE;
const smoothed = (v, level, packed) => trace(v, -1, 4, CODE, { ...HALF_V, smoothing: level }, smoothKernel(level, 1), undefined, packed).shown;
/** One edge at sample `at` ( a fraction: every phase against the pairs ), down unless `up`. */
const square = (t, at, up) => (t < at - 0.5 ? 0 : t > at + 0.5 ? 1 : t - at + 0.5) * (up ? 3 : -3) + (up ? 0 : 3);
/** The three kinds of record: samples as they are; pairs of one record, 4 samples each; the envelope of 8 records. */
const RECORDS = {
    plain: (at, up) => Float32Array.from({ length: 2000 }, (_, i) => code(square(i, at, up) + noise(0.018))),
    pairs: (at, up, records = 1) => {
        const out = new Float32Array(2000);
        for (let i = 0; i < 1000; i++) {
            let low = Infinity, high = -Infinity;
            for (let k = 0; k < 4 * records; k++) {
                const v = code(square(4 * i + (k & 3), 2 * at, up) + noise(0.018));
                if (v < low) low = v;
                if (v > high) high = v;
            }
            out[2 * i] = low;
            out[2 * i + 1] = high;
        }
        return out;
    },
    envelope: (at, up) => RECORDS.pairs(at, up, 8),
};
/** How far a point of `v` from `from` to `to` lies outside the two levels. */
const outside = (v, from, to) => {
    let most = 0;
    for (let i = from; i < to; i++) most = Math.max(most, v[i] - 3, -v[i]);
    return most;
};

test("every level of smoothing is calmer than the one before", () => {
    for (const [name, record] of Object.entries(RECORDS)) {
        seed = 7;
        const v = record(1000, false);
        let before = Infinity;
        for (let level = 0; level <= 3; level++) {
            const out = smoothed(v, level, name !== "plain");
            let sum = 0;
            for (let i = 100; i < 900; i++) sum += (out[i] - 3) ** 2;
            const rms = Math.sqrt(sum / 800);
            assert.ok(rms < 0.75 * before, `${name}, level ${level}: ${rms} after ${before}`);
            before = rms;
        }
    }
});

test("an edge stays steep and nothing sticks out at it, at every phase", () => {
    for (const [name, record] of Object.entries(RECORDS))
        for (let level = 1; level <= 3; level++)
            for (let phase = 0; phase < 16; phase++)
                for (const up of [false, true]) {
                    seed = 100 + phase;
                    const out = smoothed(record(1000 + phase / 4, up), level, name !== "plain"), where = `${name}, level ${level}, phase ${phase}`;
                    // beside the edge no further off the levels than the flat parts are, and a code or two
                    const flat = Math.max(outside(out, 100, 900), outside(out, 1100, 1900));
                    const near = outside(out, 980, 1024);
                    assert.ok(near <= flat + (name === "plain" ? 2 : 1) * CODE + 1e-6, `${where}: ${near} beside, ${flat} elsewhere`);
                    assert.ok(out.slice(980, 1024).filter(x => x > 0.3 && x < 2.7).length <= 3, `${where}: the edge is slow`);
                }
});

test("what happened stays; a signal faster than the pairs stays a band", () => {
    const flat = () => Float32Array.from({ length: 2000 }, (_, i) => code(1 + (i & 1 ? 0.04 : -0.04) + noise(0.008)));
    seed = 3;
    const spike = flat();
    spike[1001] = 1.64; // one pair reaches higher
    for (let level = 1; level <= 3; level++) {
        const out = smoothed(spike, level, true);
        near(Math.max(...out), 1.64, 1e-6, "a spike in a pair");
        assert.ok(Math.min(...out) > 0.95, "and nothing is made up under it");
    }
    const pulse = Float32Array.from({ length: 2000 }, () => code(1 + noise(0.018)));
    pulse[1000] = 1.6;
    for (let level = 1; level <= 3; level++) near(smoothed(pulse, level, false)[1000], 1.6, 0.021, "a pulse of one sample");
    const burst = flat();
    for (let i = 300; i < 700; i++) { burst[2 * i] = 0; burst[2 * i + 1] = 3; }
    for (let level = 1; level <= 3; level++) assert.deepEqual(smoothed(burst, level, true).subarray(600, 1400), burst.subarray(600, 1400));
    // what the tools read: the envelope's edge holds nothing past the levels either
    seed = 5;
    const read = middles(RECORDS.envelope(1001, false), 0.25);
    assert.ok(outside(read, 980, 1024) <= outside(read, 100, 900) + CODE, "middles()");
});

test("a signal without noise is left as it is, within a tenth of a division", () => {
    for (const [amplitude, period] of [[1.5, 20], [1.5, 200], [0.2, 8], [0.2, 50]]) {
        const sine = Float32Array.from({ length: 1000 }, (_, i) => code(1.5 + amplitude * Math.sin(2 * Math.PI * i / period)));
        for (let level = 1; level <= 3; level++) {
            const out = smoothed(sine, level, false);
            for (let i = 20; i < 980; i++) near(out[i], sine[i], 0.05, `sine of ${period} samples, level ${level}, sample ${i}`);
        }
    }
});

test("the measurements of measure.c", () => {
    const rate = 1e6, code = 3.3 / 256;
    const square = Float32Array.from({ length: 4000 }, (_, i) => (i + 20) % 1000 < 250 ? 3.3 : 0.1);
    const m = measure(square, rate, code), of = name => m[MEASUREMENTS.indexOf(name)];
    near(of("Frequency"), 1000, 0.5, "frequency");
    near(of("Duty +"), 25, 0.2, "duty");
    near(of("Width +"), 250e-6, 2e-6, "width");
    near(of("Max"), 3.3, 1e-6, "max");
    near(of("Peak to peak"), 3.2, 1e-6, "peak to peak");
    near(of("Amplitude"), 3.2, 1e-3, "amplitude");
    near(of("Average"), 0.25 * 3.3 + 0.75 * 0.1, 0.01, "average over whole periods");
    near(of("RMS"), Math.sqrt(0.25 * 3.3 ** 2 + 0.75 * 0.01), 0.01, "rms");
    // a digital line: its times are measured, its voltages left empty
    const d = measure(square, rate, code, true);
    near(d[MEASUREMENTS.indexOf("Frequency")], 1000, 0.5, "frequency of a digital line");
    for (const name of ["Max", "Min", "Peak to peak", "Amplitude", "RMS", "Average"]) assert.equal(d[MEASUREMENTS.indexOf(name)], undefined, name);
    const noise = Float32Array.from({ length: 1000 }, (_, i) => 1 + (i % 2) * 4 * code);
    assert.equal(analyse(noise, rate, code).period, undefined, "under 8 codes of 8 bit is no signal");
});

test("edges, overshoot and the delay between two inputs", () => {
    const rate = 1e6, code = 10 / 256;
    // 0 .. 3 V, 1 kHz: 40 us up, 20 us down, 0.3 V past the top after each rise, 0.15 V under the foot after each fall
    const wave = late => Float32Array.from({ length: 5000 }, (_, i) => {
        const t = (i - late + 5000 - 100) % 1000;
        if (t < 50) return 3 * t / 50;
        if (t < 60) return 3.3;
        if (t < 500) return 3;
        if (t < 525) return 3 - 3 * (t - 500) / 25;
        if (t < 535) return -0.15;
        return 0;
    });
    const a = {}, b = {};
    const m = measure(wave(0), rate, code, false, 0, a), of = name => m[MEASUREMENTS.indexOf(name)];
    near(of("Rise time"), 40e-6, 1e-6, "10 to 90 % of 50 us");
    near(of("Fall time"), 20e-6, 1e-6, "90 to 10 % of 25 us");
    near(of("Top"), 3, 0.05, "top");
    near(of("Base"), 0, 0.05, "base");
    near(of("Overshoot"), 10, 1.5, "overshoot");
    near(of("Preshoot"), 5, 1.5, "preshoot");
    assert.equal(of("Delay ↑"), undefined, "one input has no delay");
    measure(wave(70), rate, code, false, 0, b);
    near(delayBetween(a.rises, b.rises, rate, a.period), 70e-6, 1e-6, "the later input");
    near(delayBetween(b.rises, a.rises, rate, b.period), -70e-6, 1e-6, "the earlier one");
    near(delayBetween(a.falls, b.falls, rate, a.period), 70e-6, 1e-6, "falling edges");
    near(delayBetween(a.rises, a.rises, rate, a.period), 0, 1e-12, "a signal against itself");
    assert.equal(delayBetween(a.rises, [], rate, a.period), undefined);
    // an edge quicker than the samples tell is not a time
    const square = Float32Array.from({ length: 4000 }, (_, i) => i % 1000 < 500 ? 3 : 0);
    const s = measure(square, rate, code);
    assert.equal(s[MEASUREMENTS.indexOf("Rise time")], undefined);
    assert.equal(s[MEASUREMENTS.indexOf("Overshoot")], 0);
    // a logic line has times, no voltages
    const l = measure(wave(0), rate, code, true);
    near(l[MEASUREMENTS.indexOf("Rise time")], 40e-6, 1e-6, "its edges");
    for (const name of ["Top", "Base", "Overshoot", "Preshoot"]) assert.equal(l[MEASUREMENTS.indexOf(name)], undefined, name);
});

test("the sampling of a time base", () => {
    const limits = { gained: 0, joined: [] };
    const set = defaults(); // A1 alone, as the lowest input but one
    set.inputs = 2;
    set.active = set.source = 1;
    const of = (l = limits) => plan(chip, set, TDIV_NS[set.timeDiv], "Sample", l);
    set.timeDiv = TDIV_NS.indexOf(1e6); // 10 ms a screen
    const h = of();
    assert.deepEqual([h.inputs, h.logic, h.rate_hz, h.length, h.pretrigger_permille, h.acquire], [2, 0, 200000, 7168, 140, 1]); // smoothed: Average, all the memory
    set.timeDiv = 0;
    assert.equal(of().rate_hz, 2 * 85e6 / 16 * 16);                       // two converters in turn, overclocked: put together out of captures
    assert.equal(of({ gained: 2, joined: [] }).rate_hz, Math.floor(85e6 / 19) * 16); // a gain leaves one, behind its amplifier
    set.lines = 0xFFFF;
    assert.equal(of().rate_hz, 2 * 85e6 / 16);                            // with digital lines nothing is put together
    set.inputs = 0;
    assert.deepEqual([of().rate_hz, of().acquire], [Math.floor(240e6 / 9), 0]); // the lines alone
    set.inputs = 2;
    set.lines = 0;
    set.channel[1].smoothing = 0;
    assert.equal(acquisition(set, "Sample"), 0);
    assert.equal(acquisition(set, "Peak"), 2);
    assert.equal(boxcarOf(1, 2, 100000), 16);
    assert.equal(boxcarOf(1, 2, 5142857), 1);
    assert.equal(boxcarOf(0, 2, 100000), 1);
    assert.equal(TDIV_NS[timeDivFor(0.002)], 2e5);
});

test("what is taken goes together", () => {
    const set = defaults();
    set.inputs = 1 << 10 | 1 << 13; // PB0 and PB11 as analog inputs
    set.lines = 0xFFFF;
    settle(set);
    assert.equal(set.lines, 0xFFFF & ~1 & ~(1 << 11));
    assert.equal(set.active, 10);
    assert.equal(set.source, 10);
    set.inputs = 0;
    settle(set);
    assert.ok(set.digital && set.digitalFocus);
});

test("the hysteresis of the trigger", () => {
    assert.equal(hysteresisOf(0), 16);              // noise of an idle input does not trigger
    assert.equal(hysteresisOf(80), 20);             // a small signal does: a quarter of its swing
    assert.equal(hysteresisOf(400), 64);
    assert.equal(hysteresisOf(4000), 500);
});

test("a held capture stays held while the settings are moved", () => {
    const sent = [];
    const device = { trigger: (s, o) => sent.push({ digital: s.digital, logicBit: s.logicBit, ...o }), time() { }, channel() { }, follow: () => sent.push({}), push: (s, running) => sent.push({ mode: s.triggerMode, running }) };
    const panel = new Panel(() => device);
    panel.setTrigger({ level: 2 });
    panel.setTrigger({ edge: 1 });
    panel.setTime({ inputs: 0, lines: 1 << 3 }); // the trigger moves to what is taken
    panel.follow(3);
    assert.equal(sent.length, 4);
    assert.deepEqual([sent[2].digital, sent[2].logicBit], [true, 3]);
    assert.ok(sent.every(p => !p.mode && p.running === undefined), "neither the mode nor running: the instrument would arm again");
    panel.setTrigger({ triggerMode: 1 });
    assert.equal(sent[4].mode, true);
    panel.push(false);
    assert.deepEqual([sent[5].mode, sent[5].running], [1, false]);
});

console.log(`${passed} passed`);
