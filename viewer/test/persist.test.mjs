// Persistence of the screen ( core/persist.ts ): the density of the traces, the fading, what starts it afresh, and how
// the choice is kept: `node test/persist.test.mjs` in viewer/, esbuild from node_modules or from
// ESBUILD=<folder of the package>.

import assert from "node:assert/strict";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const root = path.dirname(fileURLToPath(import.meta.url));
const esbuild = await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib/main.js")).href : "esbuild");
const built = await esbuild.build({
    stdin: {
        contents: `export * from "./persist.ts"; export { useProfile, defaults } from "./panel.ts"; export { profileOf } from "./profile.ts";
            export * as kept from "./kept.ts"; export { default as Viewer } from "../../common/typescript/protocol/Viewer/gen/Viewer";`,
        resolveDir: path.join(root, "../core"), loader: "ts",
    },
    bundle: true, platform: "node", format: "esm", write: false, logLevel: "warning",
});
const page = await import("data:text/javascript;base64," + Buffer.from(built.outputFiles[0].text).toString("base64"));
const { Density, Persistence, SETTLE_MS, screenOf, useProfile, defaults, profileOf, kept, Viewer } = page;

let passed = 0;
const test = (name, run) => { run(); passed++; console.log("ok  " + name); };

const W = 100, H = 80, YELLOW = 0x1FD2FF;
/** A grid that takes its traces in its own units: a column a sample, the value is the row. */
function grid(seconds = Infinity) {
    const d = new Density();
    d.lasting(seconds);
    d.resize(W, H);
    return d;
}
const put = (d, v, pairs = false, n = 0) => d.trace(n, v, 0, 1, 0, 1, pairs);
const one = (d, v, pairs) => { d.capture(); put(d, v, pairs); };
const flat = (row, n = W) => new Float32Array(n).fill(row);
function picture(d, colors = [YELLOW]) {
    const pixels = new Uint32Array(W * H);
    d.render(pixels, colors);
    return pixels;
}
const alpha = (p, x, row) => p[row * W + x] >>> 24;
/** The rows lit in column x. */
const lit = (p, x) => Array.from({ length: H }, (_, r) => r).filter(r => alpha(p, x, r));
const count = p => p.reduce((n, v) => n + (v ? 1 : 0), 0);

test("a steady line is two rows at full brightness, in the pen of its input", () => {
    const d = grid();
    for (let k = 0; k < 10; k++) one(d, flat(20.2));
    const p = picture(d);
    assert.deepEqual(lit(p, 50), [19, 20]);
    assert.equal(alpha(p, 50, 20), 230);
    assert.equal(p[20 * W + 50] & 0xFFFFFF, YELLOW);
    assert.equal(count(p), 2 * W);
});

test("a glitch seen once in a thousand captures is faint, and there", () => {
    const d = grid();
    const glitch = flat(20.2);
    glitch[50] = 60;
    for (let k = 0; k < 999; k++) one(d, flat(20.2));
    one(d, glitch);
    const p = picture(d);
    assert.equal(d.captures, 1000);
    assert.equal(alpha(p, 10, 20), 230);
    assert.ok(alpha(p, 50, 45) >= 64 && alpha(p, 50, 45) < 90, `the glitch: ${alpha(p, 50, 45)}`);
    assert.equal(alpha(p, 10, 45), 0);
});

test("brightness grows with the share of the captures", () => {
    const d = grid();
    for (let k = 0; k < 100; k++) one(d, flat(k < 10 ? 60 : k < 50 ? 40 : 20));
    const p = picture(d);
    assert.ok(alpha(p, 5, 60) < alpha(p, 5, 40) && alpha(p, 5, 40) < alpha(p, 5, 20));
});

test("an edge leaves no gap, whether samples are dense or far apart", () => {
    const step = Float32Array.from({ length: W }, (_, i) => i < 50 ? 10 : 70);
    const d = grid();
    one(d, step);
    let p = picture(d);
    const across = new Set([...lit(p, 49), ...lit(p, 50)]);
    for (let r = 10; r <= 70; r++) assert.ok(across.has(r), `row ${r}`);

    // zoomed: a sample every 25 columns, from left of the grid to right of it
    const zoomed = grid();
    zoomed.capture();
    zoomed.trace(0, Float32Array.from([10, 70, 10, 70, 10, 70, 10]), -30, 25, 0, 1, false);
    p = picture(zoomed);
    for (let x = 0; x < W; x++) assert.ok(lit(p, x).length > 0, `column ${x}`);
    assert.ok(lit(p, 5).some(r => r > 20 && r < 60), "the line between two samples");
});

test("samples many a column give the band they span", () => {
    const d = grid();
    d.capture();
    d.trace(0, Float32Array.from({ length: 1000 }, (_, i) => i & 1 ? 30 : 50), 0, 0.1, 0, 1, false);
    const p = picture(d);
    assert.deepEqual([lit(p, 40)[0], lit(p, 40).at(-1), lit(p, 40).length], [29, 50, 22]);
});

test("pairs of lowest and highest are a band without gaps", () => {
    // two instants a column, then one instant every 10 columns; the band moves up by more than its height
    const v = Float32Array.from({ length: 400 }, (_, i) => (i >> 1) * 0.3 + (i & 1 ? 2 : 0));
    const d = grid();
    d.capture();
    d.trace(0, v, 0, 0.25, 0, 1, true);
    let p = picture(d);
    for (let x = 0; x < 50; x++) assert.ok(lit(p, x).length >= 2, `column ${x}`);

    const far = grid();
    far.capture();
    far.trace(0, Float32Array.from([10, 12, 40, 42, 20, 22]), 0, 5, 0, 1, true);
    p = picture(far);
    for (let x = 0; x < 30; x++) assert.ok(lit(p, x).length >= 2, `column ${x}`);
    for (let r = 12; r <= 40; r++) assert.ok(lit(p, 10).includes(r) || lit(p, 9).includes(r), `row ${r}`);
    assert.equal(lit(p, 35).length, 0);
});

test("what is above or below the screen is left out", () => {
    const d = grid();
    one(d, flat(-5));
    one(d, flat(H + 5));
    assert.equal(count(picture(d)), 0);
    one(d, Float32Array.from({ length: W }, (_, i) => i & 1 ? -500 : 500));
    const p = picture(d);
    assert.deepEqual([lit(p, 30)[0], lit(p, 30).length], [0, H]);
});

test("two inputs, each in its pen; where they meet the brighter one is seen", () => {
    const d = grid();
    for (let k = 0; k < 10; k++) {
        d.capture();
        put(d, flat(20), false, 0);
        put(d, flat(k ? 40 : 20), false, 3);
    }
    const p = picture(d, [1, 0, 0, 2]);
    assert.equal(p[20 * W] & 0xFFFFFF, 1);
    assert.equal(p[40 * W] & 0xFFFFFF, 2);
});

test("a capture stays its time, at most a quarter longer", () => {
    const d = grid(2);
    assert.equal(d.step, 500);
    one(d, flat(20));
    for (let ms = 0; ms < 2000; ms += 100) assert.equal(d.advance(100), false);
    assert.ok(count(picture(d)) > 0);
    assert.equal(d.advance(500), true);
    assert.equal(d.captures, 0);
    assert.equal(count(picture(d)), 0);
});

test("a trace that no longer comes fades in steps", () => {
    const d = grid(2);
    for (let k = 0; k < 8; k++) { one(d, flat(20)); d.advance(250); }
    const steps = [];
    for (let k = 0; k < 10; k++) {
        one(d, flat(60));
        d.advance(250);
        steps.push(alpha(picture(d), 5, 20));
    }
    assert.ok(steps.every((a, i) => !i || a <= steps[i - 1]), `${steps}`);
    assert.ok(steps[0] > steps[5] && steps[5] > 0, `${steps}`);
    assert.equal(steps.at(-1), 0);
    assert.equal(alpha(picture(d), 5, 60), 230);
});

test("a long silence lets all go; for good nothing does", () => {
    const d = grid(0.5);
    one(d, flat(20));
    assert.equal(d.advance(60_000), true);
    assert.equal(count(picture(d)), 0);
    one(d, flat(30));
    assert.deepEqual(lit(picture(d), 0), [29, 30]);

    const good = grid();
    one(good, flat(20));
    assert.equal(good.advance(1e9), false);
    assert.equal(good.step, 0);
    assert.ok(count(picture(good)) > 0);
});

test("the counts of one part of time do not run over", () => {
    const d = grid(10);
    const v = flat(20);
    for (let k = 0; k < 40_000; k++) one(d, v);
    assert.equal(alpha(picture(d), 0, 20), 230);
    d.advance(60_000);
    assert.equal(count(picture(d)), 0);
});

// ------------------------------------------------------------------------------------------------ of the screen

useProfile(profileOf(Viewer.Viewer_.Instruments.VDS3102));

/** A screen of 10 divisions of 1 ms with the trigger in the middle, a plot of 1000 x 400. */
function screen(seconds = Infinity) {
    const s = defaults();
    Object.assign(s.channel[0], { offset: 0, probe: 0, coupling: 1 });
    const host = { s, on: true, from: -5e-3, settings: () => s, window: () => [host.from, host.from + 10e-3], running: () => host.on, band: () => undefined };
    let now = 1000;
    const p = new Persistence(host, () => now);
    p.lasting(seconds);
    p.resize(1000, 400);
    const perDiv = profileOf(Viewer.Viewer_.Instruments.VDS3102).vdiv_mv[s.channel[0].voltsDiv] / 1000;
    const volts = new Float32Array(2000).fill(perDiv); // one division above 0 V
    const frame = { rate: 200e3, triggerIndex: 1000, triggered: true, triggerMode: 0, peak: false, lines: 0, traces: [{ shown: volts }] };
    return { p, host, s, perDiv, frame, wait: ms => { now += ms; } };
}
const shown = p => {
    const pixels = new Uint32Array(p.density.width * p.density.height);
    p.density.render(pixels, new Uint32Array(20).fill(YELLOW));
    return pixels;
};

test("a capture stands where the screen draws it", () => {
    const { p, s, frame, perDiv } = screen();
    assert.equal(p.take(frame), true);
    let pixels = shown(p);
    // 400 rows of the divisions of the instrument, one division above the middle
    const above = 200 - 400 / profileOf(Viewer.Viewer_.Instruments.VDS3102).divisions_y;
    const rows = x => Array.from({ length: 400 }, (_, r) => r).filter(r => pixels[r * 1000 + x] >>> 24);
    assert.deepEqual(rows(500), [above - 1, above]);
    assert.ok(rows(0).length && rows(999).length, "the record covers the screen");
    // the zero a division up: a division higher
    s.channel[0].offset = 25;
    const { p: up, s: t, frame: same } = screen();
    t.channel[0].offset = 25;
    up.take(same);
    pixels = shown(up);
    assert.deepEqual(rows(500), [2 * above - 201, 2 * above - 200]);
    // a short record covers what it covers: 500 samples from the trigger, a quarter of the screen to the right of it
    const { p: short } = screen();
    short.take({ ...frame, triggerIndex: 0, traces: [{ shown: new Float32Array(500).fill(perDiv) }] });
    pixels = shown(short);
    assert.deepEqual([rows(495).length, rows(505).length, rows(745).length, rows(755).length], [0, 2, 2, 0]);
});

test("it gathers only while the instrument runs, and stands as it is while it is stopped", () => {
    const { p, host, frame, wait } = screen(0.5);
    p.take(frame);
    wait(100);
    host.on = false;
    p.refresh();
    wait(3_600_000);
    assert.equal(p.take(frame), false);
    p.refresh();
    assert.equal(p.density.captures, 1);
    assert.equal(p.fading, false);
    host.on = true;
    p.refresh(); // the time stopped does not count
    assert.equal(p.density.captures, 1);
    assert.equal(p.fading, true);
    for (let k = 0; k < 20; k++) { wait(50); p.refresh(); }
    assert.equal(p.density.captures, 0);
});

test("a change of the screen or of the trigger starts it afresh, and what was on its way is not taken", () => {
    const changes = [
        s => s.channel[0].voltsDiv++, s => s.channel[0].offset += 5, s => s.channel[0].coupling = 0, s => s.channel[0].probe = 1,
        s => s.channel[0].smoothing = 0, s => s.inputs = 3, s => s.acquire = 2, s => s.edge = 1, s => s.level += 1,
        s => s.source = 1, s => s.triggerType = 1,
    ];
    for (const change of changes) {
        const { p, s, frame, wait } = screen();
        p.take(frame);
        p.take(frame);
        change(s);
        assert.equal(p.take(frame), false, `${change}`);
        assert.equal(p.density.captures, 0, `${change}`);
        wait(SETTLE_MS);
        assert.equal(p.take(frame), true, `${change}`);
        assert.equal(p.density.captures, 1);
    }
    // the time base and a window moved along the record
    const { p, host, frame, wait } = screen();
    p.take(frame);
    host.from += 1e-3;
    p.refresh();
    assert.equal(p.density.captures, 0);
    wait(SETTLE_MS);
    p.take(frame);
    assert.equal(p.density.captures, 1);
});

test("what changes nothing on the screen keeps it", () => {
    const { p, s, frame, perDiv } = screen();
    s.level = 0;
    p.take(frame);
    s.level = perDiv / 100; // told back a hair off
    s.triggerMode = 1;
    assert.equal(p.take(frame), true);
    assert.equal(p.density.captures, 2);
    p.resize(1000, 356); // the strip above the screen takes a part of it
    assert.equal(p.density.captures, 2);
    p.resize(400, 400);
    assert.equal(p.density.captures, 0);
});

test("other zones of the zone trigger start it afresh with the first capture that meets them", () => {
    const { p, host, frame, wait } = screen();
    let zones;
    host.zones = () => zones;
    p.take(frame);
    p.take(frame);
    zones = [{ input: 0, from: 0, to: 1e-3, low: 0, high: 1, not: false }];
    p.refresh(); // painting alone keeps the picture: nothing has met the zone yet
    assert.equal(p.density.captures, 2);
    assert.equal(p.take(frame), true);
    assert.equal(p.density.captures, 1);
    p.take(frame);
    assert.equal(p.density.captures, 2);
    zones[0].high = 2; // moved where it stands
    p.take(frame);
    assert.equal(p.density.captures, 1);
    zones = undefined; // the zone trigger switched off
    wait(1);
    p.take(frame);
    p.take(frame);
    assert.equal(p.density.captures, 2);
});

test("off, it costs nothing", () => {
    const { p, frame } = screen(0);
    assert.equal(p.take(frame), false);
    assert.equal(p.density.captures, 0);
});

// ------------------------------------------------------------------------------------------------ the choice, kept

test("the choice is kept as a pack of the XY view of another name: the XY view's own stays", () => {
    const map = new Map();
    kept.keepIn({ getItem: n => map.get(n) ?? null, setItem: (n, v) => void map.set(n, v), removeItem: n => void map.delete(n), key: i => [...map.keys()][i] ?? null, get length() { return map.size; } });
    const xy = kept.fresh("XY");
    xy.instrument = "OWON VDS3102";
    xy.persistence = 2;
    kept.save("XY", xy);
    const mine = kept.fresh("XY");
    mine.instrument = screenOf("OWON VDS3102");
    mine.persistence = Infinity;
    assert.equal(kept.save("XY", mine), true);
    assert.equal(kept.load("XY", "OWON VDS3102").persistence, 2);
    assert.equal(kept.load("XY", screenOf("OWON VDS3102")).persistence, Infinity);
    assert.equal(kept.everything().length, 2);
});

console.log(`${passed} tests passed`);
