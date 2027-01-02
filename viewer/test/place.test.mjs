// The trigger stands where the panel has it although a board takes another record and another rate than asked
// ( core/follow.ts, replaced ): `node test/place.test.mjs` in viewer/, esbuild from node_modules or from
// ESBUILD=<folder of the package>.

import assert from "node:assert/strict";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const root = path.dirname(fileURLToPath(import.meta.url));
const esbuild = await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib/main.js")).href : "esbuild");
const built = await esbuild.build({
    stdin: {
        contents: `export * from "./panel.ts"; export * from "./follow.ts"; export { COLUMNS } from "./device.ts";
            export { drivers } from "./drivers/index.ts";`,
        resolveDir: path.join(root, "../core"), loader: "ts",
    },
    bundle: true, platform: "node", format: "esm", write: false, logLevel: "warning",
});
const page = await import("data:text/javascript;base64," + Buffer.from(built.outputFiles[0].text).toString("base64"));
const { drivers, useProfile, defaults, COLUMNS, placed, replaced } = page;

let passed = 0;
const test = async (name, run) => { await run(); passed++; console.log("ok  " + name); };

await test("the place is worked out from the record and the rate the board takes", () => {
    const order = { position: 0.746 * COLUMNS, screen: 0.01, rate: 100_000, permille: 257 };
    // 2384 samples at 107.1 kHz instead of 2900 at 100 kHz: 7.46 ms before the trigger are 799 of them
    assert.equal(replaced(order, 107_143, 2384, 257), placed(order.position, 0.01, 107_143, 2384));
    assert.equal(replaced(order, 107_143, 2384, 257), 335);
    assert.equal(replaced({ ...order, permille: 335 }, 107_143, 2384, 335), "settled");
    assert.equal(replaced(order, 100_000, 2900, 257), "settled"); // taken as asked
    assert.equal(replaced(order, 50_000, 2900, 257), "other");    // of the time base before
    assert.equal(replaced(order, 107_143, 2384, 500), "other");   // of an order before
});

await test("the Blue Pill is told the place anew once it has said what it takes", () => {
    const driver = drivers.find(d => d.create(d.links[0]).constructor.name === "F103Device");
    const d = driver.create(driver.links[0]), out = [];
    useProfile(d.profile);
    d.send = kind => out.push(kind);
    const s = defaults();
    s.inputs = 3;
    s.timeDiv = d.profile.tdiv_ns.indexOf(1_000_000);
    s.position = Math.round(0.746 * COLUMNS);
    d.push(s, true);
    const asked = d.placing.permille, answer = { mode_hasValue: true, mode: 1, with_logic_hasValue: true, with_logic: false,
        acquire_hasValue: true, acquire: 0, rate_hz: 107_143, length: 2384, pretrigger_permille: asked };
    out.length = 0;
    d.onHorizontal(answer);
    const want = placed(s.position, 0.01 * d.profile.divisions_x / 10, 107_143, 2384);
    assert.deepEqual([d.placing.permille, out], [want, ["place"]]);
    // the samples before the trigger are the time of the screen left of it
    assert.ok(Math.abs(want / 1000 * 2384 / 107_143 - s.position / COLUMNS * 0.01 * d.profile.divisions_x / 10) < 2e-5);
    out.length = 0;
    d.onHorizontal({ ...answer, pretrigger_permille: want });
    assert.deepEqual([d.placing, out], [undefined, []]);
});

console.log(`${passed} passed`);
