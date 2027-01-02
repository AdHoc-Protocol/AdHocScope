// A signal against its reference, on made up traces: `node client-web/test/compare.test.mjs` ( Node 23 or newer reads the .ts ).

import assert from "node:assert/strict";
import { Recorder, compare, shape } from "../page/compare.ts";

const RATE = 500000;
const SCALE = { zero: 100, step: 0.02 }; // 20 mV a code

/** A record: quiet `rest`, then the runs of `widths` µs that alternate from the other level, then the last level. */
function record(widths, { low = 0, high = 3.3, rest = 0, lead = 20000, seconds = 0.2, noise = 1, seed = 1 } = {}) {
    const out = new Float32Array(Math.round(RATE * seconds));
    const code = v => SCALE.zero + v / SCALE.step;
    let at = Math.round(lead * RATE / 1e6), level = rest, t = lead;
    out.fill(code(rest ? high : low), 0, at);
    for (const w of widths) {
        level = 1 - level;
        t += w;
        const to = Math.min(out.length, Math.round(t * RATE / 1e6));
        out.fill(code(level ? high : low), at, to);
        at = to;
    }
    out.fill(code((widths.length & 1) ^ rest ? high : low), at);
    for (let i = 0; i < out.length; i++) { seed = (seed * 75) % 65537; out[i] += Math.round((seed / 65537 - 0.5) * noise); }
    return out;
}

let seed = 7;
const random = n => (seed = (seed * 75) % 65537) % n;
const WIDTHS = Array.from({ length: 401 }, () => 20 + 20 * random(6)); // 401: it ends high

const of = (widths, options, by) => shape(record(widths, options), RATE, SCALE, by);
const ref = of(WIDTHS);
const against = (widths, options, tolerance = 0.1) => compare(ref, of(widths, options, ref), tolerance);

assert.equal(ref.times.length, WIDTHS.length); // the last width runs on
assert.ok(ref.quiet);
assert.ok(Math.abs(ref.high - 3.3) < 0.05 && Math.abs(ref.low) < 0.05);
assert.ok(Math.abs(ref.times[1] - WIDTHS[0] * 1e-6) < 3e-6);

// the same signal with other noise
assert.equal(against(WIDTHS, { seed: 99 }).same, true);

// one pulse wider
{
    const widths = [...WIDTHS];
    widths[100] += 60;
    const d = against(widths);
    assert.equal(d.regions.length, 1);
    assert.ok(d.regions[0].refFrom <= 100 && d.regions[0].refTo > 100);
    assert.ok(d.regions[0].refTo - d.regions[0].refFrom <= 2);
    assert.equal(d.tailRef, 0);
}
// a pulse is gone: three runs become one
{
    const widths = [...WIDTHS];
    widths.splice(200, 3, widths[200] + widths[201] + widths[202]);
    const d = against(widths);
    assert.equal(d.regions.length, 1);
    assert.ok(d.regions[0].refFrom <= 201 && d.regions[0].refTo >= 202);
    assert.equal((d.regions[0].refTo - d.regions[0].refFrom) - (d.regions[0].liveTo - d.regions[0].liveFrom), 2);
}
// a spike that is not there in the reference
{
    const widths = [...WIDTHS];
    widths.splice(50, 1, 8, 6, widths[50] - 14 > 6 ? widths[50] - 14 : 40);
    const d = against(widths);
    assert.equal(d.regions.length, 1);
    assert.equal((d.regions[0].liveTo - d.regions[0].liveFrom) - (d.regions[0].refTo - d.regions[0].refFrom), 2);
}
// two places that differ, far apart, are two
{
    const widths = [...WIDTHS];
    widths[30] += 80;
    widths[300] += 80;
    assert.equal(against(widths).regions.length, 2);
}
// the board stops half way
{
    const d = against(WIDTHS.slice(0, 151));
    assert.ok(d.tailRef >= 249 && d.tailRef <= 252, String(d.tailRef));
    assert.equal(d.tailLive, 0);
}
// and the other way round: it goes on when the reference is over
assert.ok(compare(of(WIDTHS.slice(0, 151)), of(WIDTHS, {}, ref), 0.1).tailLive >= 249);
// nothing happens at all
{
    const d = against([]);
    assert.equal(d.tailRef, WIDTHS.length);
    assert.equal(d.high, true); // the line stays at zero, the reference goes to 3.3 V
}
// ones of 1.8 V: they do not reach the threshold of a 3.3 V line, but 2.4 V ones do and are told by their level
assert.ok(against(WIDTHS, { high: 1.4 }).tailRef > 300);
{
    const d = against(WIDTHS, { high: 2.4 });
    assert.equal(d.regions.length, 0);
    assert.equal(d.high, true);
    assert.equal(d.low, false);
}
// a clock that is 3 % slow: the same pulses, and its speed told
{
    const d = against(WIDTHS.map(w => w * 1.03));
    assert.equal(d.regions.length, 0);
    assert.ok(Math.abs(d.speed - 0.03) < 0.01, String(d.speed));
}
// the same pulses 30 % slower differ, at a wide tolerance they do not
assert.ok(against(WIDTHS.map(w => w * 1.3)).regions.length > 0);
assert.equal(against(WIDTHS.map(w => w * 1.15), {}, 0.25).regions.length, 0);

// a rail: it comes up once
{
    const rail = of([], {});
    assert.equal(rail.times.length, 0);
    const up = of([100000]);
    assert.equal(up.times.length, 1);
    const late = compare(shape(record([1], { low: 3.3 }), RATE, SCALE), of([], {}), 0.1);
    assert.equal(late.high, true);
}

// a line that runs all the time, met in the middle of its round
{
    const round = [20, 20, 40, 20, 100, 40, 60, 20];
    const many = Array.from({ length: 40 }, () => round).flat();
    const a = of(many, { lead: 0, seconds: 0.01 });
    const b = of(many.slice(3), { lead: 0, seconds: 0.01 }, a);
    assert.equal(a.quiet, false);
    const d = compare(a, b, 0.1);
    assert.equal(d.regions.length, 0, JSON.stringify(d.regions.slice(0, 3)));
}

// a first pulse cut differently moves all that follows: that alone is told, not the pulse the record's end cuts off
{
    const widths = [...WIDTHS, ...WIDTHS, ...WIDTHS]; // longer than the record
    const cut = w => shape(record(w, { seconds: 0.05 }), RATE, SCALE);
    const d = compare(cut(widths), cut([widths[0] + 60, ...widths.slice(1)]), 0.1);
    assert.equal(d.regions.length, 1, JSON.stringify(d.regions));
    assert.ok(d.regions[0].refFrom === 0);
    assert.equal(d.tailRef, 0);
    assert.equal(d.tailLive, 0);
}

// taking a record: quiet first, then from the first change on
{
    const r = new Recorder(RATE, 0.1, 15);
    const signal = record([50, 50, 50], { lead: 300000, seconds: 0.5 });
    for (let at = 0; at < signal.length; at += 1024) r.feed(signal.subarray(at, at + 1024));
    assert.equal(r.state, "done");
    const s = shape(r.taken(), RATE, SCALE);
    assert.equal(s.times.length, 3);
    assert.ok(s.quiet);
    assert.ok(Math.abs(s.seconds - 0.1) < 0.001, String(s.seconds));
}
// nothing changes: it keeps waiting, and what it holds is the level
{
    const r = new Recorder(RATE, 0.1, 15);
    r.feed(record([], { seconds: 1, rest: 1 }));
    assert.equal(r.state, "armed");
    const s = shape(r.taken(), RATE, SCALE);
    assert.equal(s.times.length, 0);
    assert.ok(Math.abs(s.high - 3.3) < 0.05 && Math.abs(s.low - 3.3) < 0.05);
}
// a line that is never quiet is taken at once
{
    const r = new Recorder(RATE, 0.3, 15);
    r.feed(record(Array(2000).fill(100), { lead: 0, seconds: 0.4 }));
    assert.equal(r.state, "done");
}

// lost samples keep their place in time
{
    const r = new Recorder(RATE, 0.1, 15);
    const signal = record(Array(1000).fill(100), { lead: 200000, seconds: 0.4 });
    r.feed(signal.subarray(0, 110000));
    r.hole(5000);
    r.feed(signal.subarray(115000));
    assert.equal(r.state, "done");
    assert.equal(r.lost, true);
    const s = shape(r.taken(), RATE, SCALE);
    assert.ok(Math.abs(s.seconds - 0.1) < 0.001, String(s.seconds));
}

console.log("compare: ok");
