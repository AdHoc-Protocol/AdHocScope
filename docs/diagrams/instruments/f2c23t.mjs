// The pictures of the FNIRSI 2C23T, in FNIRSI-2C23T/docs.
import * as icon from "../icons.mjs"

const dir = "FNIRSI-2C23T/docs"
const card = (s, x, y, w, h, options = {}) => s.rect(x, y, w, h, {fill: "card", ...options})

/** A card of a list: a small drawing, a title with a line under it, and the points one under another. */
function list(s, x, y, w, h, pen, draw, title, from, items) {
	card(s, x, y, w, h, {pen})
	draw(x, y)
	s.text(x + 112, y + 42, title, {size: 17, anchor: "start", max: w - 124})
	s.text(x + 112, y + 65, from, {size: 12, fill: "muted", anchor: "start", max: w - 124, rows: 2, lh: 15})
	let at = y + 120
	for (const item of items) {
		s.spot(x + 20, at - 5, 3.5, pen)
		at = s.text(x + 34, at, item, {size: 13, anchor: "start", max: w - 46, rows: 3, lh: 17}) + 10
	}
}

// ------------------------------------------------------------------------------------------------- what this adds

function adds(s, t) {
	list(s, 14, 16, 390, 450, "green", (x, y) => icon.scope(s, x + 18, y + 22), t.instrument, t.base, t.onInstrument)
	list(s, 426, 16, 390, 450, "blue", (x, y) => icon.laptop(s, x + 28, y + 22, 60, 36), t.computer, t.scope, t.onComputer)
	card(s, 14, 480, 802, 74, {pen: "red"})
	s.text(415, 510, t.stays, {size: 15, max: 780})
	s.text(415, 536, t.neverRan, {size: 14, fill: "red", max: 780})
}

// ---------------------------------------------------------------------------------------------------- the connection

function connect(s, t) {
	card(s, 282, 16, 266, 84, {pen: "ink"})
	icon.scope(s, 298, 32)
	s.text(462, 52, "FNIRSI 2C23T", {size: 16, max: 150})
	s.text(462, 78, t.cable, {size: 12, fill: "muted", max: 150})

	s.wire([[282, 58], [139, 58], [139, 168]], {pen: "green", dots: 2, seconds: 2.6})
	s.wire([[415, 100], [415, 168]], {pen: "blue", dots: 1, seconds: 1.4})
	s.wire([[548, 58], [691, 58], [691, 168]], {pen: "amber", dots: 2, seconds: 2.6})

	const way = (x, number, pen, title, what, extra, mono) => {
		card(s, x, 168, 262, 176, {pen})
		s.badge(x + 24, 194, number, pen)
		s.text(x + 46, 200, title, {size: 16, anchor: "start", max: 204})
		s.text(x + 131, 232, what, {size: 13, max: 240, rows: 4, lh: 18})
		s.text(x + 131, 322, extra, mono ? {size: 11, mono: true} : {size: 12, fill: "muted", max: 240, rows: 2, lh: 15})
	}
	way(14, 1, "green", t.page, t.pageWhat, t.pageNote)
	way(284, 2, "blue", t.gateway, t.gatewayWhat, "adhocscope gw device=COM5", true)
	way(554, 3, "amber", t.drive, t.driveWhat, t.driveNote)
}

// ------------------------------------------------------------------------------------------------------ what is inside

function inside(s, t) {
	const block = (x, y, w, h, title, what, pen = "ink") => {
		card(s, x, y, w, h, {pen})
		s.text(x + w / 2, y + 28, title, {size: 16, max: w - 14})
		s.text(x + w / 2, y + 52, what, {size: 12, fill: "muted", max: w - 16, rows: 8, lh: 16})
	}
	s.text(16, 68, "CH1", {size: 15, fill: "blue", anchor: "start"})
	s.text(16, 142, "CH2", {size: 15, fill: "amber", anchor: "start"})
	s.wire([[52, 63], [86, 63]], {pen: "blue", dots: 1, back: false, seconds: 1})
	s.wire([[52, 137], [86, 137]], {pen: "amber", dots: 1, back: false, seconds: 1})
	block(86, 20, 140, 172, t.front, t.frontWhat)
	block(264, 20, 196, 172, t.fpga, t.fpgaWhat, "violet")
	block(498, 20, 196, 172, t.cpu, t.cpuWhat, "green")
	s.wire([[226, 100], [264, 100]], {dots: 1, back: false, head: true, seconds: 1})
	s.wire([[460, 100], [498, 100]], {dots: 1, back: false, head: true, seconds: 1})

	const side = (y, title, what, pen) => {
		card(s, 728, y, 88, 74, {pen})
		s.text(772, y + 26, title, {size: 14, max: 80})
		s.text(772, y + 46, what, {size: 11, fill: "muted", max: 78, rows: 2, lh: 14})
		s.wire([[694, y + 37], [728, y + 37]], {pen, dots: 1, seconds: 1})
	}
	side(20, t.screen, t.screenWhat, "ink")
	side(118, "USB", t.usbWhat, "blue")

	block(264, 236, 196, 110, t.gen, t.genWhat, "amber")
	s.wire([[362, 192], [362, 236]], {pen: "amber", dots: 1, back: false, head: true, seconds: 1.2})
	s.wire([[264, 292], [208, 292]], {pen: "amber", dots: 1, back: false, head: true, seconds: 1.2})
	s.text(198, 297, t.genOut, {size: 14, fill: "amber", anchor: "end"})

	block(498, 236, 196, 110, t.meter, t.meterWhat, "blue")
	s.wire([[596, 236], [596, 192]], {pen: "blue", dots: 1, back: false, head: true, seconds: 1.2})
	s.wire([[748, 292], [694, 292]], {pen: "blue", dots: 1, back: false, head: true, seconds: 1.2})
	s.text(756, 297, t.meterIn, {size: 13, fill: "blue", anchor: "start", max: 66})
}

// ------------------------------------------------------------------------------------------------ build and install

function install(s, t) {
	const step = (x, number, title, what, draw, pen) => {
		card(s, x, 16, 190, 220, {pen})
		s.badge(x + 24, 42, number, pen)
		draw(x + 68, 38)
		s.text(x + 95, 124, title, {size: 15, max: 176, rows: 2, lh: 18})
		s.text(x + 95, 164, what, {size: 12, fill: "muted", max: 174, rows: 5, lh: 16})
	}
	step(14, 1, t.back, t.backWhat, (x, y) => icon.file(s, x + 12, y + 2), "red")
	step(218, 2, t.build, t.buildWhat, (x, y) => icon.terminal(s, x + 4, y + 6, 52, 38), "ink")
	step(422, 3, t.boot, t.bootWhat, (x, y) => icon.scope(s, x - 6, y), "amber")
	step(626, 4, t.copy, t.copyWhat, (x, y) => {
		icon.file(s, x - 8, y + 4)
		s.arrow(x + 28, y + 26, x + 50, y + 26)
		s.rect(x + 54, y + 12, 22, 30, {fill: "soft"})
	}, "green")
	for (const x of [204, 408, 612]) s.wire([[x, 126], [x + 14, 126]], {pen: "ink", dots: 0, head: true, back: false, width: 1.8})

	card(s, 14, 252, 802, 112, {pen: "violet"})
	s.text(415, 280, t.which, {size: 16, max: 780})
	const row = (y, board, file) => {
		s.text(34, y, board, {size: 13, anchor: "start", max: 392})
		s.arrow(432, y - 5, 462, y - 5)
		s.text(474, y, file, {size: 11, mono: true, anchor: "start"})
	}
	row(314, t.older, "F2C23T-v2026.12.10-08008000.bin")
	row(344, t.hw4, "F2C23T-v2026.12.10-HW4.0-08007000.bin")
}

export const scenes = {
	"f2c23t-adds": {height: 570, draw: adds, dir},
	"f2c23t-connect": {height: 360, draw: connect, dir},
	"f2c23t-inside": {height: 364, draw: inside, dir},
	"f2c23t-install": {height: 380, draw: install, dir}
}

export const words = {
	"f2c23t-adds": {
		title: "What this firmware adds to the FNIRSI 2C23T",
		desc: "On the instrument, from the base project OpenScope-2C23T: more generator waveforms with sweep and frequency modulation, more measurements, a steadier trigger, math, X-Y, FFT and Bode plot, a multimeter screen with minimum, average and maximum, new screens, and on older boards a hardware trigger, 4,096 samples on one channel and peak detection. On the computer, with AdHocScope over the USB cable: the whole record of both channels, every setting and key from the page, files from the drive, firmware updates, several browsers, a recorder and AI access. The oscilloscope, generator and multimeter stay. This firmware has not run on a real instrument yet.",
		instrument: "On the instrument",
		base: "the work of the base project, OpenScope-2C23T",
		onInstrument: [
			"16 generator waveforms, one of them your own from a CSV file; sweep and frequency modulation",
			"Up to eight measurements a channel, over the record, the screen or between two cursors",
			"A steadier trigger, and a zoom into a held record",
			"Math of the two channels, X-Y, FFT and Bode plot",
			"A multimeter screen with a bar graph, minimum, average and maximum",
			"New screens and controls; pictures and captures saved to a USB drive",
			"Older boards only: a trigger in the FPGA, 4,096 samples on one channel, Peak Detect"
		],
		computer: "On your computer",
		scope: "AdHocScope, over the USB cable",
		onComputer: [
			"The whole record of both channels, not a picture of the screen",
			"Inputs, time base, trigger, generator, meter and system settings from the page",
			"The instrument's own keys, pressed from the page",
			"Captures and pictures taken off its drive over the same cable",
			"New firmware sent over the same cable",
			"Through the gateway: several browsers, other computers, a recorder and AI access"
		],
		stays: "The oscilloscope, the signal generator and the multimeter stay.",
		neverRan: "This firmware has not run on a real 2C23T yet."
	},
	"f2c23t-connect": {
		title: "The ways to connect the FNIRSI 2C23T",
		desc: "One USB cable, three uses. The viewer page in Chrome or Edge opens the instrument's serial port; this was not tried with this instrument yet. Or the gateway, adhocscope gw device=COM5, opens the port and serves several browsers, other computers, a recorder and AI. A USB drive, turned on in Settings, holds captures, pictures and firmware files.",
		cable: "one USB cable",
		page: "The page",
		pageWhat: "Chrome or Edge on this computer: press USB and pick the serial port of the instrument.",
		pageNote: "not tried with this instrument yet",
		gateway: "The gateway",
		gatewayWhat: "One program opens the port. Several browsers, other computers, a recorder and AI use it.",
		drive: "The USB drive",
		driveWhat: "Turned on in Settings of the instrument. Captures, pictures and firmware files.",
		driveNote: "off again after every switch-on"
	},
	"f2c23t-inside": {
		title: "What is inside the FNIRSI 2C23T",
		desc: "CH1 and CH2 go through the input stage to an FPGA, which samples at up to 50 million samples a second, 40 on HW4.0, into its own memory. The processor, an AT32F403A, reads the finished record, draws the screen and speaks over USB. The FPGA also plays the generator's waveform. The multimeter part sends its readings to the processor.",
		front: "Inputs",
		frontWhat: "20 mV to 10 V a division\n×1 or ×10 probe\nAC or DC\n1 MOhm",
		fpga: "FPGA",
		fpgaWhat: "AG1K; on HW4.0 GW1N-2\n8 bits, up to 50 MS/s\nup to 40 MS/s on HW4.0\nrecord of 2,048 samples a channel\ntrigger, on older boards",
		cpu: "Processor",
		cpuWhat: "AT32F403A, Cortex-M4F\nscreens, measurements, FFT, AdHoc\ntrigger in software on HW4.0",
		screen: "Screen",
		screenWhat: "320 × 240",
		usbWhat: "serial port, drive",
		gen: "Generator",
		genWhat: "a waveform of 2,048 samples\n1 Hz to 2 MHz\n0.1 to 3.3 V",
		genOut: "output",
		meter: "Multimeter",
		meterWhat: "voltage, current, resistance, capacitance, diode, continuity, temperature, live wire",
		meterIn: "probes"
	},
	"f2c23t-install": {
		title: "Build the firmware and put it on the FNIRSI 2C23T",
		desc: "First get the maker's factory firmware file for your board, the way back. Then build with ARM GCC and make. Switch the instrument off, hold MENU and press power, connect USB: a drive appears. Copy the .bin file to it, wait, restart. Boards that never ran stock firmware 2.1.0 take the file ending in 08008000; HW4.0 boards take the HW4.0 file ending in 08007000.",
		back: "Get the way back",
		backWhat: "The maker's factory firmware file for your board.",
		build: "Build",
		buildWhat: "ARM GCC and make, with the two FPGA images fetched first.",
		boot: "Open the boot loader",
		bootWhat: "Off. Hold MENU, press power, connect USB. A drive appears.",
		copy: "Copy the file",
		copyWhat: "Your .bin file on the drive. Wait, then restart.",
		which: "Which file is yours: the two are not interchangeable",
		older: "Never had stock firmware 2.1.0",
		hw4: "Came with stock firmware 2.1.0, or ran it (HW4.0)"
	}
}
