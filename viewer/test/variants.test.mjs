// What the drivers of the ZT703S and of the Hantek 2xx2 make of an instrument that says it lacks a part, the frequency
// of each input of the ZT703S, and which waveforms the generators of these and of the 2C23T shape with their controls: `node test/variants.test.mjs` in viewer/, esbuild from node_modules or from
// ESBUILD=<folder of the package>. The generated code must be there ( common/typescript/protocol/Viewer ).

import assert from "node:assert/strict";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const root = path.dirname(fileURLToPath(import.meta.url));
const esbuild = await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib/main.js")).href : "esbuild");
const built = await esbuild.build({
    stdin: {
        contents: `export { driver as zt703s } from "./drivers/zt703s.ts";
            export { driver as hantek } from "./drivers/hantek.ts";
            export { driver as f2c23t } from "./drivers/f2c23t.ts";
            export { default as Viewer } from "../../common/typescript/protocol/Viewer/gen/Viewer";`,
        resolveDir: path.join(root, "../core"), loader: "ts",
    },
    bundle: true, platform: "node", format: "esm", write: false, logLevel: "warning",
});
const page = await import("data:text/javascript;base64," + Buffer.from(built.outputFiles[0].text).toString("base64"));
const { zt703s, hantek, f2c23t, Viewer } = page;
const ZT = Viewer.ZT703S_, H = Viewer.Hantek2xx2_;

let passed = 0;
const test = async (name, run) => { await run(); passed++; console.log("ok  " + name); };
/** What the driver puts into the line: the packs, as they would leave. */
const line = d => {
    const packs = [];
    const transmitter = new Proxy({}, { get: () => (...args) => { packs.push(args.find(a => typeof a === "object")); return true; } });
    const conn = { ext_connection: { isOpen: true }, transmitter };
    d.send = (kind, make) => make(conn);
    return packs;
};
/** A ZT703S that has told its Info. */
const told = facts => {
    const d = zt703s.create(zt703s.links[0]), info = new ZT.Info();
    Object.assign(info, { generator_levels: true, square_only: false, arbitrary_min_points: 2, arbitrary_max_points: 1024 }, facts);
    d.onInfo(info);
    return d;
};
const generator = d => d.profile.generators[0];

await test("a ZT703S with its DAC keeps every control", () => {
    const g = generator(told({}));
    assert.deepEqual([g.offset, g.max_vpp, g.table], [true, 2.54, 1024]);
    assert.ok(g.waveforms.includes("Sine") && g.waveforms.includes("Custom"));
    assert.deepEqual([...g.duty_shapes], ["Square"]); // its triangle and sawtooth have no duty
    assert.deepEqual([...generator(zt703s.create(zt703s.links[0])).duty_shapes], ["Square"]); // and before its Info
});

await test("a Hantek: the duty for the square only, not for the sawtooth or the trapezoid", () => {
    const g = generator(hantek.create(hantek.links[0]));
    assert.deepEqual([...g.duty_shapes], ["Square"]);
    for (const name of ["Square", "Sawtooth", "Trapezoid"]) assert.ok(g.waveforms.includes(name), name);
});

await test("a Hantek: choosing the sawtooth asks for a sawtooth, a state given back keeps its symmetry", () => {
    const d = hantek.create(hantek.links[0]);
    d.known = { version: "", serial: "", generator: true }; // as its Info has told
    const g = generator(d), saw = g.waveforms.indexOf("Sawtooth");
    const asked = want => {
        const packs = line(d);
        d.setGenerator(0, want);
        return packs[0];
    };
    assert.equal(asked({ waveform: saw }).symmetry_percent, 100);
    assert.equal(asked({ waveform: g.waveforms.indexOf("Square") }).symmetry_percent_hasValue, false);
    assert.equal(asked({ frequency_hz: 2000 }).symmetry_percent_hasValue, false);
    // the instrument plays a triangle, set at its keys; the frequency response takes a copy and gives it back
    const told = new H.Generator();
    Object.assign(told, { wave: H.Wave.Ramp, symmetry_percent: 50, frequency_hz: 1000 });
    d.onGenerator(told);
    const before = { ...d.generator(0) };
    assert.equal(before.symmetry, 0.5);
    assert.equal(asked(before).symmetry_percent, 50);
});

await test("a 2C23T: the duty for the square, the triangle and the sinker pulse, not for the sawtooth", () => {
    const g = generator(f2c23t.create(f2c23t.links[0]));
    assert.deepEqual([...g.duty_shapes], ["Square", "Triangle", "SinkerPulse"]);
    for (const name of [...g.duty_shapes, "Sawtooth"]) assert.ok(g.waveforms.includes(name), name);
});

await test("the module of a ZT706S: no middle level, 5 V in 0.1 V steps, a duty for the square", () => {
    const d = told({ generator_levels: false, arbitrary_min_points: 20, arbitrary_max_points: 255 });
    const g = generator(d);
    assert.deepEqual([g.offset, g.max_vpp, g.step_v, g.min_hz, g.table], [false, 5, 0.1, 1, 255]);
    assert.deepEqual([...g.duty_shapes], ["Square"]);
    // the page draws more points than the module takes
    const packs = line(d);
    d.setTable(0, Float32Array.from({ length: 256 }, (_, i) => i / 255));
    assert.equal(d.points, 255);
    assert.equal(packs.length, 1);
});

await test("a PWM square alone: one shape, a fixed swing, no level is asked for", () => {
    const d = told({ square_only: true });
    const g = generator(d);
    assert.deepEqual([[...g.waveforms], g.offset, g.min_vpp, g.max_vpp, g.table], [["Square"], false, 3.3, 3.3, 0]);
    const wave = new ZT.Generator();
    Object.assign(wave, { shape: ZT.Shape.Square, level: ZT.OutputLevel.Dedicated, frequency_millihertz: 1_000_000 });
    d.onGenerator(wave, 1_000_000);
    const now = d.generator(0);
    assert.deepEqual([now.waveform, now.amplitude_v, now.offset_v], [0, 3.3, 1.65]);
    const packs = line(d);
    d.setGenerator(0, { on: true, waveform: 0, amplitude_v: 3.3, offset_v: 1.65 }); // as the frequency response asks
    assert.equal(packs[0].shape, ZT.Shape.Square);
    assert.equal(packs[0].minimum_code, undefined);
    assert.equal(packs[0].maximum_code, undefined);
});

await test("the frequency of each input of the ZT703S, none of one that is off", () => {
    const d = zt703s.create(zt703s.links[0]), heard = [];
    d.on("counter", r => heard.push([r.channel, Viewer.Frequency.toNumber(r.hertz)]));
    assert.equal(d.profile.counterPerInput, true);
    const reading = (channel, hertz) => { const r = new ZT.CounterReading(); r.channel = channel; r.hertz = hertz; return r; };
    const channel = (c, on) => ZT.Channel.set.enabled(ZT.Channel.set.channel(ZT.Channel.EMPTY_PACK, c), on);
    d.onCounter(reading(1, 1_000_000)); // millihertz
    d.onChannel(channel(1, false));
    d.onCounter(reading(1, 1_000_000)); // millihertz, it was on its way
    d.onChannel(channel(1, true));
    d.onCounter(reading(1, 2_000_000));
    assert.deepEqual(heard, [[1, 1000], [1, 0], [1, 2000]]);
});

await test("a Hantek without a generator has none once it has said so", () => {
    const info = generatorThere => { const p = new H.Info(); p.generator = generatorThere; return p; };
    const c = hantek.create(hantek.links[0]);
    assert.equal(c.profile.generators.length, 1);
    c.onInfo(info(false));
    assert.equal(c.profile.generators.length, 0);
    const d = hantek.create(hantek.links[0]);
    d.onInfo(info(true));
    assert.equal(d.profile.generators.length, 1); // the other instrument keeps its own
});

console.log(`${passed} tests passed`);
