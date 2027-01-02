// A record longer than the chart takes ( page/screen.ts ): it is drawn in a window that follows what is looked at, and
// nothing of it is lost: `node test/record.test.mjs` in viewer/, esbuild from node_modules or from
// ESBUILD=<folder of the package>.
// The page and the chart are stand-ins: what is checked is which samples get to the chart and to the overview.

import assert from "node:assert/strict";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const root = path.dirname(fileURLToPath(import.meta.url));
const esbuild = await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib/main.js")).href : "esbuild");

const drawn = []; // the strokes of the overview, [column, top, bottom]
const canvas = {
    setTransform() { }, clearRect() { drawn.length = 0; }, fillRect() { }, beginPath() { }, stroke() { },
    strokeRect() { }, fillText() { },
    moveTo(x, y) { drawn.push([x, y, y]); }, lineTo(x, y) { drawn[drawn.length - 1][2] = y; },
};
const element = () => ({
    children: [], style: { setProperty() { } }, clientWidth: 1000, clientHeight: 100, width: 0, height: 0,
    classList: { add() { }, remove() { }, toggle() { } },
    append(...c) { this.children.push(...c); }, replaceChildren() { }, remove() { }, addEventListener() { }, getContext: () => canvas,
});
globalThis.window = globalThis;
globalThis.addEventListener = () => { }; // the screen listens to the keys of the window
globalThis.devicePixelRatio = 1;
globalThis.innerWidth = 1280;
globalThis.innerHeight = 800;
globalThis.document = { createElement: element, createElementNS: element, documentElement: element(), body: element() };
globalThis.getComputedStyle = () => ({ getPropertyValue: () => "" });
globalThis.ResizeObserver = class { observe() { } };

const built = await esbuild.build({
    stdin: {
        contents: `import "setup:profile"; export { Screen } from "../page/screen.ts";`,
        resolveDir: path.join(root, "../core"), loader: "ts",
    },
    bundle: true, platform: "node", format: "esm", write: false, logLevel: "warning",
    plugins: [{
        name: "stand-ins",
        setup(b) {
            b.onResolve({ filter: /^setup:profile$/ }, () => ({ path: "profile", namespace: "stand-in" }));
            b.onResolve({ filter: /adhoc-uplot/ }, () => ({ path: "chart", namespace: "stand-in" }));
            // the words of the page and its pictures are not what is checked
            b.onResolve({ filter: /^\.\/(ui|icons)$/ }, a => ({ path: a.path.slice(2), namespace: "stand-in" }));
            b.onLoad({ filter: /^profile$/, namespace: "stand-in" }, () => ({
                resolveDir: path.join(root, "../core"), loader: "ts",
                contents: `import { useProfile } from "./panel.ts";
                    useProfile({ divisions_x: 10, divisions_y: 8, available: 1, channels: ["CH1"], lines: [],
                        tdiv_ns: [1000, 1000000, 1000000000] } as any);`,
            }));
            b.onLoad({ filter: /^chart$/, namespace: "stand-in" }, () => ({
                contents: `export default class { constructor(o, data) { this.data = data; this.over = { append() {}, clientWidth: 1000, clientHeight: 400 }; }
                    setData(d) { this.data = d; } redraw() {} setSeries() {} setSize() {} batch(f) { f(); } }`,
            }));
            b.onLoad({ filter: /^ui$/, namespace: "stand-in" }, () => ({
                contents: `export const h = (tag, props = {}, ...children) => Object.assign(document.createElement(tag), props);
                    export const si = v => String(v), t = w => w, key = () => h("button"), named = el => el;`,
            }));
            // the colours of the beams are of a page with its styles
            b.onResolve({ filter: /^\.\/beams\.ts$/ }, () => ({ path: "beams", namespace: "stand-in" }));
            b.onLoad({ filter: /^beams$/, namespace: "stand-in" }, () => ({ contents: `export const beamPen = i => "--a" + i;` }));
            b.onLoad({ filter: /^icons$/, namespace: "stand-in" }, () => ({ contents: `export const icon = () => undefined;` }));
        },
    }],
});
const { Screen } = await import("data:text/javascript;base64," + Buffer.from(built.outputFiles[0].text).toString("base64"));

// 10 M samples, a sample a microsecond, the trigger at its 1 M th: a flat line with one spike far from the trigger
const total = 10_000_000, trigger = 1_000_000, spike = 8_765_431, volts = new Float32Array(total);
volts[spike] = 2;
volts[trigger + 3] = -1;
const frame = { rate: 1e6, peak: false, triggerIndex: trigger, triggered: true, triggerMode: 0, traces: [{ volts, shown: volts, low: -5, high: 5, step: 0.01 }], lines: 0 };

const screen = new Screen(element(), { position() { } });
const view = (timeDiv, more = {}) => ({
    timeDiv, triggerPosition: 150, inputs: 1, lines: 0, channels: [{ perDiv: 1, offset: 0 }], focus: 0, level: 0, source: 0,
    digital: false, edge: 0, logicBit: 0, ...more,
});
const points = () => ({ x: screen.plot.data[0], y: screen.plot.data[2] }); // [x, reference, CH1, ...]
let passed = 0;
const test = (name, run) => { run(); passed++; console.log("ok  " + name); };

screen.setView(view(0)); // 1 us a division: 10 samples on the screen
screen.setFrame(frame);

test("at a fast time base every sample around the screen is a point, at its own time", () => {
    const { x, y } = points();
    assert.ok(x.length >= 10 && x.length <= 65536);
    assert.ok(x[0] <= -5e-6 && x[x.length - 1] >= 5e-6);
    assert.ok(Math.abs(x[1] - x[0] - 1e-6) < 1e-12);
    const at = x.findIndex(s => Math.abs(s - 3e-6) < 1e-9);
    assert.equal(y[at], -1);
});

test("the window goes where the record is looked at", () => {
    screen.showAt((spike - trigger) / 1e6, (spike - trigger) / 1e6);
    const { x, y } = points(), at = x.findIndex(s => Math.abs(s - (spike - trigger) / 1e6) < 1e-7);
    assert.ok(at >= 0, "the spike is among the points");
    assert.equal(y[at], 2);
});

test("the whole record on the screen keeps every extreme", () => {
    screen.recentre();
    screen.setView(view(2)); // 1 s a division: all of the record is within the screen
    const { x, y } = points();
    assert.ok(x.length <= 65536 && x.length > 1000);
    assert.ok(x[0] <= -1 && x[x.length - 1] >= 8.99);
    assert.equal(Math.max(...y), 2);
    assert.equal(Math.min(...y), -1);
});

test("the overview spans the whole record, the spike in its place", () => {
    screen.setView(view(1));
    assert.ok(drawn.length >= 990, "a stroke for every column of the strip");
    const top = Math.min(...drawn.map(s => s[1])), col = drawn.find(s => s[1] === top)[0];
    assert.ok(Math.abs(col - 0.5 - 1000 * spike / total) <= 2, `the spike at column ${col}`);
});

test("the spectrum and the reference get samples, not the extremes of buckets", () => {
    screen.setView(view(2));
    const trace = screen.current();
    assert.equal(trace.count, 65536);
    assert.equal(trace.step, 1e-6);
    const i = Math.round((0 - trace.start) / trace.step) + 3;
    if (i >= 0 && i < trace.count) assert.equal(trace.values[i], -1);
});

test("a record the chart takes is drawn as it is", () => {
    const short = new Float32Array(1000).map((_, i) => i % 7);
    screen.setFrame({ ...frame, triggerIndex: 500, traces: [{ volts: short, shown: short, low: -5, high: 10, step: 0.01 }] });
    const { x, y } = points();
    assert.equal(x.length, 1000);
    assert.equal(x[0], -500 / 1e6);
    assert.deepEqual(Array.from(y.subarray(0, 14)), [0, 1, 2, 3, 4, 5, 6, 0, 1, 2, 3, 4, 5, 6]);
});

test("the strip shows only what adds to the screen", () => {
    const fresh = () => {
        const s = new Screen(element(), { position() { } });
        s.setView(view(1)); // 10 ms on the screen, the trigger in the middle
        s.zooms.show(false); // the windows are not drawn here
        return s;
    };
    const record = n => {
        const shown = new Float32Array(n);
        return { ...frame, rate: 1e5, triggerIndex: n / 2, traces: [{ volts: shown, shown, low: -5, high: 5, step: 0.01 }] };
    };
    const exact = fresh();
    exact.setFrame(record(1000));
    assert.equal(exact.overview.hidden, true, "a record that is the screen");
    exact.zooms.restore([{ n: 1, from: -1e-3, to: 1e-3, a: 0, b: 1, box: { x: 0, y: 0, width: .3, height: .3 } }]);
    exact.redraw();
    assert.equal(exact.overview.hidden, true, "a zoomed part on the screen");
    exact.zooms.moveTo(1, 4.5e-3);
    assert.equal(exact.overview.hidden, false, "a zoomed part off the screen");
    const long = fresh();
    long.setFrame(record(4000));
    assert.equal(long.overview.hidden, false, "a record that reaches beyond the screen");
});

console.log(`${passed} tests`);
