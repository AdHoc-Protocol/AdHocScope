// The pictures of the FNIRSI 1013D: what the tablet becomes, what is inside, where each piece of software lives and the
// steps of the install. Drawn by ../draw.mjs into FNIRSI-1013D/docs.
import * as icon from "../icons.mjs"

const card = (s, x, y, w, h, options = {}) => s.rect(x, y, w, h, {fill: "card", ...options})

/** A wire with right angles: one straight wire for each part, so that the corners stay square. */
function square(s, points, {head = false, dots = 1, ...options}) {
	for (let i = 1; i < points.length; i++)
		s.wire([points[i - 1], points[i]], {...options, back: false, dots, head: head && i === points.length - 1})
}

/** The tablet from (x, y), 150 by 96: its screen with two signals, its knobless right edge, the post of the generator. */
function tablet(s, x, y) {
	s.rect(x, y, 150, 96, {fill: "soft"})
	s.rect(x + 10, y + 9, 130, 78, {fill: "night", width: 1.1})
	s.curve([[x + 18, y + 40], [x + 32, y + 40], [x + 34, y + 20], [x + 58, y + 20], [x + 60, y + 40], [x + 84, y + 40],
		[x + 86, y + 20], [x + 110, y + 20], [x + 112, y + 40], [x + 132, y + 40]], {pen: "amber", width: 1.8, wobble: .2})
	const sine = []
	for (let i = 0; i <= 16; i++) sine.push([x + 18 + i * 7.1, y + 64 + Math.sin(i * Math.PI / 4) * 12])
	s.curve(sine, {pen: "blue", width: 1.8, wobble: .2})
}

// ------------------------------------------------------------------------------------------- what the tablet becomes

function gain(s, t) {
	card(s, 14, 16, 372, 430, {pen: "blue"})
	s.text(200, 48, t.alone, {size: 18, max: 350})
	s.text(200, 70, t.aloneFrom, {size: 13, fill: "muted", max: 350})
	tablet(s, 125, 86)
	t.list.forEach((line, i) => {
		s.spot(44, 208 + i * 34, 4, "blue")
		s.text(58, 213 + i * 34, line, {size: 14, anchor: "start", max: 316})
	})

	card(s, 444, 16, 372, 430, {pen: "green"})
	s.text(630, 48, t.through, {size: 18, max: 350})
	s.text(630, 70, t.throughFrom, {size: 13, fill: "muted", max: 350})
	s.wire([[386, 134], [444, 134]], {pen: "green", dots: 1, seconds: 1.4})
	s.text(415, 122, "USB", {size: 13, fill: "green"})

	icon.laptop(s, 484, 96, 96, 58)
	icon.server(s, 517, 104, 30, 36)
	s.text(532, 186, t.host, {size: 13, max: 150, rows: 2, lh: 17})
	const out = (y, draw, title, what) => {
		s.wire([[590, 128], [612, 128], [612, y], [640, y]], {pen: "violet", dots: 1, seconds: 2, back: false})
		draw(668, y)
		s.text(704, y - 2, title, {size: 14, anchor: "start", max: 104})
		s.text(704, y + 16, what, {size: 12, fill: "muted", anchor: "start", max: 104})
	}
	out(108, (x, y) => icon.laptop(s, x - 20, y - 16, 40, 26), t.pages, t.pagesWhat)
	out(168, (x, y) => icon.robot(s, x, y + 4), t.ai, t.aiWhat)
	out(228, (x, y) => icon.drum(s, x, y), t.records, t.recordsWhat)

	t.more.forEach((line, i) => {
		s.spot(474, 276 + i * 34, 4, "green")
		s.text(488, 281 + i * 34, line, {size: 14, anchor: "start", max: 320})
	})
	s.text(630, 420, t.dark, {size: 13, fill: "amber", max: 350})
}

// ------------------------------------------------------------------------------------------------- what is inside

function inside(s, t) {
	const block = (x, y, w, h, title, what, pen = "ink") => {
		card(s, x, y, w, h, {pen})
		s.text(x + w / 2, y + 28, title, {size: 16, max: w - 16})
		s.text(x + w / 2, y + 52, what, {size: 12, fill: "muted", max: w - 18, rows: 6, lh: 16})
	}
	s.text(24, 62, "CH1", {size: 16, fill: "blue", anchor: "start"})
	s.text(24, 134, "CH2", {size: 16, fill: "amber", anchor: "start"})
	s.wire([[62, 56], [96, 56]], {pen: "blue", dots: 1, back: false, seconds: 1})
	s.wire([[62, 128], [96, 128]], {pen: "amber", dots: 1, back: false, seconds: 1})
	block(96, 20, 176, 148, t.front, t.frontWhat)
	block(312, 20, 206, 148, t.adc, t.adcWhat)
	block(558, 20, 258, 148, t.fpga, t.fpgaWhat, "violet")
	s.wire([[272, 94], [312, 94]], {dots: 1, back: false, head: true, seconds: 1})
	s.wire([[518, 94], [558, 94]], {dots: 1, back: false, head: true, seconds: 1})

	block(14, 220, 190, 114, t.post, t.postWhat, "amber")
	block(236, 220, 190, 114, t.bits, t.bitsWhat, "red")
	block(558, 220, 258, 114, t.cpu, t.cpuWhat, "green")
	square(s, [[588, 168], [588, 194], [109, 194], [109, 220]], {pen: "amber", seconds: 2})
	square(s, [[426, 260], [536, 260], [536, 146], [558, 146]], {pen: "red", head: true, seconds: 1.4})
	s.wire([[687, 168], [687, 220]], {pen: "violet", dots: 1, seconds: 1.4})

	const link = (x, w, title, what, from) => {
		card(s, x, 374, w, 64, {pen: "green"})
		s.text(x + w / 2, 400, title, {size: 16, max: w - 12})
		s.text(x + w / 2, 422, what, {size: 12, fill: "muted", max: w - 12})
		s.wire([[from, 334], [from, 374]], {pen: "green", dots: 1, seconds: 1})
	}
	link(548, 72, t.sd, t.sdWhat, 590)
	link(628, 118, t.screen, t.screenWhat, 687)
	link(754, 62, "USB", t.usbWhat, 785)
}

// ------------------------------------------------------------------------------- where each piece of software lives

function places(s, t) {
	const place = (x, title, what, verdict, pen) => {
		card(s, x, 16, 258, 176, {pen})
		s.text(x + 129, 46, title, {size: 16, max: 240})
		s.text(x + 129, 78, what, {size: 13, max: 234, rows: 3, lh: 18})
		s.text(x + 129, 146, verdict, {size: 14, fill: pen, max: 234, rows: 2, lh: 19})
	}
	place(14, t.scope, t.scopeWhat, t.scopeVerdict, "green")
	place(286, t.fpga, t.fpgaWhat, t.fpgaVerdict, "red")
	place(558, t.sd, t.sdWhat, t.sdVerdict, "amber")

	card(s, 14, 208, 802, 150, {pen: "amber"})
	s.text(415, 236, t.map, {size: 15, max: 780})
	const part = (x, w, sector, name, pen) => {
		s.rect(x, 254, w, 58, {pen, fill: pen === "muted" ? "soft" : "paper"})
		s.text(x + w / 2, 278, name, {size: 13, max: w - 8, rows: 2, lh: 16})
		s.text(x + w / 2, 332, sector, {size: 11, mono: true})
	}
	part(30, 92, "0", t.table, "muted")
	part(130, 104, "16..79", t.loader, "blue")
	part(242, 104, "80..707", t.updater, "blue")
	part(354, 140, "708..710", t.calibration, "red")
	part(502, 136, "750..", t.firmware, "green")
	part(646, 154, "16384..", t.fat, "muted")
	s.text(415, 350, t.never, {size: 13, fill: "red", max: 780})
}

// ------------------------------------------------------------------------------------------------ the install steps

function install(s, t) {
	const step = (x, y, w, number, title, what, pen) => {
		card(s, x, y, w, 128, {pen})
		s.rect(x + 10, y + 10, 36, 24, {pen, fill: "soft"})
		s.text(x + 28, y + 27, number, {size: 14, mono: true})
		s.text(x + 54, y + 28, title, {size: 14, anchor: "start", max: w - 60})
		s.text(x + w / 2, y + 60, what, {size: 12, max: w - 18, rows: 4, lh: 17})
	}
	const next = (x1, y1, x2, y2) => s.wire([[x1, y1], [x2, y2]], {pen: "blue", dots: 0, back: false, head: true})

	s.text(22, 30, t.computer, {size: 16, fill: "blue", anchor: "start", max: 780})
	step(14, 42, 252, "1", t.s1, t.s1What, "blue")
	step(289, 42, 252, "2", t.s2, t.s2What, "blue")
	step(564, 42, 252, "3", t.s3, t.s3What, "blue")
	next(266, 106, 289, 106)
	next(541, 106, 564, 106)

	s.text(22, 208, t.instrument, {size: 16, fill: "amber", anchor: "start", max: 780})
	step(14, 220, 186, "4.1", t.s41, t.s41What, "red")
	step(224, 220, 186, "4.2", t.s42, t.s42What, "amber")
	step(434, 220, 186, "4.3", t.s43, t.s43What, "red")
	step(644, 220, 172, "4.4", t.s44, t.s44What, "red")
	next(200, 284, 224, 284)
	next(410, 284, 434, 284)
	next(620, 284, 644, 284)
	square(s, [[730, 348], [730, 362], [140, 362], [140, 376]], {pen: "blue", head: true, dots: 0})

	step(14, 376, 252, "4.5", t.s45, t.s45What, "red")
	step(289, 376, 252, "4.6", t.s46, t.s46What, "amber")
	step(564, 376, 252, "4.7", t.s47, t.s47What, "green")
	next(266, 440, 289, 440)
	next(541, 440, 564, 440)

	card(s, 14, 524, 802, 72, {pen: "green"})
	s.text(415, 552, t.back, {size: 15, max: 780})
	s.text(415, 578, t.backWhat, {size: 13, fill: "muted", max: 780})
}

export const scenes = {
	"f1013d-gain": {height: 462, draw: gain, dir: "FNIRSI-1013D/docs"},
	"f1013d-inside": {height: 456, draw: inside, dir: "FNIRSI-1013D/docs"},
	"f1013d-places": {height: 374, draw: places, dir: "FNIRSI-1013D/docs"},
	"f1013d-install": {height: 612, draw: install, dir: "FNIRSI-1013D/docs"},
}

export const words = {
	"f1013d-gain": {
		title: "What the FNIRSI 1013D becomes with this firmware",
		desc: "On the tablet itself, from the base project: up to 16,382 samples a capture, filters and peak detect, spectrum and waterfall, frequency response, a square wave generator, averaging and a hardware counter. Through its USB cable, added by this project: pages of the viewer, an AI and a recorder, through a gateway on the computer; segments and a stream without gaps, the files of its card, and a new firmware. The screen of the tablet goes dark while a program works with it, and a touch brings it back. It never ran on a real instrument.",
		alone: "On the tablet",
		aloneFrom: "screen and menus, from the base project",
		list: ["up to 16,382 samples a capture", "filters in the FPGA, peak detect", "spectrum, waterfall, density views",
			"frequency response (Bode)", "square wave generator, to 25 MHz", "averaging, hardware counter", "calibration and diagnostics screens"],
		through: "Through its USB cable",
		throughFrom: "added by this project",
		host: "computer with the gateway",
		pages: "pages",
		pagesWhat: "phone too",
		ai: "an AI",
		aiWhat: "same signals",
		records: "recorder",
		recordsWhat: ".adh files",
		more: ["or the page alone, by USB, no gateway", "segments, averages, stream without gaps", "files and picture of its card and screen", "a new firmware over the cable"],
		dark: "The tablet's screen goes dark meanwhile; a touch wakes it",
	},
	"f1013d-inside": {
		title: "What is inside the FNIRSI 1013D",
		desc: "Each of the two inputs goes through its input stage to an AD9288 converter, whose two cores in turn give 200 million samples a second. The Anlogic AL3A10 FPGA filters, triggers, records, counts and makes the square wave. Its configuration, the bitstream 0x153F, lives in a flash of its own. The Allwinner F1C100s processor runs this firmware from the micro SD card, draws the 800 by 480 touch screen and talks over USB as a serial port. The calibration post on the side is the output of the generator or the external trigger input.",
		front: "Input",
		frontWhat: "DC or AC\n50 mV to 5 V\na division, probe x1\n8 divisions",
		adc: "Converter AD9288",
		adcWhat: "one for each channel\ntwo cores in turn\n200 MS/s, 8 bits",
		fpga: "FPGA Anlogic AL3A10",
		fpgaWhat: "filters, peak detect\ntrigger\nup to 16,382 samples a channel\nfrequency counter\nsquare wave",
		post: "Calibration post",
		postWhat: "square wave out,\nor EXT trigger in\n(one pin: one of them)",
		bits: "Flash of the FPGA",
		bitsWhat: "8 pins, 25Q80\nbitstream 0x153F:\nyou write it",
		cpu: "Processor F1C100s",
		cpuWhat: "ARM926EJ-S, 600 MHz\n32 MB of RAM\nruns this firmware",
		sd: "SD card",
		sdWhat: "firmware",
		screen: "7 inch",
		screenWhat: "800 x 480, touch",
		usbWhat: "serial",
	},
	"f1013d-places": {
		title: "Where each piece of software lives, and what the install writes",
		desc: "The factory firmware stays in the flash of the processor and is never written. The bitstream of the FPGA lives in a flash chip of its own: it is replaced by 0x153F, so the factory one must be backed up two times first. This firmware lives on a micro SD card: the partition table at sector 0, the boot loader at sectors 16 to 79, the updater at 80 to 707, calibration and settings at 708 to 710, the firmware from sector 750 and the FAT32 partition from sector 16384. Writing a whole SD package erases calibration and settings.",
		scope: "Flash of the processor",
		scopeWhat: "the factory firmware, which the boot menu starts as FNIRSI",
		scopeVerdict: "never written",
		fpga: "Flash of the FPGA",
		fpgaWhat: "the bitstream: 1,048,576 bytes, written with an SPI programmer",
		fpgaVerdict: "replaced: back it up two times first",
		sd: "micro SD card",
		sdWhat: "boot loader, updater, calibration, settings and this firmware",
		sdVerdict: "a spare card: keep the original one",
		map: "The micro SD card, in 512-byte sectors (not to scale)",
		table: "partition table",
		loader: "boot loader",
		updater: "updater",
		calibration: "calibration, settings",
		firmware: "this firmware",
		fat: "FAT32, from 8 MiB",
		never: "Never write a whole SD package with dd: it erases calibration and settings.",
	},
	"f1013d-install": {
		title: "Build and install, step by step",
		desc: "On the computer: 1 get the sources, 2 install the tools, 3 build; the tests and a virtual instrument need no tablet. On the instrument: 4.1 check that the FPGA is an Anlogic AL3A10, stop otherwise; 4.2 save an image of the whole SD card; 4.3 solder the header and read the factory bitstream two times; 4.4 write bitstream 0x153F and verify it, and if a step fails do not switch off; 4.5 prepare a spare card, which is erased; 4.6 write the boot loader and your firmware; 4.7 first start and calibration. Way back to the factory firmware: write the FPGA backup first, then remove the card or choose FNIRSI in the boot menu.",
		computer: "On your computer, no tablet needed",
		s1: "Get the sources",
		s1What: "Clone with Git, go into the folder FNIRSI-1013D.",
		s2: "Install the tools",
		s2What: "Arm toolchain, Node.js, a C compiler, AdHocAgent with .NET 10.",
		s3: "Build",
		s3What: "Generate the protocol code, then the firmware. Tests and a virtual instrument run here.",
		instrument: "On the instrument: red steps can ruin a board or lose data",
		s41: "Your board",
		s41What: "The FPGA must be the Anlogic AL3A10. Any other: do not flash.",
		s42: "Save the card",
		s42What: "An image of the whole card: calibration is outside the files.",
		s43: "Save FPGA",
		s43What: "Header, 3.3 V programmer, no VCC wire. Read twice, keep two copies.",
		s44: "Bitstream",
		s44What: "Check the SHA-256, write 0x153F, verify. Failed? Do not switch off.",
		s45: "A spare card",
		s45What: "Partition from 8 MiB. This erases the disk you choose: check it twice.",
		s46: "Write the card",
		s46What: "Boot loader and your fnirsi_1013d.bin, with the script of the base project.",
		s47: "First start",
		s47What: "Choose PECO or wait. Warm up 5 minutes, then calibrate.",
		back: "Back to the factory firmware, at any time",
		backWhat: "First write your FPGA backup back. Then remove the card, or choose FNIRSI in the boot menu.",
	},
}
