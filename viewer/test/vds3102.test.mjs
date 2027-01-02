// What the driver of the OWON VDS3102 makes of what the instrument tells, and what it asks of it, without one: the
// record memory kept whole in a data file and read back, peak detect pairs, a delayed sweep, alternate triggering, the
// thresholds of the slope trigger, the frequency of each input, a zero the instrument limits, a stopped record,
// refusals, what the settings hide, and the parts in detail, history, mask test and generator of a newer firmware: `node test/vds3102.test.mjs` in viewer/, esbuild from node_modules or
// from ESBUILD=<folder of the package>. The generated code must be there ( common/typescript/protocol/Viewer ).

import assert from "node:assert/strict";
import { crc32 } from "node:zlib";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const root = path.dirname(fileURLToPath(import.meta.url));
const esbuild = await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib/main.js")).href : "esbuild");
const built = await esbuild.build({
    stdin: {
        contents: `export * from "./files.ts"; export * from "./panel.ts";
            export { driver } from "./drivers/vds3102.ts";
            export { hasFeatures } from "./drivers/vds3102-features.ts";
            export { maskOf, MASK_COLUMNS } from "./mask.ts";
            export { default as Viewer } from "../../common/typescript/protocol/Viewer/gen/Viewer";`,
        resolveDir: path.join(root, "../core"), loader: "ts",
    },
    bundle: true, platform: "node", format: "esm", write: false, logLevel: "warning",
});
const page = await import("data:text/javascript;base64," + Buffer.from(built.outputFiles[0].text).toString("base64"));
const { hasFeatures, maskOf, MASK_COLUMNS, writeFrames, readFile, driver, useProfile, defaults, Viewer } = page;
const D = Viewer.VDS3102_;

const fresh = () => { const d = driver.create(driver.links[0]); useProfile(d.profile); return d; };
const heard = (d, event) => { const all = []; d.on(event, a => all.push(a)); return all; };
let passed = 0;
const test = async (name, run) => { await run(); passed++; console.log("ok  " + name); };
/** What the driver would send, by kind: the packs it wishes and the commands. */
const sent = d => { const all = []; d.wish = (kind, empty, change) => all.push([kind, change(d.wishes.get(kind) ?? empty())]); d.send = kind => all.push([kind]); return all; };
const setting = (d, name) => d.service.settings().find(x => x.name === name);

await test("what the screen can ask of the instrument", () => {
    const p = fresh().profile, at = mv => p.offsetLimit(p.vdiv_mv.indexOf(mv)) * mv / 25 / 1000;
    assert.equal(at(2), 1);
    assert.equal(at(100), 1);
    assert.equal(at(200), 50);
    assert.equal(at(5000), 50);
    assert.deepEqual([...p.positionSpan], [-449_999_850, 45_000_150]);
});

/** The record memory as the instrument sends it: of every channel a start and the codes in pieces. */
function memory(d, samples, triggerAt, pairs = false, code = (i, channel) => (i + channel) % 251 - 125) {
    d.memory = { heads: [], codes: [], got: [] };
    for (const channel of [0, 1]) {
        const start = new D.MemoryStart();
        Object.assign(start, { channel, samples, tick_hz: 1e9, period: 4, start: -triggerAt * 4, nv_per_code: 4e6, zero_q8: 0, frequency_hz: 1000, pairs });
        d.onMemoryStart(start);
        for (let offset = 0; offset < samples; offset += 4096) {
            const data = new D.MemoryData();
            data.offset = offset;
            const codes = data.codes_new(Math.min(4096, samples - offset)).array();
            for (let i = 0; i < codes.length; i++) codes[i] = code(offset + i, channel);
            d.onMemoryData(data);
        }
    }
    const frames = heard(d, "frame");
    d.showMemory(d.memory);
    return frames[0];
}

await test("the record memory is kept whole in a data file, and read back as one frame", () => {
    const d = fresh(), samples = 3_000_000, frame = memory(d, samples, 1000);
    assert.equal(frame.volts[0].length, samples);
    assert.equal(frame.captures(() => 1).length, 3); // 16 blocks of 64 Ki an input in each
    assert.ok(d.info().includes("CH2 1000 Hz"));

    const whole = readFile(writeFrames([frame], { profile: d.profile }, undefined, true), d.profile);
    assert.equal(whole.frames.length, 1);
    const back = whole.frames[0];
    assert.equal(back.triggerIndex, 1000);
    for (const ch of [0, 1]) {
        assert.equal(back.volts[ch].length, samples);
        for (const i of [0, 999, 1_048_575, 1_048_576, 2_097_152, samples - 1]) assert.equal(back.volts[ch][i], frame.volts[ch][i], `CH${ch + 1} ${i}`);
    }
    // read back, it is written whole again
    assert.equal(readFile(writeFrames([back], { profile: d.profile }, undefined, true), d.profile).frames[0].volts[1].length, samples);
    // where one capture is wanted, it is the one around the trigger
    assert.equal(readFile(writeFrames([frame], { profile: d.profile }), d.profile).frames[0].volts[0].length, 1_048_576);
});

await test("a delayed sweep: the trigger before the record", () => {
    const frame = memory(fresh(), 10_000, -5_000_000);
    assert.equal(frame.triggerIndex, -5_000_000);
});

/** What the instrument says of who is there, and then its settings, as after a GetState. */
function standing(d, { touched = false, others = 0 } = {}) {
    const who = new D.Clients(), line = you => Object.assign(new D.Client(), { kind: 1, you });
    who.set_since_start = touched;
    who.list = [line(true), ...Array.from({ length: others }, () => line(false))];
    d.onClients(who);
    d.onVertical(D.Vertical.set.on(D.Vertical.set.volts_div(D.Vertical.set.zero(D.Vertical.set.channel(D.Vertical.EMPTY_PACK, 0), -63), 7), true));
    d.onHorizontal(D.Horizontal.set.time_base(D.Horizontal.EMPTY_PACK, 12));
}

await test("a page that comes to an instrument somebody else holds takes what stands and writes nothing", () => {
    // the last: behind a gateway the instrument counts the gateway as one, whoever watches through it
    for (const how of [{ others: 1 }, { others: 1, touched: true }, { touched: true, gateway: true }]) {
        const d = fresh(), s = defaults(), told = heard(d, "panel"), out = sent(d);
        standing(d, how);
        assert.equal(new page.Panel(() => d, s).arrive(true, how.gateway), false, JSON.stringify(how));
        assert.deepEqual(out, [], JSON.stringify(how));
        const got = told.at(-1);
        assert.equal(got.channels[0].voltsDiv, 7);
        assert.equal(got.channels[0].offset, -63);
        assert.equal(got.time.timeDiv, 12);
        // its own picture does not set the noise reject either, until the signal changes
        d.triggering.hysteresis = 30;
        d.follow(s.source, 4);
        assert.deepEqual(out, [], JSON.stringify(how));
    }
});

await test("with nobody else there the page puts its own panel back, whatever was set before", () => {
    for (const how of [{}, { touched: true }, { gateway: true }]) {
        const d = fresh(), s = defaults(), out = sent(d);
        standing(d, how);
        s.timeDiv = 9;
        assert.equal(new page.Panel(() => d, s).arrive(true, how.gateway), true, JSON.stringify(how));
        assert.equal(D.Horizontal.get.time_base(out.find(([kind]) => kind === "horizontal")[1]), 9);
    }
});

await test("a page the instrument serves asks once where a gateway of its computer is, and follows what it is told", () => {
    const info = (d, firmware) => { const p = new D.Info(); p.firmware = firmware; p.languages = 0; d.onInfo(p); };
    const line = (kind, you) => Object.assign(new D.Client(), { kind, you });
    const who = (d, kind) => { const p = new D.Clients(); p.set_since_start = false; p.list = [line(kind, true), line(D.LinkKind.TCP, false)]; d.onClients(p); };
    for (const [firmware, kind, asks] of [["adhoc 1.2, Jan  1 2027", D.LinkKind.Web, 1], ["adhoc 1.1, Jan  1 2027", D.LinkKind.Web, 0],
        ["adhoc 1.2, Jan  1 2027", D.LinkKind.TCP, 0], ["adhoc 2.0, Jan  1 2027", D.LinkKind.Web, 1]]) {
        const d = fresh(), out = sent(d);
        info(d, firmware);
        who(d, kind);
        d.onDone(Viewer.GetState.__id);
        who(d, kind); // told again when one comes or goes
        assert.equal(out.filter(([k]) => k === "gateway").length, asks, `${firmware} ${kind}`);
    }
    const d = fresh(), answer = new D.GatewayAt();
    answer.port = 8510;
    d.onGatewayAt(answer);
    assert.equal(d.gateway, 8510);
    d.onGatewayAt(new D.GatewayAt());
    assert.equal(d.gateway, undefined);
});

await test("the trigger may stand off the screen", () => {
    const d = fresh();
    d.push(defaults(), true); // nothing is taken from the instrument before the panel of the page went to it
    const told = heard(d, "panel");
    d.atKeys.sent("position", 150);
    let horizontal = D.Horizontal.set.position(D.Horizontal.EMPTY_PACK, 500 + 100_000);
    d.onHorizontal(horizontal);
    d.atKeys.flush();
    assert.equal(told.at(-1).time.position, -30_000);
});

/** A device with both inputs, alternate triggering: CH1 on an edge, CH2 on a pulse. */
function alternate() {
    const d = fresh(), s = defaults();
    s.inputs = 3;
    d.push(s, true);
    d.triggering.alternate = true;
    d.numbers = [{ kind: 0, slope: 0, level: 10 }, { kind: 3, pulseCondition: 4, level: -60, width: 7 }];
    s.triggerType = 0;
    s.level = (10 - s.channel[0].offset) * 0.02; // 500 mV a division: 20 mV a unit
    return { d, s };
}

await test("turning alternate triggering to the other input brings its settings, and writes none", () => {
    const { d, s } = alternate(), told = heard(d, "panel");
    d.wishes.clear();
    d.pending.clear();
    s.source = 1;
    d.trigger(s, {});
    assert.equal(d.wishes.size, 0);
    const { trigger } = told[0];
    assert.equal(trigger.triggerType, 3);
    assert.equal(trigger.edge, 1); // a negative pulse
    assert.equal(Math.round(trigger.level / 0.02 + s.channel[1].offset), -60);
    assert.deepEqual(d.numbers[1], { kind: 3, pulseCondition: 4, level: -60, width: 7 });
});

await test("a threshold set by hand stays, the level goes between the two", () => {
    const d = fresh(), s = defaults();
    d.push(s, true);
    d.numbers = [0, 1].map(() => ({ kind: 2, upper: 20, lower: -20, slopeCondition: 0 }));
    s.triggerType = 2;
    const told = heard(d, "panel");
    d.wishes.clear();
    // volts at the tip: 500 mV a division is 20 mV a code, the zero 75 codes below the middle
    const volts = code => (code - s.channel[0].offset) * 0.02;
    assert.ok(Math.abs(setting(d, "Upper threshold").value - volts(20)) < 1e-9);
    setting(d, "Upper threshold").set(volts(61));
    assert.equal(d.numbers[0].upper, 61);
    s.level = told[0].trigger.level; // as the page takes it
    d.trigger(s, {});
    assert.deepEqual([d.numbers[0].upper, d.numbers[0].lower], [61, -20]);
});

await test("pulse width, slope time and holdoff are any whole number of their units", () => {
    const d = fresh();
    d.push(defaults(), true);
    const set = name => d.service.settings().find(x => x.name === name);
    set("Pulse width").set(1.23e-6);
    assert.equal(d.numbers[0].width, 123);
    set("Slope time").set(10e-9);
    assert.equal(d.numbers[0].time, 1);
    set("Holdoff").set(0.25);
    assert.equal(d.numbers[0].holdoff, 2_500_000);
});

await test("each input has its own frequency, none while it is off", () => {
    const d = fresh(), told = heard(d, "counter");
    for (const [channel, hertz] of [[0, 1_000_000], [1, 2_500_000]]) {
        const p = new Viewer.CounterReading();
        p.channel = channel;
        p.hertz = hertz;
        d.onCounter(p);
    }
    assert.deepEqual(told.map(r => r.channel), [0, 1]);
    d.onVertical(D.Vertical.set.on(D.Vertical.set.channel(D.Vertical.EMPTY_PACK, 1), false));
    assert.equal(told.at(-1).hertz, 0);
    d.onVertical(D.Vertical.set.on(D.Vertical.set.channel(D.Vertical.EMPTY_PACK, 1), true));
    assert.equal(Viewer.Frequency.toNumber(told.at(-1).hertz), 2500);
});

await test("the record memory of peak detect is pairs, never cut, and reads back as pairs", () => {
    const d = fresh(), samples = 3_000_000;
    // peak detect asked for now says nothing of the record: its head does
    d.horizontal.acquire = 2;
    assert.equal(memory(d, 4096, 100).peak, false);
    d.horizontal.acquire = 0;
    const frame = memory(d, samples, 1001, true, i => i % 2 ? 50 : -50);
    assert.equal(frame.peak, true);
    assert.equal(frame.triggerIndex, 1000); // the lowest of a pair
    assert.equal(d.record.length, samples);
    assert.ok(Math.abs(d.record.rate_hz - 1e9 / 4 / 2) < 1);
    const one = readFile(writeFrames([frame], { profile: d.profile }), d.profile).frames[0];
    assert.equal(one.peak, true);
    assert.ok(one.volts[0][0] < 0 && one.volts[0][1] > 0, "a pair was cut");
    const whole = readFile(writeFrames([frame], { profile: d.profile }, undefined, true), d.profile).frames[0];
    assert.equal(whole.peak, true);
    assert.equal(whole.volts[1].length, samples);
});

await test("a zero the instrument does not reach: the page is put where it went, once the knob rests", () => {
    const d = fresh(), s = defaults();
    d.push(s, true);
    const told = heard(d, "panel");
    d.wishes.clear();
    s.channel[0].offset = 2000;
    d.channel(s, 0, {});
    assert.equal(D.Vertical.get.zero(d.wishes.get("vertical0")), 2000);
    d.onVertical(D.Vertical.set.zero(D.Vertical.set.channel(D.Vertical.EMPTY_PACK, 0), 290));
    assert.ok(!told.some(x => x.channels), "not while the knob is turned");
    d.atKeys.flush();
    assert.equal(told.at(-1).channels[0].offset, 290);
});

await test("a stopped record is left stopped by a page that comes, and read by the inputs it holds", async () => {
    const d = fresh(), s = defaults();
    d.onAcquisition(D.Acquisition.set.running(D.Acquisition.EMPTY_PACK, false));
    const out = sent(d);
    d.push(s, true);
    assert.equal(D.Acquisition.get.running(out.find(([kind]) => kind === "run")[1]), false);
    d.push(s, true); // a later one is the user's
    assert.equal(D.Acquisition.get.running(out.filter(([kind]) => kind === "run").at(-1)[1]), true);
    // the record holds CH2 alone, whatever is on now
    d.sendRun(false);
    const capture = new Viewer.Capture();
    capture.tick_hz = 1e9;
    capture.record = 7;
    const block = capture.blocks_new(1)[0] = new Viewer.Block(), slot = block.slots_new(1)[0] = new Viewer.Slot();
    slot.channel = 1;
    d.onCapture(capture);
    let asked;
    d.done = async () => { asked = d.memory.asked; throw new Error("refused"); };
    await assert.rejects(d.readMemory(), /refused/);
    assert.equal(asked, 2);
});

await test("the end of the answer to GetState is the whole of the instrument", () => {
    const d = fresh();
    let ready = 0;
    d.on("ready", () => ready++);
    d.onDone(Viewer.AutoSet.__id);
    assert.equal(ready, 0);
    d.onDone(Viewer.GetState.__id);
    d.onDone(Viewer.GetState.__id);
    assert.equal(ready, 1);
});

await test("refusals are said in the words of the page, one of a kind, and the settings are asked for anew", () => {
    const d = fresh(), said = heard(d, "problem"), out = sent(d);
    const problem = (fault, text) => Object.assign(new Viewer.Problem(), { fault, text });
    for (let i = 0; i < 5; i++) d.onProblem(problem(Viewer.Fault.Busy, "autoset or calibration runs"), D.Vertical.__id);
    assert.deepEqual(said, ["The instrument is busy with an auto set or a calibration"]);
    assert.ok(out.some(([kind]) => kind === "state"));
    d.onProblem(problem(Viewer.Fault.Conflict, "something new"), 0);
    assert.equal(said.at(-1), "something new");
    // a viewer too many is told so, and asks nothing on the link that is about to close
    out.length = 0;
    d.onProblem(problem(Viewer.Fault.Busy, "the instrument already serves as many viewers over the LAN as it can"), D.Subscription.__id);
    assert.equal(said.at(-1), "The instrument already serves as many viewers over the network as it can");
    assert.equal(out.length, 0);
});

await test("the sheet of the trigger holds what its kind has, the connector says why it is no output", () => {
    const d = fresh(), s = defaults();
    d.push(s, true);
    const shown = () => d.service.settings().filter(x => x.place === "trigger" && !x.hidden).map(x => x.name);
    d.numbers = [{ kind: D.TriggerKind.Edge }, {}];
    assert.deepEqual(shown(), []);
    d.numbers = [{ kind: D.TriggerKind.Video }, {}];
    assert.deepEqual(shown(), ["Video standard", "Video sync"]);
    d.numbers[0].sync = D.VideoSync.LineNumber;
    assert.ok(shown().includes("Video line"));
    assert.equal(setting(d, "Sync connector").off, undefined);
    const told = heard(d, "panel");
    d.wishes.clear();
    d.externalTrigger.set(true);
    assert.equal(d.externalTrigger.on, true);
    // that input triggers on an edge only
    assert.equal(D.Trigger.get.kind(d.wishes.get("trigger0")), D.TriggerKind.Edge);
    assert.equal(told.at(-1).trigger.triggerType, D.TriggerKind.Edge);
    assert.deepEqual(setting(d, "Sync connector").off, [1, 2]);
    assert.ok(setting(d, "Sync connector").why);
    d.externalTrigger.set(false);
    assert.equal(d.externalTrigger.on, false);
});

/** The kind `kind` chosen on the page, the level at the code `level` of CH1. */
function chosen(d, s, kind, level) {
    s.triggerType = kind;
    s.level = (level - s.channel[s.source].offset) * 0.02; // 500 mV a division: 20 mV a code
    d.trigger(s, {});
}

await test("runt, window and dropout are kinds of the page with packs of their own", () => {
    const d = fresh(), s = defaults();
    d.push(s, true);
    assert.deepEqual(d.profile.trigger_types, ["Edge", "Video", "Slope", "Pulse", "Runt", "Window", "Dropout"]);
    const runt = () => d.wishes.get("runt"), R = D.RuntTrigger.get;
    d.wishes.clear();
    chosen(d, s, 4, 30);
    assert.equal(R.on(runt()), true);
    assert.equal(Math.round((R.upper(runt()) + R.lower(runt())) / 2), 30);
    assert.ok(R.upper(runt()) > R.lower(runt()));
    assert.ok(!d.wishes.has("trigger0") || !D.Trigger.hasValue.kind(d.wishes.get("trigger0")), "not a kind of the Trigger pack");
    assert.ok(d.triggerNote);
    assert.equal(d.noSlope, false);
    d.wishes.clear();
    chosen(d, s, 6, -40);
    assert.equal(D.DropoutTrigger.get.on(d.wishes.get("dropout")), true);
    assert.equal(D.DropoutTrigger.get.level(d.wishes.get("dropout")), -40);
    assert.equal(d.noSlope, true);
    assert.equal(d.triggerBand(s), undefined);
    d.wishes.clear();
    chosen(d, s, 0, 0);
    assert.equal(D.Trigger.get.kind(d.wishes.get("trigger0")), D.TriggerKind.Edge);
    assert.equal(D.DropoutTrigger.get.on(d.wishes.get("dropout")), false);
    assert.equal(d.triggerNote, undefined);
});

await test("the thresholds of a window on the screen: dragged, they do not cross, and the level goes between", () => {
    const d = fresh(), s = defaults(), told = heard(d, "panel"), volts = code => (code - s.channel[0].offset) * 0.02;
    d.push(s, true);
    chosen(d, s, 5, 0);
    const [upper, lower] = d.triggerBand(s);
    assert.ok(Math.abs(upper - volts(20)) < 1e-9 && Math.abs(lower - volts(-20)) < 1e-9);
    d.wishes.clear();
    d.setTriggerBand(s, 0, volts(-50));
    const w = d.wishes.get("window"), W = D.WindowTrigger.get;
    assert.deepEqual([W.upper(w), W.lower(w)], [-50, -51]);
    d.atKeys.flush();
    assert.ok(Math.abs(told.at(-1).trigger.level - volts(Math.round(-101 / 2))) < 0.03);
    setting(d, "Window trigger on").set(1);
    assert.equal(D.WindowTrigger.get.enter(d.wishes.get("window")), true);
});

await test("a qualified trigger told by the instrument is the kind of the screen, until it is told off", () => {
    const d = fresh(), told = heard(d, "panel"), kinds = () => told.flatMap(x => x.trigger?.triggerType ?? []);
    d.push(defaults(), true); // nothing is taken from the instrument before the panel of the page went to it
    d.atKeys.flush();
    let p = D.DropoutTrigger.set.on(D.DropoutTrigger.EMPTY_PACK, true);
    p = D.DropoutTrigger.set.level(D.DropoutTrigger.set.time(p, 100_000), 10);
    d.onDropout(p);
    d.atKeys.flush();
    assert.equal(kinds().at(-1), 6);
    assert.equal(setting(d, "Dropout time").value, 1e-3);
    // what the input keeps in the Trigger pack does not take its place
    const t = new D.Trigger();
    D.Trigger.set.channel(t, 0);
    D.Trigger.set.kind(t, D.TriggerKind.Edge);
    d.onTrigger(t);
    d.atKeys.flush();
    assert.equal(kinds().at(-1), 6);
    d.onDropout(D.DropoutTrigger.set.on(D.DropoutTrigger.EMPTY_PACK, false));
    d.atKeys.flush();
    assert.equal(kinds().at(-1), D.TriggerKind.Edge);
});

await test("high resolution is asked for, and told", () => {
    const d = fresh();
    d.push(defaults(), true);
    setting(d, "High resolution").set(true);
    assert.equal(D.HighResolution.get.on(d.wishes.get("hires")), true);
    d.onHighResolution(D.HighResolution.set.on(D.HighResolution.EMPTY_PACK, false));
    assert.equal(!!setting(d, "High resolution").on, false);
});

/** A stored viewer page as tools/web_page.py packs it. */
function packedPage(bytes) {
    const image = Buffer.alloc(32 + bytes);
    for (let i = 32; i < image.length; i++) image[i] = i * 7 + (i >> 9);
    image.writeUInt32LE(0x47504557, 0); // "WEPG"
    image.writeUInt16LE(32, 4);
    image.writeUInt16LE(1, 6);
    image.writeUInt32LE(bytes, 8);
    image.writeUInt32LE(crc32(image.subarray(32)), 12);
    image.writeUInt32LE(crc32(image.subarray(0, 28)), 28);
    return new Uint8Array(image);
}
const firmwareImage = length => {
    const image = new Uint8Array(length).map((_, i) => i * 13);
    image.set([0x6b, 0, 0, 0xea]);
    return image;
};

/** A device whose line takes every pack and answers as `answer` says, a little later. */
function updating(answer) {
    const d = fresh(), line = { packs: [], onTheWay: 0, most: 0, progress: [] };
    d.send = () => { };
    d.conn = { ext_connection: { isOpen: true }, transmitter: { sending_put: pack => {
        line.packs.push(pack);
        if (pack instanceof D.UpdateData) line.most = Math.max(line.most, ++line.onTheWay);
        setTimeout(() => answer(d, pack, line), 1);
        return true;
    } } };
    return { d, line };
}
const taken = (d, pack, line) => {
    if (pack instanceof D.UpdateData) { line.onTheWay--; d.onDone(D.UpdateData.__id); }
    else if (pack === D.UpdateWrite.HANDLER) d.onDone(D.UpdateWrite.__id);
};
const pieces = line => Buffer.concat(line.packs.filter(p => p instanceof D.UpdateData).map(p => Buffer.from(p.data.array().slice(0, p.data.size))));

await test("a viewer page goes in pieces, four on the way at most, and the instrument goes on", async () => {
    const { d, line } = updating(taken), image = packedPage(100_000), firmware = d.service.firmware;
    assert.equal(firmware.refuse(image), undefined);
    assert.equal(firmware.kind(image), "Viewer page");
    assert.deepEqual(await firmware.send(image, share => line.progress.push(share)), { keeps: true });
    const [begin] = line.packs;
    assert.deepEqual([begin.target, begin.length, begin.crc32], [D.FlashTarget.ViewerPage, image.length, crc32(image)]);
    assert.ok(line.most <= 4, `${line.most} on the way`);
    assert.deepEqual(line.packs.filter(p => p instanceof D.UpdateData).map(p => p.offset), Array.from({ length: 25 }, (_, i) => i * 4096));
    assert.ok(pieces(line).equals(Buffer.from(image)), "the image is not what was sent");
    assert.equal(line.packs.at(-1), D.UpdateWrite.HANDLER);
    assert.equal(line.progress.at(-1), 1);
    assert.equal(line.progress.filter(p => p >= 1).length, 1, "writing is said once");
});

await test("a firmware is written, then the instrument is restarted", async () => {
    const { d, line } = updating(taken), image = firmwareImage(600_001);
    assert.equal(d.service.firmware.kind(image), "Firmware");
    assert.deepEqual(await d.service.firmware.send(image, () => { }), { back: 8000 });
    assert.equal(line.packs[0].target, D.FlashTarget.Firmware);
    assert.equal(line.packs.at(-2), D.UpdateWrite.HANDLER);
    assert.equal(line.packs.at(-1), Viewer.Restart.HANDLER);
    assert.ok(pieces(line).equals(Buffer.from(image)));
});

await test("a refused update ends, in the words of the page, and nothing more of it is sent", async () => {
    const { d, line } = updating((d, pack) => {
        if (!(pack instanceof D.UpdateBegin)) return;
        const problem = new Viewer.Problem();
        problem.text = "updates over the LAN need keys made over the USB cable";
        d.onProblem(problem, D.UpdateBegin.__id);
    });
    const said = heard(d, "problem");
    await assert.rejects(d.service.firmware.send(packedPage(100_000), () => { }), /Over the LAN an update needs keys made over the USB cable/);
    assert.ok(line.packs.length <= 5, "four pieces at most before the answer");
    assert.equal(said.length, 0, "said by the key that asked, not a second time");
    assert.equal(d.upload, undefined);
    // the next one is not held back by the one that failed
    d.conn.transmitter.sending_put = pack => { setTimeout(() => taken(d, pack, { onTheWay: 0 }), 1); return true; };
    assert.deepEqual(await d.service.firmware.send(packedPage(50), () => { }), { keeps: true });
});

await test("new keys for the LAN link: only public keys cross it, and the instrument's refusals are said", async () => {
    const viewer = new Uint8Array(32).fill(7), offered = new Uint8Array(32).fill(9);
    const { d, line } = updating((d, pack) => {
        if (pack instanceof D.PairKeys) {
            const offer = new D.PairOffer();
            offer.instrument_public = offered.slice();
            d.onPairOffer(offer);
        } else if (pack instanceof D.PairCommit) d.onDone(D.PairCommit.__id);
        else if (pack === D.ClearKeys.HANDLER) {
            const problem = new Viewer.Problem();
            problem.text = "removing the keys over the LAN takes an encrypted link";
            d.onProblem(problem, D.ClearKeys.__id);
        }
    });
    d.connected = true;
    d.send = (kind, make) => make(d.conn); // the requests of the driver go straight to the line here
    const security = d.service.security, got = await security.offer(viewer);
    assert.deepEqual(Array.from(got), Array.from(offered));
    await security.commit(got);
    assert.deepEqual(line.packs.map(p => p.constructor), [D.PairKeys, D.PairCommit]);
    assert.deepEqual(Array.from(line.packs[0].viewer_public), Array.from(viewer));
    assert.deepEqual(Array.from(line.packs[1].instrument_public), Array.from(offered));
    await assert.rejects(security.clear(), /only over an encrypted link/);
    const state = new D.Security();
    Object.assign(state, { lan: D.LanSecurity.Encrypted, over_cable: false, lan_keys: true });
    d.onSecurity(state);
    assert.deepEqual([security.told().lan, security.told().cable, security.told().madeOverLan], ["encrypted", false, true]);
});

await test("only what the instrument takes is offered to it", () => {
    const d = fresh(), refuse = image => d.service.firmware.refuse(image), no = "This is neither a firmware nor a viewer page of this instrument";
    assert.equal(refuse(firmwareImage(0x472c8)), undefined);
    assert.equal(refuse(firmwareImage(0x17fffe)), undefined);
    assert.equal(refuse(firmwareImage(0x472c7)), no);
    assert.equal(refuse(firmwareImage(0x17ffff)), no);
    assert.equal(refuse(new Uint8Array(600_000)), no);
    assert.equal(refuse(new Uint8Array(3)), no);
    const page = packedPage(1000);
    assert.equal(refuse(page), undefined);
    for (const at of [4, 12, 28, 500]) {
        const bad = page.slice();
        bad[at] ^= 1;
        assert.equal(refuse(bad), no, `byte ${at}`);
    }
    assert.equal(refuse(page.subarray(0, 1000)), no, "cut short");
});

await test("a silent instrument is asked for its state, and one that stays silent is let go", () => {
    const d = fresh(), packs = sent(d), dropped = [];
    d.drop = why => dropped.push(why);
    d.heard = d.said = 1000;
    d.watch(6000);
    assert.equal(packs.length, 0);
    d.watch(11_000); // ten seconds without a byte: the state is asked for
    assert.deepEqual(packs.map(p => p[0]), ["state"]);
    d.heard = 12_000; // it answers
    d.watch(16_000);
    assert.deepEqual([packs.length, dropped.length], [1, 0]);
    d.watch(26_000); // silent again, and there has been nothing to say for a while either
    d.watch(31_000);
    assert.deepEqual([packs.map(p => p[0]), dropped], [["state", "state"], []]);
    d.watch(36_000);
    assert.deepEqual(dropped, ["The instrument does not answer"]);
});

await test("the packs of a newer firmware go to it alone", () => {
    assert.ok(hasFeatures("adhoc 1.1, Dec 31 2026"));
    assert.ok(hasFeatures("adhoc 1.2, Jan  2 2027"));
    assert.ok(!hasFeatures("adhoc 1.1, Dec 30 2026"));
    assert.ok(!hasFeatures("V3.0"));
    assert.ok(!hasFeatures(undefined));
    const d = fresh(), packs = sent(d);
    d.features.ready("adhoc 1.0, Dec 30 2026");
    assert.equal(d.details, undefined);
    assert.equal(d.service.history.told(), undefined);
    assert.equal(packs.length, 0);
    d.features.ready("adhoc 1.1, Dec 31 2026");
    assert.deepEqual(packs.map(p => p[0]), ["history"]); // only then does it tell its state
});

/** A driver of a newer firmware that takes what is sent. */
function newer() {
    const d = fresh();
    d.features.driver.connected = () => true;
    d.features.ready("adhoc 1.1, Dec 31 2026");
    return d;
}

/** A capture of two inputs as the instrument sends it: signed codes, 0 V at code `zero` of the screen. */
function captured(record, zero, code, n = 1000) {
    const capture = new Viewer.Capture();
    capture.tick_hz = 1e9;
    capture.record = record;
    capture.triggered = true;
    const list = capture.blocks_new(2);
    for (const channel of [0, 1]) {
        const block = list[channel] = new Viewer.Block(), slot = block.slots_new(1)[0] = new Viewer.Slot();
        Object.assign(block, { tick_hz: 1e9, period: 10, start: -5000, format: Viewer.SampleFormat.S8, divisor: 1 });
        Object.assign(slot, { channel, nv_per_code: 4e6, zero_q8: zero * 256, probe_tenths: 10 });
        const codes = block.codes_new(n).array();
        for (let i = 0; i < n; i++) codes[i] = code(i, channel);
    }
    return capture;
}

await test("parts of a record are asked for and come as frames of their own", () => {
    const d = newer(), packs = sent(d), cuts = heard(d, "cut");
    d.details.ask([[0, 1e-6], [-2e-6, -1e-6]]);
    const [kind] = packs.at(-1);
    assert.equal(kind, "zoom");
    const part = new D.Zoom();
    part.record = 9;
    part.span = 1;
    const blocks = captured(9, 0, i => i % 100).blocks;
    part.blocks_new(1)[0] = blocks[0];
    d.onZoom(part);
    assert.equal(cuts.length, 1);
    assert.deepEqual([cuts[0].from, cuts[0].to, cuts[0].record], [-2e-6, -1e-6, 9]);
    assert.equal(cuts[0].frame.recordNo, 9);
    assert.equal(cuts[0].frame.volts[0].length, 1000);
    part.span = 3; // a part that was not asked for
    d.onZoom(part);
    assert.equal(cuts.length, 1);
});

await test("a mask is made around the capture on the screen, in the codes the instrument compares", () => {
    const flat = maskOf(new Int8Array(1000).fill(10), 5, 0);
    assert.equal(flat.low.length, MASK_COLUMNS);
    assert.deepEqual([flat.low[0], flat.high[499]], [5, 15]);
    const step = Int8Array.from({ length: 1000 }, (_, i) => i < 500 ? -100 : 120), around = maskOf(step, 20, 10);
    assert.deepEqual([around.low[0], around.high[0]], [-120, -80]);
    assert.deepEqual([around.low[245], around.high[245]], [-120, 127]); // the edge, 10 columns to each side, held in a byte
    assert.deepEqual([around.low[499], around.high[499]], [100, 127]);

    const d = newer();
    d.framesWanted = true;
    const packs = sent(d);
    assert.throws(() => d.service.mask.make(0.2, 0), /No capture/);
    d.onCapture(captured(3, -50, () => 25));
    d.service.mask.make(0.2, 0);
    for (const input of [0, 1]) assert.deepEqual([d.service.mask.limits(input).low[0], d.service.mask.limits(input).high[0]], [20, 30]);
    assert.deepEqual(packs.filter(p => p[0].startsWith("mask")).map(p => p[0]), ["mask0", "mask1"]);
    d.service.mask.clear();
    assert.equal(d.service.mask.limits(0), undefined);
});

await test("the history: stopped, one record back, shown as it is; then live again", async () => {
    const d = newer(), packs = sent(d), frames = heard(d, "frame");
    d.framesWanted = true;
    d.running = true;
    d.horizontal.acquire = 1; // averaging does not mix a record of the history with others
    d.done = async () => {
        const entry = new D.HistoryEntry();
        Object.assign(entry, { back: 4, record: 11, age_ms: 250 });
        d.onHistoryEntry(entry);
        d.onCapture(captured(12, 0, () => 1)); // one that was on its way
        d.onCapture(captured(11, 0, () => 2));
    };
    assert.equal(await d.service.history.show(4), 250);
    assert.equal(d.service.history.shown, 4);
    assert.equal(d.running, false);
    assert.equal(frames.length, 1);
    assert.equal(frames[0].recordNo, 11);
    packs.length = 0;
    d.service.history.live();
    assert.equal(d.service.history.shown, undefined);
    assert.equal(d.running, true);
});

await test("the generator takes the sync connector", () => {
    const d = newer(), packs = sent(d), problems = heard(d, "problem");
    assert.equal(d.generator(0), undefined);
    d.sync = 0; // the trigger input
    d.externalOn = () => true;
    d.setGenerator(0, { on: true });
    assert.equal(problems.length, 1);
    assert.equal(packs.filter(p => p[0] === "generator").length, 0);
    d.externalOn = () => false;
    d.setGenerator(0, { on: true, frequency_hz: 1000, duty: 0.25 });
    assert.equal(d.sync, 0); // the connector is the instrument's to take and to give back: an Outputs pack of its own tells it
    assert.deepEqual(packs.map(p => p[0]).filter(k => k === "outputs" || k === "generator"), ["generator"]);
    const pack = packs.find(p => p[0] === "generator")[1];
    assert.deepEqual([D.Generator.get.period_us(pack), D.Generator.get.high_us(pack), D.Generator.get.on(pack)], [1000, 250, true]);
    assert.deepEqual([d.generator(0).on, d.generator(0).frequency_hz, d.generator(0).duty], [true, 1000, 0.25]);
});

await test("the noise reject is told once for what this page sees, not against another page's value", () => {
    const d = newer(), packs = sent(d);
    d.settings = { source: 0, channel: [{ voltsDiv: 7 }, { voltsDiv: 7 }] };
    d.triggering.hysteresis = 14;
    const told = () => packs.filter(p => p[0].startsWith("trigger")).length;
    d.follow(0, 0.5);
    assert.equal(told(), 1);
    d.triggering.hysteresis = 14; // another page has put its own back
    d.follow(0, 0.5);
    d.follow(0, 0.51);
    assert.equal(told(), 1);
    d.follow(0, 3.2); // the signal changes: 14, which the instrument holds
    d.triggering.hysteresis = 4;
    d.follow(0, 3.2);
    assert.equal(told(), 1);
    d.follow(0, 0.5);
    assert.equal(told(), 1); // 4 is what the instrument holds
});

await test("the noise reject leaves a value another has set, until its user asks this page for it", () => {
    const d = newer(), packs = sent(d);
    d.settings = { source: 0, channel: [{ voltsDiv: 7 }, { voltsDiv: 7 }] };
    d.triggering.hysteresis = 25; // set by a program
    const told = () => packs.filter(p => p[0].startsWith("trigger")).length;
    d.follow(0, 0.5);
    d.follow(0, 3.2);
    assert.equal(told(), 0);
    setting(d, "Auto noise reject").set(1);
    d.follow(0, 0.5);
    assert.equal(told(), 1);
});

console.log(`${passed} tests`);
process.exit(0); // the driver keeps timers
