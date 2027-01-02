// Voice in English. What is said for each command: the name on the left is not to be changed, the phrases are yours;
// the first one is written in the hints. Then check: node tester/client-web/check.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "English",
    locale: "en-US",
    commands: {
        identify: ["identify", "what is the part"], what: ["say again", "what was it"], stop: ["stop"],
        resistance: ["resistance"], capacitance: ["capacitance"], inductance: ["inductance"],
        pair12: ["probes one two", "probes 1 2"], pair13: ["probes one three", "probes 1 3"], pair23: ["probes two three", "probes 2 3"],
        repeat: ["repeat", "keep measuring"],
        counterOn: ["counter on"], counterOff: ["counter off"], frequency: ["frequency"],
        record: ["remember part", "record reference"], compare: ["compare"],
        help: ["help", "commands"],
        hintsOn: ["hints", "show hints", "tips"], hintsOff: ["hide hints", "close hints", "no hints"],
        quiet: ["quiet", "silence"], aloud: ["speak"], micOff: ["mic off", "microphone off"],
    },
    negations: ["not", "don t"],
    words: {
        open: "open circuit", noCoil: "no coil seen", none: "nothing found", below: "below", duty: "duty", gain: "gain",
        silent: "no signal", same: "same as the reference", differs: "differs from the reference", deviation: "off by",
    },
    decimal: ".", comma: ", ",
    units: {
        ohm: ["ohm", "ohms"], mohm: ["milliohm", "milliohms"], kohm: ["kiloohm", "kiloohms"], Mohm: ["megaohm", "megaohms"],
        pF: ["picofarad", "picofarads"], nF: ["nanofarad", "nanofarads"], uF: ["microfarad", "microfarads"], mF: ["millifarad", "millifarads"], F: ["farad", "farads"],
        nH: ["nanohenry", "nanohenries"], uH: ["microhenry", "microhenries"], mH: ["millihenry", "millihenries"], H: ["henry", "henries"],
        V: ["volt", "volts"], mV: ["millivolt", "millivolts"], pA: ["picoamp", "picoamps"], nA: ["nanoamp", "nanoamps"], uA: ["microamp", "microamps"],
        mA: ["milliamp", "milliamps"], A: ["amp", "amps"], Hz: ["hertz"], kHz: ["kilohertz"], MHz: ["megahertz"], percent: ["percent"],
    },
} satisfies VoicePack;
