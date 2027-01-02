// node common/protocol/format.mjs          - fails when AdHocScope.cs changed and FORMAT did not go up
// node common/protocol/format.mjs --write  - records the description of a new FORMAT in format.lock
// What counts is what changes the bytes of a data file or their meaning: the declarations up to the line "hosts and
// links" and the numbers of their packs. A new instrument, its packs, its link, comments, blank space and the line of FORMAT do not.
import { readFileSync, writeFileSync, existsSync } from "node:fs";
import { createHash } from "node:crypto";

const here = new URL(".", import.meta.url);
const text = readFileSync(new URL("AdHocScope.cs", here), "utf8").replace(/\r/g, "");
const format = Number(/const\s+int\s+FORMAT\s*=\s*(\d+)\s*;/.exec(text)[1]);
const table = (/\/\*\*\s*packs\n[\s\S]*?\*\//.exec(text) ?? [""])[0];
const shared = text.split("hosts and links");
if (shared.length !== 2) { console.error("AdHocScope.cs: one line \"hosts and links\" is expected"); process.exit(1); }
const code = shared[0].replace(/\/\*[\s\S]*?\*\/|\/\/.*$/gm, "").replace(/const\s+int\s+FORMAT\s*=\s*\d+\s*;/, "");
// of the table of pack numbers, the lines of the packs and enums of the data file
const own = new Set([...code.matchAll(/\b(?:class|enum)\s+(\w+)/g)].map(m => m[1]));
const numbers = table.split("\n").filter(line => own.has(/cref=\x27(\w+)\x27/.exec(line)?.[1])).join("\n");
const hash = createHash("sha256").update((numbers + code).replace(/\s+/g, "")).digest("hex").slice(0, 16);

const lock = new URL("format.lock", here);
const known = new Map((existsSync(lock) ? readFileSync(lock, "utf8") : "").split("\n").filter(Boolean)
    .map(line => line.split(" ")).map(([n, h]) => [Number(n), h]));
const last = Math.max(0, ...known.keys());

const stop = message => { console.error(message); process.exit(1); };
if (format < last) stop(`FORMAT is ${format}, and ${last} was recorded already.`);
if (known.has(format)) {
    if (known.get(format) !== hash) stop(`AdHocScope.cs changed: raise FORMAT above ${format}, then format.mjs --write.`);
    console.log(`format ${format}: unchanged`);
} else if (process.argv.includes("--write")) {
    known.set(format, hash);
    writeFileSync(lock, [...known].map(([n, h]) => `${n} ${h}\n`).join(""));
    console.log(`format ${format}: recorded`);
} else stop(`FORMAT ${format} is not recorded: format.mjs --write.`);
