// The zone trigger ( core/zones.ts ): what is in a rectangle, what is counted, and the arming of a single shot anew.
//   node test/zones.test.mjs        ( ESBUILD=<package> if not installed here )
import { createRequire } from "node:module";
import { test } from "node:test";
import assert from "node:assert/strict";

const require = createRequire(import.meta.url), esbuild = require(process.env.ESBUILD ?? "esbuild");
const built = await esbuild.build({ entryPoints: [new URL("../core/zones.ts", import.meta.url).pathname.replace(/^\/(\w:)/, "$1")], bundle: true, format: "esm", write: false });
const { enters, zoneOf, ZoneTrigger, SingleHunt, MOST_ZONES, STAND_WAIT_MS } = await import(`data:text/javascript,${encodeURIComponent(built.outputFiles[0].text)}`);

/** A zone in samples: rate 1, trigger at sample 0. */
const zone = (from, to, low, high, not = false, input = 0) => zoneOf(input, from, to, low, high, not);
const inside = (v, z, pairs = false) => enters(Float32Array.from(v), 1, 0, z, pairs);

test("a sample in the rectangle, and none", () => {
    assert.ok(inside([0, 0, 2, 0, 0], zone(1.5, 2.5, 1, 3)));
    assert.ok(!inside([0, 0, 2, 0, 0], zone(1.5, 2.5, 3, 4)));
    assert.ok(!inside([0, 0, 2, 0, 0], zone(3, 4, 1, 3)));
});

test("a segment that crosses the rectangle between two samples is in it", () => {
    // from 0 to 10 between samples 1 and 2: no sample is between 4 and 6, and none within times 1.4 .. 1.6
    assert.ok(inside([0, 0, 10, 10], zone(1.4, 1.6, 4, 6)));
    assert.ok(inside([0, 0, 10, 10], zone(0, 3, 4, 6)));
    // the segment passes under a zone that stands to the left of it
    assert.ok(!inside([0, 0, 10, 10], zone(1.1, 1.2, 4, 6)));
    // and over one that stands to the right
    assert.ok(!inside([0, 0, 10, 10], zone(1.8, 1.9, 4, 6)));
    // a corner is enough
    assert.ok(inside([0, 0, 10, 10], zone(1.1, 1.41, 4, 6)));
});

test("times are taken from the trigger, in the rate of the record", () => {
    const v = Float32Array.from([0, 0, 0, 5, 0, 0]);
    // 10 samples a second, the trigger at sample 2: sample 3 stands at 0.1 s
    assert.ok(enters(v, 10, 2, zoneOf(0, 0.09, 0.11, 4, 6, false), false));
    assert.ok(!enters(v, 10, 2, zoneOf(0, -0.2, -0.1, 4, 6, false), false));
});

test("what lies outside the record holds nothing", () => {
    assert.ok(!inside([5, 5, 5], zone(3, 9, 0, 10)));
    assert.ok(!inside([5, 5, 5], zone(-9, -0.5, 0, 10)));
    assert.ok(inside([5, 5, 5], zone(-9, 0, 0, 10)));
    assert.ok(inside([5, 5, 5], zone(2, 9, 0, 10)));
    assert.ok(!inside([], zone(0, 1, 0, 1)));
    assert.ok(inside([5], zone(-1, 1, 4, 6)));
});

test("a zone drawn from any corner is the same", () => {
    assert.deepEqual(zoneOf(1, 3, 1, 9, 2, true), zoneOf(1, 1, 3, 2, 9, true));
});

test("pairs are the band between the lowest and the highest", () => {
    // two instants as (low, high): -1 .. 1 and 9 .. 11
    const v = [-1, 1, 9, 11];
    assert.ok(inside(v, zone(0.2, 0.3, -0.1, 0.1), true), "inside the band though no line passes there");
    assert.ok(!inside(v, zone(0.2, 0.3, 2, 3), true));
    // between the pairs the band goes straight from one to the other: at time 1.5 it is 4 .. 6
    assert.ok(inside(v, zone(1.5, 1.5, 5, 5), true));
    assert.ok(!inside(v, zone(1.5, 1.5, 6.5, 8), true));
    assert.ok(!inside(v, zone(1.5, 1.5, 0, 3.5), true));
    // a smoothed pair may stand the other way round
    assert.ok(inside([1, -1, 11, 9], zone(0.4, 0.6, -0.1, 0.1), true));
});

test("the spans of any zone agree with the trace looked at point by point", () => {
    let seed = 1;
    const random = () => (seed = seed * 48271 % 2147483647) / 2147483647;
    for (let round = 0; round < 2000; round++) {
        const pairs = round % 2 === 1, n = pairs ? 12 : 9, v = Float32Array.from({ length: n }, () => random() * 10);
        if (pairs) for (let i = 0; i < n; i += 2) if (v[i] > v[i + 1]) [v[i], v[i + 1]] = [v[i + 1], v[i]];
        const t = random() * 13 - 2, u = random() * 10 - 1;
        const z = zone(t, t + random() * 3, u, u + random() * 2);
        // the band ( or the line: its bottom is its top ) at time x
        const line = (x, side) => {
            const at = i => pairs ? v[2 * i + side] : v[i];
            if (pairs) {
                const p = Math.floor(x / 2), s = x - 2 * p - 1;
                return s <= 0 ? at(p) : at(p) * (1 - s) + at(p + 1) * s;
            }
            const k = Math.floor(x);
            return x > k ? at(k) + (at(k + 1) - at(k)) * (x - k) : at(k);
        };
        let low = Infinity, high = -Infinity;
        const from = Math.max(0, z.from), to = Math.min(n - 1, z.to);
        for (let k = 0; from <= to && k <= 4000; k++) {
            const x = from + (to - from) * k / 4000;
            low = Math.min(low, line(x, 0));
            high = Math.max(high, line(x, 1));
        }
        // and the corners of the line, which the steps may pass by
        for (let i = Math.ceil(from); i <= to; i++) { low = Math.min(low, line(i, 0)); high = Math.max(high, line(i, 1)); }
        const looked = low <= z.high && high >= z.low;
        if (Math.abs(low - z.high) > 0.02 && Math.abs(high - z.low) > 0.02)
            assert.equal(enters(v, 1, 0, z, pairs), looked, `round ${round}`);
    }
});

const traces = (...volts) => volts.map(v => v && { shown: Float32Array.from(v) });

test("every zone is to be met: entered where it must, left alone where it must not", () => {
    const z = new ZoneTrigger();
    const first = traces([0, 0, 5, 0], [1, 1, 1, 1]);
    assert.ok(!z.judges(first), "no zone yet");
    z.add(zone(1.5, 2.5, 4, 6));
    z.add(zone(0, 3, 2, 3, true, 1));
    assert.ok(z.judges(first));
    assert.ok(z.meets(first, 1, 0, false));
    assert.ok(!z.meets(traces([0, 0, 0, 0], [1, 1, 1, 1]), 1, 0, false), "not through the zone it must");
    assert.ok(!z.meets(traces([0, 0, 5, 0], [1, 1, 2.5, 1]), 1, 0, false), "into the zone it must not");
});

test("a zone of an input that is not in the capture says nothing", () => {
    const z = new ZoneTrigger();
    z.add(zone(0, 1, 4, 6, false, 1));
    assert.ok(!z.judges(traces([0, 0])));
    assert.ok(z.meets(traces([0, 0]), 1, 0, false));
});

test("captures are counted, and the count starts anew with other zones", () => {
    const z = new ZoneTrigger(), high = zone(0, 3, 4, 6);
    z.add(high);
    assert.ok(z.judge(traces([5, 5, 5]), 1, 0, false, 100));
    assert.ok(!z.judge(traces([0, 0, 0]), 1, 0, false, 200));
    assert.deepEqual([z.taken, z.passed, z.passedAt], [2, 1, 100]);
    z.add(zone(0, 1, 8, 9, true));
    assert.deepEqual([z.taken, z.passed], [0, 0]);
    z.on = false;
    assert.ok(!z.judges(traces([0])), "switched off");
    z.on = true;
    z.remove(high);
    assert.equal(z.zones.length, 1);
    z.clear();
    assert.ok(!z.judges(traces([0])));
    for (let i = 0; i < MOST_ZONES; i++) assert.ok(z.add(zone(0, 1, 0, 1)));
    assert.ok(!z.add(zone(0, 1, 0, 1)), "no more");
});

test("a single shot that did not pass is armed again once the instrument stands", t => {
    t.mock.timers.enable({ apis: ["setTimeout"] });
    let armed = 0;
    const hunt = new SingleHunt(() => armed++);
    hunt.reject(true);
    t.mock.timers.tick(STAND_WAIT_MS);
    assert.equal(armed, 0, "nothing the page asked for");

    hunt.run(true);
    hunt.reject(false);            // the capture came before the word of the stop
    assert.ok(hunt.pending);
    t.mock.timers.tick(10);
    assert.equal(armed, 0);
    hunt.stood();
    t.mock.timers.tick(0);
    assert.equal(armed, 1);
    assert.ok(!hunt.pending);

    hunt.reject(true);             // it stood already
    t.mock.timers.tick(0);
    assert.equal(armed, 2);

    hunt.reject(false);            // an instrument that says nothing of its stop
    t.mock.timers.tick(STAND_WAIT_MS);
    assert.equal(armed, 3);
});

test("a single shot ends with a capture that passes or with a stop", t => {
    t.mock.timers.enable({ apis: ["setTimeout"] });
    let armed = 0;
    const hunt = new SingleHunt(() => armed++);
    hunt.run(true);
    hunt.stood();                  // stopped at the instrument while it waits: nothing is armed
    t.mock.timers.tick(STAND_WAIT_MS);
    assert.equal(armed, 0);
    hunt.reject(true);
    hunt.run(false);               // stopped from the screen
    t.mock.timers.tick(STAND_WAIT_MS);
    assert.equal(armed, 0);
    hunt.run(true);
    hunt.accept();
    hunt.reject(true);             // the stopped record comes again
    t.mock.timers.tick(STAND_WAIT_MS);
    assert.equal(armed, 0);
});
