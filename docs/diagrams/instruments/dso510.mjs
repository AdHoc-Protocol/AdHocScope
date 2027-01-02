// The pictures of DSO-510/README.md.
import * as icon from "../icons.mjs"

const card = (s, x, y, w, h, options = {}) => s.rect(x, y, w, h, {fill: "card", ...options})

/** The instrument in the hand, from (x, y), 70 by 96: the socket on top, the screen, the keys. */
function handheld(s, x, y, pen = "ink") {
	s.rect(x + 27, y - 9, 16, 9, {pen, fill: "soft"})
	s.rect(x, y, 70, 96, {pen, fill: "soft"})
	s.rect(x + 7, y + 8, 56, 42, {pen, fill: "night", width: 1.1})
	s.curve([[x + 11, y + 29], [x + 20, y + 17], [x + 29, y + 29], [x + 38, y + 42], [x + 47, y + 29], [x + 56, y + 17]], {pen: "amber", width: 1.6, wobble: .2})
	for (let row = 0; row < 2; row++) for (let i = 0; i < 3; i++) s.ellipse(x + 17 + i * 18, y + 64 + row * 18, 5, 5, {pen, width: 1.4})
}

// ------------------------------------------------------------------------------------------- what the computer gets

function beforeAfter(s, t) {
	const row = (y, pen, title, link, what, both) => {
		card(s, 14, y, 802, 168, {pen})
		s.text(32, y + 30, title, {size: 18, anchor: "start", max: 250})
		handheld(s, 44, y + 56)
		if (both) s.wire([[122, y + 102], [306, y + 102]], {pen: "green", dots: 3, seconds: 1.8})
		else s.wire([[122, y + 102], [306, y + 102]], {pen: "muted", dots: 1, back: false, head: true, seconds: 3})
		s.text(214, y + 90, link, {size: 14, fill: both ? "green" : "muted", max: 170})
		icon.laptop(s, 328, y + 70, 84, 52)
		s.text(460, y + 46, what, {size: 14, anchor: "start", max: 340, rows: 6, lh: 20})
	}
	row(16, "muted", t.factory, t.factoryLink, t.factoryWhat, false)
	row(198, "green", t.ours, t.oursLink, t.oursWhat, true)
}

// ------------------------------------------------------------------------------------------- inside

function inside(s, t) {
	const block = (x, y, w, h, title, what, pen = "ink", dash) => {
		card(s, x, y, w, h, {pen, dash})
		const after = s.text(x + w / 2, y + 26, title, {size: 15, max: w - 14, rows: 2, lh: 19})
		s.text(x + w / 2, after + 5, what, {size: 12, fill: "muted", max: w - 14, rows: 6, lh: 16})
	}
	s.text(20, 90, "CH1", {size: 16, fill: "amber", anchor: "start"})
	s.wire([[58, 84], [86, 84]], {pen: "amber", dots: 1, back: false, head: true, seconds: 1})
	block(86, 20, 190, 132, t.front, t.frontWhat)
	block(306, 20, 150, 132, t.adc, t.adcWhat)
	block(486, 20, 330, 132, t.mcu, t.mcuWhat, "violet")
	s.wire([[276, 84], [306, 84]], {dots: 1, back: false, head: true, seconds: 1})
	s.wire([[456, 84], [486, 84]], {dots: 1, back: false, head: true, seconds: 1})

	// the bus under the microcontroller and what hangs on it
	const places = [14, 177, 340, 503, 666], w = 150
	s.line(places[0] + w / 2, 190, places[4] + w / 2, 190, {pen: "violet"})
	s.wire([[651, 152], [651, 190]], {pen: "violet", dots: 0, back: false})
	const down = (i, pen, both, dashed) => s.wire([[places[i] + w / 2, 190], [places[i] + w / 2, 224]], {pen, dots: dashed ? 0 : 1, dashed, back: both, head: !both && !dashed, seconds: 1.4})
	down(0, "green", false)
	down(1, "violet", false)
	down(2, "violet", true)
	down(3, "blue", true)
	down(4, "muted", true, true)
	block(places[0], 224, w, 126, t.gen, t.genWhat, "green")
	block(places[1], 224, w, 126, t.screen, t.screenWhat)
	block(places[2], 224, w, 126, t.flash, t.flashWhat)
	block(places[3], 224, w, 126, t.usb, t.usbWhat, "blue")
	block(places[4], 224, w, 126, t.net, t.netWhat, "muted", "6 6")
}

// ------------------------------------------------------------------------------------------- installing

function install(s, t) {
	const step = (i, title, what, pen) => {
		const x = 14 + i * 206
		card(s, x, 16, 184, 158, {pen})
		s.badge(x + 26, 44, i + 1, pen)
		s.text(x + 48, 50, title, {size: 15, anchor: "start", max: 128})
		s.text(x + 92, 88, what, {size: 13, max: 166, rows: 4, lh: 18})
		if (i < 3) s.wire([[x + 184, 95], [x + 206, 95]], {pen, dots: 0, back: false, head: true})
	}
	step(0, t.off, t.offWhat, "blue")
	step(1, t.mode, t.modeWhat, "violet")
	step(2, t.cable, t.cableWhat, "violet")
	step(3, t.copy, t.copyWhat, "green")
	card(s, 14, 194, 802, 74, {pen: "green", dash: "6 6"})
	s.text(415, 222, t.later, {size: 16, max: 770})
	s.text(415, 248, t.laterWhat, {size: 13, fill: "muted", max: 770})
}

export const scenes = {
	"dso510-before-after": {height: 382, draw: beforeAfter, dir: "DSO-510/docs"},
	"dso510-inside": {height: 366, draw: inside, dir: "DSO-510/docs"},
	"dso510-install": {height: 284, draw: install, dir: "DSO-510/docs"},
}

export const words = {
	"dso510-before-after": {
		title: "What a computer gets from the DSO-510: factory firmware and this firmware",
		desc: "With the factory firmware the USB cable shows a computer one thing, a drive with saved files: pictures of the screen, and waveform files of 301 pairs of lowest and highest value. With this firmware the cable is a link both ways: live captures, a stream without gaps, every setting and the keys, the generator and new firmware go over it, and the drive appears only when you switch it on.",
		factory: "Factory firmware",
		factoryLink: "USB: a drive",
		factoryWhat: "Saved files to copy:\npictures of the screen, and\nwaveform files of 301 pairs of\nlowest and highest value.\nNo settings, no live data.",
		ours: "This firmware",
		oursLink: "USB: both ways",
		oursWhat: "Live captures of 4,800 samples,\na stream without gaps,\nevery setting and the keys,\nthe generator, new firmware.\nSaved captures are data: raw codes\nwith their scale. Drive on request.",
	},
	"dso510-inside": {
		title: "What is inside the FNIRSI DSO-510",
		desc: "The input CH1 goes through its input stage, with DC or AC coupling, ten ranges and an offset, to an external 8-bit converter, and from there to the microcontroller, an AT32F403A at 240 MHz, where timers and DMA take up to 48 million samples a second and the firmware triggers, measures and smooths them. The microcontroller drives the signal generator, the screen and keys, an 8 MB flash chip and the USB link to the computer. A W5500 network module can be soldered on; it was not tried.",
		front: "Input stage",
		frontWhat: "DC or AC\n10 mV to 10 V a division,\nten ranges\noffset",
		adc: "Converter",
		adcWhat: "3PA1030\n8 bits\nup to 48 million\nsamples a second",
		mcu: "AT32F403A, 240 MHz",
		mcuWhat: "Four timers and DMA streams take the samples at 48 MS/s. The firmware triggers, measures (12 values), smooths, and makes the logic line D0 from the same samples.",
		gen: "Generator output",
		genWhat: "from the DAC\n1 Hz to 50 kHz\n0.1 to 3.0 Vpp\nwith the scope running",
		screen: "Screen and keys",
		screenWhat: "320 × 240\n2.8 inch",
		flash: "Flash, 8 MB",
		flashWhat: "5 MB: the drive of the instrument\nthe rest: the factory's own volume, not written",
		usb: "USB",
		usbWhat: "a serial port with every setting and all the data, and the drive",
		net: "Network module",
		netWhat: "W5500, you solder it\nnot tried on hardware",
	},
	"dso510-install": {
		title: "How to put the firmware on the DSO-510",
		desc: "First switch the instrument off. Second, press the wheel down, hold it and press Power: the update mode. Third, connect the USB cable: a drive named DSO-510 appears. Fourth, copy the firmware file to that drive: the instrument writes it and starts it. Later versions can also go over the USB link from the page, without any key.",
		off: "Switch off",
		offWhat: "The bootloader of the maker stays as it is.",
		mode: "Update mode",
		modeWhat: "Press the wheel down and hold it, then press Power.",
		cable: "Cable in",
		cableWhat: "A drive with the name DSO-510 appears.",
		copy: "Copy",
		copyWhat: "APP_DSO-510_app.bin to that drive. The instrument writes it and starts.",
		later: "A newer version later: from the page, over the USB link",
		laterWhat: "On the Firmware card, choose the file and hold the update button. No key of the instrument is needed.",
	},
}
