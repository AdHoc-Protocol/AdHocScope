// The decoders against signals made here: `node client-web/test/decode.test.mjs` ( Node 23 or newer reads the .ts ).

import assert from "node:assert/strict";
import { uart, oneWire, nec, messages, piece } from "../page/decode.ts";

/** A line made of levels and their durations in seconds, sampled every `dt`, with a little noise. */
function line(parts, dt, high = 3.3) {
    const out = [];
    let t = 0, end = 0, seed = 1;
    for (const [level, seconds] of parts) {
        end += seconds;
        for (; t < end; t += dt) {
            seed = (seed * 75) % 65537;
            out.push((level ? high : 0) + (seed / 65537 - 0.5) * 0.2);
        }
    }
    return Float64Array.from(out);
}

function uartLine(bytes, baud, parity = "none") {
    const bit = 1 / baud, parts = [[1, 4 * bit]];
    for (const b of bytes) {
        let ones = 0;
        parts.push([0, bit]);
        for (let i = 0; i < 8; i++) { const v = b >> i & 1; ones += v; parts.push([v, bit]); }
        if (parity !== "none") parts.push([(ones + (parity === "odd" ? 1 : 0)) & 1, bit]);
        parts.push([1, bit], [1, 2 * bit]);
    }
    return parts;
}

let passed = 0;
const test = (name, f) => { f(); passed++; console.log("ok  " + name); };

const text = [...Buffer.from("Hello, DSO!")];

for (const baud of [1200, 9600, 115200]) test(`UART ${baud}, the rate found by itself`, () => {
    for (const perBit of [4.3, 7, 20]) {
        const dt = 1 / baud / perBit;
        const r = uart(line(uartLine(text, baud), dt), dt, { baud: 0, parity: "none", invert: false });
        assert.equal(r.baud, baud);
        assert.deepEqual(r.words.map(w => w.byte), text, `${perBit} samples a bit`);
        assert.ok(r.words.every(w => !w.bad));
    }
});

test("UART with even parity, a wrong one is told", () => {
    const dt = 1 / 9600 / 8;
    const good = uart(line(uartLine([0x55, 0x00, 0xFF], 9600, "even"), dt), dt, { baud: 9600, parity: "even", invert: false });
    assert.deepEqual(good.words.map(w => w.byte), [0x55, 0x00, 0xFF]);
    assert.ok(good.words.every(w => !w.bad));
    const wrong = uart(line(uartLine([0x55], 9600, "even"), dt), dt, { baud: 9600, parity: "odd", invert: false });
    assert.ok(wrong.words[0].bad);
});

test("UART: a capture that starts within a byte is read by what was seen before", () => {
    const dt = 1 / 9600 / 8, bit = 1 / 9600, o = { baud: 9600, parity: "none", invert: false };
    const message = [...Buffer.from("AdHoc")], parts = [[1, 20 * bit]];
    for (let turn = 0; turn < 3; turn++) {
        for (const b of message) { parts.push([0, bit]); for (let i = 0; i < 8; i++) parts.push([b >> i & 1, bit]); parts.push([1, bit]); }
        parts.push([1, 14 * bit]);
    }
    const full = line(parts, dt), whole = uart(full, dt, o);
    assert.deepEqual(whole.words.map(w => w.byte), [...message, ...message, ...message]);
    for (const skip of [3.5, 12, 27, 41]) { // bits into the first message
        const off = Math.round((20 + skip) * 8), cut = full.subarray(off);
        const known = whole.words.map(w => ({ at: w.from - off, byte: w.byte }));
        const seen = uart(cut, dt, o, known).words;
        const there = whole.words.filter(w => w.from - off > -9.4 * 8);
        assert.deepEqual(seen.map(w => w.byte), there.map(w => w.byte), `${skip} bits in`);
        assert.ok(seen.every(w => !w.bad));
    }
});

test("UART without a pause between the bytes, caught from the middle of one", () => {
    const dt = 1 / 9600 / 25, bit = 1 / 9600, o = { baud: 9600, parity: "none", invert: false };
    const message = [...Buffer.from("T=23.5C\x00\x10 H=41%\r\nOK")], parts = [];
    for (const b of message) { parts.push([0, bit]); for (let i = 0; i < 8; i++) parts.push([b >> i & 1, bit]); parts.push([1, bit * 1.75]); }
    const full = line(parts, dt);
    for (const skip of [3.3, 5.6, 14.2, 27.9]) {
        const seen = uart(full.subarray(Math.round(skip * 25)), dt, o).words;
        assert.ok(seen.every(w => !w.bad), `${skip} bits in`);
        const tail = message.slice(message.length - seen.length);
        assert.deepEqual(seen.map(w => w.byte), tail, `${skip} bits in`);
        assert.ok(seen.length >= message.length - 4);
    }
});

test("a repeating message without pauses: the start whose stop bits are never short", () => {
    const dt = 1 / 9600 / 25, bit = 1 / 9600, o = { baud: 9600, parity: "none", invert: false };
    const message = [...Buffer.from("C H=41")], parts = [];
    for (let turn = 0; turn < 6; turn++)
        for (const b of message) { parts.push([0, bit]); for (let i = 0; i < 8; i++) parts.push([b >> i & 1, bit]); parts.push([1, bit * 1.66]); }
    const full = line(parts, dt), all = Array(6).fill(message).flat();
    for (let skip = 0.5; skip < 64; skip += 1.3) {
        const seen = uart(full.subarray(Math.round(skip * 25)), dt, o).words.map(w => w.byte);
        assert.deepEqual(seen, all.slice(all.length - seen.length), `${skip.toFixed(1)} bits in`);
    }
});

test("bytes that read without an error from within one too: at most the first two are lost", () => {
    const dt = 1 / 9600 / 25, bit = 1 / 9600, o = { baud: 9600, parity: "none", invert: false };
    for (const message of [[...Buffer.from(" timeo")], [0xA5, 0x5A, 0xFF, 0x00, 0x41, 0x64]]) {
        const parts = [];
        for (let turn = 0; turn < 6; turn++)
            for (const b of message) { parts.push([0, bit]); for (let i = 0; i < 8; i++) parts.push([b >> i & 1, bit]); parts.push([1, bit * 1.66]); }
        const full = line(parts, dt), all = Array(6).fill(message).flat();
        for (let skip = 0.2; skip < 64; skip += 0.4) {
            const seen = uart(full.subarray(Math.round(skip * 25)), dt, o).words.map(w => w.byte);
            assert.ok(seen.length >= all.length - 8);
            assert.deepEqual(seen.slice(2), all.slice(all.length - seen.length + 2), `${message} ${skip.toFixed(1)} bits in`);
        }
    }
});

test("UART inverted", () => {
    const dt = 1 / 9600 / 8;
    const flipped = uartLine([0xA5, 0x3C], 9600).map(([v, s]) => [1 - v, s]);
    assert.deepEqual(uart(line(flipped, dt), dt, { baud: 9600, parity: "none", invert: true }).words.map(w => w.byte), [0xA5, 0x3C]);
});

test("UART: a flat line and too slow a time base say so", () => {
    assert.equal(uart(new Float64Array(100), 1e-4, { baud: 0, parity: "none", invert: false }).note, "no signal");
    assert.equal(uart(line(uartLine([0x55], 9600), 1 / 9600 / 2), 1 / 9600 / 2, { baud: 9600, parity: "none", invert: false }).note, "too slow a time base");
});

test("1-Wire: reset, presence, two bytes", () => {
    const us = 1e-6, slot = bit => bit ? [[0, 6 * us], [1, 64 * us]] : [[0, 60 * us], [1, 10 * us]];
    const parts = [[1, 20 * us], [0, 500 * us], [1, 30 * us], [0, 110 * us], [1, 370 * us]];
    for (const b of [0xCC, 0x44]) for (let i = 0; i < 8; i++) parts.push(...slot(b >> i & 1));
    parts.push([1, 50 * us]);
    const r = oneWire(line(parts, 2 * us), 2 * us);
    assert.deepEqual(r.words.map(w => w.text), ["RESET", "presence", "CC", "44"]);
});

test("NEC: an address, a command and a repeat", () => {
    const mark = 562e-6, one = 1687e-6, parts = [[1, 2e-3], [0, 9e-3], [1, 4.5e-3]];
    for (const b of [0x04, 0xFB, 0x08, 0xF7]) for (let i = 0; i < 8; i++) parts.push([0, mark], [1, b >> i & 1 ? one : mark]);
    parts.push([0, mark], [1, 20e-3], [0, 9e-3], [1, 2.25e-3], [0, mark], [1, 2e-3]);
    const r = nec(line(parts, 50e-6), 50e-6);
    assert.deepEqual(r.words.map(w => w.text), ["addr 04 cmd 08", "repeat"]);
});

test("NEC: a capture that begins within a frame, with little quiet before the next, and an inverted line", () => {
    const mark = 562e-6, one = 1687e-6, frame = [[0, 9e-3], [1, 4.5e-3]];
    for (const b of [0x04, 0xFB, 0x08, 0xF7]) for (let i = 0; i < 8; i++) frame.push([0, mark], [1, b >> i & 1 ? one : mark]);
    frame.push([0, mark]);
    const cut = [[0, mark], [1, 3e-3], ...frame, [1, 1e-3]];
    assert.deepEqual(nec(line(cut, 50e-6), 50e-6).words.map(w => w.text), ["addr 04 cmd 08"]);
    const short = [[1, 1e-3], ...frame, [1, 1e-3]];
    assert.deepEqual(nec(line(short, 50e-6), 50e-6).words.map(w => w.text), ["addr 04 cmd 08"]);
    assert.deepEqual(nec(line(short.map(([level, s]) => [1 - level, s]), 50e-6), 50e-6).words.map(w => w.text), ["addr 04 cmd 08"]);
});

test("only whole messages of a capture go to the log", () => {
    // 10 samples a bit; bytes of 100 samples: a cut one, a whole message of two, one of one, and one still going on
    const word = (from, byte) => ({ from, to: from + 100, byte, text: "" });
    const words = [word(20, 1), word(120, 2), word(400, 0x41), word(510, 0x42), word(800, 0x43), word(1100, 0x44)];
    assert.deepEqual(messages(words, 10, 1250).map(m => m.map(w => w.byte)), [[0x41, 0x42], [0x43]]);
    assert.deepEqual(messages(words, 10, 1600).map(m => m.length), [2, 1, 1]);
    // the first is whole when a long quiet ended just before it
    assert.equal(messages(words, 10, 1250, 20).length, 3);
});

test("a line that sends without pauses has no whole message: a piece of what a capture shows goes to the log", () => {
    const dt = 1 / 9600 / 8, bit = 1 / 9600, o = { baud: 9600, parity: "none", invert: false }, parts = [];
    for (let i = 0; i < 40; i++) { parts.push([0, bit]); for (let k = 0; k < 8; k++) parts.push([0x55 >> k & 1, bit]); parts.push([1, bit]); }
    const full = line(parts, dt), r = uart(full, dt, o), whole = messages(r.words, bit / dt, full.length, r.step);
    assert.equal(whole.length, 0);
    const cut = piece(r.words, whole, r.step);
    assert.equal(cut.length, r.words.length - 2);
    assert.ok(cut.every(w => w.byte === 0x55));
    // a line that pauses gives its whole messages and no piece
    const paused = line([...uartLine([0x41], 9600), [1, 40 * bit], ...uartLine([0x42], 9600), [1, 40 * bit]], dt);
    const p = uart(paused, dt, o), told = messages(p.words, bit / dt, paused.length, p.step);
    assert.ok(told.length > 0);
    assert.equal(piece(p.words, told, p.step).length, 0);
});

console.log(`${passed} passed`);
