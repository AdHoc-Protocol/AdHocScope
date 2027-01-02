// The pictures of the Hantek 2xx2 (2C42, 2C72, 2D42, 2D72): what changed, what is inside, build and install.
import * as icon from "../icons.mjs"

/** A card: a box with a little of the paper behind it. */
const card = (s, x, y, w, h, options = {}) => s.rect(x, y, w, h, {fill: "card", ...options})

// ------------------------------------------------------------------------------------- the factory firmware and this one

function changes(s, t) {
	// the factory firmware: the computer asks for every piece
	card(s, 14, 16, 802, 170, {pen: "muted"})
	s.text(415, 46, t.factory, {size: 18, max: 760})
	icon.scope(s, 44, 78)
	s.text(83, 156, t.instrument, {size: 13, fill: "muted", max: 120})
	icon.laptop(s, 326, 70, 92, 58)
	s.text(372, 162, t.computer, {size: 13, fill: "muted", max: 160})
	s.wire([[318, 90], [134, 90]], {pen: "muted", dots: 1, back: false, head: true, seconds: 2.4})
	s.text(226, 80, t.ask, {size: 13, max: 180})
	s.wire([[134, 114], [318, 114]], {pen: "muted", dots: 1, back: false, head: true, seconds: 2.4})
	s.text(226, 134, t.piece, {size: 13, max: 180})
	s.text(466, 82, t.slow, {size: 13, anchor: "start", max: 332, rows: 5, lh: 19})

	// this firmware: the instrument sends by itself
	card(s, 14, 200, 802, 250, {pen: "green"})
	s.text(415, 230, t.ours, {size: 18, max: 760})
	icon.scope(s, 44, 292)
	s.text(83, 370, t.instrument, {size: 13, fill: "muted", max: 120})
	icon.laptop(s, 326, 284, 92, 58)
	s.text(372, 378, t.gateway, {size: 13, fill: "muted", max: 190, rows: 2, lh: 17})
	s.wire([[134, 306], [318, 306]], {pen: "green", dots: 2, back: false, head: true, seconds: 1.4})
	s.text(226, 296, t.sends, {size: 13, max: 180})
	s.wire([[318, 330], [134, 330]], {pen: "blue", dots: 1, back: false, head: true, seconds: 1.8})
	s.text(226, 350, t.sets, {size: 13, max: 180})
	const to = (y, draw, what) => {
		s.wire([[436, 313], [480, y]], {pen: "violet", dots: 1, back: false, head: true, seconds: 1.8})
		draw(y)
		s.text(548, y + 5, what, {size: 14, anchor: "start", max: 250})
	}
	to(262, y => icon.laptop(s, 494, y - 16, 36, 22), t.pages)
	to(313, y => icon.robot(s, 512, y + 2), t.ai)
	to(368, y => icon.drum(s, 512, y), t.recorder)
	s.text(415, 428, t.never, {size: 14, fill: "red", max: 760})
}

// -------------------------------------------------------------------------------------------------------- what is inside

function inside(s, t) {
	const block = (x, y, w, h, title, what, pen = "ink") => {
		card(s, x, y, w, h, {pen})
		s.text(x + w / 2, y + 28, title, {size: 16, max: w - 16})
		s.text(x + w / 2, y + 52, what, {size: 12, fill: "muted", max: w - 18, rows: 6, lh: 16})
	}
	s.text(24, 62, "CH1", {size: 16, fill: "blue", anchor: "start"})
	s.text(24, 134, "CH2", {size: 16, fill: "amber", anchor: "start"})
	s.wire([[64, 56], [100, 56]], {pen: "blue", dots: 1, back: false, seconds: 1})
	s.wire([[64, 128], [100, 128]], {pen: "amber", dots: 1, back: false, seconds: 1})
	block(100, 20, 180, 148, t.front, t.frontWhat)
	block(320, 20, 190, 148, t.adc, t.adcWhat)
	block(550, 20, 266, 148, t.fpga, t.fpgaWhat, "violet")
	s.wire([[280, 94], [320, 94]], {dots: 1, back: false, head: true, seconds: 1})
	s.wire([[510, 94], [550, 94]], {dots: 1, back: false, head: true, seconds: 1})

	block(260, 226, 300, 150, t.cpu, t.cpuWhat, "green")
	s.wire([[552, 168], [520, 226]], {pen: "violet", dots: 2, seconds: 1.6})
	s.text(546, 208, t.spi, {size: 13, fill: "violet", anchor: "start", max: 110})

	block(660, 226, 156, 92, t.generator, t.generatorWhat, "violet")
	s.wire([[738, 168], [738, 226]], {pen: "violet", dots: 1, back: false, head: true, seconds: 1.2})

	block(14, 226, 196, 92, t.meter, t.meterWhat, "amber")
	s.wire([[210, 272], [260, 272]], {pen: "amber", dots: 1, back: false, head: true, seconds: 1.4})

	block(14, 336, 196, 70, t.screen, t.screenWhat)
	s.wire([[260, 356], [210, 372]], {dots: 1, seconds: 1.4})

	block(660, 336, 156, 70, t.usb, t.usbWhat, "green")
	s.wire([[560, 356], [660, 372]], {pen: "green", dots: 2, seconds: 1.4})
}

// --------------------------------------------------------------------------------------------- the flash, and four steps

function install(s, t) {
	s.text(415, 36, t.map, {size: 17, max: 760})
	const part = (x, w, address, title, what, pen) => {
		card(s, x, 54, w, 112, {pen})
		s.text(x + w / 2, 80, title, {size: 14, max: w - 12, rows: 2, lh: 17})
		s.text(x + w / 2, 122, what, {size: 12, fill: pen, max: w - 12, rows: 2, lh: 16})
		s.text(x + 2, 184, address, {size: 11, anchor: "start", mono: true, fill: "muted"})
	}
	part(14, 150, "0x08000000", t.boot, t.bootWhat, "red")
	part(170, 180, "0x08005000", t.app, t.appWhat, "green")
	part(356, 150, "0x0804b000", t.data, t.dataWhat, "muted")
	part(512, 140, "0x0805e000", t.own, t.ownWhat, "blue")
	part(658, 158, "0x0806f000", t.copy, t.copyWhat, "amber")
	s.text(415, 214, t.fpga, {size: 13, fill: "violet", max: 780, rows: 2, lh: 18})

	const step = (x, y, number, title, what, pen) => {
		card(s, x, y, 390, 112, {pen})
		s.badge(x + 26, y + 28, number, pen)
		s.text(x + 50, y + 34, title, {size: 16, anchor: "start", max: 328})
		s.text(x + 20, y + 62, what, {size: 13, anchor: "start", max: 356, rows: 3, lh: 18})
	}
	step(14, 256, 1, t.build, t.buildWhat, "blue")
	step(426, 256, 2, t.dfu, t.dfuWhat, "violet")
	step(426, 390, 3, t.backup, t.backupWhat, "amber")
	step(14, 390, 4, t.write, t.writeWhat, "green")
	s.wire([[404, 312], [426, 312]], {pen: "blue", dots: 0, back: false, head: true})
	s.wire([[621, 368], [621, 390]], {pen: "violet", dots: 0, back: false, head: true})
	s.wire([[426, 446], [404, 446]], {pen: "amber", dots: 0, back: false, head: true})
	card(s, 14, 516, 802, 52, {pen: "muted"})
	s.text(415, 548, t.back, {size: 14, max: 780})
}

export const scenes = {
	"hantek-changes": {height: 464, draw: changes, dir: "Hantek-2xx2/docs"},
	"hantek-inside": {height: 422, draw: inside, dir: "Hantek-2xx2/docs"},
	"hantek-install": {height: 582, draw: install, dir: "Hantek-2xx2/docs"},
}

export const words = {
	"hantek-changes": {
		title: "How a Hantek 2xx2 talks to a computer with the factory firmware and with this one",
		desc: "With the factory firmware the computer asks for a capture 64 bytes at a time, and each request waits until the screen is drawn: 6,000 bytes took 4.2 seconds on a 2C72. With this firmware the instrument sends each capture on its own and tells what its keys changed; the gateway shares it with pages in the browser, an AI and a recorder. This firmware has never run on a real instrument.",
		factory: "Factory firmware",
		instrument: "the instrument",
		computer: "a program on a computer",
		ask: "ask for 64 bytes",
		piece: "64 bytes, and again",
		slow: "Each request waits until the screen is drawn: 6,000 bytes took 4.2 s. The first key pressed after a request is lost. Seen on a 2C72 in the project this firmware comes from.",
		ours: "This firmware, with the AdHoc protocol",
		gateway: "the page, or the gateway",
		sends: "each capture, on its own",
		sets: "every setting",
		pages: "the viewer in the browser",
		ai: "an AI",
		recorder: "a recorder of captures",
		never: "This firmware has never run on a real instrument: no speed of it is measured.",
	},
	"hantek-inside": {
		title: "What is inside a Hantek 2xx2",
		desc: "Each of the two inputs goes through its input stage to one of the two 8-bit converters of an AD9288. A Lattice MachXO2 FPGA triggers and keeps the samples; the factory calibration is in its flash. An STM32F103 processor with the firmware reads the samples over SPI by DMA, draws the screen, reads the keys and the multimeter chip CS7721, and talks over USB. On the D models the FPGA also drives the signal generator.",
		front: "Input stages",
		frontWhat: "DC, AC or GND\n10 mV to 10 V a division\n20 MHz limit\nrelays",
		adc: "Converter",
		adcWhat: "AD9288, 8 bits\n200 MS/s with one input\n100 MS/s with two",
		fpga: "FPGA",
		fpgaWhat: "Lattice MachXO2\ntrigger, sample memory of 6,144 bytes, offset voltages, generator\nfactory calibration, read only here",
		cpu: "Processor with the firmware",
		cpuWhat: "STM32F103 or a copy, 72 MHz, 64 KB RAM. Runs the screen, the keys, the multimeter, the cursors and spectrum on the screen, and speaks AdHoc.",
		spi: "SPI, by DMA",
		generator: "Generator",
		generatorWhat: "D models only",
		meter: "Multimeter chip",
		meterWhat: "CS7721, measures by itself",
		screen: "Screen and keys",
		screenWhat: "320 × 240",
		usb: "USB",
		usbWhat: "to the computer",
	},
	"hantek-install": {
		title: "The flash of the processor, and the four steps to install the firmware",
		desc: "The flash holds Hantek's bootloader, which is never written, the firmware, which is replaced, the saved data of the factory firmware, which is left alone, the settings of this firmware, and a copy of a part of the calibration, which is kept. The steps: build, put the instrument into DFU mode by holding F1 while turning it on, back up the whole flash, write the firmware. To go back, restore the backup.",
		map: "The flash of the processor ( not to scale )",
		boot: "Hantek's bootloader",
		bootWhat: "never written",
		app: "The firmware",
		appWhat: "replaced by this one",
		data: "Data of the factory firmware",
		dataWhat: "left alone",
		own: "Settings of this firmware",
		ownWhat: "blank at the factory",
		copy: "Copy of a part of the calibration",
		copyWhat: "kept",
		fpga: "The factory calibration itself is in the FPGA, not in this flash: a backup does not hold it. This firmware only reads it.",
		build: "Build",
		buildWhat: "setup once, then cargo build --release and cargo image: a .bin and a .dfu file",
		dfu: "DFU mode",
		dfuWhat: "hold F1 while turning the instrument on: the screen stays dark",
		backup: "Back up",
		backupWhat: "hantek-flash backup backup.bin: it reads the whole flash twice. Keep the file",
		write: "Write",
		writeWhat: "hantek-flash flash hantek2xx2-fw.dfu: it writes, reads back and starts",
		back: "Back to the factory firmware: DFU mode again, then hantek-flash restore backup.bin",
	},
}
