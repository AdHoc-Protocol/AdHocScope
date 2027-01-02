// The math trace and the XY view, their pure parts, on signals whose numbers are known.
// `node viewer/test/math.test.mjs` ( Node 23 or newer reads the .ts ).

import assert from "node:assert/strict";
import { delayed, extremes, fitScale, keptScale, operands, rung, rungAbove, work } from "../core/math.ts";

const rate_hz = 1e6, n = 6000, start_s = -0.001;
const wave = (f) => Float32Array.from({ length: n }, (_, i) => f(2 * Math.PI * 1000 * i / rate_hz));
const input = (name, volts) => ({ name, volts, rate_hz, start_s });
// two sines of 1 kHz, the second smaller and 60 degrees late, and a copy of the first
const inputs = [input("ch1", wave(w => 1.65 + 1.4 * Math.sin(w))), input("ch2", wave(w => 1.65 + 0.85 * Math.sin(w - Math.PI / 3))),
    input("ch3", wave(w => 1.65 + 1.4 * Math.sin(w)))];

const near = (got, wanted, tolerance, what) => assert.ok(Math.abs(got - wanted) <= tolerance, `${what}: ${got}, wanted ${wanted}`);
const swing = v => { const [lo, hi] = extremes(v); return hi - lo; };

// the operands of an expression
assert.deepEqual(operands("ch1-ch2/lp:10k"), ["ch1", "ch2"]);
assert.deepEqual(operands("ch1/hp:100"), ["ch1"]);
assert.deepEqual(operands("ch1*ch1"), ["ch1", "ch1"]);

// difference of two sines: amplitudes a, b, φ apart: √(a² + b² − 2ab·cos φ)
const diff = work("ch1-ch2", inputs);
near(swing(diff.v), 2 * Math.sqrt(1.4 ** 2 + 0.85 ** 2 - 1.4 * 0.85), 1e-3, "ch1-ch2 peak to peak");
assert.equal(diff.unit, "V");
assert.equal(diff.rate_hz, rate_hz);
assert.equal(diff.start_s, start_s);
near(swing(work("ch1+ch2", inputs).v), 2 * Math.sqrt(1.4 ** 2 + 0.85 ** 2 + 1.4 * 0.85), 1e-3, "ch1+ch2 peak to peak");
// equal signals: flat
assert.deepEqual(extremes(work("ch1-ch3", inputs).v), [0, 0]);
// a product is in square volts, and stays so through a stage that keeps the unit
assert.equal(work("ch1*ch2", inputs).unit, "V²");
assert.equal(work("ch1*ch2/dc", inputs).unit, "V²");
assert.equal(work("ch1*ch2/diff", inputs).unit, "V²/s");
near(work("ch1*ch2", inputs).v[250], (1.65 + 1.4) * (1.65 + 0.85 * 0.5), 1e-3, "ch1*ch2 at a quarter period");
// an input that is not taken does not become the next one that is
assert.throws(() => work("ch1-ch4", inputs), /no ch4 in this capture/);
assert.throws(() => work("ch2", [inputs[0], inputs[2]]), /no ch2 in this capture/);
assert.throws(() => work("ch1/lp:600k", inputs), /out of reach/);

// the ladder of scales
assert.deepEqual([-3, -2, -1, 0, 1, 2, 3].map(rung), [0.1, 0.2, 0.5, 1, 2, 5, 10]);
assert.equal(rung(rungAbove(0.3)), 0.5);
assert.equal(rung(rungAbove(0.5)), 0.5);
assert.equal(rung(rungAbove(2e-6)), 2e-6);

// a trace takes up to half of eight divisions, its zero on a whole division
assert.deepEqual(fitScale(-1.22, 1.22), { perDiv: 1, zero: 0 });
assert.deepEqual(fitScale(0, 3.3), { perDiv: 1, zero: -2 });
// flat, and near flat with a floor: nothing of it is magnified
assert.deepEqual(fitScale(0, 0), { perDiv: 1, zero: 0 });
assert.equal(fitScale(-0.002, 0.002, 0.1).perDiv, 0.05);
// a scale stays while the trace fits it: noise does not move it, a signal that grows past the screen does
const held = fitScale(-1.22, 1.22);
assert.equal(keptScale(held, -1.3, 1.25), held);
assert.equal(keptScale(held, -1.9, 1.9), held);
assert.equal(keptScale(held, -6, 6).perDiv, 5);
assert.equal(keptScale(held, -0.05, 0.05).perDiv, 0.05);

// against itself a quarter period late a sine draws a circle: x² + y² stays
const x = work("ch1/add:-1.65", inputs).v, y = delayed(x, 250);
assert.ok(Number.isNaN(y[249]) && !Number.isNaN(y[250]));
for (let i = 250; i < n; i += 37) near(Math.hypot(x[i], y[i]), 1.4, 1e-3, "radius at " + i);

console.log("math: ok");
