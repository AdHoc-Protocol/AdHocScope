// The pictures of the STM32G431 board (STM32G431/README.md). The words are at the end of the file.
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

// --------------------------------------------------------------------------------------- the rates: rated and overclock

function speed(s, t) {
	s.text(30, 30, t.unit, {size: 15, anchor: "start", max: 300})
	s.rect(430, 18, 18, 14, {fill: "muted", pen: "muted"})
	s.text(456, 30, t.rated, {size: 14, anchor: "start", max: 150})
	s.rect(640, 18, 18, 14, {fill: "green", pen: "green"})
	s.text(666, 30, t.over, {size: 14, anchor: "start", max: 150})
	const full = 420, most = 10.6
	const row = (i, title, what, rated, over) => {
		const y = 46 + i * 70
		card(s, 14, y, 802, 62, {pen: "ink"})
		s.text(30, y + 27, title, {size: 14, anchor: "start", max: 260})
		s.text(30, y + 48, what, {size: 12, fill: "muted", anchor: "start", max: 260})
		const bar = (at, value, pen) => {
			const w = full * value / most
			s.rect(306, at, w, 18, {fill: pen, pen})
			s.text(316 + w, at + 14, String(value), {size: 13, anchor: "start", max: 60})
		}
		bar(y + 9, rated, "muted")
		bar(y + 35, over, "green")
	}
	row(0, t.fast, t.fastWhat, 5.3, 10.6)
	row(1, t.middle, t.middleWhat, 2.8, 5.7)
	row(2, t.slow, t.slowWhat, 2.2, 4.5)
}

// ---------------------------------------------------------------------------------------------------------------- inside

function inside(s, t) {
	s.text(20, 88, t.analog, {size: 14, fill: "blue", anchor: "start", max: 80, rows: 3, lh: 18})
	s.wire([[84, 94], [108, 94]], {pen: "blue", dots: 1, back: false, head: true, seconds: 1})
	block(s, 108, 20, 158, 148, t.amp, t.ampWhat, "blue")
	block(s, 300, 20, 150, 148, t.adc, t.adcWhat, "blue")
	block(s, 484, 20, 140, 148, t.memory, t.memoryWhat, "violet")
	block(s, 658, 20, 158, 148, t.cpu, t.cpuWhat, "green")
	s.wire([[266, 94], [300, 94]], {dots: 1, back: false, head: true, seconds: 1})
	s.wire([[450, 94], [484, 94]], {dots: 1, back: false, head: true, seconds: 1})
	s.wire([[624, 94], [658, 94]], {dots: 1, back: false, head: true, seconds: 1})

	// the logic lines go past the converters, straight to memory
	s.text(20, 206, t.linesIn, {size: 14, fill: "violet", anchor: "start", max: 200})
	elbow(s, [[230, 201], [554, 201], [554, 170]], "violet")

	block(s, 108, 240, 250, 100, t.gen, t.genWhat, "amber")
	s.wire([[108, 278], [76, 278]], {pen: "amber", dots: 1, back: false, head: true, seconds: 1})
	s.text(20, 283, "PB9", {size: 14, fill: "amber", anchor: "start"})
	s.wire([[108, 316], [76, 316]], {pen: "amber", dots: 1, back: false, head: true, seconds: 1})
	s.text(20, 321, "PB1", {size: 14, fill: "amber", anchor: "start"})
	block(s, 392, 240, 232, 100, t.trigger, t.triggerWhat, "red")
	s.wire([[516, 240], [516, 168]], {pen: "red", dots: 0, back: false, head: true, dashed: true})
	block(s, 658, 240, 158, 100, t.usb, t.usbWhat, "green")
	s.wire([[737, 168], [737, 240]], {pen: "green", dots: 2, seconds: 2})
}

// --------------------------------------------------------------------------------------------------------- build, install

function install(s, t) {
	const step = (x, number, title, what, code, pen) => {
		card(s, x, 16, 258, 206, {pen})
		s.badge(x + 26, 46, number, pen)
		s.text(x + 48, 52, title, {size: 16, anchor: "start", max: 204})
		s.text(x + 129, 90, what, {size: 13, max: 234, rows: 5, lh: 19})
		s.text(x + 129, 202, code, {size: 12, mono: true, fill: "muted"})
	}
	step(14, 1, t.build, t.buildWhat, "make -C firmware", "blue")
	step(286, 2, t.once, t.onceWhat, "boot.bin", "violet")
	step(558, 3, t.usb, t.usbWhat, "dfu.exe g431.bin", "green")
	s.wire([[272, 118], [286, 118]], {pen: "blue", dots: 0, back: false, head: true})
	s.wire([[544, 118], [558, 118]], {pen: "violet", dots: 0, back: false, head: true})
}

const dir = "STM32G431/docs"
export const scenes = {
	"g431-becomes": {height: 362, draw: becomes, dir},
	"g431-speed": {height: 262, draw: speed, dir},
	"g431-inside": {height: 358, draw: inside, dir},
	"g431-install": {height: 238, draw: install, dir},
}

export const words = {
	"g431-becomes": {
		title: "What a bare STM32G431 board becomes",
		desc: "An oscilloscope with 16 analog inputs, a logic analyzer with 16 lines and two signal generators, all on one USB cable to the web page or to the adhocscope program.",
		scope: "Oscilloscope",
		scopeWhat: "16 analog pins, any set\nof them at once\nup to 5.3 MS/s, 10.6 with overclock\namplifiers up to ×64 on 5 pins\n12 bits",
		logic: "Logic analyzer",
		logicWhat: "16 lines: PB0 to PB15\n18.9 MHz\n7,168 values shared with\nthe analog inputs",
		gen: "Two generators",
		genWhat: "square wave on PB9:\n1 Hz to 85 MHz\nwaveform on PB1:\n1 Hz to 7 MHz\nsine to your own shape",
		cable: "One USB cable. The bare board needs no other part.",
		page: "the web page, on a computer or a phone, with no driver on Windows",
		tool: "the adhocscope program: gateway, recorder, access for an AI",
	},
	"g431-speed": {
		title: "Sample rates of one analog input, rated clock and overclock",
		desc: "Millions of samples a second for one input. Pins A0, A1 and B11, read by both converters in turn: 5.3 rated and 10.6 with overclock. Pins A2, A3, A6, A7, B14 and C4: 2.8 and 5.7. Pins A4, A5, B0, B1, B2, B12 and B15: 2.2 and 4.5.",
		unit: "One input, millions a second",
		rated: "rated clock",
		over: "overclock",
		fast: "A0, A1, B11",
		fastWhat: "both converters in turn",
		middle: "A2, A3, A6, A7, B14, C4",
		middleWhat: "one converter, fast channel",
		slow: "A4, A5, B0-B2, B12, B15",
		slowWhat: "one converter, slow channel",
	},
	"g431-inside": {
		title: "What is inside the STM32G431 oscilloscope",
		desc: "The analog pins go, some through the amplifiers of the chip, to two 12-bit converters. The DMA writes their samples and the 16 logic lines into memory. The processor reads the memory and talks over USB. A comparator, the watchdog of a converter or a pin edge catches the trigger. A timer makes the square wave on PB9, and a converter with an amplifier makes the waveform on PB1.",
		analog: "16 analog pins",
		amp: "Amplifiers",
		ampWhat: "in the chip, ×1 to ×64\non A1, A3, A7, B0, B14\nthe other pins go straight on",
		adc: "ADC1, ADC2",
		adcWhat: "12 bits\n42.5 MHz rated\n85 MHz overclock",
		memory: "DMA, memory",
		memoryWhat: "7,168 values\nshared by the inputs and the lines",
		cpu: "Cortex-M4F",
		cpuWhat: "170 MHz, up to 240 overclocked\ncodes the changes of the lines, stream, AdHoc",
		linesIn: "16 lines PB0 to PB15",
		gen: "Generators",
		genWhat: "PB9: timer TIM4, square wave\nPB1: DAC and amplifier, waveform",
		trigger: "Trigger",
		triggerWhat: "comparator, or watchdog of a converter, or pin edge; timed by TIM2",
		usb: "USB full speed",
		usbWhat: "WinUSB and WebUSB, no crystal needed",
	},
	"g431-install": {
		title: "From an empty board to the oscilloscope",
		desc: "One: build the boot loader and the firmware with make. Two: write the boot loader once with a programmer. Three: write the firmware over USB, now and later.",
		build: "Build",
		buildWhat: "The protocol code from AdHocAgent, then arm-none-eabi-gcc and make.",
		once: "Boot loader, once",
		onceWhat: "With a programmer on the SWD pins. After that no programmer and no button.",
		usb: "Over USB",
		usbWhat: "dfu.exe or the page write the firmware, this time and every next time.",
	},
}
