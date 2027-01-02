// The pictures of the FNIRSI DSO-TC3 (DSO-TC3/README.md).
import * as icon from "../icons.mjs"

const card = (s, x, y, w, h, options = {}) => s.rect(x, y, w, h, {fill: "card", ...options})

// ------------------------------------------------------------------------------- what stays and what the extension adds

function adds(s, t) {
	card(s, 14, 16, 360, 272, {pen: "muted"})
	s.text(194, 48, t.stays, {size: 17, max: 340})
	icon.scope(s, 154, 68)
	;[t.scope, t.generator, t.tester, t.keys].forEach((line, i) => s.text(36, 156 + i * 34, line, {size: 14, anchor: "start", max: 324}))

	s.wire([[374, 152], [412, 152]], {pen: "green", dots: 0, back: false, head: true})
	s.text(393, 134, "+", {size: 26, fill: "green"})

	card(s, 412, 16, 404, 272, {pen: "green"})
	s.text(614, 48, t.added, {size: 17, max: 380})
	icon.laptop(s, 562, 64, 104, 60)
	;[t.live, t.drive, t.record, t.programs].forEach((line, i) => s.text(434, 156 + i * 34, line, {size: 14, anchor: "start", max: 370}))

	card(s, 14, 302, 802, 52, {pen: "red"})
	s.text(415, 334, t.never, {size: 16, fill: "red", max: 780})
}

// ------------------------------------------------------------------------------------------------- the two ways in

function connect(s, t) {
	card(s, 14, 70, 190, 150, {pen: "ink"})
	icon.scope(s, 70, 88)
	s.text(109, 170, "DSO-TC3", {size: 16})
	s.text(109, 196, "USB 19F5:5740", {size: 12, mono: true})

	card(s, 416, 16, 400, 128, {pen: "green"})
	s.badge(442, 44, 1, "green")
	s.text(464, 50, t.page, {size: 16, anchor: "start", max: 340})
	icon.laptop(s, 434, 70, 72, 46)
	s.text(524, 84, t.pageWhat, {size: 13, anchor: "start", max: 280, rows: 3, lh: 18})

	card(s, 416, 158, 400, 148, {pen: "violet"})
	s.badge(442, 186, 2, "violet")
	s.text(464, 192, t.gateway, {size: 16, anchor: "start", max: 340})
	icon.server(s, 456, 212, 30, 38)
	s.text(524, 224, t.gatewayWhat, {size: 13, anchor: "start", max: 280, rows: 3, lh: 18})
	s.text(616, 290, "adhocscope gw device=tc3:COM5", {size: 12, mono: true})

	s.wire([[204, 122], [300, 122], [300, 80], [416, 80]], {pen: "green", dots: 2, seconds: 2})
	s.wire([[204, 170], [300, 170], [300, 230], [416, 230]], {pen: "violet", dots: 2, seconds: 2})
	s.text(308, 152, t.or, {size: 15, anchor: "start", max: 90})

	card(s, 14, 322, 802, 78, {pen: "amber"})
	s.text(415, 350, t.session, {size: 14, max: 780})
	s.text(215, 382, "open: AD 0C 41 64 48 6F 63 01", {size: 12, mono: true})
	s.text(615, 382, "close: AD 0C 41 64 48 6F 63 00", {size: 12, mono: true})
}

// ------------------------------------------------------------------------------------------------- what is inside

function inside(s, t) {
	const block = (x, y, w, h, title, what, pen = "ink") => {
		card(s, x, y, w, h, {pen})
		s.text(x + w / 2, y + 28, title, {size: 16, max: w - 16})
		s.text(x + w / 2, y + 52, what, {size: 12, fill: "muted", max: w - 18, rows: 6, lh: 16})
	}
	s.text(24, 82, "BNC", {size: 16, fill: "blue", anchor: "start"})
	s.wire([[62, 76], [96, 76]], {pen: "blue", dots: 1, back: false, seconds: 1})
	block(96, 20, 190, 140, t.front, t.frontWhat)
	s.wire([[286, 90], [330, 90]], {dots: 1, back: false, head: true, seconds: 1})
	block(330, 20, 210, 140, t.adc, t.adcWhat, "violet")
	s.wire([[540, 90], [584, 90]], {pen: "violet", dots: 1, back: false, head: true, seconds: 1})
	block(584, 20, 232, 140, t.factory, t.factoryWhat)

	block(330, 218, 210, 158, t.extension, t.extensionWhat, "green")
	block(96, 218, 190, 158, t.link, t.linkWhat, "blue")
	block(584, 218, 232, 158, t.gen, t.genWhat, "amber")
	// the factory firmware jumps into the extension at twelve places
	s.wire([[620, 160], [480, 218]], {pen: "green", dots: 2, seconds: 2.4})
	s.text(536, 182, t.hooks, {size: 13, fill: "green", anchor: "end", max: 180})
	s.wire([[330, 297], [286, 297]], {pen: "blue", dots: 1, seconds: 1.2})
	s.wire([[740, 160], [740, 218]], {pen: "amber", dots: 1, back: false, head: true, seconds: 1.2})
	s.text(415, 406, t.chip, {size: 13, fill: "muted", max: 790})
}

// ------------------------------------------------------------------------------------------------ build and install

function install(s, t) {
	const step = (x, y, number, title, what, pen) => {
		card(s, x, y, 390, 138, {pen})
		s.badge(x + 26, y + 30, number, pen)
		s.text(x + 50, y + 36, title, {size: 16, anchor: "start", max: 328})
		s.text(x + 20, y + 68, what, {size: 13, anchor: "start", max: 352, rows: 4, lh: 18})
	}
	step(14, 16, 1, t.get, t.getWhat, "blue")
	step(426, 16, 2, t.build, t.buildWhat, "violet")
	step(426, 196, 3, t.mode, t.modeWhat, "amber")
	step(14, 196, 4, t.write, t.writeWhat, "red")
	s.wire([[404, 85], [426, 85]], {pen: "blue", dots: 0, back: false, head: true})
	s.wire([[621, 154], [621, 196]], {pen: "violet", dots: 1, back: false, head: true, seconds: 1.4})
	s.wire([[426, 265], [404, 265]], {pen: "amber", dots: 0, back: false, head: true})
	card(s, 14, 348, 802, 52, {pen: "green"})
	s.text(415, 380, t.back, {size: 15, max: 780})
}

export const scenes = {
	"dsotc3-adds": {height: 370, draw: adds, dir: "DSO-TC3/docs"},
	"dsotc3-connect": {height: 416, draw: connect, dir: "DSO-TC3/docs"},
	"dsotc3-inside": {height: 422, draw: inside, dir: "DSO-TC3/docs"},
	"dsotc3-install": {height: 416, draw: install, dir: "DSO-TC3/docs"},
}

export const words = {
	"dsotc3-adds": {
		title: "DSO-TC3: what stays and what the extension adds",
		desc: "FNIRSI's firmware stays: oscilloscope, signal generator, component tester, keys. The extension adds a live picture on a computer or phone, settings of scope and generator from there, recording and programs. It has never run on a real instrument.",
		stays: "FNIRSI's firmware stays",
		scope: "Oscilloscope on the instrument's screen",
		generator: "Signal generator",
		tester: "Component tester",
		keys: "Keys, menus and power as before",
		added: "The extension adds",
		live: "A live picture on a computer or phone",
		drive: "Scope and generator settings from there",
		record: "Captures, slow stream, recording",
		programs: "adhocscope and your own programs",
		never: "Never run on a real instrument: checked on a computer only.",
	},
	"dsotc3-connect": {
		title: "DSO-TC3: the two ways to connect",
		desc: "One USB serial port, 19F5:5740. Either the viewer in Chrome or Edge opens it with its USB button, or the gateway opens it for a phone and other computers. A session begins and ends with 8 bytes.",
		page: "The viewer on this computer",
		pageWhat: "Chrome or Edge, the USB button: the page opens the port and the session",
		gateway: "The gateway",
		gatewayWhat: "passes the instrument to a phone, other computers and programs",
		or: "one of them",
		session: "The factory console shares this port, so a program opens a session first:",
	},
	"dsotc3-inside": {
		title: "DSO-TC3: the signal path and where the extension sits",
		desc: "BNC, the factory input stage, the 12-bit converters of the N32G45x, FNIRSI's firmware with screen, keys and tester. The extension sits in free flash, is reached from twelve places of the firmware and talks over USB serial. The generator is the factory's.",
		front: "Analog input",
		frontWhat: "AC / DC, 10 mV to 10 V a division (probe x1). Bandwidth 500 kHz (maker's data)",
		adc: "12-bit ADC",
		adcWhat: "inside the N32G45x, two in turns at the fastest, up to 10.3 MS/s",
		factory: "FNIRSI's firmware",
		factoryWhat: "screen 320 × 240, six keys, oscilloscope, component tester",
		hooks: "12 places of 4 bytes",
		extension: "The extension",
		extensionWhat: "in free flash: 31,992 of 135,168 bytes. RAM: 13,968 of 16,384 bytes. Copies captures only when someone listens",
		link: "USB serial port",
		linkWhat: "19F5:5740, shared with the factory console, to the computer",
		gen: "Generator",
		genWhat: "sine, square, pulse, triangle, sawtooth, DC; 1 Hz to 100 kHz, up to 3.3 V",
		chip: "Cortex-M4. The logic line d0 is the same input through a threshold: there are no digital inputs.",
	},
	"dsotc3-install": {
		title: "DSO-TC3: from the factory file to the instrument",
		desc: "Get FNIRSI's firmware V0.3 and check its SHA-256, build the image with the extension, switch the instrument off and hold DOWN while pressing POWER, write the image. The factory file written the same way undoes it. Nobody has written this image into an instrument yet.",
		get: "Get the factory file",
		getWhat: "DSO_TC3_Firmware_V0.3.zip from FNIRSI\ninto image/stock/, and check the SHA-256\nof image/README.md.",
		build: "Build the image",
		buildWhat: "Generate the code from the protocol, then\nmake -C image ARM=…/bin/\nResult: image/out/DSO-TC3_adhoc.s19",
		mode: "Update mode",
		modeWhat: "Switch off. Hold DOWN and press POWER:\nthe screen shows the USB update icon.",
		write: "Write: nobody has done it yet",
		writeWhat: "FNIRSI's update tool or flash_update.py of\ndso-tc3-custom. Neither was run with\nthis image. It may not start.",
		back: "Back to the factory: write DSO-TC3_V0.3.s19 the same way.",
	},
}
