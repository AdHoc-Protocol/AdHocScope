// Voice in Français. The names on the left are not to be changed. Then check: node tester/client-web/check.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "Français",
    locale: "fr-FR",
    commands: {
        identify: ["identifier", "quel composant"], what: ["répète"], stop: ["stop", "arrête"],
        resistance: ["mesurer la résistance", "mesure résistance"], capacitance: ["mesurer la capacité", "mesure capacité"],
        inductance: ["mesurer l inductance", "mesure inductance"],
        pair12: ["pointes un deux", "pointes 1 2"], pair13: ["pointes un trois", "pointes 1 3"], pair23: ["pointes deux trois", "pointes 2 3"],
        repeat: ["mesure continue"],
        counterOn: ["active le fréquencemètre"], counterOff: ["coupe le fréquencemètre"], frequency: ["fréquence"],
        record: ["enregistre la référence"], compare: ["comparer", "compare"],
        help: ["aide", "commandes"],
        hintsOn: ["astuces", "montre les astuces"], hintsOff: ["cache les astuces", "ferme les astuces", "sans astuces"],
        quiet: ["silence", "tais toi"], aloud: ["parle"], micOff: ["coupe le micro"],
    },
    negations: ["ne", "pas"],
    words: {
        open: "circuit ouvert", noCoil: "aucune bobine", none: "rien trouvé", below: "moins de", duty: "rapport cyclique", gain: "gain",
        silent: "pas de signal", same: "comme la référence", differs: "différent de la référence", deviation: "écart",
    },
    decimal: ",", comma: ", ",
    units: {
        ohm: ["ohm", "ohms"], mohm: ["milliohm", "milliohms"], kohm: ["kilo-ohm", "kilo-ohms"], Mohm: ["méga-ohm", "méga-ohms"],
        pF: ["picofarad", "picofarads"], nF: ["nanofarad", "nanofarads"], uF: ["microfarad", "microfarads"], mF: ["millifarad", "millifarads"], F: ["farad", "farads"],
        nH: ["nanohenry", "nanohenrys"], uH: ["microhenry", "microhenrys"], mH: ["millihenry", "millihenrys"], H: ["henry", "henrys"],
        V: ["volt", "volts"], mV: ["millivolt", "millivolts"], pA: ["picoampère", "picoampères"], nA: ["nanoampère", "nanoampères"],
        uA: ["microampère", "microampères"], mA: ["milliampère", "milliampères"], A: ["ampère", "ampères"], Hz: ["hertz"], kHz: ["kilohertz"], MHz: ["mégahertz"], percent: ["pour cent"],
    },
} satisfies VoicePack;
