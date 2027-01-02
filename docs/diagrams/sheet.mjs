// One picture: a sheet of paper with dots, on it shapes drawn by the pen, words in the hand font and moving dots on the
// wires. The picture is one SVG with its style and its font inside, without a script, so GitHub shows it as it is. Its
// colors follow the light or dark theme of the reader.
import {cloud, Pen, through} from "./pen.mjs"

const THEME = `
	:root { color-scheme: light dark; --paper: #fffdf8; --ink: #3a3f4a; --muted: #59616f; --frame: #cfd5de; --dot: #e3e1da;
		--card: #ffffff; --soft: #eceff4; --hatch: #b9cbe3; --blue: #2f6fde; --green: #23784a; --amber: #9a5c00; --red: #c4352b;
		--violet: #7445b8; --night: #20242c; --light: #eef1f6; }
	@media (prefers-color-scheme: dark) { :root { --paper: #171b22; --ink: #c9d0dc; --muted: #a0a8b6; --frame: #343b47;
		--dot: #262c36; --card: #1a1e26; --soft: #262d38; --hatch: #3c5576; --blue: #6b9bf2; --green: #5cc27e; --amber: #e0a84a;
		--red: #ef6a5f; --violet: #b595ea; --night: #0f1217; } }
	text { font-family: "Scope Hand", "Segoe Print", "Bradley Hand", "Comic Sans MS", cursive; font-weight: 400; fill: var(--ink); }
	text.mono { font-family: ui-monospace, Consolas, Menlo, monospace; }
	.o { fill: none; stroke: var(--ink); stroke-width: 1.8; stroke-linecap: round; stroke-linejoin: round; }
	.h { fill: none; stroke: var(--hatch); stroke-width: 1.5; stroke-linecap: round; }
	.glow { fill: none; stroke-width: 6; stroke-linecap: round; opacity: .16; }
	@media (prefers-reduced-motion: reduce) { .dot { display: none; } * { animation: none !important; } }
`

const escape = s => String(s).replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;")
const color = name => `var(--${name})`
const n = v => Math.round(v * 10) / 10

export class Sheet {
	constructor({name, width = 830, height, title, desc, font, seed = 7}) {
		this.name = name
		this.width = width
		this.height = height
		this.title = title
		this.desc = desc
		this.font = font
		this.pen = new Pen(seed)
		this.parts = []
		this.styles = []
		this.boxes = [] // where the words are, to see that no two of them lie on each other
		this.ids = 0
	}

	add(markup) {
		this.parts.push(markup)
	}

	/** Styles of this picture only. */
	css(text) {
		this.styles.push(text)
	}

	/** Everything that `draw` draws goes into one group. */
	group(attrs, draw) {
		this.add(`<g ${Object.entries(attrs).map(([k, v]) => `${k}="${escape(v)}"`).join(" ")}>`)
		draw()
		this.add("</g>")
	}

	outline(d, {pen = "ink", width, dash, cls = "o", opacity} = {}) {
		const style = [pen !== "ink" && cls === "o" ? `stroke:${color(pen)}` : "", width ? `stroke-width:${width}` : "",
			dash ? `stroke-dasharray:${dash}` : "", opacity !== undefined ? `opacity:${opacity}` : ""].filter(Boolean).join(";")
		this.add(`<path class="${cls}" d="${d}"${style ? ` style="${style}"` : ""}/>`)
	}

	flat(points, fill, opacity) {
		this.add(`<path d="M${points.map(p => `${n(p[0])} ${n(p[1])}`).join("L")}Z" style="fill:${color(fill)}${opacity !== undefined ? `;opacity:${opacity}` : ""}"/>`)
	}

	/** The inside of a shape: a flat color, and strokes over it when `hatch` names their color. */
	inside(points, {fill, hatch, gap = 7, angle = -41} = {}) {
		if (fill) this.flat(points, fill)
		if (hatch) this.add(`<path class="h" d="${this.pen.hatch(points, gap, angle)}"${hatch !== "hatch" ? ` style="stroke:${color(hatch)};opacity:.45"` : ""}/>`)
	}

	poly(points, options = {}) {
		this.inside(points, options)
		if (options.pen !== "none") this.outline(this.pen.edges(points), options)
	}

	rect(x, y, w, h, options = {}) {
		this.poly([[x, y], [x + w, y], [x + w, y + h], [x, y + h]], options)
	}

	line(x1, y1, x2, y2, options = {}) {
		this.outline(this.pen.line(x1, y1, x2, y2), options)
	}

	curve(points, options = {}) {
		this.outline(this.pen.smooth(points, false, options.wobble ?? 1), options)
	}

	ellipse(cx, cy, rx, ry, options = {}) {
		if (options.fill || options.hatch) {
			const points = []
			for (let i = 0; i < 24; i++) points.push([cx + Math.cos(i * Math.PI / 12) * rx, cy + Math.sin(i * Math.PI / 12) * ry])
			this.inside(points, options)
		}
		if (options.pen !== "none") this.outline(this.pen.ellipse(cx, cy, rx, ry), options)
	}

	arc(cx, cy, r, from, to, options = {}) {
		this.outline(this.pen.arc(cx, cy, r, from, to), options)
	}

	cloud(cx, cy, w, h, options = {}) {
		const points = cloud(cx, cy, w, h)
		if (options.fill) this.add(`<path d="${through(points, true)}" style="fill:${color(options.fill)}"/>`)
		if (options.hatch) this.add(`<path class="h" d="${this.pen.hatch(points, options.gap ?? 9, -30)}"/>`)
		this.outline(this.pen.smooth([...points, points[0]], false, .8), options)
	}

	/** A dot, not drawn by the pen: a lamp. */
	spot(cx, cy, r, fill, opacity) {
		this.add(`<circle cx="${n(cx)}" cy="${n(cy)}" r="${r}" style="fill:${color(fill)}${opacity !== undefined ? `;opacity:${opacity}` : ""}"/>`)
	}

	// ------------------------------------------------------------------------------------------------------------ words

	/** The lines of `text` no wider than `max`. A word of a script without spaces breaks between characters. */
	wrap(text, size, max) {
		const lines = []
		for (const paragraph of String(text).split("\n")) {
			let line = ""
			const words = paragraph.split(" ").flatMap(w => this.font.width(w, size) > max && /[\u2e80-\u9fff\uac00-\ud7af]/.test(w) ? [...w] : [w])
			for (const word of words) {
				const joined = line ? line + (/[\u2e80-\u9fff]$/.test(line) && /^[\u2e80-\u9fff]/.test(word) ? "" : " ") + word : word
				if (this.font.width(joined, size) <= max || !line) line = joined
				else {
					lines.push(line)
					line = word
				}
			}
			lines.push(line)
		}
		return lines
	}

	/** Writes `text` with its first baseline at (x, y). `max`: the width of its place; `rows`: the most lines there.
	 *  Returns the baseline that a line after it would have. A text that does not fit, leaves the picture or lies on
	 *  another text is an error: a translation cannot spoil a picture without a word about it. */
	text(x, y, text, {size = 15, fill = "ink", anchor = "middle", max, rows = 1, lh = Math.round(size * 1.28), mono = false} = {}) {
		const lines = max && !mono ? this.wrap(text, size, max) : String(text).split("\n")
		const wide = line => mono ? line.length * size * .55 : this.font.width(line, size)
		if (lines.length > rows || max && lines.some(l => wide(l) > max + .5))
			throw new Error(`${this.name}: "${text}" does not fit into ${max} px and ${rows} line(s) at size ${size} (${lines.map(l => Math.round(wide(l))).join(", ")})`)
		lines.forEach((line, i) => {
			const at = y + i * lh, w = wide(line)
			const left = anchor === "middle" ? x - w / 2 : anchor === "end" ? x - w : x
			const box = {left, right: left + w, top: at - size * .72, bottom: at + size * .18, line}
			if (box.left < 4 || box.right > this.width - 4 || box.top < 2 || box.bottom > this.height - 2)
				throw new Error(`${this.name}: "${line}" leaves the picture (${n(box.left)}..${n(box.right)}, ${n(at)})`)
			const hit = this.boxes.find(b => b.left < box.right && box.left < b.right && b.top < box.bottom && box.top < b.bottom)
			if (hit) throw new Error(`${this.name}: "${line}" lies on "${hit.line}"`)
			this.boxes.push(box)
			this.add(`<text x="${n(x)}" y="${n(at)}" font-size="${size}" text-anchor="${anchor}"${mono ? ` class="mono"` : ""}${fill !== "ink" ? ` style="fill:${color(fill)}"` : ""}>${escape(line)}</text>`)
		})
		return y + lines.length * lh
	}

	/** A number in a filled circle. */
	badge(x, y, number, pen = "ink") {
		this.spot(x, y, 12, pen)
		this.add(`<text x="${n(x)}" y="${n(y + 5)}" font-size="15" text-anchor="middle" style="fill:${color("paper")}">${escape(number)}</text>`)
	}

	// ------------------------------------------------------------------------------------------------------------ wires

	/** A wire through `points`, with dots that run along it: `dots` of them each way (`back`: both ways). */
	wire(points, {pen = "blue", dots = 2, seconds = 2.8, back = true, dashed = false, head = false, width = 2.2} = {}) {
		const id = `w${++this.ids}`
		const path = through(points, false)
		this.add(`<path id="${id}" d="${path}" style="fill:none;stroke:none"/>`)
		if (!dashed) this.add(`<path class="glow" d="${path}" style="stroke:${color(pen)}"/>`)
		this.outline(this.pen.smooth(points, false, .7), {pen, width, dash: dashed ? "7 7" : undefined})
		if (head) this.head(points[points.length - 2], points[points.length - 1], pen)
		for (const reverse of back ? [false, true] : [false]) for (let i = 0; i < dots; i++) {
			const begin = -(seconds * i) / dots - (reverse ? seconds / (2 * dots) : 0)
			this.add(`<circle class="dot" r="4" style="fill:${color(pen)}"><animateMotion dur="${seconds}s" begin="${Math.round(begin * 100) / 100}s" repeatCount="indefinite"${reverse ? ` keyPoints="1;0" keyTimes="0;1" calcMode="linear"` : ""}><mpath href="#${id}"/></animateMotion></circle>`)
		}
	}

	/** The head of an arrow that goes from `a` and ends at `b`. */
	head(a, b, pen = "ink", size = 11) {
		const t = Math.atan2(b[1] - a[1], b[0] - a[0])
		const side = s => [b[0] - Math.cos(t + s) * size, b[1] - Math.sin(t + s) * size]
		this.poly([b, side(.45), side(-.45)], {pen, fill: pen, width: 1.4})
	}

	arrow(x1, y1, x2, y2, {pen = "ink", dashed = false, width, both = false} = {}) {
		this.outline(this.pen.line(x1, y1, x2, y2), {pen, width, dash: dashed ? "6 6" : undefined})
		this.head([x1, y1], [x2, y2], pen)
		if (both) this.head([x2, y2], [x1, y1], pen)
	}

	toString() {
		const face = `@font-face { font-family: "Scope Hand"; src: url(data:font/woff2;base64,${this.font.data.toString("base64")}) format("woff2"); }`
		const {width: w, height: h} = this
		return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${w} ${h}" width="${w}" height="${h}" role="img" aria-labelledby="t d">
<title id="t">${escape(this.title)}</title>
<desc id="d">${escape(this.desc)}</desc>
<!-- Made by docs/diagrams/draw.mjs. Do not edit this file: edit the sources and run the script. -->
<style>${face}${THEME}${this.styles.join("\n")}</style>
<defs><pattern id="dots" width="20" height="20" patternUnits="userSpaceOnUse"><circle cx="1.5" cy="1.5" r="1.1" style="fill:var(--dot)"/></pattern></defs>
<rect x="1" y="1" width="${w - 2}" height="${h - 2}" rx="14" style="fill:var(--paper);stroke:var(--frame)"/>
<rect x="1" y="1" width="${w - 2}" height="${h - 2}" rx="14" fill="url(#dots)"/>
${this.parts.join("\n")}
</svg>
`
	}
}
