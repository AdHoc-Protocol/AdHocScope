// The zoom windows: the arithmetic of the parts and the columns of a trace a window draws: `node test/zoom.test.mjs`
// ( Node 23 or newer reads the .ts ).

import assert from "node:assert/strict";
import { Extremes, MOST_ZOOMS, columns, freeNumber, moved, newSpan, pannedInside, placeOf, resized, samplesFor, seen, serves, spacingOf, FRESH_MS, zoomedInside } from "../core/zoom.ts";

let passed = 0;
const test = (name, run) => { try { run(); } catch (e) { console.error(name); throw e; } passed++; };
const near = (a, b, by, what) => assert.ok(Math.abs(a - b) <= by, `${what}: ${a}, not ${b}`);

test("the numbers of the windows", () => {
    assert.equal(freeNumber([]), 1);
    assert.equal(freeNumber([1, 3]), 2);
    assert.equal(freeNumber(Array.from({ length: MOST_ZOOMS }, (_, i) => i + 1)), undefined);
});

test("new parts lie on the screen, apart from each other", () => {
    const starts = [];
    for (let n = 1; n <= MOST_ZOOMS; n++) {
        const [from, to] = newSpan(n, -5e-3, 5e-3);
        assert.ok(from >= -5e-3 && to <= 5e-3 && to > from, `part ${n}: ${from} .. ${to}`);
        near(to - from, 1e-3, 1e-12, "a tenth of the screen");
        starts.push(from);
    }
    assert.equal(new Set(starts.map(s => s.toFixed(9))).size, MOST_ZOOMS);
});

test("the left tag moves a part and keeps its width, within the limits", () => {
    const part = { from: 1, to: 3 };
    assert.deepEqual(moved(part, 5, 0, 10), [5, 7]);
    assert.deepEqual(moved(part, -4, 0, 10), [0, 2]);
    assert.deepEqual(moved(part, 20, 0, 10), [8, 10]);
    assert.deepEqual(moved(part, -4, -10, 10), [-4, -2]); // off the screen is a place like any other
});

test("the right tag changes the width, the left edge stays", () => {
    const part = { from: 1, to: 3 };
    assert.deepEqual(resized(part, 8, 0.5, 100), [1, 8]);
    assert.deepEqual(resized(part, 0, 0.5, 100), [1, 1.5]); // not through the left edge
    assert.deepEqual(resized(part, 500, 0.5, 100), [1, 101]);
});

test("magnifying inside a window keeps the point under the pointer", () => {
    let [a, b] = zoomedInside(0, 1, 0.25, 2);
    near(b - a, 0.5, 1e-12, "width");
    near(a + 0.25 * (b - a), 0.25, 1e-12, "the point");
    [a, b] = zoomedInside(a, b, 0.9, 1e9); // far inside stops at a thousandth
    near(b - a, 1e-3, 1e-12, "least share");
    assert.deepEqual(zoomedInside(a, b, 0.5, 1e-9), [0, 1]); // the whole part
    [a, b] = zoomedInside(0.9, 1, 0, 0.5); // out, at the end of the part: stays on it
    near(a, 0.8, 1e-12, "a");
    near(b, 1, 1e-12, "b");
    assert.deepEqual(pannedInside(0.2, 0.4, 0.5).map(v => +v.toFixed(9)), [0.3, 0.5]);
    assert.deepEqual(pannedInside(0.2, 0.4, -5).map(v => +v.toFixed(9)), [0, 0.2]);
});

test("what a window shows of its part, and a tag off the screen", () => {
    assert.deepEqual(seen({ from: 2, to: 4, a: 0.25, b: 0.5 }), [2.5, 3]);
    assert.deepEqual(placeOf(0, -1, 1, 100), { x: 50, side: 0 });
    assert.deepEqual(placeOf(-3, -1, 1, 100), { x: 0, side: -1 });
    assert.deepEqual(placeOf(3, -1, 1, 100), { x: 100, side: 1 });
});

test("the samples of a capture: volts of an input, the levels of a line", () => {
    const frame = {
        rate: 1000, peak: false, packed: false, triggerIndex: 2, lines: 0b10,
        traces: [{ shown: Float32Array.of(0, 1, 2, 3) }, undefined],
        logic: Uint16Array.of(0b00, 0b10, 0b11, 0b00),
    };
    const a = samplesFor(frame, 0, 2, n => new Float32Array(n));
    assert.equal(a.start, -0.002);
    assert.equal(a.step, 0.001);
    assert.equal(a.pairs, false);
    assert.equal(samplesFor(frame, 1, 2, n => new Float32Array(n)), undefined);
    assert.deepEqual([...samplesFor(frame, 3, 2, n => new Float32Array(n)).values], [0, 1, 1, 0]);
    assert.equal(samplesFor(frame, 2, 2, n => new Float32Array(n)), undefined); // the line is not taken
});

test("columns keep the extremes and leave what the record does not reach", () => {
    const values = Float32Array.from({ length: 100 }, (_, i) => i === 37 ? 9 : i === 38 ? -9 : 0);
    const s = { values, start: 0, step: 1, pairs: false }, low = new Float32Array(10), high = new Float32Array(10);
    columns(s, 0, 100, 10, low, high);
    assert.equal(high[3], 9);
    assert.equal(low[3], -9);
    assert.equal(high[0], 0);
    columns(s, -100, 100, 10, low, high);
    assert.ok(Number.isNaN(low[0]) && Number.isNaN(high[3]), "before the record");
    assert.equal(high[6], 9);
    columns(s, 1000, 1100, 10, low, high);
    assert.ok(low.every(Number.isNaN), "after the record");
});

test("the blocks of a long record give the same columns as its samples", () => {
    const n = 1 << 20, values = new Float32Array(n);
    let x = 1;
    for (let i = 0; i < n; i++) { x = (x * 48271) % 2147483647; values[i] = x / 2147483647; }
    values[n >> 1] = 7;
    values[123456] = -7;
    const s = { values, start: 0, step: 1, pairs: false }, long = new Extremes();
    assert.equal(long.take(values), true);
    assert.equal(new Extremes().take(new Float32Array(1000)), false);
    const low = new Float32Array(500), high = new Float32Array(500), low2 = new Float32Array(500), high2 = new Float32Array(500);
    for (const [t0, t1] of [[0, n], [1000, n - 77], [-n / 3, n / 2], [n / 2, n * 2]]) {
        columns(s, t0, t1, 500, low, high);
        columns(s, t0, t1, 500, low2, high2, long);
        // a column of blocks holds all that its samples do, and at most a block more to each side
        for (let i = 0; i < 500; i++) {
            if (Number.isNaN(low[i])) { assert.ok(Number.isNaN(low2[i]), `column ${i} reaches nothing`); continue; }
            assert.ok(low2[i] <= low[i] && high2[i] >= high[i], `column ${i} of ${t0} .. ${t1} lost an extreme`);
        }
        const spike = high.indexOf(7);
        if (spike >= 0) assert.ok(high2[spike] === 7, "the spike stays in its column");
    }
});

test("how far apart the samples of a window are", () => {
    const s = { values: [], start: 0, step: 1e-6, pairs: false };
    near(spacingOf(s, 0, 1e-5, 500), 50, 1e-9, "a sample every");
    near(spacingOf({ ...s, pairs: true }, 0, 1e-5, 500), 100, 1e-9, "pairs");
});

test("when a part the instrument cut finer serves a window", () => {
    // a capture of 1000 samples over 1 ms from -500 us, and a part of it of 10 times as many samples a second
    const trace = (n, step = 0.01) => ({ shown: new Float32Array(n), step });
    const screen = { rate: 1e6, triggerIndex: 500, recordNo: 7, traces: [trace(1000)] };
    const part = (from, to, recordNo = 7, step = 0.01) => ({ rate: 1e7, triggerIndex: -from * 1e7, recordNo, traces: [trace(Math.round((to - from) * 1e7), step)] });
    const of = (cut, t0 = 0, t1 = 1e-4, running = false, age = 0) => serves(cut, age, running, screen, t0, t1);
    assert.ok(of(part(0, 1e-4)), "of the same record, holding the window");
    assert.ok(!of(part(0, 5e-5)), "half the window");
    assert.ok(!of(part(0, 1e-4, 6)), "another record of a stopped instrument");
    assert.ok(of(part(0, 1e-4, 6), 0, 1e-4, true), "another record while it runs, fresh");
    assert.ok(!of(part(0, 1e-4, 6), 0, 1e-4, true, FRESH_MS), "another record, old");
    assert.ok(!of(part(0, 1e-4, 7, 0.02)), "another range");
    assert.ok(!serves(part(0, 1e-4), 0, false, { ...screen, recordNo: undefined }, 0, 1e-4), "a capture that is no record: a file, a mean");
    // a window reaching past the capture: the part has to hold what the capture holds of it
    assert.ok(of(part(4e-4, 5e-4), 4e-4, 6e-4));
    assert.ok(!of(part(4.5e-4, 5e-4), 4e-4, 6e-4));
    assert.ok(of(part(6e-4, 7e-4), 6e-4, 7e-4), "wholly beyond the capture, inside the record memory");
});

console.log(`${passed} tests passed`);
