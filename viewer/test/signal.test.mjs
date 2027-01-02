// What is on the probe, on made up traces: `node client-web/test/signal.test.mjs` ( Node 23 or newer reads the .ts ).

import assert from "node:assert/strict";
import { checkLine } from "../page/line.ts";
import { identify } from "../page/signal.ts";

/** Samples of `f(t)` over `seconds`, `rate` a second, with a little noise. */
function make(f, seconds, rate = 240000, noise = 0.01) {
    let seed = 1;
    return Array.from({ length: Math.round(seconds * rate) }, (_, i) => {
        seed = (seed * 75) % 65537;
        return f(i / rate) + (seed / 65537 - 0.5) * noise;
    });
}

const what = (trace, rate = 240000) => {
    const report = checkLine(trace, 1 / rate, { ac: false, clipped: false });
    return identify(trace, 1 / rate, report, report.setting);
};

const frac = x => x - Math.floor(x);
const pulses = (hz, duty, high = 3.3) => t => frac(t * hz + 0.13) < duty ? high : 0;

/** A UART line at 9600: the text, a pause, the text again. */
const serial = text => {
    const bits = [];
    for (let r = 0; r < 3; r++) {
        for (const b of Buffer.from(text)) { bits.push(0); for (let i = 0; i < 8; i++) bits.push(b >> i & 1); bits.push(1); }
        bits.push(...Array(14).fill(1));
    }
    return { f: t => bits[Math.floor(t * 9600)] === 0 ? 0 : 3.3, seconds: bits.length / 9600 };
};

let passed = 0;
const test = (name, f) => { f(); passed++; console.log("ok  " + name); };

test("a steady rail, and one with ripple", () => {
    assert.equal(what(make(() => 3.3, 0.02)).kind, "steady");
    const rail = what(make(t => 5 + 0.05 * Math.sin(2 * Math.PI * 1000 * t), 0.02));
    assert.equal(rail.kind, "steady");
    assert.ok(Math.abs(rail.hz - 1000) < 20, `ripple ${rail.hz}`);
});

test("a square wave", () => {
    const id = what(make(pulses(1000, 0.5), 0.02));
    assert.equal(id.kind, "square");
    assert.ok(Math.abs(id.hz - 1000) < 2, `${id.hz}`);
});

test("PWM with its duty, steady or changing", () => {
    const id = what(make(pulses(2000, 0.3), 0.01));
    assert.equal(id.kind, "pwm");
    assert.ok(Math.abs(id.duty - 0.3) < 0.01 && id.dutyTo === undefined);
    const fading = what(make(t => frac(t * 2000) < 0.2 + 30 * t ? 3.3 : 0, 0.02));
    assert.equal(fading.kind, "pwm");
    assert.ok(fading.dutyTo > fading.duty + 0.3);
});

test("a servo pulse", () => {
    const id = what(make(pulses(50, 0.075), 0.1, 50000), 50000);
    assert.equal(id.kind, "servo");
    assert.ok(Math.abs(id.pulse - 1.5e-3) < 5e-5, `${id.pulse}`);
});

test("a serial line", () => {
    const { f, seconds } = serial("AdHoc");
    assert.equal(what(make(f, seconds)).kind, "uart");
});

test("a serial line with ones below the quiet level, and one with slow edges", () => {
    const { f, seconds } = serial("AdHoc"), bit = 1 / 9600;
    const weak = t => f(t) === 0 ? 0 : Math.floor(t / bit) % 64 < 50 ? 2.35 : 3.0;
    assert.equal(what(make(weak, seconds)).kind, "uart");
    let v = 3.3, was = 0;
    const slow = t => { v += (f(t) - v) * (1 - Math.exp(-(t - was) / (0.25 * bit))); was = t; return v; };
    assert.equal(what(make(slow, seconds)).kind, "uart");
});

test("an infrared remote", () => {
    const marks = [9e-3, 4.5e-3];
    const value = [0x00, 0xFF, 0x15, 0xEA];
    for (const b of value) for (let i = 0; i < 8; i++) marks.push(562e-6, b >> i & 1 ? 1687e-6 : 562e-6);
    marks.push(562e-6);
    const id = what(make(t => {
        let at = 2e-3;
        for (let i = 0; i < marks.length; i++) {
            if (t < at) return 3.3;
            at += marks[i];
            if (t < at) return i % 2 ? 3.3 : 0;
        }
        return 3.3;
    }, 0.08, 50000), 50000);
    assert.equal(id.kind, "nec");
});

test("a 1-Wire exchange", () => {
    const lows = [[50e-6, 480e-6], [560e-6, 120e-6]];
    for (let i = 0, at = 1100e-6; i < 8; i++, at += 70e-6) lows.push([at, 0xCC >> i & 1 ? 6e-6 : 60e-6]);
    const id = what(make(t => lows.some(([at, long]) => t >= at && t < at + long) ? 0 : 3.3, 2e-3, 1e6), 1e6);
    assert.equal(id.kind, "onewire");
});

for (const [kind, f] of [
    ["sine", t => 1.5 + Math.sin(2 * Math.PI * 1000 * t)],
    ["triangle", t => 2 * Math.abs(2 * frac(t * 1000) - 1)],
    ["sawtooth", t => 2 * frac(t * 1000)],
]) test(`a ${kind} wave`, () => {
    const id = what(make(f, 0.02));
    assert.equal(id.kind, kind);
    assert.ok(Math.abs(id.hz - 1000) < 2, `${id.hz}`);
});

test("a serial line that does not pause, zero bytes in it, is not a 1-Wire bus", () => {
    const bits = [];
    for (const b of Buffer.from("ERR 7\x00\x00 timeout\r\n\x02\x10\xA5\x5A\xFF\x00AdHoc DSO510\r\n", "latin1")) {
        bits.push(0);
        for (let i = 0; i < 8; i++) bits.push(b >> i & 1);
        bits.push(1);
    }
    for (const skip of [0, 3.4, 26.5, 71]) {
        const id = what(make(t => bits[Math.floor(t * 9600 + skip)] === 0 ? 0 : 3.3, (bits.length - skip - 1) / 9600));
        assert.equal(id.kind, "uart", `${skip} bits in: ${id.kind}`);
    }
});

console.log(`${passed} passed`);
