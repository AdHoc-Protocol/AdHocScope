// What the host computes in place of the instrument: the smoothing and the measurements of the DSO-510, the volts, and
// the sampling a time base asks for: `node client-web/test/dsp.test.mjs` ( Node 23 or newer reads the .ts ).

import assert from "node:assert/strict";
import { analyse, ladderOf, measure, smooth, smoothKernel, voltsOf, voltsOfHigh, MEASUREMENTS } from "../core/dsp.ts";
import { Panel, acquisition, boxcarOf, defaults, hysteresisOf, plan, settle, timeDivFor, TDIV_NS } from "../core/panel.ts";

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
    assert.equal(smooth(step, 1)[49], 0.25); // [1 2 1] / 4
    assert.equal(smooth(step, 2)[49], 5 / 16); // [1 4 6 4 1] / 16
});

test("codes into volts", () => {
    const bare = ladderOf(3300e3 / 4095, 0, { probe: 0 });
    near(voltsOf([4095 * 16], bare)[0], 3.3, 1e-4, "the top of the scale");
    near(voltsOf([0], bare)[0], 0, 1e-6, "its bottom");
    const front = ladderOf(1000, 2048, { probe: 1 }); // ×10
    near(voltsOf([2148 * 16], front)[0], 1, 1e-4, "100 codes of 1 mV through a ×10 probe");
    near(voltsOfHigh([128], front)[0], (128 * 16 + 8 - 2048) * 0.01, 1e-4, "an 8-bit sample is the middle of its step");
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

test("the sampling of a time base", () => {
    const limits = { gained: 0, joined: [] };
    const set = defaults(); // A1 alone
    set.timeDiv = TDIV_NS.indexOf(1e6); // 10 ms a screen
    const h = plan(set, limits);
    assert.deepEqual([h.inputs, h.logic, h.rate_hz, h.length, h.pretrigger_permille, h.acquire], [2, 0, 200000, 7168, 140, 1]); // smoothed: Average, all the memory
    set.timeDiv = 0;
    assert.equal(plan(set, limits).rate_hz, 2 * 85e6 / 16 * 16);    // two converters in turn, overclocked: put together out of captures
    assert.equal(plan(set, { gained: 2, joined: [] }).rate_hz, Math.floor(85e6 / 19) * 16); // a gain leaves one, behind its amplifier
    set.lines = 0xFFFF;
    assert.equal(plan(set, limits).rate_hz, 2 * 85e6 / 16);         // with digital lines nothing is put together
    set.inputs = 0;
    assert.deepEqual([plan(set, limits).rate_hz, plan(set, limits).acquire], [Math.floor(240e6 / 9), 0]); // the lines alone
    set.inputs = 2;
    set.lines = 0;
    set.channel[1].smoothing = 0;
    assert.equal(acquisition(set), 0);
    set.acquire = 2;
    assert.equal(acquisition(set), 2);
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
    const scope = { info: undefined, calibration: undefined, setTrigger: p => sent.push(p), setHorizontal() { }, setVertical() { } };
    const panel = new Panel(() => scope);
    panel.setTrigger({ level: 2 });
    panel.setTrigger({ edge: 1 });
    panel.setTime({ inputs: 0, lines: 1 << 3 }); // the trigger moves to what is taken
    panel.follow(3000);
    assert.equal(sent.length, 4);
    assert.deepEqual([sent[2].digital, sent[2].logic_bit], [true, 3]);
    assert.ok(sent.every(p => p.mode === undefined && p.running === undefined), "neither the mode nor running: the instrument would arm again");
    panel.setTrigger({ triggerMode: 1 });
    assert.equal(sent[4].mode, 1);
    panel.push(false);
    assert.deepEqual([sent[5].mode, sent[5].running], [1, false]);
});

console.log(`${passed} passed`);
