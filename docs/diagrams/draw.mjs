// Draws the diagrams of the documentation: docs/*.svg, from the words in words/en.mjs. A scene with `dir` is the
// picture of one instrument and goes into that folder of the repository. An instrument may keep its pictures in a file
// of its own, instruments/<name>.mjs, that exports `scenes` and `words` as scenes.mjs and words/en.mjs have them.
//
//   node docs/diagrams/draw.mjs              every picture
//   node docs/diagrams/draw.mjs chain link   only these
//
// It needs Node.js only. The pictures are made from the sources: do not edit the .svg files by hand.
import {mkdirSync, readdirSync, writeFileSync} from "node:fs"
import {dirname, join} from "node:path"
import {fileURLToPath, pathToFileURL} from "node:url"
import {readFont} from "./font.mjs"
import {Sheet} from "./sheet.mjs"
import {SCENES} from "./scenes.mjs"
import words from "./words/en.mjs"

const here = dirname(fileURLToPath(import.meta.url))
const font = readFont(join(here, "font/coming-soon-latin.woff2"))
const scenes = {...SCENES}, allWords = {...words}
for (const file of readdirSync(join(here, "instruments")).filter(f => f.endsWith(".mjs")).sort()) {
	const own = await import(pathToFileURL(join(here, "instruments", file)))
	for (const name of Object.keys(own.scenes)) {
		if (scenes[name]) throw new Error(`two pictures "${name}": ${file}`)
		scenes[name] = own.scenes[name]
		allWords[name] = own.words[name]
	}
}
const only = process.argv.slice(2)
for (const name of only) if (!scenes[name]) throw new Error(`no picture "${name}": ${Object.keys(scenes).join(", ")}`)

for (const [name, {width = 830, height, draw, dir}] of Object.entries(scenes)) {
	if (only.length && !only.includes(name)) continue
	const t = allWords[name]
	const sheet = new Sheet({name, width, height, title: t.title, desc: t.desc, font})
	draw(sheet, t)
	const to = dir ?? "docs"
	mkdirSync(join(here, "../..", to), {recursive: true})
	writeFileSync(join(here, "../..", to, `${name}.svg`), sheet.toString())
	console.log(`${to}/${name}.svg`)
}
