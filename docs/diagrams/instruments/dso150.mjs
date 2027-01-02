// The pictures of the DSO150 (DSO150/README.md).
import * as icon from "../icons.mjs"

const card = (s, x, y, w, h, options = {}) => s.rect(x, y, w, h, {fill: "card", ...options})

// ------------------------------------------------------------------------------------ the factory firmware and this one

// Each panel has its own scale. Factory: the maker's page. This firmware: its code.
function gain(s, t) {
	s.rect(190, 16, 18, 14, {fill: "muted", pen: "muted"})
	s.text(216, 28, t.factory, {size: 14, anchor: "start", max: 190})
	s.rect(440, 16, 18, 14, {fill: "green", pen: "green"})
	s.text(466, 28, t.ours, {size: 14, anchor: "start", max: 200})
	const panel = (x, title, factory, ours, factoryLabel, oursLabel) => {
		const full = 250, most = Math.max(factory, ours)
		card(s, x, 46, 397, 104, {pen: "ink"})
		s.text(x + 16, 74, title, {size: 15, anchor: "start", max: 370})
		const bar = (at, value, label, pen) => {
			const w = Math.max(5, full * value / most)
			s.rect(x + 16, at, w, 18, {fill: pen, pen})
			s.text(x + 26 + w, at + 14, label, {size: 14, anchor: "start", max: 110})
		}
		bar(90, factory, factoryLabel, "muted")
		bar(118, ours, oursLabel, "green")
	}
	panel(14, t.rate, 1, 5.14, "1 MS/s", "5.14 MS/s")
	panel(419, t.record, 1024, 4400, "1,024", "4,400")

	card(s, 14, 164, 397, 176, {pen: "green"})
	s.text(212, 192, t.added, {size: 17, max: 370})
	icon.scope(s, 32, 212)
	s.wire([[110, 238], [164, 238]], {pen: "green", dots: 1, seconds: 1.4})
	icon.laptop(s, 166, 214, 74, 46)
	s.text(264, 226, t.addedWhat, {size: 13, anchor: "start", max: 140, rows: 5, lh: 17})
	s.text(212, 324, t.alone, {size: 13, fill: "muted", max: 374})

	card(s, 419, 164, 397, 176, {pen: "amber"})
	s.text(618, 192, t.less, {size: 17, max: 370})
	s.text(437, 226, t.lessVolts, {size: 14, anchor: "start", max: 364, rows: 2, lh: 18})
	s.text(437, 272, t.lessTime, {size: 14, anchor: "start", max: 364, rows: 3, lh: 18})
}

// ------------------------------------------------------------------------------------------------- the two ways in

function connect(s, t) {
	card(s, 14, 16, 397, 232, {pen: "green"})
	s.badge(40, 44, 1, "green")
	s.text(62, 50, t.uart, {size: 16, anchor: "start", max: 340})
	icon.scope(s, 36, 82)
	s.wire([[114, 108], [168, 108]], {pen: "green", dots: 1, seconds: 1.4})
	card(s, 170, 84, 88, 48, {pen: "green"})
	s.text(214, 105, t.adapter, {size: 12, max: 82, rows: 2, lh: 16})
	s.wire([[258, 108], [316, 108]], {pen: "green", dots: 1, seconds: 1.4})
	icon.laptop(s, 318, 84, 72, 46)
	s.text(141, 96, "J5", {size: 13, fill: "green"})
	s.text(212, 168, t.uartWhat, {size: 13, max: 370, rows: 4, lh: 19})

	card(s, 419, 16, 397, 232, {pen: "blue"})
	s.badge(445, 44, 2, "blue")
	s.text(467, 50, t.usb, {size: 16, anchor: "start", max: 340})
	icon.scope(s, 460, 82)
	s.wire([[538, 108], [688, 108]], {pen: "blue", dots: 2, seconds: 1.8})
	icon.laptop(s, 690, 84, 72, 46)
	s.text(613, 96, "USB", {size: 13, fill: "blue"})
	s.text(617, 168, t.usbWhat, {size: 13, max: 370, rows: 4, lh: 19})

	card(s, 14, 262, 802, 76, {pen: "violet"})
	s.text(415, 290, t.then, {size: 15, max: 770, rows: 2, lh: 19})
	s.text(415, 320, "adhocscope gw device=COM4@921600", {size: 13, mono: true})
}

// ------------------------------------------------------------------------------------------------- what is inside

function inside(s, t) {
	const block = (x, y, w, h, title, what, pen = "ink") => {
		card(s, x, y, w, h, {pen})
		s.text(x + w / 2, y + 28, title, {size: 16, max: w - 16})
		s.text(x + w / 2, y + 52, what, {size: 12, fill: "muted", max: w - 18, rows: 6, lh: 16})
	}
	s.text(24, 74, "BNC", {size: 16, fill: "blue", anchor: "start"})
	s.wire([[62, 68], [96, 68]], {pen: "blue", dots: 1, back: false, seconds: 1})
	block(96, 20, 190, 150, t.front, t.frontWhat)
	s.wire([[286, 94], [330, 94]], {dots: 1, back: false, head: true, seconds: 1})
	block(330, 20, 210, 150, t.adc, t.adcWhat, "violet")
	s.wire([[540, 94], [584, 94]], {pen: "violet", dots: 1, back: false, head: true, seconds: 1})
	block(584, 20, 232, 150, t.cpu, t.cpuWhat, "violet")

	block(96, 222, 220, 134, t.screen, t.screenWhat, "green")
	block(346, 222, 220, 134, t.link, t.linkWhat, "blue")
	block(596, 222, 220, 134, t.gen, t.genWhat, "amber")
	s.wire([[610, 170], [206, 222]], {pen: "green", dots: 2, back: false, head: true, seconds: 2.6})
	s.wire([[650, 170], [456, 222]], {pen: "blue", dots: 2, seconds: 2.4})
	s.wire([[706, 170], [706, 222]], {pen: "amber", dots: 1, back: false, head: true, seconds: 1.2})
	s.text(415, 386, t.chip, {size: 13, fill: "muted", max: 790})
}

// ------------------------------------------------------------------------------------------------ build and install

function install(s, t) {
	const step = (x, y, number, title, what, pen) => {
		card(s, x, y, 390, 138, {pen})
		s.badge(x + 26, y + 30, number, pen)
		s.text(x + 50, y + 36, title, {size: 16, anchor: "start", max: 328})
		s.text(x + 20, y + 68, what, {size: 13, anchor: "start", max: 352, rows: 4, lh: 18})
	}
	step(14, 16, 1, t.build, t.buildWhat, "blue")
	step(426, 16, 2, t.open, t.openWhat, "red")
	step(426, 196, 3, t.write, t.writeWhat, "violet")
	step(14, 196, 4, t.use, t.useWhat, "green")
	s.wire([[404, 85], [426, 85]], {pen: "blue", dots: 0, back: false, head: true})
	s.wire([[621, 154], [621, 196]], {pen: "red", dots: 1, back: false, head: true, seconds: 1.4})
	s.wire([[426, 265], [404, 265]], {pen: "violet", dots: 0, back: false, head: true})
}

export const scenes = {
	"dso150-gain": {height: 356, draw: gain, dir: "DSO150/docs"},
	"dso150-connect": {height: 354, draw: connect, dir: "DSO150/docs"},
	"dso150-inside": {height: 402, draw: inside, dir: "DSO150/docs"},
	"dso150-install": {height: 350, draw: install, dir: "DSO150/docs"},
}

export const words = {
	"dso150-gain": {
		title: "DSO150: the factory firmware and this one",
		desc: "Fastest sampling 1 MS/s with the factory firmware (maker's data), 5.14 MS/s with this one (from its code). Samples in a capture 1,024 and 4,400. Added: a link to a computer and a phone. The factory firmware goes further in volts and in slow time bases.",
		factory: "factory (maker's data)", ours: "this firmware (its code)",
		rate: "Fastest sampling", record: "Samples in a capture, at most",
		added: "Added: a computer and a phone",
		addedWhat: "live picture, settings, stream and recording, through the viewer",
		alone: "Screen, keys and knob still work without a computer.",
		less: "The factory goes further",
		lessVolts: "20 V a division; here 5 V on the instrument, 10 V in the viewer.",
		lessTime: "Time bases to 500 s a division; here to 50 ms on the instrument, 500 ms in the viewer.",
	},
	"dso150-connect": {
		title: "DSO150: the two ways to connect",
		desc: "One: UART on header J5 through a USB serial adapter, at 921,600 baud, without a change to the board. Two: USB, after a change to the board. The viewer in Chrome or Edge opens the port itself, or the gateway passes it to a phone and other computers.",
		uart: "UART: the board as it is", adapter: "USB serial adapter",
		uartWhat: "J5: PA9, PA10 and ground, 921,600 baud.\nThe instrument as sold has this way.",
		usb: "USB: after a board change",
		usbWhat: "Wire PA11 and PA12 to a USB socket,\n1.5 kΩ from D+ (PA12) to 3.3 V.\nCopies by FNIRSI: UART only.",
		then: "The viewer in Chrome or Edge opens the port itself. For a phone or other computers, start the gateway:",
	},
	"dso150-inside": {
		title: "DSO150: the signal path and the parts",
		desc: "BNC, coupling switch and range selection, two 12-bit converters of the STM32F103C8, DMA into a 9 KB buffer. From there to the screen and keys, to UART or USB, and the square generator on the test lug.",
		front: "Analog input",
		frontWhat: "switch GND / DC / AC, ranges chosen by PA1..PA4, one input. Bandwidth 200 kHz (maker's data)",
		adc: "2 × 12-bit ADC",
		adcWhat: "both on PA0, in turns at the fastest rates. A trigger from the analog watchdog above 500 kS/s",
		cpu: "STM32F103C8",
		cpuWhat: "Cortex-M3, 72 MHz. DMA fills a 9 KB buffer; trigger, average, peak detect, stream",
		screen: "Screen and controls", screenWhat: "2.4 inch, 320 × 240, four keys, one knob",
		link: "Link to a computer", linkWhat: "UART on J5 (PA9, PA10), or USB (PA11, PA12) after a board change",
		gen: "Square generator", genWhat: "PA7 to the test lug,\n1 Hz to 1 MHz,\n3.3 V or 0.1 V",
		chip: "No FPGA: the processor's own converters do all of it. The logic line d0 is the same input through a threshold.",
	},
	"dso150-install": {
		title: "DSO150: from the source to a running instrument",
		desc: "Build the firmware, connect an ST-Link and remove read protection (this erases the factory firmware for good), write the file at 0x08000000, then open the viewer and calibrate the zero.",
		build: "Build",
		buildWhat: "Generate the code from the protocol, then\nmake -C firmware.\nResult: firmware/build/dso150.bin",
		open: "Open the chip: no way back",
		openWhat: "ST-Link on PA13, PA14, GND, 3.3 V.\nA read-protected chip must lose its protection,\nand that erases the factory firmware for good.",
		write: "Write",
		writeWhat: "st-flash --reset write\nfirmware/build/dso150.bin 0x08000000\nor the serial boot loader on J5 (BOOT0 = 1)",
		use: "Connect and calibrate",
		useWhat: "Open the viewer or the gateway at 921,600 baud.\nZero calibration: probe on its ground clip.",
	},
}
