// What the driver of the FNIRSI 2C53T offers of what its firmware does: the duty cycle only where it shapes the wave and
// as far as the firmware takes it, Average and Peak only with the own FPGA design, and what the Acquire softkey of the
// instrument chose: `node test/f2c53t.test.mjs` in viewer/, esbuild from node_modules or from ESBUILD=<folder of the
// package>.

import assert from "node:assert/strict";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const root = path.dirname(fileURLToPath(import.meta.url));
const esbuild = await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib/main.js")).href : "esbuild");
const built = await esbuild.build({
    stdin: {
        contents: `export * from "./panel.ts"; export { driver } from "./drivers/f2c53t.ts";
            export { default as Viewer } from "../../common/typescript/protocol/Viewer/gen/Viewer";
            export { default as Actor0 } from "../../common/typescript/protocol/Viewer/gen/FNIRSI2C53TLink/Actor0";`,
        resolveDir: path.join(root, "../core"), loader: "ts",
    },
    bundle: true, platform: "node", format: "esm", write: false, logLevel: "warning",
});
const page = await import("data:text/javascript;base64," + Buffer.from(built.outputFiles[0].text).toString("base64"));
const { driver, useProfile, defaults, settle, Viewer, Actor0 } = page;
const F = Viewer.FNIRSI2C53T_;

/** What the driver sent, by the name of the pack. */
let sent = [];
for (const name of Object.keys(Actor0.Start))
    if (name.startsWith("send_")) Actor0.Start[name] = pack => { sent.push([name.replace(/^send_(FNIRSI2C53T_)?/, ""), pack]); return true; };
const last = name => sent.filter(x => x[0] === name).at(-1)?.[1] ?? assert.fail(`no ${name} was sent`);

const make = () => { const d = driver.create(driver.links[0]); useProfile(d.profile); d.send = (_kind, write) => write({}); return d; };
const info = own => ({ build: "test", captures: true, own_fpga: own, spectrum: false });
/** A Horizontal report, or what the driver sends, with the acquisition mode `mode`. */
const acquiring = mode => F.Horizontal.set.acquire(F.Horizontal.EMPTY_PACK, mode);
const settled = () => new Promise(done => setTimeout(done, 350));

let passed = 0;
const test = async (name, run) => { sent = []; await run(); passed++; console.log("ok  " + name); };

await test("the duty cycle shapes the square and the pulse only, from 10 to 90 %", () => {
    const [generator] = make().profile.generators;
    assert.deepEqual([...generator.duty_range], [10, 90]);
    assert.deepEqual([...generator.duty_shapes], ["Square", "Pulse"]);
    for (const name of generator.duty_shapes) assert.ok(generator.waveforms.includes(name), name);
});

await test("the stock FPGA design has no Average and no Peak to offer", () => {
    const d = make();
    d.onInfo(info(false));
    assert.deepEqual([...d.profile.acquires], ["Sample"]);
    const s = defaults();
    s.acquire = 2; // kept by a page before this
    settle(s);
    assert.equal(s.acquire, 0);
    d.onInfo(info(true)); // the own design again
    assert.deepEqual([...d.profile.acquires], ["Sample", "Average", "Peak"]);
});

await test("no acquisition mode is written to the stock FPGA design: it refuses even Sample", () => {
    const d = make();
    d.onInfo(info(false));
    d.push(defaults(), true);
    assert.equal(F.Horizontal.hasValue.acquire(last("Horizontal")), false);
});

await test("Sample, Average and Peak chosen at the instrument are followed", async () => {
    const d = make(), told = [];
    d.on("panel", t => told.push(t));
    d.onInfo(info(true));
    const s = defaults();
    d.push(s, true);
    assert.equal(F.Horizontal.get.acquire(last("Horizontal")), F.AcquireMode.Normal);
    d.onHorizontal(acquiring(F.AcquireMode.Peak)); // the softkey
    await settled();
    assert.equal(told.at(-1).time.acquire, d.profile.acquires.indexOf("Peak"));
    d.onHorizontal(acquiring(F.AcquireMode.Average));
    await settled();
    assert.equal(told.at(-1).time.acquire, d.profile.acquires.indexOf("Average"));
    // the report of what the page itself chose turns nothing back
    told.length = 0;
    s.acquire = d.profile.acquires.indexOf("Peak");
    d.push(s, true);
    assert.equal(F.Horizontal.get.acquire(last("Horizontal")), F.AcquireMode.Peak);
    d.onHorizontal(acquiring(F.AcquireMode.Peak));
    await settled();
    assert.deepEqual(told, []);
});

/** A list of the protocol, as the drivers read it. */
const list = values => ({ size: values.length, get: i => values[i], array: () => values });
/** Info with 10 mV a code on every range and, if given, the code of 0 V of CH1 and CH2 on all ranges. */
const measured = (zero1 = 0, zero2 = 0) => ({
    ...info(true),
    raw_ch1_volts_per_code: list(Array.from({ length: 10 }, (_, r) => 0.001 * 2 ** r)),
    raw_ch2_volts_per_code: list(Array.from({ length: 10 }, (_, r) => 0.001 * 2 ** r)),
    ch1_zero: list(Array(10).fill(zero1 * 16)), ch2_zero: list(Array(10).fill(zero2 * 16)),
});
/** A frame of CH1 holding `codes`, taken with 10 mV a code and, if given, the zero. */
const captured = (codes, zero) => {
    let scale = F.Scale.set.volts_per_code(F.Scale.set.Range(F.Scale.EMPTY_PACK, 3), 0.01);
    scale = zero === undefined ? F.Scale.to_null.zero(scale) : F.Scale.set.zero(scale, zero * 16);
    return { acquisition: { acquire: F.AcquireMode.Normal, sample_rate_hz: 1000, trigger_index: 0 }, skipped: 0,
        ch1: scale, ch1_samples: list(Uint8Array.from(codes)) };
};
const near = (a, b) => assert.ok(Math.abs(a - b) < 1e-5 * Math.max(1, Math.abs(b)), `${a} is not ${b}`);
const level = () => F.Trigger.get.level(last("Trigger")) / 16;

await test("the volts of a frame are of the zero it was taken with, 128 where none was measured", () => {
    const d = make(), frames = [];
    d.on("frame", f => frames.push(f));
    d.onFrame(captured([46, 146], 46.5));
    const [f] = frames;
    near(f.volts[0][0], -0.005);
    near(f.volts[0][1], 0.995);
    near(f.low[0], (3 - 46.5) * 0.01);
    near(f.high[0], (227 - 46.5) * 0.01);
    assert.equal(f.taken[0].zero_q8, 46.5 * 256);
    d.onFrame(captured([128], undefined));
    near(frames[1].volts[0][0], 0);
    assert.equal(frames[1].taken[0].zero_q8, 128 * 256);
});

await test("the trigger level and the range are of the measured zero", () => {
    const d = make(), s = defaults();
    d.onInfo(measured());
    assert.ok(d.info().some(line => line.startsWith("The zero is not measured")), "says that the zero is not measured");
    s.level = 0.1;
    s.channel[0].offset = 0;
    d.push(s, true);
    const range = F.Vertical.get.Range(sent.filter(x => x[0] === "Vertical" && F.Vertical.get.channel(x[1]) === 0).at(-1)[1]);
    const vpc = 0.001 * 2 ** range;
    near(level(), Math.round((128 + s.level / vpc) * 16) / 16);

    sent = [];
    d.onInfo(measured(46, 103)); // measured while the page is here: its volts are written anew
    assert.ok(!d.info().some(line => line.startsWith("The zero is not measured")));
    const after = F.Vertical.get.Range(sent.filter(x => x[0] === "Vertical" && F.Vertical.get.channel(x[1]) === 0).at(-1)[1]);
    assert.ok(after > range, `43 codes under zero reach less than 125: range ${after} is to be coarser than ${range}`);
    near(level(), Math.round((46 + s.level / (0.001 * 2 ** after)) * 16) / 16);
    const [low, high] = d.levelSpan(s);
    near(low, (1 - 46) * 0.001 * 2 ** after);
    near(high, (254 - 46) * 0.001 * 2 ** after);

    sent = [];
    d.onInfo(measured(46, 103)); // the same again writes nothing
    assert.deepEqual(sent, []);
});

await test("a page that took what stood shows the level of the instrument anew after a zero calibration", async () => {
    const d = make(), told = [];
    d.on("panel", t => told.push(t));
    d.onInfo(measured());
    d.adopt(defaults());
    d.onTrigger(F.Trigger.set.level(F.Trigger.EMPTY_PACK, 56 * 16));
    await settled();
    near(told.at(-1).trigger.level, (56 - 128) * 0.001 * 2 ** 9);
    sent = [];
    d.onInfo(measured(46, 103));
    near(told.at(-1).trigger.level, (56 - 46) * 0.001 * 2 ** 9);
    assert.deepEqual(sent, []);
});

await test("the zero calibration is asked of the instrument", () => {
    const d = make();
    d.onInfo(measured());
    const zero = d.service.actions.find(a => a.name === "Zero calibration");
    assert.ok(zero.hold, "takes a deliberate press");
    d.connected = true; // without a link a request is refused at once
    zero.run().catch(() => { });
    d.refuse("end of the test"); // else its timer keeps node running
    assert.equal(sent.at(-1)[0], "AutoZero");
});

console.log(`${passed} tests passed`);
