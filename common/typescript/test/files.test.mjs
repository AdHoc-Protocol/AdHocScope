// The common data file: what is written is read back, and a file that can not be read is refused with the reason. The
// generated code must be there ( common/typescript/protocol/Viewer ): `node common/typescript/test/files.test.mjs`,
// esbuild from node_modules or from ESBUILD=<folder of the package>.

import assert from "node:assert/strict";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const root = path.dirname(fileURLToPath(import.meta.url));
const esbuild = await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib/main.js")).href : "esbuild");
const built = await esbuild.build({
    stdin: {
        contents: `export * from "./core/files"; export { default as Viewer } from "./protocol/Viewer/gen/Viewer";`,
        resolveDir: path.join(root, ".."), loader: "ts",
    },
    bundle: true, platform: "node", format: "esm", write: false, logLevel: "warning",
});
const { writeFile, readFile, samplesOf, Refusal, Viewer } =
    await import("data:text/javascript;base64," + Buffer.from(built.outputFiles[0].text).toString("base64"));

const signature = Object.assign(new Viewer.Signature(), { instrument: "FNIRSI DSO-510", viewer: "AdHocScope DSO-510", firmware: "1.2.3" });

const spec = Object.assign(new Viewer.ChannelSpec(), { name: "CH1", uv_per_div: undefined });
spec.uv_per_div_new(2).array().set([10000, 20000]);
const passport = Object.assign(new Viewer.Passport(), { serial: "0001" });
passport.channels_new(1)[0] = spec;

// two converters interleaved on one input, 10 mV in 25 codes, 0 V at the code 128, sixteenths of a code on top
const slot = delay => Object.assign(new Viewer.Slot(), { channel: 0, nv_per_code: 400_000, zero_q8: 128 * 256, probe_tenths: 10, delay });
const block = Object.assign(new Viewer.Block(), { tick_hz: 48_000_000, period: 2, start: -4, format: Viewer.SampleFormat.U8, divisor: 1 });
block.slots_new(2);
block.slots[0] = slot(0);
block.slots[1] = slot(1);
block.codes_new(8).array().set([128, 153, 103, 128, 228, 28, 129, 127]);
block.sixteenths_new(8);
for (let i = 0; i < 8; i++) block.sixteenthsˏ(i, 0); // a new list holds the lowest value, -8, not 0
block.sixteenthsˏ(0, -8);
block.sixteenthsˏ(1, 4);
const capture = Object.assign(new Viewer.Capture(), { record: 7, triggered: true });
capture.blocks_new(1)[0] = block;

const note = Object.assign(new Viewer.Note(), { by: "ai", text: "look here", unix_ms: 1, from_s: 0.5 });
const bytes = writeFile({ signature, passport, items: [{ time: 1_700_000_000_000 }, { capture }, { note }, { lost: 5, first: 100 }] });

const file = readFile(bytes);
assert.equal(file.signature.instrument, "FNIRSI DSO-510");
assert.equal(file.signature.format, Viewer.FORMAT);
assert.equal(file.passport.channels[0].name, "CH1");
assert.deepEqual([...file.passport.channels[0].uv_per_div.array()].slice(0, 2), [10000, 20000]);
assert.deepEqual(file.items.map(i => Object.keys(i)[0]), ["time", "capture", "note", "lost"]);
assert.equal(file.items[0].time, 1_700_000_000_000);
assert.equal(file.items[2].note.text, "look here");
assert.equal(file.items[3].first, 100);

const read = file.items[1].capture;
assert.equal(read.record, 7);
assert.equal(read.triggered, true);
const first = samplesOf(read.blocks[0], 0), second = samplesOf(read.blocks[0], 1);
const near = (a, b) => assert.ok(Math.abs(a - b) < 1e-7, `${a} is not ${b}`);
assert.equal(first.volts, true);
near(first.values[0], -0.5 * 0.0004);          // 128 - 8/16
near(second.values[0], 25.25 * 0.0004);        // 153 + 4/16
near(first.values[1], -25 * 0.0004);
near(first.seconds[0], -4 / 48e6);
near(second.seconds[1], -1 / 48e6);            // start + period + delay
console.log(`read back: ${bytes.length} bytes`);

/** The reason the bytes are refused with. */
const refused = bytes => {
    try { readFile(bytes); } catch (e) { assert.ok(e instanceof Refusal, String(e)); return e.message; }
    assert.fail("read");
};
const notOurs = /^This is not a data file of AdHocScope/;
const noise = (length, seed) => Uint8Array.from({ length }, () => (seed = Math.imul(seed, 1103515245) + 12345 >>> 0) >>> 24);
console.error = () => { };   // the library prints what it refuses
for (const foreign of [new Uint8Array(0), new Uint8Array(64).fill(255), new TextEncoder().encode("a plain text file, not data at all"),
    ...Array.from({ length: 200 }, (_, i) => noise(16 + i * 7, i + 1))])
    assert.match(refused(foreign), notOurs);

// the same file as a viewer of another format sees it: FORMAT stands in the bytes of the Signature behind MAGIC
const magic = bytes.findIndex((_, i) => String.fromCharCode(...bytes.subarray(i, i + 4)) === "AHSC");
assert.ok(magic >= 0);
const newer = bytes.slice();
newer[magic + 4] = Viewer.FORMAT + 1;
assert.match(refused(newer), /written by FNIRSI DSO-510 \( firmware 1\.2\.3 \) in the data format 2.*newer than the viewer.*AdHocScope DSO-510/);

let cut = 0;
for (let length = magic + 40; length < bytes.length; length += 3)
    try { readFile(bytes.subarray(0, length)); } catch (e) { assert.ok(e instanceof Refusal, String(e)); cut++; }
assert.match(refused(Uint8Array.from([...bytes, ...new Uint8Array(64).fill(42)])), /written by FNIRSI DSO-510.*damaged/);
assert.equal(readFile(bytes).items.length, 4, "the reader works after what it refused");
console.log(`refused: foreign files, a newer format, a damaged one, ${cut} cut ones`);
