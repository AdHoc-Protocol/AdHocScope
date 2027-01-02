// The DSO-510 driver against packs as its firmware builds them: `node test/dso510.test.mjs` in viewer/, esbuild from
// node_modules or from ESBUILD=<folder of the package>.

import assert from "node:assert/strict";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const root = path.dirname(fileURLToPath(import.meta.url));
const esbuild = await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib/main.js")).href : "esbuild");
const built = await esbuild.build({
    stdin: {
        contents: `export * from "./panel.ts"; export { driver } from "./drivers/dso510.ts";
            export { default as Viewer } from "../../common/typescript/protocol/Viewer/gen/Viewer";
            export { default as Actor0 } from "../../common/typescript/protocol/Viewer/gen/DSO510Link/Actor0";`,
        resolveDir: path.join(root, "../core"), loader: "ts",
    },
    bundle: true, platform: "node", format: "esm", write: false, logLevel: "warning",
});
const { driver, useProfile, defaults, Viewer, Actor0 } = await import("data:text/javascript;base64," + Buffer.from(built.outputFiles[0].text).toString("base64"));
const D = Viewer.DSO510_;

let passed = 0;
const test = async (name, run) => { await run(); passed++; console.log("ok  " + name); };
const settled = () => new Promise(done => setTimeout(done, 400));

function make() {
    const d = driver.create(driver.links[0]), told = [];
    useProfile(d.profile);
    d.send = (_kind, put) => put(undefined);
    d.on("panel", t => told.push(t));
    return { d, told };
}

await test("the inputs chosen in the menu of the instrument reach the page", async () => {
    const { d, told } = make();
    d.adopt(defaults());
    const inputs = v => d.onLogic(D.Logic.New.of(v, 0));

    inputs(Viewer.Inputs.Mixed);
    await settled();
    assert.deepEqual(told.at(-1).time, { inputs: 1, lines: 1 });
    inputs(Viewer.Inputs.Logic);
    await settled();
    assert.deepEqual(told.at(-1).time, { inputs: 0, lines: 1 });
    inputs(Viewer.Inputs.Analog);
    await settled();
    assert.deepEqual(told.at(-1).time, { inputs: 1, lines: 0 });

    const n = told.length;
    inputs(Viewer.Inputs.Analog); // what stands is not told again
    await settled();
    assert.equal(told.length, n);
});

await test("a key the firmware has no long press for is pressed short when held", () => {
    const { d } = make(), sent = [];
    Actor0.Start.send_DSO510_PressKey = p => { sent.push([D.PressKey.get.key(p), D.PressKey.get.press(p)]); return true; };
    const { Key } = D, { Short, Long } = Viewer.Press;
    for (const [key, long] of [[Key.Up, true], [Key.Down, true], [Key.WheelRight, true], [Key.WheelPress, true], [Key.WheelLeft, true],
        [Key.Power, true], [Key.Run, true], [Key.Mode, true], [Key.Auto, true], [Key.Mode, false]]) d.service.keys.press(key, long);
    assert.deepEqual(sent, [[Key.Up, Short], [Key.Down, Short], [Key.WheelRight, Short], [Key.WheelPress, Short], [Key.WheelLeft, Short],
        [Key.Power, Long], [Key.Run, Long], [Key.Mode, Long], [Key.Auto, Long], [Key.Mode, Short]]);
});

console.log(`${passed} tests passed`);
