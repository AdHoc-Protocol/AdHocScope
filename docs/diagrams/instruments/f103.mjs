// The pictures of the Blue Pill (STM32F103/README.md). The words are at the end of the file.
import * as icon from "../icons.mjs"

const card = (s, x, y, w, h, options = {}) => s.rect(x, y, w, h, {fill: "card", ...options})

/** A block of a signal path: a title and some lines of small text. */
const block = (s, x, y, w, h, title, what, pen = "ink") => {
	card(s, x, y, w, h, {pen})
	s.text(x + w / 2, y + 27, title, {size: 15, max: w - 14})
	s.text(x + w / 2, y + 50, what, {size: 12, fill: "muted", max: w - 14, rows: 6, lh: 16})
}

/** A wire with sharp corners and an arrow head at its end. */
const elbow = (s, points, pen, dash) => {
	s.outline(s.pen.edges(points, false), {pen, width: 2.2, dash})
	s.head(points[points.length - 2], points[points.length - 1], pen)
}

// ------------------------------------------------------------------------------------------------ what the board becomes

function becomes(s, t) {
	const part = (x, title, what, pen) => {
		card(s, x, 16, 258, 188, {pen})
		s.text(x + 129, 46, title, {size: 18, max: 240})
		s.text(x + 129, 78, what, {size: 13, max: 240, rows: 6, lh: 21})
	}
	part(14, t.scope, t.scopeWhat, "blue")
	part(286, t.logic, t.logicWhat, "violet")
	part(558, t.gen, t.genWhat, "amber")

	s.wire([[143, 204], [143, 250]], {pen: "blue", dots: 1, back: false, head: true, seconds: 1.2})
	s.wire([[415, 204], [415, 250]], {pen: "violet", dots: 1, back: false, head: true, seconds: 1.2})
	s.wire([[687, 250], [687, 204]], {pen: "amber", dots: 1, back: false, head: true, seconds: 1.4})

	card(s, 14, 250, 802, 96, {pen: "green"})
	s.text(415, 278, t.cable, {size: 17, max: 760})
	icon.laptop(s, 44, 288, 60, 38)
	s.text(118, 310, t.page, {size: 13, anchor: "start", max: 280, rows: 2, lh: 18})
	icon.terminal(s, 430, 290)
	s.text(494, 310, t.tool, {size: 13, anchor: "start", max: 306, rows: 2, lh: 18})
}

// --------------------------------------------------------------------------------------- the rates: normal clock and Turbo

function speed(s, t) {
	s.text(30, 30, t.unit, {size: 15, anchor: "start", max: 300})
	s.rect(430, 18, 18, 14, {fill: "muted", pen: "muted"})
	s.text(456, 30, t.normal, {size: 14, anchor: "start", max: 150})
	s.rect(640, 18, 18, 14, {fill: "green", pen: "green"})
	s.text(666, 30, t.turbo, {size: 14, anchor: "start", max: 150})
	const full = 470, most = 10.67
	const row = (i, title, normal, turbo, labels) => {
		const y = 46 + i * 58
		card(s, 14, y, 802, 52, {pen: "ink"})
		s.text(30, y + 31, title, {size: 14, anchor: "start", max: 220})
		const bar = (at, value, label, pen) => {
			const w = full * value / most
			s.rect(262, at, w, 16, {fill: pen, pen})
			s.text(272 + w, at + 13, label, {size: 13, anchor: "start", max: 60})
		}
		bar(y + 7, normal, labels[0], "muted")
		bar(y + 29, turbo, labels[1], "green")
	}
	row(0, t.one, 5.14, 9.14, ["5.14", "9.14"])
	row(1, t.two, 2.57, 4.57, ["2.57", "4.57"])
	row(2, t.lines, 6, 10.67, ["6", "10.67"])
	row(3, t.oneLines, 1.71, 3.05, ["1.71", "3.05"])
	row(4, t.twoLines, 1.71, 3.05, ["1.71", "3.05"])
}

// ---------------------------------------------------------------------------------------------------------------- inside

function inside(s, t) {
	s.text(20, 62, t.ch1, {size: 14, fill: "blue", anchor: "start", max: 70})
	s.text(20, 132, t.ch2, {size: 14, fill: "amber", anchor: "start", max: 70})
	s.wire([[76, 57], [104, 57]], {pen: "blue", dots: 1, back: false, seconds: 1})
	s.wire([[76, 127], [104, 127]], {pen: "amber", dots: 1, back: false, seconds: 1})
	card(s, 104, 20, 162, 148, {pen: "muted"})
	s.text(185, 47, t.front, {size: 15, max: 148})
	s.text(185, 70, t.frontWhat, {size: 12, fill: "muted", max: 148, rows: 6, lh: 16})
	block(s, 300, 20, 150, 148, t.adc, t.adcWhat, "blue")
	block(s, 484, 20, 140, 148, t.memory, t.memoryWhat, "violet")
	block(s, 658, 20, 158, 148, t.cpu, t.cpuWhat, "green")
	s.wire([[266, 94], [300, 94]], {dots: 1, back: false, head: true, seconds: 1})
	s.wire([[450, 94], [484, 94]], {dots: 1, back: false, head: true, seconds: 1})
	s.wire([[624, 94], [658, 94]], {dots: 1, back: false, head: true, seconds: 1})

	// the logic lines go past the converters, straight to memory
	s.text(20, 206, t.linesIn, {size: 14, fill: "violet", anchor: "start", max: 190})
	elbow(s, [[214, 201], [554, 201], [554, 170]], "violet")

	// the processor sets the front end
	elbow(s, [[737, 168], [737, 234], [185, 234], [185, 170]], "amber", "7 7")
	s.text(330, 226, t.control, {size: 12, fill: "amber", max: 400})

	block(s, 104, 254, 220, 90, t.gen, t.genWhat, "amber")
	s.wire([[104, 300], [74, 300]], {pen: "amber", dots: 1, back: false, head: true, seconds: 1})
	s.text(20, 305, "PA8", {size: 14, fill: "amber", anchor: "start"})
	block(s, 358, 254, 266, 90, t.trigger, t.triggerWhat, "red")
	s.wire([[490, 254], [490, 168]], {pen: "red", dots: 0, back: false, head: true, dashed: true})
	block(s, 658, 254, 158, 90, t.usb, t.usbWhat, "green")
	s.wire([[778, 168], [778, 254]], {pen: "green", dots: 2, seconds: 2})
}

// --------------------------------------------------------------------------------------------- one capture with Turbo

function turbo(s, t) {
	s.text(20, 58, t.program, {size: 13, anchor: "start", max: 150, rows: 3, lh: 17})
	s.text(20, 134, t.board, {size: 14, anchor: "start", max: 150})
	const box = (x, y, w, text, pen, hatch) => {
		card(s, x, y, w, 52, {pen, hatch, gap: 9})
		card(s, x + 8, y + 9, w - 16, 34, {pen: "none"})
		s.text(x + w / 2, y + 31, text, {size: 13, max: w - 18})
	}
	box(180, 30, 170, t.asks, "blue")
	box(356, 30, 270, t.silent, "muted")
	box(632, 30, 184, t.reads, "blue")
	box(180, 104, 170, t.slow, "green")
	box(356, 104, 270, t.fast, "red", "red")
	box(632, 104, 184, t.back, "green")
	s.wire([[320, 82], [320, 104]], {pen: "blue", dots: 0, back: false, head: true})
	s.wire([[724, 104], [724, 82]], {pen: "green", dots: 0, back: false, head: true})
	s.arrow(180, 176, 814, 176, {pen: "muted"})
	s.text(497, 196, t.time, {size: 13, fill: "muted", max: 600})
}

// --------------------------------------------------------------------------------------------------------- build, install

function install(s, t) {
	const step = (x, y, number, title, what, code, pen) => {
		card(s, x, y, 390, 136, {pen})
		s.badge(x + 26, y + 30, number, pen)
		s.text(x + 50, y + 36, title, {size: 16, anchor: "start", max: 328})
		s.text(x + 20, y + 66, what, {size: 13, anchor: "start", max: 356, rows: 2, lh: 18})
		s.text(x + 20, y + 112, code, {size: 12, anchor: "start", mono: true, fill: "muted"})
	}
	step(14, 16, 1, t.build, t.buildWhat, "make -C firmware", "blue")
	step(426, 16, 2, t.save, t.saveWhat, "st-flash read backup.bin 0x08000000 0x10000", "red")
	step(426, 178, 3, t.once, t.onceWhat, "bluepill-full.bin", "violet")
	step(14, 178, 4, t.later, t.laterWhat, "bluepill.bin", "green")
	s.wire([[404, 84], [426, 84]], {pen: "blue", dots: 0, back: false, head: true})
	s.wire([[621, 152], [621, 178]], {pen: "red", dots: 0, back: false, head: true})
	s.wire([[426, 246], [404, 246]], {pen: "violet", dots: 0, back: false, head: true})
}

const dir = "STM32F103/docs"
export const scenes = {
	"f103-becomes": {height: 362, draw: becomes, dir},
	"f103-speed": {height: 346, draw: speed, dir},
	"f103-inside": {height: 362, draw: inside, dir},
	"f103-turbo": {height: 210, draw: turbo, dir},
	"f103-install": {height: 330, draw: install, dir},
}

export const words = {
	"f103-becomes": {
		title: "What a Blue Pill becomes",
		desc: "An oscilloscope with two analog inputs, a logic analyzer with eight lines and a square wave generator, all on one USB cable to the web page or to the adhocscope program.",
		scope: "Oscilloscope",
		scopeWhat: "2 inputs: PA1 and PA3\n5.14 MS/s with one\n2.57 MS/s each with two\nup to 9.14 MS/s with Turbo\n12 bits",
		logic: "Logic analyzer",
		logicWhat: "8 lines: PB8 to PB15\n6 MS/s\nup to 10.67 MS/s with Turbo\nup to 12,000 samples\nalone or with the inputs",
		gen: "Square generator",
		genWhat: "out on PA8\n1 Hz to 36 MHz\nduty 1 to 99 %\nfrequency response of a circuit",
		cable: "One USB cable. The bare board needs no other part.",
		page: "the web page, on a computer or a phone, with no driver on Windows",
		tool: "the adhocscope program: gateway, recorder, access for an AI",
	},
	"f103-speed": {
		title: "Sample rates of the Blue Pill with the normal clock and with Turbo",
		desc: "Millions of samples a second, normal and Turbo. One analog input: 5.14 and 9.14. Two analog inputs: 2.57 and 4.57. Eight logic lines: 6 and 10.67. One analog input with the lines: 1.71 and 3.05. Two analog inputs with the lines: 1.71 and 3.05.",
		unit: "Samples a second, millions",
		normal: "normal clock",
		turbo: "Turbo",
		one: "one analog input",
		two: "two analog inputs, each",
		lines: "8 logic lines",
		oneLines: "one input and the lines",
		twoLines: "two inputs and the lines",
	},
	"f103-inside": {
		title: "What is inside the Blue Pill oscilloscope",
		desc: "CH1 and CH2 go, directly or through the optional analog input, to two 12-bit converters. The DMA writes their samples and the eight logic lines into 12 KB of memory. The processor reads the memory and talks over USB. The analog watchdog or a pin edge catches a fast trigger. The timer TIM1 makes the square wave on PA8. The processor sets the range and the zero of the optional input.",
		ch1: "CH1 PA1",
		ch2: "CH2 PA3",
		front: "Analog input",
		frontWhat: "optional circuit\n±0.6 to ±30 V\nswitched gain, 600 kHz filter\ncalculated,\nnot built",
		adc: "Two converters",
		adcWhat: "12 bits, 36 MHz\nin turn on one input, or one on each of two\n5.14 MS/s",
		memory: "DMA, memory",
		memoryWhat: "12 KB\n6,000 samples of one input\n12,000 of the lines",
		cpu: "Cortex-M3",
		cpuWhat: "72 MHz\ncodes the changes of the lines, stream without gaps, AdHoc",
		linesIn: "8 lines PB8 to PB15",
		control: "range PA4-PA6 and PA7, PB0, PB1 · zero PB6, PB7",
		gen: "Timer TIM1",
		genWhat: "square wave\n1 Hz to 36 MHz",
		trigger: "Trigger",
		triggerWhat: "above 500 kS/s in hardware: analog watchdog or pin edge",
		usb: "USB full speed",
		usbWhat: "WinUSB and WebUSB",
	},
	"f103-turbo": {
		title: "One capture with Turbo",
		desc: "The program that holds the USB cable asks for a capture and then keeps silent. In the silence the board raises its core to 128 MHz and its converters to 64 MHz, takes one capture, returns to 72 MHz and sends it. The program reads it.",
		program: "the page or the gateway, which holds the cable",
		board: "the board",
		asks: "asks for a capture",
		silent: "keeps the line silent",
		reads: "reads it",
		slow: "72 MHz",
		fast: "128 MHz: one capture",
		back: "72 MHz: sends it",
		time: "time",
	},
	"f103-install": {
		title: "From an empty board to the oscilloscope",
		desc: "One: build the firmware with make. Two: save the program that is on the board, if you want it. Three: write the boot loader and the firmware once with an ST-Link. Four: later versions go over USB.",
		build: "Build",
		buildWhat: "arm-none-eabi-gcc and make. Two files come out.",
		save: "Save the old program",
		saveWhat: "Flashing erases it. Read it first if you want it back.",
		once: "Flash once with an ST-Link",
		onceWhat: "The boot loader and the firmware, over the SWD pins.",
		later: "Later over USB",
		laterWhat: "dfu.exe or the page: no programmer, no button.",
	},
}
