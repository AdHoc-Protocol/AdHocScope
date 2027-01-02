// The small drawings of the pictures. Each takes the sheet and the place of its middle, unless its comment says more.

/** Radio waves: `count` arcs on the left (side -1), on the right (side 1) or on both sides of (x, y). */
export function waves(s, x, y, {pen = "green", count = 3, side = 0} = {}) {
	for (let i = 1; i <= count; i++) {
		if (side >= 0) s.arc(x, y, 6 + i * 7, -.7, .7, {pen, width: 1.6})
		if (side <= 0) s.arc(x, y, 6 + i * 7, Math.PI - .7, Math.PI + .7, {pen, width: 1.6})
	}
}

/** A mast with the two rods of a dipole antenna at its top; (x, y) is the top. */
export function antenna(s, x, y, {pen = "ink", height = 50} = {}) {
	s.line(x, y, x, y + height, {pen})
	s.line(x - 18, y - 18, x - 2, y, {pen, width: 2.6})
	s.line(x + 2, y, x + 18, y - 18, {pen, width: 2.6})
	s.line(x - 11, y + height, x + 11, y + height, {pen})
	s.spot(x, y, 3.5, pen)
}

/** A receiver the size of a flash drive: its body from (x, y), 70 by 30, its USB plug to the right, the socket of the
 *  antenna to the left. */
export function dongle(s, x, y, {pen = "ink", dash} = {}) {
	s.rect(x, y, 70, 30, {pen, fill: "card", hatch: "hatch", gap: 9, dash})
	s.rect(x + 70, y + 7, 19, 16, {pen, fill: "soft", dash})
	s.rect(x - 9, y + 10, 9, 10, {pen, fill: "soft", dash})
	s.spot(x + 58, y + 9, 3, "green")
}

/** A laptop whose screen is w by h from (x, y), with a spectrum and a waterfall on it. */
export function laptop(s, x, y, w = 104, h = 64, {pen = "ink"} = {}) {
	s.rect(x, y, w, h, {pen, fill: "card"})
	s.rect(x + 6, y + 6, w - 12, h - 12, {fill: "night", width: 1.1, pen})
	const left = x + 9, right = x + w - 9, base = y + h * .52
	const points = []
	for (let i = 0; i <= 20; i++) {
		const t = i / 20, peak = Math.exp(-(((t - .3) / .06) ** 2)) * .32 + Math.exp(-(((t - .7) / .045) ** 2)) * .22
		points.push([left + (right - left) * t, base - h * peak - (i % 3) * 1.1])
	}
	s.curve(points, {pen: "blue", width: 1.4, wobble: .3})
	for (const [t, width, fill] of [[.3, 7, "amber"], [.7, 4, "green"]]) {
		const at = left + (right - left) * t
		s.flat([[at - width / 2, base + 4], [at + width / 2, base + 4], [at + width / 2, y + h - 9], [at - width / 2, y + h - 9]], fill, .9)
	}
	const inner = w * .09, outer = w * .18, deck = Math.max(7, w * .11)
	s.poly([[x - inner, y + h], [x + w + inner, y + h], [x + w + outer, y + h + deck], [x - outer, y + h + deck]], {pen, fill: "soft", hatch: "hatch", gap: 6})
}

/** A computer box from (x, y): three shelves with lamps. */
export function server(s, x, y, w = 52, h = 60, {pen = "ink"} = {}) {
	s.rect(x, y, w, h, {pen, fill: "soft"})
	for (let i = 0; i < 3; i++) {
		const at = y + (i + .5) * h / 3
		s.line(x + 8, at, x + w - 20, at, {pen, width: 1.4})
		s.spot(x + w - 10, at, 3, "green")
	}
}

/** A window of a terminal from (x, y). */
export function terminal(s, x, y, w = 48, h = 36, {pen = "ink"} = {}) {
	s.rect(x, y, w, h, {pen, fill: "night"})
	s.curve([[x + 8, y + 11], [x + 15, y + 17], [x + 8, y + 23]], {pen: "green", width: 1.8, wobble: .2})
	s.line(x + 19, y + 25, x + 33, y + 25, {pen: "green", width: 1.8})
}

/** The head of a robot: an AI that acts. */
export function robot(s, x, y, {pen = "violet"} = {}) {
	s.rect(x - 21, y - 14, 42, 33, {pen, fill: "card"})
	s.line(x, y - 14, x, y - 23, {pen})
	s.spot(x, y - 24, 3.5, pen)
	s.spot(x - 9, y - 2, 4.5, pen)
	s.spot(x + 9, y - 2, 4.5, pen)
	s.line(x - 10, y + 10, x + 10, y + 10, {pen})
	s.line(x - 27, y - 3, x - 27, y + 8, {pen})
	s.line(x + 27, y - 3, x + 27, y + 8, {pen})
}

/** A speech bubble with three dots: a chat. */
export function bubble(s, x, y, {pen = "violet"} = {}) {
	s.poly([[x - 26, y - 18], [x + 26, y - 18], [x + 26, y + 11], [x - 5, y + 11], [x - 17, y + 22], [x - 15, y + 11], [x - 26, y + 11]], {pen, fill: "card"})
	for (let i = -1; i <= 1; i++) s.spot(x + i * 11, y - 3.5, 3.2, pen)
}

/** A person: a head and shoulders. */
export function person(s, x, y, {pen = "ink"} = {}) {
	s.ellipse(x, y - 12, 10, 10, {pen, fill: "card"})
	s.curve([[x - 20, y + 20], [x - 16, y + 6], [x, y + 1], [x + 16, y + 6], [x + 20, y + 20]], {pen, wobble: .5})
	s.line(x - 20, y + 20, x + 20, y + 20, {pen})
}

/** A sheet of a file with a folded corner, from (x, y). */
export function file(s, x, y, w = 32, h = 42, {pen = "ink"} = {}) {
	s.poly([[x, y], [x + w - 11, y], [x + w, y + 11], [x + w, y + h], [x, y + h]], {pen, fill: "card"})
	s.line(x + w - 11, y, x + w - 11, y + 11, {pen, width: 1.3})
	s.line(x + w - 11, y + 11, x + w, y + 11, {pen, width: 1.3})
	for (let i = 0; i < 3; i++) s.line(x + 6, y + 19 + i * 7, x + w - 6, y + 19 + i * 7, {pen, width: 1.2})
}

/** A store of records: a drum. */
export function drum(s, x, y, {pen = "ink"} = {}) {
	s.flat([[x - 20, y - 13], [x + 20, y - 13], [x + 20, y + 15], [x - 20, y + 15]], "card")
	s.ellipse(x, y - 13, 20, 6.5, {pen, fill: "soft"})
	s.line(x - 20, y - 13, x - 20, y + 15, {pen})
	s.line(x + 20, y - 13, x + 20, y + 15, {pen})
	s.curve([[x - 20, y + 15], [x - 12, y + 20], [x, y + 21], [x + 12, y + 20], [x + 20, y + 15]], {pen, wobble: .4})
	s.curve([[x - 20, y + 1], [x - 12, y + 6], [x, y + 7], [x + 12, y + 6], [x + 20, y + 1]], {pen, width: 1.3, wobble: .4})
}

/** A loudspeaker with its waves. */
export function speaker(s, x, y, {pen = "ink"} = {}) {
	s.poly([[x - 16, y - 7], [x - 7, y - 7], [x + 5, y - 17], [x + 5, y + 17], [x - 7, y + 7], [x - 16, y + 7]], {pen, fill: "soft"})
	s.arc(x + 6, y, 9, -.8, .8, {pen: "green"})
	s.arc(x + 6, y, 16, -.8, .8, {pen: "green"})
}

/** An airplane seen from above, its nose to the right. */
export function plane(s, x, y, {pen = "ink", size = 1} = {}) {
	const p = (dx, dy) => [x + dx * size, y + dy * size]
	s.poly([p(18, 0), p(13, -3), p(3, -3), p(-7, -17), p(-11, -17), p(-6, -3), p(-13, -3), p(-16, -8), p(-19, -8),
		p(-17, 0), p(-19, 8), p(-16, 8), p(-13, 3), p(-6, 3), p(-11, 17), p(-7, 17), p(3, 3), p(13, 3)], {pen, fill: pen, width: 1})
}

/** A satellite with its two panels. */
export function satellite(s, x, y, {pen = "ink"} = {}) {
	s.rect(x - 7, y - 8, 14, 16, {pen, fill: "soft"})
	s.rect(x - 25, y - 6, 13, 12, {pen, fill: "card", hatch: "hatch", gap: 5})
	s.rect(x + 12, y - 6, 13, 12, {pen, fill: "card", hatch: "hatch", gap: 5})
	s.line(x - 12, y, x - 7, y, {pen})
	s.line(x + 7, y, x + 12, y, {pen})
	s.arc(x, y + 9, 7, .5, Math.PI - .5, {pen})
}

/** A note of music. */
export function note(s, x, y, {pen = "ink"} = {}) {
	s.ellipse(x - 7, y + 9, 5.5, 4, {pen, fill: pen})
	s.ellipse(x + 11, y + 5, 5.5, 4, {pen, fill: pen})
	s.line(x - 2, y + 9, x - 2, y - 13, {pen})
	s.line(x + 16, y + 5, x + 16, y - 17, {pen})
	s.line(x - 2, y - 13, x + 16, y - 17, {pen, width: 3})
}

/** A thermometer. */
export function thermometer(s, x, y, {pen = "ink"} = {}) {
	s.rect(x - 4, y - 17, 8, 25, {pen, fill: "card"})
	s.ellipse(x, y + 12, 7.5, 7.5, {pen, fill: "red"})
	s.line(x, y + 7, x, y - 6, {pen: "red", width: 3})
}

/** A pin on a map. */
export function pin(s, x, y, {pen = "red"} = {}) {
	s.poly([[x, y + 15], [x - 10, y - 2], [x - 7, y - 12], [x, y - 15], [x + 7, y - 12], [x + 10, y - 2]], {pen, fill: "card"})
	s.spot(x, y - 5, 3.5, pen)
}

/** A padlock. */
export function lock(s, x, y, {pen = "ink"} = {}) {
	s.arc(x, y - 4, 9, Math.PI, Math.PI * 2, {pen})
	s.rect(x - 13, y - 4, 26, 20, {pen, fill: "soft"})
	s.spot(x, y + 5, 3, pen)
}

/** An oscilloscope from (x, y), 78 by 52: a screen with a square wave, two knobs, two sockets. */
export function scope(s, x, y, {pen = "ink"} = {}) {
	s.rect(x, y, 78, 52, {pen, fill: "soft"})
	s.rect(x + 6, y + 6, 48, 34, {pen, fill: "night", width: 1.1})
	s.curve([[x + 10, y + 30], [x + 18, y + 30], [x + 19, y + 15], [x + 30, y + 15], [x + 31, y + 30], [x + 42, y + 30], [x + 43, y + 15], [x + 50, y + 15]], {pen: "green", width: 1.6, wobble: .2})
	s.ellipse(x + 66, y + 15, 6, 6, {pen})
	s.ellipse(x + 66, y + 33, 6, 6, {pen})
	s.spot(x + 16, y + 47, 3, "amber")
	s.spot(x + 34, y + 47, 3, "blue")
}
