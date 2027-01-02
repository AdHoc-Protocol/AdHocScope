// The arithmetic of the marks of the highest and lowest value, and of the crosshair ( core/marks.ts ).
//   node test/marks.test.mjs        ( ESBUILD=<package> if not installed here )
import { createRequire } from "node:module";
import { test } from "node:test";
import assert from "node:assert/strict";

const require = createRequire(import.meta.url), esbuild = require(process.env.ESBUILD ?? "esbuild");
const built = await esbuild.build({ entryPoints: [new URL("../core/marks.ts", import.meta.url).pathname.replace(/^\/(\w:)/, "$1")], bundle: true, format: "esm", write: false });
const { written, flat, extremes, Held, HOLD_MS, stacked, sampleAt, beside, voltsWritten, timeWritten } = await import(`data:text/javascript,${encodeURIComponent(built.outputFiles[0].text)}`);

test("digits bear what a code of the converter can", () => {
    assert.equal(written(3.3012, 0.02), "3.30");
    assert.equal(written(-12.34, 0.2), "−12.3");
    assert.equal(written(100.4, 1), "100");
    assert.equal(written(-0.001, 0.02), "0");
});

test("a line on the screen is flat, a swing is not", () => {
    assert.ok(flat(3.28, 3.32, 0.02, 0.5));       // two codes of noise
    assert.ok(!flat(0, 3.3, 0.02, 1));
    assert.ok(!flat(0, 0.02, 0.00008, 0.002));    // 20 mV over ten divisions of 2 mV
});

test("extremes skip what is no number and stay within the values", () => {
    assert.deepEqual(extremes([5, NaN, -2, 7, 1], 0, 4), [-2, 7]);
    assert.deepEqual(extremes([5, 1], -3, 9), [1, 5]);
    assert.equal(extremes([NaN, NaN], 0, 1), undefined);
    assert.equal(extremes([1, 2], 3, 4), undefined);
});

test("a peak is written at once, and drawn back after a while", () => {
    const high = new Held(true), band = 0.1;
    assert.equal(high.see(3.0, band, 0, true), 3.0);
    assert.equal(high.see(3.05, band, 10, true), 3.0, "about the same: stays");
    assert.equal(high.see(3.5, band, 20, true), 3.5, "further out: at once");
    assert.equal(high.see(2.0, band, 30, true), 3.5, "drawn back: held");
    assert.ok(high.waits(2.0, band));
    assert.equal(high.see(2.0, band, 20 + HOLD_MS, true), 2.0);
    assert.ok(!high.waits(2.0, band));
    assert.equal(high.see(1.0, band, 21 + HOLD_MS, false), 1.0, "nothing follows: as it is");
    const low = new Held(false);
    low.see(0, band, 0, true);
    assert.equal(low.see(-1, band, 1, true), -1);
    assert.equal(low.see(0, band, 2, true), -1);
});

test("marks in a column do not cover one another or what stands there", () => {
    const apart = (at, size) => at.every((a, i) => at.every((b, k) => i === k || Math.abs(a - b) >= size - 1e-9));
    assert.deepEqual(stacked([100, 200], 18, 0, 400), [100, 200]);
    let at = stacked([100, 105, 102], 18, 0, 400);
    assert.ok(apart(at, 18));
    assert.ok(at[0] < at[2] && at[2] < at[1], "their order is kept");
    at = stacked([399, 398, 397], 18, 0, 400);
    assert.ok(apart(at, 18) && at.every(y => y >= 9 && y <= 391), `${at}`);
    at = stacked([10, 0], 18, 0, 400, [[0, 22]]);
    assert.ok(apart(at, 18) && at.every(y => y >= 31), `${at}`);
    at = stacked([200], 18, 0, 400, [[190, 210]]);
    assert.ok(at[0] <= 181 || at[0] >= 219);
    assert.equal(stacked([5], 18, 0, 40, [[0, 40]]).length, 1); // nowhere free: placed all the same
});

test("the value of a trace at a time", () => {
    const v = [1, 2, 3, 4];
    assert.deepEqual(sampleAt(v, 10, 2, 14.4), [3, 3]);
    assert.deepEqual(sampleAt(v, 10, 2, 14.4, true), [3, 4]);
    assert.deepEqual(sampleAt(v, 10, 2, 16, true), [3, 4]);
    assert.equal(sampleAt(v, 10, 2, 7), undefined);
    assert.equal(sampleAt(v, 10, 2, 19), undefined);
});

test("the box stands beside the pointer and covers it nowhere", () => {
    for (const [x, y] of [[10, 10], [790, 10], [10, 390], [790, 390], [400, 200]]) {
        const [left, top] = beside(x, y, 100, 80, 800, 400);
        assert.ok(left >= 0 && left + 100 <= 800 && top >= 0 && top + 80 <= 400, `${x} ${y}`);
        assert.ok(x < left || x > left + 100, "the pointer is beside it");
    }
    const [left, top] = beside(100, 60, 90, 120, 300, 130); // lower than the box: it still is beside
    assert.ok((100 < left || 100 > left + 90) && top >= 0);
});

test("the crosshair's numbers keep their unit and their decimals whatever the value", () => {
    for (const perDiv of [0.002, 0.01, 0.05, 0.1, 0.5, 1, 5, 50]) {
        const shapes = new Set([0, 0.0301, -0.309, 1.5, 3.2104, -12].map(v => {
            const w = voltsWritten(v * perDiv / 0.5, perDiv);
            return `${w.unit} ${w.number.split(".")[1]?.length ?? 0}`;
        }));
        assert.equal(shapes.size, 1, `${perDiv} V a division: ${[...shapes]}`);
    }
    assert.deepEqual(voltsWritten(0.0307, 0.5), { number: ".031", unit: "" });
    for (const perDiv of [2e-9, 1e-6, 2e-4, 5e-3, 0.1, 5]) {
        const shapes = new Set([0, 1, -3.3333, 9.9999].map(d => {
            const w = timeWritten(d * perDiv, perDiv);
            return `${w.unit} ${w.number.split(".")[1]?.length ?? 0}`;
        }));
        assert.equal(shapes.size, 1, `${perDiv} s a division: ${[...shapes]}`);
    }
    assert.deepEqual(timeWritten(-0.0013983, 2e-4), { number: "−1.398", unit: "ms" });
    assert.deepEqual(timeWritten(-0.05, 5e-3), { number: "−50.00", unit: "ms" });
});
