// The digital stream both ways: the coder of the firmware ( firmware/src/logic_enc.c, built here with clang ) against
// the decoder the clients use ( core/drivers/g4/logic.ts ). Signals are made here; the coder is fed in pieces of any length, its
// records are taken late so that the store fills up, and instants are dropped now and then as a slow instrument does.
//   ESBUILD=<path to the esbuild package> node client-web/test/logic.test.mjs
import { spawnSync } from "node:child_process";
import { mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url)), root = path.join(here, "..", "..", "STM32G431");
const dir = mkdtempSync(path.join(tmpdir(), "g474-logic-"));
const esbuild = await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib", "main.js")).href : "esbuild");
await esbuild.build({ entryPoints: [path.join(here, "..", "core", "drivers", "g4", "logic.ts")], outfile: path.join(dir, "logic.mjs"), format: "esm", logLevel: "error" });
const { decodeLogic } = await import(pathToFileURL(path.join(dir, "logic.mjs")).href);

const harness = `
#include <stdio.h>
#include <stdlib.h>
#include "logic_enc.h"
static uint32_t seed = 1;
static uint32_t rnd(uint32_t n) { seed = seed * 48271u % 2147483647u; return seed % n; }
static void give(logic_enc_t *e, FILE *o) {
    const logic_head_t *h = logic_next(e);
    if (!h) return;
    fwrite(h, sizeof *h, 1, o);
    fwrite(h + 1, 1, h->bytes, o);
    logic_sent(e);
}
int main(int argc, char **argv) {
    static uint16_t s[1 << 22];
    static uint32_t store[1 << 14];
    static logic_enc_t e;
    FILE *in = fopen(argv[1], "rb"), *o = fopen(argv[2], "wb");
    const uint32_t total = (uint32_t)fread(s, 2, 1 << 22, in), mask = (uint32_t)atoi(argv[3]), size = (uint32_t)atoi(argv[4]);
    const uint32_t lazy = (uint32_t)atoi(argv[5]), drops = (uint32_t)atoi(argv[6]);
    logic_start(&e, (uint16_t)mask, (uint8_t *)store, size);
    uint32_t at = 0, lost = 0;
    while (at < total) {
        uint32_t n = 1u + rnd(5000);
        if (n > total - at) n = total - at;
        if (drops && !rnd(drops)) {                         /* a gap: the record before it ends */
            logic_close(&e);
            const uint32_t skip = n < total - at ? n : total - at;
            lost += skip;
            at += skip;
            continue;
        }
        const uint32_t took = logic_feed(&e, s + at, n, at, &lost);
        at += took;
        if (took < n || !rnd(lazy)) give(&e, o);            /* a full store: one record goes */
        if (!rnd(50)) logic_close(&e);
    }
    logic_close(&e);
    while (e.pending) give(&e, o);
    fclose(o);
    return 0;
}
`;
writeFileSync(path.join(dir, "harness.c"), harness);
const exe = path.join(dir, "harness.exe");
const cc = spawnSync(process.env.CC ?? "clang", ["-O2", "-Wall", "-D_CRT_SECURE_NO_WARNINGS", "-I", path.join(root, "firmware", "src"),
    path.join(dir, "harness.c"), path.join(root, "firmware", "src", "logic_enc.c"), "-o", exe], { encoding: "utf8" });
if (cc.error) { console.log("logic: skipped, no C compiler ( " + cc.error.code + " )"); rmSync(dir, { recursive: true, force: true }); process.exit(0); }
if (cc.status !== 0 || cc.stderr) throw new Error(cc.stderr);

let seed = 7;
const rnd = n => { seed = seed * 48271 % 2147483647; return seed % n; };
const N = 1_500_000;
/* runs of one state, the lengths from `short` to `long`; `flip` - the lines that may change at once */
function runs(short, long, flip) {
    const s = new Uint16Array(N);
    let v = 0;
    for (let i = 0; i < N;) {
        const len = short + rnd(long - short + 1);
        s.fill(v, i, i + len);
        i += len;
        v ^= flip();
    }
    return s;
}
const one = mask => { const pins = []; for (let b = 0; b < 16; b++) if (mask >>> b & 1) pins.push(b); return () => 1 << pins[rnd(pins.length)]; };
const any = () => () => rnd(65536);
const signals = [
    ["quiet", new Uint16Array(N)],
    ["rare", runs(1000, 200000, any())],
    ["serial-like", runs(1, 40, one(0xFFFF))],
    ["noise", runs(1, 1, any())],
    ["a bus", runs(8, 12, any())],
    ["calm and storms", (() => { const s = runs(3000, 9000, any()); for (let i = 100000; i < N; i += 400000) s.set(runs(1, 3, any()).subarray(0, 60000), i); return s; })()],
];
const masks = [0x0001, 0x8000, 0x0003, 0x000F, 0x00FF, 0xFFFF, 0x0421, 0xF8F8, 0x07FF];

let checks = 0, fails = 0, bytesAll = 0, plainAll = 0;
for (const [name, s] of signals) for (const mask of masks) {
    const store = rnd(2) ? 4096 : 65536, lazy = 1 + rnd(6), drops = rnd(2) ? 0 : 40;
    const input = path.join(dir, "in.bin"), output = path.join(dir, "out.bin");
    writeFileSync(input, new Uint8Array(s.buffer));
    const r = spawnSync(exe, [input, output, mask, store, lazy, drops].map(String), { encoding: "utf8", timeout: 60000 });
    checks++;
    const bad = [];
    if (r.status !== 0) bad.push("the coder ended with " + (r.status ?? r.signal));
    else {
        const b = (await import("node:fs")).readFileSync(output), view = new DataView(b.buffer, b.byteOffset, b.byteLength);
        const out = new Uint16Array(32768);
        let at = 0, covered = 0, lost = 0, records = 0;
        for (let p = 0; p < b.length;) {
            const first = view.getUint32(p, true), gap = view.getUint32(p + 4, true);
            const instants = view.getUint16(p + 8, true), state = view.getUint16(p + 10, true), edges = view.getUint16(p + 12, true);
            const bytes = view.getUint16(p + 14, true), code = b[p + 16], order = b[p + 17];
            const data = b.subarray(p + 20, p + 20 + bytes);
            p += 20 + bytes;
            records++;
            if (first !== at + gap) { bad.push(`record ${records} begins at ${first}, expected ${at} + ${gap} lost`); break; }
            if (bytes > 1536 || !instants || instants > 32768) { bad.push(`record ${records}: ${bytes} bytes, ${instants} instants`); break; }
            out.fill(0xDEAD);
            decodeLogic(code, instants, state, edges, order, data, mask, out);
            let wrong = -1;
            for (let i = 0; i < instants; i++) if (out[i] !== (s[first + i] & mask)) { wrong = i; break; }
            if (wrong >= 0) { bad.push(`record ${records} code ${code} order ${order} edges ${edges}: instant ${wrong} of ${instants} is ${out[wrong]}, was ${s[first + wrong] & mask}`); break; }
            at = first + instants;
            covered += instants;
            lost += gap;
            bytesAll += bytes;
            plainAll += Math.ceil(instants * [...mask.toString(2)].filter(c => c === "1").length / 8);
        }
        if (!bad.length && !drops && (covered !== N || lost)) bad.push(`${covered} instants of ${N}, lost ${lost}`);
        if (!bad.length && drops && covered + lost < N - 40000) bad.push(`${covered} instants and ${lost} lost of ${N}`);
    }
    if (bad.length) { fails++; console.log(`FAIL ${name} mask ${mask.toString(16)} store ${store} drops ${drops}: ${bad.join("; ")}`); }
}
rmSync(dir, { recursive: true, force: true });
console.log(`logic: ${checks - fails} of ${checks} signals and line sets come back as they were; ${(100 * bytesAll / plainAll).toFixed(1)} % of the packed bits`);
process.exitCode = fails ? 1 : 0;
