// Catching words off a sample stream: `node client-web/test/catch.test.mjs` ( Node 23 or newer reads the .ts ).

import assert from "node:assert/strict";
import { Catcher, Listener } from "../page/catch.ts";
import { edges, findBaud, uart } from "../page/decode.ts";

const BIT = 10; // samples: 9600 Bd in a stream of 96 kS/s
const dt = 1 / 9600 / BIT;

/** Codes of a line: `idle` when quiet, `one` and `zero` for the bits, with a little noise. */
function make(idle, one, zero) {
    const out = [];
    let seed = 1;
    const hold = (level, bits) => {
        for (let i = 0; i < bits * BIT; i++) { seed = (seed * 75) % 65537; out.push(level + (seed % 3) - 1); }
    };
    return {
        out,
        quiet: bits => hold(idle, bits),
        word(text) {
            for (const b of Buffer.from(text, "latin1")) {
                hold(zero, 1);
                for (let i = 0; i < 8; i++) hold(b >> i & 1 ? one : zero, 1);
                hold(one, 1);
            }
        },
    };
}

/** Feeds the samples in uneven pieces, as packs of a stream come. */
function catchAll(samples, max = 100000) {
    const words = [];
    const catcher = new Catcher(15, 10 * BIT, 2 * BIT, max, caught => words.push(caught));
    for (let at = 0, n = 1; at < samples.length; at += n, n = n * 7 % 1013 + 1) catcher.feed(samples.slice(at, at + n));
    return words;
}

const read = word => uart(Float64Array.from(word.codes, c => (c - 53) * 0.02), dt, { baud: 9600, parity: "none", invert: false })
    .words.map(w => String.fromCharCode(w.byte)).join("");

let passed = 0;
const test = (name, f) => { f(); passed++; console.log("ok  " + name); };

for (const [name, levels] of [["a high bit at the idle level", [200, 200, 53]], ["a high bit below the idle level", [203, 171, 53]]])
    test(`every word from its first bit, ${name}`, () => {
        const line = make(...levels);
        line.quiet(30);
        for (const text of ["AdHoc", "Hello, DSO!", "U"]) { line.word(text); line.quiet(14); }
        const words = catchAll(line.out);
        assert.deepEqual(words.map(read), ["AdHoc", "Hello, DSO!", "U"]);
        for (const word of words) {
            assert.equal(word.cut, false);
            assert.equal(word.start, 2 * BIT);
            assert.ok(Math.abs(word.codes[word.start] - levels[2]) <= 1, "starts at the start bit");
        }
    });

test("bytes of ones at the end, and words as close as the quiet time", () => {
    const line = make(200, 200, 53);
    line.quiet(30);
    for (const text of ["a\xff\xff", "\xff\x00", "end"]) { line.word(Buffer.from(text, "latin1").toString("latin1")); line.quiet(10); }
    const words = catchAll(line.out);
    assert.deepEqual(words.map(read), ["a\xff\xff", "\xff\x00", "end"]);
});

test("a sender switched on after the catching began: its first word is whole", () => {
    const line = make(200, 200, 53);
    line.out.push(...Array(30 * BIT).fill(53)); // the line of a device that is off
    line.quiet(30);
    line.word("first");
    line.quiet(20);
    assert.deepEqual(catchAll(line.out).map(read).filter(Boolean), ["first"]);
});

test("a stream that begins within a word waits for the next one", () => {
    const line = make(200, 200, 53);
    line.quiet(30);
    line.word("AdHoc");
    line.quiet(20);
    line.word("next");
    line.quiet(20);
    const words = catchAll(line.out.slice(30 * BIT + 17 * BIT));
    assert.deepEqual(words.map(read), ["next"]);
});

test("a word longer than the limit is cut and told so", () => {
    const line = make(200, 200, 53);
    line.quiet(30);
    line.word("x".repeat(50));
    line.quiet(20);
    line.word("ok");
    line.quiet(20);
    const words = catchAll(line.out, 2000);
    assert.equal(words[0].cut, true);
    assert.equal(read(words.at(-1)), "ok");
});

test("lost samples end the word, the next one is whole", () => {
    const line = make(200, 200, 53);
    line.quiet(30);
    line.word("AdHoc");
    const words = [];
    const catcher = new Catcher(15, 10 * BIT, 2 * BIT, 100000, caught => words.push(caught));
    catcher.feed(line.out);
    catcher.break();
    const after = make(200, 200, 53);
    after.quiet(30);
    after.word("ok");
    after.quiet(20);
    catcher.feed(after.out);
    assert.deepEqual(words.map(w => w.cut), [true, false]);
    assert.equal(read(words[1]), "ok");
});

for (const [name, repeat] of [["sent once", 1], ["sent again and again", 40]])
    test(`with the speed unknown the first word is whole, ${name}`, () => {
        const line = make(200, 200, 53), words = [];
        line.quiet(200);
        for (let i = 0; i < repeat; i++) { line.word("AdHoc"); line.quiet(14); }
        line.quiet(700); // the measuring of a single word waits for the line to fall quiet
        const listener = new Listener(15, 9600 * BIT, 0, codes => { const l = edges(codes, 15); return l ? findBaud(l, dt) : 0; }, caught => words.push(caught));
        for (let at = 0; at < line.out.length; at += 700) listener.feed(Float32Array.from(line.out.slice(at, at + 700)));
        assert.equal(listener.baud, 9600);
        assert.deepEqual(words.map(read), Array(repeat).fill("AdHoc"));
    });

test("a line that does not pause comes in pieces, every byte once", () => {
    const text = Array.from({ length: 40 }, (_, i) => `#${i} T=23.5C \x00 OK\r\n`).join("");
    for (const before of [30, 0]) { // switched on after a quiet, or caught while it talks
        const line = make(200, 200, 53);
        if (before) line.quiet(before);
        line.word(text);
        line.quiet(30);
        let got = "", pieces = 0;
        const catcher = new Catcher(15, 12 * BIT, 2 * BIT, 1000, caught => {
            pieces++;
            const words = uart(Float64Array.from(caught.codes, c => (c - 53) * 0.02), dt, { baud: 9600, parity: "none", invert: false }).words;
            got += words.map(w => String.fromCharCode(w.byte)).join("");
            return words.length ? Math.floor(words.at(-1).to - BIT / 2) : caught.codes.length;
        });
        const from = before ? 0 : 137; // within a byte
        for (let at = from, n = 1; at < line.out.length; at += n, n = n * 7 % 1013 + 1) catcher.feed(line.out.slice(at, at + n));
        assert.ok(pieces > 10, `${pieces}`);
        assert.ok(text.endsWith(got), `before ${before}: ${JSON.stringify(got.slice(0, 40))}`);
        assert.ok(got.length >= text.length - 3, `${got.length} of ${text.length}`);
    }
});

console.log(`${passed} passed`);
