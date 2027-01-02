// The pictures of 5012H/README.md.
import * as icon from "../icons.mjs"

const card = (s, x, y, w, h, options = {}) => s.rect(x, y, w, h, {fill: "card", ...options})

const block = (s, x, y, w, h, title, what, pen = "ink") => {
	card(s, x, y, w, h, {pen})
	const after = s.text(x + w / 2, y + 26, title, {size: 15, max: w - 14, rows: 2, lh: 19})
	s.text(x + w / 2, after + 5, what, {size: 12, fill: "muted", max: w - 14, rows: 7, lh: 16})
}

// ------------------------------------------------------------------------------------------- inside

function inside(s, t) {
	s.text(16, 96, "CH1", {size: 16, fill: "amber", anchor: "start"})
	s.wire([[52, 90], [74, 90]], {pen: "amber", dots: 1, back: false, head: true, seconds: 1})
	block(s, 74, 20, 156, 146, t.front, t.frontWhat)
	block(s, 254, 20, 166, 146, t.adc, t.adcWhat)
	block(s, 444, 20, 228, 146, t.mcu, t.mcuWhat, "violet")
	s.wire([[230, 90], [254, 90]], {dots: 1, back: false, head: true, seconds: 1})
	s.wire([[420, 90], [444, 90]], {dots: 1, back: false, head: true, seconds: 1})
	s.wire([[672, 90], [718, 90]], {pen: "blue", dots: 2, seconds: 1.6})
	s.text(695, 78, "USB", {size: 13, fill: "blue", max: 44})
	icon.laptop(s, 732, 60, 70, 46)
	s.text(766, 142, t.computer, {size: 13, max: 100, rows: 3, lh: 17})

	block(s, 444, 196, 228, 84, t.screen, t.screenWhat)
	s.wire([[558, 166], [558, 196]], {pen: "violet", dots: 1, back: false, head: true, seconds: 1.4})
	card(s, 74, 196, 346, 84, {pen: "amber", dash: "6 6"})
	s.text(247, 222, t.line, {size: 15, max: 330})
	s.text(247, 246, t.lineWhat, {size: 12, fill: "muted", max: 326, rows: 2, lh: 16})
}

// ------------------------------------------------------------------------------------------- the two wires

function wires(s, t) {
	// the socket of the instrument
	card(s, 26, 92, 180, 170)
	s.text(116, 120, t.socket, {size: 15, max: 150, rows: 2, lh: 19})
	s.text(190, 162, "D+", {size: 17, anchor: "end"})
	s.text(190, 226, "D−", {size: 17, anchor: "end"})
	// the new chip and its four pins
	card(s, 564, 20, 252, 316, {pen: "violet"})
	s.text(690, 48, t.chip, {size: 16, max: 230})
	const pin = (y, name, what, pen) => {
		s.rect(548, y - 11, 16, 22, {pen, fill: "soft"})
		s.text(576, y + 6, name, {size: 16, anchor: "start", fill: pen})
		s.text(630, y + 5, what, {size: 12, anchor: "start", max: 176})
	}
	pin(82, "PA14", t.swclk, "muted")
	pin(156, "PA12", t.dp, "red")
	pin(226, "PA11", t.dm, "red")
	pin(300, "PA13", t.swdio, "muted")
	// the traces of the board go to the programming pins, the two new wires to the USB pins
	for (const [from, to] of [[156, 82], [220, 300]]) {
		s.line(262, from, 262, to, {pen: "muted", width: 2.2})
		s.line(262, to, 548, to, {pen: "muted", width: 2.2})
	}
	s.text(405, 72, t.trace, {size: 13, fill: "muted", max: 270})
	s.text(405, 322, t.trace, {size: 13, fill: "muted", max: 270})
	s.spot(262, 156, 4, "red")
	s.spot(262, 220, 4, "red")
	s.wire([[206, 156], [548, 156]], {pen: "red", dots: 2, seconds: 2})
	s.wire([[206, 220], [548, 220]], {pen: "red", dots: 2, seconds: 2})
	s.text(405, 146, t.newWire, {size: 14, fill: "red", max: 260})
	s.text(405, 244, t.newWire, {size: 14, fill: "red", max: 260})

	card(s, 14, 354, 394, 80, {pen: "muted"})
	s.text(211, 382, t.program, {size: 15, max: 378})
	s.text(211, 408, t.programWhat, {size: 12, fill: "muted", max: 376, rows: 2, lh: 16})
	card(s, 422, 354, 394, 80, {pen: "red"})
	s.text(619, 382, t.use, {size: 15, max: 378})
	s.text(619, 408, t.useWhat, {size: 12, fill: "muted", max: 376, rows: 2, lh: 16})
}

// ------------------------------------------------------------------------------------------- installing

function install(s, t) {
	const step = (i, title, what, pen) => {
		const x = 14 + i * 276
		card(s, x, 16, 250, 182, {pen})
		s.badge(x + 26, 44, i + 1, pen)
		s.text(x + 48, 50, title, {size: 15, anchor: "start", max: 192})
		s.text(x + 125, 86, what, {size: 13, max: 232, rows: 6, lh: 18})
		if (i < 2) s.wire([[x + 250, 107], [x + 276, 107]], {pen, dots: 0, back: false, head: true})
	}
	step(0, t.change, t.changeWhat, "red")
	step(1, t.build, t.buildWhat, "violet")
	step(2, t.write, t.writeWhat, "green")
	card(s, 14, 218, 802, 66, {pen: "red", dash: "6 6"})
	s.text(415, 246, t.back, {size: 16, max: 770})
	s.text(415, 269, t.backWhat, {size: 13, fill: "muted", max: 770})
}

export const scenes = {
	"h5012-inside": {height: 298, draw: inside, dir: "5012H/docs"},
	"h5012-wires": {height: 450, draw: wires, dir: "5012H/docs"},
	"h5012-install": {height: 300, draw: install, dir: "5012H/docs"},
}

export const words = {
	"h5012-inside": {
		title: "What is inside the FNIRSI 5012H with this firmware",
		desc: "The one input goes through its input stage to two 8-bit converters. A timer and DMA of the new microcontroller, a GD32F407 at 250 MHz, copy the samples into its RAM, 131,072 of them, without work of the processor. At the fastest time bases the two converters sample half a period apart, 125 million samples a second. The computer takes the samples over USB, and while a capture leaves, the instrument records only on slow time bases. The logic line D0 is the same input compared with a threshold.",
		front: "Input stage",
		frontWhat: "DC or AC\n50 mV to 10 V\na division\noffset from a DAC",
		adc: "Two converters",
		adcWhat: "8 bits, compatible with the AD9288\nhalf a period apart at the fastest: 125 million samples a second",
		mcu: "GD32F407, which you solder in",
		mcuWhat: "A timer and DMA copy the samples into RAM: 131,072 of them. While a capture leaves, it records only on slow time bases.",
		computer: "the viewer or your program",
		screen: "Screen and keys",
		screenWhat: "2.4 inch, 320 × 240; dark while a computer is connected",
		line: "D0: a logic line",
		lineWhat: "The same input against a threshold. There are no digital inputs.",
	},
	"h5012-wires": {
		title: "The two wires that give the 5012H its USB link",
		desc: "On the board, the D+ pin of the USB socket is on the trace to the programming pin SWCLK, PA14, and the D minus pin is on the trace to SWDIO, PA13. Solder one new wire from D+ to PA12 and one from D minus to PA11. The same socket then programs the chip, through an adapter to an SWD programmer with F2 held at switch-on, and connects the instrument to a computer.",
		socket: "USB socket of the instrument",
		chip: "the new GD32F407",
		swclk: "SWCLK, programming",
		dp: "USB D+",
		dm: "USB D−",
		swdio: "SWDIO, programming",
		trace: "a trace of the board, already there",
		newWire: "solder this wire",
		program: "To write the firmware",
		programWhat: "An adapter from a USB plug to an SWD programmer. Hold F2 when you switch on.",
		use: "To use it",
		useWhat: "An ordinary USB cable to the computer. The firmware leaves the programming pins free while USB runs.",
	},
	"h5012-install": {
		title: "How to put the firmware on the 5012H",
		desc: "First change the microcontroller: remove the locked factory chip, solder a new GD32F407VET6 and two wires. Second, build the firmware on your computer. Third, write it into the chip with an SWD programmer through the USB socket, holding F2 at switch-on. There is no firmware file to go back: only the old chip holds the factory firmware.",
		change: "Change the chip",
		changeWhat: "Remove the locked factory chip. Solder a new GD32F407VET6 and the two wires. Check first that the board has one relay.",
		build: "Build",
		buildWhat: "make and ARM GCC give the firmware: a bin file and a hex file.",
		write: "Write over SWD",
		writeWhat: "Hold F2 and switch on; the screen stays dark. Give the programmer 3.3 V as reference. Write to 0x08000000.",
		back: "No firmware file takes you back",
		backWhat: "The factory firmware stays only in the old chip. Keep that chip.",
	},
}
