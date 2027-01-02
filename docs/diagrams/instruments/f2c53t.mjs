// The pictures of the FNIRSI 2C53T, in FNIRSI-2C53T/docs.
import * as icon from "../icons.mjs"

const dir = "FNIRSI-2C53T/docs"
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
	return at
}

// ------------------------------------------------------------------------------------------------- what this adds

function adds(s, t) {
	const end = list(s, 14, 16, 390, 396, "green", (x, y) => icon.scope(s, x + 18, y + 22), t.instrument, t.base, t.onInstrument)
	s.text(48, end + 6, t.notYet, {size: 12, fill: "muted", anchor: "start", max: 344, rows: 3, lh: 16})
	list(s, 426, 16, 390, 396, "blue", (x, y) => icon.laptop(s, x + 28, y + 22, 60, 36), t.computer, t.scope, t.onComputer)
	card(s, 14, 426, 802, 50, {pen: "red"})
	s.text(415, 457, t.warn, {size: 14, fill: "red", max: 780})
}

// ---------------------------------------------------------------------------------------------------- the connection

function connect(s, t) {
	card(s, 282, 16, 266, 84, {pen: "ink"})
	icon.scope(s, 298, 32)
	s.text(462, 52, "FNIRSI 2C53T", {size: 16, max: 150})
	s.text(462, 78, t.cable, {size: 12, fill: "muted", max: 150})
	s.wire([[415, 100], [415, 146]], {pen: "ink", dots: 1, seconds: 1.2})
	card(s, 282, 146, 266, 50, {pen: "ink"})
	s.text(415, 177, t.port, {size: 15, max: 250})

	s.wire([[282, 171], [207, 171], [207, 232]], {pen: "green", dots: 2, seconds: 2})
	s.text(196, 156, t.fast, {size: 15, fill: "green", anchor: "end", max: 180})
	s.wire([[548, 171], [623, 171], [623, 232]], {pen: "amber", dots: 2, seconds: 2})
	s.text(634, 156, t.other, {size: 15, fill: "amber", anchor: "start", max: 182})

	card(s, 14, 232, 390, 152, {pen: "green"})
	s.text(209, 262, t.adhoc, {size: 16, max: 370})
	s.text(209, 292, t.adhocWhat, {size: 13, max: 366, rows: 2, lh: 18})
	s.text(209, 344, "adhocscope gw device=COM5@576000", {size: 12, mono: true})
	s.text(209, 370, t.adhocNote, {size: 12, fill: "muted", max: 370})

	card(s, 426, 232, 390, 152, {pen: "amber"})
	icon.terminal(s, 444, 248, 44, 32)
	s.text(640, 270, t.shell, {size: 16, max: 290})
	s.text(621, 316, t.shellWhat, {size: 13, max: 366, rows: 3, lh: 18})
}

// ------------------------------------------------------------------------------------------------------ what is inside

function inside(s, t) {
	const block = (x, y, w, h, title, what, pen = "ink") => {
		card(s, x, y, w, h, {pen})
		s.text(x + w / 2, y + 28, title, {size: 16, max: w - 14})
		s.text(x + w / 2, y + 52, what, {size: 12, fill: "muted", max: w - 16, rows: 8, lh: 16})
	}
	s.text(16, 68, "CH1", {size: 15, fill: "blue", anchor: "start"})
	s.text(16, 132, "CH2", {size: 15, fill: "amber", anchor: "start"})
	s.wire([[52, 63], [80, 63]], {pen: "blue", dots: 1, back: false, seconds: 1})
	s.wire([[52, 127], [80, 127]], {pen: "amber", dots: 1, back: false, seconds: 1})
	block(80, 20, 124, 160, t.front, t.frontWhat)
	block(234, 20, 124, 160, t.adc, t.adcWhat)
	block(388, 20, 146, 160, "FPGA", t.fpgaWhat, "violet")
	block(564, 20, 156, 160, t.cpu, t.cpuWhat, "green")
	for (const x of [204, 358, 534]) s.wire([[x, 100], [x + 30, 100]], {dots: 1, back: false, head: true, seconds: 1})

	const side = (y, title, what, pen) => {
		card(s, 746, y, 70, 60, {pen})
		s.text(781, y + 25, title, {size: 13, max: 64})
		s.text(781, y + 45, what, {size: 11, fill: "muted", max: 64})
		s.wire([[720, y + 30], [746, y + 30]], {pen, dots: 1, seconds: 1})
	}
	side(20, t.screen, "320×240", "ink")
	side(90, "USB", t.usbWhat, "blue")

	side(150, t.gen, "GEN", "amber")

	block(564, 228, 156, 96, t.meter, t.meterWhat, "blue")
	s.wire([[642, 228], [642, 180]], {pen: "blue", dots: 1, back: false, head: true, seconds: 1.2})
	s.wire([[530, 276], [564, 276]], {pen: "blue", dots: 1, back: false, head: true, seconds: 1})
	s.text(522, 281, t.meterIn, {size: 13, fill: "blue", anchor: "end"})

	s.text(80, 228, t.flash, {size: 12, fill: "muted", anchor: "start", max: 250, rows: 3, lh: 16})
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

	card(s, 14, 252, 390, 130, {pen: "violet"})
	s.text(209, 280, t.stuck, {size: 15, max: 370})
	s.text(209, 306, t.stuckWhat, {size: 13, max: 366, rows: 4, lh: 18})
	card(s, 426, 252, 390, 130, {pen: "violet"})
	s.text(621, 280, t.factory, {size: 15, max: 370})
	s.text(621, 306, t.factoryWhat, {size: 13, max: 366, rows: 4, lh: 18})
}

export const scenes = {
	"f2c53t-adds": {height: 492, draw: adds, dir},
	"f2c53t-connect": {height: 400, draw: connect, dir},
	"f2c53t-inside": {height: 340, draw: inside, dir},
	"f2c53t-install": {height: 398, draw: install, dir}
}

export const words = {
	"f2c53t-adds": {
		title: "What this firmware gives the FNIRSI 2C53T",
		desc: "On the instrument, from the base project OpenScope-2C53T: spectrum, waterfall and X-Y views, pass/fail masks, a meter with hold and relative, labelled keys, themes, settings that survive power off, and an optional own FPGA design. Math channels, protocol decoders, the Bode plot and screenshots do not work yet. On the computer, with AdHocScope over the USB cable: the record of both channels, settings and keys from the page, firmware updates, several browsers, a recorder and AI access. Our changes have not run on a real instrument.",
		instrument: "On the instrument",
		base: "the work of the base project, OpenScope-2C53T",
		onInstrument: [
			"Spectrum, waterfall and X-Y views of the signal",
			"Pass/fail masks that learn from good captures and stop on a bad one",
			"A meter with Hold and Relative; keys labelled on the screen",
			"Four themes, and settings that survive power off",
			"An optional, experimental FPGA design of its own: edge trigger, no pause, peak detect, averaging"
		],
		notYet: "Not working yet, says the base project: math channels, protocol decoders, the Bode plot, screenshots.",
		computer: "On your computer",
		scope: "AdHocScope, over the USB cable",
		onComputer: [
			"The record of both channels, 1,024 samples each, not a picture of the screen",
			"Inputs, time base, trigger, generator, meter and settings from the page",
			"The instrument's own keys, pressed from the page",
			"New firmware sent over the same cable",
			"Through the gateway: several browsers, other computers, a recorder and AI access"
		],
		warn: "Our changes have not run on a real 2C53T. Back up its factory calibration before you flash."
	},
	"f2c53t-connect": {
		title: "The ways to connect the FNIRSI 2C53T",
		desc: "One USB cable, and on the computer a serial port. Opened at 576000 baud it speaks the AdHoc protocol, to the viewer page or to the gateway, adhocscope gw device=COM5@576000. Opened at any other speed it is the text shell of the base firmware.",
		cable: "one USB cable",
		port: "a serial port on your computer",
		fast: "opened at 576000 baud",
		other: "at any other speed",
		adhoc: "AdHocScope",
		adhocWhat: "The viewer page with its USB button, which sets the speed by itself, or the gateway:",
		adhocNote: "the page was not tried with this instrument yet",
		shell: "Text shell",
		shellWhat: "The shell of the base firmware, for its own scripts, such as the one that sends a new firmware."
	},
	"f2c53t-inside": {
		title: "What is inside the FNIRSI 2C53T",
		desc: "CH1 and CH2 go through the input stage to the AD9288 converter and into a GW1N-2 FPGA, which the processor loads at every boot. The AT32F403A processor reads records of 1,024 samples, draws the screen, speaks over USB, plays the generator from its own digital-to-analog converter and reads the meter chip. A 16 MB flash holds pictures and firmware.",
		front: "Inputs",
		frontWhat: "5 mV to 10 V a division\n×1 or ×10 probe\nDC or AC",
		adc: "Converter",
		adcWhat: "AD9288\ntwo channels\n8 bits\nup to 125 MS/s",
		fpgaWhat: "GW1N-2\nloaded at every boot\ntrigger\nrecord of 1,024 samples",
		cpu: "Processor",
		cpuWhat: "AT32F403A\nCortex-M4F, 240 MHz\nscreen, views, AdHoc",
		screen: "Screen",
		usbWhat: "serial",
		meter: "Meter chip",
		meterWhat: "on a serial line",
		meterIn: "probes",
		gen: "Generator",
		flash: "A flash of 16 MB, W25Q128, holds the pictures of the interface and room for a new firmware."
	},
	"f2c53t-install": {
		title: "Build the firmware and put it on the FNIRSI 2C53T",
		desc: "First back up the factory calibration of your instrument. Build one of three firmware files. Disconnect USB, hold MENU and tap Power, connect USB: a drive called IAP appears. Copy firmware.bin to it. If the instrument does not start, leave USB connected, hold MENU and press the reset pin. To return to the factory firmware, copy the file of FNIRSI the same way.",
		back: "Back up the calibration",
		backWhat: "It is of your instrument alone, and cannot be made again.",
		build: "Build",
		buildWhat: "ARM GCC and make. Choose one of three builds.",
		boot: "Open the boot loader",
		bootWhat: "USB out. Hold MENU, tap Power, connect USB. A drive IAP appears.",
		copy: "Copy firmware.bin",
		copyWhat: "Onto the drive. On macOS and Linux with iap_flash.py, not the file manager.",
		stuck: "If it does not start",
		stuckWhat: "Leave USB connected. Hold MENU and press the reset button in the pinhole. Hold MENU some seconds more: the boot loader is back.",
		factory: "Back to the factory firmware",
		factoryWhat: "Steps 3 and 4 with the firmware file of FNIRSI. The factory boot loader stays where it is."
	}
}
