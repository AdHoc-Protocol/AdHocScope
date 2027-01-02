// A page that comes to an instrument does not set it over what others have set ( core/panel.ts, Panel.arrive ): an
// instrument with keys of its own is never sent the panel the page has kept, a board only while it stands as it started.
// Every driver of core/drivers: `node test/arrive.test.mjs` in viewer/, esbuild from node_modules or from
// ESBUILD=<folder of the package>. The VDS3102, which knows who else is there, has its cases in vds3102.test.mjs too.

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
const { drivers, Panel, useProfile, defaults, Viewer } = page;

let passed = 0;
const test = async (name, run) => { await run(); passed++; console.log("ok  " + name); };

/** A device of every link, with what it would send collected by kind instead. */
function every() {
    return drivers.flatMap(driver => driver.links.map(link => make(driver, link)));
}
function make(driver, link) {
    const d = driver.create(link);
    useProfile(d.profile);
    const out = [], told = [];
    if (d.scope) d.scope.send = kind => out.push(kind); // the STM32G4: what it sends goes through its scope
    else { d.send = kind => out.push(kind); if (d.wish) d.wish = kind => out.push(kind); }
    d.on("panel", t => told.push(t));
    return { d, out, told, name: d.constructor.name };
}
/** The panel a page has kept: not what an instrument starts with. */
const kept = d => {
    useProfile(d.profile); // the panel is of one instrument at a time
    const s = defaults();
    s.timeDiv = 3;
    s.position = 40;
    s.triggerMode = 1;
    s.edge = 1;
    return s;
};
const stored = name => every().find(x => x.name === name) ?? assert.fail(name);
/** The boards and the VDS3102, which can tell that nobody has set them; the other instruments have keys of their own. */
const boards = new Set(["G4Device", "F103Device", "_Vds3102"]);

await test("an instrument with keys of its own is never sent the panel a page has kept", () => {
    let count = 0;
    for (const { d, out, name } of every()) {
        if (boards.has(name)) continue;
        count++;
        assert.equal(d.fresh, false, name);
        const panel = new Panel(() => d, kept(d));
        assert.equal(panel.arrive(), false, name);
        assert.deepEqual(out, [], name);
        // nor does its own picture set anything: the noise reject that stands is somebody's
        d.follow(0, 3);
        panel.follow(3);
        assert.deepEqual(out, [], name);
    }
    assert.equal(count, 9);
});

await test("and what its user then turns does go to it", () => {
    for (const { d, out, name } of every()) {
        if (boards.has(name)) continue;
        const panel = new Panel(() => d, kept(d));
        panel.arrive();
        out.length = 0;
        panel.setTime({ timeDiv: 5 });
        panel.setTrigger({ edge: 0 });
        assert.ok(out.includes("horizontal") && out.includes("trigger"), `${name}: ${out}`);
        assert.notEqual(d.theirNoise, true, name); // the noise reject is the page's from then on
    }
});

await test("DSO150: the scales it tells after that move no level", () => {
    const { d, out } = stored("Dso150Device");
    new Panel(() => d, kept(d)).arrive();
    d.ready = true;
    const range = () => {
        d.onVertical(Viewer.DSO150_.Vertical.set.input_range(Viewer.DSO150_.Vertical.EMPTY_PACK, 3));
        d.onInfo({});
    };
    range();
    assert.deepEqual(out, []);
    d.atKeys.guest = false; // the same report to a page whose panel the instrument has does move it
    range();
    assert.ok(out.includes("trigger"), `${out}`);
});

await test("FNIRSI 1013D: the gate of its counter is left as it is until something is set from the page", () => {
    const { d, out, name } = stored("F1013d");
    const panel = new Panel(() => d, kept(d));
    panel.arrive();
    d.told = true;
    const setup = Viewer.FNIRSI1013D_.CounterSetup;
    d.onCounterSetup(setup.set.gate(setup.EMPTY_PACK, Viewer.FNIRSI1013D_.CounterGate.Off));
    assert.deepEqual(out, [], name);
    panel.setTime({ timeDiv: 5 });
    assert.ok(out.includes("counter"), name);
});

// ------------------------------------------------------------------------------------------------ the boards

const F = Viewer.STM32F103_;
/** What an STM32F103 tells on a GetState; as it starts, `changed` apart. */
function f103(changed = {}) {
    const x = stored("F103Device"), d = x.d;
    const c = { mode: 0, rate_hz: 1_000_000, length: 2000, pretrigger_permille: 500, range: 0, level: 2048, running: true, source: 0, edge: 0, ...changed };
    d.onHorizontal(Object.assign(new F.Horizontal(), {
        mode: c.mode, rate_hz: c.rate_hz, length: c.length, with_logic: false, acquire: 0, pretrigger_permille: c.pretrigger_permille,
    }));
    for (const ch of [0, 1]) {
        const set = F.Vertical.set;
        d.onVertical(set.offset(set.input_range(set.channel(F.Vertical.EMPTY_PACK, ch), c.range), 2048));
    }
    const set = F.Trigger.set;
    let t = F.Trigger.EMPTY_PACK;
    t = set.mode(t, 0); t = set.source(t, c.source); t = set.edge(t, c.edge); t = set.level(t, c.level);
    t = set.hysteresis(t, 24); t = set.logic_bit(t, 0); t = set.running(t, c.running);
    d.onTrigger(t);
    x.out.length = 0; // what was sent while it was told
    return x;
}

await test("STM32F103 as it starts: the panel of the page is put back", () => {
    const { d, out } = f103();
    assert.equal(d.fresh, true);
    assert.equal(new Panel(() => d, kept(d)).arrive(), true);
    assert.ok(["horizontal", "trigger"].every(kind => out.includes(kind)), `${out}`);
});

await test("STM32F103 somebody has set: the screen takes what stands", () => {
    for (const changed of [{ rate_hz: 100_000 }, { level: 1000 }, { running: false }, { mode: 1 }]) {
        const { d, out, told } = f103(changed), s = kept(d);
        assert.equal(d.fresh, false, JSON.stringify(changed));
        assert.equal(new Panel(() => d, s).arrive(), false);
        d.follow(0, 3);
        d.ready = true;
        // other volts of a code: a page whose panel the instrument has would write the level anew
        const calibration = { front_end: false, raw_uv_per_code: new Array(16).fill(500) };
        d.onCalibration(calibration);
        assert.deepEqual(out, [], JSON.stringify(changed));
        const got = told[0];
        // of a level another set the screen takes what the code means now
        assert.ok(Math.abs(told.at(-1).trigger.level - (changed.level ?? 2048) * 500 / 1e6) < 0.001, `${told.at(-1).trigger.level}`);
        assert.equal(got.time.inputs, changed.mode === 1 ? 3 : 1);
        assert.equal(got.trigger.triggerMode, 0);
        assert.equal(got.trigger.edge, 0);
        // 100 kS/s of 2000 instants, the trigger in the middle: a screen of the time base that samples so
        const taken = { ...s, ...got.time };
        const made = d.sampled(taken);
        assert.ok(Math.abs(made.rate / (changed.rate_hz ?? 1e6) - 1) < 0.2, `${made.rate}`);
        assert.ok(Math.abs(got.trigger.level - ((changed.level ?? 2048) * 3300 / 4095 / 1000)) < 0.01, `${got.trigger.level}`);
        s.level = 1; // the control of the above: a level this page set is written anew
        d.push(s, true);
        out.length = 0;
        d.onCalibration({ front_end: false, raw_uv_per_code: new Array(16).fill(250) });
        assert.ok(out.includes("trigger"), `${JSON.stringify(changed)}: ${out}`);
    }
});

const G = Viewer.STM32G474_;
/** What an STM32G4 tells on a GetState: the gains come behind the subscription, as its firmware sends them. */
function g4(link, changed = {}) {
    const x = every().filter(y => y.name === "G4Device")[link], d = x.d, ready = [];
    d.on("ready", () => ready.push(1));
    const c = { rate_hz: 1_000_000, inputs: 2, level: 2048, gain: 0, running: true, ...changed };
    d.scope.onHorizontal(Object.assign(new G.Horizontal(), {
        inputs: c.inputs, logic: 0, rate_hz: c.rate_hz, length: 2000, pretrigger_permille: 500, acquire: 0, overclock: 0,
    }));
    const set = G.Trigger.set;
    let t = G.Trigger.EMPTY_PACK;
    t = set.mode(t, 0); t = set.source(t, 1); t = set.digital(t, false); t = set.edge(t, 0); t = set.level(t, c.level);
    t = set.hysteresis(t, 60); t = set.logic_bit(t, 0); t = set.running(t, c.running);
    d.scope.onTrigger(t);
    d.scope.onSubscription(G.Subscription.set.settings(G.Subscription.EMPTY_PACK, true));
    assert.deepEqual(ready, [], "waits for the gains");
    for (let i = 0; i < 19; i++) d.scope.onVertical(G.Vertical.set.gain(G.Vertical.set.input(G.Vertical.EMPTY_PACK, i), c.gain));
    assert.deepEqual(ready, [1]);
    x.out.length = 0;
    return x;
}

await test("STM32G4 as it starts: the panel of the page is put back", () => {
    for (const link of [0, 1]) {
        const { d, out } = g4(link);
        assert.equal(d.fresh, true, `link ${link}`);
        assert.equal(new Panel(() => d, kept(d)).arrive(), true);
        assert.ok(["horizontal", "trigger"].every(kind => out.includes(kind)), `${out}`);
    }
});

await test("STM32G4 somebody has set: the screen takes what stands", () => {
    for (const changed of [{ rate_hz: 100_000 }, { level: 1000 }, { running: false }, { gain: 1 }, { inputs: 10 }]) {
        const { d, out, told } = g4(1, changed);
        assert.equal(d.fresh, false, JSON.stringify(changed));
        assert.equal(new Panel(() => d, kept(d)).arrive(), false);
        d.follow(1, 3);
        d.scope.onWiring({ joined: undefined });
        assert.deepEqual(out, [], JSON.stringify(changed));
        const got = told.at(-1);
        assert.equal(got.time.inputs, changed.inputs ?? 2);
        assert.equal(got.trigger.source, 1);
        assert.ok(Math.abs(got.trigger.level - (changed.level ?? 2048) * 3300 / 4095 / 1000) < 0.01, `${got.trigger.level}`);
        d.push(kept(d), true); // the control of the above: new wires make a page plan its own sampling again
        out.length = 0;
        const wires = new G.Wiring();
        wires.joined_new(1).array()[0] = 6;
        d.scope.onWiring(wires);
        assert.ok(out.includes("horizontal"), `${JSON.stringify(changed)}: ${out}`);
    }
});

// ------------------------------------------------------------------------------------------------ the question

/** A panel on a device as the page has it: what the instrument tells is taken into it. */
const paged = (d, settings) => {
    const panel = new Panel(() => d, settings);
    d.on("panel", told => panel.take(told));
    return panel;
};

await test("nothing is asked where the panel goes in by itself, or where nothing was kept", () => {
    const { d } = f103(), own = paged(d, kept(d));
    own.arrive();
    assert.equal(own.asking, undefined);
    const other = f103({ rate_hz: 100_000 }), none = paged(other.d, kept(other.d));
    none.arrive(false);
    assert.equal(none.asking, undefined);
});

await test("asked: what would change is told, what was kept stays kept, and nothing is sent meanwhile", () => {
    const { d, out } = f103({ rate_hz: 100_000, level: 1000 }), mine = kept(d), was = structuredClone(mine);
    const panel = paged(d, mine);
    panel.arrive();
    const what = panel.asking.map(c => c.what);
    assert.ok(["timeDiv", "level", "triggerMode", "edge"].every(w => what.includes(w)), `${what}`);
    assert.equal(panel.settings.triggerMode, 0); // the screen shows what stands
    assert.deepEqual(panel.toStore, was);
    assert.deepEqual(panel.theirs, was);
    // the link is lost and comes again before an answer: the same panel is asked about
    panel.arrive();
    assert.deepEqual(panel.toStore, was);
    // run and stop set nothing of the panel: the question stays
    panel.setTrigger({ running: false });
    assert.ok(panel.asking.length);
    assert.deepEqual(out, ["trigger"]);
});

await test("asked, and the answer is mine: it goes in at once", () => {
    const { d, out } = f103({ rate_hz: 100_000 }), was = kept(d), panel = paged(d, kept(d));
    panel.arrive();
    panel.restore(true);
    assert.ok(["horizontal", "trigger"].every(kind => out.includes(kind)), `${out}`);
    assert.equal(panel.asking, undefined);
    for (const k of ["timeDiv", "position", "triggerMode", "edge", "level"]) assert.equal(panel.settings[k], was[k], k);
    assert.deepEqual(panel.toStore, panel.settings);
});

await test("asked, and the answer is the current ones: what stands is the panel from then on", () => {
    const { d, out } = f103({ rate_hz: 100_000 }), panel = paged(d, kept(d));
    panel.arrive();
    panel.keep();
    assert.equal(panel.asking, undefined);
    assert.equal(panel.toStore, panel.settings);
    panel.restore(true); // nothing waits any more
    assert.deepEqual(out, []);
});

await test("whoever turns something has answered", () => {
    for (const turn of [p => p.setTime({ timeDiv: 5 }), p => p.setChannel(0, { voltsDiv: 4 }), p => p.setTrigger({ edge: 1 }), p => p.push()]) {
        const { d } = f103({ rate_hz: 100_000 }), panel = paged(d, kept(d));
        panel.arrive();
        assert.ok(panel.asking.length);
        turn(panel);
        assert.equal(panel.asking, undefined, `${turn}`);
    }
});

await test("a board that stands as the person left it: nothing differs", () => {
    const x = stored("F103Device"), mine = kept(x.d);
    mine.triggerMode = 0; // ( as it starts, but for what the person had set )
    const { rate, length, screen } = x.d.sampled(mine);
    const { d } = f103({
        rate_hz: rate, length, pretrigger_permille: Math.round(mine.position / 300 * rate * screen / length * 1000),
        edge: mine.edge, level: x.d.levelCode(mine),
    });
    const panel = paged(d, structuredClone(mine));
    assert.equal(panel.arrive(), false);
    assert.deepEqual(panel.asking, []);
});

await test("every instrument with keys of its own can be asked about, and takes the panel on yes", () => {
    for (const { d, out, name } of every()) {
        if (boards.has(name)) continue;
        const panel = paged(d, kept(d));
        panel.arrive();
        assert.ok(panel.asking !== undefined && d.standing === undefined, name);
        panel.restore(true);
        assert.ok(out.includes("trigger") && out.includes("horizontal"), `${name}: ${out}`);
    }
});

await test("the VDS3102 names who else is connected", () => {
    const { d, out } = stored("_Vds3102"), D = Viewer.VDS3102_;
    const who = new D.Clients(), line = (you, kind, address) => Object.assign(new D.Client(), { kind, you, address, seconds: 60 });
    who.set_since_start = false;
    who.list = [line(true, 2, 0x0A000002), line(false, 2, 0x0A000003), line(false, 0, 0)];
    d.onClients(who);
    d.onHorizontal(D.Horizontal.set.time_base(D.Horizontal.EMPTY_PACK, 12));
    out.length = 0;
    const panel = paged(d, kept(d));
    assert.equal(panel.arrive(), false);
    assert.deepEqual(d.standing.others.map(o => [o.kind, o.address]), [["web", 0x0A000003], ["usb", undefined]]);
    assert.ok(panel.asking.some(c => c.what === "timeDiv"));
    assert.deepEqual(out, []);
});

console.log(`${passed} passed`);
process.exit(0);
