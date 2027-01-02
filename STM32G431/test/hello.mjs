// Drives the board over USB with the code a viewer uses and checks what it measures on its own generators:
// the wave of PB1 is read by the converters as B1, the square of PB9 as the digital input D9. No wire is needed.
//   node test/hello.mjs          after  make -C firmware  ( build/pipe.exe ) and the generated code of the viewer
//                                ( common/typescript/protocol/Viewer )
// esbuild from node_modules, or ESBUILD=<folder of the package>.

import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const root = path.dirname(fileURLToPath(import.meta.url));
const viewer = path.join(root, "../../common/typescript/protocol/Viewer");
const esbuild = await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib/main.js")).href : "esbuild");
const links = ["STM32F103", "STM32G474", "STM32G431", "ZT703S", "DSO5012H", "DSO510", "DSOTC3", "DSO150", "FNIRSI1013D",
    "FNIRSI2C23T", "FNIRSI2C53T", "Hantek2xx2"];
const built = await esbuild.build({
    stdin: {
        contents: `${links.map(n => `import ${n} from "./gen/${n}Link/Connection";`).join("\n")}
                   export const Links = [${links}];
                   export { default as Actor } from "./gen/STM32G431Link/Actor0";
                   export { default as Viewer } from "./gen/Viewer";
                   export { port } from "../../core/port";`,
        resolveDir: viewer, loader: "ts",
    },
    bundle: true, platform: "node", format: "esm", write: false, logLevel: "warning",
});
const { Links, Actor, Viewer, port } =
    await import("data:text/javascript;base64," + Buffer.from(built.outputFiles[0].text).toString("base64"));
const P = Viewer.STM32G474_;                              // the packs the board shares with the STM32G474
const IN = { A0: 0, A1: 1, B1: 11 }, D9 = 1 << 9;

const exe = path.join(root, "../firmware/build", process.platform === "win32" ? "pipe.exe" : "pipe");
const pipe = spawn(exe, [], { stdio: ["pipe", "pipe", "inherit"] });
const fail = why => { console.error("FAILED:", why); pipe.kill(); process.exit(1); };
pipe.on("exit", code => fail(`pipe ended: ${code}`));

// bytes to the board: a length ( 2 bytes, low first ) and that many
const send = body => { const out = Buffer.alloc(2 + body.length); out.writeUInt16LE(body.length, 0); out.set(body, 2); pipe.stdin.write(out); };
const chunk = new Uint8Array(4096), view = new DataView(chunk.buffer);
let link; // the stream is plain both ways: packs back to back, no framing
const pump = () => { for (let n; (n = link.transmitter.read(view, 0, chunk.length)) > 0;) send(chunk.slice(0, n)); };
// The port of the viewer: the first byte of the session says which instrument is there, among the twelve.
const named = new Promise(done => {
    pipe.stdout.on("data", port(Links, found => {
        link = found;
        link.External({ isOpen: true, transmitTimeout: 0, receiveTimeout: 0, WakeTransmit: () => queueMicrotask(pump),
            abort: () => fail("corrupted bytes"), close: () => fail("closed") });
        done();
        return bytes => {
            if (link.receiver.write(new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength), 0, bytes.byteLength) < 0)
                fail("corrupted bytes");
        };
    }, id => fail(`no link for the byte ${id}`)));
});
setTimeout(() => { if (!link) fail("the board did not name its link"); }, 3000).unref();
await named;
if (link.constructor !== Links[2]) fail(`the board named the link ${link.id}, not the one of STM32G431`);
console.log(`port: the byte ${link.id} came first, the link of STM32G431 was taken`);

// ------------------------------------------------------------------ what comes

const api = Actor.Start, on = api.OnReceived;
const got = { vertical: new Map(), frames: 0, problems: [] };
let onFrame, onSamples, onLogic, onLost, onDone;
const sleep = ms => new Promise(r => setTimeout(r, ms));
const until = async (what, probe, ms = 3000) => {
    for (const end = Date.now() + ms; ;) {
        const v = probe();
        if (v !== undefined && v !== false) return v;
        if (Date.now() > end) fail(`no ${what} in ${ms} ms`);
        await sleep(5);
    }
};

on.STM32G474_Info.handlers.subscribe(p => got.info = p);
on.STM32G474_Horizontal.handlers.subscribe(p => got.horizontal = p);
on.STM32G474_Trigger.handlers.subscribe(p => got.trigger = p);
on.STM32G474_Square.handlers.subscribe((p, h) => got.square = { pack: p, mhz: Number(h.actual_mhz) });
on.STM32G474_Wave.handlers.subscribe((p, h) => got.wave = { pack: p, mhz: Number(h.actual_mhz) });
on.STM32G474_Subscription.handlers.subscribe(p => got.subscription = p);
on.STM32G474_Calibration.handlers.subscribe(p => got.calibration = p);
on.STM32G474_Wiring.handlers.subscribe(p => got.wiring = p);
on.STM32G474_Vertical.handlers.subscribe(p => got.vertical.set(P.Vertical.get.input(p), p));
on.STM32G474_Frame.handlers.subscribe((p, h) => { got.frames++; onFrame?.(p, h.capture_sequence); });
on.STM32G474_StreamScale.handlers.subscribe(p => got.scale = p);
on.STM32G474_Samples.handlers.subscribe((p, h) => onSamples?.(p, h.first_index));
on.STM32G474_Logic.handlers.subscribe((p, h) => onLogic?.(p, h.first_index));
on.LostSamples.handlers.subscribe((count, h) => onLost?.(Number(count), h.first_index));
on.Done.handlers.subscribe(() => onDone?.());
on.STM32G474_Problem.handlers.subscribe(p => got.problems.push(P.Problem.str(p)));

// ------------------------------------------------------------------ what is asked

function horizontal(fields) {
    const h = new P.Horizontal();
    Object.assign(h, fields);
    got.horizontal = undefined;
    assert.ok(api.send_STM32G474_Horizontal(h, link));
    return until("Horizontal", () => got.horizontal);
}
const value = (type, fields) => Object.entries(fields).reduce((p, [k, v]) => type.set[k](p, v), type.EMPTY_PACK);
function trigger(fields) {
    got.trigger = undefined;
    assert.ok(api.send_STM32G474_Trigger(value(P.Trigger, fields), link));
    return until("Trigger", () => got.trigger);
}
function subscribe(fields) {
    got.subscription = undefined;
    assert.ok(api.send_STM32G474_Subscription(value(P.Subscription, fields), link));
    return until("Subscription", () => got.subscription !== undefined);
}
function square(fields) {
    got.square = undefined;
    assert.ok(api.send_STM32G474_Square(value(P.Square, fields), 0, link));
    return until("Square", () => got.square);
}
function wave(fields) {
    got.wave = undefined;
    assert.ok(api.send_STM32G474_Wave(Object.assign(new P.Wave(), fields), 0, link));   // too wide to be a number: an object
    return until("Wave", () => got.wave);
}
/** The first capture made wholly after this call. */
async function capture(take = () => true, ms = 4000) {
    let frame, skip = 2;
    onFrame = (p, sequence) => { if (skip > 0) skip--; else if (!frame && take(p)) frame = decode(p, sequence); };
    await until("capture", () => frame, ms);
    onFrame = undefined;
    return frame;
}

// ------------------------------------------------------------------ a frame

/** The codes of each input, taken out of the blocks of its converters. */
function decode(p, sequence) {
    const inputs = [...Array(19).keys()].filter(i => p.inputs >> i & 1);
    const bytes = p.packed?.array(), blocks = [];
    let at = 0;
    for (let b = 0; b < (p.values?.size ?? 0); b++) {
        const n = p.values.get(b), codes = new Uint16Array(n);
        if (bytes) {
            for (let k = 0; k < n; k++) {
                const i = at + (k >> 1) * 3;
                codes[k] = k & 1 ? bytes[i + 1] >> 4 | bytes[i + 2] << 4 : bytes[i] | (bytes[i + 1] & 15) << 8;
            }
            at += Math.ceil(n * 3 / 2);
        } else {
            for (let k = 0; k < n; k++) codes[k] = Math.round(p.fine.get(at + k) / p.scale);
            at += n;
        }
        blocks.push(codes);
    }
    const ch = {};
    inputs.forEach((input, e) => {
        const lanes = p.lanes.get(e), ways = lanes & 7, start = p.start.get(e), n = p.count.get(e) * (p.acquire === 2 ? 2 : 1);
        const codes = new Uint16Array(n);
        for (let j = 0; j < n; j++) {
            const b = lanes >> (3 + 3 * (j % ways)) & 7;
            codes[j] = blocks[b][start + Math.floor(j / ways) * p.width.get(b)];
        }
        ch[input] = { codes, period: p.period.get(e) / p.tick_hz, first: Number(p.first[e]) / p.tick_hz, ways };
    });
    const logic = p.logic_pins ? { words: p.logic.array().slice(0, p.logic.size), period: p.logic_period / p.tick_hz, first: Number(p.logic_first) / p.tick_hz } : undefined;
    return { sequence, ch, logic, rate: p.rate_hz, triggered: p.triggered, overclock: p.overclock, tick_hz: p.tick_hz };
}

/** Times of the rising crossings of the middle, with hysteresis. */
function rises(at, n, low, high) {
    const out = [];
    let armed = false;
    for (let i = 0; i < n; i++) {
        const v = at(i);
        if (v < low) armed = true;
        else if (armed && v > high) { armed = false; out.push(i); }
    }
    return out;
}
function measure(channel) {
    const c = channel.codes, sorted = Uint16Array.from(c).sort();
    const min = sorted[c.length / 100 | 0], max = sorted[c.length - 1 - (c.length / 100 | 0)], mid = (min + max) / 2;
    const r = rises(i => c[i], c.length, mid - (max - min) / 6, mid + (max - min) / 6);
    const hz = r.length > 1 ? (r.length - 1) / ((r.at(-1) - r[0]) * channel.period) : 0;
    return { min, max, hz };
}
function measureBit(logic, bit) {
    const r = rises(i => logic.words[i] >> bit & 1, logic.words.length, 0.5, 0.5);
    return r.length > 1 ? (r.length - 1) / ((r.at(-1) - r[0]) * logic.period) : 0;
}
const near = (what, is, wished, tolerance) =>
    assert.ok(Math.abs(is - wished) <= tolerance, `${what}: ${is}, wished ${wished} +- ${tolerance}`);
const zero = c => Math.round(-c.first / c.period);      // the sample at the trigger
const say = text => console.log(text);

// ------------------------------------------------------------------ the checks

async function run() {
    assert.ok(api.send_GetState(link));
    await until("state", () => got.info && got.horizontal && got.trigger && got.square && got.wave && got.subscription !== undefined &&
        got.calibration && got.wiring && got.vertical.size === 5);
    const i = got.info;
    say(`firmware ${i.major}.${i.minor}.${i.patch}, crystal ${i.hse_hz} Hz, VDDA ${i.vdda_mv} mV, amplified inputs ${[...got.vertical.keys()]}`);
    near("VDDA, mV", i.vdda_mv, 3300, 120);

    // the two generators, seen by the board itself
    await wave({ on: true, shape: P.Shape.Sine, frequency_hz: 1000, amplitude: 3000, offset: 2048 });
    say(`wave: ${got.wave.mhz / 1000} Hz made`);
    await square({ on: true, frequency_hz: 2000, duty_permille: 500 });
    say(`square: ${got.square.mhz / 1000} Hz made`);
    await horizontal({ inputs: 1 << IN.B1, logic: D9, rate_hz: 1_000_000, length: 4000, pretrigger_permille: 500 });
    await trigger({ mode: Viewer.BasicTriggerMode.Normal, source: IN.B1, digital: false, edge: Viewer.Edge.Rising, level: 2048, hysteresis: 60 });
    await subscribe({ frames: true });
    let f = await capture();
    let m = measure(f.ch[IN.B1]), d = measureBit(f.logic, 9);
    say(`capture of B1 and D9: ${f.ch[IN.B1].codes.length} samples at ${f.rate} /s; B1 ${m.min}..${m.max}, ${m.hz.toFixed(1)} Hz; D9 ${d.toFixed(1)} Hz`);
    near("sine frequency", m.hz, 1000, 10);
    near("sine low", m.min, 548, 100);
    near("sine high", m.max, 3548, 100);
    near("square frequency", d, 2000, 20);
    let z = zero(f.ch[IN.B1]);
    assert.ok(f.triggered, "not triggered");
    near("level at the trigger", f.ch[IN.B1].codes[z], 2048, 120);
    assert.ok(f.ch[IN.B1].codes[z + 30] > f.ch[IN.B1].codes[z - 30], "the edge is not rising");

    // the trigger on the digital input
    await trigger({ mode: Viewer.BasicTriggerMode.Normal, digital: true, logic_bit: 9, edge: Viewer.Edge.Rising });
    f = await capture();
    const at = Math.round(-f.logic.first / f.logic.period);
    assert.ok(f.triggered, "digital: not triggered");
    assert.ok(!(f.logic.words[at - 2] & D9) && f.logic.words[at + 2] & D9, "no rising edge of D9 at the trigger");
    say("digital trigger on D9: rising edge at zero");

    // how many captures a second
    await trigger({ mode: Viewer.BasicTriggerMode.Auto, digital: false, source: IN.B1, level: 2048 });
    await horizontal({ length: 1000 });
    await capture();
    const before = got.frames;
    await sleep(1000);
    say(`captures of 1000 samples: ${got.frames - before} a second`);

    // the top rates: A0 is taken by both converters in turn, B1 by one
    await horizontal({ inputs: 1 << IN.A0, logic: 0, rate_hz: 20_000_000, length: 2000 });
    await trigger({ mode: Viewer.BasicTriggerMode.Auto, source: IN.A0 });
    f = await capture();
    say(`A0 alone: ${(f.rate / 1e6).toFixed(3)} Msps of ${f.ch[IN.A0].ways} converters`);
    assert.equal(f.ch[IN.A0].ways, 2);
    near("A0 rate", f.rate, 170e6 / 4 / 16 * 2, 1000);      // in turn: 3.5 cycles of sampling, not 2.5, the phases whole
    await horizontal({ inputs: 1 << IN.B1, rate_hz: 20_000_000 });
    await wave({ frequency_hz: 100_000 });
    await trigger({ mode: Viewer.BasicTriggerMode.Normal, source: IN.B1, level: 2048, hysteresis: 100 });
    f = await capture();
    m = measure(f.ch[IN.B1]);
    say(`B1 alone: ${(f.rate / 1e6).toFixed(3)} Msps, sine of ${(got.wave.mhz / 1e6).toFixed(1)} kHz read as ${(m.hz / 1e3).toFixed(2)} kHz, ${m.min}..${m.max}`);
    near("B1 rate", f.rate, 170e6 / 4 / 19, 1000);      // PB1 is a slow channel: 6.5 cycles of sampling
    near("100 kHz", m.hz, got.wave.mhz / 1000, got.wave.mhz / 100_000);
    assert.ok(f.triggered);

    // the top rate of each input alone, as the board plans it
    const names = { 0: "A0", 1: "A1", 2: "A2", 3: "A3", 4: "A4", 5: "A5", 6: "A6", 7: "A7", 10: "B0", 11: "B1", 12: "B2", 13: "B11", 14: "B12", 16: "B14", 17: "B15", 18: "C4" };
    const top = new Map();
    for (const [input, name] of Object.entries(names)) {
        const r = (await horizontal({ inputs: 1 << input, rate_hz: 20_000_000 })).rate_hz;
        const key = (r / 1e6).toFixed(2);
        top.set(key, [...top.get(key) ?? [], name]);
    }
    say([...top].map(([r, list]) => `${r} Msps: ${list.join(" ")}`).join("; "));

    // two inputs at once, averaged
    await wave({ frequency_hz: 1000 });
    await horizontal({ inputs: 1 << IN.B1 | 1 << IN.A0, rate_hz: 100_000, length: 500, acquire: Viewer.BasicAcquire.Average });
    f = await capture();
    m = measure(f.ch[IN.B1]);
    say(`B1 and A0 averaged: ${f.rate} /s, B1 ${m.min}..${m.max}, ${m.hz.toFixed(1)} Hz`);
    near("averaged sine", m.hz, 1000, 10);

    // a waveform of our own: a rising ramp of 2048 points
    const table = new P.WaveTable();
    table.values_new(2048);
    for (let k = 0; k < 2048; k++) table.valuesˏ(k, 500 + k * 3000 / 2047 | 0);
    let done = false;
    onDone = () => done = true;
    assert.ok(api.send_STM32G474_WaveTable(table, link));
    await until("Done of the table", () => done);
    await wave({ shape: P.Shape.Table, frequency_hz: 1000 });
    await horizontal({ inputs: 1 << IN.B1, rate_hz: 1_000_000, length: 4000, acquire: Viewer.BasicAcquire.Sample });
    await trigger({ mode: Viewer.BasicTriggerMode.Normal, source: IN.B1, level: 2000, hysteresis: 100 });
    f = await capture();
    m = measure(f.ch[IN.B1]);
    const c = f.ch[IN.B1].codes;
    z = zero(f.ch[IN.B1]);
    say(`own waveform: ${m.min}..${m.max}, ${m.hz.toFixed(1)} Hz, ${c[z + 200] - c[z]} codes up in 200 us`);
    near("ramp slope", c[z + 200] - c[z], 3000 * (3000 / 4095) / 5, 50);      // the table is scaled by the amplitude
    await wave({ shape: P.Shape.Sine, frequency_hz: 1000 });

    // the stream
    for (const [hz, bits] of [[100_000, P.StreamBits.B12], [500_000, P.StreamBits.B12], [500_000, P.StreamBits.B8]]) {
        await horizontal({ inputs: 1 << IN.B1 });
        let samples = 0, lost = 0, next, gaps = 0;
        const codes = [];
        onSamples = (p, first) => {
            const n = bits === P.StreamBits.B8 ? p.data.size : p.data.size * 2 / 3;
            if (next !== undefined && first !== next) gaps++;
            next = first + n;
            samples += n;
            if (codes.length < 20000) {
                const b = p.data.array();
                for (let k = 0; k < n; k++)
                    codes.push(bits === P.StreamBits.B8 ? b[k] << 4 : k & 1 ? b[(k >> 1) * 3 + 1] >> 4 | b[(k >> 1) * 3 + 2] << 4 : b[(k >> 1) * 3] | (b[(k >> 1) * 3 + 1] & 15) << 8);
            }
        };
        onLost = count => { lost += count; next = undefined; };
        got.scale = undefined;
        await subscribe({ frames: false, stream_hz: hz, stream_bits: bits });
        await until("StreamScale", () => got.scale);
        const t0 = Date.now(), s0 = samples;
        await sleep(2000);
        const rate = (samples - s0) / (Date.now() - t0) * 1000;
        await subscribe({ stream_hz: 0 });
        onSamples = onLost = undefined;
        await sleep(100);
        // the first samples only: a loss later does not move them
        m = measure({ codes: Uint16Array.from(codes.slice(0, hz / 50)), period: 1 / got.scale.rate_hz });
        say(`stream ${hz / 1000} kS/s, ${bits === P.StreamBits.B8 ? 8 : 12} bits: ${(rate / 1000).toFixed(1)} kS/s came, lost ${lost}, gaps ${gaps}, sine ${m.hz.toFixed(1)} Hz`);
        near("sine of the stream", m.hz, 1000, 10);
        assert.equal(gaps, 0, "samples missing without a LostSamples");
        if (hz <= 100_000) { assert.equal(lost, 0); near("stream rate", rate, hz, hz / 20); }
    }

    // the digital stream: what toggled
    await horizontal({ inputs: 0, logic: D9 });
    let instants = 0, edges = 0, logicLost = 0;
    onLogic = p => { instants += p.instants; edges += p.edges; };
    onLost = count => logicLost += count;
    got.scale = undefined;
    await subscribe({ frames: false, stream_hz: 1_000_000 });
    await until("StreamScale", () => got.scale);
    await sleep(2000);
    await subscribe({ stream_hz: 0 });
    onLogic = onLost = undefined;
    say(`logic stream 1 MS/s: ${instants} instants, ${edges} edges ( ${(edges / instants * 1e6).toFixed(0)} a second of signal ), lost ${logicLost}`);
    near("edges of the square", edges / instants * 1e6, 4000, 60);

    // the longest capture, and the digital inputs alone at their top
    await subscribe({ frames: true });
    await wave({ frequency_hz: 10_000 });
    await horizontal({ inputs: 1 << IN.B1, logic: D9, rate_hz: 1_000_000, length: 60000 });
    await trigger({ mode: Viewer.BasicTriggerMode.Normal, source: IN.B1, level: 2048, hysteresis: 100 });
    f = await capture();
    say(`longest capture of B1 and D9: ${f.ch[IN.B1].codes.length} samples`);
    assert.ok(f.ch[IN.B1].codes.length > 3000);
    await square({ frequency_hz: 1_000_000 });
    await horizontal({ inputs: 0, logic: D9, rate_hz: 30_000_000, length: 60000 });
    await trigger({ mode: Viewer.BasicTriggerMode.Normal, digital: true, logic_bit: 9 });
    f = await capture();
    d = measureBit(f.logic, 9);
    say(`logic alone: ${(1 / f.logic.period / 1e6).toFixed(2)} MHz, ${f.logic.words.length} instants, square read as ${(d / 1e3).toFixed(1)} kHz`);
    near("1 MHz square", d, 1_000_000, 5000);
    await square({ frequency_hz: 2000 });
    await trigger({ digital: false });
    await subscribe({ frames: false });

    // the table again and again: the memory it came into is given back
    for (let k = 0; k < 5; k++) {
        done = false;
        assert.ok(api.send_STM32G474_WaveTable(table, link));
        await until("Done of the table, again", () => done);
    }
    say("the table of 2048 points was taken 6 times");

    // the converters and the core driven harder
    await horizontal({ inputs: 1 << IN.B1, logic: D9, rate_hz: 20_000_000, length: 2000 });
    await wave({ frequency_hz: 100_000 });
    await subscribe({ frames: true });
    await trigger({ mode: Viewer.BasicTriggerMode.Normal, source: IN.B1, level: 2048, hysteresis: 100 });
    for (const [name, profile] of [["Core208", P.Overclock.Core208], ["Core240", P.Overclock.Core240], ["Converters", P.Overclock.Converters], ["Rated", P.Overclock.Rated]]) {
        await horizontal({ overclock: profile, rate_hz: 20_000_000 });
        f = await capture(p => p.overclock === profile);
        m = measure(f.ch[IN.B1]);
        say(`${name}: ${(f.rate / 1e6).toFixed(3)} Msps, ticks ${f.tick_hz / 1e6} MHz, sine read as ${(m.hz / 1e3).toFixed(2)} kHz`);
        near(`${name}: sine`, m.hz, got.wave.mhz / 1000, got.wave.mhz / 50_000);
    }

    // the settings in the flash: written back as they are
    done = false;
    assert.ok(api.send_STM32G474_Calibration(got.calibration, link));
    await until("Done of the calibration", () => done);
    say("calibration written to the flash");

    await subscribe({ frames: false });
    await wave({ on: false, frequency_hz: 1000 });
    await square({ on: true, frequency_hz: 1000 });
    assert.deepEqual(got.problems, []);
    say("OK");
    pipe.removeAllListeners("exit");
    pipe.stdin.end();
    process.exit(0);
}

setTimeout(() => fail("too long"), 90_000);
run().catch(e => fail(e.stack));
