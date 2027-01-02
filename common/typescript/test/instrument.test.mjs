// The link names the instrument, the constants say what it can. The generated code must be there, as for files.test.mjs:
// `node common/typescript/test/instrument.test.mjs`, esbuild from node_modules or from ESBUILD=<folder of the package>.

import assert from "node:assert/strict";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const root = path.dirname(fileURLToPath(import.meta.url));
const esbuild = await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib/main.js")).href : "esbuild");
const built = await esbuild.build({
    stdin: { contents: `export * from "./core/instrument";`, resolveDir: path.join(root, ".."), loader: "ts" },
    bundle: true, platform: "node", format: "esm", write: false, logLevel: "warning",
});
const { instruments, instrumentOf, instrumentNamed } =
    await import("data:text/javascript;base64," + Buffer.from(built.outputFiles[0].text).toString("base64"));

const ids = instruments.map(([Link]) => new Link().id);
assert.equal(new Set(ids).size, ids.length, "a link of its own for every instrument");

for (const [Link, set] of instruments) {
    const link = new Link(), name = set.INSTRUMENT;
    assert.equal(instrumentOf(link), set, name);
    assert.equal(instrumentOf(link.id), set, name);
    assert.equal(instrumentNamed(name), set, name);
    assert.ok(set.CHANNELS.length, name);
    assert.ok(!set.UV_PER_DIV !== !set.INPUT_RANGE_UV, `${name}: ranges per division or of the converter, one of the two`);
    assert.ok(set.PS_PER_DIV.length && set.RECORD_LENGTHS.length && set.MAX_RATE_HZ > 0, name);
    assert.equal(!set.WAVEFORMS, set.GEN_MAX_MHZ === undefined, `${name}: a generator has its waveforms and limits`);
}
assert.equal(instrumentOf(200), undefined);
assert.equal(instrumentNamed("ZOYI ZT703S").PROBE_TENTHS.at(-1), 100000);
console.log(`${instruments.length} instruments told apart by their links`);
