// Voice in Deutsch. The names on the left are not to be changed. Then check: node tester/client-web/check.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "Deutsch",
    locale: "de-DE",
    commands: {
        identify: ["erkennen", "bauteil erkennen"], what: ["noch einmal"], stop: ["stopp", "anhalten"],
        resistance: ["widerstand messen"], capacitance: ["kapazität messen"], inductance: ["induktivität messen"],
        pair12: ["pins eins zwei", "pins 1 2"], pair13: ["pins eins drei", "pins 1 3"], pair23: ["pins zwei drei", "pins 2 3"],
        repeat: ["wiederholt messen", "dauermessung"],
        counterOn: ["zähler ein"], counterOff: ["zähler aus"], frequency: ["frequenz"],
        record: ["referenz speichern", "bauteil merken"], compare: ["vergleichen"],
        help: ["hilfe", "befehle"],
        hintsOn: ["hinweise", "hinweise zeigen", "tipps"], hintsOff: ["hinweise ausblenden", "hinweise schließen", "keine hinweise"],
        quiet: ["leise", "ruhe"], aloud: ["sprich"], micOff: ["mikrofon aus"],
    },
    negations: ["nicht"],
    words: {
        open: "offen", noCoil: "keine Spule", none: "nichts gefunden", below: "unter", duty: "Tastgrad", gain: "Verstärkung",
        silent: "kein Signal", same: "wie die Referenz", differs: "anders als die Referenz", deviation: "Abweichung",
    },
    decimal: ",", comma: ", ",
    units: {
        ohm: ["Ohm"], mohm: ["Milliohm"], kohm: ["Kiloohm"], Mohm: ["Megaohm"], pF: ["Pikofarad"], nF: ["Nanofarad"], uF: ["Mikrofarad"], mF: ["Millifarad"], F: ["Farad"],
        nH: ["Nanohenry"], uH: ["Mikrohenry"], mH: ["Millihenry"], H: ["Henry"], V: ["Volt"], mV: ["Millivolt"], pA: ["Pikoampere"], nA: ["Nanoampere"],
        uA: ["Mikroampere"], mA: ["Milliampere"], A: ["Ampere"], Hz: ["Hertz"], kHz: ["Kilohertz"], MHz: ["Megahertz"], percent: ["Prozent"],
    },
} satisfies VoicePack;
