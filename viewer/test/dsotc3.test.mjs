// The DSO-TC3 driver against bursts as its firmware sends them, which begin anywhere: `node test/dsotc3.test.mjs` in
// viewer/, esbuild from node_modules or from ESBUILD=<folder of the package>.

import assert from "node:assert/strict";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const root = path.dirname(fileURLToPath(import.meta.url));
const esbuild = await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib/main.js")).href : "esbuild");
const built = await esbuild.build({
    stdin: {
        contents: `export * from "./panel.ts"; export { driver } from "./drivers/dsotc3.ts";
            export { default as Viewer } from "../../common/typescript/protocol/Viewer/gen/Viewer";`,
        resolveDir: path.join(root, "../core"), loader: "ts",
    },
    bundle: true, platform: "node", format: "esm", write: false, logLevel: "warning",
});
const { driver, useProfile, defaults, Viewer } = await import("data:text/javascript;base64," + Buffer.from(built.outputFiles[0].text).toString("base64"));
const D = Viewer.DSOTC3_;

let passed = 0;
const test = async (name, run) => { await run(); passed++; console.log("ok  " + name); };

function make(panel = {}) {
    const d = driver.create(driver.links[0]), frames = [];
    useProfile(d.profile);
    d.send = () => { };
    d.on("frame", f => frames.push(f));
    const s = Object.assign(defaults(), { timeDiv: D.TimeDiv.ms1, position: 150, level: 0, edge: Viewer.Edge.Rising }, panel);
    d.adopt(s);
    return { d, s, frames };
}
/** A burst of the scope: a sine of `swing` codes around 0 V, 100 samples a period, rising through it at 17. */
function burst(swing = 500) {
    const codes = Uint16Array.from({ length: 600 }, (_, i) => Math.round(2048 + swing * Math.sin(2 * Math.PI * (i - 17) / 100)));
    return { volts_div: 5, time_div: D.TimeDiv.ms1, gain: 0, sample_rate_ksps: 25, samples: { size: codes.length, array: () => codes }, logic_samples: undefined };
}
const taken = (d, frames, pack = burst()) => { d.onFrame(pack, 0); const f = frames.at(-1); return [f.triggered, f.triggerIndex]; };
const near = (got, at) => { assert.equal(got[0], true); assert.ok(Math.abs(got[1] - at) <= 1, `at ${got[1]}, not ${at}`); };

await test("a burst is triggered where the signal crosses the level, with a screen around it", () => {
    const rising = make();
    near(taken(rising.d, rising.frames), 217); // the first with half a screen of 300 samples to its left
    const falling = make({ edge: Viewer.Edge.Falling });
    near(taken(falling.d, falling.frames), 167);
});

await test("a burst with no edge at the level is not triggered", () => {
    const above = make({ level: 3 });
    assert.deepEqual(taken(above.d, above.frames), [false, 300]);
    const flat = make();
    assert.deepEqual(taken(flat.d, flat.frames, burst(0)), [false, 300]);
    const noise = make(); // a move smaller than the noise is no edge
    assert.deepEqual(taken(noise.d, noise.frames, burst(4)), [false, 300]);
});

await test("the logic line triggers on its edge", () => {
    const { d, frames } = make({ lines: 1, digital: true });
    near(taken(d, frames), 219); // the line rises its hysteresis above the threshold, 2 samples later
});

await test("the output of the generator is drawn from 0 V to its amplitude", () => {
    const { d } = make();
    const middle = (wave, mv) => {
        d.onGenerator(D.Generator.set.amplitude_mv(D.Generator.set.wave(D.Generator.EMPTY_PACK, wave), mv));
        return d.generator(0).offset_v;
    };
    assert.equal(middle(D.Wave.Square, 3000), 1.5);
    assert.equal(middle(D.Wave.Dc, 2000), 2);
    d.setGenerator(0, { waveform: D.Wave.Sine });
    assert.equal(d.generator(0).offset_v, 1);
});

console.log(`${passed} tests passed`);
