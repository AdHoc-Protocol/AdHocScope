// The pictures of the STM32G474: STM32G474/README.md.
import * as icon from "../icons.mjs"

const card = (s, x, y, w, h, options = {}) => s.rect(x, y, w, h, {fill: "card", ...options})

const block = (s, x, y, w, h, title, what, pen = "ink") => {
	card(s, x, y, w, h, {pen})
	s.text(x + w / 2, y + 26, title, {size: 16, max: w - 16})
	s.text(x + w / 2, y + 50, what, {size: 12, fill: "muted", max: w - 18, rows: 7, lh: 16})
}

const trace = (s, points, pen) => s.outline(s.pen.edges(points, false), {pen, width: 2.2})

// ----------------------------------------------------------------------------------------- what the bare board becomes

function becomes(s, t) {
	// the board: a USB connector, the chip, two rows of pins
	card(s, 30, 84, 118, 200, {pen: "ink"})
	s.rect(68, 72, 42, 30, {fill: "paper"})
	s.rect(62, 152, 54, 54, {fill: "soft"})
	for (let i = 0; i < 10; i++) for (const x of [42, 136]) s.spot(x, 110 + i * 17, 3, "muted")
	s.text(89, 40, t.board, {size: 16, max: 160})
	s.text(89, 62, "STM32G474", {size: 13, fill: "muted"})
	s.text(89, 310, t.nothing, {size: 12, fill: "muted", max: 150, rows: 3, lh: 16})

	card(s, 196, 16, 620, 236, {pen: "green"})
	s.text(506, 42, t.first, {size: 16, max: 590})
	const part = (x, title, what, pen, draw) => {
		card(s, x, 56, 192, 180, {pen})
		draw(x)
		s.text(x + 96, 136, title, {size: 17, max: 180})
		s.text(x + 96, 162, what, {size: 12, fill: "muted", max: 178, rows: 5, lh: 16})
	}
	part(208, t.scope, t.scopeWhat, "blue", x => {
		const points = []
		for (let i = 0; i <= 32; i++) points.push([x + 22 + i * 4.6, 90 - Math.sin(i * Math.PI / 8) * 20])
		s.curve(points, {pen: "blue", width: 2.2, wobble: .2})
	})
	part(410, t.logic, t.logicWhat, "amber", x => {
		for (const [y, steps] of [[82, [30, 22, 18, 40, 24]], [108, [52, 36, 20, 16, 24]]]) {
			let at = x + 22, high = false
			const points = [[at, y]]
			for (const step of steps) {
				at += step
				points.push([at, y - (high ? 18 : 0)], [at, y - (high ? 0 : 18)])
				high = !high
			}
			points.push([x + 170, y - (high ? 18 : 0)])
			trace(s, points, "amber")
		}
	})
	part(612, t.generators, t.generatorsWhat, "violet", x => {
		trace(s, [[x + 22, 108], [x + 38, 108], [x + 38, 78], [x + 58, 78], [x + 58, 108], [x + 78, 108], [x + 78, 78], [x + 90, 78]], "violet")
		trace(s, [[x + 104, 108], [x + 122, 74], [x + 122, 108], [x + 146, 74], [x + 146, 108], [x + 170, 74], [x + 170, 108]], "violet")
	})

	card(s, 196, 268, 620, 104, {pen: "amber", dash: "8 7"})
	s.text(506, 294, t.second, {size: 16, max: 590})
	s.text(506, 320, t.parts, {size: 13, max: 596})
	s.text(506, 344, t.needs, {size: 13, fill: "muted", max: 596, rows: 2, lh: 17})

	s.wire([[148, 134], [196, 134]], {pen: "green", dots: 1, back: false, head: true, seconds: 1.2})
	s.wire([[148, 250], [172, 250], [172, 320], [196, 320]], {pen: "amber", dots: 0, back: false, head: true, dashed: true})
	s.text(506, 396, t.one, {size: 13, fill: "muted", max: 590})
}

// ------------------------------------------------------------------------------------------------- the path of a signal

function inside(s, t) {
	block(s, 14, 20, 180, 112, t.pins, t.pinsWhat, "blue")
	block(s, 226, 20, 150, 112, t.amps, t.ampsWhat)
	block(s, 408, 20, 170, 112, t.adc, t.adcWhat)
	block(s, 610, 20, 206, 212, t.memory, t.memoryWhat, "violet")
	s.wire([[194, 76], [226, 76]], {pen: "blue", dots: 1, back: false, head: true, seconds: 1})
	s.wire([[376, 76], [408, 76]], {pen: "blue", dots: 1, back: false, head: true, seconds: 1})
	s.wire([[578, 76], [610, 76]], {pen: "blue", dots: 1, back: false, head: true, seconds: 1})

	block(s, 14, 150, 180, 82, t.lines, t.linesWhat, "amber")
	s.wire([[194, 191], [610, 191]], {pen: "amber", dots: 3, back: false, head: true, seconds: 2.6})
	s.text(402, 178, t.dma, {size: 13, fill: "amber", max: 380})

	block(s, 610, 262, 206, 140, t.cpu, t.cpuWhat, "green")
	s.wire([[713, 232], [713, 262]], {pen: "violet", dots: 1, back: false, head: true, seconds: 1})
	s.text(14, 286, t.edge, {size: 12, fill: "muted", anchor: "start", max: 180, rows: 7, lh: 16})

	const gen = (y, title, what) => {
		card(s, 226, y, 352, 62, {pen: "violet"})
		s.text(402, y + 27, title, {size: 16, max: 336})
		s.text(402, y + 49, what, {size: 12, fill: "muted", max: 336})
		s.wire([[610, y + 31], [578, y + 31]], {pen: "violet", dots: 1, back: false, head: true, seconds: 1})
	}
	gen(262, t.square, t.squareWhat)
	gen(340, t.wave, t.waveWhat)

	block(s, 610, 434, 206, 82, t.usb, t.usbWhat, "green")
	block(s, 226, 434, 352, 82, t.page, t.pageWhat)
	s.wire([[713, 402], [713, 434]], {pen: "green", dots: 1, seconds: 1})
	s.wire([[610, 475], [578, 475]], {pen: "green", dots: 1, seconds: 1})
}

// ------------------------------------------------------------------------------------------ from the sources to the page

function install(s, t) {
	const step = (x, y, number, title, what, pen) => {
		card(s, x, y, 390, 122, {pen})
		s.badge(x + 26, y + 30, number, pen)
		s.text(x + 50, y + 36, title, {size: 16, anchor: "start", max: 328})
		s.text(x + 20, y + 68, what, {size: 13, anchor: "start", max: 352, rows: 3, lh: 18})
	}
	step(14, 16, 1, t.code, t.codeWhat, "violet")
	step(426, 16, 2, t.build, t.buildWhat, "blue")
	step(426, 180, 3, t.flash, t.flashWhat, "red")
	step(14, 180, 4, t.open, t.openWhat, "green")
	s.wire([[404, 77], [426, 77]], {pen: "violet", dots: 0, back: false, head: true})
	s.wire([[621, 138], [621, 180]], {pen: "blue", dots: 1, back: false, head: true, seconds: 1.4})
	s.wire([[426, 241], [404, 241]], {pen: "red", dots: 0, back: false, head: true})

	card(s, 14, 320, 802, 66, {pen: "amber", dash: "8 7"})
	icon.file(s, 40, 332, 30, 40, {pen: "amber"})
	s.text(434, 347, t.tester, {size: 13, max: 700, rows: 2, lh: 18})
}

export const scenes = {
	"g474-becomes": {height: 412, draw: becomes, dir: "STM32G474/docs"},
	"g474-inside": {height: 534, draw: inside, dir: "STM32G474/docs"},
	"g474-install": {height: 402, draw: install, dir: "STM32G474/docs"},
}

export const words = {
	"g474-becomes": {
		title: "What a bare STM32G474 board becomes",
		desc: "The first firmware, with nothing to solder, makes the board an oscilloscope with 19 analog inputs, a logic analyzer with 16 lines and two signal generators. A second firmware makes it a component tester; it needs three probes that you solder, and its measurements of parts ran only on a simulator. The board holds one of the two at a time.",
		board: "A bare board",
		nothing: "USB, a chip and pins",
		first: "First firmware: nothing to solder",
		scope: "Oscilloscope",
		scopeWhat: "19 analog inputs\n0 to 3.3 V\nup to 10.6 MS/s, measured\nrecord of 49,152 samples",
		logic: "Logic analyzer",
		logicWhat: "16 lines, PB0 to PB15\nup to 26.7 MHz, measured\nalone or beside the analog inputs",
		generators: "Two generators",
		generatorsWhat: "square wave on PA15\n1 Hz to 85 MHz\nany shape on PB12\n1 Hz to 7 MHz",
		second: "Second firmware: component tester",
		parts: "Resistors, capacitors, coils, diodes, transistors, and a frequency counter",
		needs: "Needs three probes that you solder. Its measurements of parts ran only on a simulator.",
		one: "The board holds one of the two firmwares at a time.",
	},
	"g474-inside": {
		title: "The path of a signal inside the STM32G474",
		desc: "The analog pins go to five 12-bit converters, seven of the pins through an amplifier of the chip if a finer scale is asked. DMA writes the samples of the converters and of the 16 logic lines into 96 KB of capture memory. The processor finds the trigger and prepares the data, and sends it over USB Full Speed to the page, which is the screen. A hardware timer makes the square wave on PA15; DMA, the converter to voltage and an op-amp of the chip make the waveform on PB12.",
		pins: "19 analog pins",
		pinsWhat: "PA0 to PA9, PB0 to PB2,\nPB11 to PB15, PC4\n0 to 3.3 V, no front end",
		amps: "Amplifiers",
		ampsWhat: "in the chip, ×1 to ×64\non seven of the pins",
		adc: "5 converters",
		adcWhat: "12 bits\nthey can take turns on one signal",
		memory: "Capture memory",
		memoryWhat: "96 KB\n\nThe processor does not touch a sample while it arrives.",
		lines: "16 logic lines",
		linesWhat: "PB0 to PB15",
		dma: "sampled by DMA as well",
		cpu: "Cortex-M4F, 170 MHz",
		cpuWhat: "trigger, average, peak\nsends only the changes of quiet logic lines",
		edge: "On inputs with a comparator, a timer notes the moment of the trigger to one clock of the core, about 6 ns.",
		square: "Square wave, PA15",
		squareWhat: "from a hardware timer",
		wave: "Waveform, PB12",
		waveWhat: "a table, DMA, the DAC and an op-amp of the chip",
		usb: "USB Full Speed",
		usbWhat: "WebUSB\n890 to 905 KB/s",
		page: "The page on a computer or a phone",
		pageWhat: "the screen of this instrument",
	},
	"g474-install": {
		title: "From the sources to the page",
		desc: "Four steps. Make the protocol code with AdHocAgent. Build the firmware with make. Flash the board with an ST-Link and probe-rs, or over USB through the boot loader of the chip; this replaces what is on the board, so back it up first. Plug in USB and open the page. The component tester takes the same steps with its own description and folder.",
		code: "Make the protocol code",
		codeWhat: "AdHocAgent turns the description of the instruments into C. The repository does not contain that code.",
		build: "Build",
		buildWhat: "make, with the ARM GNU toolchain, gives g474.elf and g474.bin.",
		flash: "Flash: this replaces the firmware",
		flashWhat: "With an ST-Link and probe-rs, or over USB through the boot loader of the chip. Back up first.",
		open: "Open the page",
		openWhat: "Plug in USB, press USB in Chrome or Edge and choose the inputs.",
		tester: "Component tester: the same steps with its own description and folder, and it has its own page. The board holds one firmware at a time.",
	},
}
