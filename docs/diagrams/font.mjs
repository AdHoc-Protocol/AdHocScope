// The widths of the letters of the hand font, read from its WOFF2 file, so that the generator knows whether a text fits
// its place. Only what is needed is read: the table of characters (cmap) and the table of widths (hmtx).
import {readFileSync} from "node:fs"
import {brotliDecompressSync} from "node:zlib"

const KNOWN = ["cmap", "head", "hhea", "hmtx", "maxp", "name", "OS/2", "post", "cvt ", "fpgm", "glyf", "loca", "prep", "CFF ",
	"VORG", "EBDT", "EBLC", "gasp", "hdmx", "kern", "LTSH", "PCLT", "VDMX", "vhea", "vmtx", "BASE", "GDEF", "GPOS", "GSUB",
	"EBSC", "JSTF", "MATH", "CBDT", "CBLC", "COLR", "CPAL", "SVG ", "sbix", "acnt", "avar", "bdat", "bloc", "bsln", "cvar",
	"fdsc", "feat", "fmtx", "fvar", "gvar", "hsty", "just", "lcar", "mort", "morx", "opbd", "prop", "trak", "Zapf", "Silf",
	"Glat", "Gloc", "Feat", "Sill"]

export function readFont(file) {
	const data = readFileSync(file)
	if (data.toString("latin1", 0, 4) !== "wOF2") throw new Error(`${file} is not a WOFF2 file`)
	const count = data.readUInt16BE(12), packed = data.readUInt32BE(20)
	let at = 48
	const base128 = () => {
		let value = 0
		for (;;) {
			const byte = data[at++]
			value = value * 128 + (byte & 127)
			if (byte < 128) return value
		}
	}
	const entries = []
	for (let i = 0; i < count; i++) {
		const flags = data[at++]
		let tag = KNOWN[flags & 63]
		if ((flags & 63) === 63) {
			tag = data.toString("latin1", at, at + 4)
			at += 4
		}
		const version = flags >> 6
		let length = base128()
		// glyf and loca are transformed at version 0, any other table at a version other than 0
		if (tag === "glyf" || tag === "loca" ? version === 0 : version !== 0) length = base128()
		entries.push({tag, length, version})
	}
	const bytes = brotliDecompressSync(data.subarray(at, at + packed))
	const tables = {}
	let from = 0
	for (const e of entries) {
		tables[e.tag] = {bytes: bytes.subarray(from, from + e.length), version: e.version}
		from += e.length
	}
	if (tables.hmtx.version !== 0) throw new Error(`${file}: a transformed table of widths is not read`)
	const unitsPerEm = tables.head.bytes.readUInt16BE(18), metrics = tables.hhea.bytes.readUInt16BE(34)
	const width = glyph => tables.hmtx.bytes.readUInt16BE(4 * Math.min(glyph, metrics - 1))

	// cmap: the subtable of format 4 (the characters of the basic plane)
	const cmap = tables.cmap.bytes
	const glyphs = new Map()
	for (let i = 0; i < cmap.readUInt16BE(2); i++) {
		const offset = cmap.readUInt32BE(8 + 8 * i)
		if (cmap.readUInt16BE(offset) !== 4) continue
		const segments = cmap.readUInt16BE(offset + 6) / 2
		const ends = offset + 14, starts = ends + 2 * segments + 2, deltas = starts + 2 * segments, ranges = deltas + 2 * segments
		for (let s = 0; s < segments; s++) {
			const start = cmap.readUInt16BE(starts + 2 * s), end = cmap.readUInt16BE(ends + 2 * s)
			const delta = cmap.readUInt16BE(deltas + 2 * s), range = cmap.readUInt16BE(ranges + 2 * s)
			for (let c = start; c <= end && c !== 0xffff; c++) {
				let glyph = range ? cmap.readUInt16BE(ranges + 2 * s + range + 2 * (c - start)) : c
				if (!range || glyph) glyph = (glyph + delta) & 0xffff
				if (glyph) glyphs.set(c, glyph)
			}
		}
	}

	return {
		data,
		/** The width of the text at a size in pixels. A character that the font does not have is drawn by a font of the
		 *  system: its width is a guess. */
		width(text, size) {
			let sum = 0
			for (const ch of text) {
				const glyph = glyphs.get(ch.codePointAt(0))
				sum += glyph !== undefined ? width(glyph) / unitsPerEm : ch.codePointAt(0) >= 0x2e80 ? 1 : .58
			}
			return sum * size
		},
	}
}
