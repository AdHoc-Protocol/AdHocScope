// The data files of the screen, filled by the driver of the STM32G431 - captures, parts of the sample stream, the table
// of the long recorder - written in the common format and read back. The generated code must be there
// ( common/typescript/protocol/Viewer ): `node test/files.test.mjs` in viewer/, esbuild from node_modules or from
// ESBUILD=<folder of the package>.

import assert from "node:assert/strict";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const root = path.dirname(fileURLToPath(import.meta.url));
const esbuild = await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib/main.js")).href : "esbuild");
const built = await esbuild.build({
    stdin: {
        contents: `export * from "./files.ts"; export * from "./panel.ts";
            export { driver } from "./drivers/g4/index.ts";
            export { G4, Viewer, Room, decodeCalibration, decodeFrame, decodeSamples, listOf16, items16 } from "./drivers/g4/scope.ts";
            export { topRate, MEMORY } from "./drivers/g4/chip431.ts";
            export { writeFile, readFile as readData, samplesOf } from "../../common/typescript/core/files.ts";`,
        resolveDir: path.join(root, "../core"), loader: "ts",
    },
    bundle: true, platform: "node", format: "esm", write: false, logLevel: "warning",
});
const page = await import("data:text/javascript;base64," + Buffer.from(built.outputFiles[0].text).toString("base64"));
const {
    writeFrames, writeStream, writeLog, readFile, channelsOf, driver, useProfile, defaults, G4, Viewer,
    Room, decodeCalibration, decodeFrame, decodeSamples, topRate, listOf16, items16, writeFile, readData, Refusal, samplesOf,
    MEMORY, INPUTS,
} = page;

const near = (got, want, by, what) => {
    assert.equal(got.length, want.length, `${what}: ${got.length} values, not ${want.length}`);
    for (let i = 0; i < want.length; i++) assert.ok(Math.abs(got[i] - want[i]) <= by, `${what} ${i}: ${got[i]} ${want[i]}`);
};

// the board as the screen has it; what it would hear from the instrument is told to it here
const board = driver.create(driver.links[0]), profile = board.profile, about = { profile };
useProfile(profile);
const frameOf = tell => {
    let got;
    const off = board.on("frame", f => got = f);
    tell();
    off();
    return got;
};

const raw = new G4.Calibration();
raw.uv_per_code_new()[0] = 805.5;
raw.zero_code_new().set([3, -7]);
raw.converter_offset_new().set([2, -3, 0, 0, 0]);
raw.converter_gain_new().set([1.01, 0.99, 1, 1, 1]);
const calibration = decodeCalibration(raw, 3300);
assert.equal(calibration.raw_uv_per_code[0], 805.5);
assert.equal(calibration.raw_uv_per_code[1], 402.75);      // a gain of 2 halves a code
board.scope.onCalibration(raw);

// 12-bit codes, two in three bytes: a sample of the stream, in sixteenths
const bare = { inputs: [0], converter: [0], bits: 12 };
const unpacked = bytes => [...decodeSamples(Uint8Array.from(bytes), bare, undefined).codes].map(v => v / 16);
assert.deepEqual(unpacked([0x23, 0x61, 0x45]), [0x123, 0x456]);
assert.deepEqual(unpacked([0xFF, 0x0F]), [0xFFF]);
// the digital pins: two bytes an instant
assert.deepEqual([...decodeSamples(Uint8Array.from([0x34, 0x12, 0xFF, 0x80]), { inputs: [], logic: 0xFFFF }, undefined).logic], [0x1234, 0x80FF]);

// the two converters in turn on PA0: their blocks come back as instants in their order, each with its own correction
const pack = new G4.Frame();
pack.inputs = 1; pack.tick_hz = 5e6; pack.rate_hz = 5e6; pack.scale = 1; pack.triggered = true;
pack.period_new(1).array()[0] = 1;
pack.first_new(1)[0] = -2;
pack.count_new(1).array()[0] = 6;
pack.lanes_new(1).array()[0] = 2 | 0 << 3 | 1 << 6;          // two ways: blocks 0 and 1
pack.start_new(1).array()[0] = 0;
pack.gain_new(1).array()[0] = 0;
pack.converter_new(2).array().set([0, 1]);
pack.width_new(2).array().set([1, 1]);
pack.values_new(2).array().set([3, 3]);
const blocks = [1000, 1002, 1004, 2001, 2003, 2005];        // ADC1 three, ADC2 three
const bytes = pack.packed_new(10).array();                  // each block from a new byte: 5 bytes each
for (let b = 0; b < 2; b++) {
    const [x, y, z] = blocks.slice(3 * b, 3 * b + 3), at = 5 * b;
    bytes[at] = x; bytes[at + 1] = x >> 8 | y << 4; bytes[at + 2] = y >> 4; bytes[at + 3] = z; bytes[at + 4] = z >> 8;
}
const turns = [...items16(decodeFrame(pack, 1, undefined).ch[0])].map(v => v / 16);
assert.deepEqual(turns, [1000, 2001, 1002, 2003, 1004, 2005]);
// each converter with its own correction: ADC1 reads 2 codes high and 1 % low, ADC2 3 low and 1 % high
const corrected = [...items16(decodeFrame(pack, 1, calibration).ch[0])].map(v => v / 16);
const want = [1000, 2001, 1002, 2003, 1004, 2005].map((v, i) => i & 1 ? (v + 3) * 0.99 : (v - 2) * 1.01);
corrected.forEach((v, i) => assert.ok(Math.abs(v - want[i]) <= 1 / 16, `converter ${i}: ${v} ${want[i]}`));

// arrays of a room are filled again, not made anew
const room = new Room(), one1 = items16(decodeFrame(pack, 1, undefined, room).ch[0]), again = items16(decodeFrame(pack, 1, undefined, room).ch[0]);
assert.equal(one1.buffer, again.buffer);

// the rates: PA0 and PB11 are reached by both converters, a slow channel takes longer, a gain goes through an amplifier
assert.equal(topRate(1 << 0, 0, 0), Math.floor(42.5e6 * 2 / 16));
assert.equal(topRate(1 << 13, 0, 3), Math.floor(85e6 * 2 / 16));
assert.equal(topRate(1 << 2, 0, 0), Math.floor(42.5e6 / 15));              // PA2: ADC1 alone, a fast channel
assert.equal(topRate(1 << 4, 0, 0), Math.floor(42.5e6 / 19));              // PA4: ADC2 alone, a slow one
assert.equal(topRate(1 << 1, 1 << 1, 0), Math.floor(42.5e6 / 19));         // PA1 behind an amplifier
assert.equal(topRate(1 << 2 | 1 << 3, 0, 0), Math.floor(42.5e6 / 30));     // PA2 and PA3 share ADC1
assert.equal(topRate(1 << 2, 0, 0, [1 << 2 | 1 << 4]), Math.floor(42.5e6 * 2 / 16)); // PA4 wired to PA2 brings ADC2

// ------------------------------------------------------------------ captures

// a capture as the board sends it: two inputs of different paces and lines; every input keeps its own samples and times
const sent = new G4.Frame();
sent.inputs = 1 << 1 | 1 << 4; sent.tick_hz = 170e6; sent.rate_hz = 2.833e6; sent.scale = 1; sent.triggered = true;
sent.period_new(2).array().set([60, 120]);
const first = sent.first_new(2); first[0] = -6000; first[1] = -5970;
sent.count_new(2).array().set([200, 100]);
sent.lanes_new(2).array().set([1 | 0 << 3, 1 | 1 << 3]);
sent.start_new(2).array().set([0, 0]);
sent.gain_new(2).array().set([1, 0]);
sent.converter_new(2).array().set([0, 1]);
sent.width_new(2).array().set([1, 1]);
sent.values_new(2).array().set([200, 100]);
const fine = sent.fine_new(300).array();
for (let i = 0; i < 300; i++) fine[i] = 100 + i * 7;
sent.logic_pins = 0x0203; sent.logic_period = 30; sent.logic_first = -6000;
const port = sent.logic_new(400).array();
for (let i = 0; i < 400; i++) port[i] = (i & 3) | (i >> 3 & 1) << 9;
const captured = frameOf(() => board.scope.onFrame(sent, 7));

const settings = defaults();
settings.inputs = 1 << 1 | 1 << 4; settings.lines = 0x0203;
settings.channel[4].probe = 1;                               // ×10
const written = writeFrames([captured], about, settings);
const read = readFile(written, profile);
assert.equal(read.frames.length, 1);
const [back] = read.frames;
assert.deepEqual([back.capture().record, back.inputs, back.triggered, back.lines], [7, 1 << 1 | 1 << 4, true, 0x0203]);
assert.ok(Math.abs(back.rate_hz - captured.rate_hz) < 1, "rate");
assert.equal(back.triggerIndex, captured.triggerIndex);
const ownOf = f => f.capture().blocks.map(b => [channelsOf(profile)[b.slots[0].channel], Number(b.start), b.period,
    [...new Uint16Array(b.codes.array().slice(0, b.codes.size).buffer)]]);
assert.deepEqual(ownOf(back), decodeFrame(sent, 7, calibration).taken().own.map(o => [o.input, o.first, o.period, [...o.codes]]));
near(back.volts[1], captured.volts[1], 1e-5, "PA1");
near(back.volts[4], captured.volts[4], captured.step[4] / 32 + 1e-5, "PA4"); // between its samples: to a sixteenth of a code
near(back.logic, captured.logic, 0, "lines");
assert.equal(read.probe[4], 10);
assert.equal(read.probe[1], 1);
// what a code means is in the file: volts and the code of 0 V of each input
assert.ok(Math.abs(back.step[1] * 1e6 - calibration.raw_uv_per_code[1 * 8 + 1]) < 0.01, "a code of PA1 at its gain");
assert.equal(back.capture().blocks[0].slots[0].zero_q8 / 256, -7);

// the same file, as the common reader takes it: settings, and the capture with its blocks
const common = readData(written);
assert.deepEqual(common.items.map(i => Object.keys(i)[0]), ["horizontal", "channel", "channel", "trigger", "capture"]);
assert.equal(common.signature.instrument, "STM32G431");
assert.equal(common.passport.channels.length, 16);
assert.equal(common.passport.channels[1].name, "A1");
assert.equal(common.passport.record_lengths.array()[0], MEMORY);
const capture = common.items[4].capture;
assert.equal(capture.blocks.length, 2);
assert.equal(samplesOf(capture.blocks[0], 0).volts, true);

// Peak: the lowest and the highest of each instant
const uv = input => calibration.raw_uv_per_code[input * 8];
const volts = (codes, input) => Array.from(codes, c => c / 16 * uv(input) * 1e-6);
const extremes = Uint16Array.from({ length: 600 }, (_, i) => i & 1 ? 40000 + i : 1000 + i);
const ch = (...pairs) => { const list = new Array(INPUTS).fill(undefined); for (const [i, a] of pairs) list[i] = listOf16(a); return list; };
const made = { overclock: 0, trigger_offset: 0, zero: new Array(INPUTS).fill(0), ways: 1, range: new Array(INPUTS).fill(0), logic_pins: 0 };
const shown = f => frameOf(() => board.scope.emit("frame", f));
const peaked = shown({ ...made, sequence: 3, rate_hz: 1000, trigger_index: 50, triggered: true, acquire: 2, inputs: 1, ch: ch([0, extremes]) });
const peak = readFile(writeFrames([peaked], about), profile).frames[0];
assert.deepEqual([peak.peak, peak.rate_hz, peak.triggerIndex], [true, 2000, 100]);
near(peak.volts[0], volts(extremes, 0), 1e-5, "peak");

// captures the program has put together ( equivalent time, the demo ): with digital lines, and lines alone
const ch1 = Uint16Array.from({ length: 2900 }, (_, i) => 160 + i * 22), ch2 = Uint16Array.from({ length: 2900 }, (_, i) => 65300 - i * 16);
const lines = Uint16Array.from({ length: 2900 }, (_, i) => i * 21 & 0xFF00 | i & 255);
const one = shown({ ...made, sequence: 8, rate_hz: 85e6, trigger_index: 100, trigger_offset: 0.25, triggered: true, acquire: 0, inputs: 1 << 1 | 1 << 16, ch: ch([1, ch1], [16, ch2]), logic: listOf16(lines), logic_pins: 0xFF });
const two = shown({ ...made, sequence: 9, rate_hz: 6000000, trigger_index: 5, triggered: false, acquire: 0, inputs: 0, ch: ch(), logic: listOf16(lines), logic_pins: 0xFFFF });
const composed = readFile(writeFrames([one, two], about), profile).frames;
assert.equal(composed.length, 2);
const [a, b] = composed;
assert.ok(Math.abs(a.rate_hz - 85e6) < 100, `rate ${a.rate_hz}`);
assert.equal(a.triggerIndex, 100);
const { start, period } = a.capture().blocks[0]; // the trigger between two samples is in the time of the first
assert.ok(Math.abs(-Number(start) / period - a.triggerIndex - 0.25) < 0.01);
near(a.volts[1], volts(ch1, 1), 1e-5, "PA1 composed");
near(a.volts[16], volts(ch2, 16), 1e-5, "PB14 composed");
near(a.logic, lines.map(v => v & 0xFF), 0, "lines composed");
near(b.logic, lines, 0, "lines alone");
assert.deepEqual([b.inputs, b.triggered, b.lines], [0, false, 0xFFFF]);

// ------------------------------------------------------------------ the stream

// what the stream view records ( page/views.ts ): each scale, the pieces as a data file holds them, the holes
let parts = [];
const live = [];
board.on("stream", s => parts.push({ start: s.start(() => 1) }));
board.on("piece", (p, first) => {
    parts.push({ first, codes: p.codes?.slice(), logic: p.logic?.slice() });
    if (p.volts.length) live.push(p.volts.map(v => v.slice()));
});
board.on("lost", (lost, first) => parts.push({ first, lost }));

// more samples than one pack holds, a gap, 8 bits, the digital pins
const scale = { rate_hz: 400000, tick_hz: 400000, acquire: 0, overclock: 0, inputs: [1, 3], logic: 0, range: [0, 1], converter: [0, 1], offset_ticks: [0, 0], bits: 12 };
const codes = Uint16Array.from({ length: 13000 }, (_, i) => 160 + i * 4 & 0xFFF0), high = Uint8Array.from({ length: 1700 }, (_, i) => i & 255);
const digital = { ...scale, inputs: [], logic: 0xFFFF, range: [], converter: [], offset_ticks: [] };
board.scope.emit("stream", scale);
board.scope.emit("samples", { codes }, 0);
board.scope.emit("lost", 33, 6500);
board.scope.emit("stream", { ...scale, bits: 8 });
board.scope.emit("samples", { high }, 6533);
board.scope.emit("stream", digital);
board.scope.emit("samples", { logic: lines }, 7383);
const streamed = writeStream(parts, about);
const stream = readFile(streamed, profile).stream;
const [twelve, eight, pins] = stream.filter(p => p.stream).map(p => p.stream);
assert.deepEqual([twelve.rate_hz, twelve.inputs, twelve.logic, twelve.format, twelve.divisor, twelve.start().slots.map(s => s.delay)],
    [400000, [1, 3], 0, Viewer.SampleFormat.U16, 16, [0, 0]]);
const perCode = [calibration.raw_uv_per_code[1 * 8], calibration.raw_uv_per_code[3 * 8 + 1]];
near(twelve.step.map(v => v * 1e6), perCode, 0.001, "microvolts");
near(twelve.zero, [-7, 0], 0.01, "zero");
assert.deepEqual([eight.format, eight.divisor], [Viewer.SampleFormat.U8, 1]);
near(eight.step.map(v => v * 1e6 / 16), perCode, 0.001, "microvolts of 8 bits"); // the upper byte: 16 codes, from the middle of them
near(eight.zero.map(z => z * 16 + 8), [-7, 0], 0.01, "zero of 8 bits");
const samples = stream.filter(p => p.piece?.volts.length);
assert.ok(samples.length > 1 && samples[0].first === 0 && samples[1].first === samples[0].piece.volts[0].length);
for (const e of [0, 1]) near(samples.flatMap(p => [...p.piece.volts[e]]), live.flatMap(v => [...v[e]]), 1e-5, `stream, place ${e}`);
const held = readData(streamed).items.filter(i => i.stream).flatMap(i => [...i.stream.codes.array().subarray(0, i.stream.codes.size)]);
near(held, [...new Uint8Array(codes.buffer), ...high], 0, "codes of the stream");
assert.deepEqual(stream.find(p => "lost" in p), { first: 6500, lost: 33 });
assert.deepEqual(Uint16Array.from(stream.filter(p => p.piece?.logic).flatMap(p => [...p.piece.logic])), lines);
assert.equal(pins.logic, 0xFFFF);

// ------------------------------------------------------------------ what is refused, and why

const not = e => e instanceof Refusal && e.message.startsWith("This is not a data file of AdHocScope");
assert.throws(() => readFile(new Uint8Array(0), profile), not);
const said = [console.log, console.error, console.warn]; // the generated code prints what it met
console.log = console.error = console.warn = () => { };
for (const foreign of [new Uint8Array(4096).map((_, i) => i * 37 + 11), new Uint8Array(3000).fill(0xFF), new TextEncoder().encode("a text file\n".repeat(40))])
    assert.throws(() => readFile(foreign, profile), not);
[console.log, console.error, console.warn] = said;
// an instrument with inputs of its own
const other = new Viewer.Passport(), spec = new Viewer.ChannelSpec();
spec.name = "CH1";
other.channels_new(1)[0] = spec;
const block = Object.assign(new Viewer.Block(), { tick_hz: 1000, period: 1, start: 0, format: Viewer.SampleFormat.U8, divisor: 1 });
block.slots_new(1)[0] = Object.assign(new Viewer.Slot(), { channel: 0, nv_per_code: 400_000, zero_q8: 0, probe_tenths: 10, delay: 0 });
block.codes_new(4).array().set([1, 2, 3, 4]);
const theirs = Object.assign(new Viewer.Capture(), { record: 1, triggered: true });
theirs.blocks_new(1)[0] = block;
const signature = Object.assign(new Viewer.Signature(), { instrument: "FNIRSI DSO-510", viewer: "AdHocScope DSO-510" });
assert.throws(() => readFile(writeFile({ signature, passport: other, items: [{ capture: theirs }] }), profile),
    e => e instanceof Refusal && e.message.includes("FNIRSI DSO-510") && e.message.includes("Its viewer: AdHocScope DSO-510"));

// ------------------------------------------------------------------ the long recorder

// more intervals than one pack holds
const n = Viewer.MAX_POINTS * 2 + 5, row = (at, scale) => Float32Array.from({ length: n }, (_, i) => i === 1 ? NaN : at + i * scale);
const log = { startMs: 1_798_000_000_000, intervalS: 5, min: row(0.1, 1e-4), avg: row(0.5, 1e-4), max: row(0.9, 1e-4), input: 3 };
const recorded = readFile(writeLog(log, about), profile).log;
assert.deepEqual([recorded.startMs, recorded.intervalS, recorded.input], [log.startMs, log.intervalS, 3]);
for (const name of ["min", "avg", "max"]) assert.deepEqual(Float32Array.from(recorded[name]), log[name], name);

// ------------------------------------------------------------------ a stream of a few lines

parts = [];
const few = lines.map(v => v & 0x0203);
board.scope.emit("stream", { ...digital, logic: 0x0203 });
board.scope.emit("samples", { logic: few }, 0);
near(readFile(writeStream(parts, about), profile).stream.flatMap(p => [...p.piece?.logic ?? []]), few, 0, "a stream of three lines");
console.log("passed");
