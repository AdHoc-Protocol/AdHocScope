// Probe mode: what counts as something on the probe, and when it goes on and off:
// `node client-web/test/probe.test.mjs` ( Node 23 or newer reads the .ts ).

import assert from "node:assert/strict";
import { Touch, glance, present, threshold } from "../page/probe.ts";

// an input of -5.12 .. 5.11 V, a code of the converter 2.5 mV
const STEP = 0.0025, LOW = -5.12, HIGH = LOW + 4095 * STEP, RATE = 24000, LEAST = threshold(HIGH - LOW);
let seed = 1;
const noise = () => ((seed = seed * 75 % 65537) / 65537 - 0.5) * 0.08;
/** A capture of 200 ms of `f(t)` volts in the window `low` .. `high`. */
const capture = (f, low = LOW, high = HIGH) => Float32Array.from({ length: 4800 }, (_, i) => Math.max(low, Math.min(high, f(i / RATE) + noise())));
const look = (f, low = LOW, high = HIGH) => glance(capture(f, low, high), RATE, low, high, STEP);
const wave = (hz, amplitude, offset = 0) => t => offset + amplitude * Math.sin(2 * Math.PI * hz * t);
const square = (hz, high) => t => (t * hz) % 1 < 0.5 ? high : 0;

let passed = 0;
const test = (name, run) => { try { run(); } catch (e) { console.error(name); throw e; } passed++; };

test("what is on the probe", () => {
    assert.equal(present(look(() => 0), LEAST), false, "nothing");
    assert.equal(present(look(wave(50, 0.2)), LEAST), false, "mains picked up in the air");
    assert.equal(present(look(wave(60, 0.2)), LEAST), false, "mains of 60 Hz");
    assert.equal(present(look(() => 3.3), LEAST), true, "a rail");
    assert.equal(present(look(() => -1), LEAST), true, "a negative rail");
    assert.equal(present(look(square(1000, 3.3)), LEAST), true, "pulses");
    assert.equal(present(look(wave(50, 3)), LEAST), true, "a large wave of 50 Hz is a signal");
    assert.equal(present(look(wave(400, 0.3)), LEAST), true, "a small wave of another frequency");
    const over = look(() => 100);
    assert.equal(over.clipped, true);
    assert.equal(present(over, LEAST), true, "off the window");
    assert.ok(Math.abs(look(square(1000, 3.3)).pp - 3.3) < 0.2, "the swing");
});

test("a window that begins at 0 V: ground is not cut there", () => {
    const g = look(square(1000, 3.0), 0, 3.3);
    assert.equal(g.clipped, false);
    assert.equal(present(g, LEAST), true);
    assert.equal(look(() => 5, 0, 3.3).clipped, true, "above the window");
});

/** Feeds a touch with captures every 100 ms; answers what it asked for. */
function run(touch, from, to, signal) {
    const acts = [];
    for (let now = from; now < to; now += 100) {
        const act = touch.see(look(signal), now, LEAST);
        if (act) acts.push(act);
    }
    return acts;
}

test("on, read, off", () => {
    const touch = new Touch();
    assert.deepEqual(run(touch, 0, 1000, () => 0), []);
    assert.deepEqual(run(touch, 1000, 1500, square(1000, 3.3)), ["tune"]);
    assert.equal(touch.phase, "tuning");
    touch.tuned(1500);
    assert.deepEqual(run(touch, 1500, 3000, square(1000, 3.3)), []);
    assert.equal(touch.phase, "reading");
    assert.deepEqual(run(touch, 3000, 4500, () => 0), ["search"], "lifted");
    assert.equal(touch.phase, "held");
    assert.deepEqual(run(touch, 4500, 5500, () => 3.3), ["tune"], "the next point");
});

test("an instrument that says nothing of its auto set", () => {
    const touch = new Touch();
    assert.deepEqual(run(touch, 0, 400, () => 3.3), ["tune"]);
    run(touch, 400, 25000, () => 3.3);
    assert.equal(touch.phase, "reading");
});

test("off the window while read: set anew, once a touch", () => {
    const touch = new Touch();
    run(touch, 0, 400, () => 3.3);
    touch.tuned(400);
    assert.deepEqual(run(touch, 1000, 3000, () => 100), ["tune"]);
    touch.tuned(3000);
    assert.deepEqual(run(touch, 3500, 6000, () => 100), []);
});

console.log(`${passed} passed`);
