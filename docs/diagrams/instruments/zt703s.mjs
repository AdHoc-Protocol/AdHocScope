// The pictures of the ZOYI ZT703S and ZT706S: what is replaced, how to connect, what is inside, how to install.
import * as icon from "../icons.mjs"

/** A card: a box with a little of the paper behind it. */
const card = (s, x, y, w, h, options = {}) => s.rect(x, y, w, h, {fill: "card", ...options})

// ------------------------------------------------------------------------- what stays of the factory's, what is replaced

function changes(s, t) {
	const part = (x, y, w, title, what, pen) => {
		card(s, x, y, w, 96, {pen})
		s.text(x + w / 2, y + 30, title, {size: 15, max: w - 14})
		s.text(x + w / 2, y + 54, what, {size: 12, fill: "muted", max: w - 16, rows: 3, lh: 16})
	}
	s.text(24, 36, t.factory, {size: 17, anchor: "start", max: 400})
	part(14, 50, 220, t.boot, t.bootWhat, "amber")
	part(248, 50, 568, t.factoryApp, t.factoryAppWhat, "muted")

	s.text(24, 190, t.ours, {size: 17, anchor: "start", max: 400})
	part(14, 204, 220, t.boot, t.bootKept, "amber")
	part(248, 204, 180, t.recovery, t.recoveryWhat, "blue")
	part(442, 204, 374, t.app, t.appWhat, "green")

	// what stands behind the firmware: the computer
	s.wire([[629, 300], [629, 344]], {pen: "green", dots: 1, back: false, head: true, seconds: 1.2})
	card(s, 442, 344, 374, 92, {pen: "green"})
	s.text(629, 374, t.computer, {size: 15, max: 350})
	s.text(629, 398, t.computerWhat, {size: 12, fill: "muted", max: 350, rows: 2, lh: 16})

	card(s, 14, 344, 414, 92, {pen: "muted"})
	s.text(221, 374, t.back, {size: 15, max: 392})
	s.text(221, 398, t.backWhat, {size: 12, fill: "muted", max: 392, rows: 2, lh: 16})
}

// ----------------------------------------------------------------------------------------------- three ways to connect

function connect(s, t) {
	const way = (y, pen, title, what, draw) => {
		card(s, 14, y, 802, 132, {pen})
		s.text(30, y + 30, title, {size: 16, anchor: "start", max: 520})
		icon.scope(s, 34, y + 52, {pen: "ink"})
		draw(y + 78)
		s.text(548, y + 52, what, {size: 13, anchor: "start", max: 256, rows: 4, lh: 18})
	}
	way(16, "blue", t.page, t.pageWhat, y => {
		s.wire([[120, y], [396, y]], {pen: "blue", dots: 2, seconds: 2})
		s.text(258, y - 12, t.usb, {size: 13, max: 200})
		icon.laptop(s, 408, y - 30, 82, 50)
	})
	way(160, "green", t.gateway, t.gatewayWhat, y => {
		s.wire([[120, y], [262, y]], {pen: "green", dots: 2, seconds: 1.6})
		s.text(191, y - 12, t.usb, {size: 13, max: 136})
		icon.server(s, 268, y - 30)
		s.wire([[324, y], [396, y - 18]], {pen: "violet", dots: 1, back: false, head: true, seconds: 1.4})
		s.wire([[324, y], [396, y + 26]], {pen: "violet", dots: 1, back: false, head: true, seconds: 1.4})
		icon.laptop(s, 410, y - 36, 60, 36)
		icon.robot(s, 440, y + 30)
	})
	way(304, "violet", t.wifi, t.wifiWhat, y => {
		icon.waves(s, 118, y, {pen: "violet", side: 1})
		s.wire([[150, y], [262, y]], {pen: "violet", dots: 0, dashed: true})
		s.text(206, y - 12, t.air, {size: 13, max: 110})
		icon.server(s, 268, y - 30)
		s.wire([[324, y], [396, y]], {pen: "violet", dots: 1, back: false, head: true, seconds: 1.4})
		icon.laptop(s, 408, y - 30, 82, 50)
	})
}

// -------------------------------------------------------------------------------------------------------- what is inside

function inside(s, t) {
	const block = (x, y, w, h, title, what, pen = "ink") => {
		card(s, x, y, w, h, {pen})
		s.text(x + w / 2, y + 28, title, {size: 16, max: w - 16})
		s.text(x + w / 2, y + 52, what, {size: 12, fill: "muted", max: w - 18, rows: 6, lh: 16})
	}
	s.text(24, 62, "CH1", {size: 16, fill: "blue", anchor: "start"})
	s.text(24, 118, "CH2", {size: 16, fill: "amber", anchor: "start"})
	s.wire([[64, 56], [100, 56]], {pen: "blue", dots: 1, back: false, seconds: 1})
	s.wire([[64, 112], [100, 112]], {pen: "amber", dots: 1, back: false, seconds: 1})
	block(100, 20, 180, 132, t.front, t.frontWhat)
	block(320, 20, 180, 132, t.adc, t.adcWhat)
	block(540, 20, 276, 262, t.cpu, t.cpuWhat, "green")
	s.wire([[280, 86], [320, 86]], {dots: 1, back: false, head: true, seconds: 1})
	s.wire([[500, 86], [540, 86]], {dots: 1, back: false, head: true, seconds: 1})

	block(280, 178, 220, 104, t.generator, t.generatorWhat, "violet")
	s.wire([[540, 230], [500, 230]], {pen: "violet", dots: 1, back: false, head: true, seconds: 1})

	block(280, 310, 220, 86, t.meter, t.meterWhat, "amber")
	s.wire([[500, 344], [560, 282]], {pen: "amber", dots: 1, back: false, head: true, seconds: 1.2})

	s.text(110, 235, t.out, {size: 14, fill: "violet", max: 150})
	s.wire([[280, 230], [196, 230]], {pen: "violet", dots: 1, back: false, head: true, seconds: 1})
	s.text(110, 358, t.probes, {size: 14, fill: "amber", max: 150})
	s.wire([[196, 353], [280, 353]], {pen: "amber", dots: 1, back: false, head: true, seconds: 1})

	block(566, 320, 116, 86, t.usb, t.usbWhat, "green")
	s.wire([[624, 282], [624, 320]], {pen: "green", dots: 1, seconds: 1})

	block(696, 320, 120, 86, t.module, t.moduleWhat, "muted")
	s.wire([[756, 282], [756, 320]], {pen: "muted", dots: 0, dashed: true})
}

// --------------------------------------------------------------------------------------------------- the four steps

function install(s, t) {
	const step = (x, y, number, title, what, pen) => {
		card(s, x, y, 390, 136, {pen})
		s.badge(x + 26, y + 28, number, pen)
		s.text(x + 50, y + 34, title, {size: 16, anchor: "start", max: 328})
		s.text(x + 20, y + 64, what, {size: 13, anchor: "start", max: 356, rows: 4, lh: 18})
	}
	step(14, 16, 1, t.save, t.saveWhat, "amber")
	step(426, 16, 2, t.recovery, t.recoveryWhat, "blue")
	step(426, 178, 3, t.firmware, t.firmwareWhat, "green")
	step(14, 178, 4, t.connect, t.connectWhat, "violet")
	s.wire([[404, 84], [426, 84]], {pen: "amber", dots: 0, back: false, head: true})
	s.wire([[621, 152], [621, 178]], {pen: "blue", dots: 0, back: false, head: true})
	s.wire([[426, 246], [404, 246]], {pen: "green", dots: 0, back: false, head: true})
	card(s, 14, 334, 802, 74, {pen: "muted"})
	s.text(415, 362, t.running, {size: 14, max: 780})
	s.text(415, 388, t.back, {size: 14, max: 780})
}

export const scenes = {
	"zt703s-changes": {height: 452, draw: changes, dir: "ZT703S/docs"},
	"zt703s-connect": {height: 452, draw: connect, dir: "ZT703S/docs"},
	"zt703s-inside": {height: 422, draw: inside, dir: "ZT703S/docs"},
	"zt703s-install": {height: 424, draw: install, dir: "ZT703S/docs"},
}

export const words = {
	"zt703s-changes": {
		title: "What stays of the factory firmware of a ZT703S and what is replaced",
		desc: "The boot code and the calibration of the unit in the flash stay as they are. ZOYI's firmware is replaced by OpenOSC 0.24.8 with the AdHoc link, which is installed through the OpenOSC Recovery, a small second bootloader. With it the computer reaches the instrument over USB, and over Wi-Fi with a module. To return, the factory file is installed by the factory bootloader.",
		factory: "Factory",
		boot: "Boot code, calibration",
		bootWhat: "the first 128 KB of the flash",
		bootKept: "the same: nothing writes there",
		factoryApp: "ZOYI's firmware",
		factoryAppWhat: "scope, multimeter, generator",
		ours: "With this firmware",
		recovery: "OpenOSC Recovery",
		recoveryWhat: "a small second bootloader",
		app: "OpenOSC 0.24.8 with AdHoc",
		appWhat: "the scope, the meter and the generator of OpenOSC; SCPI is cut out",
		computer: "Your computer",
		computerWhat: "the viewer, the tool and an AI: over USB, or over Wi-Fi with a module you add",
		back: "The way back",
		backWhat: "the factory .ZTK file, installed by the factory bootloader",
	},
	"zt703s-connect": {
		title: "Three ways to connect a ZT703S",
		desc: "The page in Chrome or Edge opens the USB serial port of the instrument itself. The gateway opens that port and shares the instrument with pages and an AI. With a Wi-Fi module soldered into the case, the gateway connects over the network. None of the three was tried with a real instrument.",
		page: "USB cable, from the page",
		pageWhat: "Chrome or Edge: choose ZT703S in the list and press USB. Tried with the virtual instrument over TCP only",
		gateway: "USB cable, through the gateway",
		gatewayWhat: "adhocscope gw device=zt703s:COM4 , with your port. Tried with the virtual instrument only",
		wifi: "Wi-Fi, with a module that you solder in",
		wifiWhat: "adhocscope gw device=zt703s:<address>:5025 . Read in the code, never tried",
		usb: "USB serial",
		air: "Wi-Fi",
	},
	"zt703s-inside": {
		title: "What is inside a ZOYI ZT703S or ZT706S",
		desc: "Each input goes through its input stage to an 8-bit converter, and the microcontroller reads both converters itself, without an FPGA. It triggers, keeps the record, draws the screen and talks over USB. A separate chip is the multimeter. The signal generator is the converter of the microcontroller on the ZT703S and a separate module on the ZT706S. A Wi-Fi and BLE module can be added.",
		front: "Input stages",
		frontWhat: "DC or AC\n20 mV to 10 V a division",
		adc: "Two converters",
		adcWhat: "8 bits each\nboth can take CH1 in turn",
		cpu: "Microcontroller",
		cpuWhat: "STM32H7B0, 280 MHz\nreads the converters by DMA, triggers, keeps records of up to 512K points, draws the 320 × 240 screen, reads the keys, speaks AdHoc",
		meter: "Multimeter chip",
		meterWhat: "DTM0660, 25,000 counts",
		generator: "Generator",
		generatorWhat: "ZT703S: made by the microcontroller\nZT706S: a separate module",
		module: "Wi-Fi, BLE",
		moduleWhat: "optional: a board you add",
		usb: "USB-C",
		usbWhat: "computer and charging",
		out: "signal output",
		probes: "meter probes",
	},
	"zt703s-install": {
		title: "Four steps to install the firmware on a ZT703S",
		desc: "One: get the factory firmware file and copy the files from the disk of the instrument. Two: hold F1 while switching on and copy the OpenOSC Recovery into the firmware folder. Three: hold F2 while switching on, copy the firmware into /openosc/UPDATE/ and confirm. Four: connect the USB cable. If OpenOSC already runs, convert its settings first and start at step three. To return, copy the factory file into the firmware folder in USB mode.",
		save: "Save what you have",
		saveWhat: "the factory firmware file of your exact model, and the files on the instrument's disk",
		recovery: "Install the Recovery, once",
		recoveryWhat: "hold F1 and switch on; copy the OpenOSC Recovery .ZTK into the firmware folder of the drive",
		firmware: "Install the firmware",
		firmwareWhat: "hold F2 and switch on; copy the .OSC into /openosc/UPDATE/, eject, UPDATE FIRMWARE, confirm with F3",
		connect: "Connect",
		connectWhat: "plug in the cable and press USB on the page, or start the gateway",
		running: "OpenOSC runs already: convert its settings first, then start at step 3",
		back: "Back to the factory firmware: F1 and switch on, copy the factory .ZTK into the firmware folder",
	},
}
