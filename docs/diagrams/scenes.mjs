// What is on each picture. A scene gets the sheet and the words (words/en.mjs).
import * as icon from "./icons.mjs"

/** A card: a box with a little of the paper behind it. */
const card = (s, x, y, w, h, options = {}) => s.rect(x, y, w, h, {fill: "card", ...options})

// -------------------------------------------------------------------------- from a chat in a web browser to the signal

function chain(s, t) {
	// the two ends of a question: your chat in the browser, and the model on the servers of its maker
	card(s, 14, 14, 372, 190, {pen: "violet"})
	s.text(200, 42, t.chat, {size: 18, max: 350})
	icon.person(s, 50, 102)
	card(s, 90, 56, 280, 40, {pen: "muted"})
	s.text(230, 81, t.question, {size: 14, max: 264})
	card(s, 90, 116, 280, 56, {pen: "violet"})
	s.text(230, 139, t.answer, {size: 13, max: 264, rows: 2, lh: 17})
	s.text(200, 193, t.chats, {size: 13, fill: "muted", max: 350})

	card(s, 444, 14, 372, 190, {pen: "violet"})
	s.text(630, 42, t.model, {size: 18, max: 350})
	s.text(630, 63, t.where, {size: 13, fill: "muted", max: 350})
	icon.robot(s, 496, 132)
	s.text(548, 114, t.thinks, {size: 14, anchor: "start", max: 250, rows: 4, lh: 19})
	// you ask, and the AI answers
	s.wire([[386, 76], [444, 76]], {pen: "violet", dots: 1, back: false, head: true, seconds: 1.4})
	s.badge(415, 54, 1, "violet")
	s.wire([[444, 144], [386, 144]], {pen: "violet", dots: 1, back: false, head: true, seconds: 1.4})
	s.badge(415, 122, 6, "violet")

	// the key: the link that you give to the AI, and through which the AI comes in
	card(s, 444, 272, 372, 112, {pen: "amber"})
	icon.lock(s, 476, 302, {pen: "amber"})
	s.text(646, 306, t.key, {size: 18, fill: "amber", max: 260})
	s.rect(460, 322, 340, 30, {pen: "amber", fill: "paper"})
	s.text(630, 342, t.link, {size: 12, mono: true, max: 330})
	s.text(630, 372, t.keyWhat, {size: 12, fill: "muted", max: 344})
	s.wire([[200, 204], [200, 328], [444, 328]], {pen: "amber", dots: 2, back: false, head: true, seconds: 2.2})
	s.text(218, 232, t.give, {size: 14, fill: "amber", anchor: "start", max: 214, rows: 5, lh: 18})

	// out of the maker's servers, with that link, and over the internet
	s.wire([[630, 204], [630, 272]], {pen: "violet", dots: 1, seconds: 1.4})
	s.badge(606, 238, 2, "violet")
	s.text(648, 234, t.calls, {size: 13, anchor: "start", max: 164, rows: 2, lh: 17})
	s.wire([[630, 384], [630, 438]], {pen: "violet", dots: 1, seconds: 1.4})
	s.cloud(630, 488, 272, 100, {fill: "soft"})
	s.text(630, 483, t.cloudflare, {size: 18, max: 180})
	s.text(630, 506, t.address, {size: 11, mono: true, max: 190})

	// your computer
	s.rect(14, 568, 802, 476, {dash: "8 7", pen: "muted"})
	s.text(58, 596, t.computer, {size: 17, fill: "muted", anchor: "start", max: 300})

	s.wire([[630, 534], [630, 600]], {pen: "violet", dots: 1, seconds: 1.4})
	s.badge(606, 552, 3, "violet")
	card(s, 482, 600, 312, 82)
	icon.terminal(s, 496, 620, 48, 34)
	s.text(558, 624, t.cloudflared, {size: 16, anchor: "start", max: 220})
	s.text(558, 645, t.cloudflaredWhat, {size: 12, fill: "muted", anchor: "start", max: 222, rows: 3, lh: 15})

	// the gateway, with the two parts that a request passes
	card(s, 196, 714, 598, 158, {pen: "blue"})
	icon.server(s, 212, 728, 30, 36)
	s.text(254, 752, t.gateway, {size: 18, anchor: "start", max: 260})
	card(s, 504, 774, 274, 86, {pen: "red"})
	s.text(641, 796, t.outside, {size: 14, max: 258})
	s.text(641, 815, t.outsideWhat, {size: 12, fill: "muted", max: 250, rows: 3, lh: 15})
	card(s, 212, 774, 246, 86, {pen: "violet"})
	s.text(335, 796, t.mcp, {size: 14, max: 230})
	s.text(335, 815, t.mcpWhat, {size: 12, fill: "muted", max: 228, rows: 3, lh: 15})
	s.wire([[700, 682], [700, 774]], {pen: "violet", dots: 1, seconds: 1.4})
	s.badge(676, 698, 4, "violet")
	s.wire([[504, 818], [458, 818]], {pen: "violet", dots: 1, seconds: 1.2})

	// the command runs on the instrument
	s.wire([[335, 860], [335, 924]], {pen: "violet", dots: 1, seconds: 1.4})
	s.badge(311, 896, 5, "violet")
	card(s, 196, 924, 598, 106, {pen: "green"})
	icon.scope(s, 214, 950)
	s.text(310, 950, t.page, {size: 17, anchor: "start", max: 390})
	s.text(310, 972, t.pageWhat, {size: 13, fill: "muted", anchor: "start", max: 390, rows: 3, lh: 17})
	icon.laptop(s, 718, 950, 46, 30)

	// once, at the setting up: the page makes the link, you copy it into your chat
	const dashed = {pen: "amber", dash: "7 7", width: 2.2}
	s.line(196, 998, 40, 998, dashed)
	s.line(40, 998, 40, 250, dashed)
	s.line(40, 250, 104, 250, dashed)
	s.line(104, 250, 104, 208, dashed)
	s.head([104, 250], [104, 206], "amber")
	s.text(64, 396, t.once, {size: 14, fill: "amber", anchor: "start", max: 396, rows: 4, lh: 18})
	s.text(64, 486, t.back, {size: 14, fill: "violet", anchor: "start", max: 396, rows: 2, lh: 18})
}

// ------------------------------------------------------------------------------------------ who reaches the gateway

function mcp(s, t) {
	s.rect(404, 14, 412, 604, {dash: "8 7", pen: "muted"})
	s.text(610, 40, t.computer, {size: 16, fill: "muted", max: 300})

	// the gateway with its three servers
	card(s, 434, 58, 232, 406, {pen: "blue"})
	s.text(550, 84, t.gateway, {size: 21, max: 210})
	card(s, 450, 100, 200, 92, {pen: "red"})
	icon.lock(s, 476, 140)
	s.text(564, 132, t.outside, {size: 15, max: 148, rows: 2, lh: 18})
	s.text(550, 180, t.outsideWhat, {size: 12, fill: "muted", max: 192})
	card(s, 450, 216, 200, 100, {pen: "amber"})
	s.text(550, 244, t.open, {size: 15, max: 188})
	s.text(550, 270, t.openWhat, {size: 12, fill: "muted", max: 184, rows: 3, lh: 16})
	card(s, 450, 354, 200, 92)
	s.text(550, 392, t.local, {size: 16, max: 180})
	s.text(550, 418, t.localWhat, {size: 13, fill: "muted", max: 180, mono: true})

	// who comes
	const who = [[t.chat, 66], [t.far, 152], [t.lan, 266], [t.here, 400]]
	who.forEach(([words, y], i) => {
		card(s, 16, y - 30, 190, 62, {pen: i === 0 ? "violet" : "ink"})
		if (i === 0) icon.bubble(s, 48, y, {pen: "violet"})
		else icon.laptop(s, 32, y - 14, 32, 22)
		s.text(140, y - 6, words, {size: 13, max: 124, rows: 3, lh: 15})
	})
	// the tunnel
	s.cloud(310, 106, 126, 78, {fill: "soft"})
	s.text(310, 112, t.cloudflare, {size: 16, max: 100})
	s.text(310, 166, t.tunnel, {size: 12, fill: "muted", max: 140, rows: 2, lh: 15})
	s.wire([[206, 70], [250, 92]], {pen: "violet", dots: 1, seconds: 1.4})
	s.wire([[206, 150], [250, 122]], {dots: 1, seconds: 1.4})
	s.text(228, 60, t.https, {size: 12, fill: "muted", max: 60})
	s.wire([[370, 108], [412, 124], [450, 130]], {pen: "red", dots: 1, seconds: 1.6})
	s.wire([[206, 252], [330, 232], [400, 188], [450, 170]], {pen: "red", dots: 1, dashed: true, seconds: 2.6})
	s.text(300, 214, t.choose, {size: 13, fill: "muted", max: 130})
	s.wire([[206, 270], [450, 270]], {pen: "amber", dots: 1, seconds: 1.8})
	s.wire([[206, 400], [450, 400]], {dots: 1, seconds: 2.2})

	// the instrument and the web page
	s.wire([[666, 206], [710, 206]], {pen: "green", dots: 1, seconds: 1.2})
	icon.scope(s, 712, 180)
	s.text(750, 254, t.instrument, {size: 15, max: 120})
	s.wire([[550, 464], [550, 526]], {pen: "green", dots: 1, seconds: 1.5})
	s.text(564, 486, t.same, {size: 13, fill: "green", anchor: "start", max: 230, rows: 2, lh: 16})
	card(s, 434, 526, 232, 76, {pen: "green"})
	icon.laptop(s, 460, 542, 46, 30)
	s.text(592, 556, t.page, {size: 15, max: 134})
	s.text(592, 576, t.pageWhat, {size: 12, fill: "muted", max: 140, rows: 2, lh: 15})
}

// --------------------------------------------------------------------------- the way through the router of your home

function tunnel(s, t) {
	card(s, 14, 24, 292, 112, {pen: "violet"})
	icon.bubble(s, 50, 76, {pen: "violet"})
	s.text(188, 62, t.who, {size: 15, max: 210, rows: 4, lh: 19})
	s.cloud(622, 90, 330, 132, {fill: "soft"})
	s.text(622, 80, t.cloudflare, {size: 22, max: 240})
	s.text(622, 106, t.cloudflareWhat, {size: 13, fill: "muted", max: 220, rows: 2, lh: 17})
	s.wire([[306, 80], [460, 80]], {pen: "violet", dots: 2, back: false, head: true, seconds: 1.8})
	s.badge(383, 56, 2, "violet")
	s.text(366, 104, t.asks, {size: 13, max: 112, rows: 3, lh: 16})

	s.rect(14, 190, 802, 300, {dash: "8 7", pen: "muted"})
	s.text(34, 216, t.home, {size: 17, fill: "muted", anchor: "start", max: 250})

	// the router lets nothing in: the tunnel goes through it, opened from inside
	card(s, 30, 260, 770, 60, {pen: "muted"})
	s.text(46, 284, t.router, {size: 16, anchor: "start", max: 200})
	s.text(46, 306, t.routerWhat, {size: 13, fill: "muted", anchor: "start", max: 500})
	s.line(592, 152, 592, 356, {pen: "muted"})
	s.line(652, 152, 652, 356, {pen: "muted"})
	s.wire([[608, 356], [608, 154]], {pen: "amber", dots: 2, back: false, head: true, seconds: 2.4})
	s.wire([[636, 154], [636, 356]], {pen: "violet", dots: 2, back: false, head: true, seconds: 2.4})
	s.badge(572, 220, 1, "amber")
	s.text(554, 215, t.opens, {size: 14, fill: "amber", anchor: "end", max: 270, rows: 2, lh: 18})
	s.badge(672, 220, 3, "violet")
	s.text(690, 215, t.down, {size: 14, fill: "violet", anchor: "start", max: 118, rows: 2, lh: 18})

	card(s, 528, 356, 272, 104)
	icon.terminal(s, 540, 374, 44, 32)
	s.text(596, 390, t.cloudflared, {size: 16, anchor: "start", max: 196})
	s.text(596, 411, t.cloudflaredWhat, {size: 12, fill: "muted", anchor: "start", max: 196, rows: 3, lh: 15})
	card(s, 214, 356, 252, 104, {pen: "blue"})
	s.text(340, 390, t.gateway, {size: 17, max: 236})
	s.text(340, 414, t.gatewayWhat, {size: 13, fill: "muted", max: 232, rows: 2, lh: 17})
	s.wire([[528, 408], [466, 408]], {pen: "violet", dots: 1, back: false, head: true, seconds: 1.2})
	s.badge(497, 384, 4, "violet")
	icon.scope(s, 60, 380)
	s.text(99, 454, t.instrument, {size: 14, max: 140})
	s.wire([[140, 406], [214, 406]], {pen: "green", dots: 1, seconds: 1.2})
	s.text(415, 516, t.note, {size: 14, max: 790, rows: 2, lh: 18})
}

// --------------------------------------------------------------------------------------------- what the link is made of

function link(s, t) {
	card(s, 20, 20, 420, 58, {pen: "blue"})
	s.text(230, 55, "https://scope.example.com", {size: 17, mono: true})
	card(s, 450, 20, 360, 58, {pen: "red"})
	s.text(630, 55, "/k7qm2xvb9tfr4cnw8pmsya3e/", {size: 17, mono: true})
	s.text(230, 104, t.address, {size: 14, fill: "blue", max: 400, rows: 2, lh: 18})
	s.text(630, 104, t.secret, {size: 14, fill: "red", max: 350, rows: 2, lh: 18})

	card(s, 20, 178, 385, 124, {pen: "green"})
	s.text(212, 208, t.right, {size: 16, max: 360})
	icon.lock(s, 52, 254, {pen: "green"})
	s.text(228, 242, t.rightWhat, {size: 14, max: 300, rows: 3, lh: 19})
	card(s, 425, 178, 385, 124, {pen: "red"})
	s.text(617, 208, t.wrong, {size: 16, max: 360})
	s.text(617, 246, "404 not found", {size: 18, mono: true})
	s.text(617, 276, t.wrongWhat, {size: 14, fill: "muted", max: 360})
	s.arrow(630, 136, 212, 176, {pen: "muted"})
	s.arrow(630, 136, 617, 176, {pen: "muted"})
}

// ------------------------------------------------------------------------------------- VDS3102: factory and this, in numbers

// Each panel has its own scale: the bars compare the two firmwares, not the panels with each other.
function vdsSpeed(s, t) {
	s.rect(264, 16, 18, 14, {fill: "muted", pen: "muted"})
	s.text(290, 28, t.factory, {size: 14, anchor: "start", max: 150})
	s.rect(450, 16, 18, 14, {fill: "green", pen: "green"})
	s.text(476, 28, t.ours, {size: 14, anchor: "start", max: 150})
	const panel = (column, row, title, factory, ours, factoryLabel, oursLabel) => {
		const x = 14 + column * 405, y = 46 + row * 114, full = 270, most = Math.max(factory, ours)
		card(s, x, y, 397, 104, {pen: "ink"})
		s.text(x + 16, y + 28, title, {size: 15, anchor: "start", max: 370})
		const bar = (at, value, label, pen) => {
			const w = Math.max(5, full * value / most)
			s.rect(x + 16, at, w, 18, {fill: pen, pen})
			s.text(x + 26 + w, at + 14, label, {size: 14, anchor: "start", max: 100})
		}
		bar(y + 44, factory, factoryLabel, "muted")
		bar(y + 72, ours, oursLabel, "green")
	}
	panel(0, 0, t.captures, 145, 500, "145", "500")
	panel(1, 0, t.memory, 15, 2, "15 s", "2 s")
	panel(0, 1, t.network, .5, 3, "0.5 MB/s", "3 MB/s")
	panel(1, 1, t.power, 4.1, 1.35, "4.1 s", "1.35 s")
	panel(0, 2, t.timebase, 94, 4, "94 ms", "4 ms")
	panel(1, 2, t.channel, 140, 8, "140 ms", "8 ms")
}

// ------------------------------------------------------------------------- VDS3102: the factory firmware and this one

function vdsBeforeAfter(s, t) {
	// the factory firmware: two ways out of the instrument, and only one of them at a time
	card(s, 14, 16, 270, 420, {pen: "muted"})
	s.text(149, 48, t.factory, {size: 18, max: 250})
	s.text(149, 74, t.program, {size: 13, fill: "muted", max: 250})
	icon.laptop(s, 42, 92, 72, 46)
	icon.laptop(s, 184, 92, 72, 46)
	s.text(78, 164, t.byUsb, {size: 14, max: 120})
	s.text(220, 164, t.byNetwork, {size: 14, max: 120})
	icon.scope(s, 110, 296)
	// it shows one state, then the other: which way works, and that the other is then off
	const way = (x, from, pen, on) => {
		const path = [[from, 296], [x, 174]], side = x < 149 ? -1 : 1
		const anchor = side < 0 ? "end" : "start"
		const mx = (from + x) / 2, my = 235 // the middle of the wire
		if (on) {
			s.wire(path, {pen, dots: 2, seconds: 1.8})
			s.text(mx + side * 14, my + 5, t.on, {size: 15, fill: pen, anchor, max: 50})
		} else {
			s.wire(path, {pen: "muted", dots: 0, dashed: true})
			s.line(mx - 9, my - 9, mx + 9, my + 9, {pen: "red", width: 2.6})
			s.line(mx + 9, my - 9, mx - 9, my + 9, {pen: "red", width: 2.6})
			s.text(mx + side * 16, my + 5, t.off, {size: 15, fill: "red", anchor, max: 50})
		}
	}
	s.css(".usbon,.neton{animation:turn 7s steps(1,end) infinite}.neton{animation-delay:-3.5s}@keyframes turn{0%{opacity:1}50%{opacity:0}}")
	const words = s.boxes.length
	s.group({class: "usbon"}, () => {
		way(78, 132, "green", true)
		way(220, 166, "blue", false)
	})
	s.boxes.length = words // the words of the two states lie at the same places on purpose: never both are seen
	s.group({class: "neton", opacity: 0}, () => {
		way(78, 132, "green", false)
		way(220, 166, "blue", true)
	})
	s.text(149, 226, t.or, {size: 17, max: 44})
	s.text(149, 378, t.factoryWhat, {size: 13, max: 250, rows: 3, lh: 18})

	card(s, 300, 16, 516, 420, {pen: "green"})
	s.text(558, 48, t.ours, {size: 18, max: 480})
	icon.scope(s, 344, 140)
	s.text(383, 212, "VDS3102", {size: 14, max: 90})

	// over the network: four computers straight to the instrument, and one of them may be a gateway with pages of its own
	const net = [[76, 40, 66], [130, 34, 54], [174, 34, 54], [218, 34, 54]] // where each laptop is, its height and width
	net.forEach(([y, h, w], i) => {
		s.wire([[422, 156 + i * 7], [540, y + h / 2]], {pen: "blue", dots: 1, seconds: 1.6 + i * .2})
		icon.laptop(s, 542, y, w, h)
	})
	icon.server(s, 565, 82, 20, 24)
	s.wire([[612, 96], [628, 96], [628, 68], [756, 68]], {pen: "violet", dots: 1, seconds: 2.2, back: false})
	for (let i = 0; i < 3; i++) {
		s.line(652 + i * 52, 68, 652 + i * 52, 82, {pen: "violet", width: 1.4})
		icon.laptop(s, 631 + i * 52, 82, 42, 28)
	}
	s.text(798, 102, "…", {size: 20, fill: "violet"})
	s.text(704, 138, t.lanGateway, {size: 13, fill: "violet", max: 190})
	s.text(616, 200, t.lan, {size: 14, anchor: "start", max: 180, rows: 2, lh: 18})

	// over USB: one computer. The gateway is a program on it, and everybody else comes to that program
	s.wire([[383, 222], [383, 322], [420, 322]], {pen: "green", dots: 1, seconds: 2})
	s.text(392, 268, t.usb, {size: 14, fill: "green", anchor: "start", max: 120})
	icon.laptop(s, 420, 290, 92, 60)
	icon.server(s, 453, 299, 26, 30)
	s.text(466, 372, t.host, {size: 13, max: 200})
	s.wire([[514, 322], [546, 322], [546, 292], [737, 292]], {pen: "violet", dots: 1, seconds: 2.2, back: false})
	for (let i = 0; i < 4; i++) {
		s.line(581 + i * 52, 292, 581 + i * 52, 314, {pen: "violet", width: 1.4})
		icon.laptop(s, 560 + i * 52, 314, 42, 28)
	}
	s.text(784, 334, "…", {size: 20, fill: "violet"})
	s.text(558, 402, t.gateway, {size: 14, max: 492, rows: 2, lh: 18})
}

// --------------------------------------------------------------------------------- VDS3102: found in the network by name

function vdsNetwork(s, t) {
	const step = (x, number, title, pen) => {
		card(s, x, 16, 258, 250, {pen})
		s.badge(x + 26, 44, number, pen)
		s.text(x + 48, 50, title, {size: 16, anchor: "start", max: 200})
	}
	step(14, 1, t.name, "amber")
	s.text(32, 90, t.field, {size: 13, fill: "muted", anchor: "start", max: 224})
	s.rect(32, 100, 222, 38, {pen: "amber", fill: "paper"})
	s.text(44, 124, t.given, {size: 15, anchor: "start", max: 200})
	s.text(143, 172, t.nameWhat, {size: 13, max: 236, rows: 5, lh: 18})

	step(286, 2, t.see, "blue")
	s.rect(302, 72, 226, 88, {pen: "muted", fill: "paper"})
	s.text(314, 90, t.folder, {size: 12, fill: "muted", anchor: "start", max: 200})
	icon.server(s, 312, 100, 30, 44)
	s.text(352, 112, "OWON VDS3102 powered by", {size: 12, anchor: "start", max: 174})
	s.text(352, 128, "AdHoc protocol (1234567)", {size: 12, anchor: "start", max: 174})
	s.text(352, 144, t.given, {size: 12, anchor: "start", max: 174})
	s.text(415, 188, t.seeWhat, {size: 13, max: 236, rows: 4, lh: 18})

	step(558, 3, t.open, "green")
	icon.laptop(s, 635, 72, 104, 64)
	s.text(687, 166, "owon-vds3102-1234567.local", {size: 11, mono: true})
	s.text(687, 194, t.openWhat, {size: 13, max: 236, rows: 4, lh: 18})

	s.wire([[272, 110], [286, 110]], {pen: "blue", dots: 0, back: false, head: true})
	s.wire([[544, 110], [558, 110]], {pen: "green", dots: 0, back: false, head: true})

	// the gateway is listed there too: a program on the computer that the instrument is connected to
	card(s, 14, 282, 802, 206, {pen: "violet"})
	s.text(415, 312, t.gatewayTitle, {size: 16, max: 770})
	icon.scope(s, 52, 352)
	s.text(91, 428, "VDS3102", {size: 14, max: 90})
	s.wire([[132, 378], [302, 378]], {pen: "green", dots: 1, seconds: 2})
	s.text(217, 364, t.cable, {size: 13, fill: "green", max: 166})
	icon.laptop(s, 304, 348, 92, 60)
	icon.server(s, 337, 357, 26, 30)
	s.text(350, 428, t.host, {size: 13, max: 220})
	s.wire([[398, 378], [538, 378]], {pen: "blue", dots: 1, seconds: 2})
	s.text(468, 364, t.network, {size: 13, fill: "blue", max: 136})
	s.rect(540, 332, 260, 104, {pen: "muted", fill: "paper"})
	s.text(552, 350, t.folder, {size: 12, fill: "muted", anchor: "start", max: 236})
	// Windows shows it with its router icon
	s.line(556, 392, 551, 370, {width: 1.4})
	s.line(574, 392, 579, 370, {width: 1.4})
	s.rect(548, 392, 34, 16, {fill: "soft"})
	for (let i = 0; i < 3; i++) s.spot(556 + i * 8, 400, 2, "green")
	s.text(590, 374, "USB Gateway powered by AdHoc", {size: 12, anchor: "start", max: 204})
	s.text(590, 390, "protocol (1234567)", {size: 12, anchor: "start", max: 204})
	s.text(590, 406, t.givenGateway, {size: 12, anchor: "start", max: 204})
	s.text(415, 458, t.gatewayWhat, {size: 13, max: 760, rows: 2, lh: 18})
}

// ------------------------------------------------------------------------------------- VDS3102: every way to reach it

function vdsConnect(s, t) {
	card(s, 292, 16, 246, 104, {pen: "ink"})
	icon.scope(s, 308, 42)
	s.text(462, 60, t.instrument, {size: 17, max: 132, rows: 2, lh: 20})
	s.text(462, 106, t.noScreen, {size: 12, fill: "muted", max: 140})

	s.wire([[292, 68], [209, 68], [209, 172]], {pen: "green", dots: 2, seconds: 2})
	s.text(200, 52, t.usbCable, {size: 16, fill: "green", anchor: "end", max: 180})
	s.wire([[538, 68], [621, 68], [621, 172]], {pen: "blue", dots: 2, seconds: 2})
	s.text(630, 52, t.lanCable, {size: 16, fill: "blue", anchor: "start", max: 186})

	// the pictures of what Windows shows: the drive, the instrument, and the gateway with its router icon
	const drive = (x, y) => {
		s.rect(x, y, 34, 32, {fill: "soft"})
		s.rect(x + 4, y + 4, 26, 19, {fill: "night", width: 1.1})
		s.curve([[x + 7, y + 17], [x + 12, y + 17], [x + 13, y + 10], [x + 20, y + 10], [x + 21, y + 17], [x + 27, y + 17]], {pen: "green", width: 1.4, wobble: .2})
		s.spot(x + 26, y + 28, 2, "green")
	}
	const box = (x, y) => icon.server(s, x + 3, y - 3, 28, 40)
	const router = (x, y) => {
		s.line(x + 8, y + 14, x + 3, y - 6, {width: 1.4})
		s.line(x + 26, y + 14, x + 31, y - 6, {width: 1.4})
		s.rect(x, y + 14, 34, 16, {fill: "soft"})
		for (let i = 0; i < 3; i++) s.spot(x + 8 + i * 8, y + 22, 2, "green")
	}

	// one way: its number and title, what you see in Windows, what you do there, what it needs
	const way = (x, y, pen, number, title, where, draw, lines, how, needs) => {
		card(s, x, y, 390, 206, {pen})
		s.badge(x + 24, y + 26, number, pen)
		s.text(x + 46, y + 32, title, {size: 16, anchor: "start", max: 334})
		s.rect(x + 16, y + 48, 358, 72, {pen: "muted", fill: "paper"})
		s.text(x + 28, y + 65, where, {size: 12, fill: "muted", anchor: "start", max: 330})
		draw(x + 32, y + 78)
		lines.forEach((line, i) => s.text(x + 80, y + 90 + i * 17, line, {size: 13, anchor: "start", max: 288}))
		s.text(x + 18, y + 141, how, {size: 14, anchor: "start", max: 356, rows: 2, lh: 17})
		s.text(x + 18, y + 180, needs, {size: 12, fill: "muted", anchor: "start", max: 356, rows: 2, lh: 15})
	}
	way(14, 172, "green", 1, t.drive, t.thisPc, drive, [t.driveName, t.driveSize], t.driveHow, t.driveNeeds)
	way(426, 172, "blue", 3, t.ownPage, t.folder, box, [t.entryOne, t.entryTwo], t.ownPageHow, t.ownPageNeeds)

	s.wire([[209, 378], [209, 420]], {pen: "green", dots: 1, dashed: true, seconds: 1.6})
	s.text(225, 405, t.or, {size: 15, fill: "green", anchor: "start", max: 150})
	s.wire([[621, 378], [621, 420]], {pen: "blue", dots: 1, dashed: true, seconds: 1.6})
	s.text(637, 405, t.and, {size: 15, fill: "blue", anchor: "start", max: 150})

	way(14, 420, "green", 2, t.gatewayUsb, t.folder, router, [t.gatewayUsbOne, t.gatewayTwo], t.gatewayUsbHow, t.gatewayUsbNeeds)
	way(426, 420, "blue", 4, t.gatewayLan, t.folder, router, [t.gatewayOne, t.gatewayTwo], t.gatewayLanHow, t.gatewayLanNeeds)
	s.text(209, 648, "adhocscope gw device=vds3102 page=...", {size: 11, mono: true})
	s.text(621, 648, "adhocscope gw device=192.168.1.60:3000 page=...", {size: 11, mono: true})

	card(s, 14, 666, 802, 78, {pen: "violet"})
	icon.terminal(s, 30, 686, 48, 34)
	s.text(96, 696, t.own, {size: 15, anchor: "start", max: 704})
	s.text(96, 724, t.ownWhat, {size: 13, fill: "muted", anchor: "start", max: 704})

	card(s, 14, 758, 802, 88, {pen: "amber"})
	icon.lock(s, 46, 802, {pen: "amber"})
	s.text(86, 790, t.together, {size: 15, anchor: "start", max: 716})
	s.text(86, 818, t.locked, {size: 14, fill: "muted", anchor: "start", max: 716, rows: 2, lh: 18})
}

// ------------------------------------------------------------------------------------------- VDS3102: what is inside

function vdsInside(s, t) {
	const block = (x, y, w, h, title, what, pen = "ink") => {
		card(s, x, y, w, h, {pen})
		s.text(x + w / 2, y + 28, title, {size: 16, max: w - 16})
		s.text(x + w / 2, y + 52, what, {size: 12, fill: "muted", max: w - 18, rows: 6, lh: 16})
	}
	s.text(34, 62, "CH1", {size: 16, fill: "blue", anchor: "start"})
	s.text(34, 134, "CH2", {size: 16, fill: "amber", anchor: "start"})
	s.wire([[74, 56], [112, 56]], {pen: "blue", dots: 1, back: false, seconds: 1})
	s.wire([[74, 128], [112, 128]], {pen: "amber", dots: 1, back: false, seconds: 1})
	block(112, 20, 190, 148, t.front, t.frontWhat)
	block(346, 20, 190, 148, t.adc, t.adcWhat)
	block(580, 20, 236, 148, t.fpga, t.fpgaWhat, "violet")
	s.wire([[302, 94], [346, 94]], {dots: 1, back: false, head: true, seconds: 1})
	s.wire([[536, 94], [580, 94]], {dots: 1, back: false, head: true, seconds: 1})

	block(112, 232, 250, 140, t.sync, t.syncWhat, "amber")
	block(418, 232, 240, 140, t.cpu, t.cpuWhat, "green")
	s.wire([[606, 168], [606, 232]], {pen: "violet", dots: 1, seconds: 1.4})
	s.wire([[580, 150], [558, 150], [558, 200], [237, 200], [237, 232]], {pen: "amber", dots: 2, seconds: 3})

	const link = (y, title, what) => {
		card(s, 694, y, 122, 62, {pen: "green"})
		s.text(755, y + 28, title, {size: 16, max: 108})
		s.text(755, y + 49, what, {size: 12, fill: "muted", max: 108})
		s.wire([[658, y + 31], [694, y + 31]], {pen: "green", dots: 1, seconds: 1})
	}
	link(232, "USB 2.0", t.usbWhat)
	link(310, t.lan, t.lanWhat)
}

// ------------------------------------------------------------------------------- VDS3102: its three triggers of its own

function vdsTriggers(s, t) {
	const panel = (x, title, what, draw) => {
		card(s, x, 16, 258, 268, {pen: "ink"})
		s.text(x + 129, 46, title, {size: 18, max: 240})
		s.rect(x + 12, 60, 234, 120, {pen: "muted", fill: "paper"})
		draw(x + 12, 60)
		s.text(x + 129, 206, what, {size: 13, max: 236, rows: 4, lh: 18})
	}
	const level = (x, y, name) => {
		s.line(x + 6, y, x + 212, y, {pen: "muted", dash: "5 5", width: 1.4})
		s.text(x + 224, y + 5, name, {size: 13, fill: "muted"})
	}
	const signal = (points, pen = "blue") => s.curve(points, {pen, width: 2.4, wobble: .2})
	const here = (x, y) => {
		s.ellipse(x, y, 15, 15, {pen: "red", width: 2.4})
		s.text(x, y - 22, "T", {size: 17, fill: "red"})
	}
	const path = (x, y, list) => list.map(([a, b]) => [x + a, y + b])

	panel(14, t.runt, t.runtWhat, (x, y) => {
		level(x, y + 36, "H")
		level(x, y + 82, "L")
		s.outline(s.pen.edges(path(x, y, [[8, 100], [24, 100], [24, 22], [52, 22], [52, 100], [94, 100], [94, 60], [122, 60], [122, 100],
			[160, 100], [160, 22], [188, 22], [188, 100], [208, 100]]), false), {pen: "blue", width: 2.2})
		here(x + 122, y + 60)
	})
	panel(286, t.window, t.windowWhat, (x, y) => {
		level(x, y + 40, "H")
		level(x, y + 94, "L")
		signal(path(x, y, [[8, 68], [30, 54], [52, 78], [76, 60], [100, 74], [124, 62], [146, 40], [162, 16], [180, 30], [208, 22]]))
		here(x + 146, y + 40)
	})
	panel(558, t.dropout, t.dropoutWhat, (x, y) => {
		level(x, y + 60, "T")
		s.outline(s.pen.edges(path(x, y, [[8, 96], [22, 96], [22, 30], [42, 30], [42, 96], [62, 96], [62, 30], [82, 30], [82, 96], [208, 96]]), false),
			{pen: "blue", width: 2.2})
		s.arrow(x + 84, y + 112, x + 170, y + 112, {pen: "amber", both: true})
		here(x + 170, y + 96)
	})
}

// --------------------------------------------------------------------------------- VDS3102: the keys of the network link

function vdsKeys(s, t) {
	const step = (x, number, title, pen) => {
		card(s, x, 16, 258, 236, {pen})
		s.badge(x + 26, 44, number, pen)
		s.text(x + 48, 50, title, {size: 16, anchor: "start", max: 200})
	}
	step(14, 1, t.make, "green")
	icon.laptop(s, 44, 78, 60, 38)
	s.wire([[118, 98], [184, 98]], {pen: "green", dots: 1, seconds: 1.4})
	s.text(151, 88, "USB", {size: 13, fill: "green"})
	icon.scope(s, 188, 74)
	s.text(143, 160, t.makeWhat, {size: 13, max: 236, rows: 5, lh: 18})

	step(286, 2, t.keep, "amber")
	icon.file(s, 398, 74, 34, 44, {pen: "amber"})
	s.text(415, 160, t.keepWhat, {size: 13, max: 236, rows: 5, lh: 18})

	step(558, 3, t.enter, "blue")
	icon.lock(s, 687, 98, {pen: "blue"})
	s.text(687, 160, t.enterWhat, {size: 13, max: 236, rows: 5, lh: 18})

	s.wire([[272, 98], [286, 98]], {pen: "amber", dots: 0, back: false, head: true})
	s.wire([[544, 98], [558, 98]], {pen: "blue", dots: 0, back: false, head: true})
	s.text(415, 282, t.note, {size: 14, fill: "muted", max: 790, rows: 2, lh: 18})
}

// ----------------------------------------------------------------------------------- VDS3102: from the box to AdHoc

function vdsFirmware(s, t) {
	const step = (x, y, number, title, what, pen) => {
		card(s, x, y, 390, 132, {pen})
		s.badge(x + 26, y + 30, number, pen)
		s.text(x + 50, y + 36, title, {size: 16, anchor: "start", max: 328})
		s.text(x + 20, y + 68, what, {size: 13, anchor: "start", max: 352, rows: 4, lh: 18})
	}
	step(14, 16, 1, t.page, t.pageWhat, "blue")
	step(426, 16, 2, t.loader, t.loaderWhat, "red")
	step(426, 190, 3, t.file, t.fileWhat, "violet")
	step(14, 190, 4, t.flash, t.flashWhat, "green")
	s.wire([[404, 82], [426, 82]], {pen: "blue", dots: 0, back: false, head: true})
	s.wire([[621, 148], [621, 190]], {pen: "red", dots: 1, back: false, head: true, seconds: 1.4})
	s.wire([[426, 256], [404, 256]], {pen: "violet", dots: 0, back: false, head: true})
	s.wire([[209, 322], [209, 368]], {pen: "green", dots: 1, back: false, head: true, seconds: 1.4})

	card(s, 14, 368, 802, 118, {pen: "green"})
	s.text(415, 396, t.both, {size: 17, max: 760})
	card(s, 40, 410, 360, 58, {pen: "muted"})
	s.text(220, 436, t.first, {size: 15, max: 340})
	s.text(220, 458, t.firstWhat, {size: 12, fill: "muted", max: 340})
	card(s, 430, 410, 360, 58, {pen: "green"})
	s.text(610, 436, t.second, {size: 15, max: 340})
	s.text(610, 458, t.secondWhat, {size: 12, fill: "muted", max: 340})
}

export const SCENES = {
	chain: {height: 1060, draw: chain},
	mcp: {height: 632, draw: mcp},
	tunnel: {height: 556, draw: tunnel},
	link: {height: 322, draw: link},
	"vds-speed": {height: 394, draw: vdsSpeed, dir: "VDS3102/docs"},
	"vds-before-after": {height: 452, draw: vdsBeforeAfter, dir: "VDS3102/docs"},
	"vds-network": {height: 502, draw: vdsNetwork, dir: "VDS3102/docs"},
	"vds-connect": {height: 860, draw: vdsConnect, dir: "VDS3102/docs"},
	"vds-inside": {height: 390, draw: vdsInside, dir: "VDS3102/docs"},
	"vds-triggers": {height: 300, draw: vdsTriggers, dir: "VDS3102/docs"},
	"vds-keys": {height: 320, draw: vdsKeys, dir: "VDS3102/docs"},
	"vds-firmware": {height: 502, draw: vdsFirmware, dir: "VDS3102/docs"},
}
