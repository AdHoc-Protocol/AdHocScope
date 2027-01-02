// What the driver of the FNIRSI 1013D makes of the settings only the instrument has keys for, and what its writes leave
// of them: the EXT trigger source, Invert of a channel, the finer averages, the counts of the pulse, edge and timeout
// triggers: `node test/f1013d.test.mjs` in viewer/, esbuild from node_modules or from ESBUILD=<folder of the package>.

import assert from "node:assert/strict";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const root = path.dirname(fileURLToPath(import.meta.url));
const esbuild = await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib/main.js")).href : "esbuild");
const built = await esbuild.build({
    stdin: {
        contents: `export * from "./panel.ts"; export { driver } from "./drivers/f1013d.ts";
            export { default as Viewer } from "../../common/typescript/protocol/Viewer/gen/Viewer";
            export { default as Actor0 } from "../../common/typescript/protocol/Viewer/gen/FNIRSI1013DLink/Actor0";`,
        resolveDir: path.join(root, "../core"), loader: "ts",
    },
    bundle: true, platform: "node", format: "esm", write: false, logLevel: "warning",
});
const page = await import("data:text/javascript;base64," + Buffer.from(built.outputFiles[0].text).toString("base64"));
const { driver, Panel, useProfile, defaults, Viewer, Actor0 } = page;
const FN = Viewer.FNIRSI1013D_;
const { CH1, CH2, EXT } = FN.TriggerSource;

/** What the driver sent, by the name of the pack. */
let sent = [];
for (const name of Object.keys(Actor0.Start))
    if (name.startsWith("send_")) Actor0.Start[name] = pack => { sent.push([name.replace(/^send_(FNIRSI1013D_)?/, ""), pack]); return true; };
const packs = name => sent.filter(x => x[0] === name).map(x => x[1]);
const last = name => packs(name).at(-1) ?? assert.fail(`no ${name} was sent`);

let passed = 0;
const test = async (name, run) => { await run(); passed++; console.log("ok  " + name); };
const settled = () => new Promise(done => setTimeout(done, 350));

const channel = (n, more = {}) => {
    const set = FN.Channel.set, all = { on: true, volts_div: 3, probe: 0, coupling: Viewer.CouplingDcAc.DC, invert: false, offset: 0, mode: FN.InputMode.Analog, ...more };
    let p = set.channel(FN.Channel.EMPTY_PACK, n);
    for (const [key, value] of Object.entries(all)) p = set[key](p, value);
    return p;
};
const horizontal = (more = {}) => {
    const all = { time_div: 20, divider: 99, filter: FN.Filter.Off, ...more };
    let p = FN.Horizontal.EMPTY_PACK;
    for (const [key, value] of Object.entries(all)) p = FN.Horizontal.set[key](p, value);
    return p;
};
const trigger = (more = {}) => Object.assign(new FN.Trigger(), {
    source: CH1, edge: Viewer.Edge.Rising, level: 140, mode: FN.TriggerMode.Auto, samples: 2000, pretrigger: 1000,
    kind: FN.TriggerType.Edge, running: true, ...more,
});

/** A page that has come to an instrument with these reports. */
function arrived({ ch1, ch2, h, t } = {}) {
    const d = driver.create(driver.links[0]);
    useProfile(d.profile);
    d.send = (_kind, make) => make({});
    d.onInfo({});
    d.onChannel(ch1 ?? channel(0));
    d.onChannel(ch2 ?? channel(1));
    d.onHorizontal(h ?? horizontal());
    d.onTrigger(t ?? trigger());
    const panel = new Panel(() => d, defaults());
    d.on("panel", told => panel.take(told));
    panel.arrive(false);
    sent = [];
    return { d, panel, s: () => panel.settings };
}

await test("an EXT source chosen on the instrument is kept through what the page writes", () => {
    const { d, panel } = arrived({ t: trigger({ source: EXT }) });
    assert.equal(d.externalTrigger.on, true);
    panel.setTime({ timeDiv: 12 });
    panel.setChannel(0, { voltsDiv: 2 });
    panel.setTrigger({ edge: 1 });
    assert.ok(packs("Trigger").length >= 3);
    for (const t of packs("Trigger")) {
        assert.equal(t.source_hasValue, false);
        assert.equal(t.level, undefined); // EXT has none
    }
});

await test("and the page chooses it and leaves it", () => {
    const { d, panel } = arrived({ t: trigger({ source: EXT }) });
    d.externalTrigger.set(false);
    assert.equal(last("Trigger").source, CH1);
    assert.notEqual(last("Trigger").level, undefined);
    d.externalTrigger.set(true); // before the instrument has told anything of the CH1 above
    assert.equal(last("Trigger").source, EXT);
    panel.setTrigger({ source: 1 }); // another input chosen on the page
    assert.equal(d.externalTrigger.on, false);
    assert.equal(last("Trigger").source, CH2);
});

await test("a source the instrument leaves EXT for is followed", async () => {
    const { d, s } = arrived({ t: trigger({ source: EXT }) });
    d.onTrigger(trigger({ source: CH2 }));
    assert.equal(d.externalTrigger.on, false);
    await settled();
    assert.equal(s().source, 1);
});

await test("Invert set on the instrument stays: not written, and the offset and the level are turned over", () => {
    // 0 V stands 50 codes, two divisions, above the middle of the ADC: on the turned screen, below it
    const plain = arrived({ ch1: channel(0, { offset: 50 }) }), turned = arrived({ ch1: channel(0, { offset: 50, invert: true }) });
    assert.equal(turned.s().channel[0].offset, -plain.s().channel[0].offset);
    assert.ok(Math.abs(turned.s().level + plain.s().level) < 1e-9); // the same code, the other sign of volts
    const offset = turned.s().channel[0].offset;
    sent = [];
    turned.panel.setChannel(0, { voltsDiv: 4 });
    turned.panel.setChannel(0, { voltsDiv: 3 });
    const c = last("Channel");
    assert.equal(FN.Channel.hasValue.invert(c), false);
    assert.equal(FN.Channel.get.offset(c), 50);
    assert.equal(turned.s().channel[0].offset, offset);
    // a level above 0 V on the turned screen is a code below that of 0 V
    turned.panel.setTrigger({ level: 0.4 });
    plain.panel.setTrigger({ level: -0.4 });
    const codes = packs("Trigger").slice(-2).map(t => t.level);
    assert.equal(codes[0], codes[1]);
});

await test("Invert turned on the instrument while the page is there", async () => {
    const { d, s, panel } = arrived({ ch1: channel(0, { offset: 50 }) });
    panel.setChannel(0, {}); // the page has sent its panel once
    const { offset } = s().channel[0], level = s().level;
    d.onChannel(channel(0, { offset: 50, invert: true }));
    await settled();
    assert.equal(s().channel[0].offset, -offset);
    assert.ok(Math.abs(s().level + level) < 1e-9);
    d.onChannel(channel(0, { offset: 50 }));
    await settled();
    assert.equal(s().channel[0].offset, offset);
});

await test("the samples of an inverted channel are turned over, on the screen and in the recording alike", () => {
    const { d } = arrived();
    const uv = 1000, core = { gain: 1 << 24, offset: 0 };
    for (const peak of [false, true]) {
        let frame;
        d.on("frame", f => frame = f);
        const raw = peak ? Uint8Array.of(100, 130, 128, 200) : Uint8Array.of(128, 129, 200, 100);
        d.onFrame({
            capture: { sample_interval: 1, samples: 4, records: 1, pretrigger: 0, triggered: true, filter: FN.Filter.Off },
            layout: peak ? FN.Layout.Peak : FN.Layout.Raw8, lines: 0, ch1: { size: 4, array: () => raw },
            scaling1: { volts_div: 3, invert: true, uv_per_code_q8: uv * 256, zero_q8: 128 * 256, even: core, odd: core }, empty() { },
        }, 1);
        const shown = peak ? [-2, 28, -72, 0] : [0, -1, -72, 28]; // mV; of a pair the lowest first
        assert.deepEqual(Array.from(frame.volts[0], v => Math.round(v * 1000)), shown);
        assert.ok(frame.low[0] < 0 && Math.abs(frame.low[0] + 0.127) < 1e-9 && Math.abs(frame.high[0] - 0.128) < 1e-9);
        const block = frame.capture(() => 1).blocks[0];
        const codes = Array.from(block.codes.array().subarray(0, 4)), zero = block.slots[0].zero_q8 / 256;
        assert.deepEqual(codes.map(c => c - zero), shown);
    }
});

await test("and the sums of an average", () => {
    const { d } = arrived();
    let frame;
    d.on("frame", f => frame = f);
    const words = Uint16Array.of(4 * 128, 4 * 129, 4 * 200, 4 * 100), raw = new Uint8Array(words.buffer);
    const core = { gain: 1 << 24, offset: 0 };
    d.onFrame({
        capture: { sample_interval: 1, samples: 4, records: 4, pretrigger: 0, triggered: true, filter: FN.Filter.Off },
        layout: FN.Layout.Sum16, lines: 0, ch1: { size: 8, array: () => raw },
        scaling1: { volts_div: 3, invert: true, uv_per_code_q8: 1000 * 256, zero_q8: 128 * 256, even: core, odd: core }, empty() { },
    }, 2);
    const block = frame.capture(() => 1).blocks[0], zero = block.slots[0].zero_q8 / 256;
    const codes = new DataView(block.codes.array().buffer, block.codes.array().byteOffset, 8);
    const recorded = [0, 2, 4, 6].map(i => codes.getUint16(i, true) / block.divisor - zero);
    assert.deepEqual(recorded, [0, -1, -72, 28]);
    assert.deepEqual(Array.from(frame.volts[0], v => Math.round(v * 1000)), recorded);
});

await test("a change of the time base leaves the finer average of the instrument", () => {
    const { panel, s, d } = arrived({ h: horizontal({ filter: FN.Filter.CIC3 }) });
    const average = d.profile.acquires.indexOf("Average");
    assert.equal(s().acquire, average); // followed
    panel.setTime({ timeDiv: 12 });
    assert.equal(FN.Horizontal.hasValue.filter(last("Horizontal")), false);
    assert.equal(FN.Horizontal.hasValue.fir(last("Horizontal")), false);
    panel.setTime({ acquire: d.profile.acquires.indexOf("Peak") });
    assert.equal(FN.Horizontal.get.filter(last("Horizontal")), FN.Filter.Peak);
    panel.setTime({ acquire: average });
    assert.equal(FN.Horizontal.get.filter(last("Horizontal")), FN.Filter.Boxcar);
});

await test("the acquisition chosen on the instrument is followed", async () => {
    const { d, s, panel } = arrived();
    panel.setTime({ timeDiv: 12 });
    for (const [filter, word] of [[FN.Filter.Peak, "Peak"], [FN.Filter.CIC2, "Average"], [FN.Filter.Off, "Sample"]]) {
        d.onHorizontal(horizontal({ filter }));
        await settled();
        assert.equal(d.profile.acquires[s().acquire], word);
    }
});

const setting = (d, name) => d.service.settings().find(x => x.name === name);

await test("a counting trigger type goes with a count: the instrument refuses one without", () => {
    const { d, panel } = arrived();
    const names = ["Pulse condition", "Pulse width", "Edges", "Time"];
    assert.deepEqual(names.map(n => setting(d, n).hidden), [true, true, true, true]);
    // 100 periods of 5 ns a sample, two samples a word: a word of the trigger is 1 us
    const starts = { [FN.TriggerType.PulseWidth]: 2, [FN.TriggerType.NthEdge]: 2, [FN.TriggerType.Timeout]: 2 };
    for (const [kind, count] of Object.entries(starts)) {
        panel.setTrigger({ triggerType: +kind });
        assert.equal(last("Trigger").kind, +kind);
        assert.equal(last("Trigger").count, count);
    }
    panel.setTrigger({ triggerType: FN.TriggerType.Edge });
    assert.equal(last("Trigger").count, undefined);
});

await test("width, edges and timeout are set from the page", () => {
    const { d, panel } = arrived();
    panel.setTrigger({ triggerType: FN.TriggerType.PulseWidth });
    assert.deepEqual(["Pulse condition", "Pulse width", "Edges", "Time"].map(n => setting(d, n).hidden), [false, false, true, true]);
    setting(d, "Pulse width").set(50e-6);
    assert.equal(last("Trigger").count, 50);
    assert.equal(last("Trigger").kind, FN.TriggerType.PulseWidth);
    assert.equal(last("Trigger").source_hasValue, false); // nothing else goes with it
    setting(d, "Pulse condition").set(1);
    assert.equal(last("Trigger").longer, true);
    panel.setTrigger({ triggerType: FN.TriggerType.NthEdge });
    setting(d, "Edges").set(70_000);
    assert.equal(last("Trigger").count, 65535);
});

await test("the counts of the instrument are shown, and no count is written over them", () => {
    const { d, panel } = arrived({ t: trigger({ kind: FN.TriggerType.Timeout, count: 300 }) });
    assert.equal(setting(d, "Time").hidden, false);
    assert.ok(Math.abs(setting(d, "Time").value - 300e-6) < 1e-12);
    panel.setTrigger({ edge: 1 });
    assert.equal(last("Trigger").count, undefined);
    // with a filter a word is a sample; on EXT a count is of 5 ns
    d.onHorizontal(horizontal({ filter: FN.Filter.Boxcar, divider: 99 }));
    assert.ok(Math.abs(setting(d, "Time").value - 300 * 500e-9) < 1e-12);
    d.onTrigger(trigger({ source: EXT, kind: FN.TriggerType.Timeout, count: 300 }));
    assert.ok(Math.abs(setting(d, "Time").value - 300 * 5e-9) < 1e-12);
});

console.log(`${passed} tests passed`);
