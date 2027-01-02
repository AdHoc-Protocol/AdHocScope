// The viewers that meet at a gateway: what one says is understood by another. The socket of the gateway is stood in
// for by a hub in memory. `node common/typescript/test/viewers.test.mjs`, esbuild from node_modules or from ESBUILD.

import assert from "node:assert/strict";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const root = path.dirname(fileURLToPath(import.meta.url));
const esbuild = await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib/main.js")).href : "esbuild");
const built = await esbuild.build({
    stdin: {
        contents: `export * from "./core/viewers"; export { writeFile } from "./core/files"; export { default as Viewer } from "./protocol/Viewer/gen/Viewer";`,
        resolveDir: path.join(root, ".."), loader: "ts",
    },
    bundle: true, platform: "node", format: "esm", write: false, logLevel: "warning",
});

const sockets = [], sent = [];
globalThis.WebSocket = class {
    static OPEN = 1;
    readyState = 1;
    constructor() { sockets.push(this); queueMicrotask(() => this.onopen?.()); }
    send(bytes) {
        const copy = new Uint8Array(bytes);
        sent.push(copy);
        for (const other of sockets) if (other !== this) other.onmessage?.({ data: copy.slice().buffer });
    }
    close() { }
};

const { viewers, writeFile, Viewer } = await import("data:text/javascript;base64," + Buffer.from(built.outputFiles[0].text).toString("base64"));

const heard = [[], []];
const [a, b] = heard.map(list => viewers("here", {
    link: up => list.push(["link", up]),
    recording: r => list.push(["recording", r.name, r.seconds, Number(r.bytes)]),
    problem: text => list.push(["problem", text]),
    note: note => list.push(["note", note.by, note.text, note.from_s]),
    shown: (file, content) => list.push(["shown", content.items.length, content.signature.instrument]),
}));
await new Promise(done => setTimeout(done, 10));

// packs of the viewers, one in a message
a.record("first", 5);
a.stop();
a.list();
assert.equal(sent.length, 3, "a message for each pack");
assert.ok(sent.every(m => m.length > 0 && m.length < 64));

// a note, twice: the reading of a message leaves nothing behind
const note = Object.assign(new Viewer.Note(), { by: "person", text: "look", unix_ms: 1, from_s: 0.25 });
a.note(note);
a.note(note);
assert.deepEqual(heard[1].slice(1), [["note", "person", "look", 0.25], ["note", "person", "look", 0.25]]);

// a capture shown: a data file and the note in one message
const signature = Object.assign(new Viewer.Signature(), { instrument: "STM32G431", viewer: "test" });
const passport = Object.assign(new Viewer.Passport(), { serial: "0001" });
passport.channels_new(0);
b.show(writeFile({ signature, passport, items: [{ time: 1_700_000_000_000 }] }), note);
assert.deepEqual(heard[0].slice(-2), [["shown", 2, "STM32G431"], ["note", "person", "look", 0.25]]);

// and the bus still works after it
a.note(note);
assert.equal(heard[1].at(-1)[0], "note");
assert.equal(heard[1].filter(h => h[0] === "note").length, 3);
a.close();
b.close();
console.log("passed");
