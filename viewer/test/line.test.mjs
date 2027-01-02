// The check of a UART line on made up traces: `node client-web/test/line.test.mjs` ( Node 23 or newer reads the .ts ).

import assert from "node:assert/strict";
import { checkLine, settle } from "../page/line.ts";

const dt = 1 / 240000; // the samples of a capture at 500 us/div

/** A line sending `text`: idle for 20 bits, the bytes back to back, idle again. */
function make(text, { baud = 9600, low = 0.02, high = 3.3, idle = high, parity = "none", tau = 0, noise = 0.02, invert = false } = {}) {
    const bits = Array(20).fill("i");
    for (const b of Buffer.from(text, "latin1")) {
        bits.push(0);
        let ones = 0;
        for (let i = 0; i < 8; i++) { bits.push(b >> i & 1); ones += b >> i & 1; }
        if (parity !== "none") bits.push((ones + (parity === "odd" ? 1 : 0)) & 1);
        bits.push(1);
    }
    bits.push(...Array(20).fill("i"));
    const out = [];
    let seed = 1, v = idle;
    for (let i = 0; ; i++) {
        const bit = bits[Math.floor(i * dt * baud)];
        if (bit === undefined) return out;
        const to = bit === "i" ? idle : bit ? high : low;
        v = tau ? v + (to - v) * (1 - Math.exp(-dt * baud / tau)) : to;
        seed = (seed * 75) % 65537;
        out.push((invert ? -1 : 1) * v + (seed / 65537 - 0.5) * noise);
    }
}

const check = (trace, options = {}) => checkLine(trace, dt, { ac: false, clipped: false, ...options });
const faults = r => r.findings.map(f => f.fault);

let passed = 0;
const test = (name, f) => { f(); passed++; console.log("ok  " + name); };

test("a healthy 3.3 V line has nothing to tell", () => {
    const r = check(make("Hello, DSO!"));
    assert.deepEqual(faults(r), []);
    assert.equal(r.standard, 9600);
    assert.ok(Math.abs(r.off) < 0.005, `off ${r.off}`);
    assert.equal(r.format, "8N1");
    assert.equal(r.bytes, 11);
    assert.equal(r.errors, 0);
    assert.ok(Math.abs(r.high - 3.3) < 0.05 && Math.abs(r.low) < 0.05 && Math.abs(r.rest - 3.3) < 0.05);
});

test("a sender 3.5 % fast is told with its true speed", () => {
    const r = check(make("Hello, DSO!", { baud: 9600 * 1.035 }));
    assert.ok(Math.abs(r.off - 0.035) < 0.005, `off ${r.off}`);
    assert.ok(faults(r).includes("off-speed"));
});

test("a zero that does not come down", () => {
    assert.ok(faults(check(make("AdHoc", { low: 1.1 }))).includes("low-high"));
});

test("ones weaker than the quiet line", () => {
    const r = check(make("AdHoc", { high: 2.35, idle: 3 }));
    assert.ok(faults(r).includes("two-levels"));
});

test("a slow rising edge of a weak pull-up", () => {
    assert.ok(faults(check(make("AdHoc", { tau: 0.25 }))).includes("slow-rise"));
});

test("even parity is found", () => {
    const r = check(make("Hello, DSO!", { parity: "even" }));
    assert.equal(r.format, "8E1");
    assert.equal(r.errors, 0);
});

test("RS-232 on a TTL probe", () => {
    const r = check(make("AdHoc", { low: -6, high: 6, invert: true, idle: 6 }));
    assert.ok(faults(r).includes("rs232"));
    assert.equal(r.errors, 0);
});

test("a silent line tells where it rests", () => {
    assert.deepEqual(faults(check(Array(4800).fill(3.29))), ["silent-high"]);
    assert.deepEqual(faults(check(Array(4800).fill(0.01))), ["silent-zero"]);
});

test("spikes on the line", () => {
    const trace = make("AdHoc");
    for (const at of [100, 180, 260]) { trace[at] = 0; trace[at + 1] = 0; }
    assert.ok(faults(check(trace)).includes("spikes"));
});

test("the setting comes from the trace and is not shaken by a lucky capture", () => {
    const even = check(make("Hello, DSO!", { parity: "even" })).setting;
    assert.deepEqual(even, { baud: 9600, parity: "even", invert: false });
    // 'U' with its parity bit reads as 8N1 too where that bit is one: what was found stays
    const short = make("a", { parity: "even" });
    assert.deepEqual(settle(short, dt, even, check(short).setting), even);
    // another line: what was found before does not read it, so it gives way
    const plain = make("Hello, DSO!", { baud: 19200 });
    assert.deepEqual(settle(plain, dt, even, check(plain).setting), { baud: 19200, parity: "none", invert: false });
});

test("an inverted line is read as one", () => {
    const ttl = check(make("AdHoc", { low: 3.3, high: 0.02, idle: 0.02 }));
    assert.equal(ttl.setting.invert, true);
    assert.equal(ttl.errors, 0);
});

test("bytes without a pause, any time between them: the speed is measured within them", () => {
    const rate = 240000, bits = [];
    let at = 0;
    const hold = (level, width) => { bits.push([at, level]); at += width; };
    const text = Buffer.from("T=23.5C\x00\x10 H=41%\r\nOK 1042\r\n");
    for (let turn = 0; turn < 2; turn++)
        for (const b of text) { hold(0, 1); for (let i = 0; i < 8; i++) hold(b >> i & 1, 1); hold(1, 1.75); }
    let i = 0;
    const trace = Array.from({ length: Math.floor(at / 9600 * rate) - 30 }, (_, n) => {
        const t = (n + 17) / rate * 9600; // from the middle of a byte
        while (i + 1 < bits.length && bits[i + 1][0] <= t) i++;
        return bits[i][1] ? 3.3 : 0;
    });
    const r = checkLine(trace, 1 / rate, { ac: false, clipped: false });
    assert.ok(Math.abs(r.off) < 0.004, `off ${r.off}`);
    assert.equal(r.format, "8N1");
    assert.equal(r.setting.invert, false);
    assert.equal(r.errors, 0);
});

console.log(`${passed} passed`);
