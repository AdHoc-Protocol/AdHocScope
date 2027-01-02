// The hands of the hints whose letters the Latin and Cyrillic ones of the page lack - Chinese, Japanese, Korean,
// Vietnamese, Polish -, cut to the characters the balloons write: the whole fonts are megabytes, the page has to fit
// the instrument.
//   npm pack @fontsource/ma-shan-zheng ( lxgw-wenkai-tc, yomogi, gaegu ), unpack, then
//   node client-web/fonts.mjs <folder with the unpacked packages>
// A hand may come in several files of one font ( Latin, its extension, Vietnamese ): they are put into one.
// Run again after a phrase of these languages changes: test/fonts.test.mjs says when.

import { copyFileSync, mkdirSync, readFileSync, readdirSync, writeFileSync } from "node:fs";
import { deflateSync, inflateSync } from "node:zlib";
import { fileURLToPath } from "node:url";
import path from "node:path";
import "./lang/packs.ts";
import { UI, VOICE } from "./lang/index.ts";

const root = path.dirname(fileURLToPath(import.meta.url));

/** The language, the folder in vendor/, the files of the package with its letters. */
export const HANDS = [
    ["zh", "ma-shan-zheng", ["chinese-simplified"]],
    ["zh-TW", "lxgw-wenkai-tc", ["chinese-traditional"]],
    ["ja", "yomogi", ["japanese"]],
    ["ko", "gaegu", ["korean"]],
    ["vi", "yomogi", ["latin", "latin-ext", "vietnamese"]],
    ["pl", "yomogi", ["latin", "latin-ext"]],
];

/** A hand of a Latin script draws the whole balloon, the others only what is not Latin ( the Latin hand of the page does that ). */
const whole = lang => HANDS.some(([l, , scripts]) => l === lang && scripts.includes("latin"));

export const fileOf = (lang, font) => path.join(root, "vendor", font, `${font}-${lang}.woff`);

/** The characters the callouts of a language write: the phrases of its file and the word of the key that closes them. */
export const written = lang => [...new Set(Object.values(VOICE[lang].commands).flat().join("") + (UI[lang].Hints ?? "") + (whole(lang) ? " ·" : ""))]
    .map(c => c.codePointAt(0)).filter(c => whole(lang) || c > 0x2000).sort((a, b) => a - b);
/** What a whole hand takes besides, if the font has it: the keyboard and the letters of its language, so that a phrase
 *  changed by the user is written without cutting the font anew. */
const LETTERS = { vi: "đ" + [..."aăâeêioôơuưy"].flatMap(v => ["", "\u0300", "\u0301", "\u0303", "\u0309", "\u0323"].map(tone => (v + tone).normalize("NFC"))).join(""), pl: "ąćęłńóśźż" };
const keyboard = lang => [...Array.from({ length: 0x7f - 0x20 }, (_, i) => 0x20 + i), ...[...LETTERS[lang] + LETTERS[lang].toUpperCase()].map(c => c.codePointAt(0))];

/** The tables of a WOFF file. */
export function tables(woff) {
    if (woff.toString("latin1", 0, 4) !== "wOFF" || woff.readUInt32BE(4) !== 0x10000) throw new Error("not a WOFF of a TrueType font");
    const out = new Map();
    for (let i = 0, n = woff.readUInt16BE(12); i < n; i++) {
        const at = 44 + i * 20, offset = woff.readUInt32BE(at + 4), packed = woff.readUInt32BE(at + 8), length = woff.readUInt32BE(at + 12);
        const data = woff.subarray(offset, offset + packed);
        out.set(woff.toString("latin1", at, at + 4), packed < length ? inflateSync(data) : Buffer.from(data));
    }
    return out;
}

/** Code point → glyph, from the best Unicode subtable of `cmap`. */
export function glyphs(cmap) {
    const subtables = [];
    for (let i = 0, n = cmap.readUInt16BE(2); i < n; i++) {
        const offset = cmap.readUInt32BE(4 + i * 8 + 4), format = cmap.readUInt16BE(offset);
        if (format === 4 || format === 12) subtables.push({ offset, format });
    }
    const best = subtables.sort((a, b) => b.format - a.format)[0];
    if (!best) throw new Error("no Unicode cmap");
    const at = best.offset;
    if (best.format === 12) return code => {
        for (let i = 0, n = cmap.readUInt32BE(at + 12); i < n; i++) {
            const g = at + 16 + i * 12, from = cmap.readUInt32BE(g);
            if (code >= from && code <= cmap.readUInt32BE(g + 4)) return cmap.readUInt32BE(g + 8) + code - from;
        }
        return 0;
    };
    const count = cmap.readUInt16BE(at + 6) / 2, ends = at + 14, starts = ends + count * 2 + 2, deltas = starts + count * 2, offsets = deltas + count * 2;
    return code => {
        for (let i = 0; i < count; i++) {
            if (code > cmap.readUInt16BE(ends + i * 2)) continue;
            const start = cmap.readUInt16BE(starts + i * 2);
            if (code < start) return 0;
            const delta = cmap.readUInt16BE(deltas + i * 2), offset = cmap.readUInt16BE(offsets + i * 2);
            if (!offset) return (code + delta) & 0xffff;
            const glyph = cmap.readUInt16BE(offsets + i * 2 + offset + (code - start) * 2);
            return glyph && (glyph + delta) & 0xffff;
        }
        return 0;
    };
}

/** Where the glyph indices of the parts of a composite glyph stand. */
function parts(glyph) {
    const at = [];
    if (glyph.length < 10 || glyph.readInt16BE(0) >= 0) return at;
    for (let p = 10, more = true; more;) {
        const flags = glyph.readUInt16BE(p);
        at.push(p + 2);
        p += 4 + (flags & 1 ? 4 : 2) + (flags & 8 ? 2 : flags & 64 ? 4 : flags & 128 ? 8 : 0);
        more = (flags & 32) !== 0;
    }
    return at;
}

const sum = data => {
    let total = 0;
    for (let i = 0; i < data.length; i += 4) total = (total + data.readUInt32BE(i)) >>> 0;
    return total;
};
/** A glyph without its hinting instructions: the hands are read on screens dense enough, and the bytes are the instrument's. */
function unhinted(glyph) {
    if (glyph.length < 10) return Buffer.from(glyph);
    const contours = glyph.readInt16BE(0);
    if (contours >= 0) {
        const at = 10 + contours * 2, length = glyph.readUInt16BE(at);
        return Buffer.concat([glyph.subarray(0, at), Buffer.alloc(2), glyph.subarray(at + 2 + length)]);
    }
    const data = Buffer.from(glyph);
    let p = 10, hinted = false;
    for (let more = true; more;) {
        const flags = data.readUInt16BE(p);
        hinted ||= (flags & 0x100) !== 0;
        data.writeUInt16BE(flags & ~0x100, p); // WE_HAVE_INSTRUCTIONS: they follow the last part
        p += 4 + (flags & 1 ? 4 : 2) + (flags & 8 ? 2 : flags & 64 ? 4 : flags & 128 ? 8 : 0);
        more = (flags & 32) !== 0;
    }
    return hinted ? data.subarray(0, p) : data;
}
const padded = data => data.length % 4 ? Buffer.concat([data, Buffer.alloc(4 - data.length % 4)]) : data;

/** One file of a font: its tables and how to find a glyph in them. */
function source(woff) {
    const font = tables(woff), look = glyphs(font.get("cmap"));
    const loca = font.get("loca"), glyf = font.get("glyf"), long = font.get("head").readInt16BE(50) === 1;
    const offset = g => long ? loca.readUInt32BE(g * 4) : loca.readUInt16BE(g * 2) * 2;
    return { font, look, glyph: g => glyf.subarray(offset(g), offset(g + 1)) };
}

/** A font with the glyphs of `codes` ( and of those `extra` ones it has ) alone, as a WOFF file, from the files `woffs`
 *  of one font. */
export function cut(woffs, codes, extra = []) {
    const sources = woffs.map(source), first = sources[0].font;
    const found = code => sources.findIndex(s => s.look(code));
    const missing = codes.filter(code => found(code) < 0).map(code => String.fromCodePoint(code));
    if (missing.length) throw new Error(`the font lacks: ${missing.join("")}`);

    // a glyph is named by its file and its number there; glyph 0 of the first file is the missing one
    const key = (file, g) => file * 0x10000 + g, kept = new Set([0]);
    const take = (file, g) => {
        if (kept.has(key(file, g))) return;
        kept.add(key(file, g));
        const data = sources[file].glyph(g);
        for (const at of parts(data)) take(file, data.readUInt16BE(at));
    };
    const chars = [...new Set([...codes, ...extra])].sort((x, y) => x - y).flatMap(code => {
        const file = found(code);
        if (file < 0) return [];
        const g = sources[file].look(code);
        take(file, g);
        return [[code, key(file, g)]];
    });
    const order = [...kept].sort((x, y) => x - y), renumbered = new Map(order.map((k, i) => [k, i]));
    const fileOfKey = k => Math.floor(k / 0x10000), numberOfKey = k => k % 0x10000;

    const shapes = order.map(k => {
        const file = fileOfKey(k), data = unhinted(sources[file].glyph(numberOfKey(k)));
        for (const at of parts(data)) data.writeUInt16BE(renumbered.get(key(file, data.readUInt16BE(at))), at);
        return padded(data);
    });
    const newLoca = Buffer.alloc((order.length + 1) * 4);
    shapes.reduce((at, shape, i) => { newLoca.writeUInt32BE(at + shape.length, (i + 1) * 4); return at + shape.length; }, 0);

    const newHmtx = Buffer.alloc(order.length * 4);
    order.forEach((k, i) => {
        const { font } = sources[fileOfKey(k)], g = numberOfKey(k), hmtx = font.get("hmtx"), metrics = font.get("hhea").readUInt16BE(34);
        newHmtx.writeUInt16BE(hmtx.readUInt16BE(Math.min(g, metrics - 1) * 4), i * 4);
        newHmtx.writeInt16BE(g < metrics ? hmtx.readInt16BE(g * 4 + 2) : hmtx.readInt16BE(metrics * 4 + (g - metrics) * 2), i * 4 + 2);
    });
    const hhea = Buffer.from(first.get("hhea"));
    hhea.writeUInt16BE(order.length, 34);
    // the limits and the box of the whole font are the largest of its files
    const maxp = Buffer.from(first.get("maxp")), head = Buffer.from(first.get("head"));
    for (const { font } of sources) {
        for (let at = 6; at < maxp.length; at += 2) maxp.writeUInt16BE(Math.max(maxp.readUInt16BE(at), font.get("maxp").readUInt16BE(at)), at);
        for (const at of [36, 38]) head.writeInt16BE(Math.min(head.readInt16BE(at), font.get("head").readInt16BE(at)), at);
        for (const at of [40, 42]) head.writeInt16BE(Math.max(head.readInt16BE(at), font.get("head").readInt16BE(at)), at);
    }
    maxp.writeUInt16BE(order.length, 4);

    // cmap: format 4, a segment for each character and the closing one
    const segments = [...chars.map(([code, k]) => [code, (renumbered.get(k) - code) & 0xffff]), [0xffff, 1]];
    const n = segments.length, subtable = Buffer.alloc(16 + n * 8), search = 2 * 2 ** Math.floor(Math.log2(n));
    [4, subtable.length, 0, n * 2, search, Math.log2(search / 2), n * 2 - search].forEach((v, i) => subtable.writeUInt16BE(v, i * 2));
    segments.forEach(([code, delta], i) => {
        subtable.writeUInt16BE(code, 14 + i * 2);
        subtable.writeUInt16BE(code, 16 + n * 2 + i * 2);
        subtable.writeUInt16BE(delta, 16 + n * 4 + i * 2);
    });
    const cmapHead = Buffer.from([0, 0, 0, 1, 0, 3, 0, 1, 0, 0, 0, 12]);
    const post = Buffer.from(first.get("post").subarray(0, 32));
    post.writeUInt32BE(0x00030000, 0); // no glyph names
    head.writeUInt32BE(0, 8);
    head.writeInt16BE(1, 50);

    // what shaping and vertical writing need is left out: the balloons write these scripts character by character
    const out = new Map([["cmap", Buffer.concat([cmapHead, subtable])], ["glyf", Buffer.concat(shapes)], ["head", head], ["hhea", hhea], ["hmtx", newHmtx], ["loca", newLoca], ["maxp", maxp], ["post", post]]);
    for (const tag of ["OS/2", "gasp", "name"]) if (first.has(tag)) out.set(tag, first.get(tag));
    return pack(new Map([...out].sort(([x], [y]) => x < y ? -1 : 1)), head);
}

function pack(out, head) {
    const count = out.size, sfntHead = 12 + count * 16;
    // the checksum of the whole font goes into `head`
    const directory = Buffer.alloc(sfntHead), search = 16 * 2 ** Math.floor(Math.log2(count));
    directory.writeUInt32BE(0x10000, 0);
    [count, search, Math.log2(search / 16), count * 16 - search].forEach((v, i) => directory.writeUInt16BE(v, 4 + i * 2));
    let at = sfntHead, i = 0, total = 0;
    for (const [tag, data] of out) {
        directory.write(tag, 12 + i * 16, "latin1");
        [sum(padded(data)), at, data.length].forEach((v, k) => directory.writeUInt32BE(v, 16 + i * 16 + k * 4));
        total = (total + sum(padded(data))) >>> 0;
        at += padded(data).length;
        i++;
    }
    head.writeUInt32BE((0xb1b0afba - ((total + sum(directory)) >>> 0)) >>> 0, 8);

    const header = Buffer.alloc(44 + count * 20), bodies = [];
    header.write("wOFF", 0, "latin1");
    header.writeUInt32BE(0x10000, 4);
    header.writeUInt16BE(count, 12);
    header.writeUInt32BE(at, 16);
    let offset = header.length;
    i = 0;
    for (const [tag, data] of out) {
        const small = deflateSync(data, { level: 9 }), body = small.length < data.length ? small : data;
        header.write(tag, 44 + i * 20, "latin1");
        [offset, body.length, data.length, directory.readUInt32BE(16 + i * 16)].forEach((v, k) => header.writeUInt32BE(v, 48 + i * 20 + k * 4));
        bodies.push(padded(body));
        offset += padded(body).length;
        i++;
    }
    header.writeUInt32BE(offset, 8);
    return Buffer.concat([header, ...bodies]);
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
    const from = process.argv[2];
    if (!from) { console.error("node client-web/fonts.mjs <folder with the unpacked @fontsource packages>"); process.exit(1); }
    const files = readdirSync(from, { recursive: true }).map(f => path.join(from, f));
    for (const [lang, font, scripts] of HANDS) {
        const sources = scripts.map(script => {
            const name = `${font}-${script}-400-normal.woff`, found = files.find(f => path.basename(f) === name);
            if (!found) throw new Error(`${name} is not in ${from}`);
            return found;
        });
        const small = cut(sources.map(f => readFileSync(f)), written(lang), whole(lang) ? keyboard(lang) : []), target = fileOf(lang, font);
        mkdirSync(path.dirname(target), { recursive: true });
        writeFileSync(target, small);
        copyFileSync(path.join(path.dirname(sources[0]), "../LICENSE"), path.join(path.dirname(target), "LICENSE"));
        console.log(`${lang}: ${written(lang).length} characters, ${small.length} bytes`);
    }
}
