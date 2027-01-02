// What others set on an instrument reaches the screen, and what they set is not written over: the DSO150, the
// STM32F103 and the STM32G4 drivers fed the packs their firmware sends. `node test/follow-drivers.test.mjs` in viewer/,
// esbuild from node_modules or from ESBUILD=<folder of the package>.

import assert from "node:assert/strict";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const root = path.dirname(fileURLToPath(import.meta.url));
const esbuild = await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib/main.js")).href : "esbuild");
const built = await esbuild.build({
    stdin: {
        contents: `export * from "./panel.ts"; export { drivers } from "./drivers/index.ts";
            export { default as Viewer } from "../../common/typescript/protocol/Viewer/gen/Viewer";`,
        resolveDir: path.join(root, "../core"), loader: "ts",
    },
    bundle: true, platform: "node", format: "esm", write: false, logLevel: "warning",
});
const page = await import("data:text/javascript;base64," + Buffer.from(built.outputFiles[0].text).toString("base64"));
const { drivers, Panel, useProfile, defaults, changes, Viewer } = page;

let passed = 0;
const test = async (name, run) => { await run(); passed++; console.log("ok  " + name); };
/** Longer than a follower waits for the instrument to stop changing. */
const settle = () => new Promise(done => setTimeout(done, 350));

/** A device and a panel as the page has them: what would be sent is collected by kind, what is told is taken. */
function make(name, link = 0) {
    const all = drivers.flatMap(driver => driver.links.map(id => () => driver.create(id)));
    const found = all.map(create => create()).filter(d => d.constructor.name === name);
    const d = found[link] ?? assert.fail(name);
    useProfile(d.profile);
    const out = [], told = [], s = defaults(), panel = new Panel(() => d, s);
    if (d.scope) d.scope.send = kind => out.push(kind);
    else { d.send = kind => out.push(kind); if (d.wish) d.wish = kind => out.push(kind); }
    d.on("panel", t => { told.push(t); panel.take(t); });
    return { d, out, told, s, panel };
}

// ------------------------------------------------------------------------------------------------ DSO150

const D = Viewer.DSO150_;
const UV = 10_000; // microvolts of one code, every range
function dso(board = 0) {
    const x = make("Dso150Device"), d = x.d;
    d.onInfo({ board, raw_uv_per_code: { size: 12, array: () => new Uint32Array(12).fill(UV) } });
    d.onCalibration({ zero_dc: { size: 12, array: () => new Uint16Array(12).fill(2048) }, zero_ac: { size: 12, array: () => new Uint16Array(12).fill(2048) } });
    x.s.channel[0].voltsDiv = x.d.profile.vdiv_mv.indexOf(1000);
    const set = D.Vertical.set; // of the GetState
    d.onVertical(set.threshold(set.coupling(set.inputs(set.input_range(D.Vertical.EMPTY_PACK, 3), 0), Viewer.Coupling.DC), 2198));
    d.ready = true;
    x.panel.push();
    return x;
}
/** The vertical group as the firmware tells it: all of its fields. */
function vertical(d, patch) {
    const now = { range: d.range(d.settings), inputs: 0, coupling: d.vertical.coupling, threshold: d.vertical.threshold ?? d.codeOf(1.5, d.range(d.settings)), ...patch };
    const set = D.Vertical.set;
    let v = D.Vertical.EMPTY_PACK;
    v = set.input_range(v, now.range);
    v = set.inputs(v, now.inputs);
    v = set.coupling(v, now.coupling);
    v = set.threshold(v, now.threshold);
    d.onVertical(v);
}

await test("DSO150: Inputs chosen on the instrument are the page's selection", async () => {
    const { d, s } = dso();
    vertical(d, {});
    await settle();
    assert.deepEqual([s.inputs, s.lines], [1, 0]);
    vertical(d, { inputs: 1 });
    await settle();
    assert.deepEqual([s.inputs, s.lines], [1, 1]);
    vertical(d, { inputs: 2 });
    await settle();
    assert.deepEqual([s.inputs, s.lines], [0, 1]);
});

await test("DSO150: a threshold set on the instrument is taken, the default is Auto, another range is no change", async () => {
    const { d, s, told, out } = dso();
    vertical(d, {});
    await settle();
    assert.equal(s.channel[0].threshold, undefined);
    assert.ok(!told.some(t => t.channels?.[0] && "threshold" in t.channels[0]), JSON.stringify(told));
    vertical(d, { threshold: d.codeOf(0.8, d.range(s)) });
    await settle();
    assert.ok(Math.abs(s.channel[0].threshold - 0.8) <= UV / 1e6, `${s.channel[0].threshold}`);
    // the same voltage on another range is another code, and no new threshold
    const taken = s.channel[0].threshold;
    told.length = 0;
    vertical(d, { range: d.range(s) + 1, threshold: d.codeOf(taken, d.range(s) + 1) });
    await settle();
    assert.equal(s.channel[0].threshold, taken);
    assert.ok(!told.some(t => t.channels?.[0] && "threshold" in t.channels[0]), JSON.stringify(told));
    vertical(d, { threshold: d.codeOf(1.5, d.range(s)) });
    await settle();
    assert.equal(s.channel[0].threshold, undefined);
    assert.ok(out.length);
});

await test("DSO150: after the keys chose another range, the scale the page had before is sent again", async () => {
    const { d, out, s, panel } = dso();
    vertical(d, {});
    const was = s.channel[0].voltsDiv, other = was - 2;
    vertical(d, { range: d.range({ ...s, channel: [{ ...s.channel[0], voltsDiv: other }] }) });
    await settle();
    assert.notEqual(s.channel[0].voltsDiv, was);
    out.length = 0;
    panel.setChannel(0, { voltsDiv: was });
    assert.ok(out.includes("vertical"), `${out}`);
});

await test("DSO150: the FNIRSI boards have one amplitude of the generator", () => {
    const kit = dso(0).d.profile.generators[0];
    assert.deepEqual([kit.min_vpp, kit.max_vpp], [0.1, 3.3]);
    const { d } = dso(1), one = d.profile.generators[0];
    assert.deepEqual([one.min_vpp, one.max_vpp, ...one.amplitudes_vpp], [3.3, 3.3, 3.3]);
    d.onGenerator(D.Generator.set.on(D.Generator.EMPTY_PACK, true), 1_000_000);
    assert.equal(d.generator(0).amplitude_v, 3.3);
    // one profile for every connection: the page is built on the first
    assert.equal(make("Dso150Device").d.profile, d.profile);
    assert.deepEqual([...dso(0).d.profile.generators[0].amplitudes_vpp], [0.1, 3.3]);
});

await test("DSO150: the restore card names a threshold that differs", async () => {
    const { d, s } = dso();
    vertical(d, {});
    await settle();
    const mine = structuredClone(s);
    mine.inputs = s.inputs = 1;
    mine.lines = s.lines = 1;
    mine.channel[0].threshold = 0.8;
    assert.deepEqual(changes(s, mine), [{ what: "threshold", input: 0 }]);
    s.channel[0].threshold = 0.8004; // as the instrument tells it, in steps of its own
    assert.deepEqual(changes(s, mine), []);
    // without the line in use nothing hangs on it
    s.lines = mine.lines = 0;
    s.channel[0].threshold = undefined;
    assert.deepEqual(changes(s, mine), []);
});

// ------------------------------------------------------------------------------------------------ STM32F103

const F = Viewer.STM32F103_;
const horizontal = (d, patch = {}) => {
    const now = { ...d.horizontal, ...patch };
    d.onHorizontal(Object.assign(new F.Horizontal(), {
        mode: now.mode, rate_hz: now.rate_hz, length: now.length, with_logic: now.with_logic, acquire: now.acquire, pretrigger_permille: now.pretrigger,
    }));
};
const fronts = (d, ch, range, offset) => {
    const set = F.Vertical.set;
    d.onVertical(set.offset(set.input_range(set.channel(F.Vertical.EMPTY_PACK, ch), range), offset));
};
const trigger = (d, patch) => {
    const set = F.Trigger.set;
    let t = F.Trigger.EMPTY_PACK;
    for (const [key, value] of Object.entries({ ...d.triggering, ...patch })) t = set[key](t, value);
    d.onTrigger(t);
};
const calibration = uv => ({ front_end: false, raw_uv_per_code: new Array(16).fill(uv) });

/** A board as it starts, the panel of the page put on it. */
function f103() {
    const x = make("F103Device"), d = x.d;
    d.onCalibration(calibration(800));
    horizontal(d, { mode: 0, rate_hz: 1_000_000, length: 2000, with_logic: false, acquire: 0, pretrigger: 500 });
    for (const ch of [0, 1]) fronts(d, ch, 0, 2048);
    trigger(d, { mode: 0, source: 0, edge: 0, level: 2048, hysteresis: 24, logic_bit: 0, running: true });
    d.ready = true;
    x.s.level = 1;
    x.panel.push();
    // what the board answers to the orders: the rate it makes is not the one asked
    horizontal(d, { rate_hz: 987_654, length: d.sampled(x.s).length, pretrigger: d.pretrigger(x.s) });
    trigger(d, { ...d.aim(x.s), mode: x.s.triggerMode });
    return x;
}
/** From here on what the board tells is no answer to an order of this page. */
const later = d => { d.atBoard.order.until = 0; };

await test("STM32F103: the answers to the orders of the page move nothing", async () => {
    const { d, s, told } = f103(), was = structuredClone(s);
    later(d);
    horizontal(d); // a GetState of another program
    await settle();
    assert.deepEqual(told, []);
    assert.deepEqual(s, was);
});

await test("STM32F103: what another program sets is the screen's", async () => {
    const { d, s, out } = f103();
    later(d);
    out.length = 0;
    const slower = { ...s, timeDiv: s.timeDiv + 3 }, made = d.sampled(slower);
    horizontal(d, { rate_hz: made.rate, length: made.length });
    trigger(d, { mode: 1, edge: 1, level: 3000 });
    await settle();
    assert.equal(s.timeDiv, slower.timeDiv);
    assert.equal(s.position, slower.position);
    assert.equal(s.triggerMode, 1);
    assert.equal(s.edge, 1);
    assert.ok(Math.abs(s.level - 3000 * 800 / 1e6) < 1e-9, `${s.level}`);
    assert.deepEqual(out, []);
});

await test("STM32F103: a calibration writes anew the level of this page, not one another set", async () => {
    const own = f103();
    own.out.length = 0;
    own.d.onCalibration(calibration(400));
    assert.ok(own.out.includes("trigger"), `${own.out}`);

    const { d, s, out } = f103();
    later(d);
    trigger(d, { level: 3000 });
    await settle();
    out.length = 0;
    d.onCalibration(calibration(400));
    assert.ok(!out.includes("trigger"), `${out}`);
    assert.ok(Math.abs(s.level - 3000 * 400 / 1e6) < 1e-9, `${s.level}`);
    // and what its user turns afterwards does not bring the old level back
    d.time(s);
    assert.ok(!out.includes("trigger"), `${out}`);
});

await test("STM32F103: the logic line another program watches is taken and kept", async () => {
    const { d, s, panel, out } = f103();
    panel.setTime({ lines: 0b11 });
    horizontal(d, { with_logic: true, mode: 0, length: d.sampled(s).length, pretrigger: d.pretrigger(s) });
    later(d);
    out.length = 0;
    trigger(d, { source: 2, logic_bit: 5 });
    await settle();
    assert.equal(s.digital, true);
    assert.equal(s.logicBit, 5);
    assert.ok(s.lines >>> 5 & 1, `${s.lines}`);
    d.time(s); // what its user turns afterwards does not bring the old line back
    assert.ok(!out.includes("trigger"), `${out}`);
});

// ------------------------------------------------------------------------------------------------ STM32G4

const G = Viewer.STM32G474_;
const samplingTold = (d, patch = {}) => d.scope.onHorizontal(Object.assign(new G.Horizontal(), { ...d.scope.horizontal, ...patch }));
const gainTold = (d, input, gain) => d.scope.onVertical(G.Vertical.set.gain(G.Vertical.set.input(G.Vertical.EMPTY_PACK, input), gain));
const g4Trigger = (d, patch) => {
    const set = G.Trigger.set;
    let t = G.Trigger.EMPTY_PACK;
    for (const [key, value] of Object.entries({ ...d.scope.trigger, ...patch })) t = set[key](t, value);
    d.scope.onTrigger(t);
};
const wires = (d, mask) => {
    const p = new G.Wiring();
    p.joined_new(1).array()[0] = mask;
    d.scope.onWiring(p);
};
const zeros = (d, code) => { d.scope.calibration = { zero: new Array(19).fill(code), raw_uv_per_code: [] }; d.scope.emit("calibration", d.scope.calibration); };

function g4(link) {
    const x = make("G4Device", link), d = x.d;
    d.scope.onInfo({ vdda_mv: 3300 });
    d.scope.onHorizontal(Object.assign(new G.Horizontal(), {
        inputs: 2, logic: 0, rate_hz: 1_000_000, length: 2000, pretrigger_permille: 500, acquire: 0, overclock: 0,
    }));
    d.scope.onTrigger((() => {
        const set = G.Trigger.set;
        let t = G.Trigger.EMPTY_PACK;
        for (const [key, value] of Object.entries({ mode: 0, source: 1, digital: false, edge: 0, level: 2048, hysteresis: 60, logic_bit: 0, running: true }))
            t = set[key](t, value);
        return t;
    })());
    d.scope.onSubscription(G.Subscription.set.settings(G.Subscription.EMPTY_PACK, true));
    for (let i = 0; i < 19; i++) gainTold(d, i, 0);
    x.s.level = 1;
    x.panel.push();
    const asked = d.planned;
    samplingTold(d, { inputs: asked.inputs, logic: asked.logic, rate_hz: Math.round(asked.rate_hz * 1.0625), length: asked.length, pretrigger_permille: asked.pretrigger_permille });
    gainTold(d, x.s.source, d.gains[x.s.source]);
    g4Trigger(d, { source: x.s.source, level: d.levelCode(x.s), mode: x.s.triggerMode, hysteresis: d.hysteresis });
    return x;
}

await test("STM32G4: the answers to the orders of the page move nothing", async () => {
    for (const link of [0, 1]) {
        const { d, s, told } = g4(link), was = structuredClone(s);
        later(d);
        samplingTold(d);
        g4Trigger(d, {});
        await settle();
        assert.deepEqual(told, [], `link ${link}`);
        assert.deepEqual(s, was);
    }
});

await test("STM32G4: what another program sets is the screen's", async () => {
    const { d, s, out } = g4(1);
    later(d);
    out.length = 0;
    const made = d.made({ ...s, timeDiv: s.timeDiv + 3 });
    samplingTold(d, { rate_hz: made.rate_hz, length: made.length, pretrigger_permille: made.pretrigger_permille });
    gainTold(d, 1, 2);
    g4Trigger(d, { edge: 1, level: 3000 });
    const was = s.timeDiv;
    await settle();
    assert.equal(s.timeDiv, was + 3);
    assert.equal(s.edge, 1);
    assert.equal(d.range(s, 1), 2);
    assert.ok(Math.abs(s.level - 3000 * 3300 / 4095 / 1000) < 0.01, `${s.level}`);
    assert.deepEqual(out, []);
});

await test("STM32G4: the logic line another program watches is taken", async () => {
    const { d, s, out } = g4(1);
    later(d);
    out.length = 0;
    samplingTold(d, { logic: 0xFF });
    g4Trigger(d, { digital: true, logic_bit: 5 });
    await settle();
    assert.equal(s.digital, true);
    assert.equal(s.logicBit, 5);
    assert.deepEqual(out, []);
});

await test("STM32G4: a calibration or new wires write anew what this page set, not what another did", async () => {
    const own = g4(1);
    own.out.length = 0;
    zeros(own.d, 100);
    wires(own.d, 6);
    assert.deepEqual(own.out, ["trigger", "horizontal"]);

    const { d, s, out } = g4(1);
    later(d);
    g4Trigger(d, { level: 3000 });
    samplingTold(d, { rate_hz: 100_000 });
    await settle();
    out.length = 0;
    zeros(d, 100);
    wires(d, 6);
    assert.deepEqual(out, []);
    assert.ok(Math.abs(s.level - 2900 * 3300 / 4095 / 1000) < 0.01, `${s.level}`);
});

console.log(`${passed} passed`);
process.exit(0);
