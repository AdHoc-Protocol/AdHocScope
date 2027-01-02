// A pen that draws like a hand: every line is drawn twice, a little bent and a little off, and an area is hatched with
// strokes. The chance comes from a seed, so the same sources give the same files.

/** A small seeded generator of numbers in 0..1 (mulberry32). */
export function chance(seed) {
	let a = seed >>> 0
	return () => {
		a = (a + 0x6d2b79f5) >>> 0
		let t = a
		t = Math.imul(t ^ (t >>> 15), t | 1)
		t ^= t + Math.imul(t ^ (t >>> 7), t | 61)
		return ((t ^ (t >>> 14)) >>> 0) / 4294967296
	}
}

const n = v => Math.round(v * 10) / 10
const P = p => `${n(p[0])} ${n(p[1])}`

export class Pen {
	constructor(seed = 1, roughness = 1) {
		this.random = chance(seed)
		this.roughness = roughness
	}

	/** A number from -a to a. */
	off(a) {
		return (this.random() * 2 - 1) * a * this.roughness
	}

	/** One stroke from `a` to `b`: a curve that bends a little to one side. */
	stroke(a, b, most = 1.6) {
		const dx = b[0] - a[0], dy = b[1] - a[1], length = Math.hypot(dx, dy) || 1
		const off = Math.min(most, length / 14), bow = this.off(Math.min(3, length / 90))
		const nx = -dy / length, ny = dx / length
		const along = t => [a[0] + dx * t + nx * bow + this.off(off * .6), a[1] + dy * t + ny * bow + this.off(off * .6)]
		const from = [a[0] + this.off(off), a[1] + this.off(off)], to = [b[0] + this.off(off), b[1] + this.off(off)]
		return `M${P(from)}C${P(along(.3))} ${P(along(.72))} ${P(to)}`
	}

	/** A straight line, drawn twice. */
	line(x1, y1, x2, y2) {
		return this.stroke([x1, y1], [x2, y2]) + this.stroke([x1, y1], [x2, y2], 1.1)
	}

	/** Straight edges through `points`; `closed` - back to the first. */
	edges(points, closed = true) {
		let d = ""
		const last = closed ? points.length : points.length - 1
		for (let i = 0; i < last; i++) {
			const a = points[i], b = points[(i + 1) % points.length]
			d += this.line(a[0], a[1], b[0], b[1])
		}
		return d
	}

	rect(x, y, w, h) {
		return this.edges([[x, y], [x + w, y], [x + w, y + h], [x, y + h]])
	}

	/** A smooth curve through `points` (Catmull-Rom), each of them moved a little; drawn twice. */
	smooth(points, closed = false, wobble = 1.2) {
		let d = ""
		for (let pass = 0; pass < 2; pass++) {
			const moved = points.map(p => [p[0] + this.off(wobble), p[1] + this.off(wobble)])
			d += through(moved, closed)
		}
		return d
	}

	ellipse(cx, cy, rx, ry) {
		let d = ""
		for (let pass = 0; pass < 2; pass++) {
			const count = Math.max(10, Math.round((rx + ry) / 7)), start = this.random() * Math.PI * 2, points = []
			const over = .25 + this.random() * .25
			const wobble = Math.min(1.6, (rx + ry) / 30)
			for (let i = 0; i <= count; i++) {
				const t = start + (Math.PI * 2 + over) * i / count
				points.push([cx + Math.cos(t) * (rx + this.off(wobble)), cy + Math.sin(t) * (ry + this.off(wobble))])
			}
			d += through(points, false)
		}
		return d
	}

	/** A part of a circle from angle `from` to `to` (radians, clockwise from the right). */
	arc(cx, cy, r, from, to) {
		const count = Math.max(4, Math.ceil(Math.abs(to - from) * r / 12)), points = []
		for (let i = 0; i <= count; i++) {
			const t = from + (to - from) * i / count
			points.push([cx + Math.cos(t) * r, cy + Math.sin(t) * r])
		}
		return this.smooth(points, false, .8)
	}

	/** Hatching of the polygon: parallel strokes `gap` apart, at `angle` degrees. */
	hatch(points, gap = 7, angle = -41) {
		const a = angle * Math.PI / 180, cos = Math.cos(a), sin = Math.sin(a)
		const turned = points.map(([x, y]) => [x * cos + y * sin, -x * sin + y * cos])
		const back = ([x, y]) => [x * cos - y * sin, x * sin + y * cos]
		const ys = turned.map(p => p[1]), top = Math.min(...ys), bottom = Math.max(...ys)
		let d = ""
		for (let y = top + gap / 2; y < bottom; y += gap) {
			const cuts = []
			for (let i = 0; i < turned.length; i++) {
				const p = turned[i], q = turned[(i + 1) % turned.length]
				if ((p[1] <= y) !== (q[1] <= y)) cuts.push(p[0] + (q[0] - p[0]) * (y - p[1]) / (q[1] - p[1]))
			}
			cuts.sort((m, k) => m - k)
			for (let i = 0; i + 1 < cuts.length; i += 2) d += this.stroke(back([cuts[i], y]), back([cuts[i + 1], y]), 1)
		}
		return d
	}
}

/** The path of a smooth curve through the points. */
export function through(points, closed) {
	const count = points.length
	const at = i => closed ? points[(i + count) % count] : points[Math.max(0, Math.min(count - 1, i))]
	let d = `M${P(points[0])}`
	for (let i = 0; i < (closed ? count : count - 1); i++) {
		const p0 = at(i - 1), p1 = at(i), p2 = at(i + 1), p3 = at(i + 2)
		d += `C${P([p1[0] + (p2[0] - p0[0]) / 6, p1[1] + (p2[1] - p0[1]) / 6])} ${P([p2[0] - (p3[0] - p1[0]) / 6, p2[1] - (p3[1] - p1[1]) / 6])} ${P(p2)}`
	}
	return closed ? d + "Z" : d
}

/** The outline of a cloud around (cx, cy), w by h: points along bumps. */
export function cloud(cx, cy, w, h, bumps = 9) {
	const points = [], rx = w / 2, ry = h / 2
	for (let i = 0; i < bumps; i++) {
		const a = Math.PI * 2 * i / bumps - Math.PI / 2, b = Math.PI * 2 * (i + 1) / bumps - Math.PI / 2, m = (a + b) / 2
		const inner = .82, outer = i % 2 ? 1.06 : 1.16
		points.push([cx + Math.cos(a) * rx * inner, cy + Math.sin(a) * ry * inner])
		points.push([cx + Math.cos(a + (m - a) * .4) * rx * outer, cy + Math.sin(a + (m - a) * .4) * ry * outer])
		points.push([cx + Math.cos(b - (b - m) * .4) * rx * outer, cy + Math.sin(b - (b - m) * .4) * ry * outer])
	}
	return points
}
